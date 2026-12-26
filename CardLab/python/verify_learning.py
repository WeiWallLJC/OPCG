"""Temporary learning check. No checkpoint, promotion or change to training runs."""
from __future__ import annotations

from argparse import ArgumentParser
from collections import Counter, deque
import json
import re
from types import SimpleNamespace
from uuid import uuid4

import numpy as np
import torch

from cardlab import Client, ROOT
from deckstore import TRAIN_DECKS, DeckStore
from learner.arena import Budget, Episode
from learner.experience import LIMIT, alignment_details, restore_comparisons, save_comparisons
from learner.opponent import Opponent
from learner.storage import training_copy
from learner.workers import workers
from train import MEMORY, changes, cpu_weights, learn_every_decision
from verify_transfer import verify


def display_names(cards):
    names = {c["id"]:c["name"] for c in cards if c.get("name")}
    market = ROOT/"inputs"/"market"/"index.json"
    for leader in json.loads(market.read_text("utf-8-sig")):
        names[leader["leader"]] = leader["name"].split(" · ")[0]
    return names


def learn_copy(original, games, seed, recheck_worlds):
    candidate,opt = training_copy(original,continuation=True)
    bank = deque(maxlen=LIMIT)
    args = SimpleNamespace(recheck_worlds=recheck_worlds,updates=5,batch_size=48)
    metrics = learn_every_decision(candidate,opt,deque(maxlen=MEMORY),games,
                                   np.random.default_rng(seed),args,bank)
    restored = restore_comparisons(save_comparisons(bank)) if bank else []
    if len(restored)!=len(bank):
        raise RuntimeError("复习库保存和读取数量不符")
    return candidate, metrics, alignment_details(restored,cpu_weights(original),candidate)


def check(original, seed, per_pair, jobs, *, offset=0):
    pairs = [pair.split(":") for pair in TRAIN_DECKS.split(",")[offset:offset+3]]
    if offset<0 or len(pairs)!=3:
        raise ValueError("从指定位置起需要三组训练对阵")
    leaders = sorted({key for pair in pairs for key in pair})
    seeds = [seed+i for i in range(len(pairs)*per_pair)]
    budget = Budget(matched=True,rate=.10,simulations=4,recheck_worlds=6,plan_per_seat=2)
    totals, games, tasks = Counter(), [], []
    with Client(timeout=120) as c:
        store = DeckStore()
        weights = cpu_weights(original)
        for i,(left,right) in enumerate(pairs):
            episodes = [Episode(seeds[per_pair*i+j],j%2) for j in range(per_pair)]
            tasks.append((store.setup(c,left,right),episodes,weights,None,budget,False))
        names = display_names(card for task in tasks for card in task[0]["cards"])
    with workers(jobs) as execute:
        for pair,batch in zip(pairs,execute(tasks),strict=True):
            games.extend(batch)
            for g in batch:
                if len({q[0] for q in g.preferences})!=len(g.preferences):
                    raise RuntimeError("重复训练同一选择")
                totals.update(g.counts)
            print(" & ".join(pair),len(batch),len(games),totals["accepted"],flush=True)
    candidate, metrics, alignment = learn_copy(original,games,seed,budget.recheck_worlds)
    rows,shift = changes(candidate,games)
    counters = {k:v for k,v in totals.items() if k.startswith(
        ("sequence_","blindspot_","confident_","followup_","tree_"))
        or k in ("searched","accepted","rechecked","decisions","accepted_alternative")}
    print(counters, metrics, flush=True)
    with Client(timeout=120) as c:
        transfer = verify(c,original,candidate,trained_leaders=leaders,training_seeds=seeds,
                          seed=1_000_000_000+seed,pairs=None)
    return dict(seed=seed,training_pairs=pairs,seeds=seeds,metrics=metrics,counts=counters,names=names,
                shift=shift,examples=rows,alignment=alignment,transfer=transfer)


def markdown(report):
    from learner.summary import _sequences, _discovery, _text
    transfer = report["transfer"]
    duel, panel = transfer["result"], transfer["decisions"]
    c, training = report["counts"], report["alignment"]
    data = dict(report, config=dict(recheck_worlds=6))
    lines = ["# 临时学习验证", "",
             f'从 {_text(report["model"])} 复制模型，用 {len(transfer["excluded"])} 位领袖'
             f'打了 {len(report["seeds"])} 局。没有发布新权重。', "",
             "## 不提前推演时能赢多少", "",
             f'另选本轮没有练过的 {len(transfer["leaders"])} 位领袖，训练后赢 '
             f'{duel["wins"]} 局，训练前赢 {2*duel["pairs"]-duel["wins"]} 局。'
             f'固定发牌并交换控制方，训练后连赢两局的有 {duel["sweep"]} 组，'
             f'各胜一局 {duel["split"]} 组，训练前连赢两局 {duel["swept"]} 组。', "",
             f'另外用原模型独自生成 {panel["positions"]} 个多选局面，两版首选不同的有 '
             f'{panel["changed"]} 个，其中操作类型也不同的有 {panel["changed_kind"]} 个。'
             '这些变化本身不能证明选择更好。领袖排除范围仅限本轮。', "",
             "## 在练过的局面上", "",
             f'抽查 {c.get("searched",0)} 次，另发暗牌复测 {c.get("rechecked",0)} 次，'
             f'最终采信 {c.get("accepted",0)} 条。复习库中，模型首选与复测支持的操作一致的有 '
             f'{training["parent"]["top_win"]} → {training["trained"]["top_win"]} 条。', ""]
    for row in report["examples"]:
        if row.get("accepted") and row["before"]!=row["after"]:
            lines.append(f'- {_text(row["leader"])} 对 {_text(row["vs"])} 第 {row["turn"]} 回合，'
                         f'从「{_text(row["before"])}」换成「{_text(row["after"])}」，'
                         f'复测支持「{_text(row["suggestion"])}」。')
    def with_name(match):
        code = match.group()
        name = report.get("names",{}).get(code)
        return f"{code} {_text(name)}" if name else code
    return re.sub(r"(?<![A-Z0-9-])[A-Z]+[0-9]+-[0-9]{3}(?![0-9])",with_name,
                  "\n".join(lines+[""]+_sequences(data)+_discovery(data)))


def main():
    p = ArgumentParser(description=__doc__)
    p.add_argument("--model",default="learn-007")
    p.add_argument("--seed",type=int,default=5610371)
    p.add_argument("--per-pair",type=int,choices=range(2,17,2),default=4)
    p.add_argument("--jobs",type=int,choices=(1,2,3),default=3)
    p.add_argument("--offset",type=int,default=0,help="跳过训练清单开头的几组对阵")
    a=p.parse_args()
    if not 0<=a.seed<1_000_000_000:
        p.error("训练种子不在允许范围")
    torch.set_num_threads(1)
    torch.manual_seed(a.seed)
    report=check(Opponent(ROOT,a.model).net,a.seed,a.per_pair,a.jobs,offset=a.offset)
    report["model"]=a.model
    dest=ROOT/"obj"/("learning-"+uuid4().hex[:10]+".json")
    dest.parent.mkdir(parents=True,exist_ok=True)
    dest.write_text(json.dumps(report,ensure_ascii=False,indent=2,allow_nan=False,
                               default=np.generic.item),encoding="utf-8")
    dest.with_suffix(".md").write_text(markdown(report),encoding="utf-8")
    print(dest,report["transfer"]["result"],report["transfer"]["decisions"])


if __name__=="__main__":
    main()
