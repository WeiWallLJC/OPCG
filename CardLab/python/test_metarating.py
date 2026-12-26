import json
import unittest

from learner.metarating import fit


def series(a, b, wins, losses):
    """Split an aggregate evenly between starter assignments."""
    return [(a, b, first, winner, count / 2) for first in (0, 1)
            for winner, count in enumerate((wins, losses)) if count]


class MetaRatingTests(unittest.TestCase):
    def test_empty_and_mirror_only(self):
        self.assertEqual(fit([]), {})
        rating = fit([("a", "a", 0, 1, 300)])["a"]
        self.assertEqual(rating["group"], 1)
        self.assertEqual(rating["rating"], 50)
        self.assertEqual((rating["low"], rating["high"]), (0, 100))
        self.assertEqual((rating["effective"], rating["opponents"]), (0, 0))
        games = series("a", "b", 3, 5)
        self.assertEqual(fit(games), fit(games + [("a", "a", 1, 1, 300)]))

    def test_groups_do_not_share_turn_or_strength_estimates(self):
        games = series("a", "b", 7, 3) + series("b", "c", 5, 5)
        extra = [("d", "e", 0, 0, 1000), ("d", "e", 1, 1, 1000)]
        both = fit(reversed(games + extra))
        self.assertEqual(fit(games), {name: both[name] for name in "abc"})
        self.assertEqual([both[name]["group"] for name in "abcde"], [1, 1, 1, 2, 2])
        self.assertEqual(both["b"]["opponents"], 2)
        self.assertEqual(both["b"]["effective"], 20)
        joined = fit(games + extra + [("b", "d", 1, 0, .5)])
        self.assertEqual({r["group"] for r in joined.values()}, {1})

    def test_aggregates_repeated_games_and_swapped_seats(self):
        games = series("a", "b", 4, 2) + [("b", "c", 0, 0, 1)]
        swapped = ((b, a, 1 - f, 1 - w, .5)
                   for a, b, f, w, count in games for _ in range(int(2 * count)))
        ratings = fit(games)
        self.assertEqual(ratings, fit(swapped))
        self.assertEqual(ratings["b"]["first_effective"], 4)
        self.assertEqual(ratings["b"]["second_effective"], 3)
        self.assertEqual(ratings["b"]["opponents"], 2)

    def test_paired_seed_has_one_effective_game(self):
        r = fit([("a", "b", 0, 0, .5), ("b", "a", 0, 0, .5)])
        for d in r.values():
            self.assertAlmostEqual(d["rating"], 50)
            self.assertEqual(d["effective"], 1)
            self.assertLess(d["low"], 50)
            self.assertGreater(d["high"], 50)

    def test_opponent_adjustment_can_reverse_raw_order(self):
        # A wins only 40% against the strongest, B wins 60% against the weakest.
        r = fit(series("a", "c", 40, 60) + series("b", "d", 60, 40)
                + series("c", "d", 90, 10))
        self.assertEqual(sorted(r, key=lambda d: -r[d]["rating"]), list("cabd"))

    def test_turn_advantage_even_with_skewed_schedule(self):
        # A starts 90% of games, wins 74% overall. Both decks win 80% on play.
        r = fit([("a", "b", 0, 0, 7200), ("a", "b", 0, 1, 1800),
                 ("a", "b", 1, 0, 200), ("a", "b", 1, 1, 800)])
        for d in r.values():
            self.assertAlmostEqual(d["rating"], 50, delta=.1)
            self.assertAlmostEqual(d["rating_first"], 80, delta=.1)
            self.assertAlmostEqual(d["rating_second"], 20, delta=.1)

    def test_fixed_starter_cannot_identify_strength(self):
        for d in fit([("a", "b", 0, 0, 1_000_000)]).values():
            self.assertEqual((d["low"], d["high"]), (0, 100))

    def test_regularization_and_uncertainty(self):
        sparse = fit(series("a", "b", 3, 1))["a"]
        dense = fit(series("a", "b", 300, 100))["a"]
        self.assertLess(sparse["low"], 50)
        self.assertGreater(dense["low"], 50)
        self.assertLess(sparse["rating"], dense["rating"])
        self.assertLess(dense["high"] - dense["low"], sparse["high"] - sparse["low"])

    def test_perfect_separation_million_games(self):
        decks = fit(series("a", "b", 1_000_000, 0))
        json.dumps(decks, allow_nan=False)
        self.assertGreater(decks["a"]["rating"], 90)
        self.assertLess(decks["b"]["rating"], 10)
        for d in decks.values():
            self.assertTrue(0 < d["low"] < d["rating"] < d["high"] < 100)
        starters = fit([("a", "b", 0, 0, 500_000), ("a", "b", 1, 1, 500_000)])
        for d in starters.values():
            self.assertAlmostEqual(d["rating"], 50)
            self.assertGreater(d["rating_first"], 99)
            self.assertLess(d["rating_second"], 1)

    def test_bad_inputs_are_not_silently_scored(self):
        for row in [("", "b", 0, 1, 1), ("a", None, 0, 1, 1),
                    ("a", "b", 2, 0, 1), ("a", "b", 0, None, 1),
                    ("a", "b", 1, -1, 1), ("a", "b", 1, True, 1)]:
            with self.subTest(row=row), self.assertRaises(ValueError):
                fit([row])
        for weight in (None, 0, -1, float("nan"), float("inf"), True):
            with self.subTest(weight=weight), self.assertRaises(ValueError):
                fit([("a", "b", 0, 1, weight)])


if __name__ == "__main__":
    unittest.main()
