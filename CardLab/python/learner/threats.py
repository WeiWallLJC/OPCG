"""Attack proposals and an independent defensive reply for sampled turn tests.

Only use the current seat's legal decisions. Rebuild proposals after each
attachment, hit, trigger or block. The referee alone records a win.
"""
from __future__ import annotations

from .selection import preferred


def _valid(view):
    return (view.get("audience") != "judge"
            and view.get("seat", view.get("actor")) == view.get("actor"))


def _lost(view, move):
    fact = (view.get("choiceFacts") or {}).get(move.get("key"), {})
    return fact.get("terminalOutcome", fact.get("forcedOutcome")) == -1


def threat_moves(point, probs):
    """First actions of feasible attack sequences against zero or one Life.

    Counting distinct attackers and their shared DON only gives an upper
    bound. Do not subtract a blocker as a certain stop: blocking is optional,
    some attackers forbid it and a battle may change the board.
    """
    v = point.view
    other = v.get("other", {})
    life = other.get("life")
    if v.get("phase") != "main" or life not in (0,1) or not _valid(v):
        return []
    face = other.get("leader", {})
    if "uid" not in face or "power" not in face:
        return []
    me = v.get("me", {})
    active = me.get("activeDon",0)
    moves = point.moves
    attacks, attach = {}, {}
    for i,m in enumerate(moves):
        if m["kind"] == "attack" and m.get("target") == face["uid"] and "amount" in m:
            # Legacy zero-life observations can omit source IDs. Never infer
            # a second attacker or an attachment from those observations.
            uid = m.get("source")
            if uid is None:
                if life:
                    continue
                uid = ("legacy",i)
            if (uid not in attacks or probs[i]>probs[attacks[uid]]) and not _lost(v,m):
                attacks[uid] = i
        elif active and m["kind"] == "attach":
            uid = m.get("target",m.get("source"))
            if (uid not in attach or probs[i]>probs[attach[uid]]) and not _lost(v,m):
                attach[uid] = i
    if len(attacks) <= life:
        return []
    costs = {}
    for uid,i in attacks.items():
        need = max(0,(face["power"]-moves[i]["amount"]+999)//1000)
        if not need or (uid in attach and need<=active):
            costs[uid] = need
    if len(costs) <= life:
        return []
    if life:
        # One Life still needs two separate hits, even with double attack.
        cheap = sorted(costs,key=costs.get)
        first,second = cheap[:2]
        if costs[first]+costs[second]>active:
            return []
        costs = {u:n for u,n in costs.items()
                 if n+costs[second if u==first else first] <= active}

    blocks = not other.get("blockersLocked") and any(
        not (u.get("rested") or u.get("noBlock") or u.get("noRest"))
        and "blocker" in (u.get("keywords") or ()) for u in other.get("board",()))
    bypass = {u["uid"] for u in (me.get("leader",{}),*me.get("board",()))
              if u.get("unblockable")} if blocks else set()

    def rank(uid):
        i = attacks[uid]
        return uid in bypass, moves[i]["amount"], float(probs[i])

    direct = sorted((u for u,n in costs.items() if not n),key=rank,reverse=True)
    choices = [attacks[u] for u in direct]
    # Test one attachment route at a time. An open attacker can use spare
    # DON to beat a counter; never spend the last DON needed for a second hit.
    short = [u for u,n in costs.items() if n]
    if short:
        u = max(short,key=rank)
        choices.insert(0 if len(direct)<=life or (u in bypass and not bypass.intersection(direct))
                       else len(choices),attach[u])
    elif not life and active and other.get("handCount",0) and direct[0] in attach:
        choices.insert(0,attach[direct[0]])
    return choices


def threat_move(point, probs):
    choices = threat_moves(point,probs)
    return choices[0] if choices else None


def include_threat(point,prior,order,width):
    """Preserve the control, width and remaining order for later expansion."""
    candidate = threat_move(point,prior)
    if width>1 and candidate is not None and candidate in order[width:]:
        j = order.index(candidate)
        order[width-1],order[j] = order[j],order[width-1]
    return order[:width]


def defense_move(point, probs, catalog):
    """Additional defensive test, never a prescription for the actual player."""
    v = point.view
    battle = v.get("battle")
    if not battle or not _valid(v):
        return None
    me = v["me"]
    if (battle["target"]!=me["leader"]["uid"]
            or battle["attackPower"]<battle["defensePower"]):
        return None
    moves = point.moves
    facts = getattr(getattr(point,"position",None),"facts",None)
    category = getattr(facts,"category",None)
    if v["phase"]=="block":
        other = v["other"]
        for piece in (other["leader"],*other.get("board",()),other.get("stage")):
            if not piece or piece.get("silenced"):
                continue
            card = catalog.get(piece.get("id"))
            if card is None:
                return None
            if ((not me["life"] or not other["life"])
                    and (card.get("modifiers") or {}).get("blockWin")):
                return None
            if any(a["when"] in ("enemyBlock","enemyEventOrBlock")
                   for a in card.get("abilities") or ()):
                return None
        valid = [i for i,m in enumerate(moves)
                 if m["kind"]=="block" and not m.get("cost") and not _lost(v,m)]
        action = max(valid,key=probs.__getitem__,default=None)
    elif category in ("counter","paidGuard"):
        # Fixed ordinary chains are certified by counter_options. Never
        # invent a payment for an event, or pay part of an impossible guard.
        valid = [i for i,m in enumerate(moves) if facts.groups[i] and not _lost(v,m)]
        action = max(valid,key=lambda i:(facts.resources[i,0],facts.resources[i,3],float(probs[i])),
                     default=None)
    else:
        return None
    if action is not None and action != preferred(probs,getattr(point,"position",None)):
        return action
    return None
