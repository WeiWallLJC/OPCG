"""Evidence gating and real CardLab cursor isolation for adaptive comparisons."""
from collections import defaultdict
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np

from cardlab import Client
from learner.arena import Episode
from learner.continuations import Probe, assess, compare, recheck_pair
from learner.search import Point, advance_history

WIN = (0, 90, 8)
LATER = (0, 95, 9)
LOSS = (1, 91, 8)
LEFT, RIGHT, TIE = [WIN,LOSS], [LOSS,WIN], [WIN,WIN]


class Thresholds(unittest.TestCase):
    def test_screen_cannot_count_toward_validation(self):
        strong = LEFT*24
        for extra, reason in (([], "unverified"), (TIE*6, "too_few"),
                              (LEFT*2 + TIE*4,"too_few"),
                              (LEFT*4 + RIGHT + TIE,"inconclusive"),
                              (RIGHT*4 + TIE*2,"disagrees")):
            q = assess(strong, extra, 0, 8)
            self.assertEqual((q["accepted"],q["advantage"],q["status"]), (False,0,reason))
        result = assess(LEFT+TIE,LEFT*3+TIE*3,0,8)
        self.assertTrue(result["accepted"])
        self.assertEqual((result["advantage"],result["votes"],result["p"]), (.5,[3,0],.125))
        self.assertEqual(assess(LEFT+TIE,LEFT*3+TIE*3,1,8)["advantage"],-.5)
        self.assertEqual(assess(RIGHT+TIE,RIGHT*3+TIE*3,0,8)["advantage"],-.5)
        five = assess(LEFT,LEFT*5+RIGHT,0,8)
        self.assertEqual((five["accepted"],five["p"]),(True,7/64))

    def test_no_switch_to_timing_when_terminal_evidence_is_unreliable(self):
        early = [WIN,LATER]
        self.assertEqual(assess(LEFT+RIGHT,[],0,8)["status"],"no_signal")
        self.assertEqual(assess(LEFT,early*6,0,8)["advantage"],0.)
        self.assertEqual(assess(early,early*5+LEFT,0,8)["status"],"outcome_changed")
        self.assertEqual(assess(early,early*4+LEFT+RIGHT,0,8)["advantage"],0.)
        self.assertEqual(assess(early,early*6,0,8)["advantage"],.125)


class AdaptiveCursors(unittest.TestCase):
    def setUp(self):
        self.c = self.enterContext(Client())
        self.c.new("real",4,sample="st01")
        self.cards = {x["id"]:x for x in self.c.replay("real")["setup"]["cards"]}
        self.handles = {"real"}
        self.peak = 1
        self.trace = []
        run = self.c.batch

        def tracked(requests):
            self.trace.extend(requests)
            for r in requests:
                if r["op"]=="fork":
                    self.assertTrue(r["game"].startswith("line_"))
                if r["op"] in ("fork","sampledFork"):
                    self.assertNotIn(r["to"],self.handles)
                    self.handles.add(r["to"])
                    self.peak = max(self.peak,len(self.handles))
                if r["op"]=="drop":
                    self.handles.remove(r["game"])
            return run(requests)

        self.enterContext(patch.object(self.c,"batch",side_effect=tracked))

    def point(self, history=None):
        v = self.c.request("decision",game="real",compact=True)
        return Point.make("real",v,history or ([],[]),self.cards)

    def run_comparisons(self, recheck, available=127):
        """Use both mutually exclusive revisions on one actual game handle."""
        h = ([],[])
        probes = []
        for i in range(2):
            p = self.point(h)
            probes.append(Probe(p,np.array([.9,.1]),0,i))
            h = advance_history(h,p.view)
            self.c.batch([p.step(0)])
        ep = Episode(513,0,final=self.c.status("real"))
        budget = SimpleNamespace(rate=1., simulations=4, recheck_worlds=recheck)
        names = ["real"] + [f"extra{i}" for i in range(127-available)]
        # Reserve inactive handles to exercise the engine's 128-handle ceiling.
        for n in names[1:]:
            self.c.new(n,3,sample="st01")
            self.handles.add(n)
        idle = [Episode(i,0,final={"revision":0}) for i in range(len(names)-1)]
        compare(self.c,self.cards,None,[ep,*idle],[probes]+[[]]*len(idle),names,budget)
        return ep

    def test_same_arms_distinct_worlds_and_pinned_earlier_roots(self):
        # Both roots pass screening; only the second seat passes the recheck.
        # Each first action is performed by CardLab. Stub only later turns.
        calls = []
        def finish(client, games, catalog, predict):
            calls.append(len(games))
            result = {}
            for j,(name,(v,_)) in enumerate(games.items()):
                actor = v["revision"]-1
                verdict = actor if j%2==0 else 1-actor
                if actor==0 and len(calls)>1:
                    verdict = actor
                result[name] = (verdict,100,11)
            return result
        with patch("learner.continuations.finish",side_effect=finish):
            ep = self.run_comparisons(6,available=10)
        self.assertEqual(self.peak,128)
        self.assertFalse(any(n.startswith(("pin_","line_")) for n in self.handles))
        self.assertEqual(ep.preferences,[(1,0,1,1.)])
        details = [x[2] for x in ep.examples]
        self.assertEqual([d["accepted"] for d in details],[True,False])
        self.assertEqual([d["preference"] for d in details],[1.,0.])
        for k,n in dict(screened=2,screen_signals=2,no_signal=0,rechecked=2,
                        accepted=1,uncertain=1,screen_branches=8,recheck_branches=24,
                        branches=32).items():
            self.assertEqual(ep.counts[k],n,k)
        seen=defaultdict(list)
        seeds={}
        for r in self.trace:
            if r["op"]=="sampledFork":
                seeds[r["to"]] = r["seed"]
            if r["op"]=="act" and r["game"] in seeds:
                seen[r["revision"],seeds[r["game"]]].append(r["key"].split(":")[0])
        self.assertEqual(len(seen),16)
        self.assertTrue(all(keys==["keep","mulligan"] for keys in seen.values()))

    def test_no_signal_does_not_allocate_retests(self):
        def tie(client,games,catalog,predict):
            return dict.fromkeys(games,WIN)
        with patch("learner.continuations.finish",side_effect=tie):
            ep = self.run_comparisons(6)
        self.assertEqual(ep.counts["no_signal"],2)
        self.assertEqual(ep.counts["branches"],8)
        self.assertEqual(ep.counts["rechecked"],0)
        self.assertEqual(ep.preferences,[])
        self.assertEqual(self.handles,{"real"})

    def test_predictor_failure_releases_branches_and_pins(self):
        with patch("learner.continuations.finish",side_effect=RuntimeError("offline")):
            with self.assertRaisesRegex(RuntimeError,"offline"):
                self.run_comparisons(6)
        self.assertEqual(self.handles,{"real"})

    def test_public_helper_preserves_original_game(self):
        original = self.c.replay("real")
        p = self.point()
        def compare_pair(order):
            return recheck_pair(self.c,p,self.cards,None,order,seed=7)
        def judge(client,games,catalog,predict):
            return {name:LEFT[i%2] for i,name in enumerate(games)}
        with patch("learner.continuations.finish",side_effect=judge):
            check = compare_pair((1,0))
            self.assertEqual(check,compare_pair((1,0)))
            self.assertEqual(check["branches"],16)
            self.assertEqual(check["wins"],[8,0])
            self.assertEqual(check["advantage"],1.)
            for bad in ((1,1),(0,3),(0,-1)):
                with self.assertRaises(ValueError):
                    compare_pair(bad)
        self.assertEqual(self.handles,{"real"})
        self.assertEqual(original,self.c.replay("real"))

    def test_legacy_tasks_keep_original_budget(self):
        def judge(client,games,catalog,predict):
            return {name:LEFT[i%2] for i,name in enumerate(games)}
        with patch("learner.continuations.finish",side_effect=judge):
            ep = self.run_comparisons(0)
        self.assertEqual(ep.counts["branches"],8)
        self.assertEqual(len(ep.preferences),2)
        self.assertNotIn("rechecked",ep.counts)
