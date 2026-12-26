"""Local checkpoint discovery and use, without starting the HTTP server."""
from hashlib import sha256
import json
from pathlib import Path
import random
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

import numpy as np
import torch

from cardlab import Client
from learner.features import SCHEMA, encode
from learner.model import Network, infer, update
from learner.opponent import Opponent, is_verified, latest_verified, models
from learner.search import Point, advance_history
from learner.selection import Selector


class OpponentTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        threads = torch.get_num_threads()
        cls.addClassCleanup(torch.set_num_threads, threads)
        torch.set_num_threads(1)

    def test_model_discovery_without_site_packages(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            self.assertEqual(models(root), [])
            for name in ["ok-01", "invalid.name", "z"*49, "incomplete"]:
                run = root / "runs" / name
                run.mkdir(parents=True)
                if name != "incomplete":
                    (run / "policy.pt").write_bytes(b"invalid")
            self.assertEqual(models(root), [{"id": "ok-01", "name": "实验模型 · ok-01"}])
            code = ("from pathlib import Path; import sys; from learner.opponent import models;"
                    "assert models(Path(sys.argv[1]))[0]['id']=='ok-01';"
                    "assert 'torch' not in sys.modules and 'numpy' not in sys.modules")
            subprocess.run([sys.executable, "-B", "-S", "-c", code, tmp],
                           cwd=Path(__file__).parent, check=True)
            for run_id in ["", "../ok-01", "a/../../ok-01", "ok-01", "incomplete"]:
                with self.assertRaises(ValueError):
                    Opponent(root, run_id)

    def test_loaded_opponent_uses_only_actor_view(self):
        with tempfile.TemporaryDirectory() as tmp, Client() as client:
            root = Path(tmp)
            run = root / "runs" / "small"
            run.mkdir(parents=True)
            checkpoint = {"schema": SCHEMA, "games": 15, "model": Network().state_dict()}
            torch.save(checkpoint, run / "policy.pt")
            bot = Opponent(root, "small")
            state = client.new("opponent", 113, sample="demo")
            human = client.observe("opponent", 0)
            with self.assertRaises(ValueError):
                bot.choose(human)
            client.step("opponent", 0, state["revision"], human["actions"][0]["key"])
            bot.record(human)
            self.assertTrue(all(e.get("audience", -1) == -1 for e in bot._history))
            old = bot._history.copy()
            view = client.observe("opponent", 1)
            move, info = bot.choose(view)
            self.assertEqual(bot._history, old)
            self.assertIn(move, view["actions"])
            self.assertEqual(info["games"], 15)
            self.assertEqual(info["sampleProbability"], 1.)
            self.assertTrue(0 < info["prior"] <= 1)
            self.assertEqual(info["selection"], "argmax")
            self.assertTrue(-1 <= info["actorValue"] <= 1)
            client.step("opponent", 1, view["revision"], move["key"], analysis=info)
            bot.record(view)
            self.assertTrue(all(e.get("audience", -1) in (-1, 1) for e in bot._history))

    def test_verified_release_order_digest_and_direct_open(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            runs = root / "runs"
            self.assertIsNone(latest_verified(root))
            old = runs / "basics-000"
            old.mkdir(parents=True)
            torch.save(dict(schema=SCHEMA, games=13, model=Network().state_dict()), old / "policy.pt")
            blob = (old / "policy.pt").read_bytes()
            (old / "complete.json").write_text('{"promoted":true}', encoding="utf-8")
            self.assertEqual(latest_verified(root), "basics-000")
            digest = sha256(blob).hexdigest()
            for key, result in [("learn-998", False), ("learn-999", True),
                                ("learn-1000", True), ("learn-1001", "true")]:
                folder = runs / key
                folder.mkdir()
                (folder / "policy.pt").write_bytes(blob)
                (folder / "complete.json").write_text(json.dumps(
                    dict(promoted=result, policySha256=digest)), encoding="utf-8")
            self.assertEqual([m["id"] for m in models(root)],
                             ["learn-1000", "learn-999", "basics-000"])
            self.assertEqual(latest_verified(root), "learn-1000")
            self.assertEqual(Opponent(root, "learn-1000").games, 13)
            (runs / "learn-1000" / "policy.pt").write_bytes(blob[:-1])
            self.assertFalse(is_verified(runs / "learn-1000"))
            self.assertEqual(latest_verified(root), "learn-999")
            (runs / "learn-999" / "complete.json").write_text("{}", encoding="utf-8")
            self.assertEqual(latest_verified(root), "basics-000")
            (old / "complete.json").write_text("{", encoding="utf-8")
            self.assertIsNone(latest_verified(root))
            with patch("torch.load") as load:
                for key in ("learn-998", "learn-999", "learn-1000", "learn-1001", "basics-000"):
                    with self.assertRaises(ValueError):
                        Opponent(root, key)
                load.assert_not_called()

    def test_repeat_is_scoped_to_visible_state_and_turn(self):
        select = Selector()
        moves = [dict(key="one"), dict(key="two"), dict(key="three")]
        view = dict(revision=10, turn=5, actor=0, phase="main", me=dict(hand=["X"]),
                    other=dict(life=1), events=[], cards={"X":{}})
        scores = np.array([.2, .4, .4])
        self.assertEqual(select.choose(view, moves, scores), 1)
        self.assertEqual(select.choose(view, moves, scores), 1)  # Same request.
        compact = {k:v for k,v in view.items() if k != "cards"}
        compact.update(revision=12, events=[{"kind":"paymentDeclined"}])
        self.assertEqual(select.choose(compact, moves, scores), 2)
        for i, change in enumerate((dict(me=dict(hand=["Y"])), dict(other=dict(life=0)),
                                    dict(actor=1), dict(pending=["trigger"]), dict(phase="effect"),
                                    dict(battle=dict(target=4)), dict(choiceFacts={"one":{"donGain":1}}))):
            self.assertEqual(select.choose(dict(view, revision=13+i, **change), moves, scores), 1)
        self.assertEqual(select.choose(dict(view, revision=21), moves, scores), 0)
        self.assertEqual(select.choose(dict(view, revision=22), moves, scores), 1)
        self.assertEqual(select.choose(dict(view, revision=23, turn=6), moves, scores), 1)

    def test_greedy_choice_and_log_distinguish_model_and_play(self):
        with tempfile.TemporaryDirectory() as tmp, Client() as client:
            root = Path(tmp)
            run = root / "runs" / "test"
            run.mkdir(parents=True)
            torch.save(dict(schema=SCHEMA, games=0, model=Network().state_dict()), run / "policy.pt")
            bot = Opponent(root, "test")
            client.new("table", seed=8, first=1, sample="demo")
            view = client.observe("table", 1)
            with patch("learner.model.infer", return_value=[(np.array([.12, .88]), .3)]):
                first, info = bot.choose(view)
                self.assertEqual(first, view["actions"][1])
                self.assertEqual((info["prior"], info["selection"], info["sampleProbability"]),
                                 (.88, "argmax", 1.))
                self.assertEqual(bot.choose(view), (first, info))
                repeated, next_info = bot.choose(dict(view, revision=view["revision"]+2))
                self.assertEqual(repeated, view["actions"][0])
                self.assertEqual((next_info["prior"], next_info["selection"], next_info["sampleProbability"]),
                                 (.12, "avoid-repeat", 1.))
            client.step("table", 1, view["revision"], first["key"], analysis=info)
            replay = client.replay("table")
            client.load("roundtrip", replay)
            self.assertEqual(client.replay("roundtrip")["steps"][0]["analysis"], info)
            self.assertNotIn("analysis", client.observe("table", 0))

    def test_reject_path_traversal_before_torch_load(self):
        with tempfile.TemporaryDirectory() as tmp, patch("torch.load") as load:
            root = Path(tmp) / "local"
            (root / "runs").mkdir(parents=True)
            outside = root / "outside"
            outside.mkdir()
            (outside / "policy.pt").write_bytes(b"not for loading")
            for model_id in ("../outside", r"..\outside", str(outside), ".", None, 1):
                with self.assertRaises(ValueError):
                    Opponent(root, model_id)
            # Model a resolved junction even on hosts where the test process
            # lacks permission to create one.
            apparent = root / "runs" / "linked"
            apparent.mkdir()
            (apparent / "policy.pt").write_bytes(b"redirected")
            resolve = Path.resolve

            def redirected(path, *args, **kwargs):
                if path == apparent / "policy.pt":
                    return outside / "policy.pt"
                return resolve(path, *args, **kwargs)

            with patch.object(Path, "resolve", redirected):
                self.assertEqual(models(root), [])
                with self.assertRaises(ValueError):
                    Opponent(root, "linked")
            load.assert_not_called()

    def test_training_and_live_model_inputs_match(self):
        with tempfile.TemporaryDirectory() as tmp, Client() as client:
            root = Path(tmp)
            run = root / "runs" / "input"
            run.mkdir(parents=True)
            checkpoint = dict(schema=SCHEMA, games=0, model=Network().state_dict())
            torch.save(checkpoint, run / "policy.pt")
            bot = Opponent(root, "input")
            client.new("game", 81, sample="st01")
            setup = client.replay("game")["setup"]
            catalog = {card["id"]: card for card in setup["cards"]}
            history = ([], [])
            rng = random.Random(12)
            view = client.request("decision", game="game", compact=True)
            comparisons = 0
            # Drive the same trajectory through both interfaces. The actual
            # sampled move is irrelevant to equality of the network inputs.
            for _ in range(32):
                actor = view["actor"]
                if actor < 0:
                    break
                training = Point.make("game", view, history, catalog)
                live = client.observe("game", actor)
                if actor == 1:
                    with patch("learner.model.infer", wraps=infer) as call:
                        bot.choose(live)
                    observed, = call.call_args.args[1]
                    for x, y in zip(observed, training.position, strict=True):
                        np.testing.assert_array_equal(x, y)
                    comparisons += 1
                bot.record(live)
                history = advance_history(history, view)
                view, = client.batch([training.step(rng.randrange(len(training.moves)))])
            self.assertGreater(comparisons, 1)

    def test_changed_weights_reach_the_next_match(self):
        torch.manual_seed(11)
        with tempfile.TemporaryDirectory() as tmp, Client() as client:
            root = Path(tmp)
            run = root / "runs" / "sample"
            run.mkdir(parents=True)
            client.new("again", 15, first=1, sample="demo")
            view = client.observe("again", 1)
            position = encode(view)
            net = Network()
            checkpoint = run / "policy.pt"
            torch.save(dict(schema=SCHEMA, games=0, model=net.state_dict()), checkpoint)
            first = Opponent(root, "sample")
            (initial, value), = infer(first.net, [position])
            optimizer = torch.optim.AdamW(net.parameters(), lr=.001)
            update(net, optimizer, [(position, [1., 0.], -1. if value > 0 else 1.)])
            torch.save(dict(schema=SCHEMA, games=1, model=net.state_dict()), checkpoint)
            second = Opponent(root, "sample")
            (changed, new_value), = infer(second.net, [position])
            self.assertFalse((initial == changed).all())
            self.assertNotEqual(value, new_value)
            self.assertTrue(any(not torch.equal(x, y)
                                for x, y in zip(first.net.parameters(), second.net.parameters())))
            self.assertEqual(first.choose(view)[1]["games"], 0)
            self.assertEqual(second.choose(view)[1]["games"], 1)


if __name__ == "__main__":
    unittest.main()
