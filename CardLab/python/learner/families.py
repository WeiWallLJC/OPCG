"""Unordered comparisons from the actor view. Keys carry no preferred move."""
from hashlib import blake2b

import numpy as np

from .features import _tag


_CONTEXT = _tag("zone", "context")
_BOARD = _tag("zone", "board")
_LEADER = _tag("zone", "leader")
_UNITS = (_BOARD, _LEADER, _tag("zone", "stage"))
_ATTACK, _END = (_tag("action", k) for k in ("attack", "end"))
_OFFSETS = {_tag("action", k) for k in (
    "search", "playSeen", "bottom", "orderTop", "orderBottom", "deckPlay",
    "deckTake", "fromTrash", "recover", "bottomCost", "saveTrash", "orderTrash")}


def _numbers(row):
    return tuple(np.rint(row * 10000).astype(int).tolist())


def _key(kind, data):
    return kind + ":v1:" + blake2b(repr(data).encode(), digest_size=16).hexdigest()


def classify(pos, a, b):
    """Return a family and the sign of a-vs-b in its canonical order.

    Only the narrow, unmodified final-life attack comparison can transfer
    between lineups. Other decisions retain both leaders and the actor's
    opening composition. Ignore history, instance IDs and physical slots.
    """
    si, sf, ai, af = pos
    if (a == b or min(a,b) < 0 or max(a,b) >= len(ai)
            or af[a,2] or af[b,2]):  # arbitrary multi-selections aren't lossless
        return None
    context = np.flatnonzero(si[:,0] == _CONTEXT)
    if len(context) != 2:
        return None
    me, rival = sorted(context, key=lambda i: -sf[i,0])
    if sf[me,0] != 1 or sf[rival,0] != -1 or not (si[me,1] and si[rival,1]):
        return None
    facts = getattr(pos, "facts", None)
    rules = getattr(pos, "rules", None)
    units = {round(float(sf[i,4])*7):i for i in np.flatnonzero(np.isin(si[:,0], _UNITS))}

    if (facts is not None and facts.category == "main" and
            {ai[a,0], ai[b,0]} == {_ATTACK, _END}):
        attack = a if ai[a,0] == _ATTACK else b
        f, move = facts.actions[attack], af[attack]
        src = units.get(round(float(move[7])*7))
        # Opposing blockers, attack triggers, taxes or effects after battle
        # require specific identities. Retain attacker role and exposure.
        blockers = any(h < -1 and sf[i,32] and not sf[i,36] and not sf[i,43]
                       for h,i in units.items())
        if (src is not None and -1 in units and f[6] and not sf[rival,7] and
                not f[9] and not blockers and not move[0] and
                (rules is None or not rules.facts[[a,b]].any()) and
                not sf[rival,18] and not sf[[me,rival],26].any() and
                not sf[src,55] and not sf[src,63] and not sf[src,32]):
            data = (bool(move[14]), bool(f[7]), _numbers(move[34:38]),
                    bool(sf[me,7]), bool(sf[me,14]), bool(sf[rival,14]),
                    bool(sf[rival,8]), _numbers(sf[src,33:35]),
                    bool(sf[src,45]), bool(sf[src,62]))
            return _key("face-end", data), 1 if attack == a else -1

    def card(i):
        return (int(sf[i,0]), tuple(si[i].tolist()), _numbers(sf[i,5:]))

    def host(value):
        i = units.get(round(float(value)*7))
        return card(i) if i is not None else ()

    def action(i):
        row = af[i]
        amount = 0 if ai[i,0] in _OFFSETS else round(float(row[1])*10000)
        # A non-unit target can be a blind choice. Don't pool two distinct
        # unknown positions merely because neither has a card ID.
        target = host(row[6]) if row[47] else round(float(row[6])*10)
        public = () if facts is None else (
            int(facts.groups[i]), _numbers(facts.resources[i]),
            _numbers(facts.actions[i,:16]), _numbers(facts.actions[i,25:]))
        effects = () if rules is None else (
            _numbers(rules.facts[i]),
            sorted((int(k),card(j)) for m,j,k in rules.links if m == i))
        return (tuple(ai[i,:11].tolist()), host(row[7]), target, amount,
                _numbers(row[[0,3,5]]), _numbers(row[8:54]), public, effects)

    left, right = action(a), action(b)
    if left == right:
        return None
    deck = getattr(pos, "deck", None)
    # When drawing or searching, known stock can change the value of a
    # choice even with identical starting lists.
    stock = (getattr(facts, "category", None) == "search" or
             (rules is not None and rules.facts[[a,b],7].any()))
    composition = () if deck is None else sorted(
        (int(t[1]),int(t[11]),round(float(v[3])*4), _numbers(v[36:48]) if stock else ())
        for t,v in zip(*deck))
    state = tuple((tuple(si[i,1:4].tolist()), _numbers(sf[i,7:9]),
                   _numbers(sf[i,11:17]), _numbers(sf[i,22:37]),
                   _numbers(sf[i,39:50])) for i in (me,rival))
    field = sorted(card(i) for i in units.values())
    comparison = sorted((left,right), key=repr)
    data = (getattr(facts,"category",None), composition, state, field, comparison)
    return _key("specific",data), 1 if comparison[0] == left else -1
