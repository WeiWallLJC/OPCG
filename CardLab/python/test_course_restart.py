"""Optional study and verification must preserve train.py's freeze boundaries."""
from copy import deepcopy
import unittest

import numpy as np
import torch

from learner.features import _tag
from learner.drills import Collection, Question, batch, cache_prior, course_head, fit_step
from learner.model import Network, infer
from learner.paired import improve
from learner.storage import training_copy
from test_network import example
from test_finishing_policy import window


def course():
    net = Network(16,1)
    net.enable_tactics()
    net.enable_turn()
    net.enable_basics()
    net.enable_rules()
    net.enable_finishing()
    net.separate_experts()
    return net


class Restart(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads,torch.get_num_threads())
        torch.set_num_threads(1)

    def setUp(self):
        torch.manual_seed(912)

    def test_training_copy_matches_main_optimizer_and_keeps_readers_fixed(self):
        source = course()
        source.requires_grad_(False)  # A course may have trained just one head.
        source.turn_head.requires_grad_(True)
        flags = [p.requires_grad for p in source.parameters()]
        for continued in (False,True):
            before = torch.get_rng_state()
            trained,opt = training_copy(source,continuation=continued)
            self.assertTrue(torch.equal(before,torch.get_rng_state()))
            self.assertEqual(flags,[p.requires_grad for p in source.parameters()])
            current = Network(16,1)
            current.load_state_dict(trained.state_dict(),strict=True)
            if continued:
                for module in (current.tactics,current.turn_head,current.basics):
                    module.requires_grad_(False)
            target = torch.optim.AdamW(p for p in current.parameters() if p.requires_grad)
            target.load_state_dict(opt.state_dict())
            names = {p:k for k,p in trained.named_parameters()}
            order = [names[p] for p in opt.param_groups[0]["params"]]
            self.assertEqual(order,[k for k,p in current.named_parameters() if p.requires_grad])
            self.assertFalse(any(k.startswith(("finish_experts.","finishing.tokens.",
                                               "rule_adapter.reader.")) for k in order))
            self.assertTrue(any(k.startswith("finishing.policy.") for k in order))
            self.assertTrue(any(k.startswith("rule_adapter.policy.") for k in order))

    def test_unconfirmed_refinement_only_touches_ordinary_readout(self):
        net = course()
        before = deepcopy(net.state_dict())
        flags = [p.requires_grad for p in net.parameters()]
        ordinary = example(4,2)
        finishing = deepcopy(ordinary)
        finishing[0][0,2] = _tag("phase","main")
        finishing[0][1,0] = _tag("zone","context")
        finishing[1][1,0],finishing[1][1,7] = -1,0
        finishing[2][1,0] = _tag("action","attack")
        finishing[3][1,22] = 1
        old = infer(net,[finishing])[0][0]
        improve(net,[(finishing,1.)],seed=7,passes=2)
        self.assertTrue(all(torch.equal(t,before[k]) for k,t in net.state_dict().items()))
        improve(net,[(ordinary,1.),(finishing,-1.)],seed=7,passes=2)
        np.testing.assert_array_equal(old,infer(net,[finishing])[0][0])
        self.assertTrue(net.training)
        self.assertEqual(flags,[p.requires_grad for p in net.parameters()])
        changed = [k for k,t in net.state_dict().items() if not torch.equal(t,before[k])]
        self.assertTrue(changed)
        self.assertTrue(all(k.startswith(("action_input.","action_norm.","policy.")) for k in changed))

    def test_cached_course_and_trained_heads_follow_live_zero_life_route(self):
        original = course()
        with torch.no_grad():
            original.tactics.delta[-1].weight.normal_()
            original.finish_experts["tactics"].delta[-1].weight.normal_()
        before = deepcopy(original.state_dict())
        candidate = deepcopy(original)
        head = course_head(candidate,candidate=True).requires_grad_(True)
        rows = [window(life=1),window(life=0)]
        questions = [Question("lethal",1,i,0,p,np.array([1]),np.array([0]),[]) for i,p in enumerate(rows)]
        data = Collection("practice")
        data.groups["lethal",1] = questions
        cache_prior(original,data)
        def verify():
            raw = batch(questions,head)[0]
            for part,(p,_) in zip(raw.split(3),infer(candidate,rows),strict=True):
                np.testing.assert_allclose(part.detach().softmax(0).numpy(),p,atol=1.e-6)
        verify()
        opt = torch.optim.AdamW(head.parameters(),lr=.004)
        # With optimizer history in both arms, an ordinary-only batch must
        # leave the other head entirely unchanged, and vice versa.
        fit_step(head,opt,questions)
        verify()
        for i in (0,1):
            prior = infer(candidate,rows)
            fit_step(head,opt,[questions[i]])
            result = infer(candidate,rows)
            np.testing.assert_array_equal(prior[1-i][0],result[1-i][0])
            self.assertFalse(np.array_equal(prior[i][0],result[i][0]))
            verify()
        self.assertTrue(all(torch.equal(v,before[k]) for k,v in original.state_dict().items()))
        restored = course()
        course_head(restored,candidate=True).load_state_dict(head.state_dict(),strict=True)
        for name in ("tactics.","finish_experts.tactics."):
            self.assertTrue(all(torch.equal(v,restored.state_dict()[k]) for k,v in candidate.state_dict().items()
                                if k.startswith(name)))

    def test_course_can_add_missing_heads_to_an_already_split_candidate(self):
        source = Network(16,1)
        source.enable_basics()
        source.enable_finishing()
        source.separate_experts()
        candidate = deepcopy(source)
        self.assertIsNone(course_head(source))
        for turn in (True,False):
            course_head(candidate,turn=turn,candidate=True)
        self.assertEqual(set(source.finish_experts),{"basics"})
        self.assertEqual(set(candidate.finish_experts),{"basics","tactics","turn_head"})
        restored = Network(16,1)
        restored.load_state_dict(candidate.state_dict(),strict=True)
        for (p,_),(q,_) in zip(infer(source,[window(),window(life=1)]),
                              infer(restored,[window(),window(life=1)]),strict=True):
            np.testing.assert_array_equal(p,q)


if __name__=="__main__":
    unittest.main()
