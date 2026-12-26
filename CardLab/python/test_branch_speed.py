"""Equivalence tests for the frozen, simultaneous rollout path."""
from copy import deepcopy
import gc
import unittest
from unittest.mock import patch

import torch

from cardlab import Client
from learner.model import Network, infer, _batch, scores
from learner.search import BranchBatch, Point
from learner.selection import Selector


class BranchSelection(unittest.TestCase):
    def test_same_bucket_is_not_same_decision(self):
        normal = Selector()
        branch = Selector(branch=True)
        base = dict(turn=1, actor=0, phase="main", me={"life": 4}, other={})
        actions = [dict(key="a", donIds=[1]), dict(key="b"), dict(key="c")]
        changed = deepcopy(actions)
        changed[0]["donIds"] = [2]
        for revision, extra, moves, expected in [
                (1, {}, actions, 0), (1, {}, actions, 0),
                (2, {}, changed, 0), (3, dict(me={"life": 3}), actions, 0),
                (4, dict(choiceFacts={"a": {"cost": 1}}), actions, 0),
                (5, {}, actions, 1), (6, {}, actions, 2), (7, {}, actions, 0),
                (8, dict(turn=2), actions, 0)]:
            v = dict(base, revision=revision, **extra)
            for guard in normal, branch:
                self.assertEqual(guard.choose(deepcopy(v), deepcopy(moves), [3, 2, 1]), expected)
        sibling = branch.sibling(0, 1)
        self.assertEqual(branch.choose(dict(v, revision=9), actions, [3, 2, 1]), 1)
        self.assertEqual(sibling.choose(dict(v, revision=9), actions, [3, 2, 1]), 0)

    def test_non_repeating_windows_do_not_serialize(self):
        guard = Selector(branch=True)
        with patch("learner.selection._fingerprint", side_effect=AssertionError):
            for i in range(5):
                view = dict(turn=1, actor=0, phase="main", revision=i, me={"activeDon": i})
                self.assertEqual(guard.choose(view, [{"key":"a"}, {"key":"b"}], [1, 0]), 0)


class BranchFeatures(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with Client() as client:
            client.new("real", 4, sample="st01")
            cls.catalog = {c["id"]:c for c in client.replay("real")["setup"]["cards"]}
            cls.view = client.request("decision", game="real", compact=True)

    def test_shared_inputs_local_history_and_private_fields(self):
        batch = BranchBatch(self.catalog)
        a = batch.point("a", self.view, ([], []))
        private = dict(type="privateDraw", seat=1, card="ST02-003", audience=1)
        b = batch.point("b", deepcopy(self.view), ([], [private]))
        self.assertIs(a.position, b.position)
        self.assertEqual(b.step(0)["game"], "b")
        self.assertEqual(a.history, ([], []))
        self.assertEqual(b.history[1], [private])
        with self.assertRaises(ValueError):
            batch.point("bad", self.view, ([private], []))
        with self.assertRaises(ValueError):
            batch.point("bad", dict(self.view, other=dict(self.view["other"], hand=[])), ([], []))
        c = batch.point("c", self.view, ([dict(type="draw", seat=0)], []))
        self.assertIsNot(a.position, c.position)
        d = batch.point("d", dict(self.view, actions=self.view["actions"][::-1]), c.history)
        self.assertIsNot(c.position, d.position)

    def test_frozen_batch_matches_unoptimized_graph_and_preserves_rows(self):
        net = Network()
        net.enable_basics()
        net.enable_tactics()
        net.enable_deck()
        net.eval()
        batch = BranchBatch(self.catalog)
        positions = [batch.point(str(i), self.view, ([], [])).position for i in range(4)]
        self.assertIs(positions[0], positions[3])
        # No inference shortcuts in this reference call. Keep the identical
        # transformer path by disabling gradients in both executions.
        with torch.no_grad():
            inputs, lengths = _batch(positions, torch.device("cpu"))
            logits, values = scores(net, inputs, positions, lengths)
        with patch.object(net.tactics.action, "forward", side_effect=AssertionError):
            outputs = infer(net, positions)
        self.assertEqual(len(outputs), len(positions))
        for i, (policy, value) in enumerate(outputs):
            self.assertEqual(policy.tobytes(), logits.softmax(1)[i].numpy().tobytes())
            self.assertEqual(value, float(values[i]))
        self.assertIsNot(outputs[0][0], outputs[-1][0])


class WorkerState(unittest.TestCase):
    def test_failed_review_restores_collection_before_another_task(self):
        from learner import workers
        initial = gc.isenabled()
        self.addCleanup(gc.enable if initial else gc.disable)

        def fail(*_):
            self.assertFalse(gc.isenabled())
            raise RuntimeError("interrupted")

        with patch.object(workers, "_model", create=True), patch("learner.distributed.review", fail):
            for enabled in (True, False):
                (gc.enable if enabled else gc.disable)()
                with self.assertRaisesRegex(RuntimeError, "interrupted"):
                    workers._part("review", {})
                self.assertEqual(gc.isenabled(), enabled)


if __name__ == "__main__":
    unittest.main()
