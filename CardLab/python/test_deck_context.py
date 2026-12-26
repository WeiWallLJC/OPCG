"""Check composition inputs independently of win rate, legality and evidence gates."""
from collections import Counter, deque
from copy import deepcopy
import unittest

import numpy as np
import torch

from cardlab import Client
from deckstore import DeckStore
from learner.consequences import Position
from learner.features import encode
from learner.model import Network, infer, update
from learner.search import Point
from learner.storage import pack, unpack
from train import with_compositions


def twins(client):
    # One legal substitution, same leader, same 13 distinct card numbers.
    store = DeckStore()
    left, right = (store.load(k) for k in ("meta-op17-039", "meta-op09-042"))
    alternate = deepcopy(left)
    alternate["cards"][alternate["cards"].index("OP08-051")] = "OP17-042"
    def cards(row):
        return {k: row[k] for k in ("leader", "cards")}
    setups = [client.request("deckSetup", left=cards(row), right=cards(right))
              for row in (left, alternate)]
    for seed in range(78, 98):
        views = []
        for setup in setups:
            client.new("same", seed=seed, first=0, setup=setup)
            views.append(client.request("decision", game="same"))
            client.drop("same")
        if views[0]["me"]["hand"] == views[1]["me"]["hand"]:
            return views, setups
    raise AssertionError("No matched opening")


class DeckContext(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with Client() as c:
            cls.views, cls.setups = twins(c)
        cls.positions = list(map(encode, cls.views))
        threads = torch.get_num_threads()
        cls.addClassCleanup(torch.set_num_threads, threads)
        torch.set_num_threads(1)

    def test_pure_count_change_and_order_privacy(self):
        x, y = self.positions
        for a, b in zip(x, y, strict=True):
            np.testing.assert_array_equal(a, b)
        np.testing.assert_array_equal(x.deck[0], y.deck[0])
        self.assertEqual(np.abs(x.deck[1][:, :36] - y.deck[1][:, :36]).sum(), .5)
        self.assertTrue(np.all(x.deck[1][:, 36] == 1))
        self.assertTrue(np.any(x.deck[1][:, 38:40] != y.deck[1][:, 38:40]))
        self.assertEqual(x.deck[1][:, 3].sum()*4, 50)
        view = deepcopy(self.views[0])
        view["me"]["startingDeck"] = dict(reversed(view["me"]["startingDeck"].items()))
        # Extra definitions are not evidence of an opponent's build.
        view["cards"]["OP99-123"] = {"abilities": "do not read"}
        original, alternate = [Point.make("d", v, ([], []), v["cards"]) for v in self.views]
        same = Point.make("d", view, ([], []), view["cards"])
        self.assertEqual(original.information_key(), same.information_key())
        self.assertNotEqual(original.information_key(), alternate.information_key())
        for value in (0, -1, 1.5, True):
            broken = deepcopy(view)
            broken["me"]["startingDeck"]["OP17-042"] = value
            with self.assertRaises(ValueError):
                encode(broken)
        view["other"]["startingDeck"] = {"OP09-044": 4}
        with self.assertRaises(ValueError):
            encode(view)

    def test_compact_actor_matches_live_both_seats(self):
        setup = self.setups[0]
        catalog = {card["id"]: card for card in setup["cards"]}
        with Client() as client:
            for seat in (0, 1):
                client.new("p", seed=819, first=seat, setup=setup)
                compact = client.request("decision", game="p", compact=True)
                live = client.observe("p", seat)
                self.assertEqual(compact["actor"], seat)
                self.assertEqual(compact["me"]["startingDeck"], Counter(setup["decks"][seat]["cards"]))
                self.assertNotIn("startingDeck", compact["other"])
                a = Point.make("p", compact, ([], []), catalog).position
                b = encode(live)
                for i, j in zip((*a, *a.deck), (*b, *b.deck), strict=True):
                    np.testing.assert_array_equal(i, j)
                client.drop("p")

    def test_memory_and_ambiguous_legacy_rows(self):
        a, b = self.positions
        old = Position(tuple(a), a.facts)
        def row(p):
            return p, np.array([.5,.5], np.float32), 1.
        data = pack([row(a),row(b),row(a),row(old)])
        self.assertEqual(len(data[-1]["table"]), 2)
        memory = deque(unpack(data))
        self.assertIsNone(getattr(memory[-1][0], "deck", None))
        self.assertEqual(with_compositions(memory, deque(), self.setups), 1)
        self.assertEqual(len(memory), 3)
        for (p, _, _), expected in zip(memory, [a,b,a], strict=True):
            for actual, reference in zip(p.deck, expected.deck, strict=True):
                np.testing.assert_array_equal(actual, reference)
        bank = deque([(row(old), (0,1,1.))])
        self.assertEqual(with_compositions(deque(), bank, self.setups[:1]), 0)
        np.testing.assert_array_equal(bank[0][0][0].deck[1][:,:36], a.deck[1][:,:36])
        self.assertTrue(np.all(bank[0][0][0].deck[1][:,36:] == 0))
        data[-1]["indices"][0] = 17
        with self.assertRaises(ValueError):
            unpack(data)

    def test_count_only_separability_and_legacy_weights(self):
        # Opposite artificial labels test the wiring only. They never go into a
        # real training run and do not prescribe which opening to keep.
        torch.manual_seed(8)
        net = Network(width=32, layers=1)
        legacy = deepcopy(net.state_dict())
        net.requires_grad_(False)
        a, b = self.positions
        baseline = infer(net, [a, b])
        net.enable_deck()
        for (p, v), (q, w) in zip(baseline, infer(net, [a, b]), strict=True):
            np.testing.assert_array_equal(p, q)
            self.assertEqual(v, w)
        with self.assertRaises(ValueError):
            infer(net, [tuple(a)])
        opt = torch.optim.Adam(net.deck_reader.parameters(), lr=.01)
        for _ in range(45):
            update(net, opt, [(a, [1.,0.], 1.), (b, [0.,1.], -1.)], independent_value=True)
        (pa, va), (pb, vb) = infer(net, [a,b])
        self.assertGreater(float(pa[0] - pb[0]), .2)
        self.assertGreater(va, vb)
        restored = Network(width=32, layers=1)
        restored.load_state_dict(net.state_dict())
        np.testing.assert_allclose(infer(restored,[a])[0][0], pa, atol=1.e-5)
        restored.load_state_dict(legacy)
        self.assertIsNone(restored.deck_reader)
        np.testing.assert_array_equal(infer(restored,[a,b])[0][0],baseline[0][0])
