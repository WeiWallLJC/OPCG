"""Independent practice evidence survives restart but never enters from an exam."""
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

from cardlab import ROOT
from learner.experience import previous, save_comparisons
from learner.storage import write
from train import EVIDENCE_VERSION, learn
from train_specialist import _load_ledger, _previous_ledger, _seeds


class LedgerResume(TestCase):
    def setUp(self):
        tmp = TemporaryDirectory(dir=ROOT/"obj")
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.folder = self.root/"specialist-op09-042-012"
        self.identity = dict(parent="learn-001",leader="OP09-042",format=1,digest="p",
                             practice="decks",exam="holdout",deck_schema=1,odds_schema=1,
                             budget=dict(recheck_worlds=6),run=self.folder.name,target=50)

    def save(self,n,status="complete",version=EVIDENCE_VERSION,**kwargs):
        folder = self.root/f"specialist-op09-042-{n:03}"
        folder.mkdir()
        identity = dict(self.identity,run=folder.name,**kwargs)
        data = dict(identity=identity,ledger=dict(seeds=[n]),evidence_version=version,
                    report=dict(identity,games=50,status=status))
        write(folder/"checkpoint.pt",data)
        return data

    def test_newest_compatible_completed_only(self):
        self.save(1)
        self.save(2)
        self.save(3,digest="other")
        self.save(4,practice="changed")
        self.save(5,budget=dict(recheck_worlds=3))
        self.save(6,status="training")
        self.save(7,version=EVIDENCE_VERSION-1)
        self.save(13)
        self.assertEqual(_previous_ledger(self.folder,self.identity),
                         ("specialist-op09-042-002",dict(seeds=[2])))

    def test_same_run_resume_does_not_mix_sources(self):
        self.save(1)
        saved = self.save(12)
        module = SimpleNamespace(Ledger=SimpleNamespace(restore=lambda x:x))
        with patch.dict("sys.modules",{"learner.accumulation":module}):
            self.assertEqual(_load_ledger(self.folder,self.identity,saved),(None,dict(seeds=[12])))
            saved["evidence_version"] -= 1
            self.assertEqual(_load_ledger(self.folder,self.identity,saved),(None,None))

    def test_practice_seeds_vary_but_exam_repeats(self):
        first,second = (_seeds(f"specialist-op09-042-{i}",None,{}) for i in ("001","002"))
        self.assertNotEqual(first[0],second[0])
        self.assertEqual(first[1],second[1])
        self.assertEqual(_seeds(self.folder.name,None,dict(identity=dict(seed=77))),(77,77))
        self.assertEqual(_seeds(self.folder.name,22,{}),(22,22))

    def test_previous_and_learning(self):
        folder = self.root/"learn-002"
        folder.mkdir()
        identity = dict(format=1,rules=2,schema=3,definitions=4,parent="learn-001",
                        parent_sha256="abc",evidence=dict(version=EVIDENCE_VERSION))
        write(folder/"complete.json",dict(parent="learn-001",promoted=False,games=1,target=1))
        for payload in (None,dict(seeds=[13])):
            data = dict(identity=identity,**save_comparisons([]))
            if payload:
                data["ledger"] = payload
            write(folder/"comparisons.pt",data)
            self.assertEqual(previous(self.root/"learn-003",identity,schedule=True,ledger=True),
                             ("learn-002",[],None,payload))
        with patch("train.learn_every_decision") as run:
            learn(None,None,None,[SimpleNamespace(samples=[1])],None,SimpleNamespace(parent=True),ledger=self)
            self.assertIs(run.call_args.kwargs["ledger"],self)
