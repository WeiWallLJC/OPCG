"""Compare matches at equivalent future turns. No hindsight in the acting policy."""
from __future__ import annotations

from dataclasses import dataclass, field
from math import comb

import numpy as np
from .resources import reader, vector


@dataclass
class Timeline:
    seat: int
    turn: int
    owner: int
    head: object
    catalog: dict
    # Keyed by relative turn and boundary. No private state survives this trace.
    marks: dict = field(default_factory=dict)
    opened: list = field(default_factory=list)

    def note(self, v, move):
        if (v["actor"]!=self.seat or v["turnOwner"]!=self.seat
                or v["phase"]!="main" or v.get("seat")!=self.seat):
            return
        t = v["turn"]
        if t!=self.turn and t not in self.opened:
            # Two actual future refreshes, even with extra turns. This is a
            # measurement horizon, never a cutoff on the eventual game outcome.
            if len(self.opened)>=2:
                return
            self.opened.append(t)
            self._mark(v, False)
        if move["kind"]=="end" and (t==self.turn or t in self.opened):
            self._mark(v, True)

    def _mark(self,v,passing):
        row = vector(v,self.catalog,passing=passing)
        self.marks[(v["turn"]-self.turn,passing)] = self.head.estimate(row)


def timeline(predict,point,catalog):
    v = point.view
    head = reader(predict,v["actor"])
    if head is None or not head.ready:
        return None
    return Timeline(v["actor"],v["turn"],v["turnOwner"],head,catalog)


def margin(a,b):
    """Positive favours A. No time bonus for simply staying alive longer."""
    if a is None or b is None:
        return 0.
    common = sorted(a.marks.keys() & b.marks.keys())
    if not common:
        return 0.
    shifts = np.mean([a.marks[k]-b.marks[k] for k in common],axis=0)
    # Use the more conservative of two disjoint fits. A disagreement about
    # direction is an abstention; the smaller magnitude limits the gradient.
    lo,hi = float(min(shifts)),float(max(shifts))
    if not (np.isfinite(lo) and np.isfinite(hi)):
        return 0.
    reliable = lo if lo>0 else hi if hi<0 else 0.
    return reliable/2  # Signed [-1,1] returns to probability difference.


def differences(traces):
    return [margin(a,b) for a,b in zip(traces[::2],traces[1::2],strict=True)]


def propose(values):
    """Require agreement on the screen. A zero is an abstention."""
    resolved = [x for x in values if x]
    if len(resolved)<2 or min(resolved)*max(resolved)<=0:
        return 0
    return 1 if min(resolved)>0 else -1


def verify(direction, fresh):
    """Directional sign test on fresh hidden deals only. Never a win label."""
    from .continuations import MIN_DECISIVE, MAX_TAIL
    votes = [float(x)*direction for x in fresh]
    good = sum(x>0 for x in votes)
    n = sum(x!=0 for x in votes)
    p = sum(comb(n,j) for j in range(good,n+1))/2**n
    # A single exceptionally favourable result cannot determine the magnitude.
    floor = (sum(votes)-max(votes))/(len(votes)-1) if len(votes)>1 else 0.
    ok = bool(direction and n>=MIN_DECISIVE and p<=MAX_TAIL and floor>0)
    return dict(confirmed=ok, votes=[good,n-good], abstained=len(votes)-n,
                tail=p, margin=float(direction*floor) if ok else 0.)


def recovery_pair(first, fresh, screen, extra, actor):
    if (not first or not fresh or len(first)!=len(screen) or len(fresh)!=len(extra)
            or any(t[0]!=1-actor for t in [*screen,*extra])):
        return None
    result = verify(propose(differences(first)),differences(fresh))
    result.update(worlds=len(fresh)//2,source="matched-resources")
    return result


def compare_live(rows):
    """Only rescue a fully defeated baseline. No unfinished trials.

    A challenger can occasionally win without meeting the independent
    terminal test. It must still pass the resource test on fresh *losses*,
    without credit for the wins. Never replace a line with a better record.
    """
    if (len(rows)<2 or any(not x.lost for x in rows[0])
            or any(not x.lost and not x.won for row in rows for x in row)):
        return None
    width = len(rows[0])
    from .continuations import MIN_DECISIVE
    split = min(width//2, max(2,width-2*MIN_DECISIVE))
    if split<2 or any(len(r)!=width for r in rows):
        return None
    choices = []
    for k,row in enumerate(rows[1:],1):
        scores = [margin(a.timeline,b.timeline) for a,b in zip(row,rows[0])]
        if propose(scores[:split])==1:
            choices.append((min(scores[:split]),k))
    if not choices:
        return None
    _,k = max(choices)
    wins = sum(x.won for x in rows[k])
    if any(sum(x.won for x in row)>wins for row in rows):
        return None
    fresh = [margin(a.timeline,b.timeline) if a.lost else 0.
             for a,b in zip(rows[k][split:],rows[0][split:])]
    result = verify(1,fresh)
    return dict(**result,candidate=k,worlds=width,winsExcluded=wins)


def opportunity_key(point):
    """One new comparison for a real payment, attack or search window.

    Repeated decisions in the same combat and successive bottom-deck slots
    must not consume another full batch. A different attacker can require a
    different decision even in the same turn.
    """
    v = point.view
    kinds = {m["kind"] for m in point.moves}
    if v.get("battle") and v["phase"] in ("block","counter"):
        b = v["battle"]
        return (v["turn"],v["phase"],b["attacker"],b["target"])
    if v["phase"]=="main" and "activate" in kinds:
        return v["turn"],"opening"
    if v["phase"]=="main" and {"attack","end"}<=kinds:
        return v["turn"],"combat"
    if kinds.intersection(("search","discard","discardCost","deploy","trigger","takeLife")):
        return v["turn"],v["phase"],v["revision"]
    return None


def combat_question(probes, skip, rng, *, missed_only=False):
    """Prioritise a missed zero-life attack. The direction still comes from games."""
    from .pressure import lethal_attacks, pressure_move
    from .selection import preferred
    questions = []
    for i,q in enumerate(probes):
        if i in skip or q.point.view["phase"]!="main":
            continue
        face = lethal_attacks(q.point)
        facts = getattr(getattr(q.point,"position",None),"facts",None)
        if not face and facts is None:
            continue
        kinds = [m["kind"] for m in q.point.moves]
        a = preferred(q.prior,getattr(q.point,"position",None))
        attacks = [j for j,k in enumerate(kinds)
                   if k=="attack" and (j in face or facts is not None and facts.actions[j,7])]
        if (face or attacks) and kinds[a]=="end":
            second = pressure_move(q.point,q.prior) if face else max(attacks,key=q.prior.__getitem__)
        elif a in attacks and "end" in kinds:
            second = kinds.index("end")
        else:
            continue
        # Keep the original favourite first even when it is the attack.
        # A different attack on a character does not answer this question.
        lethal = a in face or second in face
        missed = lethal and kinds[a]=="end"
        if missed_only and not missed:
            continue
        sources = {q.point.moves[j].get("source",j) for j in face} if lethal else set()
        questions.append(((missed,lethal,len(sources)>1),i,(a,second)))
    if not questions:
        return None
    priority = max(rank for rank,_,_ in questions)
    pool = [(i,pair) for rank,i,pair in questions if rank==priority]
    return pool[int(rng.integers(len(pool)))]


@dataclass
class PressureTest:
    """Counterfactual continuation for every attacking opening under test.

    Only the original attacker's current main phase is affected. Re-read
    legal attacks after every response. Never guide the defender, a cost,
    an effect, a target prompt or a future turn.
    """
    actor: int
    turn: int
    followed: bool = False
    changed: bool = False

    def choose(self, point, probs, selector):
        from .pressure import pressure_move
        from .selection import preferred
        v = point.view
        if v["actor"]==self.actor and v["turn"]==self.turn and v["phase"]=="main":
            attack = pressure_move(point,probs)
            if attack is not None:
                actual = selector.commit(v,point.moves,attack)
                self.followed |= actual==attack
                self.changed |= actual==attack and actual!=preferred(probs,point.position)
                return actual
        return selector.choose(v,point.moves,probs,point.position)

    def stats(self):
        return (self.followed,False,self.changed)


def life_question(probes, skip, losing_seat, rng):
    """Ask about exchanging life and cards in either direction, without a label.

    Ask at the first available counter prompt of a battle, before a payment
    could turn 'take the hit' into a partial counter followed by damage.
    """
    from .selection import preferred
    from .experience import arm_mass
    seen,choices = set(),[]
    for i,q in enumerate(probes):
        v = q.point.view
        if v["actor"]!=losing_seat or v["phase"]!="counter" or not v.get("battle"):
            continue
        b,me = v["battle"],v["me"]
        key = opportunity_key(q.point)
        if key in seen:
            continue
        seen.add(key)
        if (i in skip or not me["life"] or b["target"]!=me["leader"]["uid"]
                or b["attackPower"]<b["defensePower"]):
            continue
        moves = q.point.moves
        position = getattr(q.point,"position",None)
        original = preferred(q.prior,position)
        spend = ("counter","counterEvent")
        kind = moves[original]["kind"]
        rivals = [j for j,m in enumerate(moves)
                  if (kind=="resolve" and m["kind"] in spend)
                  or (kind in spend and m["kind"]=="resolve")]
        if rivals:
            choices.append((i,(original,max(rivals,key=lambda j:(arm_mass(position,q.prior,j),q.prior[j])))))
    return choices[int(rng.integers(len(choices)))] if choices else None


def review(rows,valid,*,terminal=0):
    """Summarize only aggregates across hypotheses; no hidden hand in the report."""
    if len(valid)!=len(rows):
        raise ValueError("跨回合分支数量不一致")
    counts = [sum(len(x.timeline.opened) for x in row) for row in rows]
    result = dict(futureMain=counts, selected=terminal, basis="terminal")
    if terminal or not valid[0] or any(not x.lost for x in rows[0]):
        return result
    result["basis"] = "no_evidence"
    eligible = [i for i,complete in enumerate(valid) if complete]
    checked = compare_live([rows[i] for i in eligible])
    if checked:
        checked["candidate"] = eligible[checked["candidate"]]
        result["comparison"] = checked
        if checked["confirmed"]:
            basis = "resource_support" if checked["winsExcluded"] else "resource_tiebreak"
            result.update(selected=checked["candidate"],basis=basis)
    return result


def subjects(point, indices, catalog):
    """Propose testing the card spent or found today on a later turn.

    Card identities come from hand and the player's own visible search.
    This is a proposal generator, not a recommendation or reward.
    """
    v = point.view
    me = v["me"]
    spent = {"counter","discard","discardCost","handBottom"}
    def subject(move):
        if move["kind"] in spent:
            slot = move.get("hand",-1)
            if 0<=slot<len(me.get("hand",())):
                return me["hand"][slot]
        if move["kind"]=="search":
            slot = move.get("amount",0)-1
            if 0<=slot<len(me.get("search",())):
                return me["search"][slot]
        return None
    cards = [subject(point.moves[i]) for i in indices]
    proposals = []
    for j,card in enumerate(cards):
        if not j or card==cards[0]:
            continue
        target = card if point.moves[indices[j]]["kind"]=="search" else cards[0]
        if target and catalog.get(target,{}).get("kind")=="character":
            proposals.append((j,target))
    return proposals


@dataclass
class AfterRefresh:
    """A conditional future plan. The future actor must still have a legal play."""
    seat: int
    turn: int
    card: str
    tried: bool = False
    used: bool = False
    route: object | None = None

    def choose(self,p,prob,catalog):
        from .turnpaths import Cursor,openings
        from .selection import preferred
        v=p.view
        if v["actor"]!=self.seat or v["turn"]<=self.turn:
            return None
        if self.route is not None:
            ans = self.route.choose(v,p.moves,prob)
            self.used = self.route.done and self.route.valid
            return ans
        if self.tried or v["phase"]!="main" or v["turnOwner"]!=self.seat:
            return None
        self.tried=True
        if self.card not in v["me"]["hand"]:
            return None
        for route in openings(p,preferred(prob,getattr(p,"position",None)),catalog,rescue=True):
            if route.card==self.card:
                self.route=Cursor(route,v)
                return route.move
        # Ordinary plays also go through the real hand slot, costs and locks.
        legal=[i for i,m in enumerate(p.moves) if m["kind"] in ("play","replace")
               and 0<=m.get("hand",-1)<len(v["me"]["hand"])
               and v["me"]["hand"][m["hand"]]==self.card]
        if legal:
            self.used=True
            return max(legal,key=prob.__getitem__)
        return None
