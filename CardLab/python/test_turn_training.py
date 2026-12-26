"""Whole-turn learning, independent validation, restart and opt-in opponent."""
from copy import deepcopy
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest

import numpy as np
import torch

from cardlab import Client, ROOT
from learner.drills import cache_prior
from learner.features import SCHEMA
from learner.model import Network
from learner.opponent import Opponent, models
from learner.storage import write
from learner.turn_course import learn, outcome_batch
from learner.turn_data import collect, compare, jobs, start_seed, TASKS, LANES
from learner.turn_exam import passed
from turn_check import isolate
from turn_train import next_job, previous_candidate


class TurnTraining(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        before = torch.get_num_threads()
        cls.addClassCleanup(torch.set_num_threads,before)
        torch.set_num_threads(1)

    def test_shared_world_counts_and_unknown_arms(self):
        score = dict(trials=8, wins=[4,4,6,0], cuts=[0,0,0,2])
        self.assertEqual(list(zip(*compare(score,4))),[(2,0),(2,1)])
        for row in (dict(score,trials=1),dict(score,wins=[4,4,6,7]),dict(score,cuts=[1,2])):
            with self.assertRaises(ValueError):
                compare(row,4)

    def test_disjoint_exams(self):
        bases = [start_seed(n,split) for n in range(200) for split in LANES]
        self.assertEqual(len(bases),len(set(bases)))
        self.assertLess(bases[-1]+50000,2_110_000_000)
        for lane in LANES:
            if lane=="arena":
                continue
            plan = jobs(lane,35,4,8,2)
            self.assertEqual(sum(j["count"] for _,j in plan),35)
            self.assertTrue(all(j["score"] == (lane in ("practice","quiz")) for _,j in plan))

    def test_real_grading_and_resume(self):
        torch.manual_seed(170)
        args = SimpleNamespace(samples=2, practice=40,quiz=40,exam=4,seed=190,
                               rounds=3,steps=2,workers=2)
        with TemporaryDirectory(dir=ROOT/"obj") as td, Client() as c:
            c.new("fixture", seed=1, sample="st01")
            setup = c.replay("fixture")["setup"]
            folder = Path(td)
            groups,seen = [],set()
            net = Network(width=16,layers=1)
            net.enable_deck()
            net.enable_tactics()
            head = net.enable_turn()
            with torch.no_grad():
                head.delta[-1].weight.normal_()
            for split in ("practice","quiz","exam"):
                group = collect(folder,split,[setup],args,seen)
                groups.append(group)
                if split=="exam":
                    self.assertTrue(group.blind[0])
                    self.assertFalse(group.all())
                    self.assertTrue(all("score" not in r for r in group.blind[0]))
                    continue
                cache_prior(net,group,turn=True)
                self.assertTrue(all(q.position.deck is not None for q in group.all()))
                gain, divergence,_ = outcome_batch(head,group.all()[:32])
                self.assertLess(gain.abs().max().item(),1e-5)
                self.assertLess(divergence.abs().max().item(),1e-5)
            self.assertEqual(len(seen),sum(len(g.fingerprints) for g in groups))
            saved = []
            def store(state):
                saved.append(deepcopy(state))
            other = deepcopy(head)
            first = learn(head,*groups[:2],args,None,store)
            repeat = learn(other,*groups[:2],args,saved[0],lambda _:None)
            self.assertEqual(first,repeat)
            self.assertTrue(all(torch.equal(w,other.state_dict()[k]) for k,w in head.state_dict().items()))

    def test_retention_and_outcome_gates(self):
        row = dict(n=200,before=110,after=111,cuts=0,improved=True,lost=0)
        details = {k:dict(total=row.copy(),life={"0":row.copy()}) for k in (*TASKS,"lethal","defense")}
        self.assertTrue(passed(details,dict(promote=True)))
        self.assertFalse(passed(details,dict(promote=False)))
        for task, key, attr, val in (("lethal","life","lost",1), ("defense","total","after",100),
                                     ("offense","total","improved",False), ("guard","total","improved",False)):
            d = deepcopy(details)
            entry = d[task][key] if key=="total" else d[task][key]["0"]
            entry[attr] = val
            self.assertFalse(passed(d,dict(promote=True)))

    def test_release_and_preview_are_distinct(self):
        with TemporaryDirectory(dir=ROOT/"obj") as td:
            root = Path(td)
            base = root/"runs"/"curriculum"
            base.mkdir(parents=True)
            for name in ("policy.pt","latest.pt"):
                (base/name).touch()
            folder = base.parent/"turn-000"
            folder.mkdir()
            old = Network()
            old.enable_tactics()
            net = deepcopy(old)
            head = net.enable_turn()
            with torch.no_grad():
                head.delta[-1].weight.fill_(1)
            for task in TASKS:
                weights = isolate(old,net,task)["turn_head.delta.2.weight"]
                self.assertTrue(weights[TASKS.index(task)].eq(1).all())
                self.assertTrue(weights[1-TASKS.index(task)].eq(0).all())
            self.assertTrue(head.delta[-1].weight.eq(1).all())
            cfg = dict(source="curriculum",weights="abc",rules="r",definitions="z",seed=0,
                       decks="a:b", exam_decks="c:d", train_definitions="x")
            write(folder/"config.json",cfg)
            write(folder/"candidate.pt",dict(schema=SCHEMA,model=net.state_dict(),games=42))
            self.assertEqual(next_job(root/"runs"),("curriculum","turn-000",0))
            self.assertEqual([m["id"] for m in models(root)],["curriculum"])
            write(folder/"complete.json",dict(promoted=False))
            self.assertEqual(next_job(root/"runs"),("curriculum","turn-001",1))
            self.assertEqual(previous_candidate(base.parent/"turn-001",dict(cfg,seed=1)),folder.name)
            for key in ("weights","decks","exam_decks","train_definitions","definitions","rules"):
                self.assertIsNone(previous_candidate(base.parent/"turn-001",dict(cfg,seed=1,**{key:"other"})))
            self.assertEqual(models(root)[-1]["id"],"turn-000-preview")
            self.assertIsNotNone(Opponent(root,"turn-000-preview").net.turn_head)
            with self.assertRaises(ValueError):
                Opponent(root,"turn-000")
            for name in ("policy.pt","latest.pt"):
                (folder/name).touch()
            write(folder/"complete.json",dict(promoted=True))
            self.assertEqual(next_job(root/"runs"),("turn-000","turn-001",1))
            self.assertEqual(models(root)[-1]["id"],"turn-000")
            self.assertIsNone(previous_candidate(base.parent/"turn-001",dict(cfg,seed=1)))


if __name__ == "__main__":
    unittest.main()
