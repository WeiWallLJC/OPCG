"""Optimize empirical game returns under the new policy, anchored to the parent."""
from __future__ import annotations

from copy import deepcopy
import random

import numpy as np
import torch
from .model import _batch
from .turn_data import TASKS


def outcome_batch(head, questions):
    (si, sf, ai, af, _, owner, col, legal), _ = _batch([q.position for q in questions], torch.device("cpu"))
    parent, prior, rates = (torch.from_numpy(np.concatenate([getattr(q, k) for q in questions]))
                            for k in ("baseline", "prior", "rates"))
    candidate = prior + head(si, sf, ai, af, owner)
    valid = torch.isfinite(rates)
    i, j = owner[valid], col[valid]
    if len(i.unique()) != len(questions):
        raise ValueError("有局面缺少可用胜负")
    # Exclude truncated actions from *both* normalized distributions.
    def log_probs(flat):
        matrix = flat.new_full(legal.shape, -torch.inf)
        matrix[i, j] = flat[valid]
        return matrix.log_softmax(1)[i, j]
    old, new = log_probs(parent), log_probs(candidate)
    def group(x):
        return x.new_zeros(len(questions)).index_add_(0, i, x)
    diff = new - old
    gain = group((new.exp() - old.exp()) * rates[valid])
    divergence = group(new.exp()*diff)
    # Dense auxiliary signal for rare choices. A tie in a noisy sample is
    # never an instruction to change their ordering. Compare only unequal arms.
    offsets = np.cumsum([0]+[len(q.rates) for q in questions[:-1]])
    better, worse = (torch.from_numpy(np.concatenate([getattr(q,k)+o for q,o in zip(questions, offsets)]))
                     for k in ("better", "worse"))
    change = candidate - parent
    gap = (change[better] - change[worse])/24
    errors = (gap - (rates[better] - rates[worse])).square()
    auxiliary = errors.new_zeros(len(questions)).scatter_reduce(
        0, owner[better], errors, "mean", include_self=False)
    return gain, divergence, auxiliary


def update(head, optimizer, questions):
    head.train()
    gain, cost, error = outcome_batch(head, questions)
    loss = (.018*cost + .4*error - gain).mean()
    optimizer.zero_grad(set_to_none=True)
    loss.backward()
    torch.nn.utils.clip_grad_norm_(head.parameters(), 1., error_if_nonfinite=True)
    optimizer.step()


@torch.no_grad()
def quiz(head, data, tier):
    head.eval()
    grades = {}
    for task in TASKS:
        items = [q for i in range(1,tier+1) for q in data.groups[task,i]]
        if len(items) < 8:
            raise ValueError("小测有效样本不足，请增加小测局数")
        gains = torch.cat([outcome_batch(head, items[i:i+96])[0] for i in range(0,len(items),96)])
        grades[task] = {"gain":gains.mean().item(), "n":len(gains)}
    return grades


def draw(data, tier, rng):
    # Balance subjects. At levels 2 and 3 always revisit earlier material.
    result = []
    for task in TASKS:
        current = data.groups[task,tier]
        previous = [data.groups[task,i] for i in range(1,tier) if data.groups[task,i]]
        if not current:
            raise ValueError("缺少练习题，请增大练习规模")
        result.extend(rng.choices(current, k=48 if not previous else 24))
        if previous:
            result.extend(rng.choice(rng.choice(previous)) for _ in range(24))
    return result


def learn(head, data, dev, args, resume, save):
    if data.split != "practice" or dev.split != "quiz" or data.seeds & dev.seeds:
        raise ValueError("回合练习和小测必须相互独立")
    rng = random.Random(args.seed)
    opt = torch.optim.AdamW(head.parameters(),lr=.003)
    logs, best, rank = [], None, -float("inf")
    if resume:
        head.load_state_dict(resume["head"])
        opt.load_state_dict(resume["optimizer"])
        rng.setstate(resume["rng"])
        logs, best, rank = resume["logs"], resume["best"], resume["rank"]
    for i in range(len(logs),args.rounds):
        tier = min(3,i+1)
        for _ in range(args.steps):
            update(head, opt, draw(data, tier, rng))
        scores = quiz(head,dev,tier)
        a, b = (scores[t]["gain"] for t in TASKS)
        # Select only after every level has been introduced. One subject
        # cannot compensate for a large loss on the other.
        objective = a+b+min(a,b)
        if tier == 3 and objective > rank:
            rank = objective
            best = dict(step=i+1, head=deepcopy(head.state_dict()))
        logs.append(dict(step=i+1, level=tier, scores=scores))
        print(f"第 {i+1} 轮，难度 {tier}，小测模拟胜率变化　进攻 {a:+.2%}　防守 {b:+.2%}", flush=True)
        save(dict(head=head.state_dict(), optimizer=opt.state_dict(), rng=rng.getstate(),
                  logs=logs, best=best, rank=rank))
    head.load_state_dict(best["head"])
    return dict(logs=logs, selected=best["step"])
