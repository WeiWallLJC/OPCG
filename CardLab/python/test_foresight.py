"""Pre-action comparisons without live opponent data, saved models or GPU."""
import unittest
from unittest.mock import patch

import numpy as np
from cardlab import Client
from learner.arena import Episode
from learner.continuations import Probe, _record
from learner.foresight import Horizon, Planner, _Line, _paired, _history, candidates
from learner.search import Point
from learner.features import _tag
from learner.summary import _foresight
from test_foresight_scene import lethal_defense, two_attacks


def scripted(positions):
    # A deterministic hypothetical opponent for the tests. Do not load the
    # mutable local checkpoint: this test is about the search, not training.
    result = []
    for p in positions:
        kinds = p[2][:,0]
        prob = np.zeros(len(kinds))
        for kind in ("attack", "pass", "resolve", "take", "end"):
            indices = np.flatnonzero(kinds == _tag("action", kind))
            if len(indices):
                prob[indices[0]] = 1.
                break
        else:
            prob[0] = 1.
        result.append((prob,0.))
    return result


class OnlinePlanning(unittest.TestCase):
    def test_extra_cost_needs_fresh_paired_wins_but_can_still_win(self):
        from learner.consequences import Changes, Position
        def trial(gain):
            def line(w):
                return _Line("",(),result=2*w-1,won=w,lost=1-w)
            return [[line(0) for _ in range(4)], [line(gain) for _ in range(4)]]
        moves = [dict(kind="resolve",key="free"),dict(kind="counter",key="paid")]
        for category in ("counter","ready","search","main","block"):
            facts = Changes(np.asarray([[0,0,0,0],[-1,0,0,-1]]),np.array([1,1]),None,category)
            p = Point("t",{"actor":0},([],[]),moves,Position((),facts))
            for confirm in (False,True):
                planner = Planner(None,Horizon(4,2,4))
                with patch.object(planner,"_simulate",side_effect=[trial(1),trial(int(confirm))]) as run:
                    result = planner._long_check(p,trial(1),[0,1],[None,None],0,[],{},None,[1],4)
                self.assertEqual(result["selected"],int(confirm))
                self.assertEqual(result["costCheck"]["verified"],confirm)
                self.assertEqual(result["branches"],16)
                first, second = run.call_args_list
                self.assertTrue(set(first.args[2]).isdisjoint(second.args[2]))
                self.assertEqual(second.args[1],[0,1])
        def lines(values):
            return [_Line("",(),result=2*w-1,won=w,lost=1-w) for w in values]
        clean = [lines([0]*8),lines([1]*8)]
        noisy = [lines([0,0,1,0,0,0,0,0]),lines([1,1,0,0,1,0,0,0])]
        with patch.object(planner,"_simulate",side_effect=[clean,noisy]):
            result = planner._long_check(p,clean,[0,1],[None,None],0,[],{},None,[1],8)
        self.assertEqual(result["selected"],0)
        self.assertEqual(result["costCheck"]["tail"],5/16)
        p.position.facts = facts._replace(category="counter",groups=np.array([0,1]))
        with patch.object(planner,"_simulate",return_value=trial(1)) as run:
            result = planner._long_check(p,trial(1),[0,1],[None,None],0,[],{},None,[1],4)
        self.assertEqual(result["selected"],1)
        self.assertNotIn("costCheck",result)
        run.assert_called_once()

    def test_distinguish_a_different_card_from_another_copy(self):
        moves = [dict(kind="counter", hand=j, key=str(j)) for j in range(3)]
        moves.append(dict(kind="resolve", key="end"))
        p = Point("x", {"me":{"hand":["A","A","B"]}}, ([],[]), moves, ())
        self.assertEqual(candidates(p,[.4,.3,.2,.1],3),[0,3,2])

    def test_needs_repeatable_evidence(self):
        def rows(*scores):
            return [[_Line("",(),result=s) for s in row] for row in scores]
        a = [0.]*4
        self.assertEqual(_paired(rows(a,[1.,0.,0.,0.])),0)
        self.assertEqual(_paired(rows(a,[.001]*4)),0)
        self.assertEqual(_paired(rows(a,[.3,.3,-.9,.4])),0)
        self.assertEqual(_paired(rows(a,[.3,.4,.4,.4])),1)

    def test_same_unseen_world_for_each_alternative(self):
        with Client() as c:
            p = lethal_defense(c)
            # Give the planner the original human menu to test both branches
            # even though live play now drops the immediate loss earlier.
            p = p.unfiltered(p.view["cards"])
            prior = np.zeros(len(p.moves))
            prior[0],prior[1] = .90,.10
            actual = c.batch
            seen = []
            def watch(batch):
                for msg in batch:
                    self.assertIn(msg["op"], ("sampledFork","act","drop"))
                    if msg["op"] == "sampledFork":
                        self.assertEqual(msg["game"], p.game)
                        self.assertNotIn("assumeDecks",msg)
                        self.assertNotIn("hypothesis",msg)
                        self.assertEqual(len(msg["rivalDeck"]),50)
                        seen.append(msg["seed"])
                    else:
                        self.assertNotEqual(msg["game"], p.game)
                return actual(batch)
            planner = Planner(c,Horizon(3,2,4))
            with patch.object(c,"batch",watch), patch.object(c,"replay",side_effect=AssertionError):
                adv = planner.think(p,prior,scripted)
            self.assertEqual(seen[:3], seen[3:])
            self.assertEqual(len(set(seen)), 3)
            self.assertEqual(adv.challenger,1)
            self.assertEqual(adv.scores.argmax(),1)
            self.assertEqual(adv.report["alternatives"][0]["losses"],3)
            self.assertEqual(adv.report["alternatives"][1]["unfinished"],3)
            self.assertEqual(adv.report["alternatives"][1]["wins"],0)
            self.assertEqual(c.observe(p.game,1),p.view)
            self.assertEqual(prior[0],.9)
            p.history[0].append(dict(audience=0,type="private",card="hidden"))
            self.assertNotIn("hidden",str(_history(p)))
            self.assertEqual(planner.think(p,prior,scripted).report,adv.report)

    def test_pass_small_swing_then_lose_to_followup(self):
        with Client() as c:
            p = two_attacks(c)
            prior = np.zeros(len(p.moves))
            prior[0],prior[2] = .9,.1
            self.assertEqual(p.moves[2]["amount"],1000)
            shallow = Planner(c,Horizon(3,2,1)).think(p,prior,scripted)
            self.assertIsNone(shallow.challenger)
            deep = Planner(c,Horizon(3,2,9)).think(p,prior,scripted)
            self.assertEqual(deep.challenger,2)
            a,b = deep.report["alternatives"]
            self.assertEqual((a["losses"],a["opponentAttacked"],b["losses"]),(3,3,0))
            self.assertEqual(c.observe(p.game,1),p.view)

    def test_bad_hypothesis_cannot_open_the_real_deck(self):
        with Client() as c:
            p = lethal_defense(c)
            planner = Planner(c,Horizon(2,2,4))
            prior = np.full(len(p.moves), 1/len(p.moves))
            with patch("learner.foresight.rival_deck",return_value=None):
                self.assertEqual(planner.think(p,prior,scripted).report["status"],"no_prior")
            with patch("learner.foresight.rival_deck",return_value=["invalid"]*50):
                advice = planner.think(p,prior,scripted)
                self.assertEqual(advice.report["status"],"no_hypothesis")
                np.testing.assert_array_equal(advice.scores,prior)
            with self.assertRaisesRegex(RuntimeError,"abort branch"):
                def abort(_):
                    raise RuntimeError("abort branch")
                with patch.object(c,"batch",wraps=c.batch) as run:
                    planner.think(p,prior,abort)
            calls = [x.args[0] for x in run.call_args_list]
            self.assertEqual({m["to"] for m in calls[0]}, {m["game"] for m in calls[-1] if m["op"]=="drop"})
            self.assertEqual(c.observe(p.game,1),p.view)

    def test_rejected_online_guess_cannot_train_itself(self):
        with Client() as c:
            p = lethal_defense(c)
            prior = np.zeros(len(p.moves))
            prior[0],prior[1] = .9,.1
            g = Episode(12,1)
            g.foresight.append(dict(revision=p.view["revision"]))
            q = Probe(p,prior,1,0,1)
            check = dict(accepted=False,advantage=0.,signal="terminal",status="control_tie",
                         recheck_worlds=6,screen_worlds=2,branches=16)
            results=[(0,90,14),(1,100,15)]*8
            _record(g,q,(0,1),results,check)
            self.assertEqual(g.foresight[0]["verified"],"unclear")
            self.assertFalse(g.preferences)
            self.assertEqual(g.counts["plan_confirmed"],0)
            self.assertEqual(g.counts["plan_checked"],1)
            g.counts["plan_games"]=1
            self.assertIn("证据不足 1 次","".join(_foresight(dict(counts=g.counts,games=1))))


if __name__=="__main__":
    unittest.main()
