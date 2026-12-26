"""Deterministic practice scheduling without a simulator or model checkpoint."""
from collections import Counter
from copy import deepcopy
import json
import unittest

from learner.adaptive import MAX_EVENTS, WINDOW, Schedule


def setup(left, right):
    return {"decks": [{"leader": leader, "cards": [leader+"-1"]} for leader in (left, right)]}


POOL = [setup(*pair) for pair in ("AB", "CA", "AD", "EF", "GH")]
MISS = dict(phase="main", kind="attack", seat=0, accepted=True, advantage=-.5)


def round_robin(total, size):
    return [(i % len(POOL), i // len(POOL) % 2, None) for i in range(total, total+size)]


class AdaptiveSchedule(unittest.TestCase):
    def test_large_pool_can_accumulate_evidence_before_first_extra_game(self):
        schedule = Schedule([setup(str(i),str(i+1)) for i in range(260)])
        for i in range(521):
            schedule.observe(i%260,[MISS] if i%260 == 0 else [])
        self.assertTrue(schedule.summary()["matchups"][0]["eligible"])
        self.assertEqual(schedule.plan(521,3)[2][0],0)

    def test_legacy_rotation_and_no_evidence(self):
        schedule = Schedule(POOL)
        for _ in range(8):
            schedule.observe(0, [{"winner":1}, dict(MISS, accepted=False), dict(MISS, advantage=.75)])
        self.assertEqual(schedule.plan(57, 30), round_robin(57, 30))
        summary = schedule.summary()
        self.assertEqual(summary["accepted"], 8)
        self.assertEqual(summary["errors"], 0)
        self.assertEqual(summary["targeted"], 0)
        self.assertEqual(summary["focused"], 0)
        self.assertEqual(summary["fallback"], 9)

    def test_independent_games_not_repeated_actions_and_evidence_dilution(self):
        schedule = Schedule(POOL)
        schedule.observe(0, [MISS]*500)
        schedule.observe(0, [MISS]*500)
        self.assertEqual(schedule.plan(0, 10), round_robin(0, 10))
        schedule.observe(0, [MISS])
        row = schedule.summary()["matchups"][0]
        self.assertEqual((row["games"], row["errors"], row["error_games"]), (3, 1001, 3))
        self.assertTrue(row["eligible"])
        for _ in range(32):
            schedule.observe(0, [dict(MISS, advantage=.5)])
        self.assertFalse(schedule.summary()["matchups"][0]["eligible"])
        self.assertEqual(schedule.plan(10, 10), round_robin(10, 10))

    def test_targeted_slots_preserve_regular_rounds_and_alternate_first(self):
        schedule = Schedule(POOL)
        for _ in range(4):
            schedule.observe(0, [dict(MISS, winner=0, chosen=999)])
        games = schedule.plan(0, 100)
        summary = schedule.summary()
        self.assertEqual([summary[k] for k in ("regular", "targeted", "focused", "fallback")], [70,20,10,0])
        seen = Counter()
        ordinary = []
        for i, (deck, first, focus) in enumerate(games):
            self.assertEqual(first, seen[deck] % 2)
            seen[deck] += 1
            self.assertEqual(focus, "main:attack" if i % 10 == 6 else None)
            if i % 10 == 3:
                self.assertEqual(deck, 0)
            elif i % 10 == 8:
                self.assertIn(deck, (1, 2))
            else:
                ordinary.append(deck)
        self.assertEqual(ordinary, [i % len(POOL) for i in range(80)])

    def test_credit_actor_across_both_seats_only(self):
        schedule = Schedule(POOL)
        for deck, seat in ((0,0), (1,1), (2,0)):
            schedule.observe(deck, [dict(MISS, seat=seat, leader="other"),
                                    dict(MISS, seat=1-seat, kind="play", advantage=.1)])
        summary = schedule.summary()
        self.assertEqual(summary["leaders"][0]["leader"], "A")
        self.assertEqual(summary["leaders"][0]["errors"], 3)
        self.assertFalse(any(r["eligible"] for r in summary["matchups"]))
        self.assertEqual({r["vs"] for r in summary["matchups"] if r["errors"]}, {"B", "C", "D"})
        games = schedule.plan(0, 20)
        for i in (3, 8, 13, 18):
            self.assertIn(games[i][0], (0, 1, 2))
        self.assertEqual(schedule.summary()["targeted"], 4)

    def test_only_type_is_weak(self):
        schedule = Schedule(POOL)
        for deck in (0,3,4):
            schedule.observe(deck, [dict(MISS, phase="counter", kind="resolve")])
        games = schedule.plan(0, 20)
        self.assertEqual([(d,f) for d,f,_ in games], [(d,f) for d,f,_ in round_robin(0,20)])
        self.assertEqual([tag for _,_,tag in games if tag], ["counter:resolve"]*2)
        self.assertEqual(schedule.summary()["fallback"], 4)
        for _ in range(WINDOW):
            schedule.observe(0, [])
        self.assertEqual(schedule.plan(20, 10), round_robin(20, 10))
        self.assertEqual(schedule.summary()["accepted"], 0)
        self.assertEqual(len(schedule.state_dict()["history"]), WINDOW)

    def test_cooldown_and_checkpoint_across_batch_and_run_boundaries(self):
        # Only one eligible pairing. Do not use all targeted slots on it.
        pool = [setup("A","B"), setup("C","D")]
        original = Schedule(pool)
        for _ in range(4):
            original.observe(0, [MISS])
        original.plan(0, 5)
        snapshot = json.loads(json.dumps(original.state_dict(), allow_nan=False))
        resumed = Schedule(pool, snapshot)
        expected = original.plan(5, 95)
        self.assertEqual(expected, resumed.plan(0, 37)+resumed.plan(37, 58))
        self.assertEqual(resumed.state_dict(), original.state_dict())
        summary = original.summary()
        self.assertEqual(json.loads(json.dumps(resumed.summary(), allow_nan=False)), summary)
        self.assertEqual((summary["targeted"], summary["fallback"]), (10, 10))
        self.assertEqual(snapshot["games"], 5)
        summary["leaders"].clear()
        snapshot["history"].clear()
        self.assertEqual(resumed.summary(), original.summary())

    def test_reject_reordered_or_replaced_training_lists_and_invalid_state(self):
        current = Schedule(POOL)
        current.observe(0, [MISS])
        checkpoint = current.state_dict()
        replacement = deepcopy(POOL)
        replacement[0]["decks"][0]["cards"][0] = "A-2"
        for pool in (replacement, POOL[::-1], POOL[1:]):
            with self.assertRaises(ValueError):
                Schedule(pool, checkpoint)
        for bad in (dict(checkpoint, played=[]), dict(checkpoint, games=1),
                    dict(checkpoint, history=[[0, [[1,"main:attack",1,2]]]])):
            with self.assertRaises(ValueError):
                Schedule(POOL, bad)
        for bad in (dict(MISS, seat=-1), dict(MISS, advantage=float("nan")), dict(MISS, phase="")):
            with self.assertRaises(ValueError):
                current.observe(0, [bad])
        with self.assertRaises(ValueError):
            current.observe(0, [MISS]*(MAX_EVENTS+1))
        with self.assertRaises(ValueError):
            current.plan(0, 129)
        self.assertEqual(current.state_dict(), checkpoint)


if __name__ == "__main__":
    unittest.main()
