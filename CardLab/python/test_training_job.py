"""Exercise the automatic launcher without starting any live training jobs."""
from contextlib import redirect_stderr, redirect_stdout
from hashlib import sha256
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import training_job as job
from learner.storage import exclusive, write


class TrainingJob(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(TemporaryDirectory())).resolve()
        self.runs = self.root/"runs"
        self.runs.mkdir()
        self.enterContext(patch.object(job, "ROOT", self.root))
        self.enterContext(redirect_stdout(StringIO()))

    def release(self, name):
        folder = self.runs/name
        folder.mkdir(exist_ok=True)
        policy = name.encode()
        (folder/"policy.pt").write_bytes(policy)
        write(folder/"complete.json", dict(promoted=True, policySha256=sha256(policy).hexdigest()))
        return folder

    def test_automatic_start_ignores_legacy_and_manual_experiments(self):
        source = self.release("basics-000")
        (self.runs/"first-paired").mkdir()
        (self.runs/"first-paired"/"latest.pt").touch()
        (self.runs/"learn-001").mkdir()
        (self.runs/"learn-001"/"candidate.pt").touch()
        with patch("builtins.input", return_value=""):
            folder, args = job.prepare(self.runs, [])
        self.assertEqual((folder.name, args.run, args.parent), ("learn-002", "learn-002", source.name))
        self.assertEqual((args.games, args.until, args.eval_pairs), (None, 100, 32))
        self.assertEqual(args.planning, "adaptive")
        self.assertEqual((source/"policy.pt").read_bytes(), b"basics-000")
        self.assertFalse((folder/"policy.pt").exists())

    def test_legacy_job_keeps_full_planning_on_restart(self):
        self.release("basics-000")
        folder, args = job.prepare(self.runs, ["--games", "8"])
        flags = [v for v in job.flags(args) if not v.startswith("--planning=")]
        write(folder/"job.json", flags)
        self.assertEqual(job.prepare(self.runs, [])[1].planning, "full")
        with self.assertRaises(ValueError):
            job.prepare(self.runs, ["--planning=adaptive"])

    def test_explicit_full_planning_survives_launcher_retry(self):
        self.release("basics-000")
        folder, args = job.prepare(self.runs, ["--planning=full", "--games", "8"])
        self.assertEqual(args.planning, "full")
        self.assertEqual(job.prepare(self.runs, []), (folder, args))

    def test_resume_before_first_snapshot_and_during_evaluation(self):
        self.release("basics-000")
        argv = ["--games", "8", "--eval-pairs", "2", "--workers=1", "--seed=0", "--device=cpu"]
        folder, first = job.prepare(self.runs, argv)
        self.assertEqual((first.run, first.until, first.seed), ("learn-000", 8, 0))
        self.release("learn-001")  # A new release cannot change an ongoing comparison.
        self.assertEqual(job.prepare(self.runs, []), (folder, first))
        (folder/"latest.pt").touch()
        write(folder/"metrics.json", dict(games=8, target=8, pending=2))
        self.assertEqual(job.prepare(self.runs, argv), (folder, first))
        with self.assertRaisesRegex(ValueError, "尚未完成"):
            job.prepare(self.runs, ["--games", "10"])
        with self.assertRaisesRegex(ValueError, "尚未完成"):
            job.prepare(self.runs, ["--parent", "learn-001", "--until", "8"])
        write(folder/"complete.json", dict(promoted=False))
        next_folder, nxt = job.prepare(self.runs, ["--games", "500"])
        self.assertEqual((next_folder.name, nxt.parent, nxt.eval_pairs),
                         ("learn-002", "learn-001", max(64, len(job.EXAM_DECKS.split(",")))))
        self.assertEqual(job.default_eval_pairs(500, "left:right", 32), 64)

    def test_candidate_continuation_keeps_verified_parent_and_new_target(self):
        import torch
        from train import parent_identity, candidate_start
        baseline = self.release("basics-000")
        folder = self.runs/"learn-004"
        folder.mkdir()
        write(folder/"complete.json", dict(promoted=False, games=500, target=500, parent=baseline.name))
        argv = ["--from-candidate", folder.name, "--games", "10000", "--eval-pairs", "256"]
        settings = job.options(["--run", "learn-005", "--parent", baseline.name, *argv])
        identity = dict(rules="r", definitions="d", decks="a:b", schema=1)
        identity.update(parent_identity(settings, (baseline/"policy.pt").read_bytes()))
        weights = dict(model={"score":torch.tensor([2.])}, games=500, schema=1)
        write(folder/"candidate.pt", weights)
        write(folder/"latest.pt", {**identity, **weights, "pairs":64, "target":500,
                                   "pending":0, "experience":{"labels":[1]}})
        with patch("train.deck_identity", return_value=([], [], identity.copy())):
            target, first = job.prepare(self.runs, argv)
        self.assertEqual((first.from_candidate, first.parent, first.until, first.eval_pairs),
                         (folder.name, baseline.name, 10000, 256))
        self.assertEqual(job.prepare(self.runs, []), (target, first))
        self.assertEqual(job.latest_verified(self.root), baseline.name)
        _, info = candidate_start(self.runs, first, identity)
        self.assertEqual(info["sha256"], sha256((folder/"candidate.pt").read_bytes()).hexdigest())
        with self.assertRaises(ValueError):
            candidate_start(self.runs, first, {**identity, "rules":"changed"})
        write(folder/"candidate.pt", {**weights, "model":{"score":torch.tensor([3.])}})
        with self.assertRaises(ValueError):
            candidate_start(self.runs, first, identity)

    def test_missing_candidate_does_not_create_a_pending_job(self):
        self.release("basics-000")
        (self.runs/"learn-004").mkdir()
        with patch("train.deck_identity", return_value=([],[],{})), self.assertRaises(ValueError):
            job.prepare(self.runs, ["--from-candidate", "learn-004", "--games", "10000"])
        self.assertFalse((self.runs/"learn-005").exists())
        with redirect_stderr(StringIO()), self.assertRaises(SystemExit):
            job.prepare(self.runs, ["--from-candidate", "../learn-004"])

    def test_failure_retries_original_task_with_cpu_fallback(self):
        self.release("basics-000")
        calls = []

        def child(cmd, log):
            args = job.options(cmd[len(job.TRAIN):])
            calls.append(args)
            if len(calls) < 3:
                return 1
            write(log.parent/"complete.json", dict(promoted=False, parent="basics-000", games=4, target=4))
            return 0

        with patch.object(job, "execute", side_effect=child), patch("time.sleep"):
            self.assertEqual(job.run(["--games", "4", "--device=cuda"]), 0)
        self.assertEqual([x.device for x in calls], ["cuda", "cpu", "cpu"])
        self.assertEqual({(x.run, x.until, x.seed) for x in calls}, {("learn-000", 4, calls[0].seed)})
        _, args = job.prepare(self.runs, ["--games", "8"])
        self.assertEqual((args.run, args.parent), ("learn-001", "basics-000"))

    def test_numbering_and_promoted_source_across_four_digits(self):
        self.release("basics-003")
        self.release("learn-999")
        self.release("learn-1000")
        _, args = job.prepare(self.runs, ["--until", "2", "--eval-pairs=0"])
        self.assertEqual((args.run, args.parent, args.eval_pairs), ("learn-1001", "learn-1000", 0))

    def test_fresh_checkout_only_bootstraps_without_a_release(self):
        folder, args = job.prepare(self.runs, ["--games", "8"])
        self.assertEqual((folder.name, args.parent, args.until), ("first", None, 8))
        broken = self.release("basics-000")
        (broken/"policy.pt").write_bytes(b"wrong")
        with self.assertRaisesRegex(ValueError, "实战模型"):
            job.prepare(self.runs, ["--games", "8"])

    def test_no_job_on_invalid_flags_and_no_duplicate_launcher(self):
        self.release("basics-000")
        with redirect_stderr(StringIO()), self.assertRaises(SystemExit):
            job.prepare(self.runs, ["--games", "0"])
        with exclusive(self.runs), self.assertRaisesRegex(RuntimeError, "已在运行"):
            job.run(["--games", "8"])
        self.assertFalse((self.runs/"learn-000").exists())

    def test_corrupt_job_does_not_train_another_model(self):
        self.release("basics-000")
        folder, _ = job.prepare(self.runs, ["--games", "8"])
        saved = json.loads((folder/"job.json").read_text("utf-8"))
        write(folder/"job.json", [*saved, "--run=learn-004"])
        with patch.object(job, "execute") as execute, self.assertRaisesRegex(ValueError, "未完成"):
            job.run([])
        execute.assert_not_called()

    def test_explicit_run_and_deck_list_keep_cli(self):
        for argv in (["--run=practice", "--games", "20"], ["--list-decks"]):
            with patch.object(job.subprocess, "run") as child:
                child.return_value.returncode = 0
                self.assertEqual(job.run(argv), 0)
                child.assert_called_once_with(job.TRAIN+argv, cwd=self.root)
        self.assertEqual(list(self.runs.iterdir()), [])


if __name__ == "__main__":
    unittest.main()
