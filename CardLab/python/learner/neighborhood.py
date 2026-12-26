"""Out-of-pair checks on the actor's other self-play observations.

These rows carry no target action. Sampling never reads the stored policy,
the winner, the proposed update, or any independent evaluation positions.
"""
from __future__ import annotations

from collections import Counter, defaultdict

import numpy as np

from .drills import fingerprint
from .experience import choice_index
from .rule_features import FIELDS


_RULES = {k:FIELDS.index(k) for k in
          ("selfBottom","deployLocked","gate","payDon","discard","returnDon")}


def _families(p):
    """Stratify opportunities to lose resources, not previous mistakes."""
    f = getattr(p,"facts",None)
    if f is not None:
        if f.category=="counter":
            yield "guarded" if f.groups.all() else "short" if not f.groups.any() else "payments"
        elif f.category=="main":
            if (f.resources[:,2]<0).any():
                yield "attack"
            if f.actions[:,5].any():
                yield "emptyTargets"
            if ((f.actions[:,2]>0)&(f.resources[:,1]<0)).any():
                yield "attach"
        else:
            yield f.category
    rules = getattr(p,"rules",None)
    if rules is not None:
        a = rules.facts
        for key,j in _RULES.items():
            known = a[:,j+len(FIELDS)]>0
            # Missing and false are distinct for a failed condition.
            if (known & ((a[:,j]==0) if key=="gate" else (a[:,j]>0))).any():
                yield key if key in ("selfBottom","deployLocked","gate") else "cost"


def _context(p):
    # All quantities use the existing actor feature normalization.
    # Match lethal vs nonlethal, life, hand size, board, available DON,
    # battle power and turn. Do not use the opponent's unobserved cards.
    state = p[1][0]
    return (int(p[0][0,1]),state[7]==0,round(float(state[38])*7),
            *state[[4,7,8,11,14,39,40]])


def audit_rows(memory,labels,limit=256):
    """Select up to limit distinct non-label rows, nearest per risk family.

    Rotate through families so that common main-phase windows cannot drown
    out rare payments or effects. Also cover risks absent from the current
    comparisons: shared weights can introduce errors even across phases.
    """
    if type(limit) is not int or limit<0:
        raise ValueError("相似局面检查数量无效")
    if not limit:
        return []
    seen = set()
    references = defaultdict(list)
    for (p,_,_),_ in labels:
        seen.add(fingerprint(p,rules=False))
        for family in set(_families(p)):
            references[family].append(_context(p))
    rows,contexts = [],[]
    buckets = defaultdict(list)
    for row in memory:
        p = row[0]
        if len(p[2])<2:
            continue
        families = set(_families(p))
        if not families:
            continue
        key = fingerprint(p,rules=False)
        if key in seen:
            continue
        seen.add(key)
        for family in families:
            buckets[family].append(len(rows))
        rows.append(row)
        contexts.append(_context(p))
    if len(rows)<=limit:
        return rows
    x = np.asarray(contexts,dtype=np.float32)
    # Categorical mismatches and L1 distance in visible numeric features.
    # One vector per reference, not a replay-by-history distance matrix.
    for family,indices in buckets.items():
        values = x[indices]
        distances = np.full(len(indices),np.inf)
        for ref in np.asarray(references[family],dtype=np.float32):
            distance = (values[:,:3]!=ref[:3]).sum(1)+np.abs(values[:,3:]-ref[3:]).sum(1)
            np.minimum(distances,distance,out=distances)
        # Pop closest first, preferring recent memory when equally near.
        buckets[family] = [indices[i] for i in np.argsort(-distances,kind="stable")]
    order = sorted(buckets,key=lambda k:(not references[k],k))
    selected = {}
    while order and len(selected)<limit:
        for family in order:
            bucket = buckets[family]
            while bucket and bucket[-1] in selected:
                bucket.pop()
            if bucket:
                i = bucket.pop()
                selected[i] = rows[i]
            if len(selected)==limit:
                break
        order = [k for k in order if buckets[k]]
    return list(selected.values())


def regressions(rows,before,after):
    """Count new, observable costs. A different ranking alone is allowed."""
    from .attribution import risk
    changes = Counter()
    for (p,_,_),prior,current in zip(rows,before,after,strict=True):
        old,new = choice_index(p,prior),choice_index(p,current)
        if new!=old and (kind:=risk(p,new,old)) and not risk(p,old,new):
            # Trading one cost for another has no definite ordering.
            changes[kind] += 1
    return dict(changes)
