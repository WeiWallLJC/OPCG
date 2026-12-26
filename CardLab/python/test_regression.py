"""Guard the held-out split, action alignment and paired behaviour veto."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np

from cardlab import Client
from learner import regression as reg
from learner.consequences import Changes, WIDTH
from learner.drill_data import pack
from learner.drills import fingerprint
from learner.search import Point


class Regression(unittest.TestCase):
    def test_lanes_always_disjoint_and_no_teacher(self):
        for seed in (None, 0, 2**31-1):
            for held, start in ((False, 2_001_000_000), (True, 2_010_000_000)):
                jobs = reg._plan(seed, 131, 7, held)
                self.assertEqual({deck for deck, _ in jobs}, set(range(7)))
                self.assertEqual(sum(j["count"] for _, j in jobs), 131)
                for _, spec in jobs:
                    self.assertFalse(spec["score"])
                    self.assertGreaterEqual(spec["seed"], start)
                    self.assertLessEqual(spec["seed"]+spec["count"], start+8_000_000)

    def test_cost_and_reachable_guard_outcomes(self):
        amounts = np.array([[0,0,0,0], [-1,0,0,-1], [-1,0,0,-2]])
        view = {"me":{"life":0,"leader":{"uid":1}}, "battle":{"target":1}}
        point = SimpleNamespace(view=view, moves=[{"kind":k,"key":str(i)}
                                for i,k in enumerate(("resolve","counter","counter"))],
                                position=SimpleNamespace(facts=None))
        self.assertEqual(list(reg._flags(point)), [])  # Event or non-fixed window.
        for groups, name in (([0,0,0], "lost"), ([1,1,1], "safe"), ([0,1,1], "over")):
            view["choiceFacts"] = {} if groups[0] else {"0":{"terminalOutcome":-1}}
            point.position.facts = Changes(amounts, np.array(groups), None, "counter")
            flags = dict(reg._flags(point))
            if name == "over":
                self.assertEqual(flags["zero"].tolist(), [True, False, False])
                self.assertEqual(flags[name].tolist(), [False, False, True])
                view["choiceFacts"] = {}
                self.assertIn("zero", dict(reg._flags(point)))
                view["me"]["board"] = [{"id":"replacement"}]
                cards = {"replacement":{"modifiers":{"trashInsteadOfDamage":True}}}
                self.assertNotIn("zero", dict(reg._flags(point,cards)))
                view["me"]["board"].clear()
            else:
                self.assertNotIn("zero", flags)
                self.assertEqual(flags[name].tolist(), [False, True, True])

    def test_end_turn_and_short_attack_are_distinct(self):
        actions = np.zeros((3, WIDTH))
        actions[1,7] = 1.
        costs = np.zeros((3, 4))
        costs[2,2] = -1.
        facts = Changes(costs, np.zeros(3), actions, "main")
        me = {"activeDon":6,"totalDon":6}
        point = SimpleNamespace(view={"me":me}, position=SimpleNamespace(facts=facts),
                                moves=[dict(kind=k,key=str(i)) for i,k in enumerate(("end","attack","attack"))])
        flags = dict(reg._flags(point))
        self.assertEqual(flags["pass"].tolist(), [True, False, False])
        self.assertEqual(flags["full"].tolist(), [True, False, False])
        self.assertEqual(flags["short"].tolist(), [False, False, True])
        me["activeDon"] = 2
        self.assertNotIn("full", dict(reg._flags(point)))

    def test_gate_uses_paired_changes_and_separate_shuffles(self):
        def report(key, n_bad=8, n_good=0, repeats=False):
            rows = [(None, None, {"seed":0 if repeats else i}, 0, 1,
                     {key:(n_bad <= i < n_bad+n_good, i < n_bad)}) for i in range(40)]
            return reg._summarize(rows, 40, True)

        for category in ("lost", "safe", "over", "search", "full", "short"):
            self.assertFalse(report(category)["passed"])
            self.assertTrue(report(category, 1)["passed"])
            self.assertTrue(report(category, 8, 8)["passed"])
        self.assertTrue(report("pass", 40)["passed"])
        for category in ("zero", "certain"):
            self.assertFalse(report(category, 1)["passed"])
            self.assertFalse(report(category, 1, 8)["passed"])
            self.assertTrue(report(category, 0, 1)["passed"])
            # A second occurrence in the same game must still veto release.
            self.assertFalse(reg._summarize(
                [(None,None,{"seed":1},0,0,{category:(b,b)}) for b in (False, True)],
                1,True)["passed"])
        self.assertTrue(report("raw", 40)["passed"])
        self.assertTrue(report("full", 5)["passed"])  # 12.5 percentage points.
        self.assertFalse(report("lost", 5)["passed"])
        repeated = report("lost", repeats=True)
        self.assertEqual(repeated["groups"]["lost"]["n"], 1)
        self.assertTrue(repeated["passed"])
        self.assertNotIn("search", repeated["checks"])
        self.assertFalse(reg._summarize([], 8, True)["passed"])

    def test_changed_training_actions_restore_and_never_include_holdout(self):
        args = SimpleNamespace(seed=2**31-1, workers=1)
        with TemporaryDirectory() as tmp, Client() as client:
            client.new("fixture", seed=1, sample="st01")
            setup = client.replay("fixture")["setup"]
            folder = Path(tmp)/"samples"
            inputs = (folder, args, [setup])
            observed = set()

            def infer(controller, positions):
                result = []
                for pos in positions:
                    observed.add(fingerprint(pos))
                    probs = np.zeros(len(pos[2]))
                    probs[controller] = 1.
                    result.append((probs, 0.))
                return result

            with patch.object(reg, "infer", infer):
                practice = reg.training_check(*inputs, 0, -1, games=8)
                train_keys = observed.copy()
                self.assertTrue(train_keys)
                self.assertTrue(all(not (k[0] & 1) for k in train_keys))
                observed.clear()
                exam = reg.assess(*inputs, 0, 0, games=8)
                self.assertTrue(observed)
                self.assertTrue(train_keys.isdisjoint(observed))
                self.assertEqual(exam["changed"], 0)
                self.assertTrue(exam["passed"])
                self.assertNotIn("history", json.dumps(exam, allow_nan=False))
                observed.clear()
                self.assertEqual(reg.repairs(*inputs, 0, 0, games=8), [])
                rows = reg.repairs(*inputs, 0, -1, games=8, limit=3)
                self.assertEqual(observed, train_keys)
                self.assertEqual(len(rows), min(practice["changed"], 3))
                self.assertTrue(rows)

            client.new("base", seed=1, setup=setup)
            cards = {c["id"]:c for c in setup["cards"]}
            for row in rows:
                result = client.request("drillReplay", game="base", to="cursor",
                                        seed=row["seed"], first=row["first"], revision=row["revision"])
                point = Point.make("cursor", result["view"], result["histories"], cards)
                self.assertEqual(row["view"], point.view)
                self.assertEqual(row["history"], point.history[point.view["actor"]])
                self.assertEqual((row["old"], row["new"]), (0, len(point.moves)-1))
                self.assertIn(fingerprint(point.position), train_keys)
                client.drop("cursor")

    def test_cache_rejects_any_teacher_or_hidden_information(self):
        args = SimpleNamespace(seed=0, workers=1)
        plan = reg._plan(args.seed, 1, 1, False)
        spec = plan[0][1]
        with TemporaryDirectory() as tmp:
            path = Path(tmp)/"window.gz"
            setup = dict(cards=[], decks=[dict(leader="a", cards=["b"]), dict(leader="c", cards=["d"])])
            me = dict(seat=0, leader={"id":"a"}, startingDeck={"b":1})
            row = dict(seed=spec["seed"], first=spec["first"], revision=0, history=[],
                       view=dict(actor=0, seat=0, revision=0, me=me, other={}))
            with patch.object(reg, "materialize", return_value=(plan, [path])):
                for changes in (dict(score={}), dict(seed=spec["seed"]+1), dict(history=[{"audience":1}])):
                    pack(path, [{**row, **changes}])
                    with self.assertRaisesRegex(ValueError, "分区"):
                        list(reg._points(tmp, args, [setup], 1, False))


if __name__ == "__main__":
    unittest.main()
