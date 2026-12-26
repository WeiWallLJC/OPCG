"""Separate new-game checks, neural updates and established victory records."""
from collections import deque
from copy import deepcopy
from io import BytesIO
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

import numpy as np
import torch

from learner.arena import Episode
from learner.distillation import distill, observations, _robust
from learner.experience import save_comparisons, restore_comparisons
from learner.foresight import Planner, _Line
from learner.model import Network, infer
from learner.prospects import combat_question
from learner.summary import planning_notes
from test_network import example


class Comparisons(TestCase):
    def test_terminal_only_and_complete_independent_actions(self):
        planner = Planner(None,collect=True)
        lose = [_Line("x",(),lost=1) for _ in range(8)]
        win = [_Line("x",(),won=1) for _ in range(8)]
        partial = deepcopy(win)
        partial[0].won = 0
        invalid = deepcopy(win)
        invalid[1].cursor = SimpleNamespace(done=False,valid=True)
        planner._observe([3,1,5,3,8,7],[lose,win,win,win,partial,invalid],
                         [True,True,False,True,True,True])
        self.assertEqual(planner.estimates,[(1,3,1.,"plan")])
        planner.estimates.clear()
        planner._observe([3,1,1],[lose,win,win],[True]*3,conditional={2:1})
        self.assertEqual(planner.estimates,[(1,3,1.,"plan")])
        planner.estimates.clear()
        planner._observe([3,1,1],[lose,lose,win],[True]*3,conditional={2:1})
        self.assertEqual(planner.estimates,[(1,3,1.,"route")])

    def test_early_limit_does_not_abandon_next_turn_or_other_seat(self):
        planner = Planner(None)
        planner._future[0] = (5,"c")
        def scene(seat,hand):
            return SimpleNamespace(view=dict(turn=6,turnOwner=seat,actor=seat,
                                              phase="main",me=dict(hand=hand)))
        self.assertFalse(planner.scheduled(scene(1,["c"]),[1.],0))
        self.assertTrue(planner.scheduled(scene(0,["c"]),[1.],0))
        self.assertFalse(planner.scheduled(scene(0,[]),[1.],0))
        self.assertIsNone(planner._future[0])

    def test_combat_is_a_two_way_question(self):
        actions = np.zeros((3,32))
        actions[1,7] = 1
        p = SimpleNamespace(view=dict(phase="main"),moves=[dict(kind=k) for k in ("end","attack","attack")],
                            position=SimpleNamespace(facts=SimpleNamespace(actions=actions)))
        rng = np.random.default_rng(1)
        for a,b in [(0,1),(1,0)]:
            q = SimpleNamespace(point=p,prior=np.eye(3)[a])
            self.assertEqual(combat_question([q],set(),rng),(0,(a,b)))
            self.assertIsNone(combat_question([q],{0},rng))
        actions[1,7] = 0
        self.assertIsNone(combat_question([q],set(),rng))

    def test_no_duplicate_or_contradictory_answers(self):
        g = Episode(111,0)
        g.samples = [(None,np.ones(3)/3,-1.)]*4
        g.preferences = [(0,0,1,.75)]
        g.recoveries = [(1,1,2,.1)]
        g.estimates = [(0,0,1,-1.,"paired"),(1,1,2,.1,"plan"),(2,0,2,.5,"paired"),
                       (2,2,0,.25,"plan"),(3,1,0,.5,"plan"),(3,0,1,-.25,"paired")]
        self.assertEqual(observations(g),[(g.samples[3],(0,1,-.375),True)])
        self.assertFalse(_robust([.4,-.2,.1]))
        self.assertTrue(_robust([.4,-.05,.1]))
        self.assertFalse(_robust([.4]))
        self.assertEqual(planning_notes({}),[])
        self.assertIn("保留 2 批","".join(planning_notes(dict(distill_collected=6,distill_kept=2))))


class Learning(TestCase):
    def setUp(self):
        torch.manual_seed(45)
        self.net = Network(16,1)
        self.opt = torch.optim.AdamW(self.net.parameters(),lr=.001)

    def games(self, direction=1):
        games = []
        for j in range(6):
            s,n,a,f = example(4,2,seed=44)
            n[0,0] += j*.001
            pos = s,n,a,f
            prior = infer(self.net,[pos])[0][0]
            g = Episode(100+j,0)
            g.samples = [(pos,prior,-1.)]
            g.estimates = [(0,0,1, .5*(direction if j>=3 else 1),"plan")]
            games.append(g)
        return games

    def test_real_gradients_and_safe_resume(self):
        games = self.games()
        history = deque()
        before = deepcopy(self.net.state_dict())
        stats = distill(self.net,self.opt,history,games,[],[])
        self.assertEqual((stats["fit"],stats["checks"],stats["kept"]),(3,3,1))
        diff = [k for k,t in self.net.state_dict().items() if not torch.equal(before[k],t)]
        self.assertTrue(diff and all(k.startswith("policy.") for k in diff))
        stream = BytesIO()
        torch.save(save_comparisons(history),stream)
        stream.seek(0)
        data = restore_comparisons(torch.load(stream,weights_only=True))
        self.assertEqual(len(data),6)
        self.assertTrue(all(not g.preferences for g in games))
        self.assertEqual(distill(self.net,self.opt,data,games,[],[])["checks"],0)

    def test_no_flipped_outcome_or_resource_only_gate(self):
        before = deepcopy(self.net.state_dict())
        games = self.games(-1)
        stats = distill(self.net,self.opt,[],games,[],[])
        self.assertEqual((stats["attempted"],stats["kept"]),(1,0))
        for k,t in self.net.state_dict().items():
            self.assertTrue(torch.equal(before[k],t))
        for g in games:
            g.estimates = [(0,0,1,.1,"resources")]
        self.assertFalse(distill(self.net,self.opt,[],games,[],[])["attempted"])

    def test_no_leak_from_future_batch_into_proposal(self):
        games = self.games()
        history = [(games[0].samples[0],(0,1,.6))]
        with patch("learner.distillation._review_step") as step:
            stats = distill(self.net,self.opt,history,games[1:],[],[])
        self.assertEqual(stats["fit"],1)
        self.assertEqual(len(step.call_args.args[2]),1)
        self.assertEqual(stats["kept"],0)
        self.assertEqual(len(history),6)

    def test_trial_does_not_change_the_regular_optimizer_or_verified_memory(self):
        from train import learn_every_decision
        games = self.games()
        plain = deepcopy(games)
        for g in plain:
            g.estimates.clear()
        twin,opt = deepcopy((self.net,self.opt))
        args = SimpleNamespace(recheck_worlds=6,batch_size=8,updates=1)
        base = learn_every_decision(twin,opt,deque(),plain,np.random.default_rng(7),args,deque())
        bank,trials = deque(),deque()
        result = learn_every_decision(self.net,self.opt,deque(),games,np.random.default_rng(7),
                                      args,bank,trials)
        self.assertEqual(result.pop("distillation")["kept"],1)
        self.assertEqual((len(bank),len(trials)),(0,len(games)))
        self.assertEqual(base,result)
        for k,t in twin.state_dict().items():
            if not k.startswith("policy."):
                self.assertTrue(torch.equal(t,self.net.state_dict()[k]))
        for key,entry in opt.state_dict()["state"].items():
            for field,t in entry.items():
                self.assertTrue(torch.equal(t,self.opt.state_dict()["state"][key][field]))

    def test_diagnostic_arms_cannot_clear_each_others_evidence(self):
        from verify_distillation import restore
        from learner.storage import pack
        g = self.games()[0]
        sample = dict(games=[dict(seed=g.seed,first=g.first,winner=0,samples=pack(g.samples),
                                  counts={},milestones=[],estimates=g.estimates,
                                  preferences=[],recoveries=[])])
        restore(sample)[0].estimates.clear()
        self.assertEqual(len(restore(sample)[0].estimates),1)
