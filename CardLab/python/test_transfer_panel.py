"""Holdouts use genuinely changed hands and freeze the actual two picks."""
from copy import deepcopy
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from unittest.mock import patch

from transfer_double import _replaced
import verify_situation_transfer as verify


class TransferPanelTests(TestCase):
    def test_earlier_is_disjoint_from_last_and_public_board_must_match(self):
        view = dict(me=dict(hand=["X","Y","X"],life=1),other=dict(handCount=4))
        def swap(index):
            new = deepcopy(view)
            new["me"]["hand"][index] = "Z"
            return new
        self.assertTrue(verify._same_table(view,swap(2)))
        self.assertFalse(verify._same_table(view,swap(0),True))
        self.assertTrue(verify._same_table(view,swap(1),True))
        new = swap(1)
        new["other"]["handCount"] -= 1
        self.assertFalse(verify._same_table(view,new,True))

    def test_double_requires_two_net_changes_and_preserves_the_action_cards(self):
        def valid(first,last,pinned=frozenset()):
            return _replaced(["X","Y","Z"],[first,"Y",last],
                             {"remove":"X","add":first},{"remove":"Z","add":last},pinned)
        self.assertTrue(valid("A","A"))
        self.assertFalse(valid("Z","X"))
        self.assertFalse(valid("Z","B"))
        self.assertFalse(valid("A","B",{0}))

    def test_different_or_incomplete_evidence_is_not_a_result(self):
        win = dict(signal="terminal",direction=1)
        for b in [dict(signal="immediate",direction=1),dict(signal="none",direction=0),
                  dict(signal="terminal",direction=-1)]:
            self.assertEqual(verify._direction((win,b)),("uncertain",0))

    def test_fresh_deals_compare_actual_third_pick_and_reject_stale_inputs(self):
        old = dict(first=1,choice=-1)
        third = dict(first=2,choice=0)
        data = dict(ledger=dict(records=[(0,0,8,[9,10])]))
        panel = dict(source="source",rows=[dict(position=p,draws=[[11],[12]]) for p in "ab"])
        fixed = dict(panel=verify.digest(panel),results={
            "a":dict(old=old,new=third),"b":dict(old=old,new=old)})
        with TemporaryDirectory() as folder,patch.object(verify,"_evaluate") as run:
            def path(name):
                return Path(folder)/(name+".json")
            path("predictions").write_text(json.dumps(fixed),"utf-8")
            run.return_value = {"a":[dict(signal="terminal",direction=1,paired=32,
                                          unfinished=0,wins=[21,10],immediate=[0,0])]*2}
            verify.confirm(panel,path,data,1)
            row, = run.call_args.args[1]
            self.assertEqual(row["actual"],[third,old])
            deals = set(sum(row["draws"],[]))
            self.assertEqual(len(deals),64)
            self.assertFalse(deals.intersection(range(8,13)))
            result = json.loads(path("actual").read_text("utf-8"))
            self.assertEqual(result["counts"]["terminal_new"],1)
            self.assertEqual(result["counts"]["unchanged"],1)
            panel["rows"][0]["draws"] = [[0],[3]]
            with self.assertRaises(ValueError):
                verify.confirm(panel,path,data,1)
            run.assert_called_once()
