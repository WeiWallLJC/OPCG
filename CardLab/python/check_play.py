"""Compare networks on identical held-out player views. This file never trains or selects a move."""
from __future__ import annotations

from collections import defaultdict
import argparse
from io import BytesIO
from pathlib import Path

import numpy as np
import torch

from cardlab import Client, ROOT
from drill_train import course_data
from learner.features import SCHEMA
from learner.model import Network, infer
from learner.search import Point, advance_history
from learner.storage import write

# This diagnostic distribution is fixed independently of any trained policy.
# The action probabilities below are measurements, never labels or rewards.
def categories(p):
    me, battle = p.view["me"], p.view.get("battle")
    moves = p.moves
    if len(moves) < 2:
        return
    kinds = [move["kind"] for move in moves]
    if "attack" in kinds:
        yield "可攻击时选择攻击", [i for i, k in enumerate(kinds) if k == "attack"]
        units = {u["uid"]: u for s in (me, p.view["other"]) for u in [s["leader"], *s["board"]]}
        below = [i for i, a in enumerate(moves) if a["kind"] == "attack" and
                 units[a["source"]]["power"] < units[a["target"]]["power"]]
        if below:
            yield "存在低打点攻击时选择低打点攻击", below
    if "play" in kinds and "end" in kinds:
        yield "有牌能打时直接结束回合", [kinds.index("end")]
        yield "有牌能打时选择出牌", [i for i, k in enumerate(kinds) if k == "play"]
    if "activate" in kinds:
        yield "可发动主要效果时选择发动", [i for i, k in enumerate(kinds) if k == "activate"]
    if "attach" in kinds:
        yield "可贴咚时选择贴咚", [i for i, k in enumerate(kinds) if k == "attach"]
    if "block" in kinds:
        yield "可阻挡时选择阻挡", [i for i, k in enumerate(kinds) if k == "block"]
    if "mulligan" in kinds:
        yield "整手重抽", [kinds.index("mulligan")]
    if not battle or "resolve" not in kinds or "counter" not in kinds:
        return
    need = battle["attackPower"] - battle["defensePower"]
    hand = [(i, a["amount"]) for i, a in enumerate(moves)
            if a["kind"] == "counter" and a["target"] == battle["target"]]
    if need < 0 and hand:
        yield "当前防御已足够时再交手牌反击", [i for i, _ in hand]
    if need >= 0 and any(n > need for _, n in hand):
        if me["life"] == 0 and battle["target"] == me["leader"]["uid"]:
            yield "零生命且一张手牌可守领袖时直接结算", [kinds.index("resolve")]
        good = [n for _, n in hand if n > need]
        if min(good) < max(good):
            yield "两种反击值都能单张守住时交更高值", [i for i, n in hand if n > min(good)]


def observations(client, setups, count):
    rng = np.random.default_rng(421919)
    for i in range(count):
        setup = setups[i % len(setups)]
        cards = {card["id"]:card for card in setup["cards"]}
        name = "audit"
        client.new(name, 2_100_000_000+i, first=(i//len(setups))%2, setup=setup)
        view = client.request("decision", game=name, compact=True)
        history = ([], [])
        try:
            while view["actor"] != -1:
                p = Point.make(name, view, history, cards)
                groups = list(categories(p))
                if groups:
                    yield p.position, groups
                history = advance_history(history, view)
                view, = client.batch([p.step(int(rng.integers(len(p.moves))))])
        finally:
            client.drop(name)


def audit(folder: Path, games, paired=False):
    checkpoint = torch.load(BytesIO((folder/"latest.pt").read_bytes()), map_location="cpu", weights_only=True)
    if checkpoint["schema"] != SCHEMA:
        raise ValueError("模型版本不匹配")
    torch.manual_seed(checkpoint["seed"])
    initial, current = Network(), Network()
    current.load_state_dict(checkpoint["model"])
    if paired:
        initial.load_state_dict(checkpoint["model"])
        candidate = torch.load(folder/"paired-candidate.pt", weights_only=True, map_location="cpu")
        if candidate["games"] != checkpoint["games"] or candidate["schema"] != SCHEMA:
            raise ValueError("操作对照与原版不是同一个训练进度")
        current.load_state_dict(candidate["model"])
    measurements = defaultdict(list)

    def score(batch):
        states = [p for p, _ in batch]
        for (_, groups), (before, _), (after, _) in zip(batch, infer(initial, states), infer(current, states)):
            for label, indices in groups:
                measurements[label].append([float(before[indices].sum()), float(after[indices].sum())])

    with Client(timeout=60) as c:
        _, _, setups, identity = course_data(c, checkpoint)
        if paired and "identity" in candidate and candidate["identity"] != identity:
            raise ValueError("操作对照与原版的权重或构筑不一致")
        batch = []
        for row in observations(c, setups, games):
            batch.append(row)
            if len(batch) == 64:
                score(batch)
                batch = []
        if batch:
            score(batch)
    lines = [f"# 同局面出牌倾向 · 训练 {checkpoint['games']} 局", "",
             "抽样对阵来自" + "、".join(identity["exam_names"][:games]) + "。", "",
             f"从 {games} 局另行生成的随机对局中收集决策，两个模型分别面对完全相同的可见信息。"
             "表里是这些场合的平均出牌概率。各行的可选操作数不同，可能来自同一回合。", "",
             "| 局面和选择 | 可比较次数 | 优化前 | 候选 |" if paired else "| 局面和选择 | 可比较次数 | 未训练 | 训练后 |", "|---|---:|---:|---:|"]
    for label, rows in measurements.items():
        before, after = np.mean(rows, axis=0)
        lines.append(f"| {label} | {len(rows)} | {before:.1%} | {after:.1%} |")
    lines += ["", "打点和反击按当前数值比较，未预判触发或后续效果。单独一项的升降不能证明打法优劣。"
              "低打点攻击可能是为了触发效果，高反击也可能涉及手牌取舍。此表不参与训练和晋级。", ""]
    write(folder/("优化前后.md" if paired else "出牌倾向.md"), "\n".join(lines))
    print("\n".join(lines))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", default="first")
    parser.add_argument("--games", type=int, default=32)
    parser.add_argument("--paired", action="store_true", help="比较同一轮操作优化前后的模型")
    a = parser.parse_args()
    folder = ROOT/"runs"/a.run
    if folder.resolve() != folder or folder.parent != ROOT/"runs" or not 1 <= a.games <= 10000:
        parser.error("无效的目录名或场数")
    torch.set_num_threads(1)
    audit(folder, a.games, paired=a.paired)
