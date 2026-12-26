"""Replay evidence confirmed on fresh worlds and measure the actual choice.

Keep two kinds of supervision separate. Terminal returns teach state value.
Only a confirmed pair can change the replay distribution. The independent
distillation pass also uses the relative loss, without relabeling a game.
"""
from __future__ import annotations

from itertools import islice
import numpy as np
import torch

from .experience import priority_review, choice_index, arm_index, arm_mass
from .drills import fingerprint
from .model import _batch, infer, scores


def target(row, test):
    if test is None:
        return row
    pos, prior, z = row
    a,b,delta = test
    if a==b or not (0<=a<len(prior) and 0<=b<len(prior) and 0<abs(delta)<=1):
        raise ValueError("分支样本的操作或差值无效")
    better,worse = (a,b) if delta>0 else (b,a)
    # Leave every untested alternative at its observed mass. A small win-rate
    # margin or a timing-only difference makes a smaller correction.
    adjusted = prior.copy()
    # A partial transfer alone can keep teaching the wrong ranking after
    # a confirmed upset. Close at least half the old gap and move a share
    # of the remaining gap in the verified direction. This lower bound is
    # continuous in the evidence and never exceeds the worse arm's mass.
    if arm_index(pos,better)==arm_index(pos,worse):
        return row
    bad,good = arm_mass(pos,prior,worse),arm_mass(pos,prior,better)
    transfer = max(bad*abs(delta), (bad-good)*(1+abs(delta))/2)
    for j in range(len(prior)):
        if arm_index(pos,j)==arm_index(pos,worse):
            adjusted[j] *= 1-transfer/bad if bad else 1
    adjusted[better] += transfer
    return pos,adjusted,z


def _read(model, rows):
    stream = iter(rows)
    while batch:=list(islice(stream,48)):
        for p,_ in infer(model,[row[0] for row in batch]):
            yield p


def _marks(model, bank):
    """+1 selects the better tested choice, -1 the worse, 0 an untested one."""
    choices = []
    for ((pos,_,_), (a,b,d)),p in zip(bank,_read(model,(x for x,_ in bank)),strict=True):
        a,b = arm_index(pos,a),arm_index(pos,b)
        better,worse = (a,b) if d>0 else (b,a)
        pick = choice_index(pos,p)
        choices.append(1 if pick==better else -1 if pick==worse else 0)
    return np.array(choices,np.int8)


def _draw(rows, rng, n):
    return [rows[i] for i in rng.choice(len(rows),min(n,len(rows)),replace=False)]


def _review_step(net, opt, labels, controls, *, relative=False,limits=None):
    # Here the entire remainder of each legal set is still present. Neither
    # untried moves nor a third move that became the favourite are labelled bad.
    rows = [item[0] for item in labels]+controls
    positions = [x[0] for x in rows]
    inputs, lengths = _batch(positions,net.query.device)
    logits,_ = scores(net,inputs,positions,lengths)
    from .revision import comparison_loss
    loss = comparison_loss(logits,labels,limits=None if relative else limits)
    if loss is None or not loss.requires_grad:
        return
    if controls:
        logp = logits[len(labels):].log_softmax(1).masked_fill(~inputs[-1][len(labels):],0.)
        probs = np.zeros(tuple(logp.shape),np.float32)
        for i,(_,p,_) in enumerate(controls):
            probs[i,:len(p)] = p
        loss = loss - (torch.from_numpy(probs).to(net.query.device)*logp).sum(1).mean()
    opt.zero_grad(set_to_none=True)
    loss.backward()
    if getattr(net, "finishing", None) is not None:
        from .model import finishing_window
        if not any(finishing_window(row[0]) for row, _ in labels):
            # A control row is not evidence. Do not apply earlier Adam
            # momentum to the protected scorer on an unrelated review.
            net.finishing.zero_grad(set_to_none=True)
            if net.rule_adapter is not None:
                net.rule_adapter.finishing.zero_grad(set_to_none=True)
    torch.nn.utils.clip_grad_norm_(opt.param_groups[0]["params"],1.,error_if_nonfinite=True)
    opt.step()


def review_policy(model,optimizer,bank,memory,rng,*,rounds=4,protect=(),relative=False,limits=None):
    """Try corrections on hard training cases. Keep only useful changes.

    This is an in-sample optimizer pass. Disjoint regression and arena sets
    never enter this function or determine the number of update steps.
    """
    items = list(bank)
    focus = priority_review(items,model,limit=64,diverse=True)
    stats = dict(total=len(items),focus=len(focus),tried=0,kept=0,switched=0,
                 lost=0,other=0,anchor_n=0,anchor_changed=0)
    if not focus:
        return stats
    prior = _marks(model,items)
    protected = list(protect)
    protected_before = _marks(model,protected) if protected else None
    # Anchor a disjoint slice of ordinary training positions for a drift check.
    used = {fingerprint(row[0],rules=False) for row,_ in items}
    controls = []
    for row in _draw(list(memory),rng,512):
        key = fingerprint(row[0],rules=False)
        if key not in used:
            controls.append(row)
            used.add(key)
        if len(controls)==256:
            break
    controls = [(row[0],p,row[2]) for row,p in zip(controls,_read(model,controls),strict=True)]
    guard = controls[:len(controls)//2]
    replay = controls[len(guard):]
    stats["anchor_n"] = len(guard)
    baseline = [choice_index(x[0],x[1]) for x in guard]
    if not relative:
        from .revision import revise_experts
        revision = revise_experts(model,items,focus,guard,replay,rounds=rounds,limits=limits)
        stats.update({"expert_"+key:value for key,value in revision.items()})
        if revision["kept"]:
            # Do not give the second pass credit for the first, or let it
            # undo a verified correction while chasing another example.
            prior = _marks(model,items)
            focus = priority_review(items,model,limit=64,diverse=True)
            if not focus:
                return stats
    trained = {p:p.requires_grad for p in model.parameters()}
    params = [p for name,p in model.named_parameters() if p.requires_grad
              and name.startswith(("policy.","action_input.","action_norm.","deck_reader.policy.",
                                   "finishing.policy.","finishing.action_input.","finishing.action_norm.",
                                   "rule_adapter.policy.","rule_adapter.finishing."))]
    def snapshot():
        return [p.detach().clone() for p in params]
    initial = snapshot()
    from .revision import progress_check
    progress = None if relative else progress_check(model,focus,limits)
    saved,best = initial,(0,0,0,0.)
    opt = torch.optim.AdamW(params,lr=.0005,weight_decay=0.)
    try:
        for p in trained:
            p.requires_grad_(False)
        for p in params:
            p.requires_grad_(True)
        for step in range(1,rounds+1):
            for _ in range(6):
                labels = _draw(focus,rng,12)+_draw(items,rng,12)
                options = {"relative":True} if relative else ({"limits":limits} if limits else {})
                _review_step(model,opt,labels,_draw(replay,rng,24),**options)
            stats["tried"] = step
            now = _marks(model,items)
            guard_diff = sum(choice_index(row[0],p)!=old for row,p,old in
                             zip(guard,_read(model,guard),baseline,strict=True))
            switched = int(((prior==-1)&(now==1)).sum())
            lost = int(((prior==1)&(now!=1)).sum())
            other = int(((prior==-1)&(now==0)).sum())
            # A verified comparison can improve across several batches.
            # Unconfirmed resource estimates still require an actual switch.
            partial = progress() if progress and not (switched or guard_diff or other) else 0.
            score = (switched-lost,-guard_diff,-other,partial)
            safe = protected_before is None or not (
                (protected_before==1) & (_marks(model,protected)!=1)).any()
            if score>best and not lost and guard_diff<=len(guard)*.10 and safe:
                best,saved = score,snapshot()
                stats.update(kept=step,switched=switched,lost=lost,other=other,
                             anchor_changed=guard_diff,partial=int(not switched))
            if not (now==-1).any():
                break
            focus = priority_review(items,model,limit=64,diverse=True)
            if not focus:
                break
    finally:
        with torch.no_grad():
            for p,value,old in zip(params,saved,initial,strict=True):
                p.copy_(value)
                if stats["kept"] and not torch.equal(old,value):
                    optimizer.state.pop(p,None)
        for p,flag in trained.items():
            p.requires_grad_(flag)
        model.zero_grad(set_to_none=True)
    return stats
