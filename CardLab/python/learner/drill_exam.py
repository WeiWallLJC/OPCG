"""One held-out test, with no corrective updates after seeing test positions."""
from __future__ import annotations


from copy import deepcopy
from math import comb

from cardlab import Client
from .arena import Budget, Episode, paired_result
from .drill_data import collect_set
from .drill_match import run_blind
from .drills import TASKS, TITLES, cache_prior, assess, course_head
from .features import SCHEMA
from .storage import training_copy, write
from .drill_report import markdown
from .workers import workers


def summarize(rows):
    complete = [x for x in rows if not x["truncated"]]
    n = len(complete)
    gained = sum(not x["before"] and x["after"] for x in complete)
    lost = sum(x["before"] and not x["after"] for x in complete)
    pairs = gained+lost
    p = sum(comb(pairs,k) for k in range(gained,pairs+1))/2**pairs
    result = dict(n=n, cuts=len(rows)-n, gained=gained, lost=lost, p=p)
    for arm in ("before","after"):
        result[arm] = sum(x[arm] for x in complete)
        result[arm+"_spent"] = sum(x[arm+"_spent"] for x in complete)
        result[arm+"_counter"] = sum(x[arm+"_counter"] for x in complete)
        result[arm+"_paid"] = sum(x[arm+"_spent"] > 0 for x in complete)
    result["improved"] = n >= 100 and gained > lost and p <= .025 and result["cuts"] == 0
    return result


def defense_case(v):
    """Post-match diagnostics only, never used as a training target or grading rule."""
    if v["phase"] != "counter":
        return "block"
    gap = v["battle"]["attackPower"] - v["battle"]["defensePower"]
    hand = [a["amount"] for a in v["actions"] if a["kind"] == "counter"]
    if gap < 0:
        return "safe"
    if any(n > gap for n in hand):
        return "single"
    if any(a["kind"] not in ("counter","resolve") for a in v["actions"]):
        return "event"
    return "multi" if sum(hand) > gap else "insufficient"


def breakdown(rows):
    result = {}
    for key in ("safe", "single", "single0", "multi", "insufficient", "block", "event"):
        group = [r for r in rows if r.get("case") == key or
                 (key == "single0" and r.get("case") == "single" and r["life"] == 0)]
        result[key] = summarize(group)
    return result


def blind_games(exam, decks, old, new, folder):
    results = []
    with Client(timeout=90) as c:
        for index, setup in enumerate(decks):
            rows = exam.blind[index]
            played = run_blind(c, setup, rows, old, new, save_dir=folder/"复盘")
            for row, result in zip(rows, played, strict=True):
                v = row["view"]
                if row["task"] == "defense":
                    battle = v["battle"]
                    result["already_safe"] = battle["defensePower"] > battle["attackPower"]
                    result["case"] = defense_case(v)
                result["pairing"] = index
                results.append(result)
    if len(set((x["task"],x["seed"]) for x in results)) != len(results):
        raise ValueError("同一原局重复计入一项盲测")
    write(folder/"blind.json", results)
    report = {}
    for task in TASKS:
        group = [x for x in results if x["task"] == task]
        report[task] = dict(total=summarize(group),
                            levels=[summarize([x for x in group if x["level"]==n]) for n in (1,2,3)],
                            life=[summarize([x for x in group if x["life"]==n]) for n in (0,1)])
        print(TITLES[task],"实打",report[task]["total"],flush=True)
    report["safe"] = summarize([x for x in results if x.get("already_safe")])
    report["threat"] = summarize([x for x in results if x.get("already_safe") is False])
    report["cases"] = breakdown(results)
    return report


def arena(args, setups, old_weights, new_weights, *, base=None):
    # The two games in each pair have the same deck mapping, shuffle and first
    # player. No search or teacher at inference.
    if base is None:
        base = 2_110_000_000 + args.seed*200000 + 150000
    games, details = [], []
    with workers(args.workers) as execute:
        jobs = []
        for i in range(0,args.pairs,2):
            group = [Episode(base+j, j%2, seat)
                     for j in range(i, min(i+2,args.pairs)) for seat in (0,1)]
            jobs.append((setups[(i//2)%len(setups)],group,new_weights,old_weights,Budget(),False))
            if len(jobs)==args.workers or i+2>=args.pairs:
                for batch in execute(jobs):
                    games.extend(batch)
                    for g in batch:
                        details.append(dict(seed=g.seed,first=g.first,seat=g.candidate,
                                            pairing=((g.seed-base)//2)%len(setups), **g.final))
                jobs = []
    return paired_result(games), details


def final_exam(folder, args, parent, old, net, config, progress, seen, exams):
    # Freeze the candidate and its identity before a single exam is read.
    policy = dict(games=parent["games"], schema=SCHEMA, model=net.state_dict())
    write(folder/"candidate.pt", policy)
    print("候选权重已冻结，开始独立考试",flush=True)
    exam = collect_set(folder, "exam", args.exam, exams, args, seen)
    cache_prior(old, exam)
    head = course_head(net)
    grades = {f"{task}-{i}":assess(head, exam.groups[task,i]) for task in TASKS for i in (1,2,3)}
    blind = blind_games(exam, exams, old, net, folder)
    tests = dict(config=config, progress=progress, grades=grades, exam=dict(exam.count), blind=blind)
    write(folder/"exam.json", tests)
    print(f"开始整局换边验证，共 {2*args.pairs} 场",flush=True)
    result, details = arena(args, exams, old.state_dict(), net.state_dict())
    write(folder/"arena.json", details)
    passed = all(v == 4 for v in progress["stages"][-1]["next"].values())
    promote = passed and all(blind[t]["total"]["improved"] for t in TASKS) and result["promote"]
    tests.update(duel=result, promoted=promote)
    write(folder/"exam.json", tests)
    print("换边对照",result,"正式晋级",promote,flush=True)
    if promote:
        # The original run remains unchanged. Carry memory and counters forward
        # but initialize fresh optimizer moments to include the tactical head.
        _,opt = training_copy(net,continuation=bool(parent.get("parent")))
        saved = dict(parent, model=net.state_dict(), optimizer=opt.state_dict(), pending=0,
                     reference=deepcopy(net.state_dict()), reference_games=parent["games"],
                     tests=[], report={}, target=parent["games"], drill=config)
        write(folder/"latest.pt", saved)
        write(folder/"metrics.json", dict(games=parent["games"],target=parent["games"],pending=0,drill=tests))
        write(folder/"champion.pt", policy)
        write(folder/"policy.pt", policy)

    write(folder/"专项训练报告.md", markdown(tests))
    print(folder/"专项训练报告.md",flush=True)
