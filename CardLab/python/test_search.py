"""Search contracts with a uniform NumPy policy and the local referee."""
import unittest
from unittest.mock import patch

import numpy as np

from cardlab import Client, EngineError, ProtocolError, don_combinations
from learner.search import Node, Point, Tree, advance_history, alternatives, backup, search


def uniform(positions):
    # A fixed, nonzero value makes a flipped perspective observable.
    return [(np.full(len(ai), 1 / len(ai)), .25) for _, _, ai, _ in positions]


def tree(point):
    return Tree.start(point, *uniform([point.position])[0], np.random.default_rng(91))


class SelectionTests(unittest.TestCase):
    def test_backup_uses_actor_even_after_consecutive_choices(self):
        actors = [0, 0, 1, 1, 0]
        path = [(Node(np.array([.5, .5]), 0.), 1, actor) for actor in actors]
        backup(path, seat=1, score=.75)
        for node, _, actor in path:
            np.testing.assert_array_equal(node.visits, [0, 1])
            np.testing.assert_array_equal(node.returns, [0, .75 if actor == 1 else -.75])
        backup(path, seat=0, score=1.)
        for node, _, actor in path:
            np.testing.assert_array_equal(node.visits, [0, 2])
            np.testing.assert_array_equal(node.returns, [0, .25 if actor == 0 else -.25])
            self.assertAlmostEqual(node.policy().sum(), 1.)

    def test_return_payments_keep_distinct_hosts_and_frozen_don(self):
        tokens = [dict(uid=i, zone="attached" if host > 0 else "rested", target=host,
                       frozen=i == 5) for i, host in enumerate([7, 7, 9, -1, -1], 1)]
        move = dict(key="return", don=dict(zone="field", destination="deck",
                                          count=2, eligible=[1, 2, 3, 4, 5]))
        obs = dict(me=dict(don=tokens), other={}, actions=[move, dict(key="end")])
        self.assertEqual(len(list(don_combinations(move))), 10)
        self.assertEqual([m.get("donIds") for m in alternatives(obs)],
                         [[1, 2], [1, 3], [1, 4], [1, 5], [3, 4], [3, 5], [4, 5], None])
        self.assertNotIn("donIds", move)
        with self.assertRaises(ProtocolError):
            list(don_combinations(dict(don=dict(move["don"], zone="cost"))))


class SearchTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        c = cls.host = Client()
        cls.addClassCleanup(c.close)
        c.new("real", 4, sample="st01")
        # Same open lists and actor observation, different real opponent hand.
        cfg = c.replay("real")["setup"]
        cfg["decks"][1]["cards"].reverse()
        c.new("permuted", 4, setup=cfg)
        cls.catalog = {card["id"]: card for card in cfg["cards"]}

    def point(self, game="real", history=None):
        view = self.host.request("decision", game=game, compact=True)
        return Point.make(game, view, history or ([], []), self.catalog)

    def test_private_history_follows_seat(self):
        view = self.point().view
        self.assertEqual(view["actor"], 0)
        public = dict(type="draw", seat=0, audience=-1)
        mine = dict(type="privateDraw", seat=0, card="ST01-004", audience=0)
        theirs = dict(type="privateDraw", seat=1, card="ST02-003", audience=1)
        history = advance_history(([], []), dict(events=[public, mine, theirs]))
        self.assertEqual(history, ([public, mine], [public, theirs]))
        key = self.point(history=history).information_key()
        self.assertEqual(key, self.point(history=([public, mine], [])).information_key())
        self.assertNotEqual(key, self.point(history=([public], [theirs])).information_key())
        with self.assertRaises(ValueError):
            self.point(history=([theirs], []))
        with self.assertRaisesRegex(RuntimeError, "No legal actions"):
            Point.make("real", self.host.observe("real", 1), history, self.catalog)
        with self.assertRaises(ValueError):
            Point.make("real", dict(view, other=dict(view["other"], hand=["ST02-003"])),
                       history, self.catalog)

    def test_opponent_leaf_value_is_negated(self):
        t = tree(self.point())
        # Both mulligan actions pass the decision to seat 1.
        search(self.host, [t], self.catalog, uniform, simulations=4, depth=1, rollout_weight=0.)
        self.assertEqual(t.root.visits.sum(), 4)
        self.assertTrue((t.root.visits > 0).all())
        np.testing.assert_allclose(t.root.returns, -.25 * t.root.visits)

    def test_rollout_mixes_winner_and_opponent_evaluation(self):
        c = self.host
        t = tree(self.point())
        winners = []
        original = c.batch

        def run(requests):
            replies = original(requests)
            winners.extend(reply["winner"] for req, reply in zip(requests, replies, strict=True)
                           if req["op"] == "playout")
            return replies

        with patch.object(c, "batch", side_effect=run):
            search(c, [t], self.catalog, uniform, simulations=4, depth=1, rollout_weight=.75)
        self.assertEqual(len(winners), 4)
        expected = sum(-.25 * .25 + .75 * (1 if winner == 0 else -1) for winner in winners)
        self.assertAlmostEqual(t.root.returns.sum(), expected)

    def test_batched_search_independent_of_real_hidden_cards(self):
        c = self.host
        games = ["real", "permuted"]
        before = [c.replay(g) for g in games]
        self.assertNotEqual(*(c.observe(g, 1)["me"]["hand"] for g in games))
        trees = [tree(self.point(g)) for g in games]
        self.assertEqual(*(t.point.information_key() for t in trees))
        batches = []

        def predict(positions):
            self.assertEqual(len(positions), 2)
            for a, b in zip(*positions, strict=True):
                np.testing.assert_array_equal(a, b)
            batches.append(len(positions))
            return uniform(positions)

        with patch.object(c, "batch", wraps=c.batch) as spy:
            search(c, trees, self.catalog, predict, simulations=6, depth=3, rollout_weight=.5)
        requests = [request for call in spy.call_args_list for request in call.args[0]]
        self.assertEqual({r["op"] for r in requests}, {"sampledFork", "act", "playout", "drop"})
        samples = [r for r in requests if r["op"] == "sampledFork"]
        self.assertEqual(len(samples), 12)
        self.assertEqual(len({s["seed"] for s in samples}), 6)
        self.assertTrue(batches)
        self.assertEqual(trees[0].root.visits.sum(), 6)
        np.testing.assert_array_equal(*(t.root.visits for t in trees))
        np.testing.assert_array_equal(*(t.root.returns for t in trees))
        self.assertEqual([c.replay(g) for g in games], before)
        for name in {s["to"] for s in samples}:
            with self.assertRaises(EngineError) as error:
                c.status(name)
            self.assertEqual(error.exception.code, "gameNotFound")

    def test_failed_prediction_cleans_up_without_touching_named_game(self):
        c = self.host
        # Even names used by older search workers are valid public handles.
        c.fork("real", "tree0")
        self.addCleanup(c.drop, "tree0")
        before = c.replay("tree0")

        def fail(_):
            raise RuntimeError("inference failed")

        with patch.object(c, "batch", wraps=c.batch) as spy:
            with self.assertRaisesRegex(RuntimeError, "inference failed"):
                search(c, [tree(self.point("tree0"))], self.catalog, fail, 1, 1, 0.)
        self.assertEqual(c.replay("tree0"), before)
        branch = next(r["to"] for call in spy.call_args_list for r in call.args[0] if r["op"] == "sampledFork")
        with self.assertRaises(EngineError) as error:
            c.status(branch)
        self.assertEqual(error.exception.code, "gameNotFound")

    def test_arlong_offers_opponents_active_and_rested_don(self):
        c = self.host
        green = [f"ST02-{n:03d}" for n in range(2, 14) for _ in range(4)]
        red = [f"ST01-{n:03d}" for n in range(2, 15) for _ in range(4)]
        cfg = c.request("deckSetup", left=dict(leader="ST02-001", cards=["OP15-023"]*4 + green[:46]),
                        right=dict(leader="ST01-001", cards=red[:50]))
        catalog = {card["id"]: card for card in cfg["cards"]}
        c.new("arlong", 6, setup=cfg)
        self.addCleanup(c.drop, "arlong")
        view = c.request("decision", game="arlong", compact=True)
        for kind, card in [("keep", ""), ("keep", ""), ("end", ""), ("end", ""), ("end", ""),
                           ("play", "ST01-004"), ("end", ""), ("play", "OP15-023"),
                           ("activate", "OP15-023"), ("giveDon", "")]:
            action = next(a for a in view["actions"] if a["kind"] == kind and card in a["label"])
            view = c.request("act", game="arlong", revision=view["revision"], seat=view["actor"],
                             key=action["key"], compact=True)
        point = Point.make("arlong", view, ([], []), catalog)
        target = view["other"]["leader"]["uid"]
        action = next(a for a in view["actions"] if a["target"] == target)
        self.assertEqual(action["don"]["zone"], "cost")
        self.assertEqual(list(don_combinations(action)), [[12], [13], [14]])
        choices = [i for i, m in enumerate(point.moves) if m["key"] == action["key"]]
        self.assertEqual([point.moves[i]["donIds"] for i in choices], [[12], [13]])
        for i in choices:
            request = point.step(i)
            result = c.request(**request)
            attached = [d["uid"] for d in result["other"]["don"]
                        if d["zone"] == "attached" and d["target"] == target]
            self.assertEqual(attached, request["donIds"])
            c.undo("arlong")
        t = tree(point)
        search(c, [t], catalog, uniform, simulations=4, depth=1, rollout_weight=0.)
        np.testing.assert_allclose(t.root.returns, .25 * t.root.visits)
        search(c, [t], catalog, uniform, simulations=10, depth=3, rollout_weight=.5)
        self.assertGreater(t.deepest, 1)
        self.assertEqual(t.root.visits.sum(), 14)
        self.assertEqual(c.request("decision", game="arlong", compact=True), view)


if __name__ == "__main__":
    unittest.main()
