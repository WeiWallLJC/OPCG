"""Reachable battle results with ordinary, fixed-value character counters.

The simulator checks attack >= defense for a hit, after applying the boosts of
all counters paid. These facts describe the current battle only. They do not
choose whether to guard, predict damage replacement or value the remaining hand.
"""
from __future__ import annotations


# Ordinary counters move a card from hand to trash. Either zone can change an
# aura, the current base power, the value of the next card or its event cost.
_DYNAMIC = frozenset({
    "minHand", "maxHand", "ownPowerPerHand", "minTrash", "minTrashEvents",
    "trashNames", "trashPowerAt", "trashLeaderAt", "trashSelfBase", "baseAtTrash",
    "trashPerCost", "powerPerTrashGroup", "ownPowerPerTrashGroup",
})


def _fixed(view):
    me, cards = view["me"], view["cards"]
    for piece in (me["leader"], *me["board"], me.get("stage")):
        if piece and not piece.get("silenced"):
            mod = cards[piece["id"]].get("modifiers") or {}
            if not _DYNAMIC.isdisjoint(mod):
                return False
    for i, cid in enumerate(me["hand"]):
        card = cards[cid]
        for ability in card.get("abilities") or ():
            if ability["when"] == "counter":
                # An event absent from the current legal list can become
                # available after a discard. A fixed, unaffordable fee cannot.
                if ((card.get("modifiers") or {}).get("discount") is not None or
                        me["activeDon"] >= me["handCosts"][i] + ability.get("donCost", 0)):
                    return False
    return True


def _after_first(values, first, gap):
    """Sparse 0/1 subset DP. Stop extending an arm once its defense is enough."""
    if first > gap:
        return True, 1, first
    if sum(values) <= gap:
        return False, 1, first
    remaining = list(values)
    remaining.remove(first)
    reachable = {first: 1}
    best = (len(values), sum(values))
    for value in remaining:
        for subtotal, n in list(reachable.items()):
            total = subtotal + value
            if total > gap:
                best = min(best, (n+1, total))
            elif n+1 < best[0] and n+1 < reachable.get(total, best[0]):
                reachable[total] = n+1
        if len(reachable) > 4096:  # Unusual custom decks must not stall inference.
            return None
    return True, *best


def options(view) -> list[tuple[bool, int, int]] | None:
    """For each legal first choice give (can guard, cards spent, counter spent).

    If a guard can be completed, report the minimum total card count, then the
    minimum total counter value for that count. Otherwise report the investment
    in the chosen first action alone. Return None outside supported windows.
    """
    if view.get("phase") != "counter":
        return None
    try:
        me, moves, battle = view["me"], view["actions"], view["battle"]
        gap = battle["attackPower"] - battle["defensePower"]
        # The AI may have removed the fatal settlement. Continue to compute
        # the whole payment on the remaining hand instead of losing the facts.
        filtered = (not any(m["kind"]=="resolve" for m in moves) and
                    any(f.get("terminalOutcome")==-1 and f.get("terminalReason")=="damage"
                        for f in (view.get("choiceFacts") or {}).values()))
        if (len(moves) < (1 if filtered else 2) or len(moves) > 129 or
                any(m["kind"] not in ("resolve", "counter") for m in moves) or
                sum(m["kind"] == "resolve" for m in moves) != (0 if filtered else 1)):
            return None
        slots = {}
        for m in moves:
            if m["kind"] == "resolve":
                continue
            slot, amount = m["hand"], m["amount"]
            if (type(slot) is not int or slot < 0 or slot in slots or
                    type(amount) is not int or amount <= 0 or m["target"] != battle["target"] or
                    me["handCounters"][slot] != amount):
                return None
            card = view["cards"][me["hand"][slot]]
            if card["kind"] != "character" or card.get("counter", 0) != amount:
                return None
            slots[slot] = amount
        if (slots != {i: n for i, n in enumerate(me["handCounters"]) if n > 0}
                or not _fixed(view)):
            return None
    except (KeyError, IndexError, TypeError):
        # Compact observations without an attached catalog cannot prove that
        # a hidden cost reduction or a continuous effect is absent.
        return None
    values = list(slots.values())
    by_value = {v: _after_first(values, v, gap) for v in set(values)}
    if None in by_value.values():
        return None
    return [(gap < 0, 0, 0) if m["kind"] == "resolve" else by_value[m["amount"]] for m in moves]


class Payment:
    """One complete ordinary counter line, conditional on the same battle.

    The planner compares it to taking damage. Recompute legal slots on each
    step, let the policy choose between equivalent payments, and abandon the
    line if the original arithmetic is no longer valid.
    """
    done = False
    valid = True

    @staticmethod
    def start(point, first, catalog, preserve=None):
        v = point.view
        m = point.moves[first]
        if m["kind"]!="counter" or v.get("phase")!="counter":
            return None
        facts = options(dict(v,actions=point.moves,cards=catalog))
        if not facts:
            return None
        possible,n,amount = facts[first]
        if not possible or n<2:
            return None
        return Payment(v,m,n,amount,catalog,preserve)

    def __init__(self,v,m,n,amount,catalog,preserve):
        self.seat,self.turn = v["actor"],v["turn"]
        self.battle = dict(v["battle"])
        self.catalog,self.preserve = catalog,preserve
        self.left = (n-1,amount-m["amount"])
        self.battle["defensePower"] += m["amount"]

    def cancel(self):
        self.done,self.valid = True,False

    def choose(self,v,moves,scores):
        if self.done:
            return None
        if (v["actor"]!=self.seat or v["turn"]!=self.turn or
                v["phase"]!="counter" or v.get("battle")!=self.battle):
            return self.cancel()
        if self.left==(0,0):
            self.done=True
            return next((i for i,m in enumerate(moves) if m["kind"]=="resolve"),None)
        facts = options(dict(v,actions=moves,cards=self.catalog))
        if not facts:
            return self.cancel()
        choices = [i for i,fact in enumerate(facts) if fact==(True,*self.left)]
        if not choices:
            return self.cancel()
        hand = v["me"]["hand"]
        i = max(choices,key=lambda k:(hand[moves[k]["hand"]]!=self.preserve,scores[k]))
        amount = moves[i]["amount"]
        self.battle["defensePower"] += amount
        self.left = (self.left[0]-1,self.left[1]-amount)
        return i
