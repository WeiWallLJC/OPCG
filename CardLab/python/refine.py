"""Test an optional paired-action correction against an immutable learned policy."""
from __future__ import annotations

import argparse
from copy import deepcopy
import json
import re

import torch

from cardlab import ROOT, Client
from drill_train import course_data
from learner.features import SCHEMA
from learner.model import Network
from learner.paired import improve
from learner.storage import exclusive, training_copy, write
from learner.workers import workers
from train import evaluate


def refine(args):
    folder = ROOT/"runs"/args.run
    if not re.fullmatch("[a-zA-Z0-9_-]{1,39}", args.run) or folder.resolve() != folder:
        raise ValueError("无效的训练名")
    with exclusive(folder):
        old = torch.load(folder/"latest.pt", weights_only=True, map_location="cpu")
        with Client() as client:
            old, setups, exams, identity = course_data(client, old)
        net = Network()
        net.load_state_dict(old["model"])
        data = []
        base = old["games"]
        start = old["evaluated"]
        # Reserve disjoint seeds without rewriting the source checkpoint.
        report = folder/"paired.json"
        if report.is_file():
            last = json.loads(report.read_text("utf-8"))
            start = max(start, last["seed_offset"] + last["result"]["pairs"])
        with workers(args.workers) as execute:
            tasks = [dict(setup=setups[i%len(setups)], seed=2_020_000_000+i,
                          first=(i//len(setups))%2, trials=args.trials) for i in range(args.probes)]
            for n, rows in enumerate(execute(tasks), 1):
                data.extend(rows)
                if n % args.workers == 0:
                    print(f"采样轨迹 {n}/{args.probes}，已配对 {len(data)} 个局面", flush=True)
            if not data:
                raise ValueError("没有可比较的行动")
            changed = sum(delta != 0 for _, delta in data)
            print(f"配对结果有差异的局面 {changed}/{len(data)}，开始学习", flush=True)
            improve(net, data, old["seed"], args.passes)
            print(f"与原版直接比较，{args.pairs} 组换边", flush=True)
            result = evaluate(execute, exams, net.state_dict(), old["model"], old["seed"],
                              start, args.pairs, args)
        output = dict(games=base, seed_offset=start, positions=len(data), differences=changed,
                      config=vars(args), pairings=identity["train_names"], identity=identity, result=result)
        write(report, output)
        write(folder/"paired-candidate.pt", dict(model=net.state_dict(), games=base, schema=SCHEMA,
                                                  identity=identity))
        message = "未通过独立换边验证，继续使用原模型。"
        if result["promote"]:
            child = folder.with_name(args.run+"-paired")
            if child.exists():
                raise FileExistsError("已有同名改进版，未覆盖")
            child.mkdir()
            # Changed parameters need fresh optimizer moments. The source run
            # remains intact and the child holds its own evaluation counter.
            _,opt = training_copy(net,continuation=bool(old.get("parent")))
            state = dict(old, model=net.state_dict(), optimizer=opt.state_dict(),
                         reference=deepcopy(net.state_dict()), reference_games=base, report={},
                         tests=[], pending=0, target=base, evaluated=start + args.pairs)
            write(child/"latest.pt", state)
            write(child/"metrics.json", dict(games=base, target=base, pending=0, refinement=output))
            for name in ("policy.pt", "champion.pt"):
                write(child/name, dict(model=net.state_dict(), games=base, schema=SCHEMA))
            message = f"通过验证，已另存为「实验模型 · {child.name}」。原模型保留。"
        games = args.pairs*2
        lines = ["# 相同暗牌下比较两种操作", "",
                 f"从 {base} 局模型出发，另用 {args.probes} 条随机轨迹收集 {len(data):,} 个可比较局面。"
                 f"每次抽两种操作，在相同的 {args.trials} 组暗牌和续局随机数下打到终局。"
                 f"其中 {changed:,} 次胜场数有差异。仅调整动作打分，保留原来的局面和价值网络。", "",
                 f"对阵优化前的 {base} 局模型，改进候选取得 {result['wins']} 胜 {games-result['wins']} 负"
                 f"（{result['wins']/games:.1%}）。双胜 {result['sweep']} 组，各赢一局 {result['split']} 组，"
                 f"双负 {result['swept']} 组。", "", message, "",
                 "随机续局可能高估某些动作。最终验证由两个模型直接出牌，不使用随机续局，不含真人对战。", ""]
        write(folder/"操作对照.md", "\n".join(lines))
        if result["promote"]:
            write(child/"操作对照.md", "\n".join(lines))
        print("\n".join(lines))


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.set_defaults(parent=None)
    p.add_argument("--run", default="first")
    p.add_argument("--workers", type=int, default=4)
    p.add_argument("--probes", type=int, default=80)
    p.add_argument("--pairs", type=int, default=96)
    p.add_argument("--trials", type=int, default=6)
    p.add_argument("--passes", type=int, default=4)
    a = p.parse_args()
    if not (1 <= a.workers <= 12 and 1 <= a.probes <= 500 and 1 <= a.pairs <= 2000
            and 1 <= a.trials <= 64 and 1 <= a.passes <= 50):
        p.error("超出可用的样本或并行数量")
    a.parallel = 4*a.workers
    torch.set_num_threads(1)
    refine(a)
