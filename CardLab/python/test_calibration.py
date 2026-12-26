"""A trusted disagreement can overcome the old prior without relabelling other moves."""
from copy import deepcopy
from unittest import TestCase
from unittest.mock import patch

import numpy as np
import torch

from learner.accumulation import Ledger
from learner.arena import Episode
from learner.calibration import calibrate
from learner.model import Network, infer
from learner.revision import evidence_step, log_odds, revise_experts
from learner.step_guard import PolicyCheck
from learner.storage import training_copy
from test_revision import board


class CalibrationTests(TestCase):
    def setUp(self):
        self.addCleanup(torch.set_num_threads,torch.get_num_threads())
        self.addCleanup(torch.set_rng_state,torch.get_rng_state())
        torch.set_num_threads(1)
        torch.manual_seed(43)
        self.model = Network(16,1)
        self.model.enable_basics().requires_grad_(False)
        with torch.no_grad():
            self.model.policy[-1].weight.zero_()
            self.model.basics.price.weight[0,0] = 3.
        self.p = p = board()
        p[3][:,2] = 0
        self.prior = self.predict(p)
        self.assertEqual(self.prior.argmax(),0)
        self.bank = [((p,self.prior,1.),(0,1,-.5))]
        self.ledger = Ledger()
        self.record(-.5)
        self.check = PolicyCheck(self.model,[],self.bank)

    def predict(self,p):
        return infer(self.model,[p])[0][0]

    def record(self,d,seed=13):
        game = Episode(seed,0)
        game.samples.append(self.bank[0][0])
        game.preferences.append((0,0,1,d))
        game.proof_sources[0] = (seed+10,seed+20,seed+30)
        game.proof_kinds[0] = "win"
        self.ledger.observe([game])

    def apply(self):
        return calibrate(self.model,self.bank,self.ledger,self.check)

    def test_reversal_only_redistributes_pair_and_survives_reload(self):
        weights = deepcopy(self.model.state_dict())
        self.assertLess(log_odds(self.p,self.prior,1,0),-5)
        self.assertEqual(self.apply()["calibration_switched"],1)
        after = self.predict(self.p)
        self.assertEqual(after.argmax(),1)
        self.assertAlmostEqual(log_odds(self.p,after,1,0),evidence_step(.5),places=5)
        self.assertAlmostEqual(self.prior[2],after[2],places=6)
        self.assertEqual(self.apply()["calibration_switched"],0)
        np.testing.assert_allclose(self.predict(self.p),after)
        other,_ = training_copy(self.model,continuation=True)
        np.testing.assert_allclose(infer(other,[self.p])[0][0],after)
        other.load_state_dict(weights)
        np.testing.assert_allclose(infer(other,[self.p])[0][0],self.prior)
        self.assertIsNone(other.calibration)

    def test_unrelated_or_missing_action_disables_correction(self):
        other = deepcopy(self.p)
        other[0][0,1] = 2000
        missing = deepcopy(self.p)
        missing[2][1,:] = 0
        nearby = deepcopy(self.p)
        nearby[1][0,4] += .05
        self.apply()
        self.assertEqual(self.predict(nearby).argmax(),1)
        for q in (other,missing):
            np.testing.assert_allclose(self.predict(q),self.prior,atol=1e-6)

    def with_hand(self):
        from learner.consequences import Position
        from learner.features import _tag
        from learner.rule_features import RuleInput, FACT_DIM
        si,sf,ai,af = self.p
        ids = np.zeros((4,si.shape[1]),si.dtype)
        ids[:,0] = _tag("zone","hand")
        ids[:,1] = (201,202,203,204)
        stats = np.zeros((4,sf.shape[1]),sf.dtype)
        stats[:,0] = 1
        stats[:,5] = .5
        p = Position((np.vstack([si,ids]),np.vstack([sf,stats]),ai,af),
                     facts=self.p.facts,deck=self.p.deck)
        p.rules = RuleInput((),np.zeros(len(p[0]),np.int32),np.zeros((3,3),np.int32),
                            np.zeros((3,FACT_DIM),np.float32),np.array([[1,len(si),0]],np.int32))
        self.prior = self.predict(p)
        self.bank = [((p,self.prior,1.),(0,1,-.5))]
        self.ledger = Ledger()
        self.record(-.5)
        self.check = PolicyCheck(self.model,[],self.bank)
        return p

    def test_single_draw_transfers_with_weaker_margin_and_same_untested_mass(self):
        p = self.with_hand()
        q = deepcopy(p)
        q[0][-1,1] = 205
        q[1][-1,7] = .5
        q[1][0,45:47] += [.1,.2]
        self.assertEqual(calibrate(self.model,self.bank,self.ledger,self.check,
                                   transfer=False)["calibration_switched"],1)
        legacy,_ = training_copy(self.model,continuation=True)
        self.assertEqual(infer(legacy,[q])[0][0].argmax(),0)
        self.model.calibration = None
        self.assertEqual(self.apply()["calibration_switched"],1)
        (exact,_),(changed,_) = infer(self.model,[p,q])
        self.assertGreater(log_odds(q,changed,1,0),0)
        self.assertLess(log_odds(q,changed,1,0),log_odds(p,exact,1,0))
        self.assertAlmostEqual(self.prior[2],changed[2],places=6)
        np.testing.assert_allclose(changed,self.predict(q),atol=1e-6)

    def test_lost_followup_or_changed_combat_boundary_disables_transfer(self):
        p = self.with_hand()
        self.apply()
        self.assertEqual(self.predict(p).argmax(),1)
        no_target = deepcopy(p)
        no_target.rules = p.rules._replace(links=np.empty((0,3),np.int32))
        boundary = deepcopy(p)
        boundary[1][0,49] = -.01 if p[1][0,49]>0 else .01
        disjoint = deepcopy(p)
        disjoint[0][-4:,1] += 100
        for q in (no_target,boundary,disjoint):
            np.testing.assert_allclose(self.predict(q),self.prior,atol=1e-6)

    def test_second_eligible_copy_is_not_an_irrelevant_draw(self):
        p = self.with_hand()
        p[3][1,45] = .1
        p[1][-4:,6] = .1
        self.ledger = Ledger()
        self.record(-.5)
        self.check = PolicyCheck(self.model,[],self.bank)
        self.assertEqual(self.apply()["calibration_switched"],1)
        q = deepcopy(p)
        q[0][-1,1] = q[0][-4,1]
        self.assertEqual(self.predict(q).argmax(),1)
        q.rules = q.rules._replace(links=np.array([[1,len(q[0])-4,0],[1,len(q[0])-1,0]],np.int32))
        np.testing.assert_allclose(self.predict(q),self.prior,atol=1e-6)
        q[1][-4:,6] = .2
        self.assertEqual(self.predict(q).argmax(),1)

    def test_known_top_life_change_does_not_look_like_an_irrelevant_draw(self):
        from learner.features import _tag
        self.p[0][[1,2],0] = _tag("zone","life")
        self.p[0][[1,2],1] = (201,202)
        self.p[1][[1,2],:4] = [[1,1,.2,.25],[1,1,.4,.25]]
        self.ledger = Ledger()
        self.record(-.5)
        self.check = PolicyCheck(self.model,[],self.bank)
        self.assertEqual(self.apply()["calibration_switched"],1)
        other = deepcopy(self.p)
        other[0][[1,2],1] = (202,201)
        np.testing.assert_allclose(self.predict(other),self.prior,atol=1e-6)

    def test_missing_or_opposed_proof_cannot_override_prior(self):
        self.assertFalse(calibrate(self.model,self.bank,Ledger(),self.check))
        self.record(.5,seed=17)
        self.assertFalse(self.apply())
        self.assertIsNone(self.model.calibration)
        np.testing.assert_array_equal(self.predict(self.p),self.prior)

    def test_conflicting_recheck_can_retire_a_strong_old_correction(self):
        self.apply()
        corrected = self.predict(self.p)
        self.assertEqual(corrected.argmax(),1)
        self.record(.5,seed=17)
        self.bank = [((self.p,corrected,1.),(0,1,.5))]
        self.check = PolicyCheck(self.model,[],self.bank)
        self.assertEqual(self.apply()["calibration_retired"],1)
        self.assertIsNone(self.model.calibration)
        np.testing.assert_allclose(self.predict(self.p),self.prior)

    def test_life_and_card_conditions_can_invalidate_a_similar_move(self):
        from types import SimpleNamespace
        from learner.rule_features import FACT_DIM
        self.apply()
        last = deepcopy(self.p)
        last[1][3,7] = 0.
        changed = deepcopy(self.p)
        changed.rules = SimpleNamespace(facts=np.ones((3,FACT_DIM),np.float32))
        for p in (last,changed):
            np.testing.assert_allclose(self.predict(p),self.prior,atol=1e-6)

    def test_reject_new_cost_and_rollback_on_failure(self):
        with patch("learner.neighborhood.regressions",return_value={"cost":1}):
            self.assertEqual(self.apply()["calibration_rejected"],1)
        self.assertIsNone(self.model.calibration)
        self.apply()
        previous = self.model.calibration
        with patch("learner.calibration._fit",side_effect=RuntimeError("failure")):
            with self.assertRaisesRegex(RuntimeError,"failure"):
                self.apply()
        self.assertIs(self.model.calibration,previous)

    def test_partial_neural_progress_can_survive_without_a_switch(self):
        report = revise_experts(self.model,self.bank,self.bank,[],[],rounds=1)
        self.assertTrue(report["partial"])
        self.assertEqual(report["switched"],0)
        self.assertGreater(self.predict(self.p)[1],self.prior[1])
        self.assertEqual(self.predict(self.p).argmax(),0)

    def test_previous_correction_does_not_block_subsequent_gradient_steps(self):
        self.apply()
        watch = PolicyCheck(self.model,[],self.bank)
        price = self.model.basics.price.weight
        with torch.no_grad():
            price[0,0] -= .02
        expected = price.detach().clone()
        stats = watch.finish(torch.optim.AdamW([price]))
        self.assertFalse(stats.get("bounded_conflicts"))
        torch.testing.assert_close(price,expected)
        self.assertEqual(self.predict(self.p).argmax(),1)
