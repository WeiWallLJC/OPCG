"""Trajectories for whole-turn training, a separate quiz and two live exams."""
from __future__ import annotations

from collections import defaultdict
from dataclasses import dataclass
import random

import numpy as np

from .drill_data import materialize, read_windows
from .drills import Collection, Question, difficulty, exercise, fingerprint, observable

TASKS = ("offense", "guard")
NAMES = {"offense": "进攻规划", "guard": "防守规划", "lethal": "斩杀", "defense": "防守"}
LANES = ("practice", "quiz", "exam", "retention", "arena", "confirm")


def start_seed(seed, split):
    if not 0 <= seed < 200:
        raise ValueError("回合训练批号超出范围")
    return 2_040_000_000 + 300000*seed + 50000*LANES.index(split)


def jobs(split, total, decks, samples, seed):
    if not 1 <= total <= 50000 or decks < 1 or split == "arena":
        raise ValueError("回合样本数或来源无效")
    base = start_seed(seed, split)
    score = split in ("practice", "quiz")
    return [(i % decks, dict(seed=base+j, first=(i//decks)%2, count=min(8, total-j),
                             samples=samples if score else 1, salt=1609+seed, score=score))
            for i, j in enumerate(range(0, total, 8))]


def level(view):
    """Stage by observable branching options. No winner, label or hidden draw."""
    moves = view["actions"]
    if view["phase"] == "main":
        face = view["other"]["leader"]["uid"]
        hits = {x["source"] for x in moves if x["kind"] == "attack" and x["target"] == face}
        if not hits or view["other"]["life"] < 1 or (len(hits) == 1 and not view["me"]["activeDon"]):
            raise ValueError("进攻决策不在训练范围内")
        multiple_targets = any(m["kind"] == "attack" and m["target"] != face for m in moves)
        if len(hits) == 1 or (len(hits) == 2 and not multiple_targets):
            return 1
        return 3 if len(hits) > 2 and multiple_targets else 2
    if (view["phase"] not in ("block", "counter") or view["me"]["life"] < 1 or
            view["battle"]["target"] != view["me"]["leader"]["uid"]):
        raise ValueError("防守决策不在训练范围内")
    if any(m["kind"] in ("block", "counterEvent") for m in moves):
        return 3
    return 2 if len({m["amount"] for m in moves if m["kind"] == "counter"}) > 1 else 1


def compare(score, n):
    """Compare wins on shared worlds. Exclude all unfinished arms and ties."""
    trials = score["trials"]
    wins, cuts = (np.asarray(score[k]) for k in ("wins", "cuts"))
    if (type(trials) is not int or not 1 <= trials <= 16 or n < 2 or
            any(a.shape != (n,) or a.dtype.kind not in "iu" or (a < 0).any()
                or (a > trials).any() for a in (wins, cuts)) or (wins+cuts > trials).any()):
        raise ValueError("回合胜负数据与候选操作不匹配")
    ok = cuts == 0
    return np.nonzero(ok[:, None] & ok[None, :] & (wins[:, None] > wins[None, :]))


@dataclass
class TurnQuestion(Question):
    rates: np.ndarray | None = None


def collect(folder, split, setups, args, excluded):
    total = getattr(args, split)
    retention = split == "retention"
    blind = split in ("exam", "retention", "confirm")
    work = jobs(split, total, len(setups), args.samples, args.seed)
    op = "drillWindows" if retention else "turnWindows"
    _, files = materialize(folder, split, total, setups, args, jobs=work, op=op)
    data = Collection(split)
    catalogs = [{x["id"]:x for x in setup["cards"]} for setup in setups]
    for (index, spec), path in zip(work, files, strict=True):
        rows = read_windows(path, setups[index])
        candidates = defaultdict(list)
        for row in rows:
            data.count["seen"] += 1
            task, seed = row["task"], row["seed"]
            expected = ("lethal", "defense") if retention else TASKS
            if (task != expected[int(row["view"]["phase"] != "main")] or
                    not spec["seed"] <= seed < spec["seed"]+spec["count"]):
                raise ValueError("局面与任务不匹配")
            tier = difficulty(row["view"]) if retention else level(row["view"])
            if tier is None:
                continue
            pos = exercise(row, catalogs[index])
            if pos is None:
                data.count["payments"] += 1
                continue
            key = fingerprint(pos)
            if key in excluded or key in data.fingerprints:
                data.count["duplicates"] += 1
                continue
            data.fingerprints.add(key)
            data.seeds.add(seed)
            if blind:
                candidates[seed, task].append(dict(observable(row), level=tier))
                continue
            score = row["score"]
            if score["trials"] != args.samples:
                raise ValueError("实际推演次数不符")
            better, worse = compare(score, len(pos[2]))
            data.count["cuts"] += sum(score["cuts"])
            data.count["trials"] += len(pos[2])*score["trials"]
            if not len(better):
                data.count["ties"] += 1
                continue
            rates = np.asarray(score["wins"], dtype=np.float32)/score["trials"]
            rates[np.asarray(score["cuts"]) != 0] = np.nan
            q = TurnQuestion(task, tier, seed, row["revision"], pos, better, worse, [], rates=rates)
            data.groups[task,tier].append(q)
            data.count["usable"] += 1
        # A starting game can contribute at most one independent pair per task.
        for (seed, task), options in candidates.items():
            data.blind[index].append(random.Random(seed+547).choice(options))
    excluded.update(data.fingerprints)
    return data
