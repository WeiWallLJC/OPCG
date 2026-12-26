"""Visible rule inputs across self-play processes, checkpoints and old runs."""
from copy import deepcopy
from io import BytesIO
from pathlib import Path
import pickle
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest
from unittest.mock import patch

import numpy as np
import torch

from learner import drill_data
from learner.consequences import Position
from learner.distillation import distill
from learner.drills import fingerprint
from learner.effect_tokens import effect_tokens
from learner.experience import restore_comparisons, save_comparisons
from learner.features import ACTION_DIM, STATE_DIM, TOKEN_FIELDS
from learner.model import Network, infer
from learner.paired import compare_moves
from learner.printed_rules import LABELS
from learner.revisit import _replace_retested
from learner.rule_features import FACT_DIM, FIELDS, RuleInput
from learner.search import Point
from learner.storage import pack, rule_digest, unpack


def sample(n=4):
    rows = tuple(a for size,dim in ((5,STATE_DIM),(3,ACTION_DIM)) for a in
                 (np.ones((size,TOKEN_FIELDS),np.int32),np.ones((size,dim),np.float32)))
    p = Position(rows)
    pair = effect_tokens(dict(id="visible", abilities=[dict(when="played",op="sequence",
        plan=dict(steps=[dict(op="sendBottom",aim="self",maxMatchingBoard=n)]))]))
    facts = np.zeros((3,FACT_DIM),np.float32)
    facts[1,FIELDS.index("selfBottom")+len(FIELDS)] = 1.  # Intentionally known false.
    p.rules = RuleInput((pair,),np.array([0,1,0,1,0],np.int32),
                        np.array([[1,0,0],[0,1,0],[0,0,1]],np.int32),facts,
                        np.array([[1,2,0],[2,4,1]],np.int32))
    return p, np.array([.1,.2,.7],np.float32), 1.


class RuleStorage(unittest.TestCase):
    def test_printed_labels_and_missing_labels_roundtrip_in_local_order(self):
        legacy = sample()
        first,second = sample(),sample()
        bits = np.zeros((1,len(LABELS)),np.uint8)
        first[0].rules = first[0].rules._replace(printed=bits)
        second[0].rules = second[0].rules._replace(printed=1-bits)
        rows = [first,legacy,second]
        self.assertEqual(len({rule_digest(row[0].rules) for row in rows}),3)
        self.assertNotIn("printed",pack([legacy])[-1])
        buf = BytesIO()
        torch.save(pack(rows),buf)
        buf.seek(0)
        restored = unpack(torch.load(buf,map_location="cpu",weights_only=True))
        self.assertIsNone(restored[1][0].rules.printed)
        for (before,_,_),(after,_,_) in zip(rows,restored,strict=True):
            self.assertEqual(fingerprint(before),fingerprint(after))
            if before.rules.printed is not None:
                self.assertEqual(after.rules.printed.dtype,np.uint8)
                np.testing.assert_array_equal(after.rules.printed,before.rules.printed)

    def test_reject_damaged_printed_labels(self):
        row = sample()
        bits = np.zeros((1,len(LABELS)),np.uint8)
        for invalid in (bits+2,bits.astype(np.int32),bits[:0],bits[:,:-1]):
            row[0].rules = row[0].rules._replace(printed=invalid)
            with self.assertRaises(ValueError):
                pack([row])
            row[0].rules = row[0].rules._replace(printed=bits)
            data = pack([row])
            data[-1]["printed"] = torch.from_numpy(invalid)
            with self.assertRaises(ValueError):
                unpack(data)
        data = pack([row])
        data[-1]["labels"] = LABELS[::-1]
        with self.assertRaises(ValueError):
            unpack(data)

    def test_interleaved_legacy_and_enriched_samples_share_definitions(self):
        p,prior,outcome = sample()
        old = tuple(p),prior,outcome
        p.deck = p[:2]
        original = (p,prior,outcome)
        replay = [original,old,sample(),deepcopy(original),sample(3)]
        buf = BytesIO()
        torch.save(save_comparisons([(row,(0,1,.75)) for row in replay]),buf)
        buf.seek(0)
        stored = torch.load(buf,map_location="cpu",weights_only=True)
        self.assertEqual(len(stored["rows"][-2]["lengths"]),2)
        self.assertEqual(len(stored["rows"][-2]["facts"]),4)
        pairs = restore_comparisons(stored)
        restored = [r[0] for r,_ in pairs]
        self.assertIsNone(getattr(restored[1],"rules",None))
        self.assertEqual(len(pack([old])),6)
        self.assertIs(restored[0].rules.cards[0],restored[2].rules.cards[0])
        self.assertFalse(restored[0].rules.cards[0][1].flags.writeable)
        for (before,_,_),after in zip(replay,restored,strict=True):
            self.assertEqual(fingerprint(before),fingerprint(after))
        restored[2].rules.moves[0,0] = 0
        self.assertEqual(restored[0].rules.moves[0,0],1)

    def test_no_cards_and_no_targets(self):
        p,q,z = sample()
        p.rules = RuleInput((),np.zeros_like(p.rules.state),np.zeros_like(p.rules.moves),
                            np.zeros_like(p.rules.facts),np.empty((0,3),np.int32))
        (restored,_,_), = unpack(pack([(p,q,z)]))
        self.assertEqual(fingerprint(restored),fingerprint(p))

    def test_mixed_replay_preserves_nonzero_policy_and_value_readouts(self):
        p,prior,z = sample()
        rows = [(p,prior,z),(tuple(p),prior,z),sample(),sample(3)]
        with torch.random.fork_rng(devices=[]):
            torch.manual_seed(42)
            net = Network(width=16,layers=1)
            adapter = net.enable_rules()
            torch.nn.init.normal_(adapter.policy[-1].weight)
            torch.nn.init.normal_(adapter.value[-1].weight)
            before = infer(net,[r[0] for r in rows])
            after = infer(net,[r[0] for r in unpack(pack(rows))])
        self.assertFalse(np.allclose(before[0][0],before[1][0]))
        for (p,v),(q,w) in zip(before,after,strict=True):
            np.testing.assert_allclose(p,q,atol=1e-6)
            self.assertAlmostEqual(v,w,places=6)

    def test_reject_damaged_indices_schema_and_nonfinite_values(self):
        for field,idx,value in [
                ("ids",(0,0),-1), ("nums",(0,0),float("inf")), ("state",0,2),
                ("moves",(0,1),2), ("links",(0,0),3), ("links",(1,1),5),
                ("links",(0,2),2), ("facts",(0,0),float("nan")), ("active",0,3)]:
            with self.subTest(field=field,idx=idx):
                data = pack([sample()])
                data[-1][field][idx] = value
                with self.assertRaises(ValueError):
                    unpack(data)
        data = pack([sample()])
        data[-1]["fields"] = FIELDS[::-1]
        with self.assertRaises(ValueError):
            unpack(data)

    def test_worker_transport_cache_identity_and_historical_split(self):
        p = sample()[0]
        other = sample(3)[0]
        old = tuple(p)
        shifted = deepcopy(p)
        shifted.rules.links[0,1] = 1
        after = pickle.loads(pickle.dumps(p))
        self.assertEqual(rule_digest(p.rules),rule_digest(after.rules))
        def point(x):
            return Point("probe",dict(actor=0),([],[]),[dict(key=k) for k in "abc"],x)
        self.assertEqual(point(p).information_key(),point(after).information_key())
        self.assertEqual(point(p).information_key(rules=False),point(old).information_key())
        for item in [other,shifted,old]:
            self.assertNotEqual(point(p).information_key(),point(item).information_key())
            self.assertNotEqual(fingerprint(p),fingerprint(item))
            self.assertEqual(fingerprint(p,rules=False),fingerprint(item,rules=False))
            self.assertEqual(fingerprint(p)[0]&1,fingerprint(item)[0]&1)

    def test_old_comparison_cannot_reappear_as_a_fresh_distillation_test(self):
        row = sample()
        old = (tuple(row[0]),*row[1:])
        games = [SimpleNamespace(seed=i,samples=[row],preferences=[],estimates=[(0,0,1,.5,"terminal")])
                 for i in (1,2)]
        stats = distill(None,None,[(old,(0,1,.5))],games,[],[])
        self.assertEqual(stats["checked_games"],0)
        self.assertEqual(stats["attempted"],0)

    def test_retested_pair_replaces_legacy_copy_and_preserves_other_effects(self):
        row = sample()
        legacy = (tuple(row[0]),*row[1:])
        variant = sample(3)
        bank = [(legacy,(0,1,.4)),(legacy,(0,2,.4)),(variant,(1,0,.2)),(row,(0,1,.6))]
        _replace_retested(bank,[(row,(1,0,.8))])
        self.assertEqual([test for _,test in bank],[(0,2,.4),(1,0,.2),(1,0,.8)])
        self.assertIs(bank[1][0],variant)
        self.assertIs(bank[2][0],row)

    def test_two_arm_review_reindexes_rules_in_test_order(self):
        p = sample()[0]
        point = Point("probe",dict(actor=0,revision=2),([],[]),[dict(key=k) for k in "abc"],p)
        rng = SimpleNamespace(choice=lambda *a,**kw: np.array([2,1]),integers=lambda *a:1)
        client = SimpleNamespace(estimate=lambda *a,**kw:dict(estimates=[dict(key="c",wins=1),dict(key="b",wins=0)]))
        pair, _ = compare_moves(client,point,rng,1)
        np.testing.assert_array_equal(pair.rules.moves,p.rules.moves[[2,1]])
        np.testing.assert_array_equal(pair.rules.facts,p.rules.facts[[2,1]])
        np.testing.assert_array_equal(pair.rules.links,[[0,4,1],[1,2,0]])

    def test_new_referee_never_reads_the_old_window_cache(self):
        with TemporaryDirectory() as tmp, patch.object(drill_data,"ROOT",Path(tmp)), \
                patch.object(drill_data,"Client") as client:
            binary = Path(tmp)/"bin"/"Release"/"net8.0"/"CardLab.dll"
            binary.parent.mkdir(parents=True)
            worker = client.return_value.__enter__.return_value
            worker.request.return_value = dict(games=1,rows=[])
            def run():
                _,files = drill_data.materialize(Path(tmp),"practice",1,[{}],
                    SimpleNamespace(seed=0,samples=1,workers=1))
                return files[0]
            binary.write_bytes(b"fixture-before")
            old = run()
            binary.write_bytes(b"fixture-after")
            fresh = run()
            self.assertNotEqual(old,fresh)
            self.assertTrue(old.is_file())
            self.assertEqual(run(),fresh)
            self.assertEqual(worker.request.call_count,2)
