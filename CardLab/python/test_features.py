"""Visibility, alignment and arithmetic regression tests for the actor encoder."""
from copy import deepcopy
import unittest

import numpy as np

from cardlab import Client, ROOT
from learner.features import (ACTION_DIM, HISTORY, STATE_DIM, TOKEN_FIELDS, VOCAB,
                              _card_id, _tag, encode)


class Features(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with Client() as c:
            state = c.new("features", 121, sample="st01")
            cls.initial = c.observe("features", state["actor"])

    def setUp(self):
        self.o = deepcopy(self.initial)
        self.me, self.other = self.o["me"], self.o["other"]

    def test_catalogue(self):
        ids = [line.split("\t")[0] for line in
               (ROOT/"inputs"/"review.tsv").read_text(encoding="utf-8-sig").splitlines() if line]
        indexes = set(map(_card_id, ids))
        self.assertGreater(len(indexes), 3000)
        self.assertEqual(len(indexes), len(ids))
        self.assertGreater(min(indexes), 0)
        self.assertLess(max(indexes), 8192)

    def test_shape_order_and_alignment(self):
        si, sf, ai, af = encode(self.o)
        self.assertEqual(si.shape, (len(sf), TOKEN_FIELDS))
        self.assertEqual(sf.shape[1], STATE_DIM)
        self.assertEqual(ai.shape, (len(self.o["actions"]), TOKEN_FIELDS))
        self.assertEqual(af.shape, (len(ai), ACTION_DIM))
        for ids, nums in ((si, sf), (ai, af)):
            self.assertEqual(ids.dtype, np.int32)
            self.assertEqual(nums.dtype, np.float32)
            self.assertTrue(np.isfinite(nums).all())
            self.assertTrue(((ids >= 0) & (ids < VOCAB)).all())
        self.o["actions"].reverse()
        for actual, expected in zip(encode(self.o), (si, sf, ai[::-1], af[::-1])):
            np.testing.assert_array_equal(actual, expected)

    def test_reject_non_actor_and_mixed_private_events(self):
        event = dict(self.o["events"][0], audience=self.other["seat"])
        for override in ({"audience": "judge"}, {"seat": self.other["seat"]},
                         {"actor": self.other["seat"]}, {"actions": []},
                         {"other": dict(self.other, hand=[])}, {"events": [event]}):
            with self.assertRaises(ValueError):
                encode(dict(self.o, **override))
        with self.assertRaises(ValueError):
            encode(self.o, [event])

    def test_unknown_information_and_labels_do_not_change_inputs(self):
        baseline = encode(self.o)
        self.o.update(seed=999, outcome=1, revision=9999)
        self.o["cards"]["OP01-001"] = {"abilities": "must never be read"}
        for card in self.o["cards"].values():
            card.pop("description", None)
        for actual, expected in zip(encode(self.o), baseline):
            np.testing.assert_array_equal(actual, expected)

    def test_visible_definitions_and_dynamic_stats(self):
        si, sf, *_ = encode(self.o)
        cid = self.me["hand"][0]
        card = self.o["cards"][cid]
        card["traits"] = ["changed"]
        card["abilities"] = [{"op": "draw", "when": "main"}]
        card["power"] = 9999
        self.me["handCosts"][0] = 7
        self.me["handCounters"][0] = 2000
        si2, sf2, *_ = encode(self.o)
        i = np.flatnonzero(si[:, 0] == _tag("zone", "hand"))[0]
        self.assertFalse(np.array_equal(si[i], si2[i]))
        self.assertFalse(np.array_equal(sf[i], sf2[i]))
        np.testing.assert_allclose(sf2[i, [6, 7, 10]], [.7, 1., .9999])
        for actual, expected in zip(encode(self.initial), (si, sf)):
            np.testing.assert_array_equal(actual, expected)

    def test_public_zones_and_bounded_history(self):
        cid = self.me["hand"][0]
        self.other.update(life=3, knownLife=[dict(id=cid, faceUp=True, isPublic=True, position=2)],
                          knownTop=[cid], trash=[cid, cid], activeDon=3, totalDon=3)
        prior = [self.o["events"][0]] * (HISTORY + 5)
        si, sf, *_ = encode(self.o, prior)
        self.assertEqual(np.sum(si[:, 0] == _tag("zone", "event")), HISTORY)
        for zone in ("trash", "life", "knownTop"):
            i, = np.flatnonzero(si[:, 0] == _tag("zone", zone))
            self.assertEqual(si[i, 1], _card_id(cid))
            self.assertEqual(sf[i, 0], -1)
            self.assertEqual(sf[i, 3], .5 if zone == "trash" else .25)
        rival = (si[:, 0] == _tag("zone", "context")) & (sf[:, 0] == -1)
        np.testing.assert_allclose(sf[rival, 14], [.3])

    def test_ordering_rival_life_and_blind_slots(self):
        mine, theirs = self.me["hand"][:2]
        for side, cid in ((self.me, mine), (self.other, theirs)):
            side.update(life=1, knownLife=[dict(id=cid, faceUp=False, isPublic=False, position=1)])
        self.me["search"] = self.me["hand"]
        self.o["actions"] = [
            dict(kind="orderLife", amount=1, label="第 1 张 " + theirs),
            dict(kind="revealEnemy", targets=[1, 2]),
            dict(kind="orderTop", targets=[1, 2, 3, 4, 5]),
            dict(kind="orderTop", targets=[1, 2, 3, 5, 4]),
            dict(kind="restMixed", targets=[self.other["leader"]["uid"], -12])]
        ai, af = encode(self.o)[2:]
        self.assertEqual(ai[0, 3], _card_id(theirs))
        np.testing.assert_array_equal(ai[1, 3:6], 0)
        self.assertFalse(np.array_equal(af[2], af[3]))
        self.assertEqual(af[-1, 54], -1)

    def test_legal_combat_options_remain_unfiltered(self):
        mine, theirs = self.me["leader"], self.other["leader"]
        self.o["actions"] = [dict(kind="attack", source=mine["uid"], target=theirs["uid"])]
        for power, hits in ((2000, 0), (5000, 1), (6000, 1)):
            mine["power"] = power
            row, = encode(self.o)[3]
            self.assertEqual(row[35], hits)
        self.o.update(phase="counter", battle=dict(attacker=theirs["uid"], target=mine["uid"],
                                                    attackPower=5000, defensePower=5000))
        self.o["actions"] = [dict(kind="counter", hand=2, target=mine["uid"], amount=x)
                             for x in (1000, 2000)] + [dict(kind="pass")]
        rows = encode(self.o)[3]
        np.testing.assert_allclose(rows[:, 37:40], [[.2, .2, 1], [.2, .4, 1], [.2, 0, 0]])
        self.o["battle"]["attackPower"] = 7000
        rows = encode(self.o)[3]
        np.testing.assert_array_equal(rows[:, 39], [0, 0, 0])

    def test_effect_selection_and_physical_don(self):
        leader = self.me["leader"]
        self.o["pending"] = [dict(seat=self.me["seat"], source=leader["uid"], id=leader["id"],
                                  description="pick two", step=2, total=4)]
        a = dict(kind="discardCost", targets=[0, 1], source=leader["uid"])
        d = dict(kind="play", hand=1, cost=1, don=dict(zone="active", count=1,
                 destination="rested", eligible=[1, 2]))
        self.o["actions"] = [a, dict(a, targets=[1, 2]), dict(d, donIds=[1]), dict(d, donIds=[2])]
        ai, af = encode(self.o)[2:]
        self.assertNotEqual(ai[0, -1], ai[1, -1])
        self.assertEqual(ai[0, 6], _card_id(leader["id"]))
        np.testing.assert_allclose(af[0, 40:42], [.2, .4])
        np.testing.assert_array_equal(af[2:, 54:56], [[1, 0], [0, 1]])


if __name__ == "__main__":
    unittest.main()
