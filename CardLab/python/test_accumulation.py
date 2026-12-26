"""Exercise the real classifier and the provenance-aware budget together."""
from collections import deque
from io import BytesIO
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

import numpy as np
import torch

from learner.accumulation import Ledger
from learner.arena import Episode
from learner.experience import remember
from learner.revision import evidence_step
from test_families import fixture


def example(root,d=.5,*,kind="win",reverse=False,branch=False,seeds=None):
    p = fixture()
    p.rules = None
    # The other leader differs but all immediate combat conditions match.
    p[0][[1,3],1] = p[2][0,2] = root+20
    g = Episode(root,0)
    row = p,np.array([.1,.9],np.float32),0. if branch else 1.
    pair = (1,0,-d) if reverse else (0,1,d)
    seeds = (100+root,200+root) if seeds is None else seeds
    if branch:
        g.branch_comparisons.append((row,pair))
        g.branch_sources.append(seeds)
        g.branch_kinds.append(kind)
    else:
        g.samples.append(row)
        g.preferences.append((0,*pair))
        g.proof_sources[0] = seeds
        g.proof_kinds[0] = kind
    return g,(row,pair)


class Accumulation(TestCase):
    def setUp(self):
        self.ledger = Ledger.restore(None)
        self.g,self.item = example(1)
        self.ledger.observe([self.g])

    def test_same_game_replay_shared_deal_and_missing_proof(self):
        same,_ = example(1,seeds=(312,313))
        shared,_ = example(2,seeds=(109,201))
        unknown,_ = example(3,kind=None)
        branch,_ = example(4,branch=True,seeds=())
        self.g.estimates.append((0,0,1,1.,"plan"))
        stats = self.ledger.observe([self.g,same,shared,unknown,branch])
        self.assertEqual(stats["family_duplicate"],2)
        self.assertEqual(stats["family_overlap"],1)
        self.assertEqual(stats["family_missing"],2)
        self.assertEqual(self.ledger.plan([self.item]),({},set()))

    def test_reversed_order_and_fork_can_support_both_old_and_new(self):
        game,new = example(2,reverse=True,branch=True)
        _,unproved = example(3)
        bank = deque()
        remember(bank,[self.item,new,unproved])
        stats = self.ledger.observe([game])
        self.assertEqual(stats["family_reinforced_win"],1)
        limits,revisit = self.ledger.plan(bank)
        self.assertEqual(set(limits),revisit)
        self.assertEqual(len(limits),2)
        self.assertEqual(set(limits.values()),{2*evidence_step(.5)})
        snapshot = BytesIO()
        torch.save(self.ledger.dump(),snapshot)
        snapshot.seek(0)
        restored = Ledger.restore(torch.load(snapshot,weights_only=True))
        self.assertEqual(restored.plan(bank),(limits,set()))
        self.assertEqual(restored.observe([game])["family_duplicate"],1)
        self.assertEqual(restored.plan(bank),(limits,set()))
        invalid = restored.dump()
        invalid["records"].append(invalid["records"][0])
        with self.assertRaises(ValueError):
            Ledger.restore(invalid)

    def test_opposition_retracts_bonus_without_reversing_the_label(self):
        game,new = example(2)
        against,other = example(3,-.5)
        bank = [self.item,new,other]
        self.ledger.observe([game])
        self.assertTrue(self.ledger.plan(bank)[0])
        self.assertEqual(self.ledger.observe([against])["family_opposed"],1)
        self.assertFalse(self.ledger.plan(bank)[0])
        conflict,_ = example(2,-.5,branch=True)
        self.assertEqual(self.ledger.observe([conflict])["family_conflict"],1)
        self.assertFalse(self.ledger.plan(bank)[0])

    def test_next_batch_revisits_prior_policy_once_without_fabricating_returns(self):
        from learner.model import Network,update
        from train import learn_every_decision
        torch.manual_seed(18)
        net = Network(16,1)
        opt = torch.optim.AdamW(net.parameters(),lr=.001)
        bank,memory = deque([self.item]),deque([self.item[0]])
        ledger = Ledger.restore(self.ledger.dump())
        args = SimpleNamespace(recheck_worlds=6,batch_size=8,updates=1)
        def learn(g):
            return learn_every_decision(net,opt,memory,[g],np.random.default_rng(2),
                                        args,bank,ledger=ledger)
        with patch("train.update",wraps=update) as step:
            game,_ = example(2,reverse=True)
            metrics = learn(game)
            self.assertEqual(metrics["covered"],1)
            self.assertEqual(metrics["preferences"],1)
            self.assertEqual(game.counts["family_revisited"],1)
            self.assertEqual([row[2] for row in step.call_args.args[2]],[1.,0.])
            self.assertEqual(len(step.call_args.kwargs["limits"]),2)
            self.assertEqual([row[2] for row in memory],[1.,1.])
            repeat,_ = example(2)
            learn(repeat)
            self.assertFalse(repeat.counts["family_revisited"])
            self.assertEqual(len(step.call_args.args[2]),1)

    def test_do_not_infer_type_from_magnitude_or_transfer_to_other_conditions(self):
        ledger = Ledger()
        win,a = example(1,.125)
        fast,b = example(2,.125,kind="tempo")
        other,c = example(3,.125)
        c[0][0][1][1,7] = .2
        ledger.observe([win,fast,other])
        self.assertEqual(ledger.plan([a,b,c]),({},set()))
        faster,d = example(4,.125,kind="tempo")
        self.assertEqual(ledger.observe([faster])["family_reinforced_tempo"],1)
        self.assertEqual(len(ledger.plan([a,b,c,d])[0]),2)
        ledger.observe([example(5,-.125)[0]])
        self.assertFalse(ledger.plan([a,b,c,d])[0])
