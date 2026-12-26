"""Fit resource comparisons and learn flexible move preferences from game results."""
from __future__ import annotations

from collections import Counter, defaultdict
from dataclasses import dataclass
import random

import numpy as np
import torch
from torch.nn import functional as F

from .basics_data import rows
from .drills import fingerprint
from .model import infer
from .search import Point


@dataclass
class Sample:
    changes: object
    prior: np.ndarray
    rates: np.ndarray


def dominate(facts):
    """Pareto comparisons only. No order between different battle outcomes."""
    resources = facts.resources
    a = resources[:,None,:]
    b = resources[None,:,:]
    equal = facts.groups[:,None] == facts.groups[None,:]
    return np.nonzero(equal & (a>=b).all(2) & (a>b).any(2))


def proposals(folder,args,setups,split,seen):
    for row,cards in rows(folder,args,setups,split):
        view = row["view"]
        seat = view["actor"]
        history = (row["history"],[]) if seat==0 else ([],row["history"])
        point = Point.make("",view,history,cards)
        pos = point.position
        key = fingerprint(pos)
        if key in seen:
            continue
        seen.add(key)
        yield row,point


def _rollouts(row,n):
    score = row["score"]
    t = score["trials"]
    w,c = (np.asarray(score[k],dtype=np.int64) for k in ("wins","cuts"))
    if (t<1 or t>16 or w.shape!=(n,) or c.shape!=(n,) or (w<0).any() or (c<0).any()
            or (w+c>t).any()):
        raise ValueError("续局结果无效")
    rates = w.astype(np.float32)/t
    rates[c>0] = np.nan
    return rates


def examples(folder,args,setups,old,seen):
    resources, pending = [],[]
    lessons,stats = defaultdict(list),Counter()
    def flush():
        predictions = infer(old,[p for p,_ in pending])
        for (p,rates),(probs,_) in zip(pending,predictions,strict=True):
            lessons[p.facts.category].append(Sample(p.facts,probs,rates))
        pending.clear()
    for row,point in proposals(folder,args,setups,"practice",seen):
        pos = point.position
        facts = pos.facts
        if facts is None:
            stats["unknown"] += 1
            continue
        stats[facts.category] += 1
        i,j = dominate(facts)
        if len(i):
            # Each observation has the same weight regardless of hand size.
            diffs = np.unique(facts.resources[i]-facts.resources[j],axis=0)
            resources.append(diffs)
            stats["ordered"] += 1
        if facts.category not in ("main","target") or point.policy_indices is not None or len(point.moves)!=len(row["view"]["actions"]):
            continue
        rates = _rollouts(row,len(point.moves))
        stats["cuts"] += int(np.isnan(rates).sum())
        if np.isfinite(rates).sum() >= 2:
            pending.append((pos,rates))
        if len(pending)==64:
            flush()
    if pending:
        flush()
    return resources,lessons,dict(stats)


def _fit_price(head,resources,rng):
    if not resources:
        raise ValueError("缺少可比较的资源变化")
    opt = torch.optim.Adam(head.price.parameters(),lr=.14)
    for _ in range(800):
        sample = np.stack([d[rng.randrange(len(d))] for d in rng.choices(resources,k=128)])
        difference = head.price(torch.from_numpy(sample))
        loss = F.softplus(-difference).mean()
        opt.zero_grad(set_to_none=True)
        loss.backward()
        opt.step()


def _step(head,opt,group):
    # Each choice was tried under the same sampled hidden cards. Both
    # distributions ignore truncated arms, and a tied return has zero advantage.
    sizes = [len(q.rates) for q in group]
    n = len(sizes)
    owner = torch.from_numpy(np.repeat(np.arange(n,dtype=np.int64),sizes))
    features = torch.from_numpy(np.concatenate([q.changes.actions for q in group]))
    resources = torch.from_numpy(np.concatenate([q.changes.resources for q in group]))
    prior = torch.from_numpy(np.concatenate([q.prior for q in group])).clamp_min(1e-12).log()
    rates = torch.from_numpy(np.concatenate([q.rates for q in group]))
    valid = torch.isfinite(rates)
    ids = owner[valid]
    def total(x):
        return x.new_zeros(n).index_add_(0,ids,x)
    def normal(x):
        peak = x.new_full((n,),-torch.inf).scatter_reduce_(0,ids,x,"amax")
        y = x-peak[ids]
        return y-total(y.exp())[ids].log()
    # Optimize the context term with prices held fixed. The environment
    # return can offset local resource preferences when they conflict.
    base = (prior+head.price(resources).flatten().detach())[valid]
    shift = (5*torch.tanh(head.context(features).flatten()/5))[valid]
    before, after = normal(base), normal(base+shift)
    p,q = before.exp(),after.exp()
    gain = total((q-p)*rates[valid])
    kl = total(q*(after-before))
    center = shift - (total(shift)/total(torch.ones_like(shift)))[ids]
    deviation = rates[valid] - (total(rates[valid])/total(torch.ones_like(shift)))[ids]
    term = total((center/24-deviation).square())/total(torch.ones_like(shift))
    loss = (.022*kl+.4*term-gain).mean()
    opt.zero_grad(set_to_none=True)
    loss.backward()
    torch.nn.utils.clip_grad_norm_(head.context.parameters(),1.,error_if_nonfinite=True)
    opt.step()


def fit(head,resources,lessons,seed,steps=400):
    rng = random.Random(7751+seed)
    _fit_price(head,resources,rng)
    groups = [v for v in lessons.values() if len(v)>=32]
    if not groups:
        raise ValueError("有效的终局对照不足")
    opt = torch.optim.AdamW(head.context.parameters(),lr=.003)
    for _ in range(steps):
        _step(head,opt,[q for g in groups for q in rng.choices(g,k=96//len(groups))])
    head.eval()
