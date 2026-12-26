"""Frozen-model comparison on other deck lists. This command never updates weights."""
from __future__ import annotations

import argparse
from io import BytesIO
import re

import torch

from cardlab import Client, ROOT
from deckstore import DRILL_EXAM, DeckStore
from learner.arena import Episode, Budget, paired_result
from learner.features import SCHEMA
from learner.model import Network
from learner.storage import write
from learner.workers import workers
from train import pairings, schedule


def compare(folder, decks, pairs, processes):
    saved = torch.load(BytesIO((folder/"latest.pt").read_bytes()), map_location="cpu", weights_only=True)
    if saved["schema"] != SCHEMA:
        raise ValueError("特征版本不一致")
    torch.manual_seed(saved["seed"])
    initial = Network().state_dict()
    with Client() as client:
        if saved["rules"] != client.info()["rules"]:
            raise ValueError("源模型与当前模拟器规则不匹配")
        setups, labels, ids = pairings(client, DeckStore(), decks)
    used = set(re.split("[,:]", saved["decks"]))
    unseen = used.isdisjoint(re.split("[,:]", ids))
    total = pairs*len(setups)
    if total > 10000:
        raise ValueError("验证规模过大")
    rounds = [[] for _ in setups]
    with workers(processes) as execute:
        for start in range(0, total, 2*processes):
            groups = []
            for n in range(start, min(total, start+2*processes), 2):
                episodes = [Episode(2_050_000_000+i, i%2, seat)
                            for i in range(n, n+2) for seat in (0, 1)]
                groups.append((n//pairs, episodes))
            rows = schedule(execute, setups, groups, saved["model"], initial, Budget(), False)
            for i, (index, _) in enumerate(groups):
                rounds[index].extend(rows[4*i:4*i+4])
    result = paired_result([game for group in rounds for game in group])
    note = "选用的卡组 ID 均未参加该任务的训练。" if unseen else "部分卡组参加过该任务的训练。"
    lines = ["# 换卡组验证", "", f"对比 {saved['games']} 局后的模型与初始网络。{note}"
             "不同构筑仍可能共用单卡。模型交换座位，组内发牌和先手相同。每一盘双方都按各自网络的概率出牌，关闭推演。", "",
             "| 对阵 | 胜 | 负 | 两局全胜 | 各赢一局 | 两局全负 |",
             "|---|---:|---:|---:|---:|---:|"]
    def add(name, row):
        name = name.replace("|", "｜").replace("<", "＜")
        lines.append(f"| {name} | {row['wins']} | {2*row['pairs']-row['wins']} | "
                     f"{row['sweep']} | {row['split']} | {row['swept']} |")
    for name, group in zip(labels, rounds):
        add(name, paired_result(group))
    add("合计", result)
    lines += ["", f"总胜率 {result['wins']/(2*total):.1%}。对照对象是未训练网络，不能推算真人胜率。"
              "这些对局仅用于复核，不进入训练或晋级流程。", ""]
    write(folder/"换卡组验证.md", "\n".join(lines))
    write(folder/"cross-decks.json", {"games":saved["games"], "decks":ids, "result":result,
        "matches":[[dict(seed=g.seed, first=g.first, seat=g.candidate, **g.final) for g in group]
                   for group in rounds]})
    print("\n".join(lines))


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--run", default="first")
    p.add_argument("--decks", default=DRILL_EXAM)
    p.add_argument("--pairs", type=int, default=16, help="每种对阵的组数，须为偶数")
    p.add_argument("--workers", type=int, default=4)
    a = p.parse_args()
    folder = ROOT/"runs"/a.run
    if (not re.fullmatch("[a-zA-Z0-9_-]{1,48}", a.run) or folder.resolve() != folder
            or a.pairs < 2 or a.pairs % 2 or not 1 <= a.workers <= 12):
        p.error("请核对任务名、偶数组数和模拟器数")
    torch.set_num_threads(1)
    compare(folder, a.decks, a.pairs, a.workers)
