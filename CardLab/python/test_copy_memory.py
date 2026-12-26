"""Identical copies must be counted the same in play and in saved comparisons."""
from copy import deepcopy
from io import BytesIO
from types import SimpleNamespace
import unittest

import numpy as np
import torch

from learner.consequences import Position
from learner.drills import fingerprint
from learner.experience import restore_comparisons, save_comparisons
from learner.features import TOKEN_FIELDS, STATE_DIM, ACTION_DIM
from learner.paired import compare_moves
from learner.search import Point
from learner.selection import copy_groups, preferred, subset_copy_groups
from learner.storage import pack, unpack
from learner.turn_head import compact


def scene():
    actions = [dict(kind="end",key="end")] + [
        dict(kind="deploy",source=2,hand=i,key=f"deploy{i}") for i in range(3)]
    view = dict(actor=0,revision=2,me={"hand":["A","B","A"]},actions=actions)
    pos = Position((np.zeros((2,TOKEN_FIELDS),np.int32),np.zeros((2,STATE_DIM),np.float32),
                    np.ones((4,TOKEN_FIELDS),np.int32),np.zeros((4,ACTION_DIM),np.float32)))
    pos.copy_groups = copy_groups(view)
    return Point("probe",view,([],[]),actions,pos)


class CopyMemory(unittest.TestCase):
    def test_preserve_selected_card_across_windows_and_old_snapshots(self):
        q = scene()
        prior = np.array([.4,.23,.14,.23],np.float32)
        old = (tuple(q.position),prior,1.)
        group = (q.position,prior,-1.)
        self.assertEqual(preferred(prior,old[0]),0)
        self.assertEqual(preferred(prior,q.position),1)
        self.assertEqual(preferred(prior,compact(q.position)),1)
        self.assertEqual(len(pack([old])),6)
        samples = [(old,(0,1,-.2)),(group,(1,2,.2)),(old,(1,3,-.2))]
        buf = BytesIO()
        torch.save(save_comparisons(samples),buf)
        buf.seek(0)
        loaded = restore_comparisons(torch.load(buf,weights_only=True))
        self.assertEqual([preferred(y,p) for (p,y,_),_ in loaded],[0,1,0])
        for ((p,_,_),test),((restored,_,_),label) in zip(samples,loaded,strict=True):
            self.assertEqual(test,label)
            self.assertEqual(fingerprint(p),fingerprint(restored))

    def test_copy_aware_position_keys_keep_original_split_and_seeds(self):
        q = scene()
        old = deepcopy(q)
        del old.position.copy_groups
        self.assertNotEqual(q.information_key(),old.information_key())
        self.assertNotEqual(fingerprint(q.position),fingerprint(old.position))
        self.assertEqual(q.information_key(rules=False),old.information_key(rules=False))
        self.assertEqual(fingerprint(q.position,rules=False),fingerprint(old.position))
        self.assertEqual(fingerprint(q.position,copies=False),fingerprint(old.position))
        self.assertEqual(fingerprint(q.position)[0] & 1,fingerprint(old.position)[0] & 1)

    def test_move_subset_retains_only_complete_surviving_groups(self):
        p = SimpleNamespace(copy_groups=((1,3,4),(0,2),(5,6)))
        self.assertEqual(subset_copy_groups(p,[6,5,1,2,4]),((0,1),(2,4)))
        self.assertEqual(subset_copy_groups(p,[4,0,6]),())

    def test_comparison_never_chooses_two_copies_as_different_arms(self):
        q = scene()
        def choice(indices,*args,**kwargs):
            self.assertEqual(indices,[0,1,2])
            return np.array([2,1])
        rng = SimpleNamespace(choice=choice,integers=lambda *args:42)
        def estimate(*args,**kwargs):
            self.assertEqual(kwargs["keys"],["deploy1","deploy0"])
            return dict(estimates=[dict(key=k,wins=0) for k in kwargs["keys"]])
        pos,_ = compare_moves(SimpleNamespace(estimate=estimate),q,rng,2)
        self.assertEqual(pos.copy_groups,())

    def test_invalid_saved_group_cannot_change_choices(self):
        p = scene().position
        row = (p,np.full(4,.25,np.float32),1.)
        for invalid in (((0,),),((True,2),),((1,-1),),((1,4),),((1,1),),((0,1),(0,2))):
            data = pack([row])
            data[-1]["rows"] = [(0,invalid)]
            with self.assertRaises(ValueError):
                unpack(data)
        for invalid in [[(0,((0,1),)),(0,((1,2),))],[(1,((1,2),))],[(False,((1,2),))]]:
            data = pack([row])
            data[-1]["rows"] = invalid
            with self.assertRaises(ValueError):
                unpack(data)


if __name__=="__main__":
    unittest.main()
