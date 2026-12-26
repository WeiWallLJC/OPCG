"""Verified evidence must be replaceable and reflect the live decision."""
from collections import deque
from copy import deepcopy
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np

from learner.consequences import Changes,Position,WIDTH
from learner.distillation import distill,observations,_margin,_measure
from learner.effect_tokens import effect_tokens
from learner.experience import (alignment_details,arm_index,arm_mass,choice_index,
                                priority_review,remember,restore_comparisons,
                                retire_trials,save_comparisons)
from learner.revisit import _replace_retested
from learner.rule_features import FACT_DIM,RuleInput
from test_network import example


def sample(*,effect=4,copies=(),prior=(.26,.28,.46),seed=11):
    pos = Position(example(3,3,seed))
    if effect is not None:
        card = dict(abilities=[dict(when="played",op="draw",amount=effect)])
        pos.rules = RuleInput((effect_tokens(card),),np.ones(3,np.int32),
                              np.ones((3,3),np.int32),np.zeros((3,FACT_DIM),np.float32),
                              np.empty((0,3),np.int32))
    pos.copy_groups = copies
    return pos,np.asarray(prior,np.float32),1.


class EvidenceRefresh(unittest.TestCase):
    def test_latest_verified_result_is_unique_and_preserves_other_pairs(self):
        old = sample()
        new = sample(prior=(.1,.7,.2))
        variant = sample(effect=3)
        changed = sample()
        changed[0][1][0,1] += 1
        deck = sample()
        deck[0].deck = (deck[0][0],deck[0][1])
        prices = sample()
        prices[0].facts = Changes(np.zeros((3,4)),np.array([0,1,0]),
                                   np.zeros((3,WIDTH)),"counter")
        other = [(old,(0,2,.25)),(variant,(0,1,.5)),(changed,(1,0,-.5)),
                 (deck,(0,1,.5)),(prices,(1,0,-.5))]
        bank = deque([(old,(0,1,.25)),*other],maxlen=8)
        fresh = (new,(1,0,.75))
        remember(bank,[(old,(0,1,-.25)),fresh])
        self.assertEqual([id(x) for x in bank],[id(x) for x in [*other,fresh]])
        remember(bank,[deepcopy(fresh)])
        self.assertEqual(len(bank),6)
        self.assertEqual(bank[-1][1],fresh[1])
        np.testing.assert_array_equal(bank[-1][0][1],new[1])

    def test_upgraded_observation_supersedes_legacy_only(self):
        latest = sample(copies=((0,1),))
        stale = sample(effect=None)
        old = sample()
        different = sample(effect=2)
        bank = [(stale,(0,2,.4)),(old,(2,0,.8)),(different,(2,0,.3))]
        _replace_retested(bank,[(latest,(2,0,-.5))])
        self.assertEqual([x[1] for x in bank],[(2,0,.3),(2,0,-.5)])
        # A less specific old row cannot override known card conditions.
        remember(bank,[(stale,(0,2,.5))])
        self.assertEqual([x[1] for x in bank],[(2,0,.3),(2,0,-.5)])

    def test_restore_duplicate_bank_and_retire_both_directions_of_weak_history(self):
        x,y = sample(),sample(effect=5)
        stored = save_comparisons([(x,(0,1,.5)),(x,(1,0,.25))])
        bank = deque(restore_comparisons(stored),maxlen=4)
        trials = deque([(x,(1,0,-.4)),(x,(0,1,.3)),(y,(0,1,.5)),(x,(0,2,.6))])
        remember(bank,[],trials=trials)
        self.assertEqual([p for _,p in bank],[(1,0,.25)])
        self.assertEqual([p for _,p in trials],[(0,1,.5),(0,2,.6)])
        self.assertEqual(retire_trials(trials,bank),0)

    def test_same_copy_recheck_does_not_retain_a_contradictory_label(self):
        old = sample()
        fresh = sample(copies=((0,1),))
        bank = [(old,(1,2,.4)),(fresh,(0,2,.8))]
        guesses = [(old,(1,2,.7))]
        remember(bank,[(fresh,(2,1,.5)),(fresh,(0,1,.4))],trials=guesses)
        self.assertEqual([p for _,p in bank],[(2,1,.5)])
        self.assertFalse(guesses)
        reloaded = restore_comparisons(save_comparisons(bank))
        remember(reloaded,[(fresh,(2,0,.25))])
        self.assertEqual([p for _,p in reloaded],[(2,0,.25)])

    def test_no_distillation_of_old_or_new_guesses_against_confirmed_evidence(self):
        x = sample()
        bank = [(x,(2,0,.5))]
        history = [(x,(0,2,.9))]
        games = [SimpleNamespace(seed=i,samples=[x],preferences=[],
                                 estimates=[(0,0,2,.7,"terminal")]) for i in (17,18)]
        stats = distill(None,None,history,games,bank,[])
        self.assertFalse(history)
        self.assertEqual((stats["collected"],stats["attempted"]),(0,0))

    def test_opposite_votes_on_different_copies_do_not_become_two_labels(self):
        row = sample(copies=((0,1),))
        game = SimpleNamespace(samples=[row],preferences=[],
                               estimates=[(0,0,2,.5,"plan"),(0,1,2,-.4,"plan"),
                                          (0,1,0,.6,"plan")])
        self.assertEqual(observations(game),[])

    def test_copy_votes_drive_review_and_alignment(self):
        row = sample(copies=((0,1),))
        pos,p,_ = row
        self.assertEqual(int(p.argmax()),2)
        self.assertEqual(choice_index(pos,p),arm_index(pos,1))
        self.assertAlmostEqual(arm_mass(pos,p,1),.54)
        item = (row,(1,2,-.5))
        with patch("learner.model.infer",return_value=[(p,0.)]):
            self.assertEqual(priority_review([item],None),[item])
        q = np.array([.1,.15,.75],np.float32)
        with patch("learner.model.Network"),patch("learner.model.infer",
                side_effect=[[(p,0.)],[(q,0.)]]):
            report = alignment_details([item],{},None)
        self.assertEqual((report["before"],report["after"]),(0,1))
        self.assertEqual(report["from_parent"]["improved"],1)
        with patch("learner.distillation._read",return_value=[p]):
            self.assertLess(_measure(None,[[item]])[0],0)

    def test_counter_partition_decides_top_without_merging_distinct_payments(self):
        row = sample()
        pos,p,_ = row
        pos.facts = Changes(np.zeros((3,4)),np.array([1,1,0]),
                            np.zeros((3,WIDTH)),"counter")
        self.assertEqual(choice_index(pos,p),1)
        self.assertAlmostEqual(_margin(pos,p,1,2),.08)
        self.assertAlmostEqual(_margin(pos,p,1,0),.02)
        with patch("learner.model.infer",return_value=[(p,0.)]*2):
            a,b = (row,(1,2,-.5)),(row,(1,2,.5))
            self.assertEqual(priority_review([a,b],None),[a])
