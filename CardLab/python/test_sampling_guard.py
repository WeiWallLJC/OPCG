"""Self-play retries keep legal follow-ups while dropping empty attempts."""
import unittest
from unittest.mock import Mock, patch

import numpy as np

from cardlab import Client
from deckstore import DeckStore
from learner.arena import Budget, Episode, play
from learner.foresight import Advice
from learner.search import Point, policy_moves
from learner.selection import SamplingGuard


def window(revision, *kinds, phase="main", **extra):
    v = dict(actor=0, turn=5, turnOwner=0, phase=phase, revision=revision, events=[],
             me=dict(activeDon=2, hand=["A"]), other=dict(life=1),
             actions=[dict(kind=k, key=f"{k}:{i}", source=i, label=k)
                      for i, k in enumerate(kinds)])
    v.update(extra)
    return v


class SamplingTests(unittest.TestCase):
    def attempt(self):
        guard = SamplingGuard()
        first = window(0, "activate", "activate", "end")
        guard.record(first, first["actions"], 0)
        follow = window(1, "decline", phase="effect", events=[dict(type="activate")])
        self.assertFalse(guard.observe(follow, follow["actions"]))
        guard.record(follow, follow["actions"], 0)
        return guard, dict(first, revision=2, events=[dict(type="decline")])

    def test_only_a_proven_empty_route_loses_probability(self):
        guard, again = self.attempt()
        self.assertTrue(guard.observe(again, again["actions"]))
        weights = np.array([.97, .01, .02])
        guard.restrict(weights)
        np.testing.assert_array_equal(weights, [0., .01, .02])
        # A different ability may also be a no-op. Never cycle between them.
        guard.record(again, again["actions"], 1)
        back = dict(again, revision=3, events=[dict(type="activate")])
        self.assertTrue(guard.observe(back, back["actions"]))
        weights[:] = 1.
        guard.restrict(weights)
        np.testing.assert_array_equal(weights, [0., 0., 1.])

    def test_actual_changes_reopen_the_action(self):
        for change in (
            dict(turn=7), dict(actor=1), dict(me=dict(activeDon=3, hand=["A"])),
            dict(other=dict(life=0)), dict(pending=["pending"]),
            dict(choiceFacts={"activate:0": {"emptyTargets": True}}),
            dict(events=[dict(type="privateLook")]),
        ):
            with self.subTest(change=change):
                guard, again = self.attempt()
                self.assertFalse(guard.observe(dict(again, **change), again["actions"]))
                w = np.ones(3)
                guard.restrict(w)
                np.testing.assert_array_equal(w, np.ones(3))
        guard, again = self.attempt()
        again["actions"][0]["donIds"] = [5]
        self.assertFalse(guard.observe(again, again["actions"]))

    def test_only_empty_activation_left_after_a_certified_loss_filter(self):
        c = Mock()
        root = window(0, "end", "activate",
                      choiceFacts={"end:0": dict(terminalOutcome=-1, terminalReason="deckOutWin")})
        follow = window(1, "decline", phase="effect", events=[dict(type="activate")])
        back = dict(root, revision=2, events=[dict(type="decline")])
        last = dict(actor=-1, revision=3, winner=1, reason="deckOutWin", turn=6)
        c.batch.side_effect = [[{}], [root], [follow], [back], [last], [{}]]
        def point(name, view, history, catalog):
            moves, indices = policy_moves(view, catalog)
            return Point(name, view, history, moves, (), indices)
        predict = Mock()
        with patch.object(Point, "make", side_effect=point), patch("learner.arena.TerminalTrace"):
            episode, = play(c, dict(cards=[]), [Episode(3,0)], predict, budget=Budget(rate=0))
        self.assertEqual([args.args[0][0]["key"] for args in c.batch.call_args_list[2:-1]],
                         ["activate:1", "decline:0", "end:0"])
        self.assertEqual(episode.final, last)
        self.assertEqual(episode.counts["exhausted_windows"], 1)
        self.assertEqual(episode.samples, [])
        predict.assert_not_called()

    def test_single_opening_with_more_continuations_is_not_exhausted(self):
        guard = SamplingGuard()
        root = window(0, "activate")
        effect = window(1, "decline", "pay", phase="effect", events=[dict(type="activate")])
        guard.record(root, root["actions"], 0)
        guard.observe(effect, effect["actions"])
        guard.record(effect, effect["actions"], 0)
        self.assertTrue(guard.observe(dict(root, revision=2), root["actions"]))
        self.assertFalse(guard.exhausted(root["actions"]))
        guard.record(root, root["actions"], 0)
        guard.observe(effect, effect["actions"])
        weights = np.ones(2)
        guard.restrict(weights)
        np.testing.assert_array_equal(weights, [0., 1.])

    def test_noop_removed_before_review_and_deferred_replay_preserved(self):
        c = Mock()
        first = window(0, "attach", "end")
        root = window(1, "activate", "end")
        follow = window(2, "decline", phase="effect", events=[dict(type="activate")])
        back = dict(root, revision=3, events=[dict(type="decline")])
        last = dict(actor=-1, revision=4, winner=0, reason="damage", turn=5)
        c.batch.side_effect = [[{}], [first], [root], [follow], [back], [last], [{}]]
        c.replay.return_value = {"steps": [0, 1, 2, 3]}
        game = Episode(42, 0)
        game.rng = Mock()
        game.rng.choice.side_effect = lambda n, p: np.argmax(p)
        def point(name, view, history, catalog):
            return Point(name, view, history, view["actions"], (view["revision"],))
        def predict(positions):
            return [(np.array([.99,.01]), 0.) for _ in positions]
        with patch.object(Point, "make", side_effect=point), patch("learner.resources.vector"), \
                patch("learner.arena.TerminalTrace") as terminal, \
                patch("learner.foresight.Planner") as planner, \
                patch("learner.continuations.compare") as compare:
            terminal.return_value.record.return_value = None
            plan = planner.return_value
            plan.scheduled.return_value = True
            plan.think.return_value = Advice(np.array([.99,.01]), dict(status="compared"))
            plan.estimates = [(0,1,.1,"terminal")]
            episode, probes, _, _, log, name = play(
                c, dict(cards=[]), [game], predict, budget=Budget(matched=True, plan_per_seat=2),
                defer_review=True)
        compare.assert_not_called()
        self.assertIsNone(episode.log)
        self.assertIs(log, c.replay.return_value)
        c.replay.assert_called_once_with(name)
        self.assertEqual([p.point.view["revision"] for p in probes], [0,3])
        self.assertEqual([p.index for p in probes], [0,1])
        self.assertEqual([s[0] for s in episode.samples], [(0,), (3,)])
        self.assertEqual([e[0] for e in episode.estimates], [0,1])
        self.assertEqual([p.played for p in probes], [0,1])
        counts = episode.counts
        self.assertEqual(counts["cancelled_routes"], 1)
        self.assertEqual(counts["cancelled_samples"], 1)
        self.assertEqual(counts["decisions"], 2)
        self.assertEqual(counts["samples_seat_0"], 2)
        self.assertEqual(counts["plan_estimates"], 2)
        self.assertEqual(counts["learn_activate"], 1)
        self.assertEqual(counts["move_activate"], 1)
        self.assertEqual(counts["move_decline"], 1)

    def test_real_cancel_then_payment_is_still_available(self):
        # The user-reported card can still be activated with 4 active DON.
        # Use a fixed test policy that always favours declining when offered.
        guard = SamplingGuard()
        with Client() as c:
            setup = DeckStore().setup(c, "meta-op09-062", "meta-op18-060")
            c.new("test", 335764200, first=1, setup=setup)
            view = c.request("decision", game="test", compact=True)
            catalog = {x["id"]: x for x in setup["cards"]}
            previous = None
            picked = []
            while view["turn"] <= 5:
                p = Point.make("test", view, ([], []), catalog)
                me, moves = view["me"], p.moves
                cancelled = guard.observe(view, moves)
                self.assertEqual(cancelled, previous == "decline")
                gunko = next((u["uid"] for u in me["board"] if u["id"] == "OP18-084"), None)
                preferred = 0
                for j, m in enumerate(moves):
                    if m["kind"] == "end":
                        preferred = j
                    if m["kind"] == "decline":
                        preferred = j
                        break
                    if (not gunko and m["kind"] == "play"
                            and me["hand"][m["hand"]] == "OP18-084"):
                        preferred = j
                        break
                    if (m["kind"] == "activate" and m["source"] == gunko
                            and me["activeDon"] >= 4):
                        preferred = j
                        break
                weights = np.ones(len(moves))
                weights[preferred] = 10.
                guard.restrict(weights)
                index = int(weights.argmax())
                guard.record(view, moves, index)
                previous = moves[index]["kind"]
                if view["turn"] == 5:
                    picked.append(previous)
                    self.assertLessEqual(len(picked), 4)
                view, = c.batch([p.step(index)])
                if previous == "pay":
                    break
            self.assertEqual(picked, ["activate", "decline", "activate", "pay"])
            self.assertEqual(view["me"]["activeDon"], 1)


if __name__ == "__main__":
    unittest.main()
