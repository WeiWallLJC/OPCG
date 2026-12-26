"""Training and checkpoint isolation across the last-life boundary."""
from collections import deque
from copy import deepcopy
from types import SimpleNamespace
import unittest

import numpy as np
import torch

from learner.arena import Episode
from learner.consequences import Position
from learner.features import _tag
from learner.model import Network, _batch, _finishing_rows, finishing_window, infer, update
from test_network import example
from train import enable_finishing, learn_every_decision


def window(*, life=0, leader=True, phase="main", seed=47, size=3):
    si, sf, ai, af = example(5, size, seed)
    si[0, 2] = _tag("phase", phase)
    si[0, 0] = si[3, 0] = _tag("zone", "context")
    sf[0, 0], sf[3, 0], sf[3, 7] = 1, -1, life/5
    ai[0, 0], ai[1, 0], ai[2, 0] = (_tag("action", k) for k in ("end", "attack", "play"))
    af[1, 22] = leader
    deck = si[:2].copy(), sf[:2].copy()
    deck[1][:, 3] = 1.
    return Position((si, sf, ai, af), deck=deck)


def optimizer(model):
    return torch.optim.AdamW((p for p in model.parameters() if p.requires_grad), lr=.002)


class FinishingTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads, torch.get_num_threads())
        torch.set_num_threads(1)

    def setUp(self):
        torch.manual_seed(143)
        self.base = Network(16, 1)
        self.base.enable_deck()
        self.net = Network(16, 1)
        self.net.enable_deck()
        self.opt = optimizer(self.net)
        self.pos = window()
        self.ordinary = window(life=1)

    def activate(self):
        return enable_finishing(self.net, self.base.state_dict(), self.opt)

    def test_entire_window_from_verified_parent_actor_value_from_candidate(self):
        rows = [self.ordinary, self.pos, window(leader=False), window(seed=73, size=8),
                window(phase="counter")]
        self.assertEqual(list(map(finishing_window, rows)), [False, True, False, True, False])
        inputs, _ = _batch(rows, torch.device("cpu"))
        self.assertEqual(_finishing_rows(*inputs[:4], inputs[5]).tolist(), list(map(finishing_window, rows)))
        parent, old = infer(self.base, rows), infer(self.net, rows)
        self.assertTrue(self.activate())
        for pos, expected, before, result in zip(rows, parent, old, infer(self.net, rows), strict=True):
            np.testing.assert_allclose(result[0], expected[0] if finishing_window(pos) else before[0],
                                       atol=2e-6, rtol=0.)
            self.assertEqual(result[1], before[1])
        si, sf, ai, af = self.pos
        perm = [2, 0, 1]
        shuffled = Position((si, sf, ai[perm], af[perm]), deck=self.pos.deck)
        np.testing.assert_allclose(infer(self.net, [shuffled])[0][0], parent[1][0][perm], atol=2e-6)

    def test_worker_reuses_encoder_with_older_parent_deck_inputs(self):
        worker = Network(16, 1)
        legacy = Network(16, 1)
        for version in (None, False, True, None):
            parent = deepcopy(legacy)
            if version is not None:
                parent.enable_deck(stock=version)
            candidate = deepcopy(self.net)
            candidate.enable_finishing(parent.state_dict())
            worker.load_state_dict(candidate.state_dict())
            expected = infer(parent, [self.pos])[0][0]
            np.testing.assert_array_equal(infer(worker, [self.pos])[0][0], expected)

    def test_only_verified_rows_train_the_branch_even_with_adam_momentum(self):
        self.activate()
        good = np.array([0., 0., 1.], dtype=np.float32)
        bad = np.array([1., 0., 0.], dtype=np.float32)
        before = infer(self.net, [self.pos, self.ordinary])
        update(self.net, self.opt, [(self.pos, good, 1.)], independent_value=True, verified=[True])
        after = infer(self.net, [self.pos, self.ordinary])
        self.assertGreater(after[0][0][2], before[0][0][2])  # An alternative play can beat attacking.
        np.testing.assert_array_equal(after[1][0], before[1][0])
        branch = deepcopy(self.net.finishing.state_dict())
        for _ in range(3):
            update(self.net, self.opt, [(self.pos, bad, -1.), (self.ordinary, bad, -1.)],
                   independent_value=True, verified=[False, True])
        current = infer(self.net, [self.pos, self.ordinary])
        self.assertGreater(current[1][0][0], after[1][0][0])
        self.assertNotEqual(current[0][1], after[0][1])
        np.testing.assert_array_equal(current[0][0], after[0][0])
        for k, v in self.net.finishing.state_dict().items():
            self.assertTrue(torch.equal(v, branch[k]), k)

    def test_replay_and_unverified_repairs_cannot_restore_old_decisions(self):
        self.activate()
        bad = np.array([.99, .005, .005], dtype=np.float32)
        sample = (self.pos, bad, -1.)
        g = Episode(7, 0)
        g.samples = [sample]
        g.recoveries = [(0, 0, 1, 1.)]
        memory = deque([sample] * 8)
        bank = deque([((self.ordinary, bad, 1.), (0, 1, 1.))])
        before = infer(self.net, [self.pos])[0]
        stats = learn_every_decision(self.net, self.opt, memory, [g], np.random.default_rng(9),
                                     SimpleNamespace(batch_size=6, recheck_worlds=6, updates=3), bank)
        after = infer(self.net, [self.pos])[0]
        self.assertNotIn("recovery", stats)
        np.testing.assert_array_equal(before[0], after[0])
        self.assertNotEqual(before[1], after[1])

    def test_worker_reload_old_new_old_and_resume_preserves_optimizer_order(self):
        target = np.array([0., 1., 0.], dtype=np.float32)
        batch = [(self.ordinary, target, -1.), (self.pos, target, 1.)]
        update(self.net, self.opt, batch, independent_value=True)
        old = deepcopy(self.net.state_dict())
        legacy = infer(self.net, [self.pos])[0]
        rng = torch.get_rng_state()
        self.assertTrue(self.activate())
        self.assertFalse(self.activate())
        self.assertTrue(torch.equal(rng, torch.get_rng_state()))
        update(self.net, self.opt, batch, independent_value=True, verified=[True, True])
        state = deepcopy(self.net.state_dict())
        worker = Network(16, 1)
        rng = torch.get_rng_state()
        for weights in (old, state, old, state):
            worker.load_state_dict(weights)
            if weights is old:
                self.assertIsNone(worker.finishing)
                np.testing.assert_array_equal(infer(worker, [self.pos])[0][0], legacy[0])
        self.assertTrue(torch.equal(rng, torch.get_rng_state()))
        self.assertFalse(worker.finishing.tokens.weight.requires_grad)
        self.assertTrue(worker.finishing.action_input.weight.requires_grad)
        restored = optimizer(worker)
        restored.load_state_dict(deepcopy(self.opt.state_dict()))
        self.assertFalse(enable_finishing(worker, self.base.state_dict(), restored))
        for net, opt in ((self.net, self.opt), (worker, restored)):
            update(net, opt, batch, independent_value=True, verified=[True, True])
        for name, param in worker.state_dict().items():
            self.assertTrue(torch.equal(param, self.net.state_dict()[name]), name)


if __name__ == "__main__":
    unittest.main()
