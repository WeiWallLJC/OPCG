"""Separate learning on the two tested moves from changes to the top legal pick."""
from __future__ import annotations

from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import numpy as np
import torch

from learner.experience import (alignment, alignment_details, previous, priority_review,
                                restore_comparisons, save_comparisons)
from learner.features import ACTION_DIM, STATE_DIM, TOKEN_FIELDS
from learner.model import Network
from learner.storage import write


def example(prior, test=(0,1,1.)):
    rows = (np.zeros((1,TOKEN_FIELDS),np.int32),np.zeros((1,STATE_DIM),np.float32),
            np.zeros((len(prior),TOKEN_FIELDS),np.int32),np.zeros((len(prior),ACTION_DIM),np.float32))
    return (rows,np.asarray(prior,dtype=np.float32),1.),test


class AlignmentTests(unittest.TestCase):
    def compare(self, parent, prior, trained):
        # Exercise both orientations of the same comparison.
        bank = [example(p, (1,0,-.5) if i%2 else (0,1,.5)) for i,p in enumerate(prior)]
        trained_net = object()
        def predict(net, positions):
            raw = trained if net is trained_net else parent
            self.assertEqual(len(positions), len(raw))
            return [(np.array(row),0.) for row in raw]
        with patch("learner.model.Network"), patch("learner.model.infer",side_effect=predict):
            result = alignment_details(bank,{},trained_net)
            legacy = alignment(bank,{},trained_net)
        self.assertEqual(legacy,{k:result[k] for k in ("total","before","after","gained","lost")})
        return result

    def test_pair_preference_does_not_imply_a_better_top_pick(self):
        parent = [[.1,.7,.1,.1],[.7,.1,.1,.1],[.1,.6,.2,.1],
                  [.2,.1,.6,.1],[.1,.2,.6,.1],[.3,.3,.3,.1]]
        prior = [[.1,.6,.2,.1],[.15,.6,.2,.05],[.2,.6,.15,.05],
                 [.4,.1,.3,.2],[.2,.1,.6,.1],[.1,.2,.6,.1]]
        trained = [[.7,.1,.12,.08],[.18,.42,.3,.1],[.2,.1,.6,.1],
                   [.4,.2,.3,.1],[.1,.1,.2,.6],[.3,.3,.2,.2]]
        r = self.compare(parent,prior,trained)
        self.assertEqual([r[k] for k in ("total","before","after","gained","lost")],[6,2,3,2,1])
        self.assertEqual(r["parent"],dict(pair_win=2,pair_tie=1,pair_loss=3,
                                          top_win=2,top_loss=2,top_other=2))
        self.assertEqual(r["prior"],dict(pair_win=2,pair_tie=0,pair_loss=4,
                                         top_win=1,top_loss=3,top_other=2))
        self.assertEqual(r["trained"],dict(pair_win=3,pair_tie=2,pair_loss=1,
                                           top_win=3,top_loss=1,top_other=2))
        self.assertEqual(r["from_parent"],dict(changed=5,improved=1,regressed=1,to_other=1,
                                               from_other=1,other_to_other=1))
        self.assertEqual(r["from_prior"],dict(changed=4,improved=1,regressed=0,to_other=1,
                                              from_other=1,other_to_other=1))
        self.assertEqual(r["prior_challenges"],dict(total=3,toward=3,away=0,unchanged=0,
                                                    undefined=0,switched=1,stayed=1,other=1))

    def test_share_is_conditional_and_handles_untested_mass_and_underflow(self):
        prior = [[.2,.6,.1,.1]]*4
        trained = [[.1,.3,.4,.2],[.1,.65,.13,.12],[0,0,.6,.4],[.2500001,.7499999,0,0]]
        result = self.compare(prior,prior,trained)
        self.assertEqual(result["prior_challenges"],dict(total=4,toward=0,away=1,unchanged=2,
                                                         undefined=1,switched=0,stayed=2,other=2))

    def test_review_ranks_conflicts_only_and_keeps_original_samples(self):
        bank = [example([.4,.5,.1],(0,1,d)) for d in (1.,.5,-1.,1.,1.,.125)]
        trained = [[.2,.8,0],[0,1,0],[.75,.25,0],[.1,.2,.7],[.6,.4,0],[.1,.9,0]]
        with patch("learner.model.infer",return_value=[(np.array(x),0.) for x in trained]):
            ordered = priority_review(bank,None)
            self.assertEqual(list(map(id,ordered)),[id(bank[i]) for i in (0,2,1,5)])
            self.assertEqual(list(map(id,priority_review(bank,None,2))),list(map(id,ordered[:2])))
        self.assertEqual(priority_review(bank,None,0),[])
        with self.assertRaises(ValueError):
            priority_review(bank,None,-1)

    def test_model_inspection_does_not_change_rng_or_weights(self):
        threads = torch.get_num_threads()
        self.addCleanup(torch.set_num_threads,threads)
        torch.set_num_threads(1)
        net = Network()
        net.enable_basics()
        bank = [example([.1,.8,.1]) for _ in range(33)]
        state = torch.get_rng_state()
        before = {k:v.clone() for k,v in net.state_dict().items()}
        result = alignment_details(restore_comparisons(save_comparisons(bank)),before,net)
        self.assertEqual(result["total"],33)
        self.assertEqual(result["parent"],result["trained"])
        self.assertEqual(result["from_parent"]["changed"],0)
        self.assertTrue(net.training)
        self.assertTrue(torch.equal(state,torch.get_rng_state()))
        for key, param in net.state_dict().items():
            torch.testing.assert_close(param,before[key])

    def test_previous_excludes_weaker_evidence_even_with_identical_weights(self):
        with TemporaryDirectory() as temp:
            root = Path(temp)
            identity = dict(format=4,rules="r",schema="s",definitions="d",parent="basics-000",
                            parent_sha256="p",comparisons=[.1,4],evidence=dict(version=1,recheck_worlds=4))
            data = save_comparisons([example([.6,.3,.1])])
            for i,changes in enumerate((dict(format=3),dict(evidence=None),dict(comparisons=[.1,2]),
                                        dict(evidence=dict(version=1,recheck_worlds=1)),
                                        dict(comparisons=[.2,4]))):
                folder = root/f"learn-{i:03d}"
                folder.mkdir()
                write(folder/"comparisons.pt",dict(identity={**identity,**changes},**data))
                write(folder/"complete.json",dict(parent=identity["parent"],games=4,target=4,promoted=False))
                candidate,bank = previous(root/"learn-005",identity)
                if i < 4:
                    self.assertEqual((candidate,bank),(None,[]))
                else:
                    self.assertEqual((candidate,len(bank)),("learn-004",1))


if __name__ == "__main__":
    unittest.main()
