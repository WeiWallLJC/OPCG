"""Use the live policy's choice as the first arm of self-play probes."""
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np

from learner import continuations as cont, sequences
from learner.arena import Budget, Episode
from learner.blindspots import nominate
from learner.consequences import Position, derive
from learner.prospects import combat_question, life_question
from learner.selection import copy_groups, preferred
from test_ability_paths import catalog
from test_counter_options import position
from test_discovery import probe


def copies(phase="main", kinds=("play","play","end"), probs=(.28,.31,.41),
           played=0, **kwargs):
    p = probe(0,phase,kinds).point
    p.view["me"]["hand"] = ["ally","ally"]
    for i in range(2):
        p.moves[i].update(hand=i,source=1)
    pos = p.position = Position(())
    pos.copy_groups = copy_groups(dict(p.view,actions=p.moves))
    prior = np.asarray(probs)
    return cont.Probe(p,prior,played,0,baseline=preferred(prior,pos),**kwargs)


class ProbePolicy(unittest.TestCase):
    def setUp(self):
        self.rng = np.random.default_rng(144)

    def test_live_proposal_can_be_single_largest_row_without_reversing_stats(self):
        for field in ("challenge","question"):
            q = copies(**{field:2})
            self.assertEqual(q.prior.argmax(),2)
            self.assertFalse(q.challenge_first or q.question_first)
            self.assertEqual(q.first(),1)
            self.assertEqual(getattr(q,field),2)
            ep = Episode(55,0,final=dict(revision=1))
            ep.foresight.append(dict(revision=0))
            chunks,_,_ = cont.prepare_reviews({},None,[ep],[[q]],
                Budget(matched=True,rate=1,simulations=4,recheck_worlds=6))
            (_,_,pair,_), = next(chunks)
            self.assertEqual(pair,(1,2))
            outcomes = [(1,20,8),(0,20,8)]*8
            check = cont.assess(outcomes[:4],outcomes[4:],0,7)
            cont._record(ep,q,pair,outcomes,check)
            self.assertEqual(ep.preferences,[(0,1,2,-1.)])
            if field=="challenge":
                self.assertEqual(ep.counts["plan_confirmed"],1)
                self.assertEqual(ep.foresight[0]["testedWins"],[0,8])
            else:
                self.assertEqual(ep.counts["tree_question_supported"],1)

    def test_activation_deployment_and_sequence_probe_the_distinct_alternative(self):
        q = copies(kinds=("play","play","activate"),question=0,challenge=0)
        self.assertIsNone(q.question)
        self.assertIsNone(q.challenge)
        q.point.moves[2].update(source=1,cost=0)
        pairs,_ = cont._main_probes([q],catalog(),self.rng)
        self.assertEqual(pairs,{0:(1,2)})
        q = copies("effect",("deploy","deploy","decline"))
        self.assertEqual(cont._deploy_probes([q],1,self.rng),{0:(1,2)})
        self.assertEqual(sequences._pair(q),(1,2))
        ep = Episode(23,0)
        lesson = SimpleNamespace(plan=SimpleNamespace(actions=[1]),revision=1,label="next")
        _,_,pair,_ = sequences.earlier(ep,q,lesson,2)
        self.assertEqual(pair,(1,2))
        check = dict(accepted=True,advantage=1.)
        sequences.results(ep,q,pair,check,[(True,True,True),(False,False,False)])
        self.assertEqual(ep.counts["sequence_verified"],1)

    def test_counter_choice_is_based_on_guard_or_hit_before_the_payment(self):
        q = probe(0,"counter",("resolve","counter","counter"))
        v = position(0,1000,2000)
        q.point.position = Position((),derive(v))
        q.point.view["me"]["leader"]["uid"] = 2
        q.point.view["battle"] = dict(v["battle"],attacker=3)
        q.prior = np.asarray([.42,.31,.27])
        self.assertEqual(q.first(),1)
        self.assertEqual(nominate(q)[0],(1,0))
        self.assertEqual(life_question([q],set(),0,self.rng),(0,(1,0)))
        for _ in range(12):
            got,_ = cont._explore([q],[0],1,self.rng)
            self.assertEqual(got[0][0],1)

    def test_preserve_unseen_actions_and_do_not_test_a_twin_as_the_control(self):
        q = copies(kinds=("play","play","end","attack"),probs=(.45,.5,.05,0.))
        self.assertEqual(cont._control(q,(1,2),0,[[0],[]]),(3,"prior"))
        seen = set()
        for _ in range(60):
            got,_ = cont._explore([q],[0],1,self.rng)
            seen.add(got[0])
        self.assertEqual(seen,{(1,2),(1,3)})
        self.assertIsNone(cont._control(copies(),(1,2),0,[[],[]]))
        with self.assertRaises(ValueError):
            cont.recheck_pair(None,q.point,None,None,(0,1),seed=5)

    def test_no_distinct_alternative_skips_the_window(self):
        q = copies(kinds=("play","play"),probs=(.45,.55))
        ep = Episode(55,0,final=dict(revision=1))
        for count in (0,6):
            chunks,_,_ = cont.prepare_reviews({},None,[ep],[[q]],
                Budget(matched=True,rate=1,simulations=4,recheck_worlds=count))
            self.assertEqual(list(chunks),[])
        self.assertEqual(cont._explore([q],[0],1,self.rng)[0],{})
        # Legacy random-only sampling must skip the duplicate-only window
        # when a second, valid decision is available.
        for seed in range(8):
            ep = Episode(seed,0,final=dict(revision=2))
            chunks,_,_ = cont.prepare_reviews({},None,[ep],[[q,probe(1)]],
                Budget(matched=True,rate=.5,simulations=4))
            (_,selected,_,_), = next(chunks)
            self.assertEqual(selected.index,1)

    def test_no_fabricated_end_turn_against_a_grouped_play(self):
        q = copies(kinds=("play","play","end","attack"),probs=(.28,.31,.41,0.))
        effects = np.zeros((4,32))
        effects[3,7] = 1
        q.point.position.facts = SimpleNamespace(category="main",actions=effects)
        self.assertIsNone(combat_question([q],set(),self.rng))

    def test_regression_and_repair_do_not_retest_a_change_of_slot(self):
        from learner import regression
        p = copies().point
        row = dict(seed=1,first=0,revision=0,history=[],view=p.view)
        views = [(b"key",0,row,p)]
        with patch.object(regression,"_points",side_effect=lambda *a:iter(views)), \
                patch.object(regression,"_flags",return_value=[]), \
                patch.object(regression,"infer",side_effect=lambda scores,ps:[(np.array(scores),0.)]):
            args = (None,None,[dict(cards=[])],(.28,.31,.41))
            self.assertFalse(regression.repairs(*args,(.31,.28,.41)))
            changed, = regression.repairs(*args,(.1,.25,.65))
            self.assertEqual((changed["old"],changed["new"]),(1,2))

    def test_distillation_diagnostic_scores_the_group_but_reports_real_indices(self):
        import verify_distillation as verify
        p = Position((np.zeros((1,2),np.int32),np.zeros((1,2),np.float32),
                      np.zeros((3,1),np.int32),np.zeros((3,1),np.float32)))
        p.copy_groups = ((0,1),)
        ep = Episode(123,0,samples=[(p,np.ones(3)/3,1.)],preferences=[(0,0,2,.5)])
        changes = {}
        with patch.object(verify,"infer",side_effect=lambda scores,ps:[(np.array(scores),0.)]):
            first = verify.measure((.28,.31,.41),(.31,.28,.41),[ep],changes)
            self.assertEqual(first.get("changed",0),0)
            self.assertFalse(changes)
            second = verify.measure((.1,.25,.65),(.28,.31,.41),[ep],changes)
            self.assertEqual(second["verified_improved"],1)
            self.assertEqual(changes[123][0][1:],(2,1))
