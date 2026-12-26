import json
import unittest

from learner.specialist_eval import evaluate
from train import game_seed


def setup(i):
    return {"decks": [{"leader": "OP09-042", "cards": ["a"]}, {"leader": f"r{i}"}]}


class SpecialistEval(unittest.TestCase):
    def test_fixed_seat_frozen_rival_balanced_first_and_new_shuffles(self):
        old, new = {}, {}
        setups = [setup(i) for i in range(5)]
        seeds = set()

        def execute(jobs):
            for i, (s, games, model, ref, budget, save) in enumerate(jobs):
                self.assertIs(s, setups[i // 2])
                self.assertIs(model, new if i % 2 else old)
                self.assertIs(ref, old)
                self.assertTrue(budget.greedy)
                self.assertFalse(save or budget.plan_per_seat or budget.rate)
                for g in games:
                    self.assertEqual(g.candidate, 0)
                    key = (g.seed, g.first)
                    if i % 2:
                        self.assertIn(key, seeds)
                    else:
                        self.assertNotIn(key, seeds)
                        seeds.add(key)
                    g.final = {"winner": g.first}
                yield games

        r = evaluate(execute, setups, new, old, 123)
        self.assertEqual({seed for seed, first in seeds}, {game_seed(123, i, True) for i in range(65)})
        self.assertTrue({seed for seed, first in seeds}.isdisjoint(game_seed(123, i, False) for i in range(500)))
        self.assertEqual((r["pairs"], r["first"], r["tied"], r["p"]), (65, 33, 65, 1))
        self.assertFalse(r["supported"])
        self.assertNotIn("start_evaluation", r)
        self.assertIn("证据不足", r["verdict"])
        for v in r["by_rival"].values():
            self.assertEqual(v["pairs"], 13)
            self.assertIn(v["first"], (6, 7))
        json.dumps(r)

    def test_ongoing_practice_compares_start_and_release_on_identical_deals(self):
        release, start, final = {}, {}, {}
        games_played = []

        def execute(jobs):
            for setup, games, model, ref, budget, save in jobs:
                self.assertIs(ref, release)
                self.assertFalse(save or budget.plan_per_seat or budget.rate)
                for g in games:
                    games_played.append((id(model), g.seed, g.first, setup["decks"][1]["leader"]))
                    g.final = {"winner": 0 if model is start else 1 if model is release else g.first}
                yield games

        result = evaluate(execute, [setup(0), setup(1)], final, release, 42, pairs=66, start=start)
        prior = result["start_evaluation"]
        self.assertEqual(len(games_played), 66 * 3)
        self.assertEqual(len(set(games_played)), len(games_played))
        self.assertEqual((result["before_wins"], prior["before_wins"]), (0, 66))
        self.assertEqual(result["after_wins"], prior["after_wins"])
        self.assertTrue(result["supported"])
        self.assertFalse(prior["supported"])
        self.assertEqual((result["gained"], result["lost"], prior["gained"], prior["lost"]),
                         (33, 0, 0, 33))
        for a, b in zip(result["matchups"], prior["matchups"], strict=True):
            self.assertEqual(dict(a, before=True), b)
        for rival in ("r0", "r1"):
            self.assertEqual(result["by_rival"][rival]["before_wins"], 0)
            self.assertEqual(prior["by_rival"][rival]["before_wins"], 33)

    def test_mismatched_start_deal_cannot_be_counted(self):
        start = {}

        def execute(jobs):
            for _, games, model, *_ in jobs:
                games[0].final = {"winner": 0}
                if model is start:
                    games[0].seed += 1
                yield games

        with self.assertRaisesRegex(RuntimeError, "未配对"):
            evaluate(execute, [setup(0)], {}, {}, 9, pairs=1, start=start)

    def test_paired_outcomes_across_batches(self):
        old, new = {}, {}

        def execute(jobs):
            # 8 new wins, 1 lost win, 1 unchanged win, 10 unchanged losses
            winners = {id(old): iter([1]*8 + [0]*2 + [1]*10),
                       id(new): iter([0]*8 + [1, 0] + [1]*10)}
            for _, games, model, *_ in jobs:
                for g in games:
                    g.final = {"winner": next(winners[id(model)])}
                yield games

        r = evaluate(execute, [setup(0)], new, old, 9, pairs=20)
        self.assertEqual((r["before_wins"], r["after_wins"]), (2, 9))
        self.assertEqual((r["gained"], r["lost"], r["tied"]), (8, 1, 11))
        self.assertEqual(r["p"], 10/512)
        self.assertTrue(r["supported"])

    def test_mismatches_cannot_be_counted_as_ties(self):
        def execute(jobs):
            for _, games, *_ in jobs:
                games[0].final = {"winner": 0}
                games[0].first ^= 1
                yield games

        with self.assertRaises(RuntimeError):
            evaluate(execute, [setup(0)], {}, {}, 9, pairs=1)
        with self.assertRaises(ValueError):
            evaluate(execute, [setup(0), setup(0)], {}, {}, 9)
        with self.assertRaises(ValueError):
            evaluate(lambda jobs: [], [setup(0)], {}, {}, 9)


if __name__ == "__main__":
    unittest.main()
