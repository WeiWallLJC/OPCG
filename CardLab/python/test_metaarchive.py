"""Exercise the training ledger and aggregate reports without a trainer or simulator."""
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

from learner import metaarchive as archive
from learner.adaptive import Schedule
from learner.metareport import Report


def setup(a, b):
    return {"decks": [dict(leader=x, cards=[x+"1", x+"1", x+"2"]) for x in (a, b)]}


TRAIN = [setup(*pair) for pair in ("AB", "AC", "AD")]
EXAM = [setup("C", "B")]
IDENTITY = dict(seed=17, rules="v1", decks="AB,AC,AD", definitions="lists",
                eval_decks="CB", eval_definitions="exam-lists")


def new(run="current", seed=17):
    return archive.create(run, dict(IDENTITY, seed=seed), TRAIN, EXAM)


def capture(book, total, plan, kinds=None, winners=None, cards=None):
    """Results arrive in reverse order, as they may with parallel workers."""
    seeds = [book["seed"] * 1000 + total + i for i in range(len(plan))]
    games = [
        SimpleNamespace(seed=seeds[i], first=first, candidate=None,
                        final=dict(winner=winners[i] if winners is not None else 0,
                                   revision=30+i, turn=5, reason="life"),
                        meta_sides=[dict(attacks=2), dict(attacks=3)],
                        meta_cards=cards[i] if cards else None)
        for i, (_, first, _) in enumerate(plan)
    ]
    archive.capture(book, total, reversed(games), plan, kinds or ["regular"] * len(plan), seeds, 1)


def check(seed, left, right, first=0):
    return dict(seed=seed, pair=0, first=first, leftWon=left, rightWon=right)


def lane(payload, key="regular", scope="current"):
    section = next(s for s in payload["scopes"] if s["id"] == scope)
    return next(item for item in section["lanes"] if item["id"] == key)


def deck(section, leader):
    return next(d for d in section["decks"] if d["leader"] == leader)


class ArchiveTests(unittest.TestCase):
    def setUp(self):
        directory = TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.folder = Path(directory.name) / "current"
        self.folder.mkdir()

    def save(self, data):
        path = self.folder.parent / data["run"]
        path.mkdir()
        (path / archive.ARCHIVE).write_text(archive.compact(data), encoding="utf-8")

    def test_deck_ids_distinguish_copies_but_not_card_order(self):
        duplicate = setup("A", "C")
        duplicate["decks"][0]["cards"].reverse()
        variant = setup("A", "D")
        variant["decks"][0]["cards"] = ["A1", "A2", "A2"]
        book = archive.create("current", IDENTITY, [TRAIN[0], duplicate, variant], EXAM)
        a, reordered, changed = [pair[0] for pair in book["training"]]
        self.assertEqual(a, reordered)
        self.assertNotEqual(a, changed)
        self.assertNotEqual(book["decks"][a]["name"], book["decks"][changed]["name"])
        self.assertEqual(book["decks"][a]["copies"], {"A1": 2, "A2": 1})

    def test_reorder_by_seed_and_restore_at_batch_boundaries(self):
        book = new()
        capture(book, 48, [(0, 1, None), (2, 0, None)], winners=[1, 0])
        restored = json.loads(archive.compact(book))
        book = archive.create("current", IDENTITY, TRAIN, EXAM, restored)
        capture(book, 50, [(1, 0, None)])
        rows = list(archive.rows(book))
        self.assertEqual([(r["number"], r["seed"], r["pair"], r["first"], r["winner"], r["steps"])
                          for r in rows], [(49, 17048, 0, 1, 1, 30), (50, 17049, 2, 0, 0, 31),
                                           (51, 17050, 1, 0, 0, 30)])
        self.assertEqual(list(archive.rows(book, 1)), rows[2:])
        with self.assertRaises(ValueError):
            capture(book, 50, [(2, 1, None)])
        self.assertEqual(list(archive.rows(book)), rows)
        for change in (dict(seed=19), dict(rules="v2"), dict(definitions="other")):
            with self.subTest(change=change), self.assertRaises(ValueError):
                archive.create("current", dict(IDENTITY, **change), TRAIN, EXAM, book)

    def test_adaptive_practice_only_counts_filled_slots(self):
        schedule = Schedule(TRAIN)
        initial = schedule.plan(0, 10)
        self.assertEqual(schedule.last_kinds, ["regular"] * 10)
        self.assertEqual(schedule.summary()["fallback"], 3)
        book = new()
        capture(book, 0, initial, schedule.last_kinds)
        miss = dict(accepted=True, seat=0, phase="main", kind="attack", advantage=-.5)
        for pair, _, _ in initial:
            schedule.observe(pair, [miss] if pair == 0 else [])
        resumed = Schedule(TRAIN, schedule.state_dict())
        plan = resumed.plan(10, 10)
        self.assertEqual(plan, schedule.plan(10, 10))
        self.assertEqual(resumed.last_kinds, schedule.last_kinds)
        kinds = resumed.last_kinds
        self.assertEqual([k for k in kinds if k != "regular"], ["targeted", "focused", "targeted"])
        self.assertEqual([p[2] for p, k in zip(plan, kinds) if k == "focused"], ["main:attack"])
        capture(book, 10, plan, kinds, [int(k != "regular") for k in kinds])
        data = archive.project(book, 20, 100, [])
        payload = Report(self.folder, data).build(data)
        ordinary = lane(payload)
        practice = lane(payload, "practice")
        self.assertEqual((ordinary["games"], practice["games"]), (17, 3))
        self.assertEqual((practice["counts"]["focused"], practice["counts"]["targeted"]), (1, 2))
        for section, wins in ((ordinary, 17), (practice, 0)):
            a = deck(section, "A")
            self.assertEqual(a["wins"], wins)
            self.assertEqual(a["effective"], section["games"])
            self.assertEqual(a["stats"]["attacks"], 2 * section["games"])

    def test_paired_direction_half_weight_and_no_duplicate_checks(self):
        # Candidate plays left in leg one and right in leg two. C is the left deck.
        stage = dict(games=10, matchups=[check(91, True, False, first=1)])
        final = dict(games=20, matchups=[check(92, True, True)])
        data = archive.project(new(), 20, 20, [stage, stage, final, final])
        self.assertEqual([c["kind"] for c in data["checks"]], ["eval", "final"])
        report = Report(self.folder, data)
        payload = report.build(data)
        self.assertEqual(report.build(data)["scopes"], payload["scopes"])
        self.assertEqual(lane(payload)["games"], 0)
        phase, end = lane(payload, "eval"), lane(payload, "final")
        for section in (phase, end):
            self.assertEqual((section["games"], section["samples"]), (2, 1))
            self.assertEqual(deck(section, "C")["effective"], 1)
            self.assertEqual(deck(section, "A")["games"], 0)
        self.assertEqual(phase["counts"]["first"], 0)
        self.assertEqual(deck(phase, "C")["wins"], 2)
        self.assertEqual(deck(phase, "B")["first_games"], 2)
        self.assertEqual(deck(phase, "B")["wins"], 0)
        for leader in ("B", "C"):
            d = deck(end, leader)
            self.assertEqual((d["wins"], d["candidate_wins"], d["reference_wins"]), (1, 1, 0))

    def test_incremental_update_equals_fresh_resume(self):
        book = new()
        capture(book, 4, [(0, 0, None)])
        data = archive.project(book, 5, 6, [])
        report = Report(self.folder, data)
        first = report.build(data)
        self.assertEqual((first["start"], lane(first)["games"]), (5, 1))
        capture(book, 5, [(0, 1, None)], winners=[1])
        state = dict(IDENTITY, games=6, target=6, environment=book,
                     tests=[dict(games=6, matchups=[check(90, False, True)])])
        data = archive.from_state(self.folder, state)
        payload = report.build(data)
        self.assertEqual(lane(payload)["games"], 2)
        self.assertEqual(deck(lane(payload), "A")["wins"], 1)
        self.assertEqual(deck(lane(payload, "final"), "B")["wins"], 2)
        self.assertEqual(payload["scopes"], Report(self.folder, data).build(data)["scopes"])
        legacy = archive.from_state(self.folder, dict(state, environment=None), new())
        self.assertEqual(list(archive.rows(legacy)), [])
        self.assertEqual(legacy["checks"], data["checks"])
        self.assertIsNone(archive.from_state(self.folder, dict(state, environment=None, rules="v2"), new()))

    def test_history_filters_changed_pools_and_reused_seeds(self):
        book = new()
        capture(book, 0, [(0, 0, None)])
        data = archive.project(book, 1, 5, [])
        for run, seed in (("prior", 18), ("reused", 18), ("same", 17), ("other", 20)):
            old = new(run, seed)
            capture(old, 0, [(0, 1, None)], winners=[1])
            if run == "other":
                old["pool"] = "another-pool"
            self.save(archive.project(old, 1, 5, []))
        payload = Report(self.folder, data).build(data)
        self.assertEqual(lane(payload)["games"], 1)
        combined = lane(payload, scope="all")
        self.assertEqual((combined["games"], deck(combined, "A")["wins"]), (2, 1))
        self.assertTrue(any("reused" in msg for msg in payload["warnings"]))
        self.assertTrue(any("same" in msg for msg in payload["warnings"]))

    def test_recover_checkpoint_before_first_evaluation(self):
        old = new("old", 18)
        capture(old, 0, [(0, 0, None)])
        folder = self.folder.parent / "old"
        folder.mkdir()
        (folder / "latest.pt").touch()
        metrics = dict(environment=dict(start=1, tracked=1, pool=old["pool"]), tests=[])
        (folder / "metrics.json").write_text(archive.compact(metrics), encoding="utf-8")
        state = dict(IDENTITY, seed=18, games=1, target=10, environment=old, tests=[])
        data = archive.project(new(), 0, 10, [])
        with patch.object(archive, "read_state", return_value=state):
            payload = Report(self.folder, data).build(data)
        self.assertEqual(lane(payload, scope="all")["games"], 1)
        self.assertEqual(lane(payload)["games"], 0)

    def test_broken_check_skips_whole_history_source(self):
        old = new("bad", 18)
        capture(old, 0, [(0, 0, None)])
        broken = archive.project(old, 1, 1, [dict(games=1, matchups=[check(1, True, False)])])
        del broken["checks"][0]["leftWon"]
        self.save(broken)
        data = archive.project(new(), 0, 10, [])
        payload = Report(self.folder, data).build(data)
        self.assertTrue(any("bad" in msg for msg in payload["warnings"]))
        self.assertEqual(lane(payload, scope="all")["games"], 0)
        self.assertEqual(lane(payload, "final", "all")["games"], 0)

    def test_bad_late_batch_does_not_restore_reused_seed(self):
        for run, seed in (("a", 18), ("b", 18), ("c", 19)):
            old = new(run, seed)
            capture(old, 0, [(0, 0, None)])
            if run == "c":
                capture(old, 1, [(0, 1, None)])
                old["batches"][1]["data"] = "broken"
            self.save(archive.project(old, 2 if run == "c" else 1, 10, []))
        data = archive.project(new(), 0, 10, [])
        payload = Report(self.folder, data).build(data)
        self.assertEqual(lane(payload, scope="all")["games"], 1)

    def test_legacy_validation_error_rolls_back_both_legs(self):
        # No training batches in this old source, only two paired checks.
        broken = archive.project(new("legacy", 18), 5, 5, [
            dict(games=5, matchups=[check(1, True, False), check(2, False, True)])])
        broken["checks"][1]["plan_per_seat"] = "invalid"
        self.save(broken)
        data = archive.project(new(), 0, 10, [])
        payload = Report(self.folder, data).build(data)
        self.assertTrue(any("legacy" in msg for msg in payload["warnings"]))
        self.assertEqual(lane(payload, "final", "all")["games"], 0)

    def test_card_aggregates_are_scoped_to_opponent_and_recorded_games(self):
        book = new()
        capture(book, 0, [(0, 0, None), (1, 1, None), (1, 0, None)], winners=[0, 1, 1],
                cards=[[{"A1": {"seen": 1, "played": 1}}, {"B1": {"seen": 1}}],
                       [{"A1": {"opening": 1, "seen": 1}}, {"C1": {"seen": 1}}], None])
        data = archive.project(book, 3, 10, [])
        payload = Report(self.folder, data).build(data)
        serialized = archive.compact(payload)
        for raw_field in ("seed", "batches", "sides", "checks"):
            self.assertNotIn(f'"{raw_field}":', serialized)
        ordinary = lane(payload)
        a = deck(ordinary, "A")
        b, c = deck(ordinary, "B")["id"], deck(ordinary, "C")["id"]

        def a1(row):
            return next(card for card in row["cards"] if card["id"] == "A1")

        overall, vs_b, vs_c = a1(a), a1(a["vs"][b]), a1(a["vs"][c])
        self.assertEqual((a["games"], overall["games"], overall["seen_wins"]), (3, 2, 1))
        self.assertEqual((vs_b["games"], vs_b["used"], vs_b["seen_wins"]), (1, 1, 1))
        self.assertEqual((vs_c["games"], vs_c["used"], vs_c["seen_wins"]), (1, 0, 0))
        self.assertEqual((vs_b["opening"], vs_c["opening"]), (0, 1))

    def test_grading_requires_opponent_coverage_and_ignores_mirrors(self):
        book = archive.create("current", IDENTITY, TRAIN + [setup("A", "A")], EXAM)
        plan = [(i % 3, i % 2, None) for i in range(60)] + [(3, 0, None)]
        capture(book, 0, plan)
        data = archive.project(book, 61, 61, [])
        ordinary = lane(Report(self.folder, data).build(data))
        a = deck(ordinary, "A")
        self.assertEqual((ordinary["coverage"], ordinary["possible"]), (3, 3))
        self.assertEqual((a["games"], a["wins"], a["effective"], a["opponents"]), (62, 61, 60, 3))
        self.assertGreater(a["low"], 50)
        self.assertEqual(a["grade"], "偏强")
        self.assertEqual(deck(ordinary, "B")["grade"], "待积累")


if __name__ == "__main__":
    unittest.main()
