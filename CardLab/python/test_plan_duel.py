"""The adaptive planner must face its own frozen full-budget control."""
import json
from dataclasses import replace
import unittest
from unittest.mock import patch

import numpy as np
import torch

from cardlab import Client
from learner.arena import Budget, Episode, play
from learner.foresight import Advice, Planner
from learner.plan_duel import compare


def trial():
    return Budget(rate=0., greedy=True, plan_per_seat=2, pacing=object())


def finish(games, winners=(0, 0), skips=(0, 0)):
    for g, winner, count in zip(games, winners, skips, strict=True):
        g.final = {"winner": winner}
        g.counts["pace_skipped"] = count
    return games


class PlanningDuel(unittest.TestCase):
    def test_swap_preserves_the_deal_and_frozen_policy_without_training(self):
        setups = [object() for _ in range(5)]
        weights, budget = {}, trial()

        def execute(jobs):
            for setup, games, candidate, reference, options, save in jobs:
                self.assertIn(setup, setups)
                self.assertIs(candidate, weights)
                self.assertIs(reference, weights)
                self.assertIs(options, budget)
                self.assertFalse(save)
                a, b = games
                self.assertEqual((a.seed, a.first), (b.seed, b.first))
                self.assertEqual((a.candidate, b.candidate), (0, 1))
                self.assertIsNot(a, b)
                # Single-worker setup can initialize frozen heads lazily.
                torch.rand(1)
                yield finish(games)

        state = torch.random.get_rng_state()
        numpy_state = np.random.get_state()
        seed = 2**31 - 1
        result = compare(execute, setups, weights, seed, 0, 10, budget)
        self.assertTrue(torch.equal(torch.random.get_rng_state(), state))
        np.testing.assert_equal(np.random.get_state(), numpy_state)
        self.assertEqual(result["active_pairs"], 0)
        self.assertEqual(result["split"], 10)
        rows = result["matchups"]
        self.assertEqual(len({r["seed"] for r in rows}), 10)
        for r in rows:
            self.assertTrue(2_018_000_000 <= r["seed"] < 2_020_000_000)
        self.assertEqual({(r["pair"], r["first"]) for r in rows},
                         {(i, j) for i in range(5) for j in range(2)})
        resumed = compare(execute, setups, weights, seed, 4, 6, budget)
        self.assertEqual(resumed["matchups"], rows[4:])
        json.dumps(result, allow_nan=False)

    def test_active_result_uses_whole_pairs_and_excludes_unused_shortcuts(self):
        def execute(jobs):
            rows = [
                ((0, 1), (1, 0)),  # Adaptive wins both games, only one skipped.
                ((1, 0), (0, 2)),  # Both losses, other side skipped.
                ((1, 1), (1, 1)),  # Split.
                ((0, 0), (0, 0)),  # No adaptation.
                ((0, 0), (0, 0)),
            ]
            for (_, games, *_), (winners, skips) in zip(jobs, rows, strict=True):
                yield finish(games, winners, skips)

        result = compare(execute, [{}], {}, 0, 17, 5, trial())
        self.assertEqual([result[k] for k in ("pairs", "wins", "sweep", "split", "swept")],
                         [5, 5, 1, 3, 1])
        self.assertEqual([result["active_" + k] for k in ("pairs", "wins", "sweep", "split", "swept")],
                         [3, 3, 1, 1, 1])
        self.assertEqual((result["offset"], result["skipped"]), (17, 5))

    def test_only_adaptive_seat_gets_profile_when_priority_changes(self):
        # Route both mulligan decisions through the real arena as a cheap
        # stand-in for two later decisions. No real model or files are used.
        budget = trial()
        routed = []

        def uniform(positions):
            return [(np.full(len(p[2]), 1 / len(p[2])), 0.) for p in positions]

        def full(positions):
            return uniform(positions)

        def observe(planner, point, prior, controller):
            adaptive = controller is uniform
            self.assertIs(planner.pacing, budget.pacing if adaptive else None)
            routed.append((point.view["actor"], adaptive))
            event = (("example", "build", "rival"), "skip", "unknown") if adaptive else None
            return Advice(prior, dict(status="compared"), pace=event)

        def execute(jobs):
            for setup, games, _, _, options, save in jobs:
                rows = play(client, setup, games, uniform, reference=full, budget=options,
                            save_first=save)
                for row in rows:
                    self.assertFalse(row.samples or row.pace_events or row.log)
                yield rows

        with Client() as client:
            client.new("start", 4, sample="st01")
            setup = client.replay("start")["setup"]
            with patch.object(Planner, "think", observe), patch.object(
                    Planner, "scheduled", lambda _, p, *args: p.view["phase"] == "mulligan"):
                result = compare(execute, [setup], {}, 7, 0, 1, budget)
        self.assertCountEqual(routed, [(0, True), (1, False), (0, False), (1, True)])
        self.assertEqual((result["active_pairs"], result["skipped"]), (1, 2))

    def test_training_keeps_both_kinds_of_remedial_games_in_full(self):
        budget = trial()
        def uniform(positions):
            return [(np.full(len(p[2]), 1 / len(p[2])), 0.) for p in positions]

        def observe(planner, point, prior, controller):
            event = None
            if planner.pacing is not None:
                self.assertIs(planner.pacing, budget.pacing)
                event = (("example", "private-build", "rival"), "skip", "unknown")
            return Advice(prior, dict(status="compared", original=0), pace=event)

        with Client() as client:
            client.new("start", 4, sample="st01")
            setup = client.replay("start")["setup"]
            with patch.object(Planner, "think", observe), patch.object(
                    Planner, "scheduled", lambda _, p, *args: p.view["phase"] == "mulligan"):
                regular, weak, focus = play(client, setup, [
                    Episode(3,0), Episode(3,0,targeted=True), Episode(3,0,focus="main:end")
                ], uniform, budget=budget, save_first=True)
        self.assertEqual(len(regular.pace_events), 2)
        self.assertFalse(weak.pace_events or focus.pace_events)
        logged = [r["analysis"]["planning"] for r in regular.log["steps"]
                  if "planning" in (r.get("analysis") or {})]
        self.assertEqual(len(logged), 2)
        self.assertNotIn("private-build", json.dumps(logged))

    def test_invalid_or_partial_results_are_never_scored(self):
        for defect in ("seed", "first", "seat", "winner", "skip", "one", "missing", "extra"):
            def execute(jobs):
                games = finish(jobs[0][1])
                if defect == "missing":
                    return
                if defect == "seed":
                    games[0].seed += 1
                if defect == "first":
                    games[1].first ^= 1
                if defect == "seat":
                    games[1].candidate = 0
                if defect == "winner":
                    games[0].final.clear()
                if defect == "skip":
                    games[1].counts["pace_skipped"] = -1
                if defect == "one":
                    games.pop()
                yield games
                if defect == "extra":
                    yield games

            with self.subTest(defect=defect), self.assertRaises((ValueError, RuntimeError)):
                compare(execute, [{}], {}, 3, 0, 1, trial())

    def test_no_seed_reuse_or_accidental_training(self):
        for seed, offset, pairs in [(1, 0, 0), (1, -1, 1), (2**31, 0, 1),
                                    (1, 1_999_999, 2), (False, 0, 1)]:
            with self.subTest(seed=seed, offset=offset, pairs=pairs), self.assertRaises(ValueError):
                compare(self.fail, [{}], {}, seed, offset, pairs, trial())
        for k, value in (("greedy", False), ("plan_per_seat", 0),
                         ("learner_seat", 0), ("pacing", None)):
            options = replace(trial(), **{k: value})
            with self.subTest(k=k), self.assertRaises(ValueError):
                compare(self.fail, [{}], {}, 3, 0, 1, options)
        with self.assertRaises(ValueError):
            compare(self.fail, [{}], None, 3, 0, 1, trial())


if __name__ == "__main__":
    unittest.main()
