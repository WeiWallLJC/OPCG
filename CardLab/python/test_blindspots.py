"""Counterfactual testing of visible discrepancies must not prescribe any play."""
from unittest import TestCase
from unittest.mock import patch

import numpy as np

from learner import continuations as cont
from learner.arena import Budget, Episode
from learner.blindspots import Challenge, nominate
from learner.consequences import Position, derive
from test_counter_options import position
from test_discovery import probe


def counter(gap=0, amounts=(2000,1000), pick=1, index=0):
    v = position(gap, *amounts)
    q = probe(index, "counter", [m["kind"] for m in v["actions"]], 1.)
    q.point.position = Position((), derive({**v,"other": {}}))
    q.prior[:] = 0.
    q.prior[pick] = 1.
    return q


class Blindspots(TestCase):
    def test_nomination_uses_resource_changes_even_with_zero_policy_mass(self):
        # Paying 2000 into an equal attack, not enough even with all cards,
        # and choosing between one 2000 or two 1000 counters.
        self.assertEqual(nominate(counter())[0],(1,2))
        self.assertEqual(nominate(counter(3000))[0],(1,0))
        self.assertEqual(nominate(counter(1000,(1000,1000,2000)))[0],(1,3))
        self.assertEqual(nominate(counter(0,(1000,),pick=0))[0],(0,1))
        # This code cannot see any other seat's private observations.
        q = counter()
        q.point.history[1].append(dict(secret="hidden"))
        q.point.view["other"]["hand"] = ["hidden"]
        self.assertEqual(nominate(q),nominate(counter()))

    def test_effects_need_no_card_identity_and_no_duplicate_for_planner(self):
        q = probe(0,"effect",("select","select","select"),prefer=1.)
        facts = {m["key"]:dict(donGain=i) for i,m in enumerate(q.point.moves)}
        q.point.position = Position((),derive(dict(q.point.view,actions=q.point.moves,
                                                   choiceFacts=facts,cards={})))
        self.assertEqual(nominate(q)[0],(0,2))
        q.question = 1
        self.assertEqual(nominate(q)[0],(0,1))
        q.challenge = 2
        self.assertIsNone(nominate(q))

    def test_full_cycle_keeps_other_sources_and_uses_no_new_slots(self):
        points = [counter(), *(probe(i,phase="effect",prefer=1.) for i in range(1,12))]
        for seed in range(20):
            pairs,c = cont._explore(points, iter(range(12)),4,np.random.default_rng(seed))
            self.assertEqual(len(pairs),4)
            self.assertEqual(c["blindspot_candidates"],1)
            self.assertIsInstance(pairs[0],Challenge)
            self.assertEqual(pairs[0],(1,2))
            self.assertTrue(all(c["explore_"+k]==1 for k in ("random","confident","followup","kind")))
        points[0].prior[:] = [.1,.8,.1]
        pairs,c=cont._explore(points,range(12),4,np.random.default_rng(1))
        self.assertEqual(c["blindspot_candidates"],0)
        self.assertFalse(any(isinstance(pair,Challenge) for pair in pairs.values()))

    def test_outcome_can_support_either_hand_or_neither(self):
        game = Episode(1,0)
        top,alt,tie = [(0,14,8),(1,14,8)], [(1,14,8),(0,14,8)], [(0,14,8)]*2
        q = counter(0,(1000,),pick=0)
        pair = nominate(q)[0]
        for screen,extra in ((top,top*6),(alt,alt*6),(tie,[]),(alt,top*6)):
            check = cont.assess(screen,extra,0,7)
            cont._record(game,q,pair,screen+extra,check)
        self.assertEqual(len(game.preferences),2)
        self.assertGreater(game.preferences[0][-1],0.)
        self.assertLess(game.preferences[1][-1],0.)
        self.assertEqual(game.counts["blindspot_tested"],4)
        self.assertEqual(game.counts["blindspot_rechecked"],3)
        self.assertEqual(game.counts["blindspot_supported"],1)
        self.assertEqual(game.counts["blindspot_overturned"],1)
        self.assertEqual(game.counts["blindspot_uncertain"],2)
        self.assertTrue(all(info["blindspot"] and info["top_probability"]==1.
                            for _,_,info in game.examples))
        with self.assertRaises(ValueError):
            cont._record(game,q,pair,top,None)

    def test_control_veto_overrides_apparent_resource_saving(self):
        game = Episode(2,0,final=dict(revision=60))
        points = [counter(), *(probe(i,phase="effect",prefer=1.) for i in range(1,20))]
        seen = []
        def retest(client,chunk,*args):
            rows = []
            for _,q,pair,seeds in chunk:
                seen.append(q.index)
                screen,extra = [(1,26,8),(0,26,8)]*2, [(1,26,8),(0,26,8)]*6
                check=cont.assess(screen,extra,0,7)
                self.assertTrue(check["accepted"])
                cont._guard(check,extra,extra[1::2],0,7,"other","prior",0)
                rows.append((screen,extra,check))
            return rows
        with patch.object(cont,"_retest",side_effect=retest):
            cont.compare(None,{},None,[game],[points],["g"],
                         Budget(matched=True,rate=.2,simulations=4,recheck_worlds=6))
        self.assertEqual(len(seen),len(set(seen)))
        self.assertEqual(len(seen),4)
        self.assertEqual(game.counts["blindspot_tested"],1)
        self.assertEqual(game.counts["blindspot_overturned"],0)
        self.assertEqual(game.counts["blindspot_uncertain"],1)
        self.assertEqual(game.preferences,[])
