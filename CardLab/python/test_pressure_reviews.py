"""Exercise targeted review with synthetic legal cards and invisible hand forks."""

import unittest
from unittest.mock import patch
import numpy as np
from cardlab import Client
from learner.arena import Episode,Budget
from learner.continuations import Probe,compare,assess,_record,_retest,prepare_reviews,recheck_pair
from learner.prospects import combat_question,PressureTest
from learner.pressure import lethal_attacks
from learner.selection import Selector
from learner.features import _tag,_card_id
from learner.search import Point,advance_history

def stage(client):
    def leader(name,power):
        return dict(kind="leader",id=name,life=1,power=power,colors=["Red"])
    def card(name,cost,power,counter):
        return dict(kind="character",id=name,power=power,cost=cost,counter=counter,
                    colors=["Red"],copyLimit=50)
    setup = dict(cards=[leader("A",10000),leader("B",5000),card("STRIKE",1,10000,0),
                        card("DEFEND",10,1000,1000)],
                 decks=[dict(leader="A",cards=["STRIKE"]*50),dict(leader="B",cards=["DEFEND"]*50)])
    client.new("race",29,0,setup=setup)
    catalog = {c["id"]:c for c in client.replay("race")["setup"]["cards"]}
    history = ([],[])
    view = client.request("decision",game="race",compact=True)
    for kind in ("keep","keep","play","end","end","attack","pass","resolve","take","end","end"):
        p = Point.make("race",view,history,catalog)
        index = next(i for i,m in enumerate(p.moves) if m["kind"]==kind)
        history = advance_history(history,view)
        view = client.batch([p.step(index)])[0]
    return Point.make("race",view,history,catalog),catalog

def scripted(rows):
    """A would pass. B guards when possible and attacks on its own turn."""
    results = []
    for pos in rows:
        kinds = pos[2][:,0]
        guard = np.flatnonzero(kinds==_tag("action","counter"))
        hold = np.flatnonzero(kinds==_tag("action","end"))
        i = 0
        if guard.size and pos[3][guard[0],34]>=0:
            i = guard[0]
        elif hold.size:
            i = hold[0]
            if pos[0][0,1]==_card_id('B'):
                for kind in ('attach','attack'):
                    options = np.flatnonzero(kinds==_tag('action',kind))
                    if options.size:
                        i = options[0]
                        break
        probs = np.zeros(len(kinds))
        probs[i]=1.
        results.append((probs,0.))
    return results

def query(moves, top=0, i=0):
    def side(uid):
        return dict(life=0,leader=dict(uid=uid,id=str(uid),power=5000),
                    activeDon=0,handCount=3,board=[])
    view = dict(phase="main",turn=8,actor=0,revision=i,turnOwner=0,me=side(1),other=side(2))
    choices = [dict(m,key=str(k),label=m["kind"]) for k,m in enumerate(moves)]
    point = Point("race",view,([],[]),choices,())
    return Probe(point,np.eye(len(moves))[top],top,i)


END = dict(kind="end")
LOW = dict(kind="attack",source=1,target=2,amount=4000)
HIT = dict(LOW,amount=5000)
BIG = dict(HIT,source=3,amount=10000)
UNIT = dict(BIG,target=4)
WIN, LATE, LOSE = (0,14,8), (0,22,10), (1,18,9)


class EndAgainstAttack(unittest.TestCase):
    def test_priority_and_one_slot(self):
        probes = [query([END,HIT,BIG],2), query([END,UNIT,LOW,HIT],i=1),
                  query([END,LOW,UNIT,HIT,BIG],i=2)]
        rng = np.random.default_rng(3)
        self.assertEqual(combat_question(probes,set(),rng),(2,(0,4)))
        self.assertEqual(combat_question(probes,{2},rng),(1,(0,3)))
        self.assertEqual(combat_question(probes,{1,2},rng),(0,(2,0)))
        self.assertIsNone(combat_question(probes,{1,2},rng,missed_only=True))
        ep = Episode(19,0)
        budget = Budget(matched=True,rate=.01,simulations=4,recheck_worlds=6)
        with patch("learner.continuations._main_probes",return_value=({0:(2,1)},set())):
            chunks,_,_ = prepare_reviews({},None,[ep],[probes],budget)
        (chunk,) = chunks
        self.assertEqual(len(chunk),1)
        self.assertIs(chunk[0][1],probes[2])
        self.assertTrue(chunk[0][1].pressure)
        self.assertEqual(ep.counts["missed_attack_questions"],1)

    def test_no_intervention_on_other_actor_turn_response_or_unreachable_attack(self):
        for overrides in (dict(actor=1),dict(turn=10),dict(phase="counter"),
                          dict(other=dict(life=1,leader=dict(uid=2,power=5000)))):
            q = query([END,LOW,BIG])
            q.point.view.update(overrides)
            self.assertEqual(PressureTest(0,8).choose(q.point,q.prior,Selector()),0)
        q = query([END,LOW,UNIT])
        self.assertEqual(PressureTest(0,8).choose(q.point,q.prior,Selector()),0)

    def test_register_all_now_before_fresh_deals(self):
        screen = [LATE,WIN,LOSE,WIN]
        fresh = [LATE,WIN]*4+[LOSE,WIN]*2
        self.assertEqual(assess(screen,fresh,0,8)["status"],"too_few")
        result = assess(screen,fresh,0,8,pressure=True)
        self.assertEqual(result["signal"],"immediate")
        self.assertEqual(result["votes"],[0,6])
        self.assertEqual(result["advantage"],-.125)
        for worse in (LOSE,LATE):
            result = assess(screen,[*fresh[:-1],worse],0,8,pressure=True)
            self.assertFalse(result["accepted"])
        self.assertFalse(assess(screen,[],0,8,pressure=True)["accepted"])

    def test_an_unnecessary_follow_up_cannot_teach_a_bad_first_pass(self):
        for unassisted,should_pass in ((WIN,False),(LOSE,True)):
            q = query([HIT,END])
            q.pressure = True
            def mock_run(client,jobs,catalog,predict,cursors,*,hits=None,**kwargs):
                results = []
                for _,probe,pair,seeds in jobs:
                    if probe.pressure:
                        results.extend([LOSE,WIN]*len(seeds))
                        if hits is not None:
                            hits.extend([(True,False,True),(False,False,False)]*len(seeds))
                    else:
                        self.assertEqual(pair,(0,))
                        results.extend([unassisted]*len(seeds))
                return results
            with patch("learner.continuations._run",side_effect=mock_run):
                (_,_,result), = _retest(None,[(None,q,(0,1),[7,8])],{},None,{},6,64)
            self.assertEqual(result["accepted"],should_pass)
            self.assertEqual(result["pressure"]["unassisted"]["worlds"],6)
            self.assertEqual(result["branches"],22)

    def test_inconclusive_pressure_cannot_be_revived_from_planner_estimates(self):
        q = query([END,BIG])
        q.pressure = True
        ep = Episode(42,0)
        ep.estimates = [(0,0,1,.4,"plan"),(1,0,1,.5,"plan")]
        ep.revoked_estimates = set()
        screen = [LOSE,LOSE]*2
        check = assess(screen,[],0,8,pressure=True)
        check["pressure"] = dict(arm=1,worlds=0,continued=0,changed=0)
        _record(ep,q,(0,1),screen,check)
        self.assertEqual(ep.estimates,[(1,0,1,.5,"plan")])
        self.assertEqual(ep.revoked_estimates,{0})
        self.assertFalse(ep.preferences)

    def test_two_independent_orders_beat_passing_after_a_real_defense(self):
        with Client() as client:
            p,catalog = stage(client)
            before = client.replay("race")
            self.assertEqual(p.view["other"]["life"],0)
            first,other = lethal_attacks(p)
            for initial in (0,first):
                prior = np.eye(len(p.moves))[initial]
                ep = Episode(29,0,final=p.view)
                q = Probe(p,prior,initial,0)
                compare(client,catalog,scripted,[ep],[[q]],["race"],
                        Budget(matched=True,rate=1.,simulations=4,recheck_worlds=6))
                result = ep.examples[0][-1]
                arm = int(initial==0)
                self.assertEqual(result["pressure"],dict(arm=arm,worlds=6,continued=6,changed=6))
                self.assertEqual(result["recheck_immediate"][arm],6)
                self.assertEqual(result["control"]["status"],"both_attack_orders_win")
                self.assertEqual(result["control"]["reordered"],6)
                self.assertEqual(ep.preferences,[(0,initial,first if initial==0 else 0,
                                                  -1. if initial==0 else 1.)])
                self.assertEqual(ep.counts["pressure_corrected"],arm)
                self.assertIn("接续进攻",result["tested"][arm])
                self.assertEqual(client.replay("race"),before)
            repair = recheck_pair(client,p,catalog,scripted,(0,other),seed=111)
            self.assertEqual(repair["advantage"],-1.)
            self.assertEqual(repair["pressure"]["changed"],6)
            self.assertEqual(client.replay("race"),before)
