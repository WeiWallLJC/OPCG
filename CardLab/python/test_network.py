"""Numerical tests independent of any game strategy or deck."""
import unittest

import numpy as np
import torch

from learner.features import ACTION_DIM, STATE_DIM, TOKEN_FIELDS
from learner.model import Network, infer, update


def example(states, actions, seed=33):
    rng = np.random.default_rng(seed)
    return (rng.integers(1, 200, (states, TOKEN_FIELDS), np.int32),
            rng.standard_normal((states, STATE_DIM), np.float32),
            rng.integers(1, 200, (actions, TOKEN_FIELDS), np.int32),
            rng.standard_normal((actions, ACTION_DIM), np.float32))


class NetworkTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        threads = torch.get_num_threads()
        cls.addClassCleanup(torch.set_num_threads, threads)
        torch.set_num_threads(1)

    def setUp(self):
        torch.manual_seed(378)
        self.net = Network(width=16, layers=1)
        self.opt = torch.optim.AdamW(self.net.parameters(), lr=.005)
        self.pos = example(4, 3)
        self.forced = example(13, 1, seed=10)

    def test_ragged_batch_matches_independent_inference(self):
        positions = [self.pos, self.forced, example(7, 1537)]
        outputs = infer(self.net, positions)
        self.assertTrue(self.net.training)
        self.assertEqual(len(outputs), 3)
        self.net.eval()
        for pos, (p, v) in zip(positions, outputs):
            self.assertEqual(len(p), len(pos[2]))
            np.testing.assert_allclose(p.sum(), 1., atol=1e-6)
            self.assertTrue((p >= 0).all() and -1 <= v <= 1)
            (solo, score), = infer(self.net, [pos])
            np.testing.assert_allclose(p, solo, atol=1e-6)
            self.assertAlmostEqual(v, score, places=5)
        self.assertFalse(self.net.training)
        self.assertEqual(infer(self.net, []), [])

    def test_permuting_legal_rows_permutes_policy(self):
        si, sf, ai, af = self.pos
        (p, v), (q, w) = infer(self.net, [self.pos, (si, sf, ai[::-1], af[::-1])])
        np.testing.assert_allclose(p, q[::-1], atol=1e-6)
        self.assertAlmostEqual(v, w, delta=1e-6)

    def test_soft_targets_and_forced_decisions(self):
        (p, v), (_, w) = infer(self.net, [self.pos, self.forced])
        y = np.array([.7, 0, .3], np.float32)
        result = update(self.net, self.opt, [(self.pos, y, 1.), (self.forced, [1], -1.)])
        self.assertAlmostEqual(result["policy_loss"], -y @ np.log(p), places=5)
        self.assertAlmostEqual(result["value_loss"], ((1-v)**2 + (-1-w)**2)/2, places=5)
        self.assertTrue(np.isfinite(result["grad_norm"]) and result["grad_norm"] > 0)
        norm = sum(x.grad.square().sum().item() for x in self.net.parameters() if x.grad is not None)
        self.assertLessEqual(norm, 1.00001)
        forced_only = update(self.net, self.opt, [(self.forced, [1], .5)])
        self.assertEqual(forced_only["policy_loss"], 0)
        self.assertTrue(np.isfinite(list(forced_only.values())).all())

    def test_bad_inputs(self):
        for y, z in (([1], 1), ([1, 1, 1], 1), ([1, -.1, .1], 0), ([1, 0, 0], 2),
                     ([1, 0, 0], np.nan), ([np.nan, .4, .6], 1)):
            with self.assertRaises(ValueError):
                update(self.net, self.opt, [(self.pos, y, z)])
        with self.assertRaises(ValueError):
            infer(self.net, [example(1, 0)])
        self.pos[1][0, 0] = np.inf
        with self.assertRaises(ValueError):
            infer(self.net, [self.pos])

    def test_both_heads_learn_opposing_targets_for_the_same_actions(self):
        # Sanity check for gradient flow and dependence on the state. The
        # synthetic targets deliberately make no claim about playing strength.
        second = (*example(4, 3, seed=9)[:2], *self.pos[2:])
        for _ in range(32):
            update(self.net, self.opt, [(self.pos, [1, 0, 0], 1), (second, [0, 1, 0], -1)])
        (p, v), (q, w) = infer(self.net, [self.pos, second])
        self.assertGreater(min(p[0], q[1], v, -w), .8)

    @unittest.skipUnless(torch.cuda.is_available(), "CUDA unavailable")
    def test_cuda(self):
        net = self.net.cuda()
        opt = torch.optim.AdamW(net.parameters())
        result = update(net, opt, [(self.pos, [.2, .5, .3], 1), (self.forced, [1], -1)])
        self.assertTrue(np.isfinite(list(result.values())).all())
        for p, v in infer(net, [self.pos, self.forced]):
            np.testing.assert_allclose(p.sum(), 1., atol=1e-6)
            self.assertTrue(-1 <= v <= 1)


if __name__ == "__main__":
    unittest.main()
