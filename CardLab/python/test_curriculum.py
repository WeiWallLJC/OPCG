"""Curriculum isolation, routing, grading and old checkpoint compatibility."""
from __future__ import annotations

from copy import deepcopy
import gzip
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

import numpy as np
import torch

from cardlab import Client, ROOT
from deckstore import DRILL_EXAM, DRILL_PRACTICE, PRESETS
from drill_train import course_data, next_job
from learner.basics_exam import gates
from learner.curriculum import grade
from learner.drill_data import pack, plan, read_windows
from learner.drill_exam import summarize
from learner.drills import Collection, assess, cache_prior, comparisons, difficulty, exercise, fingerprint, preferences
from learner.features import SCHEMA
from learner.model import Network, infer
from learner.paired import compare_moves, improve
from learner.search import Point


class Curriculum(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        previous = torch.get_num_threads()
        cls.addClassCleanup(torch.set_num_threads,previous)
        torch.set_num_threads(1)
        with Client() as c:
            c.new("source", seed=123, sample="st01")
            setup = c.replay("source")["setup"]
            cls.setup = setup
            cls.cards = {x["id"]:x for x in setup["cards"]}
            cls.rows = c.request("drillWindows", game="source", seed=851, count=4, first=0,
                                 salt=111, samples=1)["rows"]
            cls.opening = c.request("decision",game="source",compact=True)

    def test_new_cache_and_replacement(self):
        with TemporaryDirectory(dir=ROOT/"obj") as tmp:
            path = Path(tmp)/"00000.json.gz"
            for rows in (self.rows, self.rows[:1]):
                pack(path, rows)
                with gzip.open(path, "rt", encoding="utf-8") as stream:
                    self.assertEqual(json.load(stream), rows)
                self.assertEqual(list(path.parent.iterdir()), [path])

    def test_cache_rejects_wrong_missing_or_opponent_list(self):
        with TemporaryDirectory(dir=ROOT/"obj") as tmp:
            path = Path(tmp)/"sample.gz"
            row = deepcopy(self.rows[0])
            pack(path, [row])
            self.assertEqual(read_windows(path, self.setup), [row])
            deck = row["view"]["me"].pop("startingDeck")
            for wrong in (None, dict(deck, **{next(iter(deck)):0})):
                row["view"]["me"]["startingDeck"] = wrong
                pack(path, [row])
                with self.assertRaisesRegex(ValueError, "己方"):
                    read_windows(path, self.setup)
            row["view"]["me"]["startingDeck"] = deck
            row["view"]["other"]["startingDeck"] = deck
            pack(path, [row])
            with self.assertRaisesRegex(ValueError, "对方"):
                read_windows(path, self.setup)

    def test_same_leader_different_counts_are_distinct(self):
        row = dict(view=deepcopy(self.opening), history=[])
        me = row["view"]["me"]
        original = exercise(row, self.cards)
        counts = dict(reversed(me["startingDeck"].items()))
        me["startingDeck"] = counts
        self.assertEqual(fingerprint(original), fingerprint(exercise(row, self.cards)))
        counts[next(k for k, n in counts.items() if n == 2)] += 1
        counts[next(k for k, n in counts.items() if n == 4)] -= 1
        changed = exercise(row, self.cards)
        del me["startingDeck"]
        legacy = exercise(row, self.cards)
        for x, y, z in zip(original, changed, legacy, strict=True):
            np.testing.assert_array_equal(x, y)
            np.testing.assert_array_equal(x, z)
        # Dropping the deck alone retains visible card rules. The historical
        # four-array tuple predates both sources of input.
        self.assertEqual(fingerprint(legacy,rules=False), fingerprint(tuple(original)))
        self.assertIsNotNone(legacy.rules)
        self.assertNotEqual(fingerprint(legacy), fingerprint(tuple(original)))
        self.assertEqual(len({fingerprint(p) for p in (original, changed, legacy)}), 3)

    def test_deck_reader_in_specialist_and_paired_scoring(self):
        net = Network(width=16, layers=1)
        with torch.no_grad():
            net.enable_deck().policy.weight.normal_()
        net.enable_tactics()
        data = Collection("quiz")
        data.add(self.rows, 0, self.cards, set())
        questions = data.all()
        expected = infer(net, [q.position for q in questions])
        cache_prior(net, data)
        for q, (probs, _) in zip(questions, expected, strict=True):
            self.assertIsNotNone(q.position.deck)
            np.testing.assert_allclose(torch.from_numpy(q.baseline).softmax(0).numpy(), probs, atol=1e-6)
        with Client() as c:
            c.new("pair", seed=123, setup=self.setup)
            view = c.request("decision", game="pair", compact=True)
            point = Point.make("pair", view, ([], []), self.cards)
            pair = compare_moves(c, point, np.random.default_rng(75), 1)
            self.assertIs(pair[0].deck, point.position.deck)
            improve(net, [pair], 5, 1)

    def test_seeds_split_by_game(self):
        all_seeds = set()
        for run in (0,1,179):
            for split in ("practice","quiz","exam"):
                window = plan(split, 43, 4, 3, run)
                seeds = {v["seed"]+i for _,v in window for i in range(v["count"])}
                self.assertEqual(len(seeds),43)
                self.assertTrue(seeds.isdisjoint(all_seeds))
                self.assertLess(max(seeds),2**31)
                all_seeds.update(seeds)

    def test_difficulty_observations_and_sampling_exclude_score(self):
        row = next(r for r in self.rows if difficulty(r["view"]))
        alt = dict(row, score=object(), seed=123456, first=1-row["first"], level=5)
        for x,y in zip(exercise(row,self.cards), exercise(alt,self.cards),strict=True):
            np.testing.assert_array_equal(x,y)
        data = Collection("exam")
        data.add(self.rows,0,self.cards,set())
        for selected in data.blind[0]:
            self.assertNotIn("score",selected)
            self.assertNotIn("scoreSeed",selected)
            self.assertNotIn("hand",selected["view"]["other"])
        ids = [(r["seed"],r["task"]) for r in data.blind[0]]
        self.assertTrue(ids)
        self.assertEqual(len(ids),len(set(ids)))
        repeated = Collection("quiz")
        repeated.add(self.rows,0,self.cards,data.fingerprints)
        self.assertEqual(repeated.all(),[])

    def test_unknown_is_not_a_loss(self):
        score = dict(values=[1.,0.,0.],upper=[1.,1.,0.])
        first,second = comparisons(score,3)
        self.assertEqual(list(zip(first,second)),[(0,2)])
        # A continuation cut does not give a negative rollout label.
        score.update(rolloutTrials=2,rolloutWins=[1,0,2],rolloutCuts=[0,1,0])
        row = dict(task="lethal",score=score,view={"actions":[dict(kind="attack")]*3})
        self.assertEqual(list(zip(*preferences(row,3))),[(0,2)])

    def test_routing_and_model_reload(self):
        data = Collection("quiz")
        data.add(self.rows,0,self.cards,set())
        old = Network()
        new = deepcopy(old)
        net = new.enable_tactics()
        q = data.all()
        self.assertTrue(q)
        start = exercise(dict(view=self.opening,history=[]),self.cards)
        positions = [start]+[x.position for x in q]
        old_outputs = infer(old,positions)
        self.assertEqual(old_outputs[0][0].tolist(),infer(new,positions)[0][0].tolist())
        for (p,v),(p0,v0) in zip(infer(new,positions),old_outputs):
            np.testing.assert_array_equal(p,p0)
            self.assertEqual(v,v0)
        with torch.no_grad():
            net.delta[-1].weight.normal_()
        outputs = infer(new,positions)
        np.testing.assert_array_equal(outputs[0][0],old_outputs[0][0])
        self.assertTrue(any(not np.allclose(a[0],b[0]) for a,b in zip(outputs,old_outputs)))
        loaded = Network()
        loaded.load_state_dict(new.state_dict())
        for (p,v),(p0,v0) in zip(infer(loaded,positions),outputs):
            np.testing.assert_allclose(p,p0)
            self.assertEqual(v,v0)
        si,sf,ai,af = positions[1]
        rev = (si,sf,ai[::-1],af[::-1])
        self.assertTrue(np.allclose(infer(loaded,[rev])[0][0][::-1],outputs[1][0],atol=1e-5))
        cache_prior(loaded,data)
        result = assess(loaded.tactics,q)
        self.assertAlmostEqual(result["mass_before"],result["mass_after"],places=5)
        loaded.load_state_dict(old.state_dict())
        self.assertIsNone(loaded.tactics)

    def test_progress_and_remediation(self):
        progress = {"defense":3,"lethal":2}
        grades = {(task,i):dict(n=100,after=.98) for task in progress for i in range(1,4)}
        self.assertEqual(grade("defense",progress,grades),4)
        self.assertEqual(grade("lethal",progress,grades),3)
        grades["defense",1]["after"] = .33
        self.assertEqual(grade("defense",progress,grades),1)
        grades["lethal",2]["n"] = 1
        self.assertEqual(grade("lethal",progress,grades),2)

    def test_no_cut_or_unpaired_promotion(self):
        row = dict(before=False,after=True,truncated=False,after_spent=1,before_spent=0,
                   before_counter=0,after_counter=1000)
        self.assertTrue(summarize([row]*100)["improved"])
        self.assertFalse(summarize([row]*100 + [dict(row,truncated=True)])["improved"])
        self.assertFalse(summarize([row]*8)["improved"])
        self.assertFalse(summarize([dict(row,before=True)]*150)["improved"])

    def test_next_job_preserves_model(self):
        with TemporaryDirectory(dir=ROOT/"obj") as tmp:
            root = Path(tmp)
            (root/"first-paired").mkdir()
            (root/"first-paired"/"latest.pt").touch()
            self.assertEqual(next_job(root),("first-paired","curriculum",16))
            (root/"curriculum").mkdir()
            for name in ("latest.pt","policy.pt"):
                (root/"curriculum"/name).touch()
            self.assertEqual(next_job(root),("curriculum","curriculum-017",17))

    def test_legacy_network_uses_current_lists_without_relabeling_memory(self):
        with Client() as c:
            original = dict(schema=SCHEMA, games=23, rules=c.info()["rules"], model=Network().state_dict(),
                            decks="removed:archive", definitions="retired", memory=["old"])
            child, practice, exams, cfg = course_data(c, original)
            self.assertEqual(original["memory"], ["old"])
            self.assertEqual(original["decks"], "removed:archive")
            self.assertIs(original["model"], child["model"])
            self.assertEqual(child["memory"], [])
            self.assertEqual((child["decks"], child["definitions"]), (DRILL_PRACTICE, cfg["train_definitions"]))
            self.assertEqual(cfg["exam_decks"], DRILL_EXAM)
            self.assertEqual((child["eval_decks"], child["eval_definitions"]), (DRILL_EXAM, cfg["definitions"]))
            self.assertEqual(len(practice)+len(exams), DRILL_PRACTICE.count(",")+DRILL_EXAM.count(",")+2)
            leaders = [{d["leader"] for s in group for d in s["decks"]} for group in (practice, exams)]
            self.assertTrue(leaders[0].isdisjoint(leaders[1]))
            self.assertEqual(len(set.union(*leaders)), len(PRESETS))
            self.assertEqual(course_data(c, child)[3], cfg)
            for key in ("definitions", "eval_definitions"):
                with self.assertRaisesRegex(ValueError, "定义"):
                    course_data(c, dict(child, **{key:"mismatch"}))
            with self.assertRaisesRegex(ValueError, "领袖"):
                course_data(c, original, DRILL_PRACTICE.split(",")[0])
            with self.assertRaisesRegex(ValueError, "规则"):
                course_data(c, dict(original, rules="mismatch"))
            with self.assertRaises(ValueError):
                course_data(c, dict(original, pending=1))

    def test_practice_decks_cannot_supply_missing_exam_cases(self):
        matches = {"reference":{"promote":True}, "arena":{"wins":20, "pairs":20}}
        row = dict(n=19, mass=[.1, .1, .01])
        tables = {"exam":{"safe":dict(row, n=300)}, "unseen":{"safe":row}}
        self.assertFalse(gates(tables, matches)["safe"])
        tables["unseen"]["safe"]["n"] = 20
        self.assertTrue(gates(tables, matches)["safe"])


if __name__ == "__main__":
    unittest.main()
