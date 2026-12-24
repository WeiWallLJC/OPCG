"""在 CardLab 下运行 python -B python/test_training.py，使用真实裁判与临时目录。"""
import copy
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

from cardlab import Client, EngineError, ProtocolError, don_combinations, rollout
from example import random_policy
from training import _digest, _episode, transitions, write_jsonl


class DonTests(unittest.TestCase):
    def test_expand_without_permutations(self):
        self.assertEqual(list(don_combinations({"kind": "keep"})), [None])
        spec = dict(zone="active", destination="rested", count=2, eligible=[14, 15, 16])
        mixed = dict(zone="field", destination="deck", count=2, eligible=[11, 16, 18])
        self.assertEqual(list(don_combinations(dict(don=mixed))), [[11, 16], [11, 18], [16, 18]])
        self.assertEqual(list(don_combinations(dict(don=spec))), [[14, 15], [14, 16], [15, 16]])
        for bad in (dict(eligible=[11, 11]), dict(eligible=[0, 11]), dict(eligible=[True, 17]),
                    dict(count=4), dict(count=-1), dict(zone="other"), dict(destination="unknown")):
            with self.subTest(bad=bad), self.assertRaises(ProtocolError):
                list(don_combinations(dict(don=spec | bad)))

    def test_episode_preserves_legacy_but_distinguishes_payments(self):
        old = dict(initial="opening", steps=[dict(key="keep"), dict(key="play")])
        self.assertEqual(_episode(old), _digest(["episode-v1", "opening", ["keep", "play"]]))
        first, second = copy.deepcopy(old), copy.deepcopy(old)
        first["steps"][1]["donIds"] = [1, 2]
        second["steps"][1]["donIds"] = [1, 3]
        self.assertEqual(len({_episode(old), _episode(first), _episode(second)}), 3)


class TrainingTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        host = cls.host = Client()
        cls.addClassCleanup(host.close)
        first = host.new("fixture", seed=9918, first=1)
        cls.incomplete = host.replay("fixture")
        host.fork("fixture", "branch")
        for index, name in enumerate(("fixture", "branch")):
            view = host.observe(name, first["actor"])
            key = view["actions"][index]["key"]
            state = host.step(name, first["actor"], 0, key, analysis={
                "policy": "model-1.1", "sampleProbability": .5, "comment": "private-sentinel",
                "other": {"hand": ["private-sentinel"]}})
            rollout(host, name, state, (random_policy(100), random_policy(200)))
        cls.record = host.replay("fixture")
        cls.branch = host.replay("branch")
        cls.rows = transitions(host, cls.record)

    def test_every_decision_matches_its_own_seat(self):
        frames = [self.host.journal("fixture", f"p{i}")["frames"] for i in (0, 1)]
        winner = self.host.status("fixture")["winner"]
        self.assertEqual(len(self.rows), len(self.record["steps"]))
        self.assertTrue(any(r["nextActor"] == r["seat"] for r in self.rows))
        self.assertTrue(any(r["nextActor"] == 1 - r["seat"] for r in self.rows))
        for i, (row, entry) in enumerate(zip(self.rows, self.record["steps"], strict=True)):
            seat = entry["seat"]
            self.assertEqual((row["step"], row["seat"], row["key"]), (i, seat, entry["key"]))
            self.assertEqual(row["obs"], frames[seat][i]["view"])
            self.assertEqual(row["nextObs"], frames[seat][i + 1]["view"])
            self.assertEqual(row["nextActor"], row["nextObs"]["actor"])
            self.assertEqual(row["legal"], [m["key"] for m in row["obs"]["actions"]])
            self.assertEqual(row["legal"][row["selected"]], row["key"])
            self.assertEqual(row.get("donIds"), entry.get("donIds"))
            if "donIds" in entry:
                action = row["obs"]["actions"][row["selected"]]
                self.assertIn(set(entry["donIds"]), map(set, don_combinations(action)))
            self.assertEqual(row["done"], i == len(self.rows) - 1)
            self.assertEqual(row["outcome"], 1 if seat == winner else -1)
            for view in (row["obs"], row["nextObs"]):
                self.assertFalse({"viewed", "hand"} & view["other"].keys())
                self.assertTrue(all(e["audience"] in (-1, seat) for e in view["events"]))

    def test_branches_stay_together(self):
        other = transitions(self.host, self.branch)
        self.assertNotEqual(other[0]["episode"], self.rows[0]["episode"])
        self.assertEqual(len({(r["group"], r["split"]) for r in other + self.rows}), 1)

    def test_original_sample_replays_without_numbered_don(self):
        sample = Path(__file__).resolve().parents[1] / "蓝色示例复盘.json"
        original = json.loads(sample.read_text(encoding="utf-8-sig"))
        rows = transitions(self.host, original)
        self.assertEqual(len(rows), len(original["steps"]))
        self.assertFalse(any("donIds" in row or "don" in row["obs"]["me"] for row in rows))
        self.assertEqual(rows[0]["episode"], _digest(["episode-v1", original["initial"],
                                                      [s["key"] for s in original["steps"]]]))

    def test_op01_deck_search_and_blind_selection(self):
        path = Path(__file__).resolve().parents[1] / "OP01示例复盘.json"
        record = json.loads(path.read_text(encoding="utf-8-sig"))
        rows = transitions(self.host, record)
        self.assertEqual(len(rows), len(record["steps"]))
        deck = rows[4]["obs"]["me"]
        self.assertTrue(deck["deckSearch"])
        self.assertEqual(deck["search"], sorted(deck["search"]))
        before, after = rows[7]["obs"], rows[7]["nextObs"]
        self.assertEqual(before["other"]["shownHand"], ["OP01-116"])
        self.assertNotIn("hand", before["other"])
        self.assertEqual(len(before["actions"]), 10)
        self.assertTrue(all(a["kind"] == "revealEnemy" and len(a["targets"]) == 2 for a in before["actions"]))
        shown = [e["card"] for e in after["events"] if e["type"] == "show"]
        self.assertEqual(len(shown), 2)
        self.assertEqual(after["other"]["shownHand"], ["OP01-116", *shown])
        self.assertEqual(rows[11]["obs"]["me"]["search"][2], "OP01-104")
        self.host.load("op01", record)
        public = self.host.journal("op01", "public")["frames"]
        for frame in public:
            self.assertNotIn("decision", frame)
            for side in ("me", "other"):
                self.assertNotIn("search", frame["view"][side])
                self.assertNotIn("hand", frame["view"][side])

    def test_payment_fork_only_changes_episode(self):
        if self.record["rules"] in ("lab-rules-1", "lab-rules-2"):
            self.skipTest("Old engine has no numbered DON")
        # Use identical action keys for all steps on the fork, changing only one
        # physical choice. The game outcome and the opening split must be stable.
        host = self.host
        host.fork("fixture", "other-don")
        try:
            first = next(r for r in self.rows if r.get("donIds") and
                         len(r["obs"]["actions"][r["selected"]]["don"]["eligible"]) > len(r["donIds"]))
            host.undo("other-don", len(self.rows) - first["step"])
            action = first["obs"]["actions"][first["selected"]]
            different = next(ids for ids in don_combinations(action) if set(ids) != set(first["donIds"]))
            for entry in self.record["steps"][first["step"]:]:
                ids = different if entry["revision"] == first["step"] else None
                host.step("other-don", entry["seat"], entry["revision"], entry["key"], don_ids=ids)
            other = transitions(host, host.replay("other-don"))
            self.assertEqual([r["key"] for r in other], [r["key"] for r in self.rows])
            self.assertEqual(set(other[first["step"]]["donIds"]), set(different))
            self.assertNotEqual(other[0]["episode"], first["episode"])
            self.assertEqual((other[0]["group"], other[0]["split"]), (first["group"], first["split"]))
        finally:
            host.drop("other-don")

    def test_private_fields_and_optional_metadata(self):
        self.assertNotIn("policy", self.rows[0])
        self.assertNotIn("sampleProbability", self.rows[0])
        kept = transitions(self.host, self.record, keep_policy=True)
        self.assertEqual(kept[0], dict(self.rows[0], policy="model-1.1", sampleProbability=.5))
        serialized = json.dumps(kept)
        for forbidden in ("private-sentinel", '"analysis"', '"seed"', '"setup"', '"privateState"',
                          self.record["initial"], self.record["steps"][0]["check"]):
            self.assertNotIn(forbidden, serialized)
        bad = copy.deepcopy(self.record)
        bad["steps"][0]["analysis"]["sampleProbability"] = 1.1
        with self.assertRaises(ValueError):
            transitions(self.host, bad, keep_policy=True)

    def test_unfinished_or_corrupt_never_labeled(self):
        with self.assertRaises(ValueError):
            transitions(self.host, self.incomplete)
        with self.assertRaises(ValueError):
            transitions(self.host, self.host.journal("fixture", "public"))
        bad = copy.deepcopy(self.record)
        bad["steps"][-1]["check"] = "wrong"
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "rejected.jsonl"
            with self.assertRaises(EngineError):
                write_jsonl(self.host, [self.record, bad], path)
            self.assertFalse(path.exists())

    def test_cli(self):
        with tempfile.TemporaryDirectory() as directory:
            source = Path(directory) / "input.json"
            dest = Path(directory) / "samples.jsonl"
            wrapper = dict(schema="private-trajectory-v1", replay=self.record, final={"winner": -1})
            source.write_text(json.dumps(wrapper), encoding="utf-8")
            subprocess.run([sys.executable, "-B", str(Path(__file__).with_name("training.py")),
                            str(source), "--out", str(dest)], check=True, capture_output=True)
            self.assertEqual([json.loads(line) for line in dest.read_text("utf-8").splitlines()], self.rows)
            with self.assertRaises(FileExistsError):
                write_jsonl(self.host, [self.record], source)
            self.assertEqual(json.loads(source.read_text("utf-8")), wrapper)


if __name__ == "__main__":
    unittest.main()
