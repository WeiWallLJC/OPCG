"""Direction and safety boundaries for grouping actor-visible decisions."""
from types import SimpleNamespace
import unittest

import numpy as np

from learner.consequences import Changes, Position, WIDTH
from learner.families import classify
from learner.features import _tag


def fixture():
    si = np.zeros((6,12),np.int32)
    sf = np.zeros((6,64),np.float32)
    ai = np.zeros((2,12),np.int32)
    af = np.zeros((2,64),np.float32)
    for i,zone in enumerate(("context","context","leader","leader","board","hand")):
        si[i,0] = _tag("zone",zone)
    si[:,1] = [12,15,12,15,90,99]
    sf[:,0] = [1,-1,1,-1,1,1]
    sf[2:5,4] = np.array([1,-1,2])/7
    sf[0,7] = .2
    ai[:,0] = [_tag("action",k) for k in ("attack","end")]
    ai[0,1:3] = [90,15]
    af[0,6:8] = [-1/7,2/7]
    af[0,46:48] = 1
    features = np.zeros((2,WIDTH),np.float32)
    features[0,6:8] = 1
    facts = Changes(np.zeros((2,4)),np.zeros(2),features,"main")
    p = Position((si,sf,ai,af),facts,(si[5:],sf[5:]))
    p.rules = SimpleNamespace(facts=np.zeros((2,34)),links=[])
    return p


class Families(unittest.TestCase):
    def test_direction_and_transfer(self):
        p = fixture()
        k,sign = classify(p,0,1)
        self.assertEqual(classify(p,1,0),(k,-sign))
        p[0][[1,3],1] = p[2][0,2] = 55
        self.assertEqual(classify(p,0,1),(k,sign))
        for array,row,col in ((p[1],1,7),(p[1],1,14),(p[1],4,32),
                              (p[3],0,0),(p.facts.actions,0,9),(p[3],0,35)):
            array[row,col] = 1
            self.assertNotEqual(classify(p,0,1)[0],k)
            array[row,col] = 0

    def test_specific_effects_and_deck(self):
        p = fixture()
        p[2][:,0] = _tag("action","deploy")
        p[2][:,3] = [99,52]
        k,sign = classify(p,0,1)
        self.assertEqual(classify(p,1,0),(k,-sign))
        p[3][:,4] = [.3,.7]
        p[1][5,2] = .8
        self.assertEqual(classify(p,0,1),(k,sign))
        for array,row,col in ((p[1],5,3),(p[1],4,36),(p.rules.facts,0,4),
                              (p[3],1,39),(p.facts.groups,1,None)):
            array[row,col] = 1
            self.assertNotEqual(classify(p,0,1)[0],k)
            array[row,col] = 0
        p.rules.links = [(0,4,1)]
        self.assertNotEqual(classify(p,0,1)[0],k)

    def test_skip_copies_and_ambiguous_groups(self):
        p = fixture()
        p[2][1] = p[2][0]
        p[3][1] = p[3][0]
        p.facts.actions[1] = p.facts.actions[0]
        p[3][1,4] = .5
        self.assertIsNone(classify(p,0,1))
        p[3][1,2] = .4
        self.assertIsNone(classify(p,0,1))


if __name__ == "__main__":
    unittest.main()
