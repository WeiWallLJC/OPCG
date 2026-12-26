"""Fixed-deck practice with shared learning, or an optional frozen rival."""
from __future__ import annotations

from argparse import ArgumentParser
from collections import Counter, deque
from dataclasses import asdict
from hashlib import sha256
from io import BytesIO
import json
from pickle import UnpicklingError
import re
import subprocess
import sys
import time

import numpy as np
import torch

from cardlab import Client, ROOT
from deckstore import PRESETS, TRAIN_DECKS, EXAM_DECKS
from learner.arena import Budget, Episode
from learner.experience import LIMIT, restore_comparisons, save_comparisons, remember
from learner.features import SCHEMA, DECK_SCHEMA, ODDS_SCHEMA
from learner.model import Network
from learner.opponent import is_verified
from learner.specialist_eval import evaluate
from learner.storage import exclusive, pack, unpack, write
from learner.workers import workers
from train import (EVIDENCE_VERSION, MEMORY, changes, cpu_weights, deck_identity, enable_finishing, enable_rule_learning,
                   game_seed, learn_every_decision, schedule)


def matchups(leader):
    key = "meta-" + leader.lower()
    if key not in PRESETS:
        raise ValueError("指定领袖没有热门构筑")
    sets = []
    seen = {key}
    for league in (TRAIN_DECKS, EXAM_DECKS):
        rivals = [b if a == key else a for a, b in (s.split(":") for s in league.split(","))
                  if key in (a, b)]
        if not rivals or seen.intersection(rivals) or len(set(rivals)) != len(rivals):
            raise ValueError("训练与检验的对手必须分开且无重复")
        seen.update(rivals)
        sets.append(",".join(f"{key}:{r}" for r in rivals))
    return sets


def fixture(index, count, goal):
    """Pairs of games per rival, with independently shuffled decks and swapped initiative."""
    stop = goal // (2*count) * (2*count)
    if index < stop:
        return index // 2 % count, index % 2
    offset = index - stop
    return offset % count, (offset % count + offset // count) % 2


def groups(start, end, count, args):
    result = []
    for i in range(start, end):
        opponent, first = fixture(i, count, args.until)
        if not result or result[-1][0] != opponent or len(result[-1][1]) >= 2:
            result.append((opponent, []))
        result[-1][1].append(Episode(game_seed(args.seed, i, False), first))
    return result


def track(report, batch, games, setups, metrics, examples):
    counts = Counter(report["counts"])
    both = report.get("both_from") is not None
    assigned = [(setups[k]["decks"][1]["leader"], g) for k, items in batch for g in items]
    if len(assigned) != len(games) or metrics["covered"] != sum(len(g.samples) for g in games):
        raise RuntimeError("对局或训练记录不完整")
    for (rival, expected), game in zip(assigned, games, strict=True):
        left = game.counts["samples_seat_0"]
        right = game.counts["samples_seat_1"]
        seats = [(report["leader"], rival), (rival, report["leader"])]
        if ((game.seed, game.first) != (expected.seed, expected.first)
                or game.final.get("winner") not in (0, 1)
                or len(game.samples) != left + right
                or len(game.samples) != (game.counts["decisions"] if both else game.counts["learner_decisions"])
                or (not both and right)
                or any(info["seat"] not in (0,1) or (not both and info["seat"] != 0)
                       or (info["leader"], info["vs"]) != seats[info["seat"]]
                       for _, _, info in game.examples)):
            raise RuntimeError("训练席位或胜负记录不匹配")
        if both:
            counts.update(learner_decisions=left, rival_decisions=right, opponent_samples=right)
            for signal in game.signals:
                if signal["seat"] == 1:
                    counts.update(opponent_screened=1, opponent_accepted=int(signal["accepted"]))
        counts.update(game.counts)
        row = report["by_rival"].setdefault(rival, dict(games=0, wins=0, first=0, first_wins=0))
        first, won = game.first == 0, game.final["winner"] == 0
        for dst in (report, row):
            dst["games"] += 1
            dst["first"] += int(first)
            dst["wins"] += int(won)
            dst["first_wins"] += int(first and won)
    report["counts"] = dict(counts)
    report["updates"] += metrics["updates"]
    report["examples"] = (report["examples"] + [x for x in examples if x.get("accepted")])[-128:]


def publish(folder, report, names, model):
    from learner.specialist_report import render
    if report["games"]:
        info = {key: report[key] for key in ("run","leader","games","target","parent")}
        info.update({key: report[key] for key in ("start_model","inherited_games") if key in report})
        info.update(format=1, schema=SCHEMA)
        path = folder / "preview.pt"
        write(path, dict(**info, model=cpu_weights(model),ruleCourse=report.get("ruleCourse")))
        write(folder / "preview.json", dict(**info, previewSha256=sha256(path.read_bytes()).hexdigest()))
    write(folder / "progress.json", report)
    write(folder / "训练进度.md", render(report, names))


def _restore_learning(saved,optimizer,memory,bank,trials):
    """Older specialist checkpoints have no provenance for reusing labels."""
    version = saved.get("evidence_version",2)
    if type(version) is not int or version not in (1,2,EVIDENCE_VERSION):
        raise ValueError("专项复验版本不兼容")
    if version != EVIDENCE_VERSION:
        return False
    optimizer.load_state_dict(saved["optimizer"])
    memory.extend(unpack(saved["memory"]))
    bank.extend(restore_comparisons(saved["experience"]))
    if "trials" in saved:
        trials.extend(restore_comparisons(saved["trials"]))
    return True


def _seeds(run, requested, saved):
    # Retain historical deals on same-run restart. A new continuation
    # allocates its own held-out deals in _next_deals.
    if requested is not None:
        return requested, requested
    if saved:
        old = saved["identity"]
        return old["seed"], old.get("exam_seed",old["seed"])
    base = 261226042
    return (base + int(run.rsplit("-",1)[1]) * 1_000_003) % 2**31, base


def _previous_checkpoints(folder,identity,requested="auto"):
    """Only inspect completed, matching practice runs before this run number."""
    pattern = re.compile("specialist-"+re.escape(identity["leader"].lower())+r"-([0-9]{3,42})")
    index = pattern.fullmatch(folder.name)
    if not index:
        return
    prior = [(int(m[1]),d) for d in folder.parent.iterdir()
             if (requested=="auto" or requested==d.name)
             and (m:=pattern.fullmatch(d.name)) and int(m[1])<int(index[1])]
    keys = ("format","leader","parent","digest","practice","exam","budget","deck_schema","odds_schema")
    for _,d in sorted(prior,reverse=True):
        path = d/"checkpoint.pt"
        try:
            if not path.is_file() or path.resolve()!=path.absolute():
                continue
            data = torch.load(path,map_location="cpu",weights_only=True,mmap=True)
            if data.get("evidence_version")!=EVIDENCE_VERSION or not isinstance(data.get("ledger"),dict):
                continue
            old, report = data["identity"], data["report"]
            if (any(old[k]!=identity[k] for k in keys) or report["status"]!="complete"
                    or old["run"]!=d.name or report["run"]!=d.name
                    or not 0<old["target"]==report["games"]==report["target"]
                    or any(old[k]!=report[k] for k in ("leader","parent"))):
                continue
        except (OSError,ValueError,RuntimeError,KeyError,IndexError,TypeError,AttributeError,EOFError,UnpicklingError):
            continue
        yield d,data


def _previous_ledger(folder,identity):
    for d,data in _previous_checkpoints(folder,identity):
        return d.name,data["ledger"]
    return None,None


def _starting_checkpoint(folder,identity,requested):
    """A new round inherits *one* bound snapshot, never a mixture of runs."""
    if requested=="fresh":
        return {}
    for d,data in _previous_checkpoints(folder,identity,requested):
        required = ("model","optimizer","rng","torch_rng","memory","experience","trials")
        path = d/"preview.pt"
        if (not all(k in data for k in required) or path.resolve()!=path.absolute()
                or not _published(d,data["report"])):
            continue
        # A completed run must contain the same network that was published
        # for play. Never attach another model's optimizer or examples to it.
        preview = torch.load(path,map_location="cpu",weights_only=True)
        state = data["model"]
        if (preview.get("schema")!=SCHEMA or
                any(preview.get(k)!=data["report"][k] for k in ("run","leader","parent","games","target"))
                or state.keys()!=preview["model"].keys()
                or any(not torch.equal(w,preview["model"][k]) for k,w in state.items())):
            raise ValueError(f"{d.name} 的专项存档和试玩模型不一致，无法继承")
        return data
    if requested!="auto":
        raise ValueError("指定专项起点必须是同一正式版、领袖、构筑和规则下已完成的较早轮次")
    return {}


def _next_deals(identity,prior,explicit):
    """Keep a compact history even if an earlier folder is later archived.

    The training and examination streams are disjoint in game_seed. Within
    each stream the shuffles form a fixed-stride cycle, so two ranges can
    overlap only when one contains the other's starting deal.
    """
    old = prior["identity"]
    history = [*prior.get("deal_history",()),
               (old["seed"],old["target"],old.get("exam_seed",old["seed"]),old["pairs"])]
    def overlaps(left,n,right,m):
        a,b = game_seed(left,0,False),game_seed(right,0,False)
        return (any(game_seed(right,i,False)==a for i in range(m))
                or any(game_seed(left,i,False)==b for i in range(n)))
    # The caller can select a seed explicitly. Never silently alter one.
    seed = identity["seed"]
    for _ in range(len(history)*2+1):
        for a,n,b,m in history:
            if overlaps(seed,identity["target"],a,n):
                seed = game_seed(a,n,False)-1
                break
            if overlaps(seed,identity["pairs"],b,m):
                seed = game_seed(b,m,False)-1
                break
        else:
            identity.update(seed=seed,exam_seed=seed)
            return history
        if explicit:
            raise ValueError("指定种子会重复此前的训练或检验牌序，请更换或省略 --seed")
    raise ValueError("找不到未使用的训练和检验牌序")


def _load_ledger(folder,identity,saved):
    from learner.accumulation import Ledger
    if saved:
        valid = (saved.get("evidence_version")==EVIDENCE_VERSION
                 and saved["identity"]["budget"]==identity["budget"])
        return None, Ledger.restore(saved.get("ledger") if valid else None)
    source,payload = _previous_ledger(folder,identity)
    return source, Ledger.restore(payload)


def _published(folder,report):
    """Leave completed reports intact but finish a torn checkpoint publication."""
    if report["status"]!="complete" or not (folder/"训练进度.md").is_file():
        return False
    try:
        progress = json.loads((folder/"progress.json").read_text(encoding="utf-8"))
        marker = json.loads((folder/"preview.json").read_text(encoding="utf-8"))
        return (isinstance(progress,dict) and isinstance(marker,dict)
                and progress.get("status")=="complete"
                and all(progress.get(k)==marker.get(k)==report[k]
                        for k in ("run","leader","games","target","parent"))
                and marker.get("previewSha256")==sha256((folder/"preview.pt").read_bytes()).hexdigest())
    except (ValueError,OSError):
        return False


def train(args, folder):
    from verify_learning import display_names
    torch.set_num_threads(1)
    path = folder / "checkpoint.pt"
    saved = torch.load(path, map_location="cpu", weights_only=True) if path.exists() else {}
    requested = getattr(args,"continue_from","auto")
    explicit_seed = args.seed is not None
    args.seed,exam_seed = _seeds(args.run,args.seed,saved)
    if not saved and (folder/"preview.pt").exists():
        raise ValueError("存在试玩模型但缺少训练存档，停止以免覆盖")
    source = folder.parent / args.parent
    if not is_verified(source):
        raise ValueError("专项训练的固定对照需要已验收的正式模型")
    raw = (source / "policy.pt").read_bytes()
    parent = torch.load(BytesIO(raw), map_location="cpu", weights_only=True)
    if parent["schema"] != SCHEMA:
        raise ValueError("训练起点版本不一致")
    reference = parent["model"]
    practice, holdout = matchups(args.leader)
    with Client(timeout=90) as client:
        setups, _, training_id = deck_identity(client, practice)
        exam, _, exam_id = deck_identity(client, holdout)
    if any(s["decks"][0] != setups[0]["decks"][0] or s["decks"][0]["leader"] != args.leader
           for s in setups + exam):
        raise ValueError("学习席的构筑不一致")
    names = display_names([c for s in setups + exam for c in s["cards"]])
    budget = Budget(rate=.1, simulations=4, matched=True, recheck_worlds=args.recheck_worlds,
                    plan_per_seat=2, learner_seat=0 if args.only_leader else None)
    identity = dict(format=1, run=args.run, leader=args.leader, seed=args.seed, target=args.until,
                    parent=args.parent, digest=sha256(raw).hexdigest(), practice=training_id,
                    exam=exam_id, budget=asdict(budget), deck_schema=DECK_SCHEMA,
                    odds_schema=ODDS_SCHEMA, updates=args.updates, batch_size=args.batch_size,
                    parallel=args.parallel, pairs=args.pairs, exam_seed=exam_seed)
    if saved:
        saved["identity"].setdefault("exam_seed",saved["identity"]["seed"])
        saved["identity"]["budget"].setdefault("collect_outlook",False)
    if saved and saved["identity"] != identity:
        # A fixed-opponent run can add the other seat at a completed boundary.
        # The original report has no learning samples for the other seat.
        prior = dict(identity, budget=dict(identity["budget"], learner_seat=0))
        if args.only_leader or saved["identity"] != prior or saved["report"]["games"] >= args.until:
            raise ValueError("构筑、规则、训练设置或起点发生变化，不能覆盖已有存档")
    if saved:
        start_model = saved["report"].get("start_model",args.parent)
        if requested!="auto" and start_model!=(args.parent if requested=="fresh" else requested):
            raise ValueError("同轮续训不能更换专项起点，请使用新的任务编号")
        if _published(folder,saved["report"]):
            print("本次专项训练与验证已完成",flush=True)
            return
        prior = {}
        history = saved.get("deal_history",[])
        start_weights = saved.get("start_weights")
        if (start_weights is None)!=(start_model==args.parent):
            raise ValueError("存档中的起点权重与专项来源不符，无法进行独立对照")
    else:
        prior = _starting_checkpoint(folder,identity,requested)
        history = _next_deals(identity,prior,explicit_seed) if prior else []
        args.seed,exam_seed = identity["seed"],identity["exam_seed"]
        start_model = prior["identity"]["run"] if prior else args.parent
        start_weights = prior.get("model")
    torch.manual_seed(args.seed)
    rng = np.random.default_rng(args.seed)
    state = saved or prior
    model = Network()
    model.load_state_dict(state.get("model", reference))
    for head in (model.tactics, model.turn_head, model.basics):
        if head is not None:
            head.requires_grad_(False)
    optimizer = torch.optim.AdamW((p for p in model.parameters() if p.requires_grad),
                                  lr=.00009, weight_decay=.01)
    memory, bank = deque(maxlen=MEMORY), deque(maxlen=LIMIT)
    trials = deque(maxlen=LIMIT)
    report = dict(leader=args.leader, run=args.run, parent=args.parent, games=0, target=args.until,
                  counts={}, first=0, first_wins=0, wins=0, by_rival={}, examples=[],
                  evaluation=None, status="training", seconds=0., updates=0,
                  start_model=start_model,inherited_games=0,inherited_updates=0)
    if not state:
        from learner.accumulation import Ledger
        ledger = Ledger()
        print(f"本轮从正式版 {args.parent} 开始，不继承专项记录。",flush=True)
        enable_finishing(model,reference,optimizer)
        if model.rule_adapter is None:
            report["ruleCourse"] = enable_rule_learning(model,optimizer)
        elif parent.get("ruleCourse"):
            report["ruleCourse"] = parent["ruleCourse"]
    else:
        _,ledger = _load_ledger(folder,identity,state)
        restored = _restore_learning(state,optimizer,memory,bank,trials)
        rng.bit_generator.state = state["rng"]
        torch.set_rng_state(state["torch_rng"])
        if saved:
            report = saved["report"]
            if not restored and report["status"]!="complete":
                report.update(memory=0,bank=0,evidence_upgrade_at=report["games"])
                print("沿用专项网络和已有进度，旧版复验记录和优化器状态不参与后续学习。",flush=True)
        else:
            old = prior["report"]
            if (not restored or len(memory)!=old["memory"] or len(bank)!=old["bank"]
                    or len(trials)!=len(prior["trials"]["labels"])):
                raise ValueError("前一轮专项训练的复习记录不完整")
            report.update(ledger_source=start_model,
                          inherited_games=old.get("inherited_games",0)+old["games"],
                          inherited_updates=old.get("inherited_updates",0)+old["updates"],
                          inherited_memory=len(memory),inherited_bank=len(bank),inherited_trials=len(trials),
                          memory=len(memory),bank=len(bank))
            if old.get("ruleCourse"):
                report["ruleCourse"] = old["ruleCourse"]
            print(f'从 {start_model} 接续，已练 {report["inherited_games"]} 局，'
                  f'带入 {len(memory)} 手记忆、{len(bank)} 条复验和 {len(trials)} 条推演比较。',flush=True)
    resuming = bool(saved)
    del saved, prior, state
    # Resume old games without changing their optimizer order. A specialist
    # that predates isolation gets its own endgame copy of its current play.
    if model.finishing is None and report["status"]!="complete":
        enable_finishing(model,model.state_dict(),optimizer)
    model.separate_experts()
    remember(bank,(),trials=trials)
    if not args.only_leader and "both_from" not in report:
        report["both_from"] = report["games"] + 1

    def save():
        # A single snapshot commits network, optimizer, sampling streams and counters together.
        write(path, dict(identity=identity, evidence_version=EVIDENCE_VERSION,
                         model=cpu_weights(model), optimizer=optimizer.state_dict(),
                         start_weights=start_weights,deal_history=history,
                         trials=save_comparisons(trials), ledger=ledger.dump(),
                         rng=rng.bit_generator.state, torch_rng=torch.get_rng_state(),
                         memory=pack(memory), experience=save_comparisons(bank), report=report))
        publish(folder, report, names, model)

    mode = "只学左侧" if args.only_leader else f'自第 {report["both_from"]} 局起双方学习'
    print(f'{args.run} {report["games"]}/{args.until}，每局都有 {args.leader}，{mode}，'
          f'训练对手 {len(setups)}，另留 {len(exam)} 位检验，检验时对手固定为 {args.parent}', flush=True)
    # Pin the selected source before the first deal. Even a failed first
    # batch can resume without rescanning or reading the source run again.
    if not resuming:
        save()
    else:
        publish(folder, report, names, model)
    if report["status"] == "complete":
        return
    with workers(args.workers) as execute:
        while report["games"] < args.until:
            start = report["games"]
            end = min(start + args.parallel, args.until)
            batch = groups(start, end, len(setups), args)
            print(f"开始第 {start+1} 至 {end} 局", flush=True)
            clock = time.monotonic()
            games = schedule(execute, setups, batch, cpu_weights(model),
                             reference if args.only_leader else None, budget, True)
            metrics = learn_every_decision(model, optimizer, memory, games, rng, args, bank, trials,ledger=ledger)
            examples, _ = changes(model, games, allow_unchanged=bool(args.recheck_worlds))
            track(report, batch, games, setups, metrics, examples)
            report["seconds"] += time.monotonic() - clock
            report["status"] = "evaluating" if end == args.until else "training"
            report["memory"] = len(memory)
            report["bank"] = len(bank)
            if games[0].log:
                write(folder / "最近一局.json", games[0].log)
            save()
            print(f'{end}/{args.until}，胜 {report["wins"]}，本批学习 {metrics["covered"]} 手，'
                  f'其中对手 {sum(g.counts["samples_seat_1"] for g in games)} 手，'
                  f'复测通过 {metrics["preferences"]} 手，累计 {report["seconds"]:.1f} 秒', flush=True)
        print(f"开始独立对照 {args.pairs} 组，停止更新权重", flush=True)
        result = evaluate(execute, exam, cpu_weights(model), reference, exam_seed, args.pairs,
                          start=start_weights)
        if start_weights is not None:
            report["start_evaluation"] = result.pop("start_evaluation")
        report["evaluation"] = result
        if bank:
            from learner.experience import alignment_details
            report["bank_alignment"] = alignment_details(bank,start_weights or reference,model)
        report["status"] = "complete"
        save()
        for key,label in (("start_evaluation","本轮起点 "+start_model),("evaluation","正式版 "+args.parent)):
            if trial:=report.get(key):
                print(f'相对{label}，同牌序 {trial["pairs"]} 组，胜局从 {trial["before_wins"]} '
                      f'变为 {trial["after_wins"]}，{trial["verdict"]}。',flush=True)


def supervise(folder):
    # A failed batch restarts from the last complete snapshot. Never increase the game target.
    command = [sys.executable, "-B", "-u", "-X", "utf8", __file__,
               *[x for x in sys.argv[1:] if x != "--supervise"]]
    failures = 0
    while True:
        path = folder / "checkpoint.pt"
        before = path.stat().st_mtime_ns if path.exists() else None
        code = subprocess.call(command)
        if code in (0, 73):
            return code
        if path.exists() and path.stat().st_mtime_ns != before:
            failures = 0
        failures += 1
        if failures > 3:
            print("同一存档连续重试失败，已保留进度，请检查错误日志", flush=True)
            return code
        print(f"训练进程异常退出 {code}，将按存档重试 {failures}/3", flush=True)
        time.sleep(10 * failures)


def main():
    parser = ArgumentParser()
    parser.add_argument("--leader", required=True)
    parser.add_argument("--run", required=True)
    parser.add_argument("--parent", required=True)
    parser.add_argument("--continue-from", default="auto",
                        help="默认接续最近兼容的已完成专项。可填较早的专项任务名，或 fresh 从正式版重新开始")
    parser.add_argument("--until", type=int, required=True)
    parser.add_argument("--workers", type=int, default=8)
    parser.add_argument("--seed", type=int, default=None)
    parser.add_argument("--supervise", action="store_true")
    parser.add_argument("--only-leader", action="store_true", help="只训练指定领袖，右侧使用固定旧版")
    parser.set_defaults(updates=5, batch_size=48, recheck_worlds=6, parallel=16, pairs=65)
    args = parser.parse_args()
    if (not re.fullmatch(r"[A-Z]+[0-9]+-[0-9]{3}", args.leader)
            or not re.fullmatch("specialist-" + re.escape(args.leader.lower()) + "-[0-9]{3,42}", args.run)
            or (args.continue_from not in ("auto","fresh") and not re.fullmatch(
                "specialist-" + re.escape(args.leader.lower()) + "-[0-9]{3,42}",args.continue_from))
            or not re.fullmatch(r"(learn|basics)-[0-9]{3,}", args.parent)
            or not 1 <= args.until <= 1_000_000 or not 1 <= args.workers <= 16
            or (args.seed is not None and args.seed < 0)):
        parser.error("请检查专项任务名、领袖、起点、局数和并行数")
    folder = ROOT / "runs" / args.run
    folder.mkdir(parents=True, exist_ok=True)
    if folder.resolve() != folder:
        raise ValueError("专项训练目录不能使用链接")
    if args.supervise:
        return supervise(folder)
    try:
        with exclusive(folder):
            train(args, folder)
    except RuntimeError as exc:
        if "请勿重复启动" in str(exc):
            print(str(exc), flush=True)
            return 73
        raise
    return 0


if __name__ == "__main__":
    sys.exit(main())
