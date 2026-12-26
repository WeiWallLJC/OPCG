"""Train-time coverage only. No tactic is scored by a proposal priority."""
import unittest
from unittest.mock import patch

import numpy as np

from learner import ability_paths as paths
from learner import continuations as cont
from learner.arena import Budget, Episode
from learner.search import Point


def unit(kind, cost=0, steps=(), **extra):
    timing = "played" if kind == "character" else "main"
    return dict(kind=kind, cost=cost, abilities=[dict(when=timing, plan=dict(steps=list(steps)))], **extra)


def catalog():
    deploy = dict(op="deploy", where=dict(kind="character", anyTraits=["Fleet"]))
    return {"leader": unit("leader", steps=[dict(op="discardCost", count=1, pay=3), deploy]),
            "ally": unit("character", 8, traits=["Fleet"]),
            "other": unit("character", 1, traits=["Scout"]),
            "support": unit("character", 3, [dict(op="deploy", where=dict(maxCost=2))]),
            "stage": unit("stage"), "event": unit("event", 2, [dict(op="draw")])}


def probe(i=0, seat=0, don=3, hand=("other", "ally"), *, paid=False, source=1, turn=5):
    me = dict(activeDon=don, leader=dict(uid=1, id="leader"), board=[],
              stage=dict(uid=2, id="stage"), hand=list(hand), handCount=len(hand), life=3)
    other = dict(activeDon=1, leader=dict(uid=4, id="rival"), board=[], handCount=4, life=3)
    v = dict(phase="main", actor=seat, turn=turn, revision=i, me=me, other=other)
    moves = [dict(kind="attach", key="attach", label="贴咚", source=1),
             dict(kind="activate", key="activate", label="发动", source=source, cost=0),
             dict(kind="end", key="end", label="结束")]
    p = Point("g", v, ([], []), moves, ())
    prior = np.array([.1, .9, 0.]) if paid else np.array([.999, 0., .001])
    return cont.Probe(p, prior, int(prior.argmax()), i)


class AbilityPaths(unittest.TestCase):
    def test_payment_preserves_a_deployable_copy(self):
        cards = catalog()
        for hand, expected in [(("ally",), []), (("ally", "ally"), ["ally"]),
                               (("other", "other"), []), (("other", "ally"), ["ally"])]:
            p = probe(hand=hand).point
            move = p.moves[1]
            self.assertEqual(paths.fee(p.view, move, cards), 3)
            self.assertEqual(paths.targets(p.view, move, cards), expected)
            self.assertEqual(move["cost"], 0)
        p.view["me"]["handDeployLocked"] = True
        self.assertEqual(paths.targets(p.view, move, cards), [])

    def test_play_cost_filters_and_acting_slot(self):
        cards = catalog()
        p = probe(hand=("support", "ally", "other", "event")).point
        move = dict(kind="play", hand=0, cost=3)
        self.assertEqual(paths.targets(p.view, move, cards), ["other"])
        self.assertEqual(paths.fee(p.view, move, cards), 3)
        p.view["me"]["handCosts"] = [1, 1, 1, 1]
        self.assertEqual(paths.targets(p.view, move, cards), ["ally", "other"])
        self.assertEqual(paths.steps(p.view, dict(kind="play", hand=3), cards), [dict(op="draw")])
        self.assertEqual(paths.steps(p.view, p.moves[0], cards), [])

    def _compare(self, probes, rate, focus=None):
        ep = Episode(12, 0, focus=focus, final=dict(revision=30))
        chosen = []
        def retest(client, chunk, *args):
            result = []
            for _, q, pair, _ in chunk:
                chosen.append((q.index, pair))
                screen = [(0, 35, 8), (0, 36, 8)]
                result.append((screen, [], cont.assess(screen, [], q.point.view["actor"], 5)))
            return result
        budget = Budget(matched=True, rate=rate, simulations=2, recheck_worlds=6)
        with patch.object(cont, "_retest", side_effect=retest):
            cont.compare(None, catalog(), None, [ep], [probes], ["g"], budget)
        self.assertEqual(ep.preferences, [])
        self.assertEqual(ep.counts["ability_accepted"], 0)
        return ep.counts, chosen

    def test_both_seats_even_at_zero_prior_and_small_budget(self):
        probes = [probe(0, don=6), probe(1, hand=("ally",)), probe(2),
                  probe(3, seat=1, paid=True, source=2)]
        counts, chosen = self._compare(probes, .1)
        self.assertEqual(chosen, [(3, (1, 0)), (2, (0, 1))])
        self.assertEqual(counts["ability_reserved"], 2)
        self.assertEqual(counts["ability_extra"], 1)
        self.assertEqual(counts["ability_compared"], 2)
        self.assertEqual(counts["ability_leader_compared"], 1)
        self.assertFalse(self._compare(probes, 0)[1])

    def test_priority_does_not_duplicate_focus_planner_or_reopened_window(self):
        probes = [probe(0), probe(1), probe(2, seat=1), probe(3, turn=7), probe(4, turn=9)]
        probes[0].challenge = 1
        counts, chosen = self._compare(probes, .8, "main:attach")
        self.assertEqual([i for i, _ in chosen], [4, 3, 2, 0])
        self.assertEqual(counts["ability_extra"], 0)
        self.assertEqual(counts["ability_repeats"], 1)
        self.assertEqual(counts["plan_checked"], 1)
        self.assertGreater(counts["focus_hits"], 0)

    def test_last_affordable_window_beats_later_excess_and_empty_targets(self):
        probes = [probe(0), probe(1, turn=7), probe(2, turn=9, don=5)]
        probes[0].point.view["choiceFacts"] = {"activate": {"emptyTargets": True}}
        probes[2].point.moves[0].update(kind="play", cost=4)
        for seed in range(8):
            pairs, _ = cont._main_probes(probes, catalog(), np.random.default_rng(seed))
            self.assertEqual(pairs, {1: (0, 1)})

    def test_only_accepted_evidence_can_favour_or_reject_an_activation(self):
        for winner in (0, 1):
            ep = Episode(13, 0)
            q = probe()
            screen = [(1-winner, 12, 8), (winner, 12, 8)]
            checked = cont.assess(screen, screen * 6, 0, 5)
            cont._record(ep, q, (0, 1), screen * 7, checked)
            self.assertEqual(ep.counts["ability_leader_accepted"], 1)
            self.assertEqual(ep.counts["ability_preferred"], int(winner == 0))
            self.assertEqual(len(ep.preferences), 1)


if __name__ == "__main__":
    unittest.main()
