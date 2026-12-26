"""Compare first live choices on held-out actor views. Only the practice lane yields cursors."""
from __future__ import annotations

from heapq import nsmallest
from itertools import islice
from math import comb
from pathlib import Path

import numpy as np

from .basics_exam import NAMES as BASIC_NAMES, measures
from .drill_data import materialize, read_windows
from .drills import fingerprint
from .experience import arm_index
from .model import infer
from .search import Point
from .selection import preferred


NAMES = {**BASIC_NAMES, "zero": "零血可守领袖却直接结算落败",
         "certain": "放弃确定胜利或有其他选择却走确定败局",
         "raw": "仅看网络单项最高分时会选中上述操作",
         "singlePass": "对方零血，有一个打点够的攻击者能打领袖却收手",
         "multiPass": "对方零血，有多个打点够的攻击者能打领袖却收手",
         "multiShare": "对方零血且有多个打点时，结束相对打脸的权重"}
# These moves can be good in context. Never train on a flag or prescribe the
# other network's answer. Unconditional pass frequency is descriptive only.
SIGNAL_ONLY = {"pass", "raw"}
STRICT = {"certain", "zero"}
PRESSURE = {"singlePass", "multiPass", "multiShare"}
MARGIN = {"short": .15, "full": .15}


def _plan(seed, games, decks, held):
    if seed is None:
        seed = 20261225
    if not (0 <= seed < 2**31 and 1 <= games <= 4096 and decks > 0):
        raise ValueError("检查批次的种子、局数或卡组无效")
    # Self-play and arena use 1..2 billion. Earlier probes start at 2.02 billion.
    # Leave enough space at the end of each lane for the largest possible batch.
    base = (2_010_000_000 if held else 2_001_000_000) + seed*104729 % (8_000_000-4096)
    size = min(8, max(1, games//decks))
    return [(i % decks, dict(seed=base+j, first=i//decks % 2, count=min(size, games-j),
                             samples=1, salt=0, score=False))
            for i, j in enumerate(range(0, games, size))]


def _attack_offer(v, moves):
    """Current public power and distinct sources, not a prediction of damage."""
    if v.get("phase") != "main" or v["other"]["life"] != 0:
        return None
    face = v["other"]["leader"]
    ends = [i for i, m in enumerate(moves) if m["kind"] == "end"]
    hits = [i for i, m in enumerate(moves) if m["kind"] == "attack"
            and m["target"] == face["uid"] and m["amount"] >= face["power"]]
    if not ends or not hits:
        return None
    # Leave known wins/losses to the strict outcome audit. In particular
    # a winning end-of-turn effect cannot be an alleged missed attack.
    facts = v.get("choiceFacts") or {}
    if any(x.get("terminalOutcome") or x.get("forcedOutcome") for x in facts.values()):
        return None
    return ends, hits, len({moves[i]["source"] for i in hits}) > 1


def _pressure_flags(point, before, after, old, new):
    offer = _attack_offer(point.view, point.moves)
    if not offer:
        return {}
    ends, hits, multiple = offer
    passed = old in ends, new in ends
    if not multiple:
        return {"singlePass": passed}
    flags = {"multiPass": passed}
    # Compare end to the policy's highest-ranked direct hit even if both
    # currently prefer a setup move. Identical payments must not add mass.
    def share(scores):
        stop, hit = float(max(scores[ends])), float(max(scores[hits]))
        return stop / (stop + hit) if stop + hit else None
    shares = share(before), share(after)
    if None not in shares:
        flags["multiShare"] = shares
    return flags


def _windows(folder, lane, games, setups, args, plan, op):
    jobs, files = materialize(Path(folder), lane, games, setups, args, jobs=plan, op=op)
    for (deck, spec), path in zip(jobs, files, strict=True):
        rows = read_windows(path, setups[deck])
        for row in rows:
            v = row["view"]
            seat, offset = v["actor"], row["seed"]-spec["seed"]
            if (not 0 <= offset < spec["count"] or row["first"] != (spec["first"] ^ (offset & 1))
                    or row["revision"] != v["revision"] or row.get("score") is not None
                    or row.get("scoreSeed") is not None
                    or seat not in (0, 1) or v["seat"] != seat or "hand" in v["other"]
                    or any(e.get("audience", -1) not in (-1, seat)
                           for e in (*row["history"], *v.get("events", ())))):
                raise ValueError("回归局面与指定分区或玩家视角不符")
            if op == "drillWindows" and not _attack_offer(v, v["actions"]):
                continue
            yield deck, row


def _points(folder, args, setups, games, held):
    lane = "regression-exam" if held else "regression-practice"
    plan = _plan(args.seed, games, len(setups), held)
    catalogs = [{c["id"]: c for c in setup["cards"]} for setup in setups]
    seen = set()
    # Same trajectories, two sampling schemes. Keep the original cache and
    # compute the extra late windows independently, also without any teacher.
    for name, op in ((lane, "basicsWindows"), (lane+"-pressure", "drillWindows")):
        for deck, row in _windows(folder, name, games, setups, args, plan, op):
            v = row["view"]
            seat = v["actor"]
            history = (row["history"], []) if seat == 0 else ([], row["history"])
            point = Point.make("", v, history, catalogs[deck]).unfiltered(catalogs[deck])
            key = fingerprint(point.position)
            # A repeated observation from a different shuffle or later task is
            # still eligible on ONE side only. No shared mutable blacklist.
            if bool(key[0] & 1) != held or key in seen:
                continue
            seen.add(key)
            yield key, deck, row, point


def _flags(point, catalog=None):
    """Normalize both boolean masks and alternative-index arrays from basics."""
    for name, selection in measures(point):
        mask = np.zeros(len(point.moves), dtype=bool)
        mask[selection] = True
        yield name, mask
    v, f = point.view, point.position.facts
    # Audit the complete legal offer, independently of the action filter.
    facts = v.get("choiceFacts") or {}
    marks = [facts.get(m.get("key"), {}) for m in point.moves]
    outcomes = np.array([x.get("terminalOutcome", x.get("forcedOutcome", 0)) for x in marks])
    if (f is not None and f.category == "counter" and f.groups.any() and not f.groups.all()
            and v["me"]["life"] == 0 and v["battle"]["target"] == v["me"]["leader"]["uid"]):
        resolve = np.array([m["kind"] == "resolve" for m in point.moves])
        # Still catch an omitted certificate. Without one, skip the check
        # if a visible unit might replace this damage.
        cards = catalog if catalog is not None else v.get("cards", {})
        replacement = any(not u.get("silenced") and
                          (u["id"] not in cards or (cards[u["id"]].get("modifiers") or {})
                           .get("trashInsteadOfDamage")) for u in v["me"].get("board", ()))
        if not replacement or (outcomes[resolve] == -1).any():
            yield "zero", resolve
    if not outcomes.any() or outcomes.min() == outcomes.max():
        return
    if f is not None and f.category == "counter" and not f.groups.any():
        return  # All ordinary payments lead to the same defeat.
    yield "certain", outcomes < outcomes.max()


def _compare(folder, args, setups, parent, candidate, games, *, held):
    points = _points(folder, args, setups, games, held)
    catalogs = [{c["id"]: c for c in setup["cards"]} for setup in setups]
    while batch := list(islice(points, 64)):
        live = [Point.make("", p.view, p.history, catalogs[deck]) if p.view.get("choiceFacts") else p
                for _, deck, _, p in batch]
        positions = [p.position for p in live]
        # Separate raw network mistakes from what would reach the table.
        raw = {}
        for j, (_, _, _, original) in enumerate(batch):
            if live[j].policy_indices is not None:
                raw[j] = len(positions)
                positions.append(original.position)
        before, after = infer(parent, positions), infer(candidate, positions)
        for j, (key, deck, row, original) in enumerate(batch):
            # The isolated window starts a fresh decision. Repeated-activation
            # handling from an earlier visit in a played match is not simulated.
            p = live[j]
            old = preferred(before[j][0], p.position)
            new = preferred(after[j][0], p.position)
            # A different hand slot for the same play is not a new line.
            # Keep the actual indices for genuine disagreements and replay.
            if arm_index(p.position,old)==arm_index(p.position,new):
                new = old
            indices = p.policy_indices or range(len(p.moves))
            flags = _pressure_flags(p, before[j][0], after[j][0], old, new)
            for k, mask in _flags(original, catalogs[deck]):
                # Extra zero-life windows must not change the distribution
                # of the original random checks or their cached baselines.
                if row.get("task") == "lethal" and k not in STRICT:
                    continue
                flags[k] = bool(mask[indices[old]]), bool(mask[indices[new]])
                if k == "certain":
                    r = raw.get(j, j)
                    flags["raw"] = bool(mask[before[r][0].argmax()]), bool(mask[after[r][0].argmax()])
            yield key, deck, row, old, new, flags


def _summarize(items, games, held):
    groups = {k: dict(n=0, parent=0, candidate=0, worse=0, better=0) for k in NAMES}
    seen = set()
    pressure = {}
    total = changes = 0
    for _, _, row, old, new, flags in items:
        total += 1
        changes += int(old != new)
        for k, (a, b) in flags.items():
            pair = (row["seed"], k)
            if k in PRESSURE:
                # Audit all available opportunities, including late misses.
                # Compare each policy's worst case in this same deal once.
                prev, curr = pressure.get(pair, (0, 0))
                pressure[pair] = max(a, prev), max(b, curr)
                continue
            # Keep only the first applicable window per signal and trajectory.
            # Multiple choices from one game are not independent votes.
            if pair in seen and k not in STRICT and k != "raw":
                continue
            seen.add(pair)
            r = groups[k]
            r["n"] += 1
            r["parent"] += int(a)
            r["candidate"] += int(b)
            r["worse"] += int(b and not a)
            r["better"] += int(a and not b)
    for (_, k), (a, b) in pressure.items():
        r = groups[k]
        r["n"] += 1
        r["parent"] += a
        r["candidate"] += b
        # Ignore float32 noise in the sign check, not genuine reversals.
        r["worse"] += int(b - a > 1e-6)
        r["better"] += int(a - b > 1e-6)
    checks = {}
    for k, r in groups.items():
        n, w, b = r["n"], r["worse"], r["better"]
        if k in STRICT or k == "raw":
            r.update(signalOnly=k in SIGNAL_ONLY, strict=k in STRICT, p=None, margin=None)
            if n and k in STRICT:
                checks[k] = r["candidate"] == 0
            continue
        # One-sided paired sign check on discordant choices, plus a minimum
        # absolute increase. Contextual signals need a larger change.
        discordant = w+b
        tail = sum(comb(discordant, j) for j in range(w, discordant+1)) / (1 << discordant)
        margin = MARGIN.get(k, .05)
        r.update(signalOnly=k in SIGNAL_ONLY, p=tail, margin=margin)
        if n and k not in SIGNAL_ONLY:
            checks[k] = not (r["candidate"] - r["parent"] >= n*margin and tail <= .05)
        if k == "multiShare" and n:
            r["parent"] /= n
            r["candidate"] /= n
    return dict(split="exam" if held else "practice", games=games, windows=total,
                changed=changes, groups=groups, checks=checks,
                passed=bool(seen or pressure) and all(checks.values()))


def assess(folder, args, setups, parent, candidate, *, games=96):
    """Final evaluation. Report counts only. No examples or policies leave this split."""
    items = _compare(folder, args, setups, parent, candidate, games, held=True)
    return _summarize(items, games, True)


def training_check(folder, args, setups, parent, candidate, *, games=64):
    """Practice diagnostic before/after extra updates. Not a release criterion."""
    items = _compare(folder, args, setups, parent, candidate, games, held=False)
    return _summarize(items, games, False)


def repairs(folder, args, setups, parent, candidate, *, games=64, limit=24):
    """Disagreements for fresh paired rollouts, not labeled training answers."""
    if limit < 0:
        raise ValueError("补练局面数不能为负")

    def candidates():
        for key, deck, row, old, new, flags in _compare(
                folder, args, setups, parent, candidate, games, held=False):
            if old == new:
                continue
            added = [k for k, (a, b) in flags.items() if b and not a and k not in ("raw","multiShare")]
            rank = (not bool(set(added) & (STRICT | PRESSURE)), not bool(set(added)-SIGNAL_ONLY),
                    not bool(added), key)
            entry = {k: row[k] for k in ("seed", "first", "revision", "history", "view")}
            yield rank, dict(entry, deck=deck, old=old, new=new, categories=added)

    return [item for _, item in nsmallest(limit, candidates(), key=lambda pair: pair[0])]
