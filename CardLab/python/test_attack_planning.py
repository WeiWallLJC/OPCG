"""Regression checks for the player-facing planner and replay targets."""
from types import SimpleNamespace as NS
import unittest
from unittest.mock import patch

import numpy as np

from learner.coach import target
from learner.foresight import Planner, Advice, _Line
from learner.pressure import include_attack, lethal_attacks
from learner.selection import copy_groups, preferred
from learner.summary import _foresight
from learner.turnpaths import Route


def point():
    moves = [dict(kind=k,key=str(i),label=k) for i,k in enumerate(
        ("end","activate","play","attach","attack","attack","attack"))]
    for m,uid,power in zip(moves[4:],(2,2,5),(10000,10000,12000)):
        m.update(target=uid,amount=power)
    v = dict(phase="main",actor=0,seat=0,turn=8,turnOwner=0,
             me=dict(startingDeck={"unit":4},hand=["unit","other","discard"]),
             other=dict(life=0,leader=dict(uid=2,power=5000)))
    return NS(view=v,moves=moves,position=(),history=([],[]),information_key=lambda:(0,b"test"))


def outcome(pattern):
    return [_Line("",(),won=int(x=="W"),lost=int(x=="L"),result=0,
                  cursor=NS(done=True,valid=True)) for x in pattern]


class AttackPlanning(unittest.TestCase):
    prior = np.array([.65,.15,.10,.08,.01,.005,.005])

    def test_attack_not_crowded_out_by_low_prior(self):
        p = point()
        self.assertEqual(lethal_attacks(p),[4,5])
        order = list(range(len(p.moves)))
        self.assertEqual(include_attack(p,self.prior,order,4),[0,1,2,4])
        self.assertEqual(sorted(order),list(range(len(p.moves))))
        p.view["other"]["life"] = 1
        self.assertEqual(lethal_attacks(p),[])
        p.view["other"].update(life=0,leader=dict(uid=2,power=11000))
        self.assertEqual(lethal_attacks(p),[])

    def test_each_line_must_win_on_its_own_across_deals(self):
        pl = Planner(None)
        p = point()
        for left,mid,right,choice in (("????","WW??","??WW",None),
                                      ("WWWW","WWWW","LLLL",None),
                                      ("????","WLWW","WWWW",5)):
            checked=[]
            def run(pt,choices,seeds,*args,finish,defend=False):
                self.assertTrue(finish)
                if defend:
                    self.assertEqual(choices,[choice])
                    self.assertEqual(checked,seeds)
                    return [outcome("W"*len(seeds))]
                self.assertEqual(choices,[0,4,5])
                checked.extend(seeds)
                return [outcome(s*2) for s in (left,mid,right)]
            with patch.object(pl,"_simulate",side_effect=run):
                result = pl._finish_check(p,self.prior,[],{"c":{}},None,127,root=True)
                self.assertEqual(result["selected"],choice)
                if choice is not None:
                    self.assertEqual(result["defenseWins"],{choice:len(checked)})

    def test_deals_split_by_table_capacity_and_count_only_own_turn(self):
        pl = Planner(None)
        seen = []
        def run(p,choices,seeds,*args,finish):
            self.assertEqual(choices,[0,4])
            self.assertLessEqual(len(choices)*len(seeds),4)
            seen.extend(seeds)
            rows = [outcome("??"),outcome("WW")]
            rows[1][1].turns = 1
            return rows
        with patch.object(pl,"_simulate",side_effect=run):
            check = pl._finish_check(point(),self.prior,[],{},None,4)
        self.assertEqual(len(set(seen)),4)
        self.assertIsNone(check["selected"])

    def test_finish_report_has_no_fabricated_terminal_record(self):
        pl = Planner(None)
        p = point()
        with patch("learner.foresight.rival_deck",return_value=["c"]), \
                patch.object(pl,"_catalog",return_value={"c":{}}), \
                patch.object(pl,"_simulate",side_effect=[
                    [outcome("?"*8),outcome("W"*8),outcome("L"*8)],
                    [outcome("W"*8)]]) as run:
            advice = pl.think(p,self.prior,None)
        self.assertEqual(run.call_count,2)
        self.assertTrue(run.call_args.kwargs["defend"])
        self.assertEqual(advice.challenger,4)
        sample = dict(advice.report,life=[2,0],turn=8,leader="a",vs="b")
        text = "".join(_foresight(dict(counts=dict(plan_games=1),games=1,plan_examples=[sample])))
        self.assertIn("连续进攻",text)
        self.assertNotIn("8 负",text)

    def test_equivalent_deploy_slots_share_votes_but_not_targets_or_declines(self):
        for kind in ("deploy","deployPermanent"):
            moves = [dict(kind=kind,source=8,hand=h,target=t,key=str(i)) for i,(h,t) in
                     enumerate(((-1,0),(0,0),(1,0),(2,0),(0,3)))]
            groups = copy_groups(dict(me=dict(hand=["a","a","b"]),actions=moves))
            self.assertEqual(groups,((1,2),))
            self.assertEqual(preferred([.07,.26,.25,.31,.11],NS(copy_groups=groups)),1)

    def test_confirmed_upset_changes_the_order_only_within_the_tested_pair(self):
        prior = np.array([.94,.01,.05],np.float32)
        _,p,_ = target(((),prior,1.),(0,1,-.125))
        self.assertGreater(p[1],p[0])
        self.assertEqual(p[2],prior[2])
        self.assertAlmostEqual(float(p.sum()),1.)
        np.testing.assert_allclose(prior,[.94,.01,.05])

    def test_new_payment_requires_confirmation_on_fresh_deals(self):
        for result,ok in (("LLLLLLLL",False),("WLLLWLLL",True)):
            pl = Planner(None)
            advice = Advice(self.prior.copy(),dict(steps=0,branches=0))
            p = point()
            option = Route(1,9,"unit",follow="other",payment="discard")
            trials = [[outcome("LLLLLLLL"),outcome(s)] for s in ("WWLLLLLL",result)]
            with patch.object(pl,"_simulate",side_effect=trials) as run:
                pl._deep(p,self.prior,advice,0,[option],[],{},None)
            a,b = run.call_args_list
            self.assertTrue(set(a.args[2]).isdisjoint(b.args[2]))
            self.assertEqual(advice.report["deploymentCheck"]["confirmed"],ok)
            self.assertEqual(pl._cursor is not None,ok)
            if ok:
                self.assertEqual(pl._cursor.route,option)
