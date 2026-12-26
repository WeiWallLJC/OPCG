"""Finished, unpromoted self-play models are opt-in opponents only."""
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import torch

from cardlab import Client, EngineError, ROOT
from learner.features import SCHEMA
from learner.model import Network
from learner.opponent import Opponent, latest_verified, models
from web import Table


class CandidatePreviewTests(unittest.TestCase):
    preview = "learn-010-preview"

    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads, torch.get_num_threads())
        torch.set_num_threads(1)
        with torch.random.fork_rng(devices=[]):
            buf = BytesIO()
            torch.save(dict(schema=SCHEMA, games=500, model=Network().state_dict()), buf)
        cls.payload = buf.getvalue()
        cls.digest = sha256(cls.payload).hexdigest()

    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory())).resolve()
        self.runs = self.root / "runs"
        self.folder = self.runs / "learn-010"
        self.folder.mkdir(parents=True)
        self.marker = self.folder / "complete.json"
        self.checkpoint = self.folder / "candidate.pt"
        self.record = dict(games=500, target=500, parent="learn-007", promoted=False)

    def publish(self, **changes):
        self.checkpoint.write_bytes(self.payload)
        self.marker.write_text(json.dumps({**self.record, **changes}), encoding="utf-8")

    def unavailable(self):
        self.assertNotIn(self.preview, [m["id"] for m in models(self.root)])
        with self.assertRaises(ValueError):
            Opponent(self.root, self.preview)

    def test_legacy_marker_needs_no_training_directory_or_parent_weights(self):
        self.publish()
        with patch("torch.load") as load:
            entry, = models(self.root)
            self.assertEqual(entry["id"], self.preview)
            self.assertIn("候选", entry["name"])
            self.assertIn("learn-010", entry["name"])
            self.assertEqual(entry["candidate"]["games"], 500)
            self.assertEqual(entry["candidate"]["parent"], "learn-007")
            self.assertFalse(entry.get("verified"))
            self.assertIsNone(latest_verified(self.root))
            with self.assertRaises(ValueError):
                Opponent(self.root, "learn-010")
            load.assert_not_called()
        bot = Opponent(self.root, self.preview)
        self.assertEqual((bot.model_id, bot.games), (self.preview, 500))
        self.assertFalse((self.folder / "policy.pt").exists())

    def test_descriptive_labels_follow_matching_reports_only(self):
        self.publish()
        report = self.folder / "metrics.json"
        data = dict(games=500, parent="learn-007", pending=0,
                    config=dict(run="learn-010", from_candidate="learn-009"),
                    counts=dict(plan_games=500, tree_positions=2002, outlook_checks=1955),
                    loss=dict(outlook=dict(games=6000)), eval=dict(wins=72, pairs=65),
                    examples=[dict(hand="private cards")])
        report.write_text(json.dumps(data), encoding="utf-8")
        entry, = models(self.root)
        self.assertIn("跨回合", entry["name"])
        self.assertNotIn("private cards", json.dumps(entry))
        training = entry["training"]
        self.assertEqual((training["games"], training["resourceGames"]), (500, 6000))
        self.assertEqual((training["source"], training["parent"]), ("learn-009", "learn-007"))
        self.assertEqual((training["wins"], training["matches"]), (72, 130))
        self.assertFalse(training.get("adaptive"))
        for changes in [dict(games=499), dict(pending=65), dict(parent="learn-005"),
                        dict(config=dict(run="learn-009"))]:
            with self.subTest(changes=changes):
                report.write_text(json.dumps({**data, **changes}), encoding="utf-8")
                entry, = models(self.root)
                self.assertNotIn("跨回合", entry["name"])
                self.assertNotIn("wins", entry["training"])

    def test_numeric_order_and_release_defaults_are_independent(self):
        self.publish()
        for key in ("learn-999", "learn-1000"):
            run = self.runs / key
            run.mkdir()
            (run / "candidate.pt").write_bytes(self.payload)
            (run / "complete.json").write_text(json.dumps(self.record), encoding="utf-8")
        parent = self.runs / "learn-007"
        parent.mkdir()
        (parent / "policy.pt").write_bytes(self.payload)
        (parent / "candidate.pt").write_bytes(self.payload)
        (parent / "complete.json").write_text(json.dumps(dict(
            self.record, promoted=True, parent="basics-000", policySha256=self.digest)), encoding="utf-8")
        entries = models(self.root)
        self.assertIn("正式", next(m["name"] for m in entries if m["id"] == "learn-007"))
        self.assertEqual([m["id"] for m in entries if m.get("candidate")],
                         ["learn-1000-preview", "learn-999-preview", self.preview])
        self.assertEqual(latest_verified(self.root), "learn-007")
        self.assertEqual(Opponent(self.root, "learn-007").games, 500)
        with self.assertRaises(ValueError):
            Opponent(self.root, "learn-007-preview")

    def test_reject_incomplete_inconsistent_and_malformed_runs(self):
        with patch("torch.load") as load:
            self.checkpoint.write_bytes(self.payload)
            self.unavailable()
            for raw in ["{", "[]", "null", "{}",
                        json.dumps({k:v for k,v in self.record.items() if k != "promoted"})]:
                self.marker.write_text(raw, encoding="utf-8")
                self.unavailable()
            for changes in [dict(promoted=True), dict(promoted="false"), dict(promoted=0),
                            dict(games=0, target=0), dict(games=True, target=True),
                            dict(games=499), dict(target=500.0), dict(parent="../learn-007"),
                            dict(parent="learn-007-preview"), dict(parent=None)]:
                with self.subTest(changes=changes):
                    self.publish(**changes)
                    self.unavailable()
            self.publish()
            self.checkpoint.rename(self.folder / "latest.pt")
            self.unavailable()
            self.checkpoint.touch()
            self.unavailable()
            self.publish()
            (self.folder / "policy.pt").write_bytes(self.payload)
            self.unavailable()
            load.assert_not_called()

    def test_open_rechecks_digest_and_weight_game_count(self):
        self.publish(candidateSha256=self.digest)
        self.assertEqual(Opponent(self.root, self.preview).games, 500)
        self.checkpoint.write_bytes(self.payload + b"changed")
        with patch("torch.load") as load:
            self.unavailable()
            load.assert_not_called()
        self.publish(games=501, target=501, candidateSha256=self.digest)
        with self.assertRaises(ValueError):
            Opponent(self.root, self.preview)

    def test_virtual_id_cannot_be_shadowed_or_redirected(self):
        self.publish()
        shadow = self.runs / self.preview
        shadow.mkdir()
        (shadow / "policy.pt").write_bytes(b"not a model")
        self.assertEqual([m["id"] for m in models(self.root)], [self.preview])
        self.assertEqual(Opponent(self.root, self.preview).games, 500)
        resolve = Path.resolve
        def redirected(path, *args, **kwargs):
            if path == replaced:
                return self.root / path.name
            return resolve(path, *args, **kwargs)
        with patch("torch.load") as load:
            for replaced in (self.checkpoint, self.marker):
                with self.subTest(file=replaced.name), patch.object(Path, "resolve", redirected):
                    self.unavailable()
            for invalid in ("../learn-010-preview", "learn-010-preview-preview",
                            "learn-010/preview", "basics-000-preview"):
                with self.assertRaises(ValueError):
                    Opponent(self.root, invalid)
            load.assert_not_called()

    @unittest.skipUnless((ROOT / "bin" / "Release" / "net8.0" / "CardLab.dll").is_file(),
                         "Build CardLab first")
    def test_match_and_replay_keep_preview_id_even_if_weights_change(self):
        self.publish(candidateSha256=self.digest)
        client = self.enterContext(Client())
        table = Table(client, root=self.root)
        start = dict(op="start", opponent=self.preview, left="meta-op17-039",
                     right="meta-op09-042", first=1, seed=32, single=True)
        state = table.call(start)
        self.assertEqual(state["opponent"], self.preview)
        self.assertNotIn("specialist", state)
        self.checkpoint.write_bytes(b"changed after start")
        table.call(dict(op="aiStep", sessionId=state["sessionId"], revision=state["revision"]))
        info = client.replay("live")["steps"][0]["analysis"]
        self.assertEqual((info["model"], info["games"]), (self.preview, 500))
        with self.assertRaises(EngineError):
            table.call(start)
        self.assertEqual(table.call(dict(op="view"))["sessionId"], state["sessionId"])


if __name__ == "__main__":
    unittest.main()
