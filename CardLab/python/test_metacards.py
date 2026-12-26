import json
import unittest

from learner.metacards import MIN_AVAILABLE, Cards


class MetaCardTests(unittest.TestCase):
    def test_deck_slots_and_logged_games(self):
        cards = Cards({"a": 4, "b": 1, "c": 0})
        before = cards.view()
        cards.add({}, False)
        cards.add({"a": {"seen": 1}, "other": {"played": 1}}, True)
        rows = {r["id"]: r for r in cards.view()}
        self.assertEqual(set(rows), {"a", "b"})
        self.assertEqual((rows["a"]["copies"], rows["b"]["copies"]), (4, 1))
        self.assertEqual((rows["a"]["games"], rows["b"]["games"]), (2, 2))
        self.assertEqual((rows["a"]["seen"], rows["b"]["seen"]), (1, 0))
        self.assertTrue(all(r["games"] == 0 and r["usage"] is None for r in before))
        self.assertEqual(Cards({}).view(), [])
        json.dumps(rows, allow_nan=False)

    def test_opening_seen_and_played_are_different_subsets(self):
        cards = Cards({"a": 4})
        cards.add({"a": {"seen": 1, "opening": 1, "playable": 1}}, True)
        cards.add({"a": {"opening": 1, "played": 2}}, False)
        cards.add({"a": {"seen": 1, "countered": 1}}, True)
        cards.add({"a": {"played": 3}}, True)
        cards.add({}, True)
        row, = cards.view()
        self.assertEqual((row["opening_wins"], row["opening"]), (1, 2))
        self.assertEqual((row["seen_wins"], row["seen"]), (3, 4))
        self.assertEqual((row["played_wins"], row["played_games"], row["played"]), (1, 2, 5))
        self.assertEqual((row["used_wins"], row["used"], row["available"]), (2, 3, 4))
        self.assertEqual(row["games"], 5)

    def test_counter_event_counts_once_per_game(self):
        cards = Cards({"event": 4})
        cards.add({"event": {"playable": 1, "counterable": 1,
                             "played": 2, "countered": 2, "counter_events": 2}}, True)
        cards.add({"event": {"playable": 1, "counterable": 1}}, False)
        row, = cards.view()
        self.assertEqual((row["seen"], row["playable"], row["counterable"]), (2, 2, 2))
        self.assertEqual((row["available"], row["used"]), (2, 1))
        self.assertEqual((row["played"], row["countered"]), (2, 2))
        self.assertEqual(row["counter_events"], 2)
        self.assertEqual((row["played_games"], row["countered_games"]), (1, 1))

    def test_field_activation_does_not_infer_hand_or_play(self):
        cards = Cards({"stage": 2, "costly": 3})
        cards.add({"stage": {"activated": 3}, "costly": {"seen": 1}}, True)
        rows = {r["id"]: r for r in cards.view()}
        self.assertEqual(rows["stage"]["activated"], 3)
        self.assertEqual(rows["stage"]["seen"], 0)
        self.assertEqual(rows["costly"]["seen"], 1)
        for r in rows.values():
            self.assertEqual((r["used"], r["available"]), (0, 0))
            self.assertEqual((r["low"], r["high"]), (0, 100))
            self.assertIsNone(r["usage"])
            self.assertTrue(r["note"])

    def test_threshold_is_based_on_opportunities(self):
        cards = Cards({"a": 2})
        for _ in range(50):
            cards.add({"a": {"seen": 1}}, False)
        for i in range(MIN_AVAILABLE - 1):
            cards.add({"a": {"counterable": 1, "countered": int(i < 10)}}, True)
        self.assertIsNone(cards.view()[0]["usage"])
        cards.add({"a": {"counterable": 1}}, True)
        row, = cards.view()
        self.assertEqual(row["available"], 20)
        self.assertEqual(row["usage"], 50)
        self.assertAlmostEqual(row["low"], 29.93, places=2)
        self.assertAlmostEqual(row["high"], 70.07, places=2)
        self.assertIn("仅用于反击", row["note"])

    def test_score_measures_usage_independent_of_wins(self):
        cards = Cards({"unused": 4, "used": 1})
        for _ in range(20):
            cards.add({"unused": {"playable": 1}, "used": {"played": 1}}, False)
        rows = {r["id"]: r for r in cards.view()}
        self.assertEqual((rows["unused"]["usage"], rows["used"]["usage"]), (0, 100))
        self.assertEqual((rows["unused"]["low"], rows["used"]["high"]), (0, 100))
        self.assertGreater(rows["unused"]["high"], 0)
        self.assertLess(rows["used"]["low"], 100)
        for _ in range(200):
            cards.add({"unused": {"playable": 1}, "used": {"played": 1}}, True)
        more = {r["id"]: r for r in cards.view()}
        self.assertLess(more["unused"]["high"], rows["unused"]["high"])
        self.assertGreater(more["used"]["low"], rows["used"]["low"])
        for key in rows:
            self.assertEqual(more[key]["usage"], rows[key]["usage"])


if __name__ == "__main__":
    unittest.main()
