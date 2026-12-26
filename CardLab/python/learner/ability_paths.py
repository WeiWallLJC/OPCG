"""Visible, pre-resolution facts for main actions. Never substitute for engine legality.

Only the actor's current hand is considered. Draws, replacements, changing costs,
unrevealed cards and intervening triggers can change the eventual choices.
"""
from __future__ import annotations


def steps(view, move, catalog):
    """Plan of this particular main activation or played card, in printed order."""
    me, kind = view["me"], move["kind"]
    if kind == "activate":
        units = (me.get("leader"), *me.get("board", ()), me.get("stage"))
        unit = next((u for u in units if u and u.get("uid") == move.get("source")), None)
        card = catalog.get(unit["id"], {}) if unit else {}
        when = "main"
    elif kind in ("play", "replace"):
        slot = move.get("hand", -1)
        hand = me.get("hand", ())
        card = catalog.get(hand[slot], {}) if 0 <= slot < len(hand) else {}
        when = "main" if card.get("kind") == "event" else "played"
    else:
        return []
    ability = next((a for a in card.get("abilities", ()) if a.get("when") == when), {})
    return (ability.get("plan") or {}).get("steps") or []


def fee(view, move, catalog):
    """Direct active DON cost plus the first deferred payment if proceeding."""
    path = steps(view, move, catalog)
    head = path[0] if path else {}
    payment = head.get("count", 1) if head.get("op") == "payDon" else head.get("pay", 0)
    return move.get("cost", 0) + payment


def _matches(card, where, cost):
    if not where:
        return True
    names = {card.get("name"), *card.get("aliases", ())} - {None}
    traits = set(card.get("traits", ()))
    if where.get("excludedName") in names:
        return False
    if where.get("orName") in names or (where.get("orStage") and card["kind"] == "stage"):
        return True
    if (where.get("kind", card["kind"]) != card["kind"]
            or where.get("color") and where["color"] not in card.get("colors", ())
            or not set(where.get("allTraits", ())) <= traits
            or not where.get("minCost", 0) <= cost <= where.get("maxCost", 100)
            or not where.get("minOriginalCost", 0) <= card["cost"] <= where.get("maxOriginalCost", 100)):
        return False
    power = card.get("power", 0)
    if (not where.get("minPower", 0) <= power <= where.get("maxPower", 100000)
            or power > where.get("maxOriginalPower", 100000)
            or not where.get("minBasePower", 0) <= power <= where.get("maxBasePower", 100000)):
        return False
    if any(where.get(k) for k in ("names", "anyTraits", "orAttribute", "orTrigger")):
        return bool(names.intersection(where.get("names", ())) or traits.intersection(where.get("anyTraits", ()))
                    or where.get("orAttribute") and where["orAttribute"] == card.get("attribute")
                    or where.get("orTrigger") and any(a["when"] == "trigger" for a in card.get("abilities", ())))
    return True


def targets(view, move, catalog):
    """Distinct known hand IDs consistent with deployment and prior discard costs.

    Repeated copies have separate slots. Spending a card or discarding the only
    matching copy cannot also count as deploying that card.
    """
    me = view["me"]
    hand = [(i, key, catalog[key]) for i, key in enumerate(me.get("hand", ()))
            if i != move.get("hand", -1) and key in catalog]
    costs = me.get("handCosts", ())
    payments, found = [], []
    for step in steps(view, move, catalog):
        op = step.get("op")
        if op == "discardCost":
            payments.append((step.get("count", 1), step.get("where")))
        if op not in ("deploy", "deployPermanent"):
            continue
        for i, key, card in hand:
            if key in found:
                continue
            if card["kind"] == "character":
                floor = me.get("blockPlayFromCost")
                if (me.get("handDeployLocked") or (floor is not None and card["cost"] >= floor)
                        or (card.get("modifiers") or {}).get("paidHandPlayOnly")):
                    continue
            elif card["kind"] != "stage" or op != "deployPermanent":
                continue
            cost = costs[i] if i < len(costs) and not me.get("nextPlayDiscount") else card["cost"]
            if not _matches(card, step.get("where"), cost):
                continue
            if any(sum(j != i and _matches(c, rule, c["cost"]) for j, _, c in hand) < n
                   for n, rule in payments):
                continue
            found.append(key)
    return found


def continuations(view, move, catalog, first):
    """Known deployments and optional first discard, by card ID, not slot.

    The real effect still has to offer the action. Never hypothesize the
    identity of a draw, or spend a copy already reserved for a deployment.
    """
    me = view["me"]
    spent = move.get("hand", -1)
    hand = [key for i, key in enumerate(me["hand"]) if i != spent]
    if first not in hand or first not in catalog:
        return
    root = hand.index(first)
    # Price the follow-up as the deployed card's On Play, with the original
    # played slot already removed. Keep visible cost adjustments aligned.
    costs = [c for i, c in enumerate(me.get("handCosts", ())) if i != spent]
    reduced = dict(me, hand=hand, handCosts=costs, handCount=len(hand))
    next_move = dict(kind="play", hand=root)
    follows = targets(dict(view, me=reduced), next_move, catalog)
    payment = None
    path = steps(view, move, catalog)
    for index, step in enumerate(path):
        if step.get("op") in ("deploy", "deployPermanent"):
            # The initiating sequence completes before the newly deployed
            # character's queued On Play. An unconditional lock in the
            # meantime rules out a second character, but not a stage.
            if any(s.get("op") == "lockHandDeploy" and
                   s.keys() <= {"op","count","aim","all"} for s in path[index+1:]):
                follows = [key for key in follows if catalog[key]["kind"] != "character"]
            break
        if step.get("op") in ("discardCost", "discard") and payment is None:
            payment = step
    for follow in (*follows, None):
        remaining = hand.copy()
        remaining.pop(root)
        if follow is not None:
            remaining.remove(follow)
        if payment is None:
            if follow is not None:
                yield follow, None
            continue
        eligible = [key for key in remaining if key in catalog and
                    _matches(catalog[key], payment.get("where"), catalog[key]["cost"])]
        if len(eligible) < payment.get("count", 1):
            continue
        if follow is not None:
            # Test preserving the two deployments while leaving payment
            # choice to the policy, as well as explicit payment variants.
            yield follow, None
        for key in dict.fromkeys(eligible):
            yield follow, key
