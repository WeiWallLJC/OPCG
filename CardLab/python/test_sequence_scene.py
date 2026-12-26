"""Controlled legal plays, with deliberately weak responses and no trained model."""
import unittest

from cardlab import Client
from learner.search import Point,advance_history
from learner.continuations import Probe,compare
from learner.arena import Episode,Budget
from learner.features import _tag, _card_id
import numpy as np
def stage(c):
    def leader(k,power):
        return dict(kind="leader",id=k,life=1,power=power,colors=["Red"])
    dummy=dict(kind="character",id="UNIT",power=1000,cost=10,colors=["Red"],copyLimit=50)
    setup=dict(cards=[leader("SMALL",4000),leader("BIG",5000),dummy],
               decks=[dict(leader=x,cards=["UNIT"]*50) for x in ("SMALL","BIG")])
    c.new("two",4,0,setup=setup)
    cards={card["id"]:card for card in c.replay("two")["setup"]["cards"]}
    history=([],[])
    p=Point.make("two",c.request("decision",game="two",compact=True),history,cards)
    def move(kind):
        nonlocal history,p
        i=next(i for i,m in enumerate(p.moves) if m["kind"]==kind)
        history=advance_history(history,p.view)
        v=c.batch([p.step(i)])[0]
        p=Point.make("two",v,history,cards)
    for kind in ["keep","keep","end","end","attach","attack","pass","resolve","take","end","attack","pass","resolve","take","end"]:
        move(kind)
    roots=[]
    for k in ("attach","attack"):
        roots.append(p)
        move(k)
    return roots,p.view,cards

def scripted(positions):
    # Contrived policy for the test only. At 4000 or 5000 the smaller
    # leader simply passes. Its opponent always attacks if able.
    out=[]
    for pos in positions:
        choices=pos[2][:,0]
        attack=np.flatnonzero(choices==_tag("action","attack"))
        i=int(attack[0]) if attack.size and pos[0][0,1]==_card_id("BIG") else 0
        prior=np.zeros(len(choices))
        prior[i]=1.
        out.append((prior,0.))
    return out

def evaluate(c,*,adaptive):
    roots,v,cards=stage(c)
    episode=Episode(4,0,final=v)
    probes=[]
    for i,(p,kind) in enumerate(zip(roots,("attach","attack"))):
        prior=scripted([p.position])[0][0]
        actual=next(j for j,m in enumerate(p.moves) if m["kind"]==kind)
        probes.append(Probe(p,prior,actual,i,challenge=actual if i or not adaptive else None))
        episode.samples.append((p.position,prior,1.))
    compare(c,cards,scripted,[episode],[probes],["two"],
            Budget(matched=True,rate=.5 if adaptive else 1.,simulations=4,recheck_worlds=6))
    return episode

class TwoSteps(unittest.TestCase):
    def test_attach_then_attack_and_extra_probe(self):
        for adaptive in (False,True):
            with Client() as client:
                ep=evaluate(client,adaptive=adaptive)
            self.assertEqual(ep.preferences,[(1,0,2,-1.),(0,0,1,-1.)])
            self.assertEqual(ep.counts["sequence_verified"],1)
            self.assertEqual(ep.counts["sequence_extra"],int(adaptive))
            self.assertEqual(ep.counts["controls"],2)
            self.assertEqual(ep.examples[-1][-1]["sequence"]["complete"],6)
            self.assertEqual(ep.examples[-1][-1]["sequence"]["changed"],6)
            self.assertEqual(ep.examples[-1][-1]["recheck_wins"],[0,6])


if __name__=="__main__":
    unittest.main()
