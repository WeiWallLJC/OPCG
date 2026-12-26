"""End-to-end policy bounds, repeat observations and local negative controls."""
from collections import deque
from copy import deepcopy
from types import SimpleNamespace
import unittest

import numpy as np
import torch

from learner.arena import Episode
from learner.distillation import distill, observations
from learner.model import Network, infer
from learner.revision import comparison_loss, evidence_step, log_odds
from learner.step_guard import PolicyCheck
from test_revision import board
from train import learn_every_decision


class Guard(unittest.TestCase):
    def setUp(self):
        torch.manual_seed(50)
        self.net = Network(16,1)
        self.price = self.net.enable_basics().requires_grad_(False).price.weight
        self.opt = torch.optim.AdamW([p for p in self.net.parameters() if p.requires_grad],lr=.001)
        with torch.no_grad():
            self.net.policy[-1].weight.zero_()
            self.price.zero_()
            self.price[0,0] = .01

    def row(self,p):
        return p,infer(self.net,[p])[0][0],1.

    def test_single_pair_does_not_gain_evidence_from_replay(self):
        p = board()
        row = self.row(p)
        test = (0,1,-.5)
        watch = PolicyCheck(self.net,[],[(row,test)])
        with torch.no_grad():
            self.price[0,0] = -12.
        report = watch.finish(self.opt)
        pp = self.row(p)[1]
        self.assertEqual(report["bounded_conflicts"],1)
        self.assertEqual(report["bounded_switched"],1)
        self.assertEqual(pp.argmax(),1)
        change = log_odds(p,pp,1,0)-log_odds(p,row[1],1,0)
        self.assertGreater(change,0.)
        self.assertLessEqual(change,evidence_step(-.5)+1e-5)
        saturated = torch.tensor([[-3.,2.,0.]])
        self.assertIsNone(comparison_loss(saturated,[(row,test)]))
        # Stronger later evidence can move this decision further.
        self.assertIsNotNone(comparison_loss(torch.tensor(pp).log()[None],[(self.row(p), (0,1,-1.))]))

    def test_hidden_holdout_rejects_new_resource_loss_and_keeps_value(self):
        p = board()
        p.facts = p.facts._replace(category="search")
        row = self.row(p)
        guard = PolicyCheck(self.net,[row],[])
        self.assertEqual(len(guard.neighbours),1)
        self.assertFalse(guard.controls([deepcopy(row)]))
        with torch.no_grad():
            self.price[0,0] = -.1
            self.net.value[-2].bias.add_(1.)
            value = self.net.value[-2].bias.clone()
        stats = guard.finish(self.opt)
        self.assertEqual(stats["neighbour_search"],1)
        self.assertEqual(self.row(p)[1].argmax(),0)
        self.assertTrue(torch.equal(self.net.value[-2].bias,value))

    def test_costly_estimate_cannot_return_through_weak_history_or_recovery(self):
        p = board()
        p.facts = p.facts._replace(category="ready")
        row = (p,self.row(p)[1],-1.)
        g = Episode(7,0)
        g.samples = [row]
        g.estimates = [(0,1,0,.5,"plan")]
        self.assertFalse(observations(g))
        history = deque([(row,(0,1,-.5))])
        distill(self.net,self.opt,history,[g],[],[])
        self.assertFalse(history)
        g.recoveries = [(0,0,1,-.5)]
        args = SimpleNamespace(recheck_worlds=6,batch_size=2,updates=1)
        result = learn_every_decision(self.net,self.opt,deque(),[g],np.random.default_rng(5),args,deque())
        self.assertNotIn("recovery",result)
        self.assertEqual(g.counts["attribution_recovery_veto"],1)
