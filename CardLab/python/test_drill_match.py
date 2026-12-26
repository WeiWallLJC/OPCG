"""Blind continuation tests with real engine cursors and reproducible snapshots."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import numpy as np
import torch

from cardlab import Client, EngineError, ROOT
from learner.drill_match import _outcome, run_blind
from learner.features import _tag
from learner.model import Network
from learner.search import alternatives


class BlindPlayTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        threads = torch.get_num_threads()
        cls.addClassCleanup(torch.set_num_threads, threads)
        torch.set_num_threads(1)
        cls.host = cls.enterClassContext(Client())
        cls.host.new("fixture", seed=92, sample="st01")
        cls.setup = cls.host.replay("fixture")["setup"]
        cls.host.drop("fixture")
        # Initial replay hashes include the game source. Compare two custom
        # setups, just as the blind continuation runner does.
        cls.host.new("pool", seed=92, setup=cls.setup)
        cls.rows = cls.host.request("drillWindows", game="pool", seed=48201, first=0,
                                    count=4, salt=7, samples=1)["rows"]

    def test_identity_ignores_labels_and_input_order(self):
        net = Network()
        rows = [dict(row, score=object(), level=2) for row in self.rows]
        results = run_blind(self.host, self.setup, rows, net, net, batch_size=5)
        self.assertEqual({r["task"] for r in results}, {"lethal", "defense"})
        self.assertEqual(len(results), len(rows))
        for result, row in zip(results, rows):
            self.assertFalse(result["truncated"])
            self.assertEqual(result["revision"], row["revision"])
            self.assertEqual(result["level"], 2)
            self.assertIn(result["before_first_label"], [a["label"] for a in row["view"]["actions"]])
            self.assertIsInstance(result["before"], bool)
            for field in ("", "_spent", "_steps", "_first_kind", "_first_label", "_counter", "_don"):
                self.assertEqual(result["before"+field], result["after"+field])
        again = run_blind(self.host, self.setup, reversed(rows), net, net, batch_size=16)
        self.assertEqual(results, list(reversed(again)))
        self.assertEqual(self.host.status("pool")["revision"], 0)

    def test_different_counter_outcomes_from_same_private_prefix(self):
        rows = [row for row in self.rows if row["task"] == "defense"
                and row["view"]["phase"] == "counter"
                and row["view"]["battle"]["attackPower"] == row["view"]["battle"]["defensePower"]
                and [a["kind"] for a in alternatives(row["view"])] == ["resolve", "counter"]]
        self.assertTrue(rows)
        row = rows[0]
        old, new = object(), object()

        def pick(net, positions):
            self.assertEqual(len(positions), 1)
            position, = positions
            self.assertEqual(len(position), 4)
            self.assertTrue(all(isinstance(x, np.ndarray) for x in position))
            return [(np.array([1., 0.] if net is old else [0., 1.]), 0.)]

        with patch("learner.drill_match.infer", pick), TemporaryDirectory(dir=ROOT/"obj") as tmp:
            short, = run_blind(self.host, self.setup, [row], old, new, max_steps=1, save_dir=tmp)
            self.assertIs(short["before"], False)
            self.assertIsNone(short["after"])
            self.assertTrue(short["truncated"])
            self.assertFalse(list(Path(tmp).iterdir()))
            result, = run_blind(self.host, self.setup, [row], old, new, save_dir=tmp)
            self.assertFalse(result["truncated"])
            self.assertIs(result["before"], False)
            self.assertIs(result["after"], True)
            self.assertEqual((result["before_spent"], result["after_spent"]), (0, 1))
            self.assertGreater(result["after_counter"], 0)
            self.assertEqual((result["before_steps"], result["after_steps"]), (1, 2))
            source = self.host.request("drillReplay", game="pool", seed=row["seed"],
                                       first=row["first"], revision=row["revision"])
            for label in ("before", "after"):
                path = Path(tmp) / result[label+"_replay"]
                replay = json.loads(path.read_text(encoding="utf-8"))
                self.assertEqual(replay["steps"][:row["revision"]], source["steps"])
                self.assertEqual(replay["initial"], source["initial"])

    def test_bad_prefix_not_silently_replaced(self):
        bad = {**self.rows[0], "history":[{"audience":0, "type":"tampered"}]}
        with patch.object(self.host, "batch", wraps=self.host.batch) as requests:
            with self.assertRaisesRegex(ValueError, "reproduce"):
                run_blind(self.host, self.setup, [bad], None, None)
            names = {req[k] for req in requests.call_args_list[0].args[0] for k in ("game","to")}
        self.assertEqual(len(names), 3)
        for name in names:
            with self.assertRaises(EngineError):
                self.host.status(name)

    def test_defense_end_is_not_just_a_life_delta(self):
        frame = dict(actor=0, turn=17, actions=[], events=[])
        self.assertIsNone(_outcome("defense", 0, 17, dict(frame, battle={"target":3})))
        self.assertIsNone(_outcome("defense", 0, 17, dict(frame, actions=[{"kind":"acceptDamage"}])))
        for event, expected in (("damage", False), ("damagePrevented", True), ("lifeCost", True)):
            view = dict(frame, events=[{"type":event,"seat":0}])
            self.assertIs(_outcome("defense", 0, 17, view), expected)
        self.assertIs(_outcome("defense", 0, 17, dict(actor=-1, winner=1)), False)
        self.assertIs(_outcome("lethal", 0, 17, dict(frame, turn=18)), False)
        self.assertIs(_outcome("lethal", 0, 17, dict(actor=-1, winner=0)), True)
        self.assertIsNone(_outcome("lethal", 0, 17, frame))

    def test_turn_windows_score_the_match_and_switch_back_to_parent(self):
        # Three reproducible prefixes. The probes deliberately disagree:
        # the candidate ends its main phase and spends all available counters.
        windows = {(48201, 127): "offense", (48202, 14): "guard", (48202, 110): "guard"}
        rows = [dict(r, task=windows[r["seed"], r["revision"]], score=object())
                for r in self.rows if (r["seed"], r["revision"]) in windows]
        self.assertEqual(len(rows), 3)
        old, new = object(), object()

        def probe(net, positions):
            result = []
            for _, _, ids, a in positions:
                if net is old:
                    mask = (ids[:, 0] == _tag("action", "attack")) & (a[:, 22] == 1) & (a[:, 8] >= a[:, 16])
                else:
                    mask = (ids[:, 0] == _tag("action", "counter")) & (a[:, 39] == 1)
                p = np.zeros(len(ids))
                p[mask.argmax()] = 1.
                result.append((p, 0.))
            return result

        with patch("learner.drill_match.infer", probe), TemporaryDirectory(dir=ROOT/"obj") as tmp:
            short, = run_blind(self.host, self.setup, rows[:1], old, new, max_steps=1)
            self.assertTrue(short["truncated"])
            self.assertIsNone(short["after"])
            self.assertIs(short["after_turn_success"], False)
            attack, response, series = run_blind(self.host, self.setup, rows, old, new, save_dir=tmp)
            self.assertFalse(any(r["truncated"] for r in (attack, response, series)))
            # Passing misses this lethal. The parent can still win on a later turn.
            self.assertIs(attack["after_turn_success"], False)
            self.assertIs(attack["after"], True)
            self.assertEqual(attack["after_action_counts"], {"end": 1})
            self.assertEqual((attack["before_leader_attacks"], attack["after_leader_attacks"]), (2, 0))
            self.assertEqual((response["before_accepted"], response["after_accepted"]), (True, False))
            # Both controllers now defend lethal hits in the later turns.
            # The original decision still changes, including the number of
            # cards spent, even when it no longer changes the final winner.
            self.assertEqual((response["before"], response["after"]), (True, True))
            self.assertGreater(response["before_steps"], response["before_turn_steps"])
            self.assertEqual(response["first_change"], 0)
            self.assertEqual(response["after_spent"], response["after_action_counts"]["counter"])
            self.assertEqual(response["before_leader_attacks"], 1)
            # Earlier attack accepted in both arms. Divergence is later on.
            self.assertTrue(series["before_accepted"] and series["after_accepted"])
            self.assertEqual(series["after_leader_attacks"], 3)
            self.assertGreater(series["first_change"], 0)
            self.assertIs(series["after_turn_success"], True)
            self.assertIs(series["after"], False)
            self.assertNotIn("after_replay", response)
            # Use a separate natural disagreement to exercise both saved arms.
            sample = self.host.request("drillWindows", game="pool", seed=48211, first=0,
                                       count=1, salt=7, samples=1)["rows"]
            row = next(r for r in sample if r["revision"]==173)
            saved, = run_blind(self.host, self.setup, [dict(row,task="guard")], old, new, save_dir=tmp)
            self.assertEqual((saved["before"],saved["after"]), (True,False))
            self.assertTrue((Path(tmp)/saved["before_replay"]).exists())
            path = Path(tmp) / saved["after_replay"]
            steps = json.loads(path.read_text(encoding="utf-8"))["steps"][saved["revision"]:]
            self.assertEqual(len(steps), saved["after_steps"])
            self.assertGreater(len(steps), saved["after_turn_steps"])
            for i, step in enumerate(steps):
                self.assertEqual(step["analysis"]["candidate"],
                                 i < saved["after_turn_steps"] and step["seat"] == saved["seat"])

    def test_guard_block_and_attach_are_scoped_to_the_starting_turn(self):
        windows = {(48201, 127): "offense", (48202, 79): "guard"}
        rows = [dict(r, task=windows[r["seed"], r["revision"]])
                for r in self.rows if (r["seed"], r["revision"]) in windows]

        def choose(net, positions):
            result = []
            for _, _, ids, _ in positions:
                p = np.zeros(len(ids))
                p[np.isin(ids[:, 0], [_tag("action", "block"), _tag("action", "attach")]).argmax()] = 1.
                result.append((p, 0.))
            return result

        with patch("learner.drill_match.infer", choose):
            attack, defense = run_blind(self.host, self.setup, rows, None, None, max_steps=1)
        self.assertEqual(attack["before_attaches"], 1)
        self.assertEqual(defense["after_blocks"], 1)
        for data in (attack, defense):
            self.assertIsNone(data["first_change"])
            self.assertIsNone(data["after_accepted"])
            self.assertIsNone(data["before_turn_success"])
            self.assertTrue(data["truncated"])


if __name__ == "__main__":
    unittest.main()
