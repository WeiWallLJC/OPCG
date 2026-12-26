"""Start a local self-play task or finish its original target after interruption."""
from __future__ import annotations

import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys
import time

from cardlab import ROOT
from deckstore import EXAM_DECKS
from learner.opponent import is_verified, latest_verified
from learner.storage import exclusive, write
from train import options

TRAIN = [sys.executable, "-B", "-u", "-X", "utf8", str(Path(__file__).with_name("train.py"))]


def default_eval_pairs(games, decks, short):
    if games < 500:
        return short
    return 64 if decks else max(64, len(EXAM_DECKS.split(",")))


def local(path):
    if path.resolve() != path:
        raise ValueError(f"训练文件不能使用链接 {path}")
    return path


def flags(args):
    """Produce the same command for the first batch, a retry and a cold restart."""
    return ["--"+key.replace("_", "-")+"="+str(value)
            for key, value in vars(args).items() if value is not None and value is not False]


def completed(folder, args=None):
    marker = local(folder/"complete.json")
    if not marker.is_file():
        return False
    state = json.loads(marker.read_text("utf-8"))
    if not isinstance(state, dict) or type(state.get("promoted")) is not bool:
        raise ValueError(f"训练验证记录异常，请检查 {marker}")
    if state["promoted"] and not is_verified(folder):
        raise ValueError(f"已通过验证的模型无法读取，请检查 {folder}")
    if args and (state.get("parent") != args.parent or state.get("target") != args.until
                 or state.get("games") != args.until):
        raise ValueError(f"验证记录与本次任务不一致，请检查 {marker}")
    return True


def pending(runs):
    """Only resume jobs started by this launcher. Never claim a manual run."""
    slots = sorted((p for p in runs.iterdir() if re.fullmatch(r"learn-[0-9]{3,42}", p.name)),
                   key=lambda p: int(p.name[6:]), reverse=True)
    for folder in slots:
        job = local(folder/"job.json")
        if not job.is_file():
            continue
        if completed(folder):
            break
        saved = json.loads(job.read_text("utf-8"))
        if not isinstance(saved, list) or not all(isinstance(v, str) for v in saved):
            raise ValueError(f"未完成的训练参数无法读取，请检查 {job}")
        args = options(saved)
        if (args.run != folder.name or args.list_decks or args.games or not args.until
                or not args.parent or not is_verified(runs/args.parent)):
            raise ValueError(f"未完成的训练参数或起始模型异常，请检查 {job}")
        return folder, args
    number = int(slots[0].name[6:])+1 if slots else 0
    return runs/f"learn-{number:03d}", None


def ask():
    raw = input("这次训练多少局？直接回车训练 100 局。 ").strip()
    if raw and (not raw.isascii() or not raw.isdigit() or len(raw) > 8):
        raise ValueError("请输入正整数")
    return int(raw or 100)


def bootstrap(runs, argv):
    """A fresh checkout does not contain weights. Keep the initial network path."""
    import torch
    folder = local(runs/"first")
    print("本机还没有实战模型，先训练初始网络 first。", flush=True)
    checkpoint = local(folder/"latest.pt")
    start = goal = 0
    if checkpoint.is_file():
        saved = torch.load(checkpoint, map_location="cpu", weights_only=True)
        start = saved["games"]
        if saved.get("pending") or saved.get("target", start) > start:
            goal = saved["target"]
    if not argv and not goal:
        argv = ["--games", str(ask())]
    args = options(argv)
    args.run = folder.name
    args.until = args.until or (start+args.games if args.games else goal or start+100)
    args.games = None
    if not any(x.split("=", 1)[0] == "--eval-pairs" for x in argv):
        args.eval_pairs = default_eval_pairs(args.until-start, args.decks, 20)
    folder.mkdir(exist_ok=True)
    return folder, options(flags(args))


def prepare(runs, argv):
    folder, saved = pending(runs)
    supplied = {token.split("=", 1)[0] for token in argv if token.startswith("--")}
    if saved:
        if argv:
            requested = options(["--run", saved.run, "--parent", saved.parent, *argv])
            target = requested.until or requested.games
            changed = [key for key, value in vars(saved).items()
                       if "--"+key.replace("_", "-") in supplied
                       and key not in ("games", "until") and value != getattr(requested, key)]
            if changed or (target and target != saved.until):
                raise ValueError(f"{saved.run} 尚未完成，请直接双击续练至 {saved.until} 局。")
        print(f"继续未完成的任务 {saved.run}，沿用上次的参数和验证目标。", flush=True)
        return folder, saved

    parent = latest_verified(ROOT)
    if parent is None:
        if "--parent" in supplied or any(re.fullmatch(r"(?:learn|basics)-[0-9]{3,}", p.name)
                                         for p in runs.iterdir()):
            raise ValueError("实战模型缺少可用的权重或验证记录，请检查 runs 下的对应目录。")
        return bootstrap(runs, argv)
    print(f"最新实战模型 {parent}。本次结果单独保存，通过换边验证后才会更新对手。", flush=True)
    if not argv:
        argv = ["--games", str(ask())]
    if "--parent" not in supplied:
        argv = [*argv, "--parent", parent]
    args = options([*argv, "--run", folder.name])
    if "--planning" not in supplied and args.plan_per_seat:
        # Only new jobs opt in. An older job.json resumes with full planning.
        args.planning = "adaptive"
    if not is_verified(runs/args.parent):
        raise ValueError(f"起始模型 {args.parent} 未通过验证")
    args.until = args.until or args.games or 100
    args.games = None
    if args.seed is None:
        args.seed = secrets.randbelow(2**31)
    if "--eval-pairs" not in supplied:
        args.eval_pairs = default_eval_pairs(args.until, args.decks, 32)
    if args.until >= 500 and (os.cpu_count() or 1) >= 16:
        if "--workers" not in supplied:
            args.workers = 8
        if "--parallel" not in supplied:
            args.parallel = 32
    if args.decks or args.from_candidate:
        from cardlab import Client
        from train import DEFAULT_DECKS, candidate_start, deck_identity, parent_identity
        with Client() as client:
            _, _, identity = deck_identity(client, args.decks or DEFAULT_DECKS)
        if args.from_candidate:
            # Never create an unresumable pending job for a bad source.
            identity.update(parent_identity(args, (runs/args.parent/"policy.pt").read_bytes()))
            candidate_start(runs, args, identity)
    # Pin the parent, seed, target and settings even before the first checkpoint.
    folder.mkdir()
    write(folder/"job.json", flags(args))
    return folder, args


def execute(cmd, log):
    with local(log).open("a", encoding="utf-8") as output:
        with subprocess.Popen(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                              text=True, encoding="utf-8", errors="replace") as proc:
            for line in proc.stdout:
                print(line, end="", flush=True)
                output.write(line)
                output.flush()
            return proc.wait()


def launch(folder, args):
    if args.parent:
        print(f"{args.from_candidate or args.parent} → {args.run}，训练 {args.until} 局，"
              f"另与 {args.parent} 做 {2*args.eval_pairs} 局换边验证。",
              flush=True)
    for attempt in range(3):
        if attempt:
            print("训练异常退出，自动从上次完整存档恢复。", flush=True)
            time.sleep(5)
            args.device = "cpu"
        status = execute(TRAIN+flags(args), folder/"训练进度.log")
        if args.parent and completed(folder, args):
            return 0
        if not status:
            if args.parent:
                raise RuntimeError(f"{folder.name} 已退出但验证尚未完成，请检查训练进度。")
            audit = [*TRAIN[:-1], str(Path(__file__).with_name("check_play.py")), "--run", args.run]
            if subprocess.run(audit, cwd=ROOT).returncode:
                print("训练已完成，但出牌倾向检查未生成。")
            return 0
    print(f"连续三次未能完成，请查看 runs/{folder.name}/训练进度.log。")
    return 1


def run(argv):
    # Explicitly named runs keep the existing train.py interface.
    if any(x.split("=", 1)[0] in ("--run", "--list-decks", "--help", "-h") for x in argv):
        return subprocess.run(TRAIN+argv, cwd=ROOT).returncode
    runs = local(ROOT/"runs")
    runs.mkdir(exist_ok=True)
    with exclusive(runs):
        return launch(*prepare(runs, argv))


if __name__ == "__main__":
    try:
        argv = sys.argv[1:]
        if len(argv) == 1 and argv[0].isdigit():
            argv = ["--games", argv[0]]
        sys.exit(run(argv))
    except (OSError, RuntimeError, ValueError) as exc:
        sys.exit(str(exc))
