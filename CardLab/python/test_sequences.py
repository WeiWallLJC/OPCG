"""Exactly known games test causal attribution, including tied alternatives."""
import unittest
from unittest.mock import patch

import numpy as np

from learner.arena import Budget, Episode
from learner.coach import target
from learner.continuations import Probe, compare
from learner.search import Point
from learner.sequences import edges


def view(i, actions=2, hand="visible", seat=0):
    def side(card):
        return dict(leader=dict(id=card),board=[],life=1,handCount=1,activeDon=1)
    moves=[dict(kind="select",key=str(j),label=f"step {i} option {j}") for j in range(actions)]
    return dict(actor=seat,seat=seat,turn=4,revision=i,phase="effect",actions=moves,
                me=dict(**side("A"),hand=[hand]),other=side("B"),events=[],
                pending=[dict(step=i)])


def make(game,v,h,catalog):
    return Point(game,v,h,v["actions"],())


def probe(i,n=2):
    p=make("game",view(i,n),([],[]),{})
    probs=np.zeros(n)
    probs[0],probs[1]=.99,.01
    return Probe(p,probs,1,i,challenge=1)


class TestEngine:
    """Take option 1 at each step to win. Greedy rollout loses at the next step."""
    __test__=False
    def __init__(self,length,*,shared=False,third=False,different=False,tie=False):
        self.length=length
        self.shared,self.third,self.different,self.tie=shared,third,different,tie
        self.live={"game":length}
        self.seeds={}

    def batch(self,requests):
        results=[]
        for cmd in requests:
            op,game=cmd["op"],cmd["game"]
            i=self.live[game]
            item={}
            if op=="undo":
                self.live[game]-=cmd["count"]
            elif op=="sampledFork":
                assert cmd["revision"]==i and cmd["assumeDecks"]=="open"
                self.live[cmd["to"]]=i
                self.seeds.setdefault(i,set()).add(cmd["seed"])
            elif op=="fork":
                assert game!="game"
                self.live[cmd["to"]]=i
            elif op=="drop":
                del self.live[game]
            elif op=="act":
                self.live[game]+=1
                good=cmd["key"]=="1" or (i==0 and (self.shared or
                                                       self.third and cmd["key"]=="2"))
                if i+1==self.length or not good:
                    item=dict(revision=i+1,turn=4,actor=-1,winner=int(not good or self.tie))
                else:
                    item=view(i+1,hand="different" if self.different else "visible")
            else:
                raise AssertionError(op)
            results.append(item)
        return results


class VerifiedChains(unittest.TestCase):
    def exercise(self,length=2,**options):
        client=TestEngine(length,**options)
        probes=[probe(i,3 if i==0 and options.get("third") else 2) for i in range(length)]
        ep=Episode(301,0,final=dict(revision=length))
        ep.samples=[(p.point.position,p.prior,1.) for p in probes]
        def predict(positions):
            return [(np.array([.99,.01]),0.) for p in positions]
        with patch.object(Point,"make",side_effect=make):
            compare(client,{},predict,[ep],[probes],["game"],
                    Budget(matched=True,rate=1.,simulations=4,recheck_worlds=6))
        self.assertEqual(list(client.live),["game"])
        self.assertEqual(ep.counts["searched"],length)
        self.assertEqual(len(set(i for i,*_ in ep.preferences)),len(ep.preferences))
        return client,ep

    def test_correct_suffix_makes_both_earlier_choices_learnable(self):
        c,ep=self.exercise(3)
        self.assertEqual([p[0] for p in ep.preferences],[2,1,0])
        self.assertEqual(ep.counts["sequence_verified"],2)
        self.assertEqual(ep.counts["sequence_applied"],2)
        self.assertEqual(ep.examples[-1][-1]["sequence"]["depth"],3)
        self.assertEqual(len(set.union(*c.seeds.values())),3*(2+6))
        for i,a,b,d in ep.preferences:
            _,t,_=target(ep.samples[i],(a,b,d))
            self.assertEqual(t.argmax(),1)

    def test_both_openings_get_identical_continuation(self):
        _,ep=self.exercise(shared=True)
        self.assertEqual([p[0] for p in ep.preferences],[1])
        self.assertEqual(ep.counts["sequence_verified"],0)

    def test_third_action_can_also_get_the_same_help_and_veto(self):
        _,ep=self.exercise(third=True)
        self.assertEqual([p[0] for p in ep.preferences],[1])
        self.assertEqual(ep.counts["control_vetoes"],1)

    def test_new_hand_breaks_the_observed_suffix(self):
        _,ep=self.exercise(different=True)
        self.assertEqual([p[0] for p in ep.preferences],[1])
        self.assertEqual(ep.counts["sequence_verified"],0)

    def test_unverified_later_step_cannot_teach_an_opening(self):
        _,ep=self.exercise(tie=True)
        self.assertFalse(ep.preferences)
        self.assertEqual(ep.counts["sequence_conditioned"],0)

    def test_boundary_between_seats_and_turns(self):
        a,b=probe(0),probe(1)
        self.assertEqual(edges([a,b],set()),{0:1})
        self.assertEqual(edges([a,b],{1}),{})
        b.point.view["actor"]=1
        self.assertEqual(edges([a,b],set()),{})
        b.point.view.update(actor=0,turn=5)
        self.assertEqual(edges([a,b],set()),{})
