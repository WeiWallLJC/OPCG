"""Checks for decisions absent from the original self-play timeline."""
from collections import deque
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

import numpy as np
import torch

from learner.arena import Episode
from learner.branch_review import _question, review
from learner.continuations import MAX_WORLDS, Probe, _retest
from learner.distributed import finish
from learner.model import Network, infer
from learner.search import Point
from test_revision import board
from train import learn_every_decision


def make(revision,kinds,phase="effect"):
    moves = [dict(kind=k,key=f"{k}/{i}") for i,k in enumerate(kinds)]
    view = dict(actor=0,turn=4,revision=revision,phase=phase,actions=moves,events=[])
    return Point("g",view,([],[]),moves,board())


class BranchReview(unittest.TestCase):
    def setUp(self):
        self.g = Episode(3,0)
        self.root = make(9,["play","activate","end"],"main")
        self.q = Probe(self.root,np.array([.5,.3,.2]),0,0,inspect_arm=1)
        self.pay = make(10,["discardCost","discardCost","decline"])
        self.target = make(11,["deploy"]*3)
        self.target.position.copy_groups = ((0,2),)
        self.child = Probe(self.target,np.array([.3,.4,.3]),0,-1)

    def test_only_own_effect_and_grouped_conflict(self):
        c = Mock()
        c.batch.return_value = [self.target.view]
        predict = Mock(side_effect=[[(np.array([.7,.2,.1]),0)],[(self.child.prior,0)]])
        with patch.object(Point,"make",side_effect=[self.pay,self.target]):
            q,pair = _question(c,{},predict,self.root,"x",self.pay.view,np.random.default_rng(5))
            self.assertIs(q.point,self.target)
            self.assertEqual(pair,(0,1))
            for view in (dict(self.pay.view,actor=1),dict(self.pay.view,turn=5),
                         dict(self.pay.view,phase="main")):
                self.assertIsNone(_question(c,{},predict,self.root,"x",view,None))
        self.assertEqual(predict.call_count,2)

    def test_only_confirmed_child_leaves_the_fork_even_on_resume(self):
        c = Mock()
        c.batch.return_value = [{},self.pay.view]
        for accepted in (False,True):
            checked = dict(accepted=accepted,advantage=-.5 if accepted else 0.,branches=16)
            with patch("learner.branch_review._question",return_value=(self.child,(0,1))), \
                    patch("learner.continuations._retest",return_value=[([],[],checked)]) as test:
                review(c,{},None,self.g,self.q,"g",[4,5],6,96)
                self.assertEqual(c.batch.call_args.args[0][0]["op"],"sampledFork")
                self.assertEqual(test.call_args.args[5],MAX_WORLDS)
                self.assertTrue(set(test.call_args.args[1][0][-1]).isdisjoint([4,5]))
                self.assertEqual(len(self.g.branch_comparisons),int(accepted))
        self.assertEqual(c.drop.call_count,2)
        parent = Episode(3,0)
        self.g.final = parent.final = {"winner":1}
        self.g.revoked_estimates = set()
        finish(parent,Mock(),[self.g])
        self.assertEqual(parent.branch_comparisons[0][1],(0,1,-.5))
        self.assertEqual(parent.branch_comparisons[0][0][2],0.)
        self.assertEqual(parent.preferences,[])
        net = Network(width=16,layers=1)
        opt = torch.optim.AdamW(net.parameters(),lr=.001)
        parent.samples.append((self.root.position,infer(net,[self.root.position])[0][0],-1.))
        memory,bank = deque(),deque()
        result = learn_every_decision(net,opt,memory,[parent],np.random.default_rng(3),
                                    SimpleNamespace(updates=1,batch_size=1,recheck_worlds=6),bank)
        self.assertEqual((result["covered"],result["preferences"]),(1,1))
        self.assertEqual([row[2] for row in memory],[-1.])
        self.assertEqual(bank[0][1],(0,1,-.5))

    def test_reject_blame_on_opening_after_verified_child_mistake(self):
        # The opening appears worse on every deal, but loses because of a
        # separately overturned follow-up. It must not become a negative label.
        self.root.moves.pop()
        win,loss = (0,31,10),(1,33,10)
        def simulate(client,chunk,catalog,predict,cursors,**kwargs):
            rows = []
            for _,_,_,seeds in chunk:
                rows.extend([win,loss]*len(seeds))
            if "paths" in kwargs:
                kwargs["paths"].extend([[] for _ in rows])
            return rows
        with patch("learner.continuations._run",side_effect=simulate), \
                patch("learner.branch_review.review",return_value=True):
            job = (self.g,self.q,(0,1),[4,5])
            (_,_,checked), = _retest(None,[job],{},None,{"g":9},6,96)
        self.assertFalse(checked["accepted"])
        self.assertEqual(checked["status"],"effect_pending")
        self.assertEqual(checked["advantage"],0.)
        self.assertEqual(self.g.estimates,[])
