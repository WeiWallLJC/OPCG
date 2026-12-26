"""Check public turn proposals against legal moves and the real CardLab referee."""
from types import SimpleNamespace
import unittest

import numpy as np

from cardlab import Client
from learner.foresight import Horizon,Planner
from learner.search import Point,advance_history
from learner.threats import defense_move,include_threat,threat_move,threat_moves


def stage(client,first=0,blocker=False,defender=0,late=False):
    def leader(name,power):
        return dict(kind="leader",id=name,life=1,power=power,colors=["Red"])
    def card(name,power,counter):
        return dict(kind="character",id=name,power=power,cost=1,counter=counter,
                    colors=["Red"],copyLimit=50)
    cards=[leader("L",4000),leader("R",5000),card("X",4000,0),card("Y",3000,defender)]
    if blocker:
        cards[-1]["keywords"]="blocker"
    decks=[dict(leader="L",cards=["X"]*50),dict(leader="R",cards=["Y"]*50)]
    if first:
        decks.reverse()
    setup=dict(cards=cards,decks=decks)
    client.new("race",29,first,setup=setup)
    catalog={c["id"]:c for c in client.replay("race")["setup"]["cards"]}
    history=([],[])
    view=client.request("decision",game="race",compact=True)
    setup_moves=["keep","keep","play","end"]+(["play"] if blocker else [])+["end"]
    if late:
        setup_moves+=["end","play","end"]*3
    for kind in setup_moves:
        p=Point.make("race",view,history,catalog)
        i=next(i for i,m in enumerate(p.moves) if m["kind"]==kind)
        history=advance_history(history,view)
        view=client.batch([p.step(i)])[0]
    return Point.make("race",view,history,catalog),catalog


class SyntheticForks:
    """Use the referee's custom-card hypothesis route for these synthetic IDs."""
    def __init__(self,client,catalog):
        self.client,self.catalog=client,catalog

    def batch(self,commands):
        requests=[]
        for item in commands:
            cmd=dict(item)
            if cmd["op"]=="sampledFork":
                decks=[dict(leader="L",cards=["X"]*50),dict(leader="R",cards=cmd.pop("rivalDeck"))]
                if cmd["seat"]:
                    decks.reverse()
                cmd["hypothesis"]=dict(cards=list(self.catalog.values()),decks=decks)
            requests.append(cmd)
        return self.client.batch(requests)


def passive(rows):
    return [(np.eye(len(p[2]))[0],0.) for p in rows]


def defend_turn(p,catalog,client):
    # The baseline always prefers passing. The challenge may change this
    # only where the deciding seat has an actual alternative.
    seat=p.view["actor"]
    played=[]
    for _ in range(24):
        view=p.view
        prior=[1.]+[0.]*(len(p.moves)-1)
        if view["phase"]=="main":
            if view["actor"]!=seat:
                return None,played
            i=threat_move(p,prior)
            if i is None:
                return None,played
        elif view["actor"]!=seat:
            i=defense_move(p,prior,catalog) or 0
        else:
            i=0
        played.append(p.moves[i])
        history=advance_history(p.history,view)
        view=client.batch([p.step(i)])[0]
        if view["actor"]==-1:
            return view["winner"],played
        p=Point.make("race",view,history,catalog)
    raise AssertionError("Turn did not resolve")


def example():
    view=dict(actor=1,seat=1,phase="main",me=dict(activeDon=2),
              other=dict(life=1,leader=dict(uid=9,power=5000)))
    moves=[dict(kind="end"),dict(kind="play"),
           dict(kind="attack",source=1,target=9,amount=4000),
           dict(kind="attack",source=2,target=9,amount=4000),
           dict(kind="attach",source=1,target=1),
           dict(kind="attach",source=2,target=2)]
    return SimpleNamespace(view=view,moves=moves),[1.,0.,0.,0.,0.,0.]


class Threats(unittest.TestCase):
    def test_planner_replays_wins_against_a_defense_without_touching_the_original(self):
        # Nine DON, two 4000 attackers. The first swing is for 5000, the
        # second for 12000. A player holding six +1000s cannot safely wait
        # for the last attack even with the extra card from taking a hit.
        for first,counter,root in ((0,0,True),(1,1000,True),(0,1000,False)):
            with self.subTest(first=first,counter=counter,root=root),Client() as client:
                p,catalog=stage(client,first,defender=counter,late=True)
                self.assertEqual(p.view["me"]["activeDon"],9)
                self.assertEqual(p.view["other"]["handCount"],6)
                before=client.replay("race")
                planner=Planner(SyntheticForks(client,catalog),Horizon(2,2,35),generic=True)
                prior=np.eye(len(p.moves))[0]
                result=planner._finish_check(p,prior,["Y"]*50,catalog,passive,127,root=root)
                move=threat_move(p,prior)
                count=4 if root else 2
                self.assertEqual(result["turnWins"],[0,count])
                self.assertEqual(result["defenseWins"],{move:0 if counter else count})
                self.assertEqual(result["selected"],None if counter else move)
                self.assertEqual(client.replay("race"),before)

    def test_one_life_needs_distinct_legal_attackers_and_shared_don(self):
        p,prior=example()
        self.assertEqual(threat_moves(p,prior),[4])
        p.view["me"]["activeDon"]=1
        self.assertFalse(threat_moves(p,prior))
        p.view["me"]["activeDon"]=2
        p.moves[3]["target"]=4
        self.assertFalse(threat_moves(p,prior))
        p.moves[3].update(target=9,source=1)
        self.assertFalse(threat_moves(p,prior))
        p.view["other"]["life"]=2
        self.assertFalse(threat_moves(p,prior))

    def test_seat_projection_and_search_order(self):
        p,prior=example()
        order=list(range(len(prior)))
        self.assertEqual(include_threat(p,prior,order,2),[0,4])
        self.assertEqual(sorted(order),list(range(len(prior))))
        p.view["other"].update(hand=["secret"],knownBottom=["secret"],startingDeck={"secret":50})
        self.assertEqual(threat_moves(p,prior),[4])
        p.view["seat"]=0
        self.assertFalse(threat_moves(p,prior))
        p.view.update(seat=1,audience="judge")
        self.assertFalse(threat_moves(p,prior))

    def test_open_attack_is_considered_against_visible_blocker(self):
        p,prior=example()
        p.view["other"].update(life=0,board=[dict(keywords="blocker",rested=False)])
        p.view["me"]["board"]=[dict(uid=2,unblockable=True)]
        p.moves[2]["amount"]=9000
        p.moves[3]["amount"]=5000
        self.assertEqual(threat_moves(p,prior),[3,2])
        p.view["other"]["board"][0]["rested"]=True
        self.assertEqual(threat_moves(p,prior),[2,3])

    def test_no_forced_block_into_special_win_or_unresolved_cost(self):
        v=dict(actor=0,seat=0,phase="block",me=dict(leader=dict(uid=1),life=0),
               other=dict(leader=dict(id="L"),board=[dict(id="U")],life=1),
               battle=dict(target=1,attackPower=5000,defensePower=5000))
        p=SimpleNamespace(view=v,moves=[dict(kind="pass"),dict(key="B",kind="block")])
        prior=[1.,0.]
        catalog={"L":{},"U":{}}
        self.assertEqual(defense_move(p,prior,catalog),1)
        catalog["U"]=dict(modifiers=dict(blockWin=True))
        self.assertIsNone(defense_move(p,prior,catalog))
        catalog["U"]=dict(abilities=[dict(when="enemyBlock")])
        self.assertIsNone(defense_move(p,prior,catalog))
        catalog["U"]={}
        p.moves[1]["cost"]=1
        self.assertIsNone(defense_move(p,prior,catalog))
        p.moves[1]["cost"]=0
        v["choiceFacts"]={"B":dict(terminalOutcome=-1)}
        self.assertIsNone(defense_move(p,prior,catalog))

    def test_referee_confirms_one_life_finish_after_shared_don_from_either_seat(self):
        for first in (0,1):
            with self.subTest(first=first),Client() as client:
                p,catalog=stage(client,first)
                winner,moves=defend_turn(p,catalog,client)
                self.assertEqual(winner,first)
                self.assertEqual(len({m["source"] for m in moves if m["kind"]=="attack"}),2)
                attached=[m["donIds"][0] for m in moves if m["kind"]=="attach"]
                self.assertGreaterEqual(len(attached),2)
                self.assertEqual(len(set(attached)),len(attached))

    def test_real_block_or_successful_counter_stops_the_same_line(self):
        for blocker,counter,expected in ((True,0,"block"),(False,2000,"counter")):
            with self.subTest(expected=expected),Client() as client:
                p,catalog=stage(client,1,blocker,counter)
                winner,moves=defend_turn(p,catalog,client)
                self.assertIsNone(winner)
                self.assertIn(expected,[m["kind"] for m in moves])
                self.assertEqual(sum(m["kind"]=="attack" for m in moves),1)
