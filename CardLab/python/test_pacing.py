"""Scheduling only. No gameplay reward or labels come from these votes."""
from io import BytesIO
from types import SimpleNamespace as Obj
from unittest import TestCase
from unittest.mock import patch

import numpy as np
import torch

from learner import pacing
from learner.arena import Budget, Episode, _SampleStart
from learner.belief import matches_prior
from learner.foresight import Planner
from learner.summary import _pacing


def point():
    me = dict(life=4, startingDeck={"A": 50}, leader=dict(id="L", uid=1))
    other = dict(life=4, leader=dict(id="R", uid=2), board=[])
    v = dict(actor=0, seat=0, phase="main", me=me, other=other)
    return Obj(view=v, moves=[dict(kind="activate"), dict(kind="end")],
               policy_indices=None, information_key=lambda: (0, b"observation"))


def identify(p):
    return pacing._context(p, [.96, .04], 0, [], "simple")


def vote(n, key, verdict="agree", mode="collect"):
    g = Episode(n, 0)
    g.pace_events.append((0, 0, key, mode, verdict))
    return g


class Pacing(TestCase):
    def setUp(self):
        self.p = point()
        self.key = identify(self.p)
        self.assertIsNotNone(self.key)
        self.e = pacing.Experience(window=96)

    def train(self, n):
        self.e.observe(vote(i, self.key) for i in range(n))

    def test_unfamiliar_and_dangerous_positions_keep_full_search(self):
        self.train(64)
        self.assertIn(self.key, self.e.profile().chance)
        for changes in [dict(pending=True), dict(audience="judge"), dict(actor=1),
                        dict(extraTurns=1), dict(choiceFacts={"a": {"terminalOutcome": "win"}})]:
            with patch.dict(self.p.view, changes):
                self.assertIsNone(identify(self.p))
        for side in ("me", "other"):
            with patch.dict(self.p.view[side], life=1):
                self.assertIsNone(identify(self.p))
        with patch.dict(self.p.view["me"], startingDeck={"A": 49, "B": 1}):
            self.assertNotIn(identify(self.p), self.e.profile().chance)
        with patch.dict(self.p.view["other"]["leader"], id="X"):
            self.assertNotIn(identify(self.p), self.e.profile().chance)
        for prior,rows,reason in [([.55,.45], [], "simple"), ([1.,0.], [], "wide"),
                                  ([1.,0.], [[Obj(won=False,lost=True)]], "simple")]:
            self.assertIsNone(pacing._context(self.p, prior, 0, rows, reason))
        self.p.moves = [dict(kind="attack", source=i) for i in range(2)]
        self.assertIsNone(identify(self.p))
        with patch("learner.belief._prior", return_value=(("a","b"), {})):
            self.assertTrue(matches_prior("R", ["a","b"]))
            self.assertFalse(matches_prior("R", ["a","c"]))

    def test_counter_excludes_payment_plans_events_and_following_attackers(self):
        p = self.p
        p.view.update(phase="counter", battle=dict(attacker=2, target=1,
                                                  attackPower=5000, defensePower=5000))
        p.moves = [dict(kind="resolve"), dict(kind="counter")]
        facts = Obj(category="counter", resources=np.zeros((2,4)), groups=np.array([0,1]))
        p.position = Obj(facts=facts)
        self.assertTrue(identify(p)[0].endswith(":guard"))
        self.assertIsNone(pacing._context(p, [.01,.99], 1, [], "sequence"))
        for changes in [dict(life=2), dict(knownLife=["A"])]:
            with patch.dict(p.view["me"], changes):
                self.assertIsNone(identify(p))
        for changes in [dict(keywords="rush, banish"), dict(combatDouble=True)]:
            with patch.dict(p.view["other"]["leader"], changes):
                self.assertIsNone(identify(p))
        with patch.dict(p.view["other"], board=[dict(uid=4, rested=False)]):
            self.assertIsNone(identify(p))
        with patch.dict(p.moves[1], kind="counterEvent"):
            self.assertIsNone(identify(p))
        facts.resources[1,0] = -2
        self.assertIsNone(identify(p))

    def test_only_optional_long_check_is_omitted(self):
        p = self.p
        p.view.update(turn=3, turnOwner=0)
        for m in p.moves:
            m.update(key=m["kind"], label=m["kind"])
        p.position = ()
        prior = np.array([.96,.04])
        predictor = Obj(args=(Obj(outlook=Obj(ready=True)),))
        def search(*, inferred=False, disagreement=False, profile=None, revisit=False):
            planner = Planner(None)
            planner.pacing = profile
            if revisit:
                planner._future[0] = (3, "A")
            def run(point, choices, seeds, *args, tree):
                rows = [[Obj(name=(i,j), steps=2, turns=0, reply=(), won=False, lost=False,
                             result=.9 if i and disagreement else 0.) for j in seeds] for i in choices]
                tree.start(choices,rows,[])
                return rows
            with (patch.object(planner,"_simulate",side_effect=run) as short,
                  patch.object(planner,"_long_check",return_value=None) as long,
                  patch("learner.decision_tree.distinct",return_value=[0,1]),
                  patch("learner.belief.matches_prior",return_value=True),
                  patch("learner.turnpaths.openings",return_value=[])):
                a = planner._tree_search(p,prior,[],{},predictor,inferred=inferred)
                short.assert_called_once()
                return a.report, long.call_count
        base, called = search()
        self.assertEqual(called,1)
        # Force the scheduling branch for this fixture only.
        profile = pacing.Profile(0,{self.key:1.})
        skipped, called = search(profile=profile)
        self.assertEqual(called,0)
        self.assertEqual(base,skipped)
        for opt in [dict(inferred=True),dict(disagreement=True),dict(revisit=True)]:
            _,called = search(profile=profile,**opt)
            self.assertEqual(called,1)
        p.view["other"]["life"] = 1
        self.assertEqual(search(profile=profile)[1],1)

    def test_require_completed_comparisons_and_count_one_vote_per_game(self):
        g = vote(0, self.key)
        g.pace_events *= 80
        self.e.observe([g])
        self.assertEqual(len(self.e.history[0]), 1)
        self.train(27)
        for mode in ("skip","audit"):
            self.e.observe(vote(i, self.key, "unknown", mode) for i in range(20))
        self.assertEqual(self.e.profile().chance, {})
        self.train(1)
        self.assertLess(self.e.profile().chance[self.key], .05)
        self.train(60)
        self.assertEqual(self.e.profile().chance[self.key], .5)
        self.e.observe(Episode(i,0) for i in range(96))
        self.assertEqual(self.e.profile().chance, {})

    def test_never_fabricate_exposure_by_crossing_known_decks_and_leaders(self):
        group,build,rival = self.key
        for i in range(32):
            self.e.observe([vote(i, (group,build,"X")),vote(i+100,(group,"other",rival))])
        self.assertNotIn(self.key, self.e.profile().chance)
        self.e.observe([vote(300, ("different",build,rival))])
        self.assertNotIn(self.key, self.e.profile().chance)
        self.e.observe([vote(301, self.key)])
        self.assertIn(self.key, self.e.profile().chance)

    def test_disagreement_and_postgame_review_clear_trust(self):
        self.train(60)
        g = vote(62, self.key, "miss", "audit")
        g.pace_events += vote(62,self.key).pace_events
        self.e.observe([g])
        self.assertFalse(self.e.profile().chance)
        self.train(60)
        g = vote(124, self.key, "unknown", "skip")
        g.preferences = [(0, 1, 0, .25)]
        self.e.observe([g])
        self.assertFalse(self.e.profile().chance)
        self.assertEqual(g.counts["pace_review_veto"], 1)
        self.assertEqual(self.e.due, 1)

    def test_cancelled_suffix_does_not_supply_experience(self):
        g = vote(0, self.key)
        start = _SampleStart(g)
        g.pace_events += vote(0,self.key,"miss").pace_events
        start.discard(g, [])
        self.e.observe([g])
        self.assertEqual(self.e.history[0], [(*self.key,"agree")])

    def test_weights_only_resume_repeats_audit_without_consuming_rng(self):
        self.train(60)
        buf = BytesIO()
        torch.save(self.e.state_dict(), buf)
        buf.seek(0)
        state = torch.load(buf, weights_only=True)
        other = pacing.Experience(state, window=96)
        self.assertEqual(self.e.profile(), other.profile())
        choices = set()
        for i in range(32):
            self.p.information_key = lambda: (0, bytes([i]))
            args = (self.p, [.96,.04], 0, [], "simple")
            mode = other.profile().decide(*args)
            self.assertEqual(mode, self.e.profile().decide(*args))
            choices.add(mode[1])
        self.assertEqual(choices, {"skip","audit"})
        for changes in [dict(games=1), dict(offset=-1), dict(version=-1),
                        dict(history=[state["history"][0]*2])]:
            with self.assertRaises(ValueError):
                pacing.Experience(dict(state, **changes))

    def test_no_vote_for_inconclusive_or_incomplete_long_check(self):
        a = Obj(challenger=None, report={})
        root = dict(unfinished=0,executed=True,gained=0,lost=0)
        good = dict(root,lost=1)
        def result(*other, **extras):
            return pacing.outcome(dict(results=[root,*other], **{"changed":False,**extras}), a)
        self.assertEqual(result(good), "agree")
        for rows in [[], [root], [dict(good,executed=False)], [dict(good,unfinished=1)],
                     [good,dict(root,gained=1)], [good,dict(root,unfinished=1)]]:
            self.assertEqual(result(*rows), "unknown")
        for changed in [dict(changed=True),dict(outlook=dict(fullPayment=True)),
                        dict(outlook=dict(followUp="A"))]:
            self.assertEqual(result(good, **changed), "miss")
        a.challenger = 1
        self.assertEqual(pacing.outcome(None,a), "miss")

    def test_duel_excludes_unseen_matchups_and_pauses_after_loss(self):
        self.train(60)
        decks = [dict(leader="L",cards=["A"]*50),dict(leader="R",cards=["B"]*50)]
        setups = [dict(decks=[decks[1]]*2),dict(decks=decks)]
        budget = Budget(plan_per_seat=2,matched=True)
        counts = dict(pace_eligible=11, pace_skipped=1, pace_full_steps=30000,
                      plan_steps=4000000, plan_games=200)
        args = (None, setups, {}, 324, budget, 200, counts)
        self.assertIsNone(self.e.check(*args))
        self.e.observe([vote(61,self.key,"unknown","skip")])
        self.assertIsNone(self.e.check(*args))  # Keep credit until a later check.
        self.assertEqual(self.e.due, 1)
        def lose(jobs):
            for setup, games, _, _, trial, save in jobs:
                self.assertIs(setup, setups[1])
                self.assertFalse(save or trial.matched)
                for g in games:
                    g.final = dict(winner=1-g.candidate)
                    g.counts["pace_skipped"] = 1
                yield games
        result = self.e.check(lose,*args[1:],final=True)
        self.assertEqual(result["matchups"][0]["pair"],1)
        self.assertTrue(result["reset"])
        self.assertFalse(self.e.profile().chance)
        self.assertEqual((self.e.due,self.e.offset),(0,1))
        summary = _pacing(dict(pacing=self.e.summary(), counts=dict(pace_skipped=1)))
        self.assertIn("已恢复完整推演", "".join(summary))
        self.assertEqual(_pacing({}), [])
        result["active_pairs"] = 0
        result["reset"] = False
        summary = _pacing(dict(pacing=self.e.summary(), counts=dict(pace_skipped=1)))
        self.assertNotIn("0/0", "".join(summary))
