"""A repeated decision can spend additional independent evidence only once."""
import unittest

import torch

from learner.model import Network, _batch, infer, scores
from learner.revision import comparison_loss, evidence_step, log_odds
from learner.step_guard import PolicyCheck
from test_revision import board


class EvidenceBudget(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads,torch.get_num_threads())
        torch.set_num_threads(1)

    def start(self,d=-.5):
        torch.manual_seed(50)
        self.net = Network(16,1)
        price = self.net.enable_basics().price.weight
        self.net.requires_grad_(False).eval()
        price.requires_grad_(True)
        self.pos = board()
        self.step = evidence_step(d)
        # On this board actions 0 and 1 carry opposite unit resource changes.
        # A single update cannot erase the original 1.5-step preference.
        with torch.no_grad():
            self.net.policy[-1].weight.zero_()
            price.zero_()
            price[0,0] = .75*self.step
        prior = self.policy()
        self.assertEqual(prior.argmax(),0)
        self.initial = self.odds()
        self.assertAlmostEqual(self.initial,-1.5*self.step,places=5)
        self.labels = [((self.pos,prior,1.),(0,1,d))]
        self.double = {(id(self.pos),0,1,d>0):2*self.step}
        # Deliberately overshoot to exercise the actual post-optimizer check.
        self.opt = torch.optim.AdamW([price],lr=2.,weight_decay=0.)

    def policy(self):
        return infer(self.net,[self.pos])[0][0]

    def odds(self):
        return log_odds(self.pos,self.policy(),1,0)

    def update(self,limits=None):
        guard = PolicyCheck(self.net,[],self.labels,limits=limits)
        inputs,lengths = _batch([self.pos],self.net.query.device)
        logits,_ = scores(self.net,inputs,[self.pos],lengths)
        loss = comparison_loss(logits,self.labels,limits=limits)
        self.opt.zero_grad(set_to_none=True)
        if loss is not None:
            loss.backward()
            self.opt.step()
        return guard.finish(self.opt)

    def test_only_the_second_independent_vote_can_reverse_the_choice(self):
        self.start()
        for _ in range(5):
            self.update()
            self.assertLessEqual(self.odds()-self.initial,self.step+1e-5)
        self.assertGreater(self.odds(),self.initial)
        self.assertEqual(self.policy().argmax(),0)
        stats = self.update(self.double)
        self.assertEqual(self.policy().argmax(),1)
        self.assertEqual(stats["family_switched"],1)
        self.assertEqual(stats["family_beyond_single"],1)
        self.assertLessEqual(self.odds()-self.initial,2*self.step+1e-5)

    def test_replay_after_switch_cannot_reset_the_total(self):
        self.start()
        for _ in range(6):
            self.update(self.double)
            self.assertEqual(self.policy().argmax(),1)
            self.assertLessEqual(self.odds()-self.initial,2*self.step+1e-5)

    def test_two_strong_votes_still_need_two_batches(self):
        self.start(-1.)
        for expected in (0,1):
            before = self.odds()
            stats = self.update(self.double)
            self.assertEqual(stats["bounded_conflicts"],1)
            self.assertGreater(self.odds(),before)
            self.assertLessEqual(self.odds()-before,evidence_step(1.)+1e-5)
            self.assertEqual(self.policy().argmax(),expected)

    def test_only_matching_position_pair_and_direction_reopen_the_loss(self):
        self.start()
        # Between the single and double ceilings, with action 0 still ahead.
        logits = torch.tensor([[.25*self.step,0.,0.]])
        self.assertIsNone(comparison_loss(logits,self.labels))
        for key in ((id(self.pos),0,1,True),(id(self.pos),0,2,False),(id(board()),0,1,False)):
            self.assertIsNone(comparison_loss(logits,self.labels,limits={key:2*self.step}))
        self.assertIsNotNone(comparison_loss(logits,self.labels,limits=self.double))
        beyond = torch.tensor([[0.,.75*self.step,0.]])
        self.assertIsNone(comparison_loss(beyond,self.labels,limits=self.double))
