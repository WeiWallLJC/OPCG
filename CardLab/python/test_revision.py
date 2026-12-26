"""Evidence, isolation and rollback for correcting old action scores."""
from collections import deque
from copy import deepcopy
from functools import partial
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np
import torch

from learner.arena import Episode
from learner.consequences import Changes, WIDTH
from learner.continuations import Probe
from learner.model import Network, infer, update
from learner.storage import training_copy
from learner.revision import comparison_loss, disagreements, protect_policy, revise_experts
from learner.summary import revision_notes
from train import enable_finishing, learn_every_decision
from test_finishing_policy import window,optimizer


def board(life=3):
    pos = window(life=life)
    resources = np.zeros((3,4),np.float32)
    resources[:,0] = (1,-1,0)
    pos.facts = Changes(resources,np.zeros(3,np.int64),np.zeros((3,WIDTH),np.float32),"main")
    return pos


class RevisionTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads,torch.get_num_threads())
        torch.set_num_threads(1)

    def setUp(self):
        torch.manual_seed(281)
        net = Network(width=16,layers=1)
        net.enable_basics().requires_grad_(False)
        with torch.no_grad():
            net.policy[-1].weight.zero_()
            net.basics.price.weight[0,0] = .0001
        self.net = net
        self.opt = optimizer(net)
        enable_finishing(net,net.state_dict(),self.opt)
        net.separate_experts()

    def item(self,pos,delta=-1.):
        return ((pos,infer(self.net,[pos])[0][0],1.),(0,1,delta))

    def test_disagreement_only_nominates_a_question(self):
        p = board()
        with torch.no_grad():
            self.net.basics.price.weight[0,0] = -1.
        predict = partial(infer,self.net)
        prior = predict([p])[0][0]
        point = SimpleNamespace(position=p,view={"actor":0})
        q = Probe(point,prior,1,0)
        self.assertEqual(q.first(),1)
        alt,other,shift = disagreements((predict,None),[q])[0]
        self.assertEqual(alt,0)
        self.assertIn(alt,other)
        self.assertGreater(shift,0.)
        self.assertIsNone(q.lesson)
        self.assertEqual(disagreements(None,[q]),{})
        np.testing.assert_array_equal(predict([p])[0][0],prior)
        self.assertIn("分歧","".join(revision_notes({"expert_disagreements":1})))

    def test_old_weight_relearns_only_in_the_verified_window(self):
        ordinary,late = board(),board(0)
        self.assertEqual(int(infer(self.net,[ordinary])[0][0].argmax()),0)
        for pos,control in ((ordinary,late),(late,ordinary)):
            batch = [self.item(pos)]
            old = infer(self.net,[control])[0][0]
            stats = revise_experts(self.net,batch,batch,[],[],rounds=2)
            self.assertEqual((stats["kept"],stats["switched"],stats["basics"]),(1,1,1))
            self.assertEqual(int(infer(self.net,[pos])[0][0].argmax()),1)
            np.testing.assert_array_equal(infer(self.net,[control])[0][0],old)
            self.assertFalse(self.net.basics.price.weight.requires_grad)
            self.assertFalse(self.net.finish_experts["basics"].price.weight.requires_grad)

    def test_failed_or_interrupted_revision_restores_parameters(self):
        pos = board()
        batch = [self.item(pos)]
        weights = deepcopy(self.net.state_dict())
        flags = [p.requires_grad for p in self.net.parameters()]
        # A generalization that also flips an unrelated guard is rejected.
        other = board()
        other[1][0,4] += .1
        r = revise_experts(self.net,batch,batch,[self.item(other)[0]],[],rounds=1)
        self.assertTrue(r["rejected_drift"])
        self.assertFalse(r["kept"])
        def interrupt(*args):
            with torch.no_grad():
                self.net.basics.price.weight.fill_(2.)
            raise RuntimeError("interrupted")
        with patch("learner.revision._step",side_effect=interrupt):
            with self.assertRaisesRegex(RuntimeError,"interrupted"):
                revise_experts(self.net,batch,batch,[],[],rounds=1)
        self.assertEqual(flags,[p.requires_grad for p in self.net.parameters()])
        for k,x in self.net.state_dict().items():
            self.assertTrue(torch.equal(weights[k],x),k)

    def test_unverified_ordinary_rows_cannot_reapply_prior_or_adam(self):
        p = board()
        label = (p,[0.,1.,0.],-1.)
        update(self.net,self.opt,[label],independent_value=True,verified=[True])
        w = deepcopy(self.net.state_dict())
        stale = (p,[1.,0.,0.],1.)
        update(self.net,self.opt,[stale],independent_value=True,verified=[False])
        changed = [k for k,t in self.net.state_dict().items() if not torch.equal(t,w[k])]
        self.assertTrue(changed)
        self.assertTrue(all(k.startswith("value.") for k in changed),changed)

    def test_guard_keeps_actual_value_learning(self):
        p = board()
        protection = protect_policy(self.net,[self.item(p,1.)])
        assert protection is not None
        first = deepcopy(self.net.state_dict())
        with torch.no_grad():
            self.net.value[-2].bias.add_(.1)
            # Make the verified correct choice lose even at half the step.
            si = self.net.policy[-1].weight
            si.fill_(10.)
            probs = infer(self.net,[p])[0][0]
            if probs.argmax()==0:
                si.neg_()
        self.assertEqual(protection(self.opt)["policy_reverted"],1)
        self.assertTrue(torch.equal(self.net.policy[-1].weight,first["policy.2.weight"]))
        self.assertFalse(torch.equal(self.net.value[-2].bias,first["value.2.bias"]))

    def test_pair_loss_uses_equivalent_copies_and_counter_groups(self):
        p = board()
        p.copy_groups = ((0,2),)
        logp = torch.tensor([[.3,.4,.3]]).log()
        for arm in (0,2):
            item = (self.item(p)[0],(arm,1,1.))
            self.assertAlmostEqual(comparison_loss(logp,[item]).item(),-np.log(.6),places=5)
        p.copy_groups = ()
        p.facts = p.facts._replace(category="counter",groups=np.array([0,1,0]))
        self.assertAlmostEqual(comparison_loss(logp,[self.item(p,1.)]).item(),-np.log(.6),places=5)

    def test_upgrade_after_old_rule_reader_keeps_adam_mapping(self):
        net = Network(16,1)
        net.enable_tactics().requires_grad_(False)
        net.enable_rules()
        opt = optimizer(net)
        parameter = net.rule_adapter.policy[-1].weight
        parameter.grad = torch.ones_like(parameter)
        opt.step()
        enable_finishing(net,net.state_dict(),opt)
        net.separate_experts()
        restored,other = training_copy(net,continuation=True)
        other.load_state_dict(opt.state_dict())
        restored_weight = restored.rule_adapter.policy[-1].weight
        self.assertTrue(torch.equal(other.state[restored_weight]["exp_avg"],opt.state[parameter]["exp_avg"]))
        restored.load_state_dict(Network(16,1).state_dict())
        self.assertIsNone(restored.finish_experts)

    def test_integration_real_update_and_report(self):
        pos = board()
        g = Episode(7,0)
        g.samples = [self.item(pos)[0]]
        g.preferences = [(0,0,1,-1.)]
        metrics = learn_every_decision(self.net,self.opt,deque(),[g],np.random.default_rng(11),
                                       SimpleNamespace(updates=1,batch_size=2,recheck_worlds=6),
                                       deque(),deque())
        self.assertEqual(metrics["preferences"],1)
        self.assertEqual(int(infer(self.net,[pos])[0][0].argmax()),1)
        self.assertIn("旧打法","".join(revision_notes(dict(expert_attempted=1,expert_kept=1))))
