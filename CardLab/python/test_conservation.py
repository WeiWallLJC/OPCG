"""Use visible rules and matched lines to break resource ties."""
import unittest

import numpy as np

from learner.consequences import Position, derive
from learner.conservation import conserve
from learner.foresight import Advice
from learner.search import Point
from learner.selection import preferred


def scene(*,phase="main", first="attack", second="end", more=(),timing=None,
          power=4000, gap=0, empty=False):
    def side(uid):
        return dict(leader=dict(uid=uid,id=f"L{uid}",power=5000),
                    board=[dict(uid=uid+2,id=f"C{uid}",power=power if uid==1 else 3000,
                                rested=uid==2 or first=="attach")],
                    activeDon=0,handCount=1,life=1)
    me,other = side(1),side(2)
    me.update(hand=["hand"],handCounters=[1000])
    cards = {c:{} for c in ("L1","L2","C1","C2")}
    cards["hand"] = dict(kind="character",counter=1000)
    if timing:
        cards["C1"]["abilities"] = [dict(when=timing)]
    moves = [dict(key="a",kind=first,source=3,target=2,amount=power),dict(key="b",kind=second),*more]
    if first=="counter":
        moves[0].update(amount=1000,hand=0,target=1)
    elif first=="activate":
        moves[0].update(cost=1)
    view = dict(phase=phase,me=me,other=other,cards=cards,actions=moves,
                battle=dict(attackPower=5000+gap,defensePower=5000,target=1),
                choiceFacts={"a":dict(emptyTargets=True)} if empty else {})
    return Point("game",view,([],[]),moves,Position((),derive(view)))


def tied(point):
    rows = [dict(index=i,wins=0,losses=4,unfinished=0) for i in reversed(range(len(point.moves)))]
    scores = np.full(len(rows),.1)
    scores[0] += 1-scores.sum()
    return Advice(scores,dict(status="compared",original=0,preferred=0,alternatives=rows))


class Conservation(unittest.TestCase):
    def check(self,point,expected,advice=None):
        before = advice or tied(point)
        new = conserve(point,before,point.view["cards"])
        self.assertEqual(preferred(new.scores,point.position),expected)
        self.assertEqual(new.report["preferred"],expected)
        self.assertEqual(before.report["preferred"],0)
        if expected:
            self.assertEqual(new.challenger,expected)
        else:
            self.assertIs(new,before)
        return new

    def test_all_routes_lost_ties_conserve_ready_characters(self):
        extra = dict(kind="attack",key="c",source=3,target=2,amount=2000)
        p = scene(more=(extra,))
        a = tied(p)
        a.report["tree"] = dict(terminal=dict(results=[
            dict(row=i,wins=0,losses=8,unfinished=0,executed=True) for i in (2,0,1)]))
        after = self.check(p,1,a)
        self.assertEqual(after.report["conservation"]["worlds"],8)
        # Row 2 refers to move 0 in this reordered report.
        a.report["tree"]["terminal"]["results"][0].update(wins=1,losses=7)
        self.check(p,0,a)
        a.report["tree"]["terminal"]["results"][2].update(wins=1,losses=7,lost=1,gained=1)
        self.check(p,0,a)

    def test_sources_with_attack_effects_and_unknown_benefits_keep_their_choice(self):
        for timing in ("attack","rested","afterCharacterBattle","enemyEvent"):
            self.check(scene(timing=timing),0)
        self.check(scene(power=5000),0)
        self.check(scene(more=(dict(kind="play",key="p",hand=0),)),0)
        p = scene()
        a = tied(p)
        a.report["alternatives"][0].update(unfinished=1,losses=3)
        self.check(p,0,a)
        a = tied(p)
        a.report["combination"] = dict(selected=True)
        self.check(p,0,a)
        self.assertIs(conserve(p,a,{}),a)

    def test_same_attacker_can_target_a_reachable_character(self):
        p = scene(more=(dict(kind="attack",key="c",source=3,target=4,amount=4000),))
        self.check(p,2)
        a = tied(p)
        a.report["alternatives"][1].update(wins=2,losses=2)
        self.check(p,1,a)

    def test_only_confirmed_blank_costs_and_unused_attachments(self):
        self.check(scene(first="activate",empty=True),1)
        self.check(scene(first="activate"),0)
        self.check(scene(first="attach"),1)
        self.check(scene(first="attach",timing="donGiven"),0)

    def test_only_equivalent_ordinary_defenses(self):
        for gap,expected in ((-1000,1),(0,0),(1000,1)):
            self.check(scene(phase="counter",first="counter",second="resolve",gap=gap),expected)
        self.check(scene(phase="block",first="block",second="pass",gap=-1000),1)
        self.check(scene(phase="block",first="block",second="pass",gap=-1000,timing="blocked"),0)
        self.check(scene(phase="block",first="block",second="pass",gap=-1000,timing="knockedOut"),0)
        self.check(scene(phase="block",first="block",second="pass",gap=0),0)
