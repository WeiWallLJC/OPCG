"""No saved game, card-specific tactic or learned weights required."""
import unittest
from unittest.mock import patch

import numpy as np

from learner.continuations import _deploy_probes
from learner.foresight import Planner, _Line
from learner.turnpaths import Cursor, Route, openings, compare, paired
from test_ability_paths import catalog, probe


def prompt(p, hand, kind, slots, source=1):
    p.view["phase"] = "effect"
    p.view["me"]["hand"] = hand
    p.moves = [dict(kind=kind, source=source, hand=i, key=f"{kind}/{i}") for i in slots]
    return p


def results(pattern):
    return [_Line("", (), result=1 if ch == "W" else 0 if ch == "?" else -1,
                  won=int(ch == "W"), lost=int(ch == "L")) for ch in pattern]


class TurnPaths(unittest.TestCase):
    def test_spending_the_last_don_and_duplicate_targets(self):
        p = probe(hand=("ally", "ally", "other")).point
        cards = catalog()
        self.assertEqual(openings(p,0,cards), [Route(1,1,"ally")])
        p.view["me"]["activeDon"] += 1
        self.assertEqual(openings(p,0,cards), [])
        self.assertEqual(openings(p,2,cards), [Route(1,1,"ally")])
        p.view["me"]["activeDon"] = 0
        self.assertEqual(openings(p,2,cards,rescue=True), [])

    def test_follow_a_card_not_the_old_slot(self):
        p = probe().point
        plan = Cursor(Route(1,1,"ally"),p.view)
        prompt(p, ["other","ally"], "discardCost", [0,1])
        self.assertEqual(plan.choose(p.view,p.moves,[.01,.99]),0)
        prompt(p, ["ally"], "deploy", [-1,0])
        self.assertEqual(plan.choose(p.view,p.moves,[.99,.01]),1)
        self.assertTrue(plan.done and plan.valid)
        self.assertIsNone(plan.choose(p.view,p.moves,[.99,.01]))

    def test_preserve_a_copy_when_paying_multiple_cards(self):
        p = probe().point
        plan = Cursor(Route(1,1,"ally"),p.view)
        prompt(p, ["ally","other","ally"], "discardCost", [-1,-1])
        p.moves[0]["targets"] = [0,2]
        p.moves[1]["targets"] = [1,2]
        self.assertEqual(plan.choose(p.view,p.moves,[.9,.1]),1)
        prompt(p, ["ally"], "deploy", [-1])
        self.assertIsNone(plan.choose(p.view,p.moves,[1.]))
        self.assertFalse(plan.valid)

    def test_do_not_hijack_another_effect_or_turn(self):
        for delta,source in ((dict(turn=7),1), (dict(actor=1),1), (dict(phase="main"),1), ({},12)):
            p = probe().point
            plan = Cursor(Route(1,1,"ally"),p.view)
            prompt(p, ["ally"], "deploy", [-1,0], source)
            p.view.update(delta)
            self.assertIsNone(plan.choose(p.view,p.moves,[.9,.1]))
            self.assertFalse(plan.valid)
        for name, expected in (("support",1), ("unrelated",None)):
            p = probe().point
            plan = Cursor(Route(0,-1,"other","support"),p.view)
            prompt(p, ["other"], "deploy", [-1,0], 12)
            p.view["pending"] = [dict(id=name,source=12,seat=0)]
            self.assertEqual(plan.choose(p.view,p.moves,[.9,.1]),expected)

    def test_censored_pairs_and_one_lucky_half(self):
        base = results("LL??LLLL")
        self.assertEqual(paired(results("LLWWLLL?"),base), (0,0))
        self.assertEqual(compare([base,results("WWWWLLLL")]),0)
        self.assertEqual(compare([base,results("WLLLWLLL")]),0)
        self.assertEqual(compare([base,results("WLWWWLLL")]),1)
        line = results("WWWWWWWW")
        line[0].cursor = Cursor(Route(2,1,"ally"),probe().point.view)
        self.assertEqual(compare([base,line]),0)

    def test_only_a_verified_branch_supplies_a_continuation(self):
        q = probe()
        p = q.point
        p.view.update(seat=0)
        p.view["me"]["startingDeck"] = {"ally":4}
        planner = Planner(None, generic=False)
        calls = []
        def simulate(point, choices, seeds, rival, cards, predict, routes=None):
            calls.append(len(choices)*len(seeds))
            if not routes:
                return [results("????") for i in choices]
            rows = [results("LLLLLLLL"),results("WLLLWLLL")]
            for route,row in zip(routes, rows, strict=True):
                for line in row:
                    line.cursor = Cursor(route,p.view)
                    line.cursor.done = True
            return rows
        with patch("learner.foresight.rival_deck", return_value=["rival"]), \
             patch.object(planner,"_catalog",return_value=catalog()), \
             patch.object(planner,"_simulate",side_effect=simulate):
            advice = planner.think(p,q.prior,None)
            self.assertEqual(int(advice.scores.argmax()),1)
            self.assertEqual(int(q.prior.argmax()),0)
            self.assertEqual(advice.report["extended"]["alternatives"][1]["gained"],2)
            prompt(p, ["ally","other"],"discardCost",[0,1])
            self.assertEqual(planner.think(p,np.array([.9,.1]),None).report["preferred"],1)
            prompt(p, ["ally"],"deploy",[-1,0])
            self.assertEqual(planner.think(p,np.array([.9,.1]),None).report["preferred"],1)
            self.assertEqual(calls,[12,16])

    def test_deploy_comparison_never_spends_a_slot_on_an_equivalent_copy(self):
        q = probe()
        prompt(q.point, ["ally","ally"], "deploy", [0,1,-1])
        rng = np.random.default_rng(21)
        self.assertEqual(_deploy_probes([q],0,rng),{})
        self.assertEqual(_deploy_probes([q],1,rng),{0:(0,2)})
        q.prior = np.array([.01,.01,.98])
        self.assertEqual(_deploy_probes([q],1,rng),{0:(2,0)})


if __name__ == "__main__":
    unittest.main()
