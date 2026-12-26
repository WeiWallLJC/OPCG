import unittest
from pathlib import Path
from unittest.mock import patch

from learner.search import Point
from verify_planning import PANEL, _Audit, _panel, _visible, _seeds, _score, _rollout, summarize


class PlanningTests(unittest.TestCase):
    def test_fresh_worlds_even_for_a_renumbered_subset(self):
        from verify_planning import _holdout_seeds
        excluded = set(_seeds(0x524636,46,2,()))
        check = _holdout_seeds(0,46,48,excluded)
        self.assertEqual(len(set(check)),48)
        self.assertFalse(excluded.intersection(check))
        for i in range(len(PANEL)):
            self.assertFalse(set(check).intersection(_seeds(i,46,60,excluded)))

    def test_default_panel_and_explicit_local_revisions(self):
        self.assertIs(_panel(None), PANEL)
        self.assertEqual(_panel([(__file__, "2,30"), (__file__, "2,4")]),
                         ((Path(__file__).resolve(), {2:None, 30:None, 4:None}),))
        with self.assertRaises(ValueError):
            _panel([(__file__, "-1")])

    def test_public_history_and_disjoint_repeatable_worlds(self):
        public = dict(audience=-1)
        own = dict(audience=1)
        self.assertEqual(_visible(([dict(audience=0)], [public, own]), 1),
                         ([public], [public, own]))
        first = _seeds(0, 4, 12, set())
        audit = _Audit(type("Sink", (), {"batch": lambda _, rows: rows})())
        requests = [dict(op="sampledFork", seed=s, rivalDeck=["public"], to=f"sample{s}") for s in first]
        self.assertEqual(audit.batch(iter(requests)), requests)
        audit.batch([dict(op="fork", game=requests[0]["to"], to="branch")])
        audit.batch([dict(op="fork", game="branch", to="child")])
        with self.assertRaises(ValueError):
            audit.batch([dict(op="fork", game="real", to="illegal")])
        with self.assertRaises(ValueError):
            audit.batch([dict(op="sampledFork", seed=7, assumeDecks="open", to="bad")])
        next_set = _seeds(0, 4, 12, audit.seeds)
        self.assertEqual(next_set, _seeds(0, 4, 12, set(first)))
        self.assertEqual(len(set(first+next_set)), 24)

    def test_terminal_pairs_only_and_actor_orientation(self):
        pairs = [(1, 0), (1, 0), (0, 1), (0, 0), (1, 1), (0, -1), (None, 1)]
        counts = _score(pairs, 0)
        self.assertEqual(counts, dict(new_only=2, old_only=1, both_win=1, both_lose=1,
                                      unresolved=2))
        self.assertEqual(_score(pairs, 1)["old_only"], 2)
        data = summarize([dict(leader="L", category="main", test=dict(counts, diverged=3))])
        self.assertEqual((data["old_wins"], data["new_wins"], data["divergent_positions"]), (2, 3, 1))
        self.assertEqual(data["root_changes"], 0)

    def test_coverage_separates_skipped_searched_and_branched_positions(self):
        rows = [dict(category="attack", leader="a", new=dict(
                    seconds=secs, status=status, tree=tree))
                for secs, status, tree in (
                    (1, "compared", dict(branches=2, depth=3)),
                    (2, "compared", dict(branches=0, depth=1)),
                    (0, "no_prior", {}))]
        data = summarize(rows)
        self.assertEqual(data["new"]["median_seconds"], 1.5)
        self.assertEqual(data["by_category"]["attack"], dict(
            positions=3, searched=2, branched=1, extra_branches=2, max_depth=3,
            root_changes=0, divergent_positions=0))

    def test_same_opening_but_distinct_bound_continuation(self):
        calls = []

        class Cursor:
            done = False

            def choose(self, view, moves, scores):
                assert view["actor"] == 1
                self.done = True
                return 1

        def frame(actor, revision, keys):
            return dict(actor=actor, revision=revision, turn=2, phase="effect",
                        actions=[dict(key=k) for k in keys])

        class Client:
            def batch(self, cmds):
                calls.append(cmds)
                replies = []
                for cmd in cmds:
                    if cmd["op"] in ("sampledFork", "drop"):
                        replies.append({})
                    elif cmd["key"] == "start":
                        replies.append(frame(0, 2, ["opponent"]))
                    elif cmd["key"] == "opponent":
                        replies.append(frame(1, 3, ["normal", "follow"]))
                    else:
                        replies.append(dict(actor=-1, winner=int(cmd["key"] == "follow")))
                return replies

        def make(name, v, history, _):
            return Point(name, v, history, v["actions"], ())

        route = Cursor()
        p = make("real", frame(1, 1, ["start"]), ([], []), {})
        with patch.object(Point, "make", side_effect=make):
            result = _rollout(Client(), p, (0, 0), (None, route), [1, 9], ["market"], {},
                              lambda positions: [([.9, .1], 0.) for _ in positions])
        self.assertFalse(route.done)
        self.assertEqual(result["new_only"], 2)
        self.assertEqual(result["diverged"], 2)
        self.assertEqual([c["seed"] for c in calls[0]], [1, 1, 9, 9])
        self.assertTrue(all(c["rivalDeck"] == ["market"] for c in calls[0]))
        self.assertTrue(all(c["op"] == "drop" for c in calls[-1]))

    def test_repetition_guard_covers_root_and_both_continuations(self):
        actions = []
        moves = [dict(key=k) for k in ("repeat", "different")]
        view = dict(actor=1, revision=1, turn=3, phase="main", actions=moves)

        class Cursor:
            done = False

            def choose(self, v, candidates, scores):
                return 0

            def cancel(self):
                self.done = True

        class Client:
            def batch(self, requests):
                if requests[0]["op"] != "act":
                    return [{} for _ in requests]
                actions.append([cmd["key"] for cmd in requests])
                return [dict(view, revision=2) if cmd["revision"] == 1
                        else dict(actor=-1, winner=0) for cmd in requests]

        p = Point("real", view, ([], []), moves, ())
        with patch.object(Point, "make", side_effect=lambda name, v, h, _: Point(name, v, h, moves, ())):
            result = _rollout(Client(), p, (0, 0), (None, Cursor()), [12], ["market"], {},
                              lambda positions: [([.9, .1], 0.) for _ in positions])
        self.assertEqual(actions, [["repeat", "repeat"], ["different", "different"]])
        self.assertEqual(result["diverged"], 0)
        self.assertEqual(result["both_lose"], 0)
        self.assertEqual(result["repeat_cancelled"], 1)
