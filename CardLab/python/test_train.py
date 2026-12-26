"""Integration checks on disposable models and a private worker."""
from collections import deque
from contextlib import redirect_stdout
from io import StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import numpy as np
import torch

from cardlab import Client, ROOT
from deckstore import PRESETS
from learner.arena import Episode, outcome_policy, paired_result
from learner.storage import pack, unpack, write
from learner.summary import _by_deck, markdown
from learner.model import Network, infer
from learner.paired import improve
from train import game_seed, options, train


class Learning(unittest.TestCase):
    def test_compare_same_deck_across_seats(self):
        rows = [dict(pair=0, first=1, leftWon=True, rightWon=False),
                dict(pair=1, first=0, leftWon=True, rightWon=True)]
        note = _by_deck(dict(eval_pairings=["甲 对阵 乙", "丙 对阵 甲"], eval=dict(matchups=rows)))
        self.assertIn("| 甲 | 2 | 2 | 1 |", note)
        self.assertIn("| 乙 | 1 | 0 | 0 |", note)
        self.assertIn("| 丙 | 1 | 1 | 0 |", note)
        self.assertIn("先手 1 胜 1 负，后手 2 胜 0 负", note[0])

    def test_pairing(self):
        def pair(seed, winners):
            result = [Episode(seed, seed%2, seat) for seat in range(2)]
            for game, winner in zip(result, winners):
                game.final = dict(winner=winner)
            return result
        split = sum([pair(i, [0, 0]) for i in range(20)], [])
        result = paired_result(split)
        self.assertEqual(result["wins"], 20)
        self.assertEqual(result["split"], 20)
        self.assertEqual(result["p"], 1)
        self.assertFalse(result["promote"])
        sweep = sum([pair(i, [0, 1]) for i in range(20)], [])
        self.assertTrue(paired_result(sweep)["promote"])
        self.assertFalse(paired_result(sweep[:-2])["promote"])
        with self.assertRaises(ValueError):
            paired_result(sweep[1:3])
        for i in range(1000):
            self.assertLessEqual(game_seed(12, i, False), 10**9)
            self.assertGreater(game_seed(12, i, True), 10**9)

    def test_outcome_update(self):
        for prior in (np.array([.9, .1]), np.array([.002, .001, .997])):
            won = outcome_policy(prior, 0, 0., 1.)
            lost = outcome_policy(prior, 0, 0., -1.)
            self.assertGreater(won[0], prior[0])
            self.assertLess(lost[0], prior[0])
            for row in (won, lost):
                self.assertAlmostEqual(float(sum(row)), 1., places=6)
                self.assertTrue(np.min(row) >= 0)
        result = outcome_policy(np.array([1., 0.]), 0, 0., -1.)
        self.assertGreater(result[1], 0)

    def test_preference_uses_advantage_and_preserves_value(self):
        threads = torch.get_num_threads()
        self.addCleanup(torch.set_num_threads, threads)
        torch.set_num_threads(1)
        torch.manual_seed(81)
        net = Network()
        pos = (np.zeros((1,12), np.int32), np.zeros((1,64), np.float32),
               np.zeros((2,12), np.int32), np.zeros((2,64), np.float32))
        pos[2][0,0], pos[2][1,0] = 91, 92
        (before, v0), = infer(net, [pos])
        improve(net, [(pos, 1.)]*16, seed=4, passes=3)
        (after, v1), = infer(net, [pos])
        self.assertGreater(after[0], before[0])
        self.assertEqual(v0, v1)

    def test_replay_memory(self):
        def sample(ns, na):
            pos = tuple(np.ones((n, 3), typ) for n in (ns, na) for typ in (np.int32, np.float32))
            return pos, np.full(na, 1/na, np.float32), -1.
        memory = deque([sample(1, 7), sample(10, 2)])
        rebuilt = unpack(pack(memory))
        for (p, dist, z), (p2, dist2, z2) in zip(memory, rebuilt, strict=True):
            for first, second in zip(p, p2, strict=True):
                np.testing.assert_array_equal(first, second)
            np.testing.assert_array_equal(dist, dist2)
            self.assertEqual(z, z2)

    def test_atomic_write(self):
        with TemporaryDirectory(dir=ROOT/"obj") as tmp:
            path = Path(tmp)/"checkpoint.json"
            write(path, dict(old=12))
            with self.assertRaises(ValueError):
                write(path, dict(bad=float("nan")))
            self.assertEqual(json.loads(path.read_text()), dict(old=12))
            self.assertEqual(list(Path(tmp).glob("*.tmp")), [])

    def test_windows_busy_reader(self):
        with TemporaryDirectory(dir=ROOT/"obj") as tmp:
            path = Path(tmp)/"model.json"
            original, attempts = Path.replace, []
            def busy(source, target):
                attempts.append(source)
                if len(attempts) == 1:
                    raise PermissionError("reader is closing")
                return original(source, target)
            with patch.object(Path, "replace", busy):
                write(path, {"games": 42})
            self.assertEqual(len(attempts), 2)
            self.assertEqual(attempts[0], attempts[1])
            self.assertEqual(json.loads(path.read_text()), {"games":42})

    def test_recovery_and_replay(self):
        with patch("sys.argv", ["train", "--device", "cpu", "--workers", "1", "--parallel", "1",
                                "--decks", ":".join(list(PRESETS)[:2]), "--until", "1", "--eval-pairs", "1",
                                "--batch-size", "8", "--updates", "2", "--simulations", "2"]):
            args = options()
        with TemporaryDirectory(dir=ROOT/"obj") as tmp, redirect_stdout(StringIO()):
            folder = Path(tmp)
            threads = torch.get_num_threads()
            self.addCleanup(torch.set_num_threads, threads)
            def load():
                return torch.load(folder/"latest.pt", weights_only=True, map_location="cpu")

            with patch("train.evaluate", side_effect=RuntimeError("interrupted")):
                with self.assertRaisesRegex(RuntimeError, "interrupted"):
                    train(args, folder)
            saved = load()
            self.assertEqual((saved["games"], saved["pending"]), (1, 1))
            self.assertTrue(any(not torch.equal(t, saved["reference"][k]) for k,t in saved["model"].items()))
            train(args, folder)
            checked = load()
            self.assertEqual((checked["games"], checked["pending"], checked["evaluated"]), (1,0,1))
            self.assertEqual(checked["report"]["eval"]["pairs"], 1)
            entry, = checked["report"]["eval"]["matchups"]
            self.assertEqual(entry["leftWon"] + entry["rightWon"], checked["report"]["eval"]["wins"])
            self.assertIn("未训练", markdown(checked["report"]))
            args.until = 2
            train(args, folder)
            second = load()
            self.assertEqual(second["games"], 2)
            self.assertEqual(second["evaluated"], 2)
            self.assertGreater(len(unpack(second["memory"])), len(unpack(checked["memory"])))
            replay = json.loads((folder/"最近一局.json").read_text("utf-8"))
            with Client() as client:
                self.assertIn(client.load("replay", replay)["winner"], (0, 1))
            args.decks = ":".join(list(PRESETS)[:2][::-1])
            with self.assertRaisesRegex(ValueError, "不一致"):
                train(args, folder)


if __name__ == "__main__":
    unittest.main()
