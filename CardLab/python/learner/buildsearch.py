"""Multi-card proposals and a held-out decision rule for one local deck search."""
from __future__ import annotations

from collections import Counter
from math import comb
import random

# One group uses the same order, opponent and starting seat for every surviving deck.
STAGES = (("初筛", 6), ("加赛", 12), ("新牌序复验", 32))


def _edit(cards, changes):
    """Edit the original slots. Never cut a newly added card in a package."""
    remaining = list(cards)
    result = list(cards)
    for cut, add in changes:
        if cut == add or cut not in remaining:
            return None
        i = remaining.index(cut)
        result[i] = add
        remaining[i] = None
    return result


def _change(cards, other):
    before, after = Counter(cards), Counter(other)
    added, removed = sorted((after-before).elements()), sorted((before-after).elements())
    names = list(dict.fromkeys(added + removed))
    return dict(add="、".join(added), cut="、".join(removed),
                changes="，".join(f"{k} {before[k]}→{after[k]}" for k in names))


def propose(builder, client, state):
    """One copy-count experiment and up to two packages, all relative to the incumbent."""
    leader, cards = state["leader"], state["cards"]
    deck = dict(leader=leader, cards=cards)
    catalog = builder.catalog
    proposals = builder.candidates(deck, limit=80)
    counts = Counter(cards)
    turns = state["rounds"]
    seen = {tuple(sorted(cards))}

    def capacity(key):
        return min(4, catalog[key].get("copyLimit") or 4)

    def viable(new):
        return (new and tuple(sorted(new)) not in seen and
                all(n <= capacity(k) for k, n in Counter(new).items()) and
                builder.compatible(dict(leader=leader, cards=new)))

    def option(new, why, **extra):
        return dict(cards=new, reason=why, **_change(cards, new), **extra,
                    pairs=0, base_wins=0, trial_wins=0, gained=0, lost=0, records=[])

    # Alternate between trying new cards and varying current inclusions.
    # Use a fixed order of replacements per target, so adjacent counts differ minimally.
    def closeness(key, target):
        a, b = catalog[key], catalog[target]
        return (a["kind"] != b["kind"], abs(a["cost"]-b["cost"]),
                abs(a["counter"]-b["counter"]), -counts[key], key)

    prior = Counter(state.get("tested", {}))
    new_ids = list(dict.fromkeys(p["add"] for p in proposals if p["add"] not in counts))
    present = sorted(counts)
    targets = (present + new_ids) if turns % 2 == 0 else (new_ids + present)
    targets.sort(key=lambda key: (prior[key], (key in counts) != (turns % 2 == 0)))
    best = []
    for target in targets:
        others = sorted((k for k in counts if k != target), key=lambda k: closeness(k, target))
        add_ids = [p["add"] for p in proposals if p["cut"] == target and p["add"] != target]
        cut_ids = [p["cut"] for p in proposals if p["add"] == target and p["cut"] != target]
        for p in proposals:
            if p["add"] != target and p["add"] not in counts:
                add_ids.append(p["add"])
        found = []
        for direction, choices in ((1, cut_ids + others), (-1, add_ids[:8] + others + add_ids[8:])):
            choices = list(dict.fromkeys(choices))
            changes = []
            for n in range(counts[target] + direction, capacity(target)+1 if direction > 0 else -1, direction):
                for key in choices:
                    change = (key, target) if direction > 0 else (target, key)
                    trial = _edit(cards, changes + [change])
                    if viable(trial):
                        changes.append(change)
                        found.append(option(trial, f"张数对照。{target} 从 {counts[target]} 张改为 {n} 张，"
                                            "其余变动用于保持 50 张。", target=target, copies=n))
                        break
                else:
                    break
        if len(found) > len(best):
            best = found
        if len(best) == 4:
            break
    choices = best
    seen.update(tuple(sorted(c["cards"])) for c in choices)
    packages = 0
    # One fresh trial of the preceding round's inconclusive but leading finalist.
    # It gets no extra score or inherited wins and cannot displace a dose level.
    retry = state.get("retry")
    if retry:
        matching = next((v for v in choices if Counter(v["cards"]) == Counter(retry["cards"])), None)
        if matching:
            matching.update(retest=True, reason="上轮复验领先但证据不足，本轮重新比较。" + matching["reason"])
        elif viable(retry["cards"]):
            seen.add(tuple(sorted(retry["cards"])))
            choices.append(option(retry["cards"], f"第 {turns} 轮复验领先但证据不足，"
                                  "本轮重新参加初筛，旧成绩不计入本轮。", retest=True))
            packages += 1

    # Score new building blocks using prior head-to-head changes. This only
    # orders the next experiments, never credits an individual card with a win.
    def preference(p):
        stats = state.get("explored", {}).get(p["add"], [0, 0])
        return (stats[1] / (stats[0]+8), -stats[0])

    ordered = sorted(proposals, key=preference, reverse=True)
    if ordered:
        pivot = (turns*3) % len(ordered)
        anchors = ordered[:1] + ordered[pivot:] + ordered[:pivot]
        for anchor in anchors:
            target = anchor["add"]
            theme = set(catalog[target].get("traits") or [])
            def affinity(p):
                a = catalog[p["add"]]
                return (p["add"] != target, len(theme.intersection(a.get("traits") or [])), preference(p))
            edits = [(anchor["cut"], target)]
            want = 2 + ((turns + packages*2) % 3)
            for p in sorted(ordered, key=affinity, reverse=True):
                if p["add"] in {pair[0] for pair in edits} or p["cut"] in {pair[1] for pair in edits}:
                    continue
                change = (p["cut"], p["add"])
                new = _edit(cards, edits+[change])
                if viable(new):
                    edits.append(change)
                if len(edits) == want:
                    break
            trial = _edit(cards, edits)
            if len(edits) < 2 or not viable(trial) or len(set(add for _, add in edits)) < 2:
                continue
            seen.add(tuple(sorted(trial)))
            common = set.intersection(*(set(catalog[k].get("traits") or []) for _, k in edits))
            theme_note = f"新增卡共有特征 {'、'.join(sorted(common))}。" if common else ""
            choices.append(option(trial, f"组合试验，一起调整 {len(edits)} 个位置。{theme_note}"
                                  + anchor["reason"] + " 只判断整组表现。"))
            packages += 1
            if packages == 2:
                break
    if not choices and ordered:
        for p in ordered:
            trial = _edit(cards, [(p["cut"], p["add"])])
            if viable(trial):
                choices.append(option(trial, p["reason"]))
                break
    if not choices:
        raise ValueError("没有找到符合该领袖限制的试验构筑，已保留原牌表。")
    checks = client.batch([dict(op="deckCheck", deck=dict(leader=leader, cards=x["cards"])) for x in choices])
    valid = [x for x, check in zip(choices, checks, strict=True) if check["valid"]]
    if not valid:
        raise ValueError("本轮备选均未通过模拟器校验。")
    return valid


def make_plan(weights, seed, number):
    """Fresh, reproducible shuffles. The final set is never used to select a finalist."""
    rng = random.Random(f"build/{seed}/{number}")
    names = sorted(k for k in weights if weights[k] > 0)
    if not names:
        raise ValueError("请至少保留一个正权重对手。")
    result = []
    for phase, size in STAGES:
        orders = [0, 1] * (size//2)
        rng.shuffle(orders)
        selected = rng.choices(names, [weights[k] for k in names], k=size)
        for opponent, first in zip(selected, orders, strict=True):
            index = (number-1)*sum(n for _, n in STAGES)+len(result)
            result.append((opponent, 1 + (seed+index*104729) % 1_000_000_000, first))
    return result


def begin(state, proposals, weights):
    return dict(index=state["rounds"]+1, original=state["cards"].copy(), trials=proposals,
                plan=make_plan(weights, state["seed"], state["rounds"]+1), weights=weights,
                stage=0, offset=0, survivors=list(range(len(proposals))), games=0)


def record(search, plan, results):
    """Count the shared incumbent once, while keeping each candidate's paired comparison."""
    phase = search["stage"]
    if len(results) != len(search["survivors"]):
        raise ValueError("试验结果缺少部分方案")
    for i, batch in enumerate(results):
        if len(batch) != len(plan) or any((row["base"], row["base_turns"]) !=
                (ref["base"], ref["base_turns"]) for row, ref in zip(batch, results[0])):
            raise ValueError("共用对照结果不一致")
        entry = search["trials"][search["survivors"][i]]
        for (opponent, seed, first), row in zip(plan, batch, strict=True):
            entry["pairs"] += 1
            entry["base_wins"] += int(row["base"])
            entry["trial_wins"] += int(row["trial"])
            entry["gained"] += int(row["trial"] and not row["base"])
            entry["lost"] += int(row["base"] and not row["trial"])
            entry["records"].append(dict(stage=phase, opponent=opponent, seed=seed, first=first, **row))
    search["offset"] += len(plan)
    played = (len(results)+1)*len(plan)
    search["games"] += played
    return played


def confirm(records):
    """Exact one-sided paired sign test, exclusively on unseen verification seeds."""
    rows = [row for row in records if row["stage"] == 2]
    if len(rows) != STAGES[-1][1] or len({row["seed"] for row in rows}) != len(rows):
        raise ValueError("新牌序验证尚未完成或样本重复")
    gain = sum(bool(row["trial"] and not row["base"]) for row in rows)
    loss = sum(bool(row["base"] and not row["trial"]) for row in rows)
    n = gain + loss
    p = sum(comb(n, k) for k in range(gain, n+1))/(2**n)
    return dict(gained=gain, lost=loss, probability=p, pairs=len(rows), accepted=gain>loss and p<=.05,
                base_wins=sum(int(r["base"]) for r in rows), trial_wins=sum(int(r["trial"]) for r in rows))


def advance(search):
    """Return True if the round is over, otherwise continue on the selected subset."""
    stage = search["stage"]
    if search["offset"] != sum(n for _, n in STAGES[:stage+1]):
        return False
    trials = search["trials"]
    def evidence(i):
        return trials[i]["gained"] - trials[i]["lost"], -trials[i]["lost"]

    def distance(a, b):
        return sum((Counter(a)-Counter(b)).values())

    ranked = sorted(search["survivors"], key=lambda i: (
        evidence(i), distance(trials[i]["cards"], search["original"]), -i), reverse=True)
    if stage == 0 and len(ranked) > 2:
        # With tied results, avoid spending both slots on nearly identical counts.
        first = trials[ranked[0]]
        ranked[1:] = sorted(ranked[1:], key=lambda i: (
            evidence(i), bool(trials[i].get("target")) != bool(first.get("target")),
            distance(trials[i]["cards"], first["cards"])), reverse=True)
    if stage == 2:
        winner = trials[ranked[0]]
        result = confirm(winner["records"])
        winner["confirmation"] = result
        winner["adopted"] = result["accepted"]
        winner["summary"] = (f"新牌序 {result['pairs']} 组，原版赢 {result['base_wins']}，"
                             f"试验版赢 {result['trial_wins']}，多赢 {result['gained']} 组，"
                             f"反被原版赢 {result['lost']} 组。" +
                             ("采用这组调整。" if result["accepted"] else "优势证据不足，保留原版。"))
        return True
    remaining = ranked[:2] if stage == 0 else [i for i in ranked[:1] if trials[i]["gained"] > trials[i]["lost"]]
    for i in ranked:
        if i not in remaining:
            trials[i]["summary"] = "初筛后未进入前两名。" if stage == 0 else "加赛后未取得领先或未排第一。"
    if not remaining:
        return True
    search["survivors"] = remaining
    search["stage"] += 1
    return False
