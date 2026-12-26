"""Frozen, paired evaluations. Never train on these continuations or outcomes."""
from __future__ import annotations

from concurrent.futures import ProcessPoolExecutor, as_completed
from copy import deepcopy
from hashlib import sha256
import json
import multiprocessing

import torch

from cardlab import Client
from .drill_exam import arena, summarize
from .drill_match import run_blind
from .features import DECK_SCHEMA, SCHEMA
from .model import Network
from .storage import training_copy, write
from .turn_data import TASKS, NAMES, collect, start_seed


def _evaluate(setup, rows, before, after, replays):
    torch.set_num_threads(1)
    old, new = Network(), Network()
    old.load_state_dict(before)
    new.load_state_dict(after)
    with Client(timeout=180) as client:
        return run_blind(client,setup,rows,old,new,save_dir=replays,max_steps=2000,batch_size=32)


def _play(folder, sets, setups, args, old, net):
    # Matching seeds and revisions can occur in different lists for the same
    # leader. Bind cached game results to the actual deck and card definitions.
    digest = sha256(json.dumps([DECK_SCHEMA, setups], sort_keys=True).encode())
    for network in (old,net):
        for weights in network.state_dict().values():
            digest.update(weights.numpy().tobytes())
    cache = folder/("matches-"+digest.hexdigest()[:16])
    cache.mkdir(exist_ok=True)
    pending, all_rows = {}, []
    with ProcessPoolExecutor(max_workers=args.workers,mp_context=multiprocessing.get_context("spawn")) as pool:
        for data in sets:
            for index, setup in enumerate(setups):
                rows = data.blind[index]
                for i in range(0,len(rows),64):
                    group = rows[i:i+64]
                    path = cache/f"{data.split}-{index}-{i}.json"
                    if path.exists():
                        records = json.loads(path.read_text("utf-8"))
                        if [(x["seed"],x["task"],x["revision"]) for x in group] == [
                                (x["seed"],x["task"],x["revision"]) for x in records]:
                            all_rows.extend(records)
                            continue
                    save = folder/"复盘" if i==0 else None
                    future = pool.submit(_evaluate,setup,group,old.state_dict(),net.state_dict(),save)
                    pending[future] = path,index
        for j, future in enumerate(as_completed(pending),1):
            path, index = pending[future]
            records = future.result()
            for r in records:
                r["pairing"] = index
            write(path,records)
            all_rows.extend(records)
            if j % 4 == 0 or j == len(pending):
                print(f"已核对 {len(all_rows)} 对局面",flush=True)
    if len({(x["seed"],x["task"]) for x in all_rows}) != len(all_rows):
        raise ValueError("重复的考试样本")
    return sorted(all_rows,key=lambda r:(r["seed"],r["task"]))


def statistics(rows):
    result = {}
    for task in NAMES:
        group = [r for r in rows if r["task"]==task]
        total = summarize(group)
        by_life = {str(n):summarize([r for r in group if min(r["life"],3)==n]) for n in range(4)}
        result[task] = dict(total=total,life=by_life)
        if task in TASKS:
            complete = [r for r in group if not r["truncated"]]
            result[task]["changed"] = sum(r["first_change"] is not None for r in complete)
            fields = ("turn_success","leader_attacks","attaches","blocks","spent","accepted")
            for arm in ("before","after"):
                result[task][arm] = {f:sum((r[arm+"_"+f] or 0) for r in complete) for f in fields}
            case = next((r for r in complete if r.get("after_replay")), None)
            if case:
                result[task]["example"] = case
    return result


def passed(report, duel):
    # The two turn tasks must improve independently. Recheck Stage I without
    # accepting a material drop in either metric or any lost zero-Life result.
    for task in ("lethal","defense"):
        total, zero = report[task]["total"], report[task]["life"]["0"]
        if (total["n"] < 100 or total["cuts"] or zero["n"] < 30 or zero["lost"] or
                total["before"] - total["after"] > total["n"]*.02):
            return False
    return bool(duel["promote"] and all(report[t]["total"]["improved"] for t in TASKS))


def final_exam(folder, args, parent, old, net, config, progress, seen, exams):
    print("候选已冻结，开始回合实打和第一阶段复测",flush=True)
    sets = [collect(folder,split,exams,args,seen) for split in ("exam","retention")]
    rows = _play(folder,sets,exams,args,old,net)
    write(folder/"blind.json",rows)
    report = statistics(rows)
    for task, data in report.items():
        s = data["total"]
        print(NAMES[task],s["before"],"→",s["after"],"/",s["n"],"截断",s["cuts"],flush=True)
    print("整局换边",args.pairs*2,"场",flush=True)
    duel, details = arena(args,exams,old.state_dict(),net.state_dict(),base=start_seed(args.seed,"arena"))
    write(folder/"arena.json",details)
    promote = passed(report,duel)
    tests = dict(config=config,progress=progress,blind=report,duel=duel,promoted=promote)
    write(folder/"exam.json",tests)
    print("换边对照",duel,"晋级",promote,flush=True)
    from .turn_report import markdown
    write(folder/"回合训练报告.md",markdown(tests))
    if promote:
        _,opt = training_copy(net,continuation=bool(parent.get("parent")))
        saved = dict(parent,model=net.state_dict(),optimizer=opt.state_dict(),pending=0,
                     reference=deepcopy(net.state_dict()),reference_games=parent["games"],
                     tests=[],report={},target=parent["games"],turn=config)
        policy = dict(games=parent["games"],schema=SCHEMA,model=net.state_dict())
        write(folder/"latest.pt",saved)
        write(folder/"metrics.json",dict(games=parent["games"],target=parent["games"],pending=0,turn=tests))
        write(folder/"champion.pt",policy)
        write(folder/"policy.pt",policy)
    write(folder/"complete.json",dict(promoted=promote))
    print(folder/"回合训练报告.md",flush=True)
