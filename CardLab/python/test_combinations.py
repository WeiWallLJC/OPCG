"""Test effect order with synthetic cards, public targets and seat changes."""
from copy import deepcopy
from types import SimpleNamespace as Row
import unittest

import numpy as np

from learner.combinations import _basis,proposals,challenge
from learner.foresight import Advice,Planner


def ability(when,op,**fields):
    return dict(when=when,plan=dict(steps=[dict(op=op,**fields)]))


def scene():
    catalog = {
        "attacker":dict(abilities=[ability("attack","silence",aim="enemyUnit")]),
        "source":dict(abilities=[ability("main","deploy",where={"kind":"character"})]),
        "ally":dict(kind="character",cost=3,abilities=[ability("played","bounce",aim="enemyUnit")]),
        "guard":dict(modifiers=dict(rivalRemovalImmune=True)),
    }
    me = dict(leader=dict(uid=20,id="source"),board=[dict(uid=21,id="attacker")],
              hand=["ally"],activeDon=5)
    other = dict(leader=dict(uid=10),board=[dict(uid=11,id="guard",power=8000,cost=6)])
    v = dict(actor=0,seat=0,turn=7,phase="main",me=me,other=other)
    moves = [dict(kind="activate",key="play",source=20),dict(kind="attack",key="hit",source=21,target=10)]
    return Row(view=v,moves=moves,position=(),information_key=lambda:(0,b"alternate")),catalog


def outcome(power,*,hand=4,won=0,lost=1,removed=True):
    boundary = ((2,hand,1,((21,5000,True),)),(3,4,6,((19,power,False),)))
    return Row(boundary=boundary,cursor=Row(valid=True,done=True,removed=removed),won=won,
               lost=lost,steps=10)


class CombinationTest(unittest.TestCase):
    def setUp(self):
        self.point,self.cards = scene()
        self.v = self.point.view
        self.combo, = proposals(self.point,self.cards)

    def start(self):
        cur = self.combo.cursor()
        self.v.update(phase="effect")
        self.assertEqual(cur.choose(self.v,[dict(kind="select",source=21,target=11)],[1.]),0)
        # Never consult a defender's private observations.
        self.assertIsNone(cur.choose(dict(actor=1,turn=7),[{}],[1.]))
        self.assertFalse(cur.done)
        self.v.update(phase="main")
        return cur

    def test_checks_identity_and_actual_departure(self):
        for removed in (True,False):
            cur = self.start()
            self.v["other"]["board"][0]["silenced"] = True
            self.assertEqual(cur.choose(self.v,self.point.moves,[.1,.9]),0)
            self.v.update(phase="effect")
            self.assertEqual(cur.choose(self.v,[dict(kind="deploy",source=20,hand=0)],[1.]),0)
            self.v["pending"] = [dict(id="ally",seat=0,source=34)]
            choices = [dict(kind="select",source=34,target=i) for i in (12,11)]
            self.assertEqual(cur.choose(self.v,choices,[.99,.01]),1)
            self.assertTrue(cur.done)
            after = deepcopy(self.v)
            if removed:
                after["other"]["board"].clear()
            cur.observe(after)
            self.assertEqual(cur.valid,removed)
            self.assertEqual(cur.removed,removed)

    def test_interruptions_do_not_continue_spending(self):
        for change in ("protection","target","turn","action"):
            self.setUp()
            cur = self.start()
            unit = self.v["other"]["board"][0]
            unit["silenced"] = change!="protection"
            if change=="target":
                unit["uid"] += 1
            if change=="turn":
                self.v["turn"] += 2
            if change=="action":
                self.point.moves[0]["source"] += 1
            self.assertIsNone(cur.choose(self.v,self.point.moves,[.1,.9]))
            self.assertFalse(cur.valid)

    def test_unrelated_card_text_cannot_generate_a_route(self):
        for key in self.cards:
            self.assertFalse(list(proposals(self.point,{k:v for k,v in self.cards.items() if k!=key})))
        self.v["other"]["board"][0]["silenced"] = True
        self.assertFalse(list(proposals(self.point,self.cards)))

    def test_no_resource_tiebreak_on_unfinished_loss_of_material_or_wins(self):
        old = [outcome(9000)]*4
        self.assertEqual(_basis(old,[outcome(6000)]*4),"board")
        for bad in (outcome(6000,lost=0),outcome(6000,hand=3),outcome(6000,removed=False),
                    outcome(9000)):
            self.assertIsNone(_basis(old,[outcome(6000)]*3+[bad]))
        self.assertIsNone(_basis([outcome(9000,won=1,lost=0)]*4,[outcome(6000)]*4))
        self.assertEqual(_basis(old,[outcome(9000,won=1,lost=0)]*4),"wins")

    def test_disjoint_confirmation_required_before_live_switch(self):
        for passes in (True,False):
            pl = Planner(None)
            seen = set()
            def run(point,choices,seeds,*args,**kw):
                self.assertTrue(seen.isdisjoint(seeds))
                better = not seen or passes
                seen.update(seeds)
                return [[outcome(p)]*len(seeds) for p in (9000,6000 if better else 9000)]
            pl._simulate = run
            advice = Advice(np.array([.96,.04]),dict(status="compared",original=0,steps=0,branches=0))
            challenge(pl,self.point,advice,[],self.cards,None)
            self.assertEqual(advice.scores.argmax(),int(passes))
            self.assertEqual(bool(pl._cursor),passes)
            self.assertEqual(len(seen),pl.horizon.worlds*4)
