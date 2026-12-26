"""Seat, privacy and isolation checks for the self-play environment counters."""
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

import numpy as np

from cardlab import Client
from deckstore import DeckStore
from learner.arena import Budget, Episode, play
from learner.metatrace import CardTrace, MetaTrace


def view(actor, turn, events=(), *, life=(3, 4), phase="main"):
    sides = [dict(seat=i, leader=dict(uid=10+i), life=n, handCount=5+i,
                  activeDon=2+i, hand=["secret"], knownTop=["secret"])
             for i, n in enumerate(life)]
    return dict(actor=actor, turn=turn, revision=turn, me=sides[actor],
                other=sides[1-actor], phase=phase, events=events)


def point(actor, turn, kind, **kwargs):
    return SimpleNamespace(game="g", view=view(actor, turn),
                           moves=[dict(kind=kind, label="secret", **kwargs)])


def uniform(positions):
    return [(np.full(len(p[2]), 1/len(p[2])), 0.) for p in positions]


class CardTraceTests(unittest.TestCase):
    def test_card_id_is_from_hand_slot_not_don_or_target_or_discard(self):
        trace = CardTrace()

        def step(hand, kind, slot=-1, *, legal=(), **kwargs):
            p = point(0, 1, kind, hand=slot, **kwargs)
            p.view["me"].update(
                hand=hand, board=[dict(id="Unit", uid=5)],
                stage=dict(id="Stage", uid=8), don=[dict(id="DON", uid=2)])
            p.view["actions"] = [*p.moves, *legal]
            trace.record(p, dict(actor=0), 0, [])

        step(["C", "C", "A", "B", "E"], "keep")
        step(["C", "C", "A", "B", "E"], "attach", target=5, donIds=[2],
             legal=[dict(kind="play", hand=2), dict(kind="play", hand=2),
                    dict(kind="replace", hand=3)])
        step(["C", "C", "A", "B", "E"], "play", 0, donIds=[2])
        step(["C", "A", "B", "E"], "replace", 0, target=5)
        step(["A", "B", "E"], "counter", 1, legal=[dict(kind="counter", hand=0)])
        step(["A", "E"], "counterEvent", 1, target=5)
        step(["A", "Z"], "activate", 0, source=5)
        step(["Z"], "activate", source=8)
        step(["Z"], "activate", source=10)  # leader
        step(["Z"], "trigger", target=5)
        rows, other = trace.finish()
        self.assertEqual(other, {})
        self.assertEqual(list(rows), sorted(rows))
        self.assertEqual(rows, {
            "C": dict(opening=1, seen=1, playable=1, played=2),
            "A": dict(opening=1, seen=1, playable=1, counterable=1),
            "B": dict(opening=1, seen=1, playable=1, counterable=1, countered=1),
            "E": dict(opening=1, seen=1, playable=1, counterable=1, played=1,
                      countered=1, counter_events=1),
            "Z": dict(seen=1),
            "Unit": dict(activated=1),
            "Stage": dict(activated=1),
        })

    def test_redraw_uses_only_requested_seat_view_and_excludes_rejected_five(self):
        trace = CardTrace()
        client = Mock()
        redraws = []
        p = point(1, 0, "mulligan")
        trace.record(p, view(0, 0), 0, redraws)
        client.batch.return_value = [dict(me=dict(seat=1, hand=["C", "C", "D"]))]
        CardTrace.read_redraws(client, redraws)
        client.batch.assert_called_once_with([dict(op="observe", game="g", seat=1)])
        same = view(0, 1)
        same["me"]["hand"] = ["B"]
        redraws = []
        trace.record(point(0, 0, "mulligan"), same, 0, redraws)
        self.assertFalse(redraws)
        mark = dict(opening=1, seen=1)
        self.assertEqual(trace.finish(), [{"B": mark}, {"C": mark, "D": mark}])

    def test_bad_slot_or_missing_redraw_drops_card_sample_only(self):
        trace = CardTrace()
        p = point(0, 1, "play", hand=-1)
        p.view["actions"] = p.moves
        trace.record(p, view(0, 1), 0, [])
        self.assertEqual(trace.finish(), [{}, {}])
        client = Mock()
        client.batch.side_effect = RuntimeError("unavailable")
        trace = CardTrace()
        pending = []
        trace.record(point(1, 0, "mulligan"), view(0, 0), 0, pending)
        CardTrace.read_redraws(client, pending)
        self.assertEqual(trace.finish(), [{}, {}])


class TraceTests(unittest.TestCase):
    def test_public_events_and_moves_use_the_right_seat(self):
        trace = MetaTrace()
        client = Mock()
        trace.record(client, point(1, 0, "keep"),
                     view(0, 0, life=(0, 0), phase="mulligan"), 0)
        trace.record(client, point(0, 1, "end"),
                     view(0, 2, [dict(type="turn", seat=1)]), 0)
        trace.record(client, point(1, 2, "replace"), view(1, 2, [
            dict(type="enter", seat=1),
            dict(type="ko", seat=0),
            dict(type="damage", amount=1, audience=1, seat=1, card="secret"),
        ]), 0)
        trace.record(client, point(1, 2, "attach"), view(1, 2), 0)
        trace.record(client, point(1, 2, "attack", target=10), view(0, 2), 0)
        trace.record(client, point(0, 2, "block"), view(0, 2), 0)
        trace.record(client, point(0, 2, "counter", amount=2000), view(0, 2), 0)
        trace.record(client, point(0, 2, "counterEvent", amount=4000), view(1, 2), 0)
        trace.record(client, point(1, 2, "attack", target=45), view(0, 2), 0)
        trace.record(client, point(0, 2, "resolve"), view(0, 2, [
            dict(type="damage", amount=1, seat=0),
            dict(type="damage", amount=1, seat=0),
        ], life=(1, 4)), 0)
        # Paying life to zero counts as reaching zero, never as damage.
        trace.record(client, point(0, 3, "activate"), view(0, 3, life=(0, 4)), 0)
        client.observe.return_value = view(0, 4, [
            dict(type="damage", amount=1, seat=1),
        ], life=(1, 3), phase="finished")
        trace.record(client, point(1, 4, "resolve"), dict(actor=-1), 0)
        client.observe.assert_called_once_with("g", -1)
        self.assertNotIn("secret", repr(vars(trace)))
        self.assertEqual(trace.finish(Episode(1, 0)), [
            dict(guard_turns=1, guard_don=2, guard_hand=5, ko_lost=1, blocks=1,
                 counters=1, counter_power=2000, counter_events=1, zero=1, zero_turn=3,
                 damage=1, first_damage_turn=4),
            dict(plays=1, deploy=1, attach=1, attacks=2, face=1, board=1,
                 damage=2, first_damage=1, first_damage_turn=2),
        ])

    def test_comparison_evidence_by_initial_choice_and_mirror_seat(self):
        trace = MetaTrace()
        game = Episode(1, 0)
        for seat, rev, played, checked in ((0, 2, 0, "reversed"),
                                           (1, 3, 1, "confirmed"),
                                           (0, 4, 1, "unclear")):
            p = point(seat, rev, "play")
            p.moves.append(dict(kind="attach"))
            advice = SimpleNamespace(challenger=1, report=dict(status="compared"))
            trace.record(None, p, view(seat, rev), played, advice)
            game.foresight.append(dict(revision=rev, leader="mirror", verified=checked))
        game.signals = [
            dict(seat=0, phase="main", kind="attack", accepted=True, advantage=.2),
            dict(seat=0, phase="counter", kind="resolve", accepted=True, advantage=-.2),
            dict(seat=0, phase="effect", kind="discard", accepted=False, advantage=-.1),
            dict(seat=1, phase="main", kind="replace", accepted=True, advantage=-.25),
            dict(seat=1, phase="main", kind="secret", accepted=True, advantage=-.1),
        ]
        self.assertEqual(trace.finish(game), [
            dict(plays=1, attach=1, plan=2, plan_changed=2, plan_followed=1,
                 plan_checked=2, plan_reversed=1, tested=3, verified=2,
                 verified_attack=1, verified_guard=1, errors=1, error_guard=1),
            dict(attach=1, plan=1, plan_changed=1, plan_followed=1,
                 plan_checked=1, plan_confirmed=1, tested=2, verified=2,
                 verified_play=1, verified_other=1, errors=2, error_play=1, error_other=1),
        ])

    def test_real_matched_games_do_not_count_continuations(self):
        with Client() as c:
            setup = DeckStore().setup(c, "meta-op14-001", "meta-op09-081")
            games = [Episode(42, 1), Episode(125, 0, focus="main:attack")]
            play(c, setup, games, uniform, budget=Budget(
                matched=True, rate=.005, simulations=2, recheck_worlds=3, plan_per_seat=1))
        for g in games:
            def total(name):
                return sum(s.get(name, 0) for s in g.meta_sides)
            self.assertEqual(len(g.meta_sides), 2)
            self.assertFalse(total("trace_failed"))
            self.assertTrue(all(type(n) is int for s in g.meta_sides for n in s.values()))
            self.assertEqual(total("attacks"), g.counts["move_attack"])
            self.assertEqual(total("attacks"), total("face") + total("board"))
            self.assertEqual(total("plays"), g.counts["move_play"] + g.counts["move_replace"])
            self.assertEqual(total("counters"), g.counts["move_counter"])
            self.assertEqual(total("guard_turns"), g.final["turn"] - 1)
            self.assertEqual(total("first_damage"), 1)
            self.assertGreater(total("tested"), 0)
            self.assertEqual(total("tested"), len(g.signals))
            self.assertEqual(total("verified"), g.counts["accepted"])
            self.assertEqual(total("errors"), g.counts["accepted_alternative"])
            self.assertEqual(total("plan"), g.counts["plan_compared"])
            self.assertEqual(total("plan_checked"), g.counts["plan_checked"])
            def card_total(name):
                return sum(row.get(name, 0) for seat in g.meta_cards for row in seat.values())
            self.assertEqual(card_total("played"), total("plays") + total("counter_events"))
            self.assertEqual(card_total("countered"), total("counters") + total("counter_events"))
            self.assertEqual(card_total("counter_events"), total("counter_events"))
            self.assertTrue(all(0 < sum(row.get("opening", 0) for row in seat.values()) <= 5
                                for seat in g.meta_cards))

    def test_trace_failure_does_not_change_real_game_or_evaluation(self):
        with Client() as c:
            setup = DeckStore().setup(c, "meta-op14-001", "meta-op09-081")
            a, b, exam = Episode(125, 0), Episode(125, 0), Episode(125, 0, candidate=0)
            play(c, setup, [a], uniform, budget=Budget(rate=0), save_first=True)
            self.assertGreater(a.counts["move_mulligan"], 0)
            c.new("check", a.seed, a.first, setup)
            for step in a.log["steps"][:2]:
                seat = step["seat"]
                c.step("check", seat, step["revision"], step["key"])
                expected = set(c.observe("check", seat)["me"]["hand"])
                opening = {cid for cid, row in a.meta_cards[seat].items() if row.get("opening")}
                self.assertEqual(opening, expected)
            with patch.object(MetaTrace, "_public", side_effect=ValueError("bad event")), \
                 patch.object(CardTrace, "_hand", side_effect=ValueError("bad hand")):
                play(c, setup, [b], uniform, budget=Budget(rate=0), save_first=True)
            with patch("learner.arena.MetaTrace") as tracked, patch("learner.arena.CardTrace") as cards:
                play(c, setup, [exam], uniform, reference=uniform)
                tracked.assert_not_called()
                cards.assert_not_called()
        self.assertEqual(a.log, b.log)
        self.assertEqual(a.rng.random(), b.rng.random())
        self.assertEqual(a.counts, b.counts)
        self.assertEqual(b.meta_sides, [{"trace_failed": 1}, {"trace_failed": 1}])
        self.assertEqual(b.meta_cards, [{}, {}])
        self.assertEqual(exam.meta_sides, [{}, {}])
        self.assertEqual(exam.meta_cards, [{}, {}])
