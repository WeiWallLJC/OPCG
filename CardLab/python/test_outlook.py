"""Regressions for visible resources, later plans and loss-only corrections."""
from types import SimpleNamespace as NS
from copy import deepcopy
import unittest
from unittest.mock import patch
import numpy as np
import torch

from learner.counter_options import Payment
from learner.model import Network
from learner.prospects import (AfterRefresh, Timeline, margin, propose, recovery_pair, life_question,
                               review, subjects, verify)
from learner.resources import ResourceValue, FIELDS, vector
from learner.summary import recovery_notes
from test_counter_options import position


def main_view():
    side = dict(leader=dict(uid=1,id="L",power=5000),board=[],life=3,
                handCount=2,deckCount=40,totalDon=3,activeDon=3)
    return dict(seat=1,actor=1,turnOwner=1,phase="main",turn=3,
                me=dict(side,hand=["A","B"],handCosts=[7,3],handCounters=[1000,2000]),
                other=deepcopy(side))


def cards():
    return {"L":dict(kind="leader",abilities=[dict(when="main",plan=dict(steps=[
                dict(op="discardCost",pay=5),dict(op="deploy",where=dict(kind="character"))]))]),
            "A":dict(kind="character",power=7000,cost=7),
            "B":dict(kind="character",power=2000,cost=3)}


def trace(x,y=None):
    return NS(opened=[4],marks={(1,False):np.array([x,x if y is None else y])})


def arm(strength,count=8):
    return [NS(timeline=trace(strength),lost=1,won=0) for _ in range(count)]


class Outlook(unittest.TestCase):
    def test_retest_saved_deployment_before_spending_don(self):
        from learner.foresight import Advice, Planner
        from learner.turnpaths import Route,Cursor
        from test_turnpaths import probe,results
        q=probe()
        v=q.point.view
        for deals,expected in [("WLLLWLLL",1),("LLLLLLLL",0)]:
            planner=Planner(None)
            batches=[]
            def simulate(point,choices,seeds,rival,catalog,predict,routes):
                batches.append(seeds)
                rows=[results("LLLLLLLL"),results("WLLLLLLL" if len(batches)==1 else deals)]
                for route,row in zip(routes,rows,strict=True):
                    for line in row:
                        line.cursor=Cursor(route,v)
                        line.cursor.done=True
                        line.steps=1
                return rows
            prior=np.array([.9,.1])
            advice=Advice(prior,dict(revisited="ally",steps=0,branches=0))
            with patch.object(planner,"_simulate",side_effect=simulate):
                planner._deep(q.point,prior,advice,0,[Route(1,1,"ally")],[],{},None)
            self.assertEqual(advice.scores.argmax(),expected)
            self.assertFalse(set(batches[0]) & set(batches[1]))
            self.assertEqual(advice.report["branches"],32)

    def test_review_cannot_undo_correct_verified_choice(self):
        from learner import coach
        from learner.model import infer
        from test_network import example
        with torch.random.fork_rng(devices=[]):
            torch.manual_seed(99)
            net=Network(width=16,layers=1)
            opt=torch.optim.AdamW(net.parameters())
            pos=example(4,3)
            p=infer(net,[pos])[0][0]
            a,b=map(int,p.argsort()[::-1][:2])
            sample=(pos,p,-1.)
            result=coach.review_policy(net,opt,[(sample,(a,b,-1.))],[],np.random.default_rng(4),
                                       protect=[(sample,(a,b,1.))],relative=True)
            self.assertEqual(result["kept"],0)
            np.testing.assert_array_equal(infer(net,[pos])[0][0],p)

    def test_life_probe_checks_both_directions_and_excludes_lethal(self):
        v=dict(position(0,1000,2000),actor=1,turn=4)
        v["me"]["life"]=2
        v["battle"]["attacker"]=1
        probe=NS(point=NS(view=v,moves=v["actions"]),prior=np.array([.9,.07,.03]))
        rng=np.random.default_rng(0)
        self.assertEqual(life_question([probe],set(),1,rng),(0,(0,1)))
        probe.prior=np.array([.1,.2,.7])
        self.assertEqual(life_question([probe],set(),1,rng),(0,(2,0)))
        self.assertIsNone(life_question([probe,probe],{0},1,rng))
        self.assertIsNone(life_question([probe],set(),0,rng))
        v["me"]["life"]=0
        self.assertIsNone(life_question([probe],set(),1,rng))

    def test_only_actor_information_at_main_boundaries(self):
        v,c=main_view(),cards()
        old=vector(v,c)
        self.assertEqual(len(old),len(FIELDS))
        v["other"].update(hand=["B","B"],handCounters=[0,0],lifeCards=["secret"])
        np.testing.assert_array_equal(vector(v,c),old)
        self.assertEqual(old[FIELDS.index("funded_targets")],0)
        self.assertEqual(vector(v,c,passing=True)[FIELDS.index("funded_targets")],2)
        v["me"].update(hand=["A"],handCounters=[1000],handCosts=[7],handCount=1)
        self.assertEqual(vector(v,c,passing=True)[FIELDS.index("funded_targets")],0)
        for change in [dict(seat=0),dict(turnOwner=0),dict(audience="judge")]:
            with self.assertRaises(ValueError):
                vector(dict(v,**change),c)

    def test_full_games_split_checkpoint_and_old_policy(self):
        old=Network()
        model=Network()
        h=model.enable_outlook()
        self.assertFalse(h.ready)
        games=[]
        for seed in range(60):
            who=seed%2
            rows=[(s,np.full(len(FIELDS),1. if s==who else -1.)) for s in (0,1)]
            games.append(NS(seed=seed,final=dict(winner=who),milestones=rows*(seed%4+1)))
        h.learn(games)
        self.assertTrue(h.ready)
        self.assertAlmostEqual(h.gram[:,0,0].sum().item(),len(games))
        self.assertTrue((h.estimate(games[0].milestones[0][1])>0).all())
        restored=Network()
        restored.load_state_dict(model.state_dict())
        self.assertTrue(torch.equal(restored.outlook.coef,h.coef))
        restored.load_state_dict(old.state_dict())
        self.assertIsNone(restored.outlook)
        with self.assertRaises(ValueError):
            h.learn([NS(seed=1,final=dict(winner=-1),milestones=rows)])

    def test_timeline_no_survival_bonus_or_hidden_observations(self):
        t=Timeline(1,2,0,ResourceValue(),cards())
        v=main_view()
        t.note(dict(v,actor=0,seat=0),dict(kind="end"))
        self.assertFalse(t.marks)
        for turn in [3,5,7]:
            t.note(dict(v,turn=turn),dict(kind="end"))
        self.assertEqual(t.opened,[3,5])
        self.assertEqual(len(t.marks),4)
        self.assertEqual(margin(t,trace(0)),0)
        self.assertEqual(margin(trace(.8,-.4),trace(0)),0)
        self.assertEqual(margin(None,t),0)

    def test_defeat_requires_repeated_losses_and_independent_support(self):
        a,b=trace(.6),trace(-.4)
        screen=[(0,7)]*4
        fresh=[(0,8)]*12
        result=recovery_pair([a,b]*2,[a,b]*6,screen,fresh,1)
        self.assertTrue(result["confirmed"])
        self.assertLess(recovery_pair([b,a]*2,[b,a]*6,screen,fresh,1)["margin"],0)
        self.assertFalse(recovery_pair([a,b]*2,[b,a]*6,screen,fresh,1)["confirmed"])
        self.assertIsNone(recovery_pair([a,b]*2,[a,b]*6,screen,[(1,7)]+fresh[1:],1))
        self.assertIsNone(recovery_pair([a,b]*2,[a,b]*6,screen,fresh,0))
        self.assertFalse(verify(1,[.9,0.,0.,0.])["confirmed"])
        self.assertEqual(propose([.2,-.1]),0)
        self.assertEqual(propose([0.,.3]),0)
        self.assertIn("败局","".join(recovery_notes(dict(defeat_examined=2))))

    def test_live_protects_wins_and_excludes_lucky_deals(self):
        a,b=arm(-.2),arm(.3)
        self.assertEqual(review([a,b],[True,True])["selected"],1)
        self.assertFalse(review([a,b],[True,False])["selected"])
        b[-1].won=1
        b[-1].lost=0
        result=review([a,b],[True,True])
        self.assertEqual(result["comparison"]["votes"],[5,0])
        self.assertEqual(result["comparison"]["winsExcluded"],1)
        self.assertEqual(review([a,b],[True,True],terminal=1)["basis"],"terminal")
        a[0].lost=0
        self.assertFalse(review([a,b],[True,True])["selected"])
        a[0].won=1
        self.assertFalse(review([a,b],[True,True])["selected"])

    def test_future_checks_real_card_and_real_legal_action(self):
        v,c=main_view(),cards()
        q=NS(view=v,moves=[dict(kind="counter",hand=0),dict(kind="resolve")])
        self.assertEqual(subjects(q,[0,1],c),[(1,"A")])
        v["me"]["search"]=["A"]
        q.moves=[dict(kind="search",amount=0),dict(kind="search",amount=1)]
        self.assertEqual(subjects(q,[0,1],c),[(1,"A")])
        q.moves=[dict(kind="end"),dict(kind="play",hand=0,cost=7)]
        plan=AfterRefresh(1,3,"A")
        self.assertIsNone(plan.choose(q,[.8,.2],c))
        v.update(turn=7)
        v["me"].update(activeDon=7,totalDon=7)
        self.assertEqual(plan.choose(q,[.8,.2],c),1)
        self.assertTrue(plan.used)
        v["me"]["hand"]=["B"]
        self.assertIsNone(AfterRefresh(1,3,"A").choose(q,[.8,.2],c))

    def test_payment_rechecks_battle_and_card_slots(self):
        def p(gap,n):
            v=dict(position(gap,*([2000]*n)),seat=1,actor=1,turn=4)
            v["battle"].update(attacker=5,defensePower=10000-gap,attackPower=10000)
            return NS(view=v,moves=v["actions"])
        root=p(5000,4)
        self.assertIsNone(Payment.start(root,0,root.view["cards"]))
        route=Payment.start(root,1,root.view["cards"])
        for gap,n in [(3000,3),(1000,2),(-1000,1)]:
            q=p(gap,n)
            action=route.choose(q.view,q.moves,[1]+[0]*n)
            self.assertEqual(action,0 if gap<0 else 1)
        self.assertTrue(route.done and route.valid)
        route=Payment.start(root,1,root.view["cards"])
        q=p(3000,3)
        q.view["battle"]["target"]=99
        self.assertIsNone(route.choose(q.view,q.moves,[1,0,0,0]))
        self.assertFalse(route.valid)
        q=p(5000,2)
        self.assertIsNone(Payment.start(q,1,q.view["cards"]))
        root.moves.append(dict(kind="counterEvent"))
        self.assertIsNone(Payment.start(root,1,root.view["cards"]))
