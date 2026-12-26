"""Teach the existing action network from repeated, noisy paired outcomes.

This runs after regular training. A fresh batch's unconfirmed outcomes stay
hidden until the proposal is fixed. Its positions are training positions.
Independent arena games, human replays and judge state never enter this pass.
"""
from collections import defaultdict
import numpy as np
import torch

from .coach import _draw, _marks, _read, _review_step
from .drills import fingerprint
from .experience import arm_index, arm_mass, choice_index, confirmed_filter, retire_trials
from .step_guard import safe_preference


def observations(game):
    """Collapse repeated questions. Terminal outcomes outrank resource ties."""
    strong = {i for i,*_ in game.preferences}
    strong.update(i for i,*_ in getattr(game,"recoveries",()))
    evidence = defaultdict(list)
    for i,a,b,d,kind in getattr(game,"estimates",()):
        if i in strong:
            continue
        if (not 0<=i<len(game.samples) or a==b or not 0<abs(d)<=1
                or not 0<=min(a,b) or max(a,b)>=len(game.samples[i][1])):
            raise ValueError("推演反馈与实际决策不一致")
        pos = game.samples[i][0]
        a,b = arm_index(pos,a),arm_index(pos,b)
        if a==b:
            continue
        if a>b:
            a,b,d = b,a,-d
        evidence[i,a,b].append((kind,float(d)))
    output = []
    for (i,a,b),items in evidence.items():
        terminal = [d for k,d in items if k!="resources"]
        values = terminal or [d for _,d in items]
        if min(values)<0<max(values):
            continue
        sample = (game.samples[i],(a,b,float(np.mean(values))))
        if safe_preference(sample):
            output.append((*sample,bool(terminal)))
    return output


def _measure(model, grouped):
    """Conditional choice share on tested arms. Never score an untested third."""
    out = []
    for rows in grouped:
        values = []
        for ((pos,_,_), (a,b,d)),p in zip(rows,_read(model,[r for r,_ in rows]),strict=True):
            # Neutral if both underflow. Never invent a win for either.
            first = arm_mass(pos,p,a)
            den = first+arm_mass(pos,p,b)
            values.append(d*(first/den-.5) if den else 0.)
        out.append(sum(values)/len(values))
    return np.asarray(out)


def _robust(gains):
    # A single game (even one with many similar questions) cannot pass the gate.
    return len(gains)>1 and float(np.sum(gains)-max(0.,max(gains)))>0.


def _margin(pos,scores,a,b):
    facts = getattr(pos,"facts",None)
    if facts is not None and facts.category=="counter" and facts.groups[a]!=facts.groups[b]:
        return sum(float(x) if facts.groups[i]==facts.groups[a] else -float(x)
                   for i,x in enumerate(scores))
    return arm_mass(pos,scores,a)-arm_mass(pos,scores,b)


def _protect(model, protected, old, guard, params, saved, stats):
    """Backtrack against earlier experience only, before reading fresh scores."""
    proposed = [p.detach().clone() for p in params]
    scale = 1.
    while True:
        new = _marks(model,protected)
        loss = int(((old==1)&(new!=1)).sum())
        improvement = int(((old==-1)&(new==1)).sum())
        drift = sum(choice_index(pos,p)!=choice_index(pos,q)
                    for (pos,p,_),q in zip(guard,_read(model,guard),strict=True))
        stats.update(guard_changes=int(drift),lost=loss,switched=improvement,scale=scale)
        # Weak labels must not overturn even one confirmed top choice.
        if not loss and drift<=.10*len(guard):
            return True
        if stats.get("backtracked"):
            return False
        # A single interpolation towards the old policy. Estimate the nearest
        # crossing from the probability gaps of the actual damaged choices.
        damaged = [item for item,bad in zip(protected,(old==1)&(new!=1)) if bad]
        after = list(_read(model,[r for r,_ in damaged]))
        with torch.no_grad():
            for p,value in zip(params,saved,strict=True):
                p.copy_(value)
        scale = .5
        for ((pos,_,_),_),p,q in zip(damaged,_read(model,[r for r,_ in damaged]),after,strict=True):
            a,b = choice_index(pos,p),choice_index(pos,q)
            margin = _margin(pos,p,a,b)
            if margin<=0:
                return False
            scale = min(scale, .5*margin/(margin+max(0.,_margin(pos,q,b,a))))
        with torch.no_grad():
            for p,base,target in zip(params,saved,proposed,strict=True):
                p.copy_(torch.lerp(base,target,scale))
        stats["backtracked"] = True


def distill(model, optimizer, history, games, bank, memory):
    """One prospective challenge, with a rollback of the shared neural scorer.

    First batch: separate games, never a random split of individual decisions.
    Later batches: challenge only the previous history on fresh game seeds.
    No gradient is taken on the challenge set and no retries on that batch.
    """
    records = [(g,observations(g)) for g in games]
    if history:
        allowed = [item for item in history if safe_preference(item)]
        history.clear()
        history.extend(allowed)
    protected = list(bank or ())
    if protected:
        # A stale checkpoint or a delayed weak observation must never teach an
        # earlier verdict against the current, independently rechecked pair.
        retire_trials(history,protected)
        covered = confirmed_filter(protected)
        records = [(g,[entry for entry in rows if not covered(entry[:2])]) for g,rows in records]
    stats = dict(collected=sum(len(r) for _,r in records),fit=0,checks=0,checked_games=0,
                 attempted=0,kept=0,improved=0,regressed=0,guard_changes=0)
    if not stats["collected"]:
        return stats
    if history:
        train = list(history)
        test = records
    else:
        cut = len(records)//2
        train = [(x,t) for _,rows in records[:cut] for x,t,_ in rows]
        test = records[cut:]
    if history is not None:
        history.extend((x,t) for _,rows in records for x,t,_ in rows)
    if not train:
        return stats
    # Conservatively exclude the same state in both old and enriched formats.
    # Extra rule inputs cannot make a reused training row an independent test.
    known = {fingerprint(x[0],rules=False) for x,_ in train+protected}
    groups = defaultdict(list)
    for g,rows in test:
        for x,t,terminal in rows:
            if terminal and fingerprint(x[0],rules=False) not in known:
                groups[g.seed].append((x,t))
    checks = list(groups.values())
    stats.update(fit=len(train),checks=sum(map(len,checks)),checked_games=len(checks))
    if len(checks)<2:
        return stats

    # Independent sampling keeps the ordinary self-play optimizer reproducible
    # whether the proposal survives or rolls back.
    rng = np.random.default_rng([games[0].seed,0xD157])
    excluded = {fingerprint(row[0],rules=False) for group in checks for row,_ in group}
    control = [row for row in _draw(list(memory),rng,256) if fingerprint(row[0],rules=False) not in excluded]
    controls = [(row[0],p,row[2]) for row,p in zip(control,_read(model,control),strict=True)]
    guard,anchors = controls[::2],controls[1::2]
    before = _measure(model,checks)
    old = _marks(model,protected)
    flags = {p:p.requires_grad for p in model.parameters()}
    params = [p for p in model.policy.parameters() if flags[p]]
    saved = [p.detach().clone() for p in params]
    opt = torch.optim.AdamW(params,lr=optimizer.param_groups[0]["lr"],weight_decay=0.)
    stats["attempted"] = 1
    try:
        for p in flags:
            p.requires_grad_(False)
        for p in params:
            p.requires_grad_(True)
        # One shuffled pass. Unconfirmed samples never enter the victory bank,
        # target distributions, game returns, or the main optimizer's momentum.
        rng.shuffle(train)
        for i in range(0,len(train),32):
            _review_step(model,opt,train[i:i+32],_draw(anchors,rng,32),relative=True)
        if not _protect(model,protected,old,guard,params,saved,stats):
            return stats
        gains = _measure(model,checks)-before
        stats.update(improved=int((gains>0).sum()),regressed=int((gains<0).sum()),
                     mean_gain=float(gains.mean()))
        if not _robust(gains):
            return stats
        stats["kept"] = 1
        return stats
    finally:
        with torch.no_grad():
            for p,value in zip(params,saved,strict=True):
                if not stats["kept"]:
                    p.copy_(value)
        for p,flag in flags.items():
            p.requires_grad_(flag)
        model.zero_grad(set_to_none=True)
