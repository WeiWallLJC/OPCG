"""Reproducible tests for joint changes, dose response, gating and resume."""
from collections import Counter
import json
import os
from pathlib import Path
from tempfile import TemporaryDirectory
import threading
import unittest
from unittest.mock import patch

import build_job as job
from learner import buildsearch as search


class _Builder:
    def __init__(self, *_):
        self.catalog = {key: dict(kind="character", traits=["T"], cost=2, counter=1000, name=key)
                        for key in "ABCDEFGHIJKLMNOPQ"}
        self.catalog["OP14-001"] = dict(name="Law")

    def compatible(self, deck):
        return len(deck["cards"]) == 50 and max(Counter(deck["cards"]).values()) <= 4

    def build(self, leader):
        return dict(leader=leader, cards=list("AA" + "BCDEFGHIJKLM"*4), method="test")

    def candidates(self, deck, limit):
        return [dict(add=add, cut=cut, reason="combo") for add, cut in zip("NOPQA", "ABCDE")]


class _Client:
    def __init__(self, *args, **kwargs):
        pass

    def __enter__(self):
        return self

    def __exit__(self, *args):
        pass

    def batch(self, requests):
        return [self.request(r["op"], deck=r["deck"]) for r in requests]

    def request(self, op, deck):
        assert op == "deckCheck"
        return dict(valid=len(deck["cards"]) == 50 and max(Counter(deck["cards"]).values()) <= 4)

    def info(self):
        return {"rules":"test"}


class _Arena(_Client):
    def screen(self, original, variants, pool, plan):
        return [[dict(base=False, trial=True, base_turns=9, trial_turns=8) for _ in plan] for _ in variants]


class BuildTests(unittest.TestCase):
    def setUp(self):
        self.builder = _Builder()
        self.base = self.builder.build("OP14-001")
        self.state = dict(self.base, rounds=0, seed=100)

    def test_counts_and_joint_packages(self):
        trials = search.propose(self.builder, _Client(), self.state)
        group = [t for t in trials if t.get("target") == "A"]
        self.assertEqual({t["copies"] for t in group}, {0,1,3,4})
        self.assertEqual(self.base["cards"].count("A"), 2)
        self.assertTrue(all(t["cards"].count("A")==t["copies"] for t in group))
        self.assertEqual(len(trials), 6)
        self.assertEqual(len(set(tuple(sorted(t["cards"])) for t in trials)), 6)
        for t in trials:
            self.assertEqual(len(t["cards"]), 50)
            self.assertLessEqual(max(Counter(t["cards"]).values()), 4)
            if not t.get("target"):
                self.assertGreaterEqual(len(set(t["add"].split("、"))), 2)
        self.state["rounds"] += 1
        more = search.propose(self.builder, _Client(), self.state)
        self.assertEqual({t["copies"] for t in more if t.get("target") == "N"}, {1,2,3,4})

    def test_seats_and_refresh(self):
        weights = {"first":1, "excluded":0}
        plan = search.make_plan(weights, 39, 2)
        self.assertEqual(plan, search.make_plan(weights, 39, 2))
        self.assertEqual(len(set(r[1] for r in plan+search.make_plan(weights, 39, 3))), 100)
        self.assertTrue(all(p[0] == "first" for p in plan))
        for _, size in search.STAGES:
            self.assertEqual(sum(p[2] for p in plan[:size]), size//2)
            plan = plan[size:]

    def test_ties_keep_distinct_families_and_no_flat_change(self):
        job = search.begin(self.state, search.propose(self.builder, _Client(), self.state), {"o": 1})
        for stage, (_label, size) in enumerate(search.STAGES[:2]):
            batch = job["plan"][job["offset"]:job["offset"]+size]
            results = [[dict(base=True, trial=True, base_turns=7, trial_turns=7) for _ in batch]
                       for _ in job["survivors"]]
            search.record(job, batch, results)
            complete = search.advance(job)
            if not stage:
                self.assertEqual({bool(job["trials"][i].get("target")) for i in job["survivors"]}, {True, False})
        self.assertTrue(complete)
        self.assertFalse(any(t.get("adopted") for t in job["trials"]))
        self.assertEqual(job["games"], 78)

    def test_screen_wins_cannot_leak_into_confirmation(self):
        earlier = [dict(stage=0, base=False, trial=True, seed=i) for i in range(300)]
        final = [dict(stage=2, base=False, trial=i<1, seed=i+300) for i in range(32)]
        self.assertFalse(search.confirm(earlier+final)["accepted"])
        self.assertRaises(ValueError, search.confirm, final[:-1])
        self.assertRaises(ValueError, search.confirm, final[:-1]+[final[0]])
        for entry in final[:5]:
            entry["trial"] = True
        self.assertTrue(search.confirm(final)["accepted"])
        self.assertAlmostEqual(search.confirm(final)["probability"], 1/32)

    def test_close_finalist_retries_once_without_prior_wins_or_displacing_counts(self):
        state = dict(self.state, history=[], accepted=0, model="test", fingerprint="test", explored={}, tested={})
        with TemporaryDirectory() as tmp:
            for number in (1, 2):
                trials = search.propose(self.builder, _Client(), state)
                idx = next(i for i, t in enumerate(trials)
                           if (not t.get("target") if number == 1 else t.get("retest")))
                self.assertEqual(len(trials), 6)
                self.assertEqual(sum(bool(t.get("target")) for t in trials), 4)
                if number == 2:
                    self.assertEqual(Counter(trials[idx]["cards"]), Counter(state["retry"]["cards"]))
                    self.assertEqual(trials[idx]["pairs"], 0)
                    self.assertEqual(trials[idx]["records"], [])
                state["search"] = current = search.begin(state, trials, {"d":1.})
                for stage, (_, n) in enumerate(search.STAGES):
                    plan = current["plan"][current["offset"]:current["offset"]+n]
                    results = [[dict(base=False,trial=i == idx and (stage != 2 or k < 4),
                                     base_turns=8,trial_turns=7) for k in range(n)] for i in current["survivors"]]
                    search.record(current, plan, results)
                    self.assertEqual(search.advance(current), stage == 2)
                job._finish(Path(tmp), state)
                self.assertEqual(bool(state["retry"]), number == 1)
                self.assertEqual(state["accepted"], 0)
                self.assertEqual(state["cards"], self.base["cards"])

    def test_resume_from_every_stage_and_durable_adoption(self):
        with TemporaryDirectory() as tmp, patch.object(job, "ROOT", Path(tmp)), \
                patch.object(job, "_pool", return_value={"d": self.base}), \
                patch.object(job, "_weights", return_value={"d": 1.0}), \
                patch.object(job, "latest_verified", return_value="learn-000"), \
                patch.object(job, "_fingerprint", return_value="stable"), \
                patch.object(job, "Client", _Client), \
                patch("learner.construction.Builder", _Builder), \
                patch("learner.buildarena.BuildArena", _Arena):
            leader = self.state["leader"]
            snap = job.setup(leader)
            stop = threading.Event()
            for label in ("初筛", "加赛", "新牌序复验"):
                def pause(s):
                    if label in s["progress"] and s["games"] > snap["games"]:
                        stop.set()
                current = job.run(leader, 1, 1, pause, stop)
                self.assertEqual(current["rounds"], 0)
                self.assertEqual(snap["base"], current["cards"])
                self.assertGreater(current["games"], snap["games"])
                snap = current
                stop.clear()
            done = job.run(leader, 1, 1, lambda _: None, stop)
            self.assertEqual((done["games"], done["rounds"], done["accepted"]), (142, 1, 1))
            self.assertEqual(done["base"], snap["base"])
            self.assertNotEqual(Counter(done["base"]), Counter(done["cards"]))
            self.assertEqual(job.load(leader)["cards"], done["cards"])
            saved = json.loads((job._folder(leader)/"round-00001.json").read_text("utf-8"))
            self.assertEqual({t["pairs"] for t in saved["trials"]}, {6,18,50})
            self.assertEqual(len(set(item["seed"] for t in saved["trials"] for item in t["records"])), 50)
            with patch.object(job, "_fingerprint", return_value="different"):
                self.assertRaises(ValueError, job.run, leader, 1, 1, lambda _: None, stop)
            self.assertFalse((Path(tmp)/"user-decks").exists())

    def test_leader_paths(self):
        for leader in ("..", "../OP01-001", "test", "OP01-001/other"):
            self.assertRaises(ValueError, job.load, leader)

    def test_artwork_current_and_archived_trial(self):
        import build_preview as preview
        with TemporaryDirectory() as tmp, patch.object(preview, "read_art", return_value=None):
            root = Path(tmp)
            state = dict(self.state, base=self.base["cards"], names={"A": "a<b"}, model="test")
            first = search.propose(self.builder, _Client(), self.state)[0]
            trial = job._summary(first)
            page = preview.render(root, state, trial)
            self.assertIn("a&lt;b", page)
            self.assertIn('class="inc"', page)
            self.assertIn('class="dec"', page)
            self.assertIn("无本地卡图", page)
            archive = {"original": self.base["cards"], "trials": [first]}
            (root/"round-00001.json").write_text(json.dumps(archive), encoding="utf-8")
            state["cards"] = first["cards"]
            left, right, before, after = preview.comparison(root, state, dict(trial, round=1))
            self.assertEqual(before, self.base["cards"])
            self.assertEqual(after, first["cards"])
            self.assertIn("第 1 轮", left)

    @unittest.skipUnless(os.environ.get("CARDLAB_BUILD_SMOKE") == "1", "optional frozen-model deck trial")
    def test_real_frozen_smoke(self):
        from cardlab import ROOT
        from deckstore import DeckStore
        with TemporaryDirectory(dir=ROOT/"obj") as tmp, patch.object(job, "_folder", return_value=Path(tmp)):
            leader = "OP14-001"
            stop = threading.Event()
            initial = job.setup(leader)
            snap = job.run(leader, 1, 2, lambda s: stop.set() if s["games"] else None, stop)
            self.assertGreater(snap["games"], 0)
            stop.clear()
            out = job.run(leader, 1, 2, lambda _: None, stop)
            self.assertEqual(out["rounds"], 1)
            self.assertEqual(out["base"], initial["base"])
            print(leader, out["progress"], out["games"], [(r["base_wins"],r["trial_wins"],r["pairs"]) for r in out["history"]])
            with patch.object(job, "DeckStore", return_value=DeckStore(Path(tmp))):
                self.assertNotEqual(job.export_deck(leader), job.export_deck(leader))
                self.assertEqual(len(list((Path(tmp)/"user-decks").glob("*.json"))), 2)


if __name__ == "__main__":
    unittest.main()
