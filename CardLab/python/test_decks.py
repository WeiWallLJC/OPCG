"""Public deck metadata, local editing, draft constraints and live table safety."""
import tempfile
import unittest
from collections import Counter
from itertools import combinations
from pathlib import Path

from cardlab import Client, EngineError, ROOT
from deckstore import DeckStore, EXAM_DECKS, TRAIN_DECKS, DRILL_EXAM, DRILL_PRACTICE, MARKET, PRESETS
from web import Table


class DeckTest(unittest.TestCase):
    def setUp(self):
        self.folder = Path(self.enterContext(tempfile.TemporaryDirectory(dir=ROOT / "obj")))
        self.client = self.enterContext(Client())
        self.table = Table(self.client, root=self.folder)

    def call(self, op, **kw):
        return self.table.call({"op":op, **kw})

    def test_catalog_and_save(self):
        cat = self.call("catalog")
        self.assertEqual(len(cat["cards"]),3043)
        self.assertTrue(set(cat["excluded"]).isdisjoint(cat["cards"]))
        self.assertEqual(len(cat["decks"]), len(PRESETS))
        self.assertTrue(all(d["valid"] for d in cat["decks"]))
        d = cat["decks"][0]
        deck = self.call("saveDeck",name="我的草稿",leader=d["leader"],cards=[])["deck"]
        self.assertFalse(deck["valid"])
        key = deck["id"]
        self.assertEqual(DeckStore(self.folder).load(key)["cards"], [])
        left, right = [row["id"] for row in cat["decks"][:2]]
        live = self.call("start", left=left, right=right, seed=77, first=0)
        with self.assertRaises(EngineError):
            self.call("start", left=key, right=right, seed=4, first=0)
        self.assertEqual(self.call("view"),live)
        fixed = self.call("saveDeck",id=key,name="成品",leader=d["leader"],cards=d["cards"])["deck"]
        self.assertTrue(fixed["valid"])
        game = self.call("start",left=right,right=key,seed=2,first=0)
        self.assertEqual(game["other"]["leader"]["id"],d["leader"])
        self.assertNotIn("hand",game["other"])
        self.assertNotIn("setup",game)
        self.assertEqual(self.client.replay("live")["setup"]["decks"][1]["cards"],d["cards"])
        self.assertEqual(self.call("deleteDeck",id=key),{"deleted":True})
        self.assertEqual(self.call("view"),game)
        with self.assertRaises(EngineError):
            self.call("deleteDeck",id=left)

    def test_market_and_matchups(self):
        rows = self.call("decks")["decks"]
        self.assertEqual({p.stem for p in MARKET.glob("*.deck")},set(PRESETS))
        self.assertEqual(len({d["leader"] for d in rows}),len(PRESETS))
        for row in rows:
            self.assertTrue(row["sourceUrl"].startswith("https://oplaytcg.com/en/events/"))
            self.assertEqual(len(row["cards"]),50)
            self.assertTrue(row["valid"],row["name"])
        all_pairs = []
        for schedule in (TRAIN_DECKS, EXAM_DECKS):
            pairs = [p.split(":") for p in schedule.split(",")]
            counts = Counter(k for p in pairs for k in p)
            self.assertEqual(set(counts), set(PRESETS))
            self.assertEqual(len(set(counts.values())), 1)
            all_pairs.extend(map(frozenset, pairs))
        self.assertCountEqual(all_pairs, map(frozenset, combinations(PRESETS, 2)))
        practice, exam = [set(s.replace(":",",").split(",")) for s in (DRILL_PRACTICE, DRILL_EXAM)]
        self.assertFalse(practice & exam)
        self.assertEqual(practice | exam, set(PRESETS))
        self.assertLessEqual(set(DRILL_PRACTICE.split(",")), set(TRAIN_DECKS.split(",")))
        self.assertLessEqual(set(DRILL_EXAM.split(",")), set(EXAM_DECKS.split(",")))
        for key in ("st01", "sabo", "ace"):
            with self.assertRaises(EngineError):
                DeckStore(self.folder).load(key)

    def test_limits(self):
        d = self.call("decks")["decks"][0]
        for cards in (["ST01-003"]*50, ["ST02-007"]+d["cards"][1:], d["cards"][:-1]):
            self.assertFalse(self.call("checkDeck",leader=d["leader"],cards=cards)["valid"])
        for invalid in (["P-998"], ["P-999"], ["OP01-001"], ["?"], d["cards"]+["ST01-003"]):
            with self.assertRaises(EngineError):
                self.call("saveDeck",name="非法",leader=d["leader"],cards=invalid)
        for key in ("../README", "st02", "", "a"*33, "abc/.."):
            with self.assertRaises(EngineError):
                self.call("deleteDeck",id=key)
        with self.assertRaises(EngineError):
            self.call("saveDeck",name="不能覆盖预设",id=d["id"],leader=d["leader"],cards=d["cards"])
        self.call("saveDeck",name="测试",leader=d["leader"],cards=d["cards"])
        with self.assertRaises(EngineError):
            self.call("saveDeck",name=" 测试 ",leader=d["leader"],cards=d["cards"])

if __name__ == "__main__":
    unittest.main()
