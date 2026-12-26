"""A third root action can disprove a training preference, never create one."""
import unittest
from unittest.mock import patch
from collections import defaultdict
from types import SimpleNamespace

import numpy as np
from cardlab import Client
from learner.arena import Episode
from learner.continuations import (Probe, _control, _guard, _Trace, assess, recheck_pair,
                                   compare)
from learner.search import Point, advance_history
from learner.summary import _quality

WIN, LATER, LOSS = (0,81,8), (0,101,9), (1,78,8)
A, B = [WIN,LOSS], [LOSS,WIN]


class Attribution(unittest.TestCase):
    def guard(self, control, extra=B*6, screen=B*2, reordered=0):
        check = assess(screen,extra,0,8)
        self.assertTrue(check["accepted"])
        return _guard(check,extra,control,0,8,"另一个操作","followup",reordered)

    def test_no_credit_for_equal_or_stronger_control(self):
        for reorder in (0, 6):
            result = self.guard([WIN]*6,reordered=reorder)
            self.assertFalse(result["accepted"])
            self.assertEqual(result["advantage"],0.)
            self.assertEqual(result["status"],"control_tie")
            self.assertEqual(result["control"]["reordered"],reorder)
            self.assertEqual(result["branches"],22)
        result = self.guard([WIN]*6,extra=B*3+[LOSS,LOSS]*3)
        self.assertFalse(result["accepted"])
        self.assertEqual(result["status"],"control_weaker")
        self.assertFalse(self.guard([WIN]*4+[LOSS]*2)["accepted"])
        self.assertEqual(self.guard([WIN]*3+[LOSS]*3)["advantage"],-.5)
        self.assertEqual(self.guard([LOSS]*6,A*6,A*2)["advantage"],1.)

    def test_timing_only_counts_when_every_terminal_winner_matches(self):
        self.assertEqual(self.guard([LATER]*6)["advantage"],-.125)
        self.assertFalse(self.guard([LATER]*5+[LOSS],extra=[WIN,LATER]*6,
                                    screen=[WIN,LATER]*2)["accepted"])

    def test_follow_up_is_selected_before_recheck_and_must_be_legal(self):
        moves = [dict(kind="attack",key=f"attack:{i}",source=i,target=9) for i in range(4)]
        view = dict(turn=8,actor=0,phase="main",me={})
        probe = Probe(Point("test",view,([],[]),moves,()),np.array([.6,.1,.28,.02]),0,0)
        path = _Trace(probe.point)
        for other in (dict(view,turn=9),dict(view,actor=1),dict(view,phase="counter")):
            path.note(other,moves[2])
        path.note(view,dict(moves[2],target=8))
        self.assertEqual(path.found,[])
        path.note(view,moves[3])
        self.assertEqual(_control(probe,(0,1),1,[[2],path.found]),(3,"followup"))
        self.assertEqual(_control(probe,(0,1),1,[[3],[]]),(2,"prior"))

    def test_engine_reuses_fresh_seeds_and_control_can_cancel(self):
        c = self.enterContext(Client())
        c.new("origin", 93, sample="st01")
        catalog = {d["id"]:d for d in c.replay("origin")["setup"]["cards"]}
        history = ([],[])
        for _ in range(16):
            v = c.request("decision",game="origin",compact=True)
            p = Point.make("origin",v,history,catalog)
            if v["phase"]=="main" and len(p.moves)>=3:
                break
            history = advance_history(history,v)
            c.batch([p.step(next((i for i,m in enumerate(p.moves) if m["kind"]=="end"),0))])
        self.assertGreaterEqual(len(p.moves),3)
        original = c.replay("origin")
        real = c.batch
        seeds = defaultdict(list)
        def trace_batch(requests):
            for r in requests:
                if r["op"]=="sampledFork":
                    seeds[r["seed"]].append(r["to"])
            return real(requests)
        def finish(client,games,catalog,predict,*,trace=None):
            # The engine executed each legal root action. Stub only the rest
            # of the game: two different orders now lead to the same win.
            won = (v["actor"],100,v["turn"])
            lost = (1-v["actor"],100,v["turn"])
            return {k:(won if len(games)==6 or i%2==0 else lost)
                    for i,k in enumerate(games)}
        predict = lambda rows: [(np.ones(len(p.moves))/len(p.moves),0.) for row in rows]
        with patch.object(c,"batch",side_effect=trace_batch), patch("learner.continuations.finish",side_effect=finish):
            result = recheck_pair(c,p,catalog,predict,(0,1),seed=500)
        self.assertEqual(result["status"],"control_tie")
        self.assertEqual(sorted(map(len,seeds.values())),[2,2]+[3]*6)
        self.assertEqual(c.replay("origin"),original)
        self.assertFalse(result["accepted"])
        case = dict(leader="A",vs="B",turn=8,tested=["攻击","贴咚"],control=result["control"])
        lines = _quality(dict(config=dict(recheck_worlds=6),counts=dict(controls=1,control_vetoes=1),
                              control_examples=[case]))
        self.assertIn("没有给原先占优的操作加分","".join(lines))

    def test_focus_changes_which_decisions_are_examined_only(self):
        # Artificial probes are not training labels. No setup tells the network
        # which move should win. A forced tie produces no accepted preference.
        probes = []
        for i in range(20):
            kind = "attack" if i==0 else "play"
            v = dict(phase="main",actor=0,turn=8,revision=i,me={},other={})
            p = Point("g",v,([],[]),[dict(kind=kind),dict(kind="end")],())
            probes.append(Probe(p,np.array([.9,.1]),0,i))
        ep = Episode(51,0,focus="main:attack",final={"revision":30})
        budget = SimpleNamespace(rate=.2,simulations=4,recheck_worlds=6)
        chosen = []
        def retest(client,chunk,*args):
            chosen.extend(q.index for _,q,_,_ in chunk)
            return [((),(),{})]*len(chunk)
        with patch("learner.continuations._retest", side_effect=retest), patch("learner.continuations._record"):
            compare(None,{},None,[ep],[probes],["g"],budget)
        self.assertIn(0,chosen)
        self.assertEqual(len(set(chosen)),4)
        self.assertEqual(ep.counts["focus_probes"],1)
        self.assertFalse(ep.preferences)


class IndependentAudit(unittest.TestCase):
    @staticmethod
    def position(category="counter"):
        from learner.consequences import Position, Changes, WIDTH
        resources = np.zeros((2,4),np.float32)
        resources[1] = [-1,0,0,-2]
        data = Changes(resources,np.ones(2,np.int64),np.zeros((2,WIDTH)),category)
        return Position(((),(),np.zeros((2,12)),np.zeros((2,64))),data)

    def test_public_results_are_directional_and_allow_tradeoffs(self):
        from learner.attribution import risk
        for kind in ("counter","block","search","ready"):
            p = self.position(kind)
            self.assertEqual(risk(p,1,0),kind)
            self.assertEqual(risk(p,0,1),"")
            p.facts.groups[0] = 0
            self.assertEqual(risk(p,1,0),"")
            p.facts.groups[0] = 1
            p.facts.resources[1,1] = 1
            self.assertEqual(risk(p,1,0),"")
        p = self.position("main")
        p.facts.actions[1,3] = 1
        p.facts.resources[1,2] = -1
        self.assertEqual(risk(p,1,0),"attack")
        p.facts.actions[1,9] = 1
        self.assertEqual(risk(p,1,0),"")
        p.facts.actions[1,5] = 1
        self.assertEqual(risk(p,1,0),"emptyTargets")

    def test_preplay_facts_require_a_presence_bit(self):
        from learner.attribution import risk
        from learner.rule_features import FIELDS, FACT_DIM
        p = self.position("main")
        values = np.zeros((2,FACT_DIM))
        p.rules = SimpleNamespace(facts=values)
        j = FIELDS.index("selfBottom")
        values[1,j] = 1
        self.assertEqual(risk(p,1,0),"")
        values[1,len(FIELDS)+j] = 1
        self.assertEqual(risk(p,1,0),"selfBottom")
        p.copy_groups = ((0,1),)
        self.assertEqual(risk(p,1,0),"copy")

    def replay(self,repeat,category="counter"):
        from learner.continuations import _retest, _record
        v = dict(actor=0,turn=8,phase="counter",revision=0,me={},other={})
        moves = [dict(key=k,kind=k) for k in ("resolve","counter")]
        q = Probe(Point("a",v,([],[]),moves,self.position(category)),np.array([1.,0.]),0,0)
        ep = Episode(8,0)
        ep.examples = [None]*64
        ep.estimates = [(0,0,1,-.1,"plan")]
        ep.revoked_estimates = set()
        calls = []
        def simulate(client,chunk,catalog,predict,cursors,**kwargs):
            seeds = [s for _,_,_,seeds in chunk for s in seeds]
            calls.append(seeds)
            if "paths" in kwargs:
                kwargs["paths"].extend([[]]*4)
                return B+[LOSS,LOSS]
            if len(calls)==2:
                # Ordinary continuation: wins 2 vs 5, only three discordances.
                return B*3+[WIN,WIN]*2+[LOSS,LOSS]
            self.assertEqual(chunk[0][2],(1,0))
            return repeat*len(seeds)
        job = (ep,q,(0,1),[201,202])
        with patch("learner.continuations._run",side_effect=simulate):
            (screen,extra,check), = _retest(None,[job],{},None,{"a":0},6,64)
        self.assertEqual(len(calls),3)
        self.assertTrue(set(calls[2]).isdisjoint(calls[0]+calls[1]))
        _record(ep,q,(0,1),screen+extra,check)
        self.assertEqual(ep.counts["branches"],check["branches"])
        return ep,check

    def test_marginal_win_needs_replication_and_cannot_return_as_estimate(self):
        for category in ("counter","main"):
            ep,check = self.replay([WIN,WIN],category)
            self.assertEqual(check["status"],"attribution_rejected")
            self.assertEqual(check["recheck_wins"],[2,5])
            self.assertFalse(ep.preferences or ep.estimates or ep.recoveries)
            self.assertEqual(ep.revoked_estimates,{0})

    def test_strong_exception_can_be_learned(self):
        ep,check = self.replay(A)
        self.assertEqual(check["attribution"]["risk"],"counter")
        self.assertEqual(check["attribution"]["tests"][0]["votes"],[32,0])
        self.assertEqual(ep.preferences,[(0,0,1,-.5)])

    def test_confirmation_reuses_held_out_deals_for_third_line(self):
        from learner.attribution import confirm
        p = self.position("main")
        p.facts = None
        v = dict(actor=0,turn=8,phase="main",revision=8)
        q = Probe(Point("g",v,([],[]),[{}]*3,p),np.array([.5,.3,.2]),0,0,
                  lesson=object(),inspect_arm=1)
        job = (None,q,(0,1),[21,45])
        check = assess(B,B*3+[LOSS,LOSS]*3,0,8)
        check["control"] = dict(signal="terminal",status="confirmed",p=.03125)
        seen = {}
        def simulate(client,chunk,catalog,predict,cursors):
            _,probe,arms,seeds = chunk[0]
            self.assertIsNone(probe.lesson)
            self.assertIsNone(probe.inspect_arm)
            self.assertEqual(probe.point.game,"pin")
            seen.setdefault(arms,[]).extend(seeds)
            return (A if len(arms)>1 else [WIN])*len(seeds)
        with patch("learner.continuations._run",side_effect=simulate):
            confirm(None,{},None,[job],["pin"],{},[check],{0:(q,(2,"prior"),[])},5,6)
        self.assertEqual(seen[(1,0)],seen[(2,)])
        self.assertEqual(len(seen[(2,)]),12)
        self.assertFalse(check["accepted"])
        self.assertEqual(check["attribution"]["tests"][1]["votes"],[0,0])
