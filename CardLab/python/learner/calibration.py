"""Local policy calibration from replicated, opposing self-play results.

The old policy is a predictor, not evidence about the outcome of a new
experiment. Fit a radial basis readout on its visible state and action
embeddings. The readout has no table of game IDs, move indices or labels.
Its two outputs transfer mass within a comparison, never award probability
to a move because one of its competitors disappeared.
"""
from __future__ import annotations

from collections import Counter
import math

import numpy as np
import torch
from torch import nn
import torch.nn.functional as F

from .features import _tag


_ROLE = slice(5,36)  # current / printed stats, colours, timings and keywords
_INVENTORY = (6,45,46,47,48,52)  # legal count, held counters, playable count
_VISIBLE = tuple(_tag("zone",z) for z in (
    "stage","shownHand","knownTop","publicTop","knownBottom","life","inspected",
    "search","deckSearch","viewed","atEnd","trash"))


def _held(p):
    return p[0][p[0][:,0]==_tag("zone","hand"),1]


def _overlap(hand,reference):
    """Fraction of cards retained, counting copies without slot numbers."""
    size = max(len(hand),len(reference))
    return sum((Counter(hand)&Counter(reference)).values())/size if size else 1.


def _vectors(net, inputs, positions, *, transfer=False):
    from .rule_features import FACT_DIM
    si,sf,ai,af = inputs[:4]
    # Actor-relative context and permutation-invariant pools of visible cards.
    # Do not use a card's physical slot as a predictor.
    def embed(ids):
        return F.normalize(net.tokens(ids),dim=-1)

    context = si[:,:,0] == _tag("zone","context")
    hand = si[:,:,0] == _tag("zone","hand")
    field = (si[:,:,0] == _tag("zone","board")) | (si[:,:,0] == _tag("zone","leader"))
    cards = embed(si[:,:,1])
    phase = embed(si[:,0,2])
    state = [phase]
    inventory = []
    if transfer:
        # The same count of revealed cards is not enough. A revealed
        # counter, a different stage or a known draw can change the choice.
        # Only use the actor's own observation, separated by zone and seat.
        visible = torch.stack([si[:,:,0]==z for z in _VISIBLE],1).to(sf.dtype)
        visible = visible*(sf[:,:,3]*4).unsqueeze(1)
        # Keep ordered information about the top draw and first life.
        first = (si[:,:,0]==_tag("zone","knownTop")) & (sf[:,:,2]==.1)
        life = (si[:,:,0]==_tag("zone","life")) & (sf[:,:,2]==.2)
        visible = torch.cat([visible,torch.stack([first,life],1).to(sf.dtype)],1)
    for seat in (sf[:,:,0]>0,sf[:,:,0]<0):
        ctx = (context & seat).to(sf.dtype).unsqueeze(1)
        status = torch.bmm(ctx,sf).squeeze(1)
        if transfer:
            state.append(torch.bmm(visible*seat.unsqueeze(1),cards).flatten(1))
            inventory.append(status[:,_INVENTORY])
            status[:,_INVENTORY] = 0.
            # Keep the combat margin and whether ordinary counters can
            # cross the tie. Counter totals outside combat are contextual.
            state.append((status[:,49:50]>0).to(sf.dtype))
        # Preserve the last-life boundary even if only one card separates
        # the two states. Use the same public facts used by the rule reader.
        state.extend([torch.bmm(ctx,cards).squeeze(1),status,(status[:,7:8]==0).to(sf.dtype)])
        mask = (field & seat).to(sf.dtype).unsqueeze(1)
        # Include the identity of a unit together with its current power,
        # readiness and ability status, not just total board size.
        info = torch.cat([cards,*(cards*sf[:,:,j:j+1] for j in (5,36,38,40,43))],dim=2)
        state.append(torch.bmm(mask,info).squeeze(1))
    holding = hand.to(sf.dtype).unsqueeze(1)
    if transfer:
        # Compare distributions, not unnormalised sums of card identities.
        # Hand size and available counter remain explicit in the context.
        holding = holding/holding.sum(2,keepdim=True).clamp_min(1.)
        # The card's visible stats express its role even when its ID changes.
        roles = F.normalize(sf[:,:,_ROLE],dim=-1)
        state.extend(inventory)
        state.append(torch.bmm(holding,roles).squeeze(1))
    state.append(torch.bmm(holding,cards).squeeze(1))
    rules = np.concatenate([p.rules.facts if getattr(p,"rules",None) is not None
                            else np.zeros((len(p[2]),FACT_DIM),np.float32) for p in positions])
    actions = torch.cat([embed(ai).flatten(1),af[:,:4],af[:,5:],
                         torch.as_tensor(rules,device=af.device,dtype=af.dtype)],dim=1)
    if transfer:
        actions = torch.cat([actions,_consequences(positions,sf,roles,inputs[5])],dim=1)
    return torch.cat(state,dim=1),actions


def _consequences(positions,sf,roles,owner):
    """Keep action-specific outcomes distinct from incidental hand changes."""
    from .consequences import WIDTH
    from .rule_features import FIELDS
    pay = FIELDS.index("payDon")
    rows = np.zeros((len(owner),2+4+WIDTH+2),np.float32)
    links = []
    start = 0
    for seat,p in enumerate(positions):
        end = start+len(p[2])
        effects = getattr(p,"facts",None)
        if effects is not None:
            rows[start:end,0] = 1
            rows[start:end,1] = effects.groups
            rows[start:end,2:6] = effects.resources
            rows[start:end,6:-2] = effects.actions
        rules = getattr(p,"rules",None)
        eligible = {}
        for i,j,k in getattr(rules,"links",()):
            links.append((start+int(i),seat,int(j),int(k)))
            eligible.setdefault((int(i),int(k)),[]).append(int(j))
        # A normalized pool loses information about duplicate targets.
        # Measure the fraction of ordered pairs in which a second copy
        # remains available. For hand deploys count only copies within the
        # remaining DON budget. This is affordability, not proof of legality.
        for (i,k),slots in eligible.items():
            n = len(slots)
            if n>1:
                budget = p[3][i,45]
                if rules.facts[i,pay+len(FIELDS)]:
                    budget = p[1][0,14]-rules.facts[i,pay]
                counts = Counter(p[0][j,1] for j in slots)
                spare = sum(counts[p[0][j,1]]-1 for j in slots
                            if k or p[1][j,6]<=budget+1e-6)
                rows[start+i,-2+k] = spare/(n*(n-1))
        start = end
    # For a possible follow-up compare its eligible pool, separately for
    # held cards and board targets. Losing the last target is discontinuous.
    pools = sf.new_zeros((len(owner)*2,roles.shape[-1]+1))
    if links:
        move,seat,index,zone = torch.tensor(links,device=sf.device).T
        values = roles[seat,index]
        pools.index_add_(0,2*move+zone,torch.cat([torch.ones_like(values[:,:1]),values],1))
        pools = pools/pools[:,:1].clamp_min(1.)
    return torch.cat([torch.as_tensor(rows,device=sf.device),pools.reshape(len(owner),-1)],1)


def _basis(x, centers):
    # Compact support in normalized feature space. Orthogonal unit
    # embeddings are already outside the support of one another.
    distance = torch.cdist(x,centers,compute_mode="donot_use_mm_for_euclid_dist")
    return (1.-distance.square()).clamp_min_(0.).square()


class Calibration(nn.Module):
    """A frozen readout refit separately from the policy/value optimizer."""
    def __init__(self,states,actions,weights):
        super().__init__()
        self.register_buffer("states",states)
        self.register_buffer("actions",actions)
        self.register_buffer("weights",weights)

    @classmethod
    def empty_like(cls,state,device):
        if "calibration.targets" in state:
            return ComparativeCalibration(*(torch.empty_like(state["calibration."+name],device=device)
                                            for name in ("states","actions","targets","hands")))
        return cls(*(torch.empty_like(state["calibration."+name],device=device)
                     for name in ("states","actions","weights")))

    @torch.no_grad()
    def forward(self,net,inputs,positions,logits=None):
        state,action = _vectors(net,inputs,positions)
        owner = inputs[5]
        gate = _basis(state,self.states)
        live = (gate>0).any(0)
        if not live.any():
            return None
        centers = self.actions[live]
        weights = self.weights[live]
        match = _basis(action,centers.flatten(0,1)).reshape(len(owner),-1,2)
        # Require both alternatives to still be represented in the legal set.
        peaks = match.new_zeros((len(state),len(centers),2))
        peaks.scatter_reduce_(0,owner[:,None,None].expand_as(match),match,"amax")
        gate = gate[:,live]*peaks.amin(2)
        gate = gate/gate.sum(1,keepdim=True).clamp_min(1.)
        return ((match*weights).sum(2)*gate.index_select(0,owner)).sum(1)


def _similarity(x,centers):
    # Smoothstep on squared distance. Interpolation has zero slope at both
    # ends, compact support, and no nearest-example fallback outside it.
    t = _basis(x,centers).sqrt()
    return t.square()*(3.-2.*t)


class ComparativeCalibration(nn.Module):
    """Estimate the conditional preference, independent of yesterday's logits."""
    def __init__(self,states,actions,targets,hands):
        super().__init__()
        self.register_buffer("states",states)
        self.register_buffer("actions",actions)
        self.register_buffer("targets",targets)
        self.register_buffer("hands",hands)

    @torch.no_grad()
    def forward(self,net,inputs,positions,logits):
        from .experience import arm_index
        from .revision import sides
        state,action = _vectors(net,inputs,positions,transfer=True)
        # Separate the actual comparison (public situation, rules, both
        # offers and their follow-ups) from the rest of the hand. A change
        # in inventory discounts the measured advantage towards a tie.
        # Interpolating it towards the original mistaken logits instead
        # made even an irrelevant draw restore an arbitrarily bad prior.
        width = 2*len(_INVENTORY)+(_ROLE.stop-_ROLE.start)+net.tokens.embedding_dim
        gate = _similarity(state[:,:-width],self.states[:,:-width])
        confidence = _similarity(state[:,-width:],self.states[:,-width:])
        gate = gate.masked_fill(confidence<=0,0.)
        owner,columns = inputs[5:7]
        delta = action.new_zeros(len(action))
        used = False
        for row in (gate>0).any(1).nonzero().flatten().tolist():
            p = positions[row]
            live = (gate[row]>0).nonzero().flatten()
            offset = (owner==row).nonzero().flatten()
            scores = logits[row,columns[offset]]
            x = action[offset]
            matches = _similarity(x,self.actions[live].flatten(0,1)).view(len(x),-1,2)
            peaks,indices = matches.max(0)
            support = gate[row,live]*peaks.amin(1)
            # Several observations may describe the same comparison. Pool
            # their estimates rather than applying multiple corrections.
            votes = {}
            hand = _held(p)
            for j in (support>0).nonzero().flatten().tolist():
                a,b = (arm_index(p,k) for k in indices[j].tolist())
                if a==b:
                    continue
                left,right = sides(p,a,b)
                if any(arm_index(p,i)!=rep for group,rep in ((left,a),(right,b)) for i in group):
                    continue
                # Do not pick a physical copy or break an ambiguous tie.
                if any(set((matches[:,j,k]==peaks[j,k]).nonzero().flatten().tolist())-set(group)
                       for k,group in enumerate((left,right))):
                    continue
                key = (tuple(left),tuple(right))
                held = self.hands[live[j]]
                coverage = _overlap(hand,held[held>=0].tolist())
                if not coverage:
                    continue
                certainty = confidence[row,live[j]].clamp_max(coverage)
                target = .5+(self.targets[live[j]]-.5)*certainty
                if target[0]==target[1]:
                    continue
                if key[0]>key[1]:
                    key = key[::-1]
                    target = target.flip(0)
                votes.setdefault(key,[]).append((support[j],target,certainty))
            # If two comparisons share an arm, do not overrule one of them
            # based on processing order. Unrelated pairs can act separately.
            contested = Counter(arm for key in votes for group in key for arm in group)
            for groups,evidence in votes.items():
                if any(contested[i]>1 for group in groups for i in group):
                    continue
                weights,targets,certainty = map(torch.stack,zip(*evidence))
                if (targets.argmax(1)!=targets[0].argmax()).any():
                    continue
                target = (targets*weights[:,None]).sum(0)/weights.sum()
                mass = torch.stack([scores[list(g)].logsumexp(0) for g in groups])
                current = mass.log_softmax(0)
                winner = target.argmax()
                if current[winner]>=target[winner].log():
                    continue
                # The same decision can have a different base score or
                # number of equivalent copies today. Preserve the mass of
                # this pair and the probabilities of all untested actions.
                # A nearly unrelated inventory cannot drag a strong prior
                # all the way to a tie. Bound the conditional mass moved
                # by the available support, including partial hand overlap.
                shift = target[winner]-current[winner].exp()
                strength = torch.minimum(weights.max(),certainty.max()/shift.clamp_min(
                    torch.finfo(shift.dtype).eps)).clamp(0.,1.)
                mixed = torch.logaddexp(current+torch.log1p(-strength),target.log()+strength.log())
                for group,adjustment in zip(groups,mixed-current,strict=True):
                    delta[offset[list(group)]] = adjustment
                used = True
        return delta if used else None


@torch.no_grad()
def _fit(model,items,limits,*,transfer=True):
    """Solve the two-output regression at each training center in closed form.

    Split the pair's existing probability mass according to the measured
    advantage. A timing tie-break thus gives only a small preference. Never
    add another vote because the same record was reviewed again.
    """
    from .model import _batch, scores
    from .revision import sides, allowance, evidence_step
    states,actions,weights,hands = [],[],[],[]
    for start in range(0,len(items),32):
        part = items[start:start+32]
        positions = [row[0] for row,_ in part]
        inputs,lens = _batch(positions,model.query.device)
        logits,_ = scores(model,inputs,positions,lens)
        vectors,moves = _vectors(model,inputs,positions,transfer=transfer)
        for i,((p,_,_),(a,b,d)) in enumerate(part):
            good,bad = (a,b) if d>0 else (b,a)
            left,right = sides(p,good,bad)
            # One center must represent a single choice, including physical
            # copies. Composite payments remain with ordinary guarded review.
            centers = moves[inputs[5]==i]
            if any(not torch.allclose(centers[g],centers[g[0]].expand(len(g),-1))
                   for g in (left,right)):
                continue
            x = centers[[good,bad]]
            gram = _basis(x,x)
            if gram[0,1] >= 1.-math.sqrt(torch.finfo(x.dtype).eps):
                continue
            mass = torch.stack([logits[i,g].logsumexp(0) for g in (left,right)])
            margin = min(allowance(limits,p,a,b,d),evidence_step(1.))
            if mass[0]>=mass[1]:
                continue
            target = mass.new_tensor([margin,0.]).log_softmax(0)
            # The legacy fit is retained for checkpoint compatibility and
            # as a frozen control in the unseen-position experiment.
            coef = target.exp() if transfer else torch.linalg.solve(gram,target-mass.log_softmax(0))
            if torch.isfinite(coef).all():
                states.append(vectors[i])
                actions.append(x)
                weights.append(coef)
                if transfer:
                    hands.append(torch.as_tensor(_held(p),device=x.device,dtype=torch.int32))
    if states:
        params = tuple(map(torch.stack,(states,actions,weights)))
        if transfer:
            return ComparativeCalibration(*params,nn.utils.rnn.pad_sequence(
                hands,batch_first=True,padding_value=-1))
        return Calibration(*params)


@torch.no_grad()
def calibrate(model,bank,ledger,inspection,limits=None,*,transfer=True):
    """Fit from the bare scorer and audit the combined network before commit."""
    from .coach import _read
    from .experience import arm_index, choice_index
    from .neighborhood import regressions
    from .revision import log_odds, allowance, evidence_step
    from .step_guard import _votes, MAX_SHIFT
    items = list(bank)
    certified = set(ledger.replicated(items))
    previous = model.calibration
    if not certified and previous is None:
        return {}
    n = len(items)
    rows = inspection.rows
    before = list(_read(model,rows))
    prior = _votes(items,before[:n])
    stats = Counter()
    accepted = False
    try:
        model.calibration = None
        base = list(_read(model,rows[:n])) if previous is not None else before[:n]
        votes = _votes(items,base)
        selected = []
        for i in sorted(certified):
            (p,old,_),(a,b,d) = items[i]
            if votes[i]==-1 and choice_index(p,old)==arm_index(p,b if d>0 else a):
                selected.append(i)
        if not selected and previous is None:
            return {}
        model.calibration = _fit(model,[items[i] for i in selected],limits,transfer=transfer)
        stats["calibration_attempted"] = len(selected)
        after = list(_read(model,rows))
        now = _votes(items,after[:n])
        # Only the two independently verified arms may cross the ordinary
        # movement cap. All untested alternatives retain the existing bound.
        exceptions = set(selected)
        # A new comparison may supersede an old correction. Returning to
        # the underlying scorer for a newly vindicated choice is permitted
        # even when undoing the stale adjustment exceeds the ordinary cap.
        undo = {i for i in range(n) if prior[i]==-1 and votes[i]==1 and now[i]==1
                and np.allclose(after[i],base[i],atol=1e-6)}
        stats["calibration_retired"] = len(undo)
        for i,(old,new) in enumerate(zip(before,after,strict=True)):
            change = np.abs(new-old)
            if i in exceptions or i in undo:
                (p,_,_),(a,b,d) = items[i]
                good,bad = (a,b) if d>0 else (b,a)
                margin = min(allowance(limits,p,a,b,d),evidence_step(1.))
                gap = log_odds(p,new,good,bad)
                if i not in undo and (gap>margin+1e-4 or (gap<0 and gap+1e-4<log_odds(p,old,good,bad))):
                    stats["calibration_excess"] += 1
                for j in range(len(change)):
                    if arm_index(p,j) in (arm_index(p,a),arm_index(p,b)):
                        change[j] = 0.
            if change.sum()/2 > MAX_SHIFT:
                stats["calibration_excess"] += 1
        m = len(inspection.limits)
        end = m+len(inspection.neighbours)
        risks = regressions(inspection.neighbours,before[m:end],after[m:end])
        stats["calibration_risk"] = sum(risks.values())
        stats["calibration_lost"] = int(((prior==1)&(now!=1)).sum())
        if stats["calibration_lost"] or stats["calibration_excess"] or risks:
            stats["calibration_rejected"] += 1
        else:
            stats["calibration_switched"] = int(((prior==-1)&(now==1)).sum())
            stats["calibration_centers"] = (len(model.calibration.states)
                                            if model.calibration is not None else 0)
            accepted = True
        return dict(stats)
    finally:
        if not accepted:
            model.calibration = previous
