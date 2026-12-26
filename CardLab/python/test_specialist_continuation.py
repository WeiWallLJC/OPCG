"""Exercise cross-round continuity through real checkpoints without any self-play."""
from contextlib import nullcontext, redirect_stdout
from hashlib import sha256
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

import numpy as np
import torch

from cardlab import ROOT
from learner.model import Network
from learner.storage import write
from test_network import example
from train import game_seed
import train_specialist as specialist


class SpecialistContinuation(TestCase):
    def setUp(self):
        tmp = TemporaryDirectory(dir=ROOT/"obj")
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.parent = "learn-007"
        self.leader = "OP09-042"
        self.addCleanup(torch.set_num_threads,torch.get_num_threads())
        torch.set_num_threads(1)
        self.addCleanup(torch.set_rng_state,torch.get_rng_state())
        model = Network()
        model.enable_rules()
        model.enable_finishing()
        model.query.data.zero_()
        base = self.root/self.parent
        base.mkdir()
        write(base/"policy.pt",dict(model=specialist.cpu_weights(model),schema=specialist.SCHEMA))
        write(base/"complete.json",dict(promoted=True,policySha256=sha256((base/"policy.pt").read_bytes()).hexdigest()))
        setup = dict(decks=[dict(leader=self.leader),dict(leader="OP09-081")],cards=[])
        self.exam = []
        self.enterContext(patch.object(specialist,"Client"))
        self.enterContext(redirect_stdout(StringIO()))
        self.enterContext(patch.object(specialist,"deck_identity",
            side_effect=lambda client,decks: ([setup],{},decks)))
        self.enterContext(patch.object(specialist,"workers",return_value=nullcontext(self.execute)))
        self.enterContext(patch.object(specialist,"learn_every_decision",self.learn))
        self.enterContext(patch.object(specialist,"changes",return_value=([],None)))

    def execute(self,jobs):
        for _,games,policy,reference,_,_ in jobs:
            if reference is not None:
                self.assertEqual(reference["query"].abs().sum().item(),0.)
                self.exam.append(policy["query"].clone())
            for g in games:
                g.final = dict(winner=0)
                g.counts.update(samples_seat_0=1,decisions=1)
                g.samples.append((example(4,3,g.seed),np.full(3,1/3,np.float32),1.))
            yield games

    def learn(self,model,optimizer,memory,games,rng,args,bank,trials,*,ledger):
        # A single Adam step, one entry per store, and both random streams advance.
        model.query.grad = torch.rand_like(model.query)
        optimizer.step()
        row, = games[0].samples
        memory.append(row)
        bank.append((row,(0,1,.5)))
        weak = (example(4,3,int(rng.integers(1<<30))),row[1],1.)
        trials.append((weak,(2,1,.2)))
        return dict(updates=1,covered=len(games),preferences=1)

    def run_round(self,n,source="auto",**kw):
        name = f"specialist-op09-042-{n:03}"
        folder = self.root/name
        folder.mkdir(exist_ok=True)
        args = dict(run=name,leader=self.leader,parent=self.parent,workers=1,until=1,parallel=16,
                    seed=None,batch_size=48,updates=5,recheck_worlds=6,pairs=1,
                    only_leader=False,continue_from=source)
        args.update(kw)
        specialist.train(SimpleNamespace(**args),folder)
        return self.load(n)

    def load(self,n):
        path = self.root/f"specialist-op09-042-{n:03}"/"checkpoint.pt"
        return torch.load(path,map_location="cpu",weights_only=True)

    def test_inherit_every_store_pin_restart_and_keep_both_comparators(self):
        a = self.run_round(1)
        origin = self.root/a["identity"]["run"]/"checkpoint.pt"
        digest = sha256(origin.read_bytes()).digest()
        with patch.object(specialist,"workers",side_effect=InterruptedError),self.assertRaises(InterruptedError):
            self.run_round(3,a["identity"]["run"])
        pinned = self.load(3)
        for k in ("model","optimizer","torch_rng","memory","experience","trials"):
            torch.testing.assert_close(pinned[k],a[k],rtol=0,atol=0)
        for k in ("rng","ledger"):
            self.assertEqual(pinned[k],a[k])
        torch.testing.assert_close(pinned["start_weights"],a["model"])
        report = pinned["report"]
        self.assertEqual((report["games"],report["wins"],report["updates"]),(0,0,0))
        for k in ("games","memory","updates","bank","trials"):
            self.assertEqual(report["inherited_"+k],1)
        self.assertNotEqual(a["identity"]["seed"],pinned["identity"]["seed"])
        self.assertNotEqual(a["identity"]["exam_seed"],pinned["identity"]["exam_seed"])
        with self.assertRaisesRegex(ValueError,"同轮"):
            self.run_round(3,"fresh")
        # A newly completed run must never displace the pinned origin.
        self.run_round(2,"fresh")
        self.exam.clear()
        with patch.object(specialist,"_starting_checkpoint",side_effect=AssertionError):
            b = self.run_round(3)
        self.assertEqual(b["report"]["start_model"],a["identity"]["run"])
        self.assertEqual(b["report"]["start_evaluation"]["pairs"],1)
        self.assertEqual(b["report"]["bank_alignment"]["total"],2)
        self.assertEqual(len(self.exam),3)
        self.assertEqual(self.exam[0].abs().sum().item(),0.)
        torch.testing.assert_close(self.exam[1],a["model"]["query"])
        torch.testing.assert_close(self.exam[2],b["model"]["query"])
        self.assertFalse(torch.equal(b["model"]["query"],b["start_weights"]["query"]))
        self.assertEqual(b["optimizer"]["state"][0]["step"],2)
        c = self.run_round(4)
        self.assertEqual(c["report"]["start_model"],b["identity"]["run"])
        self.assertEqual(c["report"]["inherited_games"],2)
        self.assertEqual(c["report"]["inherited_bank"],2)
        self.assertEqual(len(c["deal_history"]),2)
        self.assertEqual(sha256(origin.read_bytes()).digest(),digest)

    def test_fresh_explicit_incompatible_and_mixed_model(self):
        a = self.run_round(1)
        b = self.run_round(2,"fresh")
        self.assertIsNone(b["start_weights"])
        self.assertEqual(b["report"]["start_model"],self.parent)
        self.assertEqual(b["report"]["inherited_games"],0)
        with self.assertRaisesRegex(ValueError,"指定专项起点"):
            self.run_round(3,a["identity"]["run"],only_leader=True)
        with self.assertRaisesRegex(ValueError,"指定专项起点"):
            self.run_round(3,"specialist-op09-042-004")
        with self.assertRaisesRegex(ValueError,"重复"):
            self.run_round(3,seed=b["identity"]["seed"])
        b["model"]["query"].add_(1)
        write(self.root/b["identity"]["run"]/"checkpoint.pt",b)
        with self.assertRaisesRegex(ValueError,"不一致"):
            self.run_round(3)

    def test_avoid_partial_training_and_exam_overlap_in_earlier_generations(self):
        old = dict(seed=15,target=6,pairs=2,exam_seed=41)
        prior = dict(identity=old,deal_history=[(123,8,999,5)])
        for base in (15,41,123,999):
            current = dict(seed=game_seed(base,1,False)-1,target=10,pairs=5)
            with self.assertRaisesRegex(ValueError,"重复"):
                specialist._next_deals(current,prior,True)
            prior_ranges = specialist._next_deals(current,prior,False)
            for train,n,exam,m in prior_ranges:
                for seed,size,k,total,test in ((train,n,"seed","target",False),(exam,m,"exam_seed","pairs",True)):
                    seen = {game_seed(seed,i,test) for i in range(size)}
                    self.assertTrue(seen.isdisjoint(game_seed(current[k],i,test) for i in range(current[total])))
