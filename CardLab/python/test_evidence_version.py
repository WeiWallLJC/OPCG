"""Resuming old games carries weights but cannot reinstate weak evidence."""
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import Mock

import numpy as np
import torch

from cardlab import ROOT
from learner.experience import previous, save_comparisons
from learner.storage import pack, write
from test_network import example
from train import EVIDENCE_VERSION, _pace_record, _upgrade_evidence, candidate_start, parent_identity
from train_specialist import _published, _restore_learning


class EvidenceVersion(TestCase):
    def setUp(self):
        self.args = SimpleNamespace(recheck_worlds=6,parent="learn-007",from_candidate="learn-008",
                                    search_rate=.1,simulations=4,eval_pairs=65)
        self.identity = dict(parent_identity(self.args,b"policy"),
                             schema=1,rules="r",definitions="d",decks="a:b")
        self.row = (example(3,3,13),np.array([.2,.3,.5],np.float32),-1.)
        self.pairs = save_comparisons([(self.row,(0,2,.5))])

    def old(self,version,worlds=6):
        return dict(self.identity,evidence=dict(version=version,recheck_worlds=worlds))

    def test_retired_candidate_still_loads_weights_without_reusing_labels(self):
        with TemporaryDirectory(dir=ROOT/"obj") as path:
            runs = Path(path)
            folder = runs/self.args.from_candidate
            folder.mkdir()
            weights = dict(model={"p":torch.tensor([.1])},games=30,schema=1)
            write(folder/"candidate.pt",weights)
            write(folder/"complete.json",dict(games=30,target=30,promoted=False,parent=self.args.parent))
            for version in (1,2,EVIDENCE_VERSION):
                old = self.old(version)
                write(folder/"latest.pt",dict(old,**weights,target=30,pending=0,experience=self.pairs))
                write(folder/"comparisons.pt",dict(identity=old,**self.pairs))
                loaded,info = candidate_start(runs,self.args,self.identity)
                self.assertTrue(torch.equal(loaded["model"]["p"],weights["model"]["p"]))
                retired = version in (1,2)
                self.assertEqual(info["weights_only"],retired)
                self.assertEqual(info["count"],int(not retired))
                self.assertEqual(_upgrade_evidence(loaded,self.identity),retired)
                inherited = previous(runs/"learn-009",self.identity)
                self.assertEqual(len(inherited[1]),int(not retired))
            for old in (self.old(2,7),self.old(99)):
                write(folder/"latest.pt",dict(old,**weights,target=30,pending=0,experience=self.pairs))
                with self.assertRaises(ValueError):
                    candidate_start(runs,self.args,self.identity)

    def test_upgrading_rebuilds_skip_decisions_without_weakening_setup_checks(self):
        current = dict(self.identity,plan_per_seat=2)
        old = dict(self.old(2),plan_per_seat=2)
        state = dict(binding=old,history=["old"],checks=[1],due=3)
        self.assertIsNone(_pace_record(state,current,resuming=True,upgrade=True))
        self.assertIsNone(_pace_record(None,current,resuming=True,upgrade=True))
        with self.assertRaises(ValueError):
            _pace_record(state,dict(current,plan_per_seat=1),resuming=True,upgrade=True)
        with self.assertRaises(ValueError):
            _pace_record(None,current,resuming=True,upgrade=False)
        fresh = dict(state,binding=current)
        self.assertIs(_pace_record(fresh,current,resuming=True,upgrade=False),fresh)
        self.assertEqual(_pace_record(fresh,current,resuming=False,upgrade=False),
                         dict(fresh,checks=[],due=0))
        self.assertIsNone(_pace_record(state,current,resuming=False,upgrade=False))

    def test_specialist_migration_retires_old_optimizer_and_both_label_sources(self):
        memory,bank,trials = [],[],[]
        optimizer = Mock()
        state = dict(optimizer={"t":1},memory=pack([self.row]),experience=self.pairs,trials=self.pairs)
        for old in (state,dict(state,evidence_version=1),dict(state,evidence_version=2)):
            self.assertFalse(_restore_learning(old,optimizer,memory,bank,trials))
        self.assertEqual((memory,bank,trials),([],[],[]))
        optimizer.load_state_dict.assert_not_called()
        with self.assertRaises(ValueError):
            _restore_learning(dict(state,evidence_version=99),optimizer,memory,bank,trials)
        current = dict(state,evidence_version=EVIDENCE_VERSION)
        self.assertTrue(_restore_learning(current,optimizer,memory,bank,trials))
        optimizer.load_state_dict.assert_called_once_with(state["optimizer"])
        self.assertEqual((len(memory),len(bank),len(trials)),(1,1,1))
        self.assertEqual(bank[0][1],(0,2,.5))

    def test_completed_specialist_report_and_torn_publication(self):
        with TemporaryDirectory(dir=ROOT/"obj") as path:
            folder = Path(path)
            marker = dict(run="specialist-op09-042-004",leader="OP09-042",
                          games=50,target=50,parent=self.args.parent)
            report = dict(marker,status="complete")
            preview = folder/"preview.pt"
            write(preview,marker)
            write(folder/"preview.json",dict(marker,previewSha256=sha256(preview.read_bytes()).hexdigest()))
            write(folder/"训练进度.md","人工复盘记录")
            write(folder/"progress.json",dict(report,status="evaluating"))
            self.assertFalse(_published(folder,report))
            write(folder/"progress.json",report)
            self.assertTrue(_published(folder,report))
            preview.write_bytes(b"broken")
            self.assertFalse(_published(folder,report))
