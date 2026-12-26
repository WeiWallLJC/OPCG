"""在真人复盘中验证实战 AI。可用 --case 36,77 或多次 --case r120 选择局面。"""
from __future__ import annotations

import argparse
import json
from pathlib import Path
import re
from types import SimpleNamespace

from cardlab import Client, ROOT, EngineError, ProtocolError, BatchError
from learner.foresight import Planner
from learner.opponent import Opponent
from verify_planning import _Audit


CASES = {
    36: "T5 连续出招 · 支付 5 咚发动领袖，拉爱比达",
    73: "T7 连续出招 · 从七咚主阶段接到爱比达的登场选择",
    77: "T7 旧局面接管 · 爱比达拉克洛克达尔与鹰眼",
    120: "T9 连续出招 · 条件回放（对面不阻挡、直接结算、生命收入手牌）",
    139: "T9 旧局面接管 · 不做 4000 打 5000 等无效攻击",
    110: "T8 旧局面接管 · 5000 打 7000，已经守住",
    155: "T10 旧局面接管 · 10000 打 5000，全部反击也守不住",
}
LEADER, ALVIDA, PAIR, BUGGY, ENEL = "OP09-042", "EB05-021", "ST25-003", "OP09-051", "OP15-118"


class Mismatch(Exception):
    pass


def require(ok, reason="出牌不符合"):
    if not ok:
        raise Mismatch(reason)


def history(client, replay, highest):
    """Undo exposes the next actor before we request any decision. Never
    request a seat-zero decision or reconstruct it from the judge file.
    """
    status = client.load("live", replay)
    previous = []
    try:
        require(status["revision"] > highest, "复盘长度不足")
        status = client.undo("live", status["revision"] - highest)
        while status["revision"]:
            status = client.undo("live")
            if status["actor"] == 1:
                v = client.request("decision", game="live", compact=True)
                require(v["actor"] == v["seat"] == 1, "复盘视角无效")
                previous.append(v)
    finally:
        client.drop("live")
    return previous[::-1]


def unit_ids(side, card, power=None):
    return {u["uid"] for u in side["board"] if u["id"] == card
            and (power is None or u["power"] == power)}


class Check:
    def __init__(self, client, model, previous, revision):
        self.client = client
        self.ai = Opponent(ROOT, model)
        self.planner = Planner(_Audit(client))
        for v in previous:
            if v["revision"] >= revision:
                break
            self.planner.notice(SimpleNamespace(view=v, moves=v["actions"], history=([],self.ai._history)))
            self.ai.record(v)
        self.view = client.observe("live", 1)
        require(self.view["revision"] == revision and self.view["actor"] == 1
                and self.view["me"]["leader"]["id"] == LEADER
                and self.view["other"]["leader"]["id"] == "OP15-058", "复盘局面不匹配")

    def play(self, expected):
        v = self.view
        require(v["actor"] == v["seat"] == 1, "遇到未约定的对手选择，停止")
        move, analysis = self.ai.choose(v, planner=self.planner)
        self.client.step("live", 1, v["revision"], move["key"],
                         don_ids=move.get("donIds"), analysis=analysis)
        self.ai.record(v)
        label = re.sub(r"[A-Z]+[0-9]*-[0-9]{3}", lambda m: m[0]+" "+v["cards"][m[0]]["name"],
                       move["label"])
        print(f"  r{v['revision']} {label}", flush=True)
        require(move["kind"] == expected)
        self.view = self.client.observe("live", 1)
        return move

    def defend_passively(self):
        # Submit only unconditional public responses. No query of the
        # defender's hand, counter choices, trigger or legal action list.
        for phase, kind, text in (("block","pass","不阻挡"), ("counter","resolve","直接结算"),
                                  ("trigger","take","收入手牌")):
            v = self.view
            if v["actor"] != 0 or v["phase"] != phase:
                continue
            self.client.step("live", 0, v["revision"], kind+":-1:-1:-1:0")
            print(f"  r{v['revision']} 对手假设 · {text}", flush=True)
            self.view = self.client.observe("live", 1)
        require(self.view["actor"] == 1 and self.view["phase"] == "main"
                and self.view["turn"] == 9, "遇到未约定的应对，停止")

    def deploy(self, sources, card):
        me = self.view["me"]
        move = self.play("deploy")
        slot = move["hand"]
        require(move["source"] in sources and 0 <= slot < len(me["hand"]) and me["hand"][slot] == card)
        new = unit_ids(self.view["me"],card) - unit_ids(me,card)
        require(len(new) == 1, "预期角色未登场")
        return new.pop()

    def leader(self, card):
        leader = self.view["me"]["leader"]["uid"]
        free = self.view["me"]["activeDon"]
        require(self.play("activate")["source"] == leader)
        move = self.play("discardCost")
        require(move["source"] == leader and move["cost"] == 5
                and self.view["me"]["activeDon"] == free-5)
        return self.deploy({leader},card)

    def remove(self):
        v = self.view
        targets = unit_ids(v["other"], ENEL, 10000)
        require(v["turn"] == 9 and len(targets) == 2, "未找到两只 10000 艾尼路")
        move = self.play("attack")
        require(move["source"] in unit_ids(v["me"],ALVIDA)
                and move["target"] == v["other"]["leader"]["uid"])
        silence = self.play("select")
        target = silence["target"]
        require(silence["source"] == move["source"] and target in targets)
        self.defend_passively()
        require(any(u["uid"] == target and u["silenced"] for u in self.view["other"]["board"]),
                "艾尼路效果未无效")
        source = self.leader(BUGGY)
        removal = self.play("select")
        require(removal["source"] == source and removal["target"] == target
                and target not in unit_ids(self.view["other"], ENEL), "未移除同一只艾尼路")

    def run(self, rev):
        v = self.view
        if rev == 36:
            require(v["turn"] == 5 and v["me"]["activeDon"] == 5, "五咚局面不匹配")
            self.leader(ALVIDA)
        elif rev == 73:
            require(v["turn"] == 7 and v["me"]["activeDon"] == 7, "七咚局面不匹配")
            source = self.leader(ALVIDA)
            count = self.view["me"]["handCount"]
            require(self.play("effect")["source"] == source and
                    self.view["me"]["handCount"]==count+2, "未完成爱比达抽两张")
            self.deploy({source},PAIR)
        elif rev == 77:
            require(v["turn"] == 7 and v["phase"] == "effect", "登场局面不匹配")
            self.deploy(unit_ids(v["me"],ALVIDA), PAIR)
        elif rev == 120:
            self.remove()
        elif rev == 139:
            face = v["other"]["leader"]
            require(v["turn"] == 9 and face["power"] == 5000
                    and any(m["kind"] == "attack" and m["amount"] == 4000
                    and m["target"] == face["uid"] for m in v["actions"]), "攻击局面不匹配")
            self.play("end")
        else:
            b = v.get("battle") or {}
            require(v["turn"] == (8 if rev == 110 else 10)
                    and v["phase"] == "counter" and b.get("target") == v["me"]["leader"]["uid"]
                    and (b["attackPower"],b["defensePower"]) ==
                    ((5000,7000) if rev == 110 else (10000,5000)), "防守局面不匹配")
            if rev == 155:
                require(all(m["kind"] in ("counter","resolve") for m in v["actions"])
                        and sum(v["me"]["handCounters"]) <= 5000, "可用反击已变化")
            self.play("resolve")


def main():
    import torch
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model", default="specialist-op09-042-006")
    parser.add_argument("--replay", type=Path)
    parser.add_argument("--case", action="append", metavar="REV[,REV...]")
    args = parser.parse_args()
    try:
        cases = list(dict.fromkeys(int(r.lower().removeprefix("r"))
                                   for group in args.case or [] for r in group.split(","))) or list(CASES)
        if not set(cases) <= CASES.keys():
            raise ValueError
    except ValueError:
        parser.error("可选局面为 " + ", ".join(map(str,CASES)))
    paths = [args.replay] if args.replay else list(ROOT.glob("logs/private/web-20261226T090016Z-*.json"))
    if len(paths) != 1:
        parser.error("请用 --replay 指定一份本地裁判复盘")
    torch.set_num_threads(1)
    failures = []
    try:
        replay = json.loads(paths[0].read_text(encoding="utf-8-sig"))
        with Client(timeout=90) as client:
            previous = history(client,replay,max(cases))
            for rev in cases:
                print(f"r{rev} {CASES[rev]}", flush=True)
                end = client.load("live",replay)["revision"]
                try:
                    client.undo("live",end-rev)
                    Check(client,args.model,previous,rev).run(rev)
                    print("  符合", flush=True)
                except Mismatch as exc:
                    failures.append(rev)
                    print(f"  未通过 · {exc}", flush=True)
                finally:
                    client.drop("live")
    except (OSError, ValueError, KeyError, Mismatch, EngineError, BatchError, ProtocolError) as exc:
        print(f"检查中止 · {type(exc).__name__}")
        return 2
    print(f"通过 {len(cases)-len(failures)}/{len(cases)} 个局面。每个起点分别接管，仅检查关键选择。")
    return int(bool(failures))


if __name__ == "__main__":
    raise SystemExit(main())
