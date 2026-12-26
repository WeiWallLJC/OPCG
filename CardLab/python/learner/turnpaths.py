"""Player-side hypotheses for effects whose real choices occur after declaring them.

Only hypothesize deployments from a known hand. Engine actions authorize actual
payments and targets. Recheck the source, seat and card slots at every prompt.
"""
from __future__ import annotations

from collections import Counter
from dataclasses import dataclass, replace

from .ability_paths import continuations, fee, targets


@dataclass(frozen=True)
class Route:
    move: int
    source: int = -1
    card: str | None = None
    played: str | None = None
    follow: str | None = None
    payment: str | None = None


def preserves(hand, move, card, follow=None, payment=None):
    slots = move.get("targets") or [move.get("hand", -1)]
    if len(slots) != len(set(slots)) or not all(0 <= x < len(hand) for x in slots):
        return False
    if payment is not None and not any(hand[i] == payment for i in slots):
        return False
    need = [card] if follow is None else [card, follow]
    return Counter(cid for i,cid in enumerate(hand) if i not in slots) >= Counter(need)


def _units(me):
    return {u["uid"]:u["id"] for u in (me.get("leader"), *me.get("board", ()), me.get("stage"))
            if u is not None}


class Cursor:
    """Use the same conditional choices in hypothetical and real play."""

    def __init__(self, route, view):
        self.route = route
        self.actor = view["actor"]
        self.turn = view["turn"]
        self.done = route.card is None
        self.valid = True
        self.second = False
        self.payment = route.payment
        self.source = None if route.played is not None else route.source
        self.previous = _units(view["me"]) if route.played is not None else {}
        if route.follow is not None or route.payment is not None:
            needed = Counter(k for k in (route.played, route.card, route.follow, route.payment)
                             if k is not None)
            if not route.card or not Counter(view["me"]["hand"]) >= needed:
                self.cancel()

    def cancel(self):
        self.valid = False
        self.done = True

    def choose(self, view, moves, scores):
        if self.done:
            return None
        if (not moves or view["turn"] != self.turn or view["actor"] != self.actor
                or view.get("seat", self.actor) != self.actor or view["phase"] != "effect"):
            return self.cancel()
        # Activated sources already have a public uid. For cards being played
        # the engine assigns that uid only after the declaration.
        source = moves[0].get("source")
        if self.source is not None and source != self.source:
            return self.cancel()
        played = self.route.card if self.second else self.route.played
        if played is not None:
            current = next((p for p in view.get("pending", ()) if p["source"] == source), None)
            if (not current or current["id"] != played or current["seat"] != self.actor
                    or source in self.previous or _units(view["me"]).get(source, played) != played):
                return self.cancel()
            self.source = source
        kinds = {m["kind"] for m in moves}
        hand = view["me"]["hand"]
        card = self.route.follow if self.second else self.route.card
        follow = None if self.second else self.route.follow
        if kinds.intersection(("deploy", "deployPermanent")):
            legal = [i for i,m in enumerate(moves) if m["kind"] in ("deploy", "deployPermanent")
                     and m["source"] == source and 0 <= m.get("hand", -1) < len(hand)
                     and hand[m["hand"]] == card
                     and (follow is None or preserves(hand, m, follow))]
            if not legal or self.payment is not None:
                return self.cancel()
            if follow is None:
                self.done = True
            else:
                # Bind the newly deployed instance only when its own pending
                # effect appears. An older copy cannot act on its behalf.
                self.second = True
                self.source = None
                self.previous = _units(view["me"])
            return max(legal, key=scores.__getitem__)
        if kinds.intersection(("discardCost", "discard")):
            legal = [i for i,m in enumerate(moves) if m["kind"] in ("discardCost","discard")
                     and m["source"] == source and preserves(hand, m, card, follow, self.payment)]
            if not legal:
                return self.cancel()
            self.payment = None
            return max(legal, key=scores.__getitem__)
        if kinds == {"decline"}:
            return self.cancel()
        # Let the normal policy resolve intervening prompts, including draws.
        return None


def openings(point, baseline, catalog, *, rescue=False):
    """Explore distinct effects before this action spends their required DON."""
    v = point.view
    if v["phase"] != "main":
        return []
    original = point.moves[baseline]
    spend = fee(v, original, catalog)
    if original["kind"] == "attach":
        spend = max(1, spend)
    free = v["me"]["activeDon"]
    seen, groups = set(), []
    for j, move in enumerate(point.moves):
        if move["kind"] not in ("activate", "play", "replace"):
            continue
        cost = fee(v, move, catalog)
        if cost > free:
            continue
        if not rescue and original["kind"] != "end" and j != baseline and cost+spend <= free:
            continue
        slot = move.get("hand", -1)
        spent = v["me"]["hand"][slot] if slot >= 0 else None
        # An activation can discard a card at declaration. Its source is
        # still the existing unit, not the discarded card.
        played = None if move["kind"] == "activate" else spent
        source = move.get("source", -1)
        key = move["kind"], source, spent, move.get("target")
        if key in seen:
            continue
        seen.add(key)
        group = [Route(j, source, card, played) for card in targets(v,move,catalog)]
        if group:
            groups.append(group)
    # Cover multiple sources before spending the rest on the same ability.
    groups.sort(key=lambda g: point.moves[g[0].move]["kind"] != "activate")
    return [group[k] for k in range(max(map(len,groups), default=0)) for group in groups if k < len(group)]


def chain_options(point, options, catalog):
    """Extra routes only. The original alternatives can still use new draws."""
    if point.view["phase"] != "main":
        return []
    options = list(options)
    seen = set(options)
    doubles, singles = {}, {}
    for route in options:
        if not route.card or route.follow is not None or route.payment is not None:
            continue
        move = point.moves[route.move]
        for follow, payment in continuations(point.view, move, catalog, route.card):
            variant = replace(route, follow=follow, payment=payment)
            if variant in seen:
                continue
            seen.add(variant)
            groups = doubles if follow is not None else singles
            groups.setdefault((route,follow), []).append(variant)
    # Try different deployments before multiple prices for the same pair.
    return [group[i] for groups in (doubles, singles)
            for i in range(max(map(len,groups.values()), default=0))
            for group in groups.values() if i < len(group)]


def pair_bounds(row, base):
    """Return observed gains, observed losses and unresolved downside.

    A cutoff can still hurt the challenger if the original could win and
    the challenger could lose. Count that uncertainty once per deal, even
    when both sides stopped early. An established win for the challenger
    or loss for the original rules out this downside.
    """
    gained = lost = at_risk = 0
    for candidate, original in zip(row, base, strict=True):
        if candidate.won and original.lost:
            gained += 1
        elif candidate.lost and original.won:
            lost += 1
        elif not candidate.won and not original.lost:
            at_risk += 1
    return gained, lost, at_risk


def paired(row, base):
    """Report only observed reversals. Use pair_bounds for decisions."""
    return pair_bounds(row, base)[:2]


def compare(rows):
    """Require the two-half advantage to survive every possible completion."""
    def executed(row):
        return all(x.cursor is None or (x.cursor.valid and x.cursor.done) for x in row)

    base = rows[0]
    if not executed(base):
        return 0
    split = len(base)//2
    candidates = []
    for j, row in enumerate(rows[1:], 1):
        if not executed(row):
            continue
        gain1, loss1, risk1 = pair_bounds(row[:split], base[:split])
        gain2, loss2, risk2 = pair_bounds(row[split:], base[split:])
        gains = gain1 + gain2
        max_losses = loss1 + risk1 + loss2 + risk2
        if gain1 > loss1 + risk1 and gain2 > loss2 + risk2 and gains >= 2*max_losses:
            candidates.append((gains-max_losses, -max_losses, -j))
    return -max(candidates)[-1] if candidates else 0
