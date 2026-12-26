"""Audit a proposed action against public facts and fresh matched games.

Public evidence changes how much confirmation we require. It neither
awards wins nor selects cards. The second check uses one fixed sample,
the same opening alternatives and the same pre-selected third control.
"""
from dataclasses import replace
from math import comb, copysign

import numpy as np

from .rule_features import FIELDS


def risk(position, a, b):
    """Explain why choosing a over b needs unusually strong evidence."""
    if a == b or any(a in g and b in g for g in getattr(position,"copy_groups",())):
        return "copy"
    f = getattr(position,"facts",None)
    if f is not None:
        kind = f.category
        if kind == "paidGuard" and not f.groups[a] and f.groups[b]:
            return kind
        if kind in ("counter","block","search","ready") and f.groups[a]==f.groups[b]:
            delta = f.resources[a]-f.resources[b]
            if np.all(delta<=0) and np.any(delta<0):
                return kind
        if kind == "main":
            # derive() accounts for known attack/attachment reactions.
            act = f.actions[a]
            if act[3] and not act[7] and not act[9] and f.resources[a,2]<0:
                return "attack"
            if act[5] and np.any(f.resources[a]<0):
                return "emptyTargets"
            if act[2] and f.resources[a,1]<0:
                return "attach"
    rules = getattr(position,"rules",None)
    if rules is None:
        return ""
    def known(i,key):
        j = FIELDS.index(key)
        row = rules.facts[i]
        return row[j] if row[j+len(FIELDS)] else None
    for key in ("selfBottom","deployLocked"):
        if known(a,key) and not known(b,key):
            return key
    if not known(a,"uncertain"):
        paid = any(known(a,key) for key in ("discard","payDon","returnDon"))
        if paid and known(a,"gate")==0:
            return "gate"
        if paid and (known(a,"targets")==0 or known(a,"deployable")==0):
            return "fee"
    return ""


def _votes(left,right,actor,turn,timing):
    """One pre-registered sign test, with no secondary success criterion."""
    won = lost = 0
    same = True
    for x,y in zip(left,right,strict=True):
        same &= x[0]==y[0]
        a,b = (row[0]==actor and (not timing or row[2]==turn) for row in (x,y))
        won += int(a and not b)
        lost += int(b and not a)
    n = won+lost
    tail = sum(comb(n,k) for k in range(won,n+1))/2**n
    return dict(votes=[won,lost],p=tail,margin=(won-lost)/len(left),
                compatible=bool(not timing or same))


def confirm(client,catalog,predict,chunk,anchors,pinned,checks,controls,limit,trials):
    """Replicate marginal claims and conflicts after the existing veto.

    Run a fixed second draw only for provisional successes. The final
    preference is capped by the smallest verified effect. A failed test
    cannot choose the other arm, switch metrics or request a larger draw.
    """
    from .continuations import _run, _seeds, MAX_WORLDS
    replications = {}
    for i,((episode,q,pair,seeds),check) in enumerate(zip(chunk,checks,strict=True)):
        if not check["accepted"]:
            continue
        pos = q.point.position
        arm = int(check["advantage"]<0)
        win,lose = pair[arm],pair[1-arm]
        control = check.get("control")
        other = controls[i][1][0] if control else None
        reason = risk(pos,win,lose) or (risk(pos,win,other) if control else "")
        # Existing tests can already be decisive for the fixed endpoint.
        # Retain the special all-world immediate-win proof for equal attack
        # orders. Its unassisted control has already been tested separately.
        if not reason and (control or {}).get("status")=="both_attack_orders_win":
            continue
        if not reason and check["p"]<=.05 and (not control or control["p"]<=.05):
            continue
        # No legacy empty position carries the inputs needed to identify
        # a comparable observation. New encodings always have four arrays.
        if not reason and not pos:
            continue
        if anchors:
            q = replace(q,point=replace(q.point,game=anchors[i]))
        # A continuation learned at a later window must not carry an
        # otherwise weak opening. Compare this choice with natural play.
        q = replace(q,lesson=None,pressure=False,inspect_arm=None)
        actor,turn = q.point.view["actor"],q.point.view["turn"]
        used = _seeds(np.random.default_rng([0xAB13,*seeds]),trials,seeds)
        # The normal confirmation uses two ordinary sets. A contradiction
        # gets the supported full budget and the stricter one-sided test.
        n = MAX_WORLDS if reason else min(MAX_WORLDS,2*trials)
        alpha = .01 if reason else .05
        fresh = _seeds(np.random.default_rng([0xC0DE,*seeds]),n,[*seeds,*used])
        def run(arms):
            rows = []
            for j in range(0,n,limit):
                job = (None,q,arms,fresh[j:j+limit])
                rows.extend(_run(client,[job],catalog,predict,pinned))
            return rows
        results = run((win,lose))
        winner = results[::2]
        tests = [_votes(winner,results[1::2],actor,turn,check["signal"]=="immediate")]
        branches = 2*n
        if other is not None:
            tests.append(_votes(winner,run((other,)),actor,turn,control["signal"]=="immediate"))
            branches += n
        ok = all(t["p"]<=alpha and t["compatible"] for t in tests)
        check["attribution"] = dict(risk=reason,worlds=n,max_tail=alpha,accepted=ok,
                                    branches=branches,proposed=arm,tests=tests)
        check["branches"] += branches
        if ok:
            replications[i] = tuple(fresh)
            old = check["advantage"]
            cap = min(t["margin"] for t in tests)
            check["advantage"] = copysign(min(abs(old),cap),old)
        else:
            check.update(accepted=False,status="attribution_rejected",advantage=0.)
        if episode is not None:
            episode.counts.update(attribution_checked=1,attribution_risky=int(bool(reason)),
                                  attribution_confirmed=int(ok),attribution_rejected=int(not ok),
                                  attribution_branches=branches,branches=branches)
    # Keep random draws separate from the public comparison report.
    return replications
