"""Regression checks use only distinct, unlabeled actor decisions."""
import unittest
from types import SimpleNamespace

import numpy as np

from learner.consequences import Changes, Position, WIDTH
from learner.neighborhood import audit_rows, regressions
from learner.rule_features import FIELDS, FACT_DIM


def row(token,category="counter",leader=1):
    arrays = [np.zeros((n,d),t) for n in (2,3)
              for d,t in ((12,np.int32),(64,np.float32))]
    arrays[0][0,1] = leader
    arrays[0][1,1] = token
    facts = Changes(np.zeros((3,4),np.float32),np.ones(3,np.int64),
                    np.zeros((3,WIDTH),np.float32),category)
    pos = Position(arrays,facts)
    pos.rules = SimpleNamespace(facts=np.zeros((3,FACT_DIM),np.float32))
    return pos,np.array([.6,.3,.1]),1.


def known(p,index,name,value):
    j = FIELDS.index(name)
    p.rules.facts[index,j] = value
    p.rules.facts[index,j+len(FIELDS)] = 1.


class NeighborTest(unittest.TestCase):
    def test_nearby_rows_exclude_the_label_its_copies_and_repeat_observations(self):
        label = row(0)
        labels = [(label,(0,1,.5))]
        near,other,far = row(1),row(2,leader=2),row(3)
        far[0][1][0,4] = .8
        memory = [label,row(0),near,row(1),other,far]
        # A replay without the new copy metadata is still the same decision.
        label[0].copy_groups = ((0,2),)
        self.assertIs(audit_rows(memory,labels,1)[0],near)
        self.assertEqual(len(audit_rows(memory,labels)),3)
        self.assertEqual(audit_rows(memory,labels,0),[])
        with self.assertRaises(ValueError):
            audit_rows(memory,labels,-1)

    def test_rare_effect_is_checked_alongside_common_defense(self):
        labels = [(row(0),(0,1,1.))]
        effect = row(1,"main")
        known(effect[0],1,"selfBottom",True)
        memory = [effect]+[row(i) for i in range(2,90)]
        self.assertIn(id(effect),[id(x) for x in audit_rows(memory,labels,2)])

    def test_detects_visible_costs_and_ignores_improvements(self):
        rows = []
        for j,key in enumerate(("counter","ready","search","block")):
            r = row(j,key)
            r[0].facts.resources[1,j] = -1
            rows.append(r)
        for feature,resource in ((3,2),(5,0),(2,1)):
            r = row(len(rows),"main")
            r[0].facts.actions[1,feature] = 1
            r[0].facts.resources[1,resource] = -1
            rows.append(r)
        for key in ("selfBottom","deployLocked","gate","targets"):
            r = row(len(rows),"main")
            known(r[0],1,key,key in ("selfBottom","deployLocked"))
            known(r[0],1,"payDon",.5)
            rows.append(r)
        before = [np.array([.8,.1,.1])]*len(rows)
        after = [np.array([.1,.8,.1])]*len(rows)
        self.assertEqual(len(audit_rows(rows,[])),len(rows))
        self.assertEqual(regressions(rows,before,after),dict.fromkeys((
            "counter","ready","search","block","attack","emptyTargets","attach",
            "selfBottom","deployLocked","gate","fee"),1))
        self.assertEqual(regressions(rows,after,before),{})
        with self.assertRaises(ValueError):
            regressions(rows,before[:-1],after)

    def test_follows_grouped_top_without_blocking_valid_tactical_choices(self):
        r = row(1)
        p = r[0]
        p.copy_groups = ((0,2),)
        p.facts.resources[1,0] = -1
        split,other = [np.array([.3,.4,.3])],[np.array([.1,.8,.1])]
        self.assertEqual(regressions([r],split,other),{"counter":1})
        p.facts.groups[0] = p.facts.groups[2] = 0
        # Spending a card to change whether a hit lands is a valid trade.
        self.assertEqual(regressions([r],split,other),{})
        self.assertEqual(regressions([r],split,[np.array([.1,.1,.8])]),{})
        free = row(2,"main")
        self.assertEqual(regressions([free],[np.array([.9,.1,0.])],other),{})
