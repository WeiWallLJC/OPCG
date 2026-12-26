"""Recover local referee replays for verified specialist disagreements.

The original training-time weights need not be available. A frozen copy of
the final policy can reproduce some deals. Keep a replay only when the judge
can load it and the encoded decision matches the saved evidence from that
same deal. This does not assert identity of the entire original trajectory.
The files contain private information. They stay in the ignored obj folder.
"""
from argparse import ArgumentParser
from collections import defaultdict
from functools import partial
import json
import re

import numpy as np
import torch

from cardlab import Client, ROOT
from learner.accumulation import Ledger, _tag
from learner.arena import Budget, Episode, label, play
from learner.drills import fingerprint
from learner.experience import restore_comparisons
from learner.model import Network, infer
from learner.search import Point, advance_history
from learner.storage import write
from train import deck_identity, game_seed
from train_specialist import fixture, matchups


def _evidence(saved):
    bank = restore_comparisons(saved["experience"])
    positions = {_tag(pos,*pair):(pos,pair) for (pos,_,_),pair in bank}
    by_seed = defaultdict(list)
    for votes in Ledger.restore(saved["ledger"]).groups.values():
        for seed,(_,margin,tag) in votes.items():
            if margin and tag in positions:
                by_seed[seed].append(positions[tag])
    return by_seed


def _same_inputs(p, expected):
    # Fingerprints include the encoded state, legal actions, deck, rule
    # features and copy groups. Check the additional resource head separately.
    if fingerprint(p)!=fingerprint(expected):
        return False
    if p.facts is None or expected.facts is None:
        return p.facts is expected.facts
    return p.facts.category==expected.facts.category and all(
        np.array_equal(getattr(p.facts,k),getattr(expected.facts,k))
        for k in ("actions","resources","groups"))


def _check(point,example,records):
    v = point.view
    if (v["revision"],v["actor"],v["turn"],v["me"]["leader"]["id"],v["other"]["leader"]["id"])!=(
            example["revision"],example["seat"],example["turn"],example["leader"],example["vs"]):
        return False
    for expected,(a,b,d) in records:
        if not _same_inputs(point.position,expected):
            continue
        tested = [s.removesuffix("，接续进攻") for s in example["tested"]]
        if tested==[label(point,a),label(point,b)] and (d>0)==(example["advantage"]>0):
            return True
    return False


def verify(client,log,setup,seed,first,examples,records):
    """Replay all actions through the referee, rewinding to each test root."""
    if log["seed"]!=seed or log["first"]!=first:
        raise ValueError("牌序或先手不符")
    name = "recovered"
    catalog = {c["id"]:c for c in setup["cards"]}
    client.new(name,seed,first,setup)
    try:
        expected = client.replay(name)
        if any(log[k]!=expected[k] for k in ("setup","initial","rules")):
            raise ValueError("牌表、规则或初始局面不符")
    finally:
        client.drop(name)
    status = client.load(name,log)
    try:
        count = len(log["steps"])
        if status["revision"]!=count or status["winner"] not in (0,1):
            raise ValueError("复算未得到完整对局")
        targets = {x["revision"]:x for x in examples}
        highest = max(targets)
        if highest>=count:
            raise ValueError("对局没有到达所需局面")
        client.undo(name,count-highest)
        # Rebuild delivered history in the same order as arena.play.
        # Never pass the private log or the opponent's history to a policy.
        backwards = [client.request("decision",game=name,compact=True)]
        for stop in range(highest,0,-32):
            requests = [op for _ in range(min(stop,32)) for op in
                        (dict(op="undo",game=name,count=1),dict(op="decision",game=name,compact=True))]
            backwards.extend(client.batch(requests)[1::2])
        history = ([],[])
        for revision,v in enumerate(reversed(backwards)):
            if revision in targets:
                p = Point.make(name,v,history,catalog)
                if not _check(p,targets[revision],records):
                    raise ValueError(f"第 {revision} 步与复验时的实际决策输入不符")
            history = advance_history(history,v)
    finally:
        client.drop(name)


def recover(source,seeds=(),*,verify_only=False):
    if not re.fullmatch(r"specialist-[a-z]+[0-9]+-[0-9]{3}-[0-9]{3,42}",source):
        raise ValueError("请输入专项任务名")
    saved = torch.load(ROOT/"runs"/source/"checkpoint.pt",map_location="cpu",weights_only=True)
    identity,report = saved["identity"],saved["report"]
    budget = Budget(**identity["budget"])
    if (identity["run"]!=source or report["status"]!="complete" or report.get("both_from")!=1
            or budget.learner_seat is not None or not budget.matched):
        raise ValueError("需要从首局起双方学习、已完成且有复验记录的专项")
    requested = set(seeds)
    by_seed = defaultdict(list)
    for row in report["examples"]:
        if (row["accepted"] and row["before"]!=row["suggestion"]
                and (not requested or row["seed"] in requested)):
            by_seed[row["seed"]].append(row)
    if not by_seed or requested-set(by_seed):
        raise ValueError("没有找到指定的复验分歧")
    records = _evidence(saved)
    indices = {seed:i for i in range(report["games"])
               if (seed:=game_seed(identity["seed"],i,False)) in by_seed}
    net = Network()
    net.load_state_dict(saved["model"])
    net.eval()
    folder = ROOT/"obj"/"transfer_inputs"
    if folder.resolve()!=folder:
        raise ValueError("裁判复盘必须保存在本机项目的 obj 目录")
    with Client(timeout=180) as client:
        setups,_,decks = deck_identity(client,matchups(report["leader"])[0])
        if decks!=identity["practice"]:
            raise ValueError("训练规则或牌组已变更")
        for seed,examples in by_seed.items():
            if seed not in indices or seed not in records:
                raise ValueError(f"{seed} 缺少对应的训练记录或复验来源")
            index,first = fixture(indices[seed],len(setups),identity["target"])
            setup = setups[index]
            path = folder/f"{seed}.json"
            if path.resolve()!=path:
                raise ValueError("复盘文件不能使用链接")
            cached = path.is_file()
            if cached or verify_only:
                log = json.loads(path.read_text("utf-8"))
            else:
                # Stop before any review or weight update.
                _,_,_,_,log,_ = play(client,setup,[Episode(seed,first)],partial(infer,net),
                                     budget=budget,save_first=True,defer_review=True)
            verify(client,log,setup,seed,first,examples,records[seed])
            if not cached:
                folder.mkdir(parents=True,exist_ok=True)
                write(path,log)
            marks = "、".join(str(e["revision"]) for e in examples)
            print(f"{path.name} 第 {marks} 步的复验记录与模型输入一致",flush=True)


def main():
    parser = ArgumentParser(description="复原并核对专项训练里的已验证分歧，不更新模型")
    parser.add_argument("--source",required=True)
    parser.add_argument("--seed",action="append",type=int,default=[])
    parser.add_argument("--verify-only",action="store_true")
    args = parser.parse_args()
    torch.set_num_threads(1)
    recover(args.source,args.seed,verify_only=args.verify_only)


if __name__=="__main__":
    main()
