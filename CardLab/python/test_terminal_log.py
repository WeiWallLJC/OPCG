"""Post-game records stay out of training and distinguish a preview from a result."""
from collections import Counter
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import Mock, patch

import numpy as np

from cardlab import Client, ROOT
from deckstore import DeckStore
from learner.arena import Budget, Episode, play
from learner.search import Point, alternatives, policy_moves
from learner.terminal_log import TerminalTrace, archive
from learner.summary import _endings


def view(revision, actor, life=(0, 5), preview=False):
    sides = [dict(seat=i, leader={"id":str(i), "uid":i}, board=[], life=n)
             for i,n in enumerate(life)]
    sides[actor].update(handCounters=[1000,0], activeDon=1)
    choices = [dict(kind=k, key=k, label=k) for k in ("pass","block")]
    return dict(revision=revision, actor=actor, turn=12, phase="block", actions=choices,
                me=sides[actor], other=sides[1-actor],
                battle=dict(attacker=1-actor,target=actor,attackPower=5000,defensePower=5000),
                choiceFacts={"block":dict(terminalReason="blockWin",terminalOutcome=-1)} if preview else {})


def point(name, v, *args):
    moves, indices = policy_moves(v)
    return Point(name, v, ([],[]), moves, (), indices)


def end(reason="blockWin"):
    return dict(turn=12, actor=-1, revision=3, winner=0, reason=reason)


class TerminalTests(unittest.TestCase):
    def test_report_separates_earlier_games_from_audited_games(self):
        counts = dict(end_blockWin=4, terminal_audited_games=16,
                      block_win_previews=2, terminal_filtered=3, terminal_forced=3,
                      special_replays=2)
        text = "\n".join(_endings(counts, 2000))
        self.assertIn("4 局由阻挡触发特殊胜利", text)
        self.assertIn("第 1,985 局起", text)
        self.assertIn("2 局出现", text)
        self.assertIn("0 局实际因阻挡判负", text)
        self.assertIn("3 次只剩一种走法", text)
        self.assertNotIn("已核查", "\n".join(_endings({"end_blockWin":4},1984)))

    def test_real_result_versus_preview_and_single_choice(self):
        c = Mock()
        trace = TerminalTrace()
        start = view(0,0,(1,5))
        first = view(1,1,preview=True)
        first["events"] = [dict(text="damage"),dict(text="private",audience=1)]
        trace.record(c,point("g",start),first,0,None)
        next_view = view(2,0)
        trace.record(c,point("g",first),next_view,0,None)
        c.observe.assert_not_called()
        c.observe.return_value = view(3,0)
        record = trace.record(c,point("g",next_view),end("damage"),0,None)
        self.assertEqual(record["previewReasons"],["blockWin"])
        self.assertEqual(record["lifeHistory"][0]["life"],[0,5])
        self.assertEqual(record["lifeHistory"][0]["events"],["damage"])
        saved, last = record["decisions"]
        self.assertEqual(saved["selection"],"ruleOnly")
        self.assertIsNone(saved["policyTop"])
        self.assertFalse(saved["legal"][1]["considered"])
        self.assertEqual(saved["legal"][1]["terminalOutcome"],-1)
        self.assertTrue(saved["ordinaryCounter"]["exceedsAtShownPower"])
        self.assertFalse(saved["endedGame"])
        self.assertEqual(last["actualReason"],"damage")
        self.assertEqual(record["result"]["reason"],"damage")
        with TemporaryDirectory(dir=ROOT/"obj") as tmp:
            counts = Counter()
            game = Episode(8,0,terminal_audit=record,final=end("damage"),log=dict(steps=[]))
            archive(Path(tmp),8,game,counts)
            self.assertEqual(counts["block_win_actual"],0)
            self.assertEqual(counts["block_win_previews"],1)
            self.assertEqual(counts["special_replays"],1)
        self.assertIsNone(TerminalTrace().record(c,point("g",next_view),end("damage"),0,None))
        c.observe.assert_called_once_with("g",-1)

    def test_batched_self_play_and_evaluation(self):
        c = Mock()
        v = view(2,1)
        c.batch.side_effect = [[{}],[v],[end()],[{}]]
        c.observe.return_value = view(3,0)
        c.replay.return_value = {"steps":[{"key":"block"}]}
        policy = lambda _: [(np.array([.55,.45]),0.)]
        episode = Episode(12,0)
        episode.rng = Mock()
        episode.rng.choice.return_value = 1
        episode.rng.random.return_value = 1
        with patch("learner.arena.Point.make",side_effect=point):
            play(c,{"cards":[]},[episode],policy,budget=Budget(rate=0))
            self.assertEqual(episode.log,c.replay.return_value)
            choice, = episode.terminal_audit["decisions"]
            self.assertEqual(choice["policyTop"],0)
            self.assertEqual(choice["chosen"],1)
            self.assertEqual(choice["selection"],"sampled")
            self.assertAlmostEqual(choice["considered"][1]["sampleProbability"],.96*.45+.02)
            self.assertEqual(choice["actualReason"],"blockWin")
            self.assertEqual(episode.terminal_audit["leaders"],["0","1"])
            c.reset_mock()
            c.batch.side_effect = [[{}],[v],[end()],[{}]]
            exam = Episode(12,0,candidate=0)
            play(c,{"cards":[]},[exam],policy,reference=policy)
            c.observe.assert_not_called()
            c.replay.assert_not_called()
            self.assertIsNone(exam.terminal_audit)

    def test_full_judge_replay_and_restart(self):
        # A fixed sequence of legal actions, not an example from training. Blackbeard
        # attacks each turn, Law takes the hits, then plays Roger and swings.
        with Client() as c, TemporaryDirectory(dir=ROOT/"obj") as tmp:
            setup = DeckStore().setup(c,"meta-op14-001","meta-op09-081")
            g = Episode(18,1)
            c.new("record",g.seed,g.first,setup)
            v = c.request("decision",game="record",compact=True)
            trace = TerminalTrace()
            for _ in range(120):
                me, enemy = v["me"], v["other"]
                # The simulator still allows a human to block. Force the old
                # losing action to confirm this archive can replay that case.
                moves = alternatives(v)
                p = Point("record",v,([],[]),moves,())
                def find(kind):
                    return next((m for m in moves if m["kind"]==kind),None)
                def attack():
                    return next((m for m in moves if m["kind"]=="attack" and
                                 m["source"]==me["leader"]["uid"] and
                                 m["target"]==enemy["leader"]["uid"]),None)
                pick = None
                if v["phase"]=="main":
                    if v["actor"]==1:
                        if enemy["life"]:
                            pick = attack()
                        if not pick and not me["board"]:
                            pick = next((m for m in moves if m["kind"]=="play" and
                                         me["hand"][m["hand"]]=="OP09-093"),None)
                    elif not me["life"]:
                        if any(u["id"]=="OP09-118" for u in me["board"]):
                            pick = attack()
                        else:
                            pick = next((m for m in moves if m["kind"]=="play" and
                                         me["hand"][m["hand"]]=="OP09-118"),None)
                elif v["actor"]==1 and any(u["id"]=="OP09-118" for u in enemy["board"]):
                    pick = find("block")
                pick = (pick or find("keep") or find("end") or find("pass") or find("resolve")
                        or find("take") or find("skip") or moves[0])
                index = moves.index(pick)
                v, = c.batch([p.step(index)])
                audit = trace.record(c,p,v,index,None)
                if v["actor"]==-1:
                    break
            self.assertEqual(v.get("reason"),"blockWin")
            self.assertEqual(audit["leaders"],["OP14-001","OP09-081"])
            self.assertEqual([x["life"] for x in audit["lifeHistory"]],
                             [[n,5] for n in range(5,-1,-1)])
            g.final, g.log, g.terminal_audit = v, c.replay("record"), audit
            root = Path(tmp)
            for _ in range(2):
                counts = Counter()
                archive(root,42,g,counts)
                self.assertEqual(counts["special_replays"],1)
                self.assertEqual(counts["block_win_actual"],1)
            replay, = root.rglob("复盘.json")
            restored = c.load("loaded",json.loads(replay.read_text(encoding="utf-8")))
            self.assertEqual(restored["reason"],"blockWin")
            saved, = root.rglob("核查.json")
            self.assertEqual(json.loads(saved.read_text("utf-8"))["game"],42)
            g.terminal_audit["note"] += "补测"
            archive(root,42,g,Counter())
            self.assertEqual(len(list(root.rglob("复盘.json"))),2)


if __name__ == "__main__":
    unittest.main()
