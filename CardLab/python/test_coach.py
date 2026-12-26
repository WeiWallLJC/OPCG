"""Regression tests for the live policy, targeted review and promotion."""
from collections import deque
from copy import deepcopy
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np
import torch

from learner import coach
from learner.arena import Episode
from learner.model import Network, infer, update
from learner.revisit import revisit, verdict
from learner.summary import markdown
from train import learn_every_decision, options
from test_network import example


class TrainingEvidence(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads,torch.get_num_threads())
        torch.set_num_threads(1)

    def setUp(self):
        torch.manual_seed(99)
        self.net = Network(width=16,layers=1)
        self.opt = torch.optim.AdamW(self.net.parameters(),lr=.001)
        self.rng = np.random.default_rng(77891)
        self.pos = example(4,3)
        self.prior,_ = infer(self.net,[self.pos])[0]

    def test_only_confirmed_arms_exchange_mass(self):
        prior = np.asarray([.64,.22,.14],np.float32)
        row=(self.pos,prior,1.)
        for pair in ((0,1,-.5),(1,0,.5)):
            _,q,_=coach.target(row,pair)
            np.testing.assert_allclose(q,[.32,.54,.14])
            self.assertEqual(prior[2],q[2])
        np.testing.assert_allclose(prior,[.64,.22,.14])
        self.assertIs(coach.target(row,None),row)
        for test in ((0,0,1.),(0,2,0.),(0,1,1.1),(0,3,-1.)):
            with self.assertRaises(ValueError):
                coach.target(row,test)

    def test_no_direction_updates_value_only(self):
        g=Episode(44,0)
        g.samples=[(self.pos,self.prior,-1.)]
        args=options(["--run","learn-087","--parent","basics-000","--updates","1"])
        before=deepcopy(self.net.state_dict())
        learn_every_decision(self.net,self.opt,deque(),[g],self.rng,args,deque())
        diff=[k for k,v in self.net.state_dict().items() if not torch.equal(v,before[k])]
        self.assertTrue(diff)
        self.assertTrue(all(k.startswith("value.") for k in diff))
        np.testing.assert_array_equal(infer(self.net,[self.pos])[0][0],self.prior)

    def test_no_fake_value_target_in_rehearsal(self):
        a,b=self.prior.argsort()[::-1][:2]
        sample=coach.target((self.pos,self.prior,0.),(a,b,-1.))
        state=deepcopy(self.net.value.state_dict())
        metrics=update(self.net,self.opt,[sample],independent_value=True)
        self.assertEqual(metrics["value_loss"],0.)
        self.assertGreater(infer(self.net,[self.pos])[0][0][b],self.prior[b])
        # A missing game outcome must not even apply weight decay to the value model.
        for k,v in self.net.value.state_dict().items():
            self.assertTrue(torch.equal(v,state[k]))

    def test_restore_if_no_verified_switch_and_deduplicate_reloaded_anchors(self):
        a,b=map(int,self.prior.argsort()[::-1][:2])
        bank=[((self.pos,self.prior,1.),(a,b,-1.))]
        memory=[deepcopy(bank[0][0]) for _ in range(7)]
        state=deepcopy(self.net.state_dict())
        def disturb(net,*_):
            with torch.no_grad():
                net.policy[-1].bias.add_(1.)
        with patch("learner.coach._review_step",side_effect=disturb):
            r=coach.review_policy(self.net,self.opt,bank,memory,self.rng,rounds=1)
        self.assertEqual((r["anchor_n"],r["kept"],r["tried"]),(0,0,1))
        for k,v in self.net.state_dict().items():
            self.assertTrue(torch.equal(v,state[k]))
        self.assertTrue(all(p.requires_grad for p in self.net.parameters()))

    def test_confirmed_challenger_becomes_top_choice(self):
        with torch.no_grad():
            self.net.policy[-1].weight.zero_()
        prob=infer(self.net,[self.pos])[0][0]
        bank=[((self.pos,prob,1.),(0,1,-1.))]
        result=coach.review_policy(self.net,self.opt,bank,[],self.rng)
        self.assertEqual(result["switched"],1)
        self.assertEqual(infer(self.net,[self.pos])[0][0].argmax(),1)

    def test_revisit_rejects_unsupported_or_preserves_new_when_it_wins(self):
        for d in [None,-.75,.625]:
            bank=deque(maxlen=8)
            request={"view":{},"seed":2001004455,"deck":0,"revision":31}
            def execute(jobs):
                self.assertEqual(len(jobs),1)
                pair=((self.pos,self.prior,0.),(2,1,d)) if d is not None else None
                return [[(pair,dict(categories=["pass"],branches=24))]]
            with patch("learner.regression.repairs",return_value=[request]), \
                 patch("learner.regression.training_check",return_value={}), \
                 patch("learner.revisit.review_policy",return_value={}) as review:
                result=revisit(execute,None,SimpleNamespace(workers=1),[{}],None,None,
                               None,None,bank,[],self.rng,None,11)
            self.assertEqual(result["parent_better"],int(d is not None and d<0))
            self.assertEqual(len(bank),int(d is not None))
            self.assertEqual(review.called,d is not None)

    def test_release_needs_both_checks(self):
        for arena in (False,True):
            for passed in (False,True):
                result=verdict({"promote":arena},{"passed":passed})
                self.assertEqual(result["promote"],arena and passed)
                self.assertEqual(result["arena_passed"],arena)
                self.assertEqual(result["regression_passed"],passed)

    def test_summary_distinguishes_uncertain_and_confirmed(self):
        report=dict(counts={"searched":3,"tried":6,"rechecked":2,"no_signal":1,"uncertain":1,
                            "accepted":1,"accepted_alternative":1},
                    config={"recheck_worlds":6},games=10,start=0,target=10,seconds=0,
                    pairings=[],batch=10,examples=[],depth=0,pending=0,parent="basics-000")
        notes=markdown(report)
        self.assertIn("采信 1 个，暂缓 1 个",notes)
        self.assertIn("保留实战版",notes)


if __name__=="__main__":
    unittest.main()
