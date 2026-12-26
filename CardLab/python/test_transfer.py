"""The transfer panel never selects a position on candidate outcomes."""
import json
import unittest
from unittest.mock import patch

import numpy as np

from deckstore import EXAM_DECKS, PRESETS, TRAIN_DECKS
from learner.features import _tag
import verify_transfer as transfer


def position(i):
    return (np.array([[i,0,_tag("phase","effect")]],np.int32),np.zeros((1,1)),
            np.array([[51],[17]],np.int32),np.zeros((2,1)))


class Transfer(unittest.TestCase):
    def test_schedule_is_disjoint_and_deterministic(self):
        excluded = {transfer._leader(k) for p in TRAIN_DECKS.split(",")[:3] for k in p.split(":")}
        used = {0,1,2**31-1}
        rows = transfer._schedule(excluded,used,2**31-1,None)
        self.assertEqual(rows,transfer._schedule(excluded,used,2**31-1,None))
        decks = {k for left,right,*_ in rows for k in (left,right)}
        self.assertEqual(decks,{k for k in PRESETS if transfer._leader(k) not in excluded})
        self.assertTrue(all(f"{a}:{b}" in EXAM_DECKS.split(",") for a,b,*_ in rows))
        seeds = [x for _,_,a,b,_ in rows for x in (a,b)]
        self.assertEqual(len(seeds),len(set(seeds)))
        self.assertTrue(used.isdisjoint(seeds))

    def test_reject_missing_or_inconsistent_exclusions(self):
        for leaders,seeds in (([],[1]),(["OP17-039"],[]),(["n/a"],[5]),
                              (list(PRESETS),[1]),(["meta-op17-039"],[True])):
            with self.assertRaises(ValueError):
                transfer.verify(None,None,None,trained_leaders=leaders,training_seeds=seeds)

    def test_only_old_net_drives_panel_no_search_and_swapped_duels(self):
        old, new = object(),object()
        def scores(net, batch):
            prior = [.95,.05] if net is old else [.25,.75]
            return [(np.array(prior),0.) for _ in batch]

        def play(client, setup, games, predict, *, reference, budget):
            self.assertEqual((budget.rate,budget.plan_per_seat,budget.greedy),(0.,0,True))
            if len(games)==1:
                # Duplicate observations contribute only once.
                for controller in (predict,reference):
                    self.assertEqual(controller([position(1)])[0][0].argmax(),0)
                games[0].final = dict(winner=1)
                return
            self.assertEqual([g.candidate for g in games],[0,1])
            self.assertEqual((games[0].seed,games[0].first),(games[1].seed,games[1].first))
            self.assertEqual(predict([position(2)])[0][0].argmax(),1)
            self.assertEqual(reference([position(3)])[0][0].argmax(),0)
            for g in games:
                g.final = dict(winner=g.candidate)

        with patch.object(transfer,"play",play), patch.object(transfer,"infer",scores), \
             patch.object(transfer.DeckStore,"setup",return_value={}):
            report = transfer.verify(None,old,new,trained_leaders=["OP17-039","meta-op08-058"],
                                     training_seeds=[1,2],seed=1,pairs=1)
        self.assertNotIn("promote",report["result"])
        self.assertEqual(report["result"]["wins"],2)
        self.assertEqual(report["cases"][0]["won_by_seat"],[True,True])
        self.assertEqual(report["cases"][0]["panel_seed"],3)
        self.assertEqual(report["cases"][0]["seed"],4)
        for key in ("positions","changed","followup_changed","confident_changed","changed_kind"):
            self.assertEqual(report["decisions"][key],1)
        self.assertAlmostEqual(report["decisions"]["mean_variation"],.7)
        json.dumps(report,allow_nan=False)


if __name__ == "__main__":
    unittest.main()
