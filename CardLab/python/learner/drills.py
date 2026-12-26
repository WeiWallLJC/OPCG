"""Endgame curriculum. Observation, difficulty, teacher and evaluation have separate inputs."""
from __future__ import annotations

from collections import Counter, defaultdict
from copy import deepcopy
from dataclasses import dataclass
from hashlib import sha256
import random

import numpy as np
import torch
from torch.nn import functional as F

from .consequences import Position
from .features import DECK_SCHEMA, encode, _tag
from .model import _batch, _finishing_rows, scores
from .search import alternatives

TASKS = ("lethal", "defense")
TITLES = {"lethal": "斩杀", "defense": "防守"}
LEVELS = {
    "lethal": ("零生命，单一路线或对手手牌很少", "零生命，多名攻击者或阻挡威胁", "需要铺垫或对方还有一张生命"),
    "defense": ("已足防或单一反击值即可守住", "反击值取舍、组合或无力防守", "阻挡或反击事件"),
}


def difficulty(view):
    """Partition only by what the acting player can observe before acting."""
    me, other, moves = view["me"], view["other"], view["actions"]
    if view["phase"] == "main":
        face = other["leader"]
        hits = [m for m in moves if m["kind"] == "attack" and m["target"] == face["uid"]]
        if not hits or other["life"] > 1:
            return None
        if other["life"] or max(m["amount"] for m in hits) < face["power"]:
            return 3
        blocks = any(not u["rested"] and "blocker" in u.get("keywords", "") for u in other["board"])
        return 1 if not blocks and (len(hits) == 1 or other["handCount"] <= 1) else 2
    if (view["phase"] not in ("block", "counter") or me["life"] > 1 or
            view["battle"]["target"] != me["leader"]["uid"]):
        return None
    if any(m["kind"] in ("block", "counterEvent") for m in moves):
        return 3
    gap = view["battle"]["attackPower"] - view["battle"]["defensePower"]
    sizes = {m["amount"] for m in moves if m["kind"] == "counter"}
    return 1 if gap < 0 or (len(sizes) == 1 and max(sizes) > gap) else 2


def observable(row):
    """The blind match runner has no access even to the teacher's intervals."""
    return {k: row[k] for k in ("task", "seed", "first", "revision", "history", "view")}


def exercise(row, cards):
    view = row["view"]
    actions = alternatives(view)
    # DrillScore evaluates canonical payments only. Do not silently assign
    # that evaluation to another DON selection.
    if len(actions) != len(view["actions"]):
        return None
    obs = {**view, "actions": actions, "cards": cards}
    return encode(obs, row["history"])


def fingerprint(position, *, rules=True, copies=True):
    digest = sha256()
    for arr in position:
        digest.update(arr.shape[0].to_bytes(4, "little"))
        digest.update(arr.tobytes())
    # A different starting list can change draws even with identical visible
    # cards and legal moves. Keep historical keys for positions without a list.
    deck = getattr(position, "deck", None)
    if deck is not None:
        digest.update(DECK_SCHEMA.encode())
        for arr in deck:
            digest.update(arr.shape[0].to_bytes(4, "little"))
            digest.update(arr.tobytes())
    legacy = digest.digest()
    if not rules:
        return legacy
    from .storage import add_decision_inputs
    add_decision_inputs(digest,position,copies=copies)
    key = digest.digest()
    # Historical practice/exam assignments are determined by one low bit.
    # A richer description of an old practice position cannot enter holdout.
    return bytes([(key[0] & 0xfe) | (legacy[0] & 1)]) + key[1:]


def comparisons(score, n):
    """Only compare choices whose outcome intervals do not overlap."""
    low, high = (np.asarray(score[k], np.float64) for k in ("values", "upper"))
    if (low.shape != (n,) or high.shape != (n,) or not np.isfinite([low, high]).all()
            or (low < -1e-6).any() or (low > high+1e-6).any() or (high > 1.000001).any()):
        raise ValueError("非法或未对齐的推演区间")
    i, j = np.nonzero(low[:, None] > high[None, :] + 1e-6)
    return i, j


def preferences(row, count):
    score = row["score"]
    i, j = comparisons(score, count)
    if row["task"] == "defense":
        return i, j
    # Proof bounds alone often only separate "end" from all other choices.
    # For other, overlapping intervals we use independent completed rollouts.
    # Ties, cuts and reversals of established dominance give no gradient.
    wins = np.asarray(score["rolloutWins"])
    cuts = np.asarray(score["rolloutCuts"])
    if wins.shape != (count,) or cuts.shape != (count,) or not 1 <= score["rolloutTrials"] <= 32:
        raise ValueError("本回合续局统计与动作不匹配")
    order = np.zeros((count, count), dtype=bool)
    order[i, j] = True
    additional = (wins[:,None] > wins[None,:]) & (cuts[:,None] == 0) & (cuts[None,:] == 0)
    order |= additional & ~order.T
    # Exercise real alternatives where available. This is a sampling
    # criterion, not an inference-time restriction: ending is still legal.
    active = np.asarray([a["kind"] != "end" for a in row["view"]["actions"]])
    meaningful = order & active[:, None] & active[None, :]
    if meaningful.any():
        return np.nonzero(meaningful)
    return np.nonzero(order)


@dataclass
class Question:
    task: str
    level: int
    seed: int
    revision: int
    position: tuple
    better: np.ndarray
    worse: np.ndarray
    labels: list
    prior: np.ndarray | None = None
    baseline: np.ndarray | None = None


class Collection:
    def __init__(self, split):
        self.split = split
        self.count = Counter()
        self.groups = defaultdict(list)
        self.blind = defaultdict(list)
        self.fingerprints = set()
        self.seeds = set()

    def add(self, rows, deck, cards, fingerprints):
        # Select the live exam before inspecting any labels. One independent
        # starting game per task, even when that game contains many windows.
        candidates = defaultdict(list)
        for row in rows:
            level = difficulty(row["view"])
            task, seed = row["task"], row["seed"]
            self.count["seen"] += 1
            if level is None:
                self.count["outside"] += 1
                continue
            if task not in TASKS or (task == "lethal") != (row["view"]["phase"] == "main"):
                raise ValueError("专项与对局阶段不一致")
            pos = exercise(row, cards)
            if pos is None:
                self.count["payments"] += 1
                continue
            key = fingerprint(pos)
            if key in fingerprints or key in self.fingerprints:
                self.count["duplicates"] += 1
                continue
            self.fingerprints.add(key)
            self.seeds.add(seed)
            if self.split == "exam":
                candidates[seed, task].append((level, observable(row)))
            better, worse = preferences(row, len(pos[2]))
            if task == "lethal" and len(better):
                actions = row["view"]["actions"]
                if any(actions[i]["kind"] != "end" and actions[j]["kind"] != "end"
                       for i, j in zip(better, worse)):
                    self.count["attack_alternatives"] += 1
                else:
                    self.count["only_end"] += 1
            if not len(better):
                self.count["indistinct"] += 1
                continue
            labels = [m["label"] for m in row["view"]["actions"]] if self.split == "exam" else []
            self.groups[task, level].append(Question(task, level, seed, row["revision"],
                                                      pos, better, worse, labels))
            self.count["usable"] += 1
        for (seed, task), options in candidates.items():
            level, row = random.Random(seed+177).choice(options)
            self.blind[deck].append({**row, "level":level})

    def all(self):
        return [q for group in self.groups.values() for q in group]


class _SplitTactics(torch.nn.Module):
    """Use the same zero-life route on compact course rows as in live play."""
    def __init__(self,ordinary,late):
        super().__init__()
        self.ordinary = ordinary
        self.late = late

    def forward(self,si,sf,ai,af,owner):
        rows = _finishing_rows(si,sf,ai,af,owner)
        # Don't run an absent arm. A zero gradient would still apply an
        # earlier batch's Adam momentum and decay to that arm.
        if not rows.any():
            return self.ordinary(si,sf,ai,af,owner)
        later = self.late(si,sf,ai,af,owner)
        if rows.all():
            return later
        return torch.where(rows.index_select(0,owner),later,self.ordinary(si,sf,ai,af,owner))


def course_head(network, *, turn=False, candidate=False):
    """A candidate owns its heads. Reading a baseline must not create one."""
    name = "turn_head" if turn else "tactics"
    head = getattr(network,name)
    if candidate and head is None:
        head = network.enable_turn() if turn else network.enable_tactics()
        if network.finish_experts is not None:
            network.finish_experts[name] = deepcopy(head).requires_grad_(False)
    # Turn lessons require positive life and their head is inactive at zero.
    if head is None or turn or network.finish_experts is None:
        return head
    return _SplitTactics(head,network.finish_experts[name])


def cache_prior(network, collection, *, turn=False):
    """Cache full parent logits, then remove only the head being fitted."""
    head = course_head(network,turn=turn)
    questions = collection.all()
    with torch.no_grad():
        for k in range(0, len(questions), 64):
            part = questions[k:k+64]
            positions = [q.position for q in part]
            inputs, sizes = _batch(positions, torch.device("cpu"))
            raw, _ = scores(network, inputs, positions, sizes)
            base = raw
            if head is not None:
                si, sf, ai, af, _, owner, columns, _ = inputs
                base = raw.clone()
                base[owner,columns] -= head(si, sf, ai, af, owner)
            for q, row, baseline, n in zip(part, base, raw, sizes, strict=True):
                q.baseline = baseline[:n].numpy().copy()
                q.prior = row[:n].numpy().copy()
                if turn:
                    from .turn_head import compact
                    q.position = compact(q.position)
                    continue
                si, sf, ai, af = q.position
                use = si[:, 0] == _tag("zone", "context")
                if use.sum() != 2:
                    raise ValueError("缺少双方可见局面特征")
                compacted = Position((si[use], sf[use], ai, af), deck=getattr(q.position, "deck", None))
                compacted.copy_groups = getattr(q.position, "copy_groups", ())
                q.position = compacted


def batch(questions, head):
    data, sizes = _batch([q.position for q in questions], torch.device("cpu"))
    si, sf, ai, af, _, owner, *_ = data
    prior = torch.from_numpy(np.concatenate([q.prior for q in questions]))
    logits = prior + head(si, sf, ai, af, owner)
    offset = np.cumsum([0]+sizes[:-1])
    better, worse = (torch.from_numpy(np.concatenate([getattr(q,k) + off for q,off in zip(questions, offset)]))
                     for k in ("better", "worse"))
    counts = np.asarray([len(q.better) for q in questions])
    return logits, prior, better, worse, counts, sizes


def fit_step(head, optimizer, questions):
    head.train()
    raw, base, better, worse, counts, _ = batch(questions, head)
    # Each position has equal weight, irrespective of duplicates or number
    # of candidates. Unknown relationships do not supply a training gradient.
    weight = torch.from_numpy(np.repeat(1./counts, counts).astype(np.float32))
    gap = raw[better] - raw[worse]
    loss = ((F.softplus(-gap) + .025 * gap)*weight).sum() / len(counts)
    loss = loss + .002 * (raw-base).square().mean()
    optimizer.zero_grad(set_to_none=True)
    loss.backward()
    torch.nn.utils.clip_grad_norm_(head.parameters(), 2., error_if_nonfinite=True)
    optimizer.step()
    return float(loss.detach())


@torch.inference_mode()
def assess(head, questions):
    """Pair order and undominated action mass are diagnostic, not win rates."""
    if not questions:
        return {"n":0}
    head.eval()
    before, after, old_mass, new_mass, examples = [], [], [], [], []
    for start in range(0, len(questions), 96):
        part = questions[start:start+96]
        raw, base, better, worse, counts, sizes = batch(part, head)
        base = torch.from_numpy(np.concatenate([q.baseline for q in part]))
        for scores, ranks, masses in ((base, before, old_mass), (raw, after, new_mass)):
            delta = scores[better] - scores[worse]
            correct = ((delta > 0).float() + .5*(delta == 0).float()).numpy()
            ranks.extend(np.add.reduceat(correct, np.cumsum(counts)-counts)/counts)
            probs = [arr.softmax(0).numpy() for arr in scores.split(sizes)]
            for q, p in zip(part, probs, strict=True):
                masses.append(1-float(p[np.unique(q.worse)].sum()))
        if part[0].labels:
            for q, scores, prior in zip(part, raw.split(sizes), base.split(sizes), strict=True):
                a, b = int(prior.argmax()), int(scores.argmax())
                if a != b and np.any((q.better == b) & (q.worse == a)):
                    examples.append(dict(seed=q.seed, revision=q.revision, old=q.labels[a], new=q.labels[b]))
    return dict(n=len(questions), before=float(np.mean(before)), after=float(np.mean(after)),
                mass_before=float(np.mean(old_mass)), mass_after=float(np.mean(new_mass)),
                example=examples[0] if examples else None)
