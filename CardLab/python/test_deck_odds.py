"""Check draw odds from actor projections without reading a simulator state."""
from collections import Counter
from itertools import permutations
from random import Random
import unittest

from cardlab import Client
from learner.deck_odds import deck_odds, hit_probability


def view(start, count, life=0, **zones):
    me = dict(seat=0, startingDeck=dict(Counter(start)), deckCount=count, life=life,
              hand=[], trash=[], board=[], knownLife=[])
    me.update(zones)
    return {"seat": 0, "me": me}


class DeckOdds(unittest.TestCase):
    def test_hidden_life_and_short_pile(self):
        obs = view("ABBB", 2, 2)
        a = deck_odds(obs)["A"]
        self.assertEqual((a.unknown, a.pool_size, a.draw, a.top5), (1, 4, .25, .5))
        self.assertEqual(hit_probability(obs, ["A", "A"], 100), .5)
        self.assertEqual(hit_probability(obs, (), 5), 0)
        self.assertEqual(hit_probability(obs, ["A", "B"], 0), 0)
        self.assertEqual(hit_probability(obs, ["A", "B"], 1), 1)
        self.assertEqual(hit_probability(obs, ["not-in-deck"], 1), 0)
        for bad in (-1, 2.5, True):
            with self.assertRaises(ValueError):
                hit_probability(obs, ["A"], bad)
        empty = deck_odds(view("A", 0, 1))["A"]
        self.assertEqual((empty.draw, empty.top5), (0., 0.))

    def test_disjoint_zones_during_search_and_trigger(self):
        obs = view("AAAAAAABBBBBBBCCCC", 7, 4,
                   hand=["A", "B"], shownHand=["A"], leader={"id": "LEADER"},
                   board=[{"id": "B"}, {"id": "A"}], stage={"id": "A"},
                   trash=["B"], viewed="C", viewedPublic=True,
                   knownLife=[{"position": 1, "id": "C"}, {"position": 3, "id": "B"}],
                   inspectedLife={"seat": 0, "id": "C"},
                   publicTop="A", knownTop=["A"], search=["A", "B", "B"],
                   knownBottom=["C", "A"])
        obs["pending"] = [{"id": "B", "owner": 0}]
        obs["events"] = [{"type": "counterEvent", "card": "B"}]
        odds = deck_odds(obs)
        self.assertEqual(set(odds), {"A", "B", "C"})
        a, b, c = odds["A"], odds["B"], odds["C"]
        self.assertEqual((a.held, a.board, a.top, a.bottom, a.unknown), (1, 2, 1, 1, 2))
        self.assertEqual((b.life, b.trash, b.top, b.unknown), (1, 1, 2, 1))
        self.assertEqual((c.life, c.viewed, c.bottom, c.unknown), (1, 1, 1, 1))
        self.assertEqual((a.draw, b.draw, b.top5, c.top5), (1., 0., 1., .5))
        self.assertEqual(hit_probability(obs, ["C"], 6), 1)
        obs["me"]["inspectedLife"] = {"seat": 1, "id": "RIVAL"}
        self.assertEqual(deck_odds(obs), odds)

    def test_enumerate_without_replacement(self):
        # Four random draw positions, two hidden Life positions, both ends fixed.
        obs = view("XAABBCDY", 6, 2, knownTop=["X"], knownBottom=["Y"])
        worlds = ["X" + "".join(p) + "Y" for p in permutations("AABBCD", 4)]
        for targets in ("AB", "B", "XYZ", "YC", "CD"):
            for n in range(9):
                rate = sum(bool(set(p[:n]) & set(targets)) for p in worlds) / len(worlds)
                self.assertAlmostEqual(hit_probability(obs, set(targets), n), rate)

    def test_whole_deck_search_is_a_multiset(self):
        obs = view("AABBBCCD", 6, 2, search=list("ABBBCC"), deckSearch=True)
        odds = deck_odds(obs)
        self.assertAlmostEqual(odds["A"].draw, 1 / 6)
        self.assertAlmostEqual(odds["A"].top5, 5 / 6)
        self.assertEqual((odds["D"].unknown, odds["D"].draw), (0, 0.))
        obs["me"]["search"].reverse()
        self.assertEqual(odds, deck_odds(obs))
        obs["me"].update(knownTop=["C"], knownBottom=["B"])
        fixed = deck_odds(obs)
        self.assertEqual((fixed["C"].draw, fixed["C"].unknown, fixed["B"].unknown), (1., 1, 2))
        self.assertEqual(hit_probability(obs, ["A", "B"], 2), .75)

    def test_top_bottom_and_search_overlap(self):
        obs = view("ABCD", 4, search=list("AB"), knownTop=list("ABC"), knownBottom=list("BCD"))
        odds = deck_odds(obs)
        self.assertEqual((odds["C"].top, odds["C"].bottom, odds["D"].bottom), (1, 0, 1))
        self.assertEqual(sum(o.unknown for o in odds.values()), 0)
        obs = view("ABCD", 4, knownBottom=list("BCAD"))
        self.assertEqual(deck_odds(obs)["B"].draw, 1.)
        self.assertEqual(hit_probability(obs, "A", 2), 0.)
        self.assertEqual(hit_probability(obs, "A", 3), 1.)

    def test_insufficient_or_conflicting_evidence(self):
        for obs in ({"me": {}}, {"seat": -1, "me": view("AB", 2)["me"]},
                    view("AB", 2, hand=["B"]), view("AB", 1, hand=["C"]),
                    view("AB", 2, publicTop="A", search=["B"]),
                    view("AB", 2, knownTop=["A"], knownBottom=["B", "A"]),
                    view("AB", 2, knownTop=["A", "A"]),
                    view("AB", 2, deckSearch=True, search=["A"]),
                    view("ABC", 2, 1, deckSearch=True, search=["A", "A"]),
                    view("ABC", 2, 1, knownLife=[{"position": 2, "id": "C"}])):
            with self.subTest(obs=obs):
                self.assertEqual(deck_odds(obs), {})
                self.assertIsNone(hit_probability(obs, ["A"], 1))

    def test_only_owner_observation_used(self):
        class OwnOnly(dict):
            def __getitem__(self, key):
                if key in {"other", "privateState", "cards", "draw", "setup", "replay"}:
                    raise AssertionError("Unexpected access: " + key)
                return super().__getitem__(key)

            def get(self, key, default=None):
                return self[key] if key in self else default

        obs = OwnOnly(view("AAAB", 3, 1), other={}, cards={}, privateState={}, setup={}, replay={})
        obs["me"] = OwnOnly(obs["me"], draw=["B", "A", "A"])
        self.assertEqual(deck_odds(obs)["B"].draw, .25)
        self.assertEqual(hit_probability(obs, ["B"], 1), .25)

    def test_live_compact_games(self):
        windows = set()
        with Client() as client:
            for sample in ("ace", "st07"):
                client.new("g", seed=43, sample=sample)
                obs = client.request("decision", game="g", compact=True)
                rng = Random(144)
                while "me" in obs:
                    me = obs["me"]
                    odds = deck_odds(obs)
                    self.assertEqual(set(odds), set(me["startingDeck"]))
                    self.assertAlmostEqual(sum(o.draw for o in odds.values()), float(me["deckCount"] > 0))
                    self.assertEqual(sum(o.held for o in odds.values()), me["handCount"])
                    if obs["revision"] == 0:
                        self.assertEqual(odds, deck_odds(client.observe("g", obs["seat"])))
                    for key in ("knownBottom", "search", "stage", "viewed", "inspectedLife"):
                        if me.get(key):
                            windows.add(key)
                    if me.get("search") and not me.get("deckSearch"):
                        self.assertEqual(odds[me["search"][0]].draw, 1)
                    obs = client.request("act", game="g", seat=obs["seat"], revision=obs["revision"],
                                         key=rng.choice(obs["actions"])["key"], compact=True)
                client.drop("g")
        self.assertEqual(windows, {"knownBottom", "search", "stage", "viewed", "inspectedLife"})


if __name__ == "__main__":
    unittest.main()
