"""Regression review from generated recordings only. No user files required."""
from copy import deepcopy
import json
import unittest
from unittest.mock import patch

import numpy as np
import torch

from cardlab import Client, EngineError
from learner.basics_replay import run_review, counter_tree
from learner.model import Network
from learner.search import Point


class ReplayReviewTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.addClassCleanup(torch.set_num_threads, torch.get_num_threads())
        torch.set_num_threads(1)
        cls.client = cls.enterClassContext(Client())
        cls.model = Network(width=16, layers=1)

    def recording(self, seed=1, powerups=3):
        client = self.client
        game = "test" if (seed,powerups)==(1,3) else f"test{seed}_{powerups}"
        client.new(game, seed=seed, sample="st01")
        self.addCleanup(client.drop,game)
        for kind in ("keep", "keep", "end", "end", *(["attach"]*powerups), "attack", "pass"):
            view = client.request("decision", game=game, compact=True)
            move = next(m for m in view["actions"] if m["kind"] == kind)
            # Spend the last equivalent DON, not the canonical first one.
            ids = move["don"]["eligible"][-1:] if "don" in move else None
            client.step(game, view["actor"], view["revision"], move["key"], don_ids=ids)
        return client.replay(game)

    def test_review_visibility_and_choice_correspondence(self):
        recording = self.recording()
        original = deepcopy(recording)
        seen = []
        build = Point.make

        def check(game, view, history, cards):
            self.assertEqual(view["seat"], view["actor"])
            self.assertIs(cards, view["cards"])
            self.assertNotIn("hand", view["other"])
            self.assertNotIn("privateState", view)
            self.assertNotIn("analysis", view)
            seen.append(view["revision"])
            return build(game, view, history, cards)

        with patch.object(Point, "make", check):
            rows = run_review(self.client, recording, {"model":self.model}, seat=0)
        self.assertEqual(seen, [s["revision"] for s in recording["steps"] if s["seat"]==0])
        self.assertEqual(len(seen), len(rows))
        for row in rows:
            step = recording["steps"][row["revision"]]
            self.assertEqual(row["keys"][row["chosen"]], step["key"])
            self.assertEqual(row["chosen_don_ids"], step.get("donIds", []))
            self.assertAlmostEqual(sum(row["probabilities"]["model"]), 1.)
        payments = [x for x in rows if x["chosen_don_ids"]]
        self.assertEqual(payments[0]["chosen_don_ids"], [3])
        self.assertEqual(payments[0]["donIds"][payments[0]["chosen"]], [1])
        self.assertEqual(original, recording)
        self.assertEqual(original, self.client.replay("test"))
        self.assertEqual(rows, json.loads(json.dumps(rows, allow_nan=False)))
        for entry in recording["steps"]:
            entry["analysis"] = {"forgedAnswer":123}
        self.assertEqual(rows, run_review(self.client, recording, {"model":self.model}, seat=0))
        recording["steps"][-1]["check"] = "bad"
        with self.assertRaises(EngineError):
            run_review(self.client, recording, {"model":self.model})

    def test_exact_counter_orders_and_cutoff(self):
        recording = self.recording()
        revision = len(recording["steps"])
        models = {"uniform":object(), "always":object()}

        def predict(net, positions):
            (pos,) = positions
            n = len(pos[2])
            p = np.full(n, 1./n)
            if net is models["always"]:
                p.fill(0)
                p[-1] = 1
            return [(p, 0.)]

        with patch("learner.basics_replay.infer", predict):
            with self.assertRaisesRegex(ValueError,"预算"):
                counter_tree(self.client,recording,revision,models,max_nodes=15)
            result = counter_tree(self.client,recording,revision,models,max_nodes=16)
        np.testing.assert_allclose(result["uniform"], [.25]*4)
        np.testing.assert_allclose(result["always"], [0.,0.,0.,1.])
        self.assertEqual(recording,self.client.replay("test"))
        view = self.client.observe("test",1)
        move = next(a for a in view["actions"] if a["kind"] == "counter")
        self.client.step("test",1,revision,move["key"])
        longer = self.client.replay("test")
        with patch("learner.basics_replay.infer",predict):
            self.assertEqual(counter_tree(self.client,longer,revision,models),result)
        self.assertEqual(longer,self.client.replay("test"))

    def test_reject_payable_or_event_or_wrong_window(self):
        models = {"model":self.model}
        for seed, powered in ((1,2),(10,3)):
            recording = self.recording(seed,powered)
            revision = len(recording["steps"])
            with self.assertRaises(ValueError):
                counter_tree(self.client,recording,revision,models)
            with self.assertRaises(ValueError):
                counter_tree(self.client,recording,revision-1,models)


if __name__ == "__main__":
    unittest.main()
