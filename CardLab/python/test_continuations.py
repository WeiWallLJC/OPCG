"""Contracts for matched training, including perspective, resume and old model safety."""
from __future__ import annotations

from collections import deque
from contextlib import redirect_stdout
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import numpy as np
import torch

from cardlab import Client, ROOT
from learner.arena import Episode
from learner.continuations import _run, Probe, candidates, evidence, safe_history
from learner.consequences import Changes, Position, WIDTH
from learner.experience import alignment, previous, save_comparisons, restore_comparisons
from learner.features import SCHEMA
from learner.model import Network, infer, preference_loss, scores, _batch
from learner.search import Point
from learner.storage import pack, unpack, write
from train import options, train, learn_every_decision


def dummy():
    features = [np.zeros((n,d),t) for n in (2,3)
                for d,t in ((12,np.int32),(64,np.float32))]
    features[2][:,0] = [101,102,103]
    facts = Changes(np.eye(3,4,dtype=np.float32), np.array([0,0,1]),
                    np.zeros((3,WIDTH),np.float32),"counter")
    return Position(features,facts)


class Matched(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads,torch.get_num_threads())
        torch.set_num_threads(1)

    def test_all_arms_can_be_tried_even_if_model_would_never_play_them(self):
        rng = np.random.default_rng(511)
        seen = {candidates(np.array([0.,1.,0.,0.]),rng) for _ in range(128)}
        self.assertEqual(seen,{(1,0),(1,2),(1,3)})

    def test_reward_is_from_root_seat_and_timing_cannot_outweigh_win(self):
        win, later, lose = (1,80,8),(1,91,10),(0,85,9)
        self.assertEqual(evidence([win,lose,win,lose],1,8)[2],1)
        self.assertEqual(evidence([win,lose,win,lose],0,8)[2],-1)
        self.assertEqual(evidence([win,later,lose,later],1,8)[2],-.5)
        self.assertEqual(evidence([win,lose,lose,later],1,8)[2],0)
        self.assertEqual(evidence([win,win,lose,lose],1,8)[2],0)
        self.assertGreater(evidence([win,later],1,8)[2],0)
        self.assertEqual(evidence([win,later],0,8)[2],0)

    def test_sampled_move_not_rewarded_for_win_and_loss_only_compares_tested_arms(self):
        g = Episode(17,0)
        prior = np.array([.1,.7,.2])
        g.decisions.append((0,dummy(),prior,.12,2,False))
        g.finish({"winner":0}, matched=True)
        np.testing.assert_array_equal(g.samples[0][1],prior)
        self.assertEqual(g.samples[0][2],1.)
        x = torch.tensor([[1.,2.,3.],[.3,.1,.2]],requires_grad=True)
        preference_loss(x,[(0,0,2,-.5),(1,1,2,0.)]).backward()
        self.assertGreater(x.grad[0,0],0)
        self.assertLess(x.grad[0,2],0)
        self.assertEqual(x.grad[0,1],0)
        self.assertFalse(x.grad[1].any())

    def test_all_current_positions_covered_even_with_short_memory(self):
        args = options(["--batch-size","3","--updates","1"])
        g=Episode(32,1)
        g.samples=[(dummy(),np.array([.1,.4,.5]),-1.) for _ in range(13)]
        g.preferences=[(12,1,2,.5)]
        memory,bank = deque(maxlen=5),deque(maxlen=2)
        with patch("train.update",return_value={"value_loss":1.}) as step:
            metrics = learn_every_decision(None,None,memory,[g],np.random.default_rng(7),args,bank)
        self.assertEqual((metrics["covered"],len(memory),len(bank)),(13,5,1))
        self.assertCountEqual([id(z) for call in step.call_args_list for z in call.args[2]],
                              [id(z) for z in g.samples])
        self.assertEqual(restore_comparisons(save_comparisons(bank))[0][1],(1,2,.5))

    def test_scores_equal_after_checkpoint_with_and_without_facts(self):
        p = dummy()
        net = Network()
        basics = net.enable_basics()
        with torch.no_grad():
            basics.price.weight.fill_(0.)
            basics.price.weight[0,0] = 4
        positions = [tuple(p),p]
        memory = [(pos,np.array([.4,.3,.3]),1.) for pos in positions]
        fresh = [x for x,_,_ in unpack(pack(memory))]
        inputs,n = _batch(fresh,torch.device("cpu"))
        logits,_ = scores(net,inputs,fresh,n)
        pred = infer(net,positions)
        self.assertGreater(pred[1][0][0],pred[0][0][0])
        np.testing.assert_allclose(np.stack([x[0] for x in pred]),
                                   logits.softmax(1).detach().numpy(),rtol=2e-5)
        self.assertEqual(fresh[1].facts.category,"counter")
        results = alignment([(memory[1],(0,1,1.))],net.state_dict(),net)
        self.assertEqual(results, dict(total=1,before=1,after=1,gained=0,lost=0))

    def test_same_world_after_private_history_and_hand_permutation(self):
        with Client() as c:
            c.new("a",4,sample="st01")
            setup = c.replay("a")["setup"]
            setup["decks"][1]["cards"].reverse()
            c.new("b",4,setup=setup)
            self.assertNotEqual(c.observe("a",1)["me"]["hand"],c.observe("b",1)["me"]["hand"])
            catalog = {x["id"]:x for x in setup["cards"]}
            chunk=[]
            for name in ("a","b"):
                h = ([],[dict(audience=1,card="private_"+name)])
                point = Point.make(name,c.request("decision",game=name,compact=True),h,catalog)
                self.assertTrue(all(e.get("audience",-1)<0 for e in safe_history(point)[1]))
                chunk.append((None,Probe(point,np.array([.5,.5]),0,0),(0,1),[4521]))
            def predict(positions):
                self.assertEqual(len(positions)%2,0)
                half=len(positions)//2
                for a,b in zip(positions[:half],positions[half:],strict=True):
                    for x,y in zip(a,b,strict=True):
                        np.testing.assert_array_equal(x,y)
                return [(np.ones(len(p[2])),0) for p in positions]
            results = _run(c,chunk,catalog,predict,{"a":0,"b":0})
            self.assertEqual(results[:2],results[2:])

    def test_resume_during_holdout_never_publishes_failed_candidate(self):
        with TemporaryDirectory(dir=ROOT/"obj") as temp, redirect_stdout(StringIO()):
            root=Path(temp).absolute()
            parent=root/"runs"/"basics-000"
            parent.mkdir(parents=True)
            folder=root/"runs"/"learn-000"
            folder.mkdir()
            torch.manual_seed(14)
            net=Network()
            net.enable_basics()
            write(parent/"policy.pt",dict(schema=SCHEMA,games=12,model=net.state_dict()))
            original=(parent/"policy.pt").read_bytes()
            write(parent/"complete.json",{"promoted":True})
            args=options(["--run",folder.name,"--parent",parent.name,"--workers","1","--until","1",
                          "--parallel","1","--device","cpu","--search-rate",".025","--simulations","2",
                          "--updates","1","--eval-pairs","1","--seed","921"])
            with patch("train.ROOT",root):
                with patch("train.evaluate",side_effect=RuntimeError("interrupted")):
                    with self.assertRaisesRegex(RuntimeError,"interrupted"):
                        train(args,folder)
                self.assertFalse((folder/"complete.json").exists())
                with patch("train.learn",side_effect=AssertionError("must not repeat batch")):
                    train(args,folder)
            self.assertEqual(original,(parent/"policy.pt").read_bytes())
            result=json.loads((folder/"complete.json").read_text())
            self.assertFalse(result["promoted"])
            self.assertFalse((folder/"policy.pt").exists())
            saved=torch.load(folder/"latest.pt",weights_only=True)
            self.assertEqual((saved["games"],saved["pending"],saved["parent"]),(1,0,parent.name))
            counts=saved["report"]["counts"]
            self.assertEqual(counts["covered"],counts["decisions"])
            self.assertEqual(counts["searched"]*2,counts["screen_branches"])
            # A changed rollout can trigger a third-arm control or defeat
            # review. Both consume branches beyond the two original arms.
            self.assertEqual(sum(counts.get(k,0) for k in
                ("screen_branches","recheck_branches","control_branches","defeat_branches")),
                counts["branches"])
            self.assertIn("regression",saved["report"])
            self.assertEqual(len(saved["report"]["repairs"]),1)
            for k,v in net.state_dict().items():
                torch.testing.assert_close(saved["reference"][k],v)
            # An incompatible batch cannot supply old preferences.
            data=save_comparisons([((dummy(),np.array([.2,.3,.5]),1.),(0,2,-1.))])
            identity={k:saved[k] for k in ("parent","schema","format","rules","definitions","parent_sha256")}
            write(folder/"comparisons.pt",dict(identity=identity,**data))
            following=root/"runs"/"learn-001"
            self.assertEqual(previous(following,identity)[0],"learn-000")
            self.assertEqual(previous(following,dict(identity,rules="changed")),(None,[]))
