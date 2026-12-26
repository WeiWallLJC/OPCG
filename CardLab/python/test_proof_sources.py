"""Only verified comparisons get a record of the actual sampled worlds."""
import unittest
from unittest.mock import Mock, patch

import numpy as np

from learner.arena import Episode
from learner.branch_review import review
from learner.continuations import MAX_WORLDS, Probe, _record, _retest
from learner.distributed import finish
from learner.search import Point


def probe():
    view = dict(actor=0,turn=8,phase="counter",revision=7,me={},other={})
    moves = [dict(key=str(i),kind=kind) for i,kind in enumerate(("resolve","counter","counter"))]
    return Probe(Point("test",view,([],[]),moves,()),np.array([.6,.3,.1]),0,4)


class ProofSources(unittest.TestCase):
    def setUp(self):
        self.game = Episode(92,0,examples=[None]*64,final={"winner":1})
        self.draws = []
        self.outcomes = [(0,10,8),(1,10,9),(1,10,9)]
        self.enterContext(patch("learner.continuations._run",side_effect=self.play))
        self.enterContext(patch("learner.attribution.risk",return_value="conflict"))
        self.enterContext(patch("learner.arena.label",return_value="control"))

    def play(self,client,chunk,*args,**kwargs):
        results = []
        for _,_,arms,seeds in chunk:
            self.draws.extend(seeds)
            results.extend(self.outcomes[arm] for _ in seeds for arm in arms)
        if "paths" in kwargs:
            kwargs["paths"].extend([[]]*len(results))
        return results

    def test_screen_shared_control_and_extra_replication(self):
        q = probe()
        job = (self.game,q,(0,1),[11,12])
        (screen,extra,check), = _retest(None,[job],{},None,{},6,64)
        _record(self.game,q,(0,1),screen+extra,check)
        unique = tuple(dict.fromkeys(self.draws))
        self.assertEqual(len(unique),2+6+MAX_WORLDS)
        self.assertEqual(len(self.draws),2+2*(6+MAX_WORLDS))
        self.assertEqual(self.game.proof_sources,{4:unique})
        self.assertEqual(self.game.proof_kinds,{4:"win"})
        self.assertEqual(self.game.preferences,[(4,0,1,1.)])
        # A rejected retest must not reuse a previous proof.
        job = (self.game,q,(1,2),[31,32])
        (_,_,rejected), = _retest(None,[job],{},None,{},6,64)
        self.assertFalse(rejected["accepted"])
        self.assertEqual(q.proof_seeds,())

    def test_kind_tracks_the_pair_even_when_control_caps_both_margins_equally(self):
        self.outcomes[2] = (0,10,9)
        for index in (4,5):
            q = probe()
            q.index = index
            job = (self.game,q,(0,1),[11+index,21+index])
            (screen,extra,check), = _retest(None,[job],{},None,{},6,64)
            self.assertTrue(check["attribution"]["accepted"])
            _record(self.game,q,(0,1),screen+extra,check)
            self.outcomes[1] = (0,10,9)
        self.assertEqual(self.game.preferences[0][-1],self.game.preferences[1][-1])
        self.assertEqual(self.game.proof_kinds,{4:"win",5:"tempo"})

    def test_reused_screen_seed_cannot_certify_independence(self):
        q = probe()
        job = (self.game,q,(0,1),[11,11])
        (screen,extra,check), = _retest(None,[job],{},None,{},6,64)
        _record(self.game,q,(0,1),screen+extra,check)
        self.assertTrue(check["accepted"])
        self.assertEqual(self.game.preferences,[(4,0,1,1.)])
        self.assertEqual(self.game.proof_sources,{})
        self.assertEqual(self.game.proof_kinds,{})

    def test_effect_includes_fork_seed_and_preserves_alignment_across_workers(self):
        client = Mock()
        client.batch.return_value = [{},{}]
        root = probe()
        root.inspect_arm = 1
        self.outcomes[1:] = [(0,10,9)]*2
        with patch("learner.branch_review._question",return_value=(probe(),(0,1))):
            review(client,{},None,self.game,root,"test",[11,12],6,64)
        fork = client.batch.call_args.args[0][0]["seed"]
        expected = (fork,*dict.fromkeys(self.draws))
        self.assertEqual(self.game.branch_sources,[expected])
        self.assertEqual(self.game.branch_kinds,["tempo"])
        self.game.preferences = [(4,0,1,1.)]
        self.game.proof_sources = {4:(31,32)}
        self.game.proof_kinds = {4:"win"}
        old = Episode(92,0,final=self.game.final,branch_comparisons=[None])
        del old.branch_sources, old.proof_sources, old.branch_kinds, old.proof_kinds
        old.revoked_estimates = self.game.revoked_estimates = set()
        combined = finish(Episode(92,0,final=self.game.final),Mock(),[old,self.game])
        self.assertEqual(combined.proof_sources,{4:(31,32)})
        self.assertEqual(combined.proof_kinds,{4:"win"})
        self.assertEqual(combined.branch_sources,[(),expected])
        self.assertEqual(combined.branch_kinds,["","tempo"])
        self.assertEqual(len(combined.branch_comparisons),len(combined.branch_sources))
