"""Validate a proposed policy change against its evidence and unseen neighbours.

This check covers the ordinary optimizer and gradient-based reviews.
Only the action weights are interpolated. Actual game returns remain available
to the independent value heads on a rejected step.
"""
from __future__ import annotations

from collections import Counter
import math

import numpy as np
import torch

from .coach import _read
from .drills import fingerprint
from .experience import arm_index, choice_index
from .neighborhood import audit_rows, regressions
from .revision import allowance, evidence_step, log_odds


def safe_preference(item):
    """Weak or resource-only estimates cannot overturn observable facts."""
    from .attribution import risk
    (pos,_,_),(a,b,d) = item
    good,bad = (a,b) if d>0 else (b,a)
    return not risk(pos,good,bad)


def _votes(labels,probabilities):
    votes = []
    for ((pos,_,_),(a,b,d)),probs in zip(labels,probabilities,strict=True):
        pick = choice_index(pos,probs)
        good,bad = (a,b) if d>0 else (b,a)
        votes.append(1 if pick==arm_index(pos,good) else -1 if pick==arm_index(pos,bad) else 0)
    return np.array(votes,dtype=np.int8)


# The largest possible shift of a binary probability under the maximum
# permitted odds multiplier. Also constrain total variation on other rows.
MAX_SHIFT = math.tanh(evidence_step(1.)/4)


class PolicyCheck:
    def _base(self,rows,predictions):
        # A local correction may already have crossed the original prior.
        # Enforce the cumulative gradient budget on the underlying scorer.
        # Otherwise even a tiny unrelated update in a later batch can be
        # rejected globally because the separate readout did its job.
        layer = self.model.calibration
        if layer is None:
            return predictions
        try:
            self.model.calibration = None
            return list(_read(self.model,rows))
        finally:
            self.model.calibration = layer

    def __init__(self,model,memory,bank,additional=(),exclude=(),*,limits=None):
        self.model = model
        model.separate_experts()
        self.labels = list(bank)
        self.extra = list(additional)
        comparisons = self.labels+self.extra
        self.rows = [row for row,_ in comparisons]
        held = list(exclude)
        self.neighbours = audit_rows(memory,comparisons+held)
        self.rows.extend(self.neighbours)
        # Weak observations are not a held-out check. Bound the policy
        # movement on them as well, including the first unlabelled batch.
        self.rows.extend(row for row,_ in held)
        self.before = list(_read(model,self.rows))
        self.votes = _votes(self.labels,self.before[:len(self.labels)])
        self.saved = {p:p.detach().clone() for name,p in model.named_parameters()
                      if not name.startswith(("value.","deck_reader.value.","rule_adapter.value."))
                      and (p.requires_grad or name.startswith(
                          ("basics.","tactics.","turn_head.","finish_experts.")))}
        self.limits = []
        self.pooled = []
        unadjusted = self._base(self.rows[:len(comparisons)],self.before)
        for ((pos,prior,_),(a,b,d)),probs in zip(comparisons,unadjusted):
            better,worse = (a,b) if d>0 else (b,a)
            current = log_odds(pos,probs,better,worse)
            original = log_odds(pos,prior,better,worse)
            # Replay is not new evidence. If the rest of the network has
            # already moved past this item's budget it must not drive a
            # further correction. Keep separate bounds for both directions.
            single = evidence_step(d)
            total = allowance(limits,pos,a,b,d) if len(self.limits)<len(self.labels) else single
            if total>single:
                self.pooled.append((len(self.limits),min(original,0.)+single))
            self.limits.append((pos,better,worse,current,min(total,evidence_step(1.)),
                                original+total if original<0 else math.inf))

    def controls(self,memory):
        """Keep the audit set out of review rehearsal and distillation."""
        if not self.neighbours:
            return memory
        held = {fingerprint(p,rules=False) for p,_,_ in self.neighbours}
        return [r for r in memory if fingerprint(r[0],rules=False) not in held]

    def _measure(self,after):
        n = len(self.labels)
        m = len(self.limits)
        votes = _votes(self.labels,after[:n])
        lost = int(((self.votes==1)&(votes!=1)).sum())
        corrected = int(((self.votes==-1)&(votes==1)).sum())
        stop = m+len(self.neighbours)
        risks = regressions(self.neighbours,self.before[m:stop],after[m:stop])
        shift = max((float(np.abs(a-b).sum())/2 for a,b in
                     zip(self.before,after,strict=True)),default=0.)
        excess = shift/MAX_SHIFT
        for (pos,good,bad,old,step,ceiling),new in zip(self.limits,self._base(self.rows[:m],after)):
            value = log_odds(pos,new,good,bad)
            # Preserve the total correction limit for an originally losing
            # option even after it overtakes the original favourite.
            allowance = min(step,max(0.,ceiling-old))
            if value>old:
                excess = max(excess,(value-old)/max(allowance,1e-5))
            else:
                excess = max(excess,(old-value)/evidence_step(1.))
        return lost,corrected,risks,excess

    @torch.no_grad()
    def finish(self,optimizer):
        changed = {p:p.detach().clone() for p,w in self.saved.items() if not torch.equal(p,w)}
        stats = Counter(neighbour_checked=len(self.neighbours),bounded_pairs=len(self.limits))
        if not changed:
            return dict(stats)
        scale = 1.
        try:
            while True:
                after = list(_read(self.model,self.rows))
                lost,corrected,risks,excess = self._measure(after)
                if scale==1.:
                    stats.update(neighbour_conflicts=sum(risks.values()),bounded_conflicts=int(excess>1.0001),
                                 verified_conflicts=lost)
                    stats.update({"neighbour_"+k:v for k,v in risks.items()})
                if not lost and not risks and excess<=1.0001:
                    stats.update(bounded_switched=corrected,bounded_reduced=int(scale<1.))
                    if self.pooled:
                        votes = _votes(self.labels,after[:len(self.labels)])
                        for i,single in self.pooled:
                            pos,good,bad,old,_,_ = self.limits[i]
                            new = log_odds(pos,after[i],good,bad)
                            stats["family_beyond_single"] += int(old<=single<new)
                            stats["family_switched"] += int(self.votes[i]==-1 and votes[i]==1)
                    return dict(stats)
                # Backtracking is only a proposal. Re-run all checks on
                # the actual network; a linear interpolation is not proof.
                scale *= min(.5,.95/excess if excess else .5)
                if scale<math.sqrt(np.finfo(np.float32).eps):
                    stats["bounded_rejected"] += 1
                    scale = 0.
                    return dict(stats)
                for p,target in changed.items():
                    p.copy_(torch.lerp(self.saved[p],target,scale))
        except BaseException:
            scale = 0.
            raise
        finally:
            if scale<1.:
                for p in changed:
                    if not scale:
                        p.copy_(self.saved[p])
                    optimizer.state.pop(p,None)
