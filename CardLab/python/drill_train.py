"""Shared-head endgame training. The exam is never passed to the optimizer."""
from __future__ import annotations

import argparse
from copy import deepcopy
from hashlib import sha256
from io import BytesIO
import json
import re

import torch

from cardlab import Client, ROOT
from deckstore import DRILL_EXAM, DRILL_PRACTICE
from learner.curriculum import curriculum
from learner.drill_data import collect_set
from learner.drills import TASKS, cache_prior, course_head
from learner.features import DECK_SCHEMA, SCHEMA
from learner.model import Network
from learner.storage import exclusive, write
from train import deck_identity


def next_job(runs):
    """Each new batch gets fresh practice, gate and exam trajectories."""
    saved = [f"curriculum-{i:03d}" for i in range(17,180)]
    source = next((key for key in ("first-paired", "first") if (runs/key/"latest.pt").is_file()), None)
    for i, name in enumerate(["curriculum", *saved], 16):
        folder = runs/name
        if (folder/"latest.pt").is_file() and (folder/"policy.pt").is_file():
            source = name
            continue
        if (folder/"exam.json").is_file():
            result = json.loads((folder/"exam.json").read_text("utf-8"))
            if result.get("promoted") is False:
                continue
        if not source:
            raise ValueError("请先用 04 AI训练 建立基础网络")
        return source, name, i
    raise ValueError("默认批号已用完，请检查已有专项报告")


def options():
    p = argparse.ArgumentParser(description="训练斩杀和防守。训练、晋级小测、实打考试分别使用不同原局。")
    p.add_argument("--source", default="first-paired")
    p.add_argument("--run", default="curriculum")
    p.add_argument("--exam-decks", default=DRILL_EXAM)
    p.add_argument("--seed", type=int, default=16)
    p.add_argument("--workers", type=int, default=6)
    p.add_argument("--practice", type=int, default=1536)
    p.add_argument("--quiz", type=int, default=384)
    p.add_argument("--exam", type=int, default=512)
    p.add_argument("--samples", type=int, default=3)
    p.add_argument("--steps", type=int, default=95)
    p.add_argument("--rounds", type=int, default=10)
    p.add_argument("--pairs", type=int, default=96)
    p.add_argument("--practice-only", action="store_true")
    p.add_argument("--next", action="store_true", help="另开新批，接着已晋级的模型学习")
    a = p.parse_args()
    if a.next:
        a.source, a.run, a.seed = next_job(ROOT/"runs")
    for key, low, high in (("workers",1,12), ("practice",32,10000), ("quiz",32,5000),
                           ("exam",32,5000), ("samples",1,16), ("steps",1,500),
                           ("rounds",1,40), ("seed",0,179), ("pairs",20,1024)):
        if not low <= getattr(a, key) <= high:
            p.error(f"{key} 应在 {low} 至 {high} 范围内")
    if any(not re.fullmatch("[a-zA-Z0-9_-]{1,48}", k) or k == "random"
           for k in (a.run, a.source)) or a.source.lower() == a.run.lower():
        p.error("源模型与专项任务必须使用不同的本地名称")
    return a


def read(path):
    return torch.load(BytesIO(path.read_bytes()), weights_only=True, map_location="cpu")


def course_data(client, parent, exam_decks=DRILL_EXAM):
    """Bind a new course to current lists without reopening the parent's decks."""
    if parent["schema"] != SCHEMA or parent.get("pending"):
        raise ValueError("源模型版本不匹配或尚未完成验证")
    specs, names, train = deck_identity(client, DRILL_PRACTICE)
    exams, held_names, held = deck_identity(client, exam_decks)
    if parent["rules"] != train["rules"] or held["rules"] != train["rules"]:
        raise ValueError("源模型与当前模拟器规则不匹配")

    # A user deck copied from a preset has a different ID but the same leader.
    def leaders(setups):
        return {d["leader"] for setup in setups for d in setup["decks"]}

    if leaders(specs) & leaders(exams):
        raise ValueError("考试领袖必须独立于本次专项训练领袖")
    if parent.get("eval_decks") == held["decks"] and parent.get("eval_definitions") != held["definitions"]:
        raise ValueError("同名考试构筑的卡牌定义有变动")
    parent = dict(parent, eval_decks=held["decks"], eval_definitions=held["definitions"])
    if parent["decks"] == train["decks"]:
        if parent["definitions"] != train["definitions"]:
            raise ValueError("同名训练构筑的卡牌定义有变动")
    else:
        # Only the new child can receive this metadata. Old replay samples and
        # action comparisons must never be attributed to the new practice pool.
        parent = dict(parent, **train, memory=[], inherited=None)
        if "experience" in parent:
            from learner.experience import save_comparisons
            parent["experience"] = save_comparisons([])
    digest = sha256()
    for tensor in parent["model"].values():
        digest.update(tensor.numpy().tobytes())
    config = dict(weights=digest.hexdigest(), rules=train["rules"], source_games=parent["games"],
                  deck_schema=DECK_SCHEMA,
                  train_names=names, exam_names=held_names, decks=train["decks"], exam_decks=held["decks"],
                  train_definitions=train["definitions"], definitions=held["definitions"])
    return parent, specs, exams, config


def prepare(folder, args, parent, specs, config):
    checkpoint = folder/"course.pt"
    resume = read(checkpoint) if checkpoint.is_file() else None
    if resume and resume["config"] != config:
        raise ValueError("此任务的模型、规则或出题设置已改变。请换用新的 --run 和 --seed")
    old = Network()
    old.load_state_dict(parent["model"])
    net = deepcopy(old)
    head = course_head(net,candidate=True)
    excluded = set()
    if resume and resume.get("complete"):
        head.load_state_dict(resume["head"])
        return old, net, resume["progress"], set(resume["seen"])
    parts = []
    stats = {}
    for split in ("practice", "quiz"):
        print("正在抽取"+("练习局面" if split == "practice" else "升级小测"), flush=True)
        data = collect_set(folder, split, getattr(args, split), specs, args, excluded)
        cache_prior(old, data)
        parts.append(data)
        counts = {f"{task}-{i}":len(data.groups[task,i]) for task in TASKS for i in (1,2,3)}
        stats[split] = {"counts":counts, "totals":dict(data.count)}
        print(split, counts, flush=True)
    def save(state):
        write(checkpoint, dict(config=config, **state))
    # Train each tactical head on its own independent course windows. Ordinary
    # self-play still requires a verified comparison before a late update.
    flags = {p:p.requires_grad for p in head.parameters()}
    try:
        head.requires_grad_(True)
        logs = curriculum(head, *parts, args, resume, save)
    finally:
        for p,enabled in flags.items():
            p.requires_grad_(enabled)
    progress = {"stages":logs, **stats}
    save(dict(complete=True, head=head.state_dict(), progress=progress, seen=sorted(excluded)))
    write(folder/"progress.json",progress)
    return old, net, progress, excluded


def start(args):
    torch.set_num_threads(1)
    torch.manual_seed(args.seed)
    base, folder = (ROOT/"runs"/k for k in (args.source, args.run))
    if any(x.resolve() != x for x in (base, folder)):
        raise ValueError("不能通过目录链接读写训练文件")
    folder.mkdir(parents=True, exist_ok=True)
    print(f"专项任务 {args.run}，起点 {args.source}，批号 {args.seed}", flush=True)
    with exclusive(folder):
        if (folder/"latest.pt").exists() or (folder/"policy.pt").exists():
            raise ValueError("已有完整模型，不覆盖。请查看现有报告或选择新的任务名和出题批号")
        parent = read(base/"latest.pt")
        with Client() as c:
            parent, specs, exams, identity = course_data(c, parent, args.exam_decks)
        config = {key: val for key, val in vars(args).items() if key not in ("workers", "practice_only")}
        config.update(identity)
        old, net, progress, seen = prepare(folder, args, parent, specs, config)
        if not args.practice_only:
            from learner.drill_exam import final_exam
            final_exam(folder, args, parent, old, net, config, progress, seen, exams)


if __name__ == "__main__":
    start(options())
