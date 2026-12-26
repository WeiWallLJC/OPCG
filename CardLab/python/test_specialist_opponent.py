"""Manual specialist previews use the same match path as a verified opponent."""
from hashlib import sha256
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


class SpecialistOpponentTests(unittest.TestCase):
    run_id = "specialist-op09-042-001"

    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.folder = self.root / "runs" / self.run_id
        self.folder.mkdir(parents=True)
        self.checkpoint = self.folder / "preview.pt"
        self.marker = self.folder / "preview.json"
        self.weights = Network().state_dict()

    def publish(self, games=16, **overrides):
        data = dict(format=1, schema=SCHEMA, leader="OP09-042", run=self.run_id,
                    parent="learn-007", games=games, target=500)
        data.update(overrides)
        torch.save(dict(data, model=self.weights), self.checkpoint)
        data["previewSha256"] = sha256(self.checkpoint.read_bytes()).hexdigest()
        self.marker.write_text(json.dumps(data), encoding="utf-8")

    def test_only_manual_selection_with_both_files(self):
        self.publish()
        self.assertIsNone(latest_verified(self.root))
        release = self.folder.parent / "learn-007"
        release.mkdir()
        (release / "policy.pt").write_bytes(b"verified fixture")
        (release / "complete.json").write_text(json.dumps(dict(
            promoted=True, policySha256=sha256(b"verified fixture").hexdigest())), encoding="utf-8")
        with patch("torch.load") as load:
            self.assertEqual(latest_verified(self.root), "learn-007")
            default, preview = models(self.root)
            self.assertTrue(default["verified"])
            self.assertFalse(preview.get("verified"))
            self.assertEqual(preview["name"], "巴基专项 · 16/500 局")
            self.marker.unlink()
            self.assertEqual(models(self.root), [default])
            with self.assertRaises(ValueError):
                Opponent(self.root, self.run_id)
            load.assert_not_called()

    def test_reject_wrong_leader_stale_marker_and_corruption(self):
        self.publish(leader="OP17-039")
        self.assertEqual(models(self.root), [])
        self.publish(games=501)
        self.assertEqual(models(self.root), [])
        self.publish()
        data = json.loads(self.marker.read_text(encoding="utf-8"))
        data["games"] += 1
        self.marker.write_text(json.dumps(data), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "不一致"):
            Opponent(self.root, self.run_id)
        self.checkpoint.write_bytes(b"broken")
        with patch("torch.load") as load:
            with self.assertRaisesRegex(ValueError, "文件损坏"):
                Opponent(self.root, self.run_id)
            load.assert_not_called()

    def test_specialist_shows_the_true_start_without_counting_previous_games_twice(self):
        self.publish()
        legacy = models(self.root)[0]["specialist"]
        self.assertNotIn("inheritedGames", legacy)
        self.publish(start_model="learn-007", inherited_games=0)
        self.assertEqual(models(self.root)[0]["specialist"]["startModel"], "learn-007")
        prior = "specialist-op09-042-000"
        self.publish(start_model=prior, inherited_games=150)
        info = models(self.root)[0]["specialist"]
        self.assertEqual((info["parent"], info["startModel"], info["inheritedGames"],
                          info["games"], info["target"]), ("learn-007", prior, 150, 16, 500))
        self.assertEqual(Opponent(self.root, self.run_id).specialist, info)
        marker = json.loads(self.marker.read_text(encoding="utf-8"))
        marker["inherited_games"] = 90
        self.marker.write_text(json.dumps(marker), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "不一致"):
            Opponent(self.root, self.run_id)

    def test_invalid_inheritance_is_not_offered_in_the_menu(self):
        for start, games in (("specialist-op17-039-000", 10), (self.run_id, 10),
                             ("learn-007", 10), ("learn-003", 0),
                             ("specialist-op09-042-000", 0), ("learn-007", -1),
                             ("specialist-op09-042-000", True)):
            with self.subTest(start=start, games=games):
                self.publish(start_model=start, inherited_games=games)
                self.assertEqual(models(self.root), [])

    @unittest.skipUnless((ROOT / "bin" / "Release" / "net8.0" / "CardLab.dll").is_file(),
                         "Build CardLab first")
    def test_match_keeps_weights_and_restricts_only_opponent(self):
        self.publish()
        client = self.enterContext(Client())
        table = Table(client, root=self.root)
        args = dict(op="start", opponent=self.run_id, left="meta-op17-039", right="meta-op09-042",
                    first=1, seed=32, single=True)
        original = table.call(args)
        self.assertEqual(original["specialist"]["games"], 16)
        self.assertNotIn("startingDeck", original["other"])
        self.publish(32)
        self.assertEqual(table.call(dict(op="view"))["specialist"]["games"], 16)
        table.call(dict(op="aiStep", sessionId=original["sessionId"], revision=original["revision"]))
        replay = client.replay("live")
        self.assertEqual(replay["steps"][0]["analysis"]["games"], 16)
        self.assertEqual(replay["steps"][0]["analysis"]["model"], self.run_id)
        with self.assertRaises(EngineError):
            table.call(dict(args, right="meta-op17-039"))
        custom = replay["setup"]
        custom["decks"].reverse()
        with self.assertRaises(EngineError):
            table.call(dict(op="start", opponent=self.run_id, setup=custom, seed=32, first=0))
        self.assertEqual(table.call(dict(op="view"))["sessionId"], original["sessionId"])
        self.assertEqual(table.call(args)["specialist"]["games"], 32)
        normal = table.call(dict(args, opponent="random", right="meta-op17-039"))
        self.assertNotIn("specialist", normal)


if __name__ == "__main__":
    unittest.main()
