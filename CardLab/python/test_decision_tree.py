"""The live and practice planner must search, confirm, and execute the same line."""
from __future__ import annotations

import unittest
from types import SimpleNamespace
from unittest.mock import patch

import numpy as np

from cardlab import Client, BatchError, EngineError
from learner.decision_tree import allocate, visible_key, Cursor, Decision, Plan
from learner.foresight import Horizon, Planner, PRACTICE, LIVE, _independent, _seeds
from learner.search import Point
from test_foresight import scripted
from test_foresight_scene import two_attacks, lethal_defense
from verify_league import schedule
from deckstore import PRESETS, EXAM_DECKS


def state(depth, *, phase="effect", actor=0, hand=None):
    # No catalog steps or predefined vocabulary for these effects.
    moves = [dict(kind=key,key=key,label=key) for key in ("first","alternative")]
    v = dict(phase=phase,turn=4,seat=actor,actor=actor,revision=depth,events=[],
             me=dict(hand=hand or ["x"],startingDeck={"x":50},life=2),
             other=dict(life=2),actions=moves,pending=[dict(step=depth)])
    return Point("real",v,([],[]),moves,())


class Engine:
    """Only the second branch at each decision wins."""
    def __init__(self, *, split=False, fail=False, choices=3, forced=0, endless=False,
                 last_only=False):
        self.games = {}
        self.commands = []
        self.choices, self.forced, self.endless = choices, forced, endless
        self.last_only = last_only
        self.split, self.fail = split, fail
        self.sampled = set()

    def batch(self, requests):
        answers = []
        for i,msg in enumerate(requests):
            self.commands.append(msg)
            op,game = msg["op"],msg["game"]
            if op=="sampledFork":
                assert game=="real" and "rivalDeck" in msg and "assumeDecks" not in msg
                self.games[msg["to"]] = ([],i)
                self.sampled.add(msg["to"])
            elif op=="fork":
                assert game in self.games and game!="real"
                if self.fail and i==1:
                    answers.append(EngineError("limit","failed fork"))
                    continue
                self.games[msg["to"]] = self.games[game]
            elif op=="drop":
                del self.games[game]
            elif op=="act":
                path,lane = self.games[game]
                path = [*path,msg["key"]]
                self.games[game] = path,lane
                early = not self.last_only and msg["key"]=="first"
                if not self.endless and (early or len(path)==self.choices+self.forced):
                    lost = path[-1]=="first" if self.last_only else "first" in path
                    answers.append(dict(turn=4,actor=-1,winner=int(lost)))
                else:
                    hand = [str(lane)] if self.split and len(path)>=self.split else ["x"]
                    view = state(len(path),hand=hand).view
                    if len(path) <= self.forced:
                        view["actions"] = [dict(kind="forced",key="forced",label="forced")]
                    answers.append(view)
                continue
            else:
                raise AssertionError(op)
            answers.append({})
        if any(isinstance(x,EngineError) for x in answers):
            raise BatchError(answers)
        return answers


class MultiStep(unittest.TestCase):
    prior = np.array([.997,.003])

    def think(self, engine, *, generic=True, horizon=PRACTICE, free_tables=127):
        p = state(0)
        planner = Planner(engine,horizon,generic=generic,free_tables=free_tables)
        def make(game,view,history,catalog):
            return Point(game,view,history,view["actions"],())
        predict = lambda positions:[(self.prior.copy(),0.) for _ in positions]
        with patch("learner.foresight.rival_deck",return_value=["y"]*50), \
             patch.object(planner,"_catalog",return_value={"x":{}}), \
             patch.object(Point,"make",side_effect=make):
            result=planner.think(p,self.prior,predict)
        return planner,result

    def test_forks_below_forks_and_checks_whole_plan_without_reading_live_game(self):
        _,previous = self.think(Engine(),generic=False)
        self.assertIsNone(previous.challenger)
        for horizon in (PRACTICE,LIVE):
            engine = Engine()
            planner,a = self.think(engine,horizon=horizon)
            self.assertEqual(a.challenger,1)
            info = a.report["tree"]
            self.assertEqual(info["depth"],3)
            self.assertEqual(info["paths"][info["selected"]],["alternative"]*2)
            self.assertTrue(info["terminal"]["changed"])
            self.assertTrue(info["terminal"]["continuationCheck"]["verified"])
            self.assertEqual(a.report["steps"],sum(m["op"]=="act" for m in engine.commands))
            self.assertFalse(engine.games)
            self.assertTrue(any(c["op"]=="fork" and c["game"] not in engine.sampled for c in engine.commands))
            for i in (1,2):
                point=state(i)
                self.assertTrue(planner.scheduled(point,self.prior,0))
                nxt=planner.think(point,self.prior,None)
                self.assertEqual(int(nxt.scores.argmax()),1)
                self.assertTrue(nxt.report["continuation"])
            self.assertTrue(planner._cursor.done)

    def test_long_line_reuses_early_losses_and_skips_forced_steps(self):
        for horizon in (PRACTICE,LIVE):
            engine = Engine(choices=7,forced=21)
            planner,a = self.think(engine,horizon=horizon)
            info = a.report["tree"]
            self.assertEqual(info["depth"],7)
            self.assertEqual(a.challenger,1)
            self.assertTrue(info["terminal"]["continuationCheck"]["verified"])
            self.assertLessEqual(info["spentSteps"],info["maxSteps"])
            self.assertEqual(a.report["steps"],sum(m["op"]=="act" for m in engine.commands))
            self.assertEqual(info["spentSteps"]+info["terminal"]["steps"],a.report["steps"])
            self.assertFalse(engine.games)
            for depth in range(22,28):
                nxt=planner.think(state(depth),self.prior,None)
                self.assertEqual(nxt.challenger,1)
            self.assertTrue(planner._cursor.done)

    def test_only_the_seventh_choice_matters_and_early_lines_are_still_live(self):
        for horizon in (PRACTICE,LIVE):
            engine = Engine(choices=7,last_only=True)
            planner,a = self.think(engine,horizon=horizon)
            info = a.report["tree"]
            self.assertGreater(info["replayed"],0)
            self.assertEqual(info["discarded"],0)
            self.assertEqual(info["depth"],7)
            self.assertTrue(info["terminal"]["changed"])
            self.assertEqual(info["paths"][info["selected"]],["first"]*5+["alternative"])
            self.assertLessEqual(info["spentSteps"],info["maxSteps"])
            self.assertEqual(a.report["steps"],sum(m["op"]=="act" for m in engine.commands))
            for i in range(1,7):
                nxt=planner.think(state(i),self.prior,None)
                self.assertEqual(int(nxt.scores.argmax()),int(i==6))
            self.assertFalse(engine.games)

    def test_no_extension_past_disagreement_or_without_work(self):
        limited = Engine(choices=7)
        _,a = self.think(limited,free_tables=3*PRACTICE.worlds)
        self.assertTrue(a.report["tree"]["tablesFull"])
        self.assertEqual(a.report["tree"]["branches"],1)
        self.assertIsNone(a.challenger)
        self.assertFalse(limited.games)
        _,a = self.think(Engine(choices=8,split=6))
        info = a.report["tree"]
        self.assertIsNone(a.challenger)
        self.assertEqual(info["depth"],6)
        self.assertGreater(info["diverged"],0)
        engine = Engine(endless=True)
        _,a = self.think(engine,horizon=Horizon(2,2,12))
        info = a.report["tree"]
        self.assertGreater(info["budgetStops"],0)
        self.assertEqual(info["maxSteps"],4*2*12)
        self.assertLessEqual(info["spentSteps"],info["maxSteps"])
        self.assertEqual(info["spentSteps"],sum(m["op"]=="act" for m in engine.commands))
        self.assertFalse(engine.games)

    def test_independent_challenge_can_confirm_or_leave_a_question(self):
        class Challenge(Engine):
            def batch(self, requests):
                if requests[0]["op"] == "act":
                    self.commands.extend(requests)
                    # Both choices tie on the initial three deals. Only the
                    # independent two-part sample can justify a switch.
                    size = len(requests)//2
                    assert size in (2,3)
                    results = []
                    for i,msg in enumerate(requests):
                        wins = i%size == 0
                        if support and size == 2 and msg["key"] == "alternative":
                            wins = True
                        results.append(dict(turn=4,actor=-1,winner=0 if wins else 1))
                    return results
                return super().batch(requests)
        for support in (False, True):
            engine = Challenge()
            _, advice = self.think(engine)
            info = advice.report["tree"]
            self.assertTrue(info["exploratory"])
            self.assertEqual(info["terminal"]["screenedOut"], not support)
            self.assertEqual(info["terminal"]["worlds"],4 if support else 2)
            self.assertEqual(advice.challenger,1 if support else None)
            self.assertEqual(info.get("question"),None if support else 1)
            self.assertFalse(engine.games)

    def test_confident_early_probe_cannot_displace_late_slots(self):
        p = state(0)
        # Falls within the former early-discovery band but not the normal
        # uncertainty band. Both systems retain the same two later windows.
        with patch.object(Point,"information_key",return_value=(0,bytes([15])*16)):
            for generic in (True, False):
                planner = Planner(None,PRACTICE,generic=generic)
                p.view.update(turn=4)
                p.view["me"]["life"] = 4
                self.assertFalse(planner.scheduled(p,self.prior,2))
                p.view["me"]["life"] = 1
                for turn,expected in ((10,True),(10,False),(11,True),(12,False)):
                    p.view.update(turn=turn)
                    self.assertEqual(planner.scheduled(p,self.prior,2),expected)

    def test_winning_opening_cannot_get_an_unproven_followup_for_free(self):
        def samples(outcomes):
            return [SimpleNamespace(cursor=None,won=w,lost=1-w,result=2*w-1,steps=1)
                    for w in outcomes]
        # A candidate line wins 3-1 against the original. The same opening
        # with ordinary follow-ups also wins 3-1 or 4-0. Never bind the line.
        planner = Planner(None, PRACTICE)
        for control in ([1,1,1,0],[1,1,1,1]):
            batches = [[samples([0,0]),samples([1,1])],
                       [samples([0,0]),samples([1,0])],[samples(control)]]
            with patch.object(planner,"_simulate",side_effect=batches) as run:
                tested = planner._long_check(state(0),[samples([0])]*3,[0,1,1],
                                              [None,None,object()],0,[],{},None,[1],4,proposal=2)
            self.assertEqual(tested["selected"],1)
            self.assertTrue(tested["continuationCheck"]["keptOpening"])
            self.assertFalse(tested["continuationCheck"]["verified"])
            self.assertEqual(tested["branches"],12)
            first,second,plain=run.call_args_list
            self.assertEqual(plain.args[1],[1])
            self.assertEqual(plain.args[2],first.args[2]+second.args[2])

    def test_partial_fork_failure_cleans_successful_handles(self):
        engine=Engine(fail=True)
        with self.assertRaises(BatchError):
            self.think(engine)
        self.assertFalse(engine.games)

    def test_no_per_world_selection_or_stale_execution(self):
        engine=Engine(split=True)
        _,a=self.think(engine)
        self.assertGreaterEqual(a.report["tree"]["diverged"],1)
        self.assertEqual(a.report["tree"]["branches"],0)
        self.assertFalse(engine.games)
        self.assertIsNone(a.challenger)
        planner,_=self.think(Engine())
        self.assertFalse(planner.scheduled(state(1,hand=["new"]),self.prior,0))
        self.assertFalse(planner._cursor.valid)

    def test_counterparty_cannot_advance_a_plan_and_don_change_invalidates_it(self):
        p=state(1)
        p.moves[1]["donIds"]=[3]
        action = Decision(visible_key(p.view,p.moves),1,"alternative")
        cursor=Cursor(Plan(0,4,(action,)))
        self.assertIsNone(cursor.choose(state(1,actor=1).view,p.moves,self.prior))
        self.assertIsNone(cursor.choose(p.view,[p.moves[0]],(1.,)))
        self.assertTrue(cursor.valid)
        p.moves[1]["donIds"]=[4]
        self.assertIsNone(cursor.choose(p.view,p.moves,self.prior))
        self.assertFalse(cursor.valid)

    def test_budget_and_out_of_sample_seeds(self):
        easy, urgent = state(0),state(0)
        easy.view.pop("pending")
        urgent.view["me"]["life"]=0
        def allocate_for(p,n=100):
            return allocate(p,self.prior,live=True,width=3,capacity=n)
        self.assertLess(allocate_for(easy).extra,allocate_for(urgent).extra)
        self.assertEqual(allocate_for(urgent,2).extra,0)
        seeds=_seeds(easy,4)
        independent=_independent(easy,seeds,8)
        self.assertFalse(set(seeds).intersection(independent))
        self.assertEqual(len(set(independent)),8)

    def test_real_defense_survives_second_attack_no_original_fork(self):
        for fixture in (lethal_defense,two_attacks):
            with Client() as c:
                p = fixture(c)
                prior = np.zeros(len(p.moves))
                prior[0],prior[1] = .9,.1
                with patch.object(c,"batch",wraps=c.batch) as run:
                    a = Planner(c,PRACTICE).think(p,prior,scripted)
                for call in run.call_args_list:
                    for m in call.args[0]:
                        if m["op"]!="sampledFork":
                            self.assertNotEqual(m["game"],p.game)
                self.assertEqual(c.observe(p.game,1),p.view)
                self.assertEqual(p.moves[int(a.scores.argmax())]["kind"],"counter")
                self.assertEqual(a.report["worlds"],PRACTICE.worlds)

    def test_held_out_league_round_covers_every_leader(self):
        pairs=list(schedule(1,23001))
        self.assertCountEqual([d for l,r,*_ in pairs for d in (l,r)],list(PRESETS))
        self.assertTrue(all(l+":"+r in EXAM_DECKS.split(",") for l,r,*_ in pairs))
        self.assertEqual(len({s for _,_,s,_ in pairs}),len(pairs))


if __name__=="__main__":
    unittest.main()
