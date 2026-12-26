import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from launcher_status import snapshot


class LauncherStatusTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()

    def save(self, run, data, name="metrics.json"):
        folder = self.root / "runs" / run
        folder.mkdir(parents=True, exist_ok=True)
        (folder / name).write_text(json.dumps(data), encoding="utf-8")
        return folder

    def test_missing_and_initial_model(self):
        empty = snapshot(self.root)
        self.assertEqual(empty["model"], "暂无实战版")
        self.assertEqual(empty["progress"], "暂无自对弈记录")
        self.assertIsNone(empty["summary"])
        self.save("first", dict(games=100, target=100, tests=[dict(games=100)],
                                eval=dict(wins=0, pairs=20)))
        self.save("first-paired", dict(games=999, target=999))
        status = snapshot(self.root)
        self.assertEqual(status["progress"], "first · 100 / 100 局")
        self.assertEqual(status["result"], "0 胜 40 负 · 0.0%")

    def test_real_release_differs_from_latest_job(self):
        verified = self.save("learn-007", dict(promoted=True,
                             policySha256=hashlib.sha256(b"policy").hexdigest()), "complete.json")
        (verified / "policy.pt").write_bytes(b"policy")
        self.save("learn-999", dict(games=8, target=12))
        folder = self.save("learn-1000", dict(games=3000, target=3000, pending=0,
                           tests=[dict(games=3000, final=True)], eval=dict(pairs=260, wins=307)))
        summary = folder / "训练总结.md"
        summary.write_text("已保存", encoding="utf-8")
        self.assertEqual(snapshot(self.root), dict(model="learn-007",
            progress="learn-1000 · 3,000 / 3,000 局", result="307 胜 213 负 · 59.0%",
            summary=summary))

    def test_partial_or_pending_never_uses_intermediate_score(self):
        for games, pending, tests, expected in (
                (10, 0, [], "进度已保存"), (20, 8, [], "等待验证结果"),
                (20, 0, [dict(final=False)], "已保存"),
                (20, 0, [dict(games=10)], "已保存")):
            self.save("learn-002", dict(games=games, target=20, pending=pending,
                      tests=tests, eval=dict(wins=6, pairs=4)))
            self.assertEqual(snapshot(self.root)["result"], expected)

    def test_first_batch_and_unreadable_checkpoint(self):
        folder = self.save("learn-008", ["--until=2000"], "job.json")
        self.assertEqual(snapshot(self.root)["progress"], "learn-008 · 0 / 2,000 局")
        (folder / "metrics.json").write_text("{", encoding="utf-8")
        (folder / "latest.pt").write_bytes(b"must not be read")
        self.assertEqual(snapshot(self.root)["progress"], "learn-008 · 进度暂不可用")
        self.save("learn-008", dict(games=2000, target=2000), "complete.json")
        self.assertEqual(snapshot(self.root)["result"], "已保存")
