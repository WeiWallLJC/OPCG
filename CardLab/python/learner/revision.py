"""Reopen inherited scoring weights only for verified self-play comparisons.

No new vote is added to the policy. A trial updates the actual old networks
while the main actor, rule reader and value model stand still. On rejection
both the weights and their optimizer state remain exactly as they were.
"""
from __future__ import annotations

import numpy as np
import math
import torch
from torch.nn import functional as F

from .experience import choice_index
from .model import _batch, finishing_window, scores


def disagreements(predict,probes):
    """Ask where the inherited advice actually reverses an action ranking.

    This is a source of questions only. It does not choose the play, assign
    a label or inspect the outcome. Opaque external policies remain supported.
    """
    from .model import infer
    from .selection import preferred
    from .experience import arm_mass
    result = {}
    for seat in (0,1):
        fn = predict[seat] if isinstance(predict,tuple) else predict
        if getattr(fn,"func",None) is not infer or not fn.args:
            continue
        net = fn.args[0]
        if not any(getattr(net,k,None) is not None for k in ("tactics","turn_head","basics")):
            continue
        indices = [i for i,q in enumerate(probes) if q.point.view["actor"]==seat]
        for start in range(0,len(indices),48):
            batch = indices[start:start+48]
            rows = [probes[i].point.position for i in batch]
            naked = infer(net,rows,consult_experts=False)
            for i,p,(probs,_) in zip(batch,rows,naked,strict=True):
                q = probes[i]
                top,alt = q.first(),preferred(probs,p)
                if q.same(top,alt):
                    continue
                # Include other decisions that now outrank the original
                # favourite. A high-cost activation can lose first place
                # even if a third, untested action is the most likely.
                mass = arm_mass(p,probs,top)
                rev = {j for j in q.options(top) if arm_mass(p,probs,j)>mass}
                rev.add(alt)
                result[i] = (alt,rev,float(np.abs(probs-q.prior).sum()))
    return result


def protect_policy(model,bank):
    """Guard verified good choices during ordinary updates as well as review.

    Only decisions still supported by the latest comparison are protected.
    An opposite recheck replaces its old label *before* this snapshot.
    Value-only heads are independent and keep their actual game returns.
    """
    from .coach import _marks
    items = list(bank)
    good = [item for item,m in zip(items,_marks(model,items),strict=True) if m==1]
    if not good:
        return None
    value = ("value.","deck_reader.value.","rule_adapter.value.")
    old = {p:p.detach().clone() for k,p in model.named_parameters()
           if p.requires_grad and not k.startswith(value)}

    @torch.no_grad()
    def check(optimizer):
        damaged = int((_marks(model,good)!=1).sum())
        report = dict(protected_choices=len(good),policy_conflicts=damaged,policy_reverted=0)
        if not damaged:
            return report
        # Retry a smaller update, then re-evaluate every protected choice.
        # Never let momentum reapply a discarded update on the next batch.
        changed = {p:p.detach().clone() for p,v in old.items() if not torch.equal(p,v)}
        for p,new in changed.items():
            optimizer.state.pop(p,None)
            p.copy_(torch.lerp(old[p],new,.5))
        if (_marks(model,good)!=1).any():
            for p in changed:
                p.copy_(old[p])
            report["policy_reverted"] = 1
        return report
    return check


def _indices(position, index):
    return next((g for g in getattr(position,"copy_groups",()) if index in g),(index,))


def sides(pos,a,b):
    # The player first compares defending versus taking the hit, then
    # chooses a payment. Within a group, identical copies share one vote.
    facts = getattr(pos,"facts",None)
    if getattr(facts,"category",None)=="counter" and facts.groups[a]!=facts.groups[b]:
        left = np.flatnonzero(facts.groups==facts.groups[a]).tolist()
        right = np.flatnonzero(facts.groups==facts.groups[b]).tolist()
    else:
        left,right = list(_indices(pos,a)),list(_indices(pos,b))
    return left,right


def _gap(logits,pos,a,b):
    left,right = sides(pos,a,b)
    return logits[left].logsumexp(0)-logits[right].logsumexp(0)


def log_odds(pos,probs,a,b):
    left,right = sides(pos,a,b)
    floor = np.finfo(np.float32).tiny
    return (math.log(max(floor,sum(float(probs[i]) for i in left))) -
            math.log(max(floor,sum(float(probs[i]) for i in right))))


def evidence_step(delta):
    """One comparison, one bounded odds multiplier, even after replay.

    Pool its paired net advantage with an equally weighted neutral result.
    The resulting directional odds are (2+|d|)/(2-|d|), at most 3:1.
    This is a conservative update budget, not a win probability.
    """
    return math.log((2+abs(delta))/(2-abs(delta)))


def allowance(limits,pos,a,b,d):
    return (limits or {}).get((id(pos),a,b,d>0),evidence_step(d))


def progress_check(model,focus,limits):
    """Credit a smaller residual error without counting it as a switch.

    Use the same fixed cases, original evidence and cumulative ceiling across
    the trial. No reward for pushing an already solved pair further apart.
    """
    from .coach import _read
    items = list(focus)
    def error():
        loss = 0.
        for ((p,prior,_),(a,b,d)),probs in zip(items,_read(model,(r for r,_ in items)),strict=True):
            good,bad = (a,b) if d>0 else (b,a)
            limit = allowance(limits,p,a,b,d)
            target = min(min(0.,log_odds(p,prior,good,bad))+limit,evidence_step(1.))
            loss += abs(d)*max(0.,target-log_odds(p,probs,good,bad))
        return loss
    initial = error()
    return lambda: initial-error()


def comparison_loss(logits, labels, *, limits=None):
    """Compare total probability mass for the two tested actions only."""
    gaps = []
    margins = []
    ceilings = []
    for i,((pos,prior,_),(a,b,d)) in enumerate(labels):
        if not (0<=a<len(pos[2]) and 0<=b<len(pos[2]) and a!=b and 0<abs(d)<=1):
            raise ValueError("复验动作或胜负差值无效")
        left,right = _indices(pos,a),_indices(pos,b)
        if left==right:
            continue
        gaps.append(_gap(logits[i],pos,a,b))
        margins.append(d)
        old = log_odds(pos,prior,a,b)*(1 if d>0 else -1)
        # A stored label never gains strength just because the network
        # saw it again. Already confident correct choices need no push.
        limit = allowance(limits,pos,a,b,d)
        ceilings.append(min(old+limit,limit,evidence_step(1.)))
    if not gaps:
        return None
    margin = logits.new_tensor(margins)
    gap = margin.sign()*torch.stack(gaps)
    active = gap.detach() < logits.new_tensor(ceilings)
    if not active.any():
        return None
    return (margin.abs()*F.softplus(-gap)*active).mean()


def _project(model,damaged,params,initial):
    """Remove the parts of a proposed step that overturned verified choices.

    Use the local gradients of the actually violated logit gaps, not a global
    learning-rate change. The approximation is never trusted without a new
    forward pass over every protected comparison.
    """
    gradients = []
    weights = tuple(params)
    # Each graph contains one decision and can be released immediately.
    for (pos,_,_), (a,b,d) in damaged:
        good = a if d>0 else b
        inputs,lengths = _batch([pos],model.query.device)
        raw = scores(model,inputs,[pos],lengths)[0][0]
        current = choice_index(pos,raw.detach().softmax(0).cpu().numpy())
        margin = _gap(raw,pos,good,current)
        if not margin.requires_grad or margin.detach()>0:
            continue
        grad = torch.autograd.grad(margin,weights,allow_unused=True)
        direction = torch.cat([(g if g is not None else torch.zeros_like(p)).reshape(-1)
                               for p,g in zip(weights,grad,strict=True)])
        if direction.norm()>0:
            gradients.append(direction/direction.norm())
    if not gradients:
        return False
    with torch.no_grad():
        # Orthogonal projection of the *change* relative to the initial
        # state. A pseudoinverse handles repeated or dependent constraints.
        g = torch.stack(gradients)
        delta = torch.cat([(p-initial[p]).flatten() for p in weights])
        corr = g.T @ (torch.linalg.pinv(g @ g.T,hermitian=True) @ (g @ delta))
        if not torch.isfinite(corr).all():
            return False
        for p,x in zip(weights,corr.split([p.numel() for p in weights]),strict=True):
            p.sub_(x.view_as(p))
    return True


def _step(model, opt, labels, anchors, *, limits=None):
    positions = [x[0] for x,_ in labels]+[row[0] for row in anchors]
    inputs,lengths = _batch(positions,model.query.device)
    logits,_ = scores(model,inputs,positions,lengths)
    loss = comparison_loss(logits,labels,limits=limits)
    if loss is None or not loss.requires_grad:
        return False
    if anchors:
        # Match the current policy on unrelated decisions, never a stale
        # replay label. The separate guard set is never backpropagated.
        start = len(labels)
        logp = logits[start:].log_softmax(1).masked_fill(~inputs[-1][start:],0.)
        y = np.zeros(tuple(logp.shape),np.float32)
        for j,(_,p,_) in enumerate(anchors):
            y[j,:len(p)] = p
        loss = loss-(torch.from_numpy(y).to(logp.device)*logp).sum(1).mean()
    opt.zero_grad(set_to_none=True)
    loss.backward()
    norm = torch.nn.utils.clip_grad_norm_(opt.param_groups[0]["params"],1.,error_if_nonfinite=True)
    if not norm:
        return False
    opt.step()
    return True


def revise_experts(model,bank,focus,guard,anchors,*,rounds,limits=None):
    """Try to repair the older turn, battle and resource scorers in place."""
    from .coach import _marks, _read
    names = ("turn_head","tactics","basics")
    report = dict(attempted=0,kept=0,switched=0,lost=0,anchor_changed=0,
                  rejected_loss=0,rejected_drift=0,**{k:0 for k in names})
    if not focus or not rounds or not any(getattr(model,k,None) is not None for k in names):
        return report
    # The two groups have disjoint weights. A regular hand should never
    # alter the zero-life policy, even when an old tactical head covers both.
    model.separate_experts()
    before = _marks(model,bank)
    guard_before = [choice_index(p,probs) for p,probs,_ in guard]
    flags = {p:p.requires_grad for p in model.parameters()}
    params = {}
    for late in {bool(model.finishing is not None and finishing_window(row[0])) for row,_ in focus}:
        for name in names:
            if getattr(model,name,None) is not None:
                head = model.finish_experts[name] if late else getattr(model,name)
                for p in head.parameters():
                    params[p] = name
    initial = {p:p.detach().clone() for p in params}
    progress = progress_check(model,focus,limits)
    best,weights = (0,0,0,0.),initial
    opt = torch.optim.AdamW(list(params),lr=.0005,weight_decay=0.)
    # This generator is local. Review must not change future deals.
    rng = np.random.default_rng(0)
    try:
        model.requires_grad_(False)
        for p in params:
            p.requires_grad_(True)
        for stage in range(rounds):
            from .coach import _draw
            changed = False
            for _ in range(6):
                labels = _draw(focus,rng,12) + _draw(bank,rng,12)
                changed |= _step(model,opt,labels,_draw(anchors,rng,24),**({"limits":limits} if limits else {}))
            if not changed:
                break
            report["attempted"] += 1
            after = _marks(model,bank)
            damaged = np.flatnonzero((before==1)&(after!=1))
            while len(damaged):
                if not _project(model,[bank[i] for i in damaged],params,initial):
                    break
                report["projected"] = report.get("projected",0)+1
                after = _marks(model,bank)
                remaining = np.flatnonzero((before==1)&(after!=1))
                if len(remaining)>=len(damaged):
                    break
                damaged = remaining
            switched = int(((before==-1)&(after==1)).sum())
            lost = int(((before==1)&(after!=1)).sum())
            other = int(((before==-1)&(after==0)).sum())
            drift = sum(choice_index(p,q)!=old for (p,_,_),q,old in
                        zip(guard,_read(model,guard),guard_before,strict=True))
            if lost or drift > .10*len(guard):
                report["rejected_loss"] += int(bool(lost))
                report["rejected_drift"] += int(drift > .10*len(guard))
                continue
            # Without a switch, demand improvement and zero anchor drift.
            score = (switched,-drift,-other,progress() if not switched and not drift and not other else 0.)
            if score>best:
                best = score
                weights = {p:p.detach().clone() for p in params}
                report.update(kept=1,switched=switched,anchor_changed=drift,partial=int(not switched))
            if not (after==-1).any():
                break
    finally:
        with torch.no_grad():
            for p,name in params.items():
                p.copy_(weights[p])
                if not torch.equal(initial[p],weights[p]):
                    report[name] = 1
        for p,flag in flags.items():
            p.requires_grad_(flag)
        model.zero_grad(set_to_none=True)
    return report
