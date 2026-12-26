"""Visible results of actions, in the same order as the actor's legal moves.

The original four feature arrays are unchanged. Optional supplemental data
never contains a judge state, private card IDs, trial scores or move labels.
"""
from __future__ import annotations

from typing import NamedTuple
import numpy as np


class Position(tuple):
    def __new__(cls, rows, facts=None, deck=None):
        p = super().__new__(cls, rows)
        p.facts = facts
        # Immutable, unordered starting composition of this actor only.
        p.deck = deck
        p.rules = getattr(rows, "rules", None)
        if hasattr(rows, "copy_groups"):
            p.copy_groups = rows.copy_groups
        return p


class Changes(NamedTuple):
    resources: np.ndarray  # immediate hand, usable DON, ready units, counter in hand
    groups: np.ndarray     # compare resources only within equal combat outcomes
    actions: np.ndarray    # public context for noisy terminal feedback
    category: str


WIDTH = 32


def _timings(unit, cards):
    if unit.get("silenced"):
        return set()
    return {a["when"] for a in cards.get(unit.get("id"),{}).get("abilities",())}


def _battle_modifier(unit, cards):
    mod = cards.get(unit.get("id"),{}).get("modifiers") or {}
    return not unit.get("silenced") and any(k in mod for k in
        ("battleAttributePower","whileRested","whileActive","minRestedEnemies","minRestedCards"))


def _block_cost(view):
    """Use the learned price of a ready character when passing already holds.

    A defending reaction, battle power change or on-block effect makes the
    comparison uncertain. Never report this as a terminal outcome.
    """
    battle = view.get("battle")
    cards, moves = view["cards"], view["actions"]
    if (not battle or battle["attackPower"] >= battle["defensePower"] or
            not any(m["kind"]=="pass" for m in moves)):
        return None
    pieces = [u for side in (view["me"],view["other"])
              for u in (side["leader"],*side["board"])]
    if any(_battle_modifier(u,cards) or _timings(u,cards) &
           {"blocked","rested","defending","enemyEventOrBlock","enemyBlock","afterCharacterBattle"}
           for u in pieces):
        return None
    n = len(moves)
    resources = np.zeros((n,4),np.float32)
    resources[:,2] = [-int(m["kind"]=="block") for m in moves]
    return Changes(resources,np.zeros(n,np.int64),np.zeros((n,WIDTH),np.float32),"block")


def _don_text(card):
    # No "unusable attachment" conclusion when an effect might use it.
    def uses_attachment(value):
        if isinstance(value,dict):
            return any(("attach" in k.lower() and bool(v)) or uses_attachment(v)
                       for k,v in value.items())
        if isinstance(value,list):
            return any(uses_attachment(v) for v in value)
        return value in ("donGiven","ready","returnDon","attach","returnAttached")
    return any(uses_attachment(card.get(k)) for k in ("abilities","modifiers","passive"))


def derive(view):
    moves = view["actions"]
    n = len(moves)
    if n < 2:
        return None
    me, other, cards = view["me"], view["other"], view["cards"]
    facts = view.get("choiceFacts") or {}
    phase = view["phase"]
    if phase == "block":
        return _block_cost(view)
    if phase == "counter":
        from .counter_options import options
        paths = options(view)
        if paths is None:
            return None
        # Sum over the entire possible counter chain, not only this card.
        value = np.asarray([[-count,0,0,-total/1000] for _,count,total in paths],np.float32)
        outcomes = np.asarray([int(ok) for ok,_,_ in paths],np.int64)
        return Changes(value,outcomes,np.zeros((n,WIDTH),np.float32),"counter")
    if phase != "main" and (phase != "effect" or not facts):
        return None
    public = [facts.get(m.get("key"),{}) for m in moves]
    if phase == "main":
        category = "main"
    elif (len({m.get("source") for m in moves}) == 1 and
          all(type(x.get("guardNow")) is bool for x in public)):
        return Changes(np.zeros((n,4),np.float32), np.array([int(x["guardNow"]) for x in public]),
                       np.zeros((n,WIDTH),np.float32), "paidGuard")
    elif all("handGain" in x for x in public):
        category = "search"
    elif all("donGain" in x for x in public):
        category = "ready"
    elif all(x.get("operation") in ("rest","freeze") for x in public):
        category = "target"
    else:
        return None
    resources = np.zeros((n,4),np.float32)
    features = np.zeros((n,WIDTH),np.float32)
    groups = np.zeros(n,np.int64)
    if category in ("search","ready"):
        for i, fact in enumerate(public):
            resources[i,:2] = fact.get("handGain",0),fact.get("donGain",0)
        return Changes(resources,groups,features,category)

    own = [me["leader"], *me["board"]]
    enemy = [other["leader"], *other["board"]]
    units = {u["uid"]:u for u in own+enemy}
    abilities = set()
    for u in own+[me.get("stage")]:
        if u:
            abilities.update(_timings(u,cards))
    enemy_timings = set().union(*(_timings(u,cards) for u in enemy+[other.get("stage")] if u))
    sources = {a["source"] for a in moves if a["kind"]=="attack"}
    face = other["leader"]["uid"]
    threats = [m for m in moves if m["kind"]=="attack" and
               m["amount"]>=units[m["target"]]["power"]]
    free = me["activeDon"]
    for i,(m,fact) in enumerate(zip(moves,public)):
        k = m["kind"]
        source = units.get(m.get("source"),{})
        card = cards.get(source.get("id"),{})
        target = units.get(m.get("target"),{})
        attack = k=="attack"
        in_range = attack and m["amount"] >= target["power"]
        active = m.get("source") in sources
        tax = m.get("cost",0)
        hand = m.get("hand",-1)
        # Attacking with one character cannot fire another character's
        # On Attack or When Rested. Only the leader notifies allied units
        # for a leader attack. Battle-start power may change the comparison.
        reacts = bool(attack and (
            _timings(source,cards) & {"attack","rested","afterCharacterBattle"} or
            abilities & {"enemyBlock","enemyEventOrBlock"} or
            source==me["leader"] and "leaderBattle" in abilities or
            _battle_modifier(source,cards) or _battle_modifier(target,cards) or
            "opponentAttack" in enemy_timings or
            target==other["leader"] and "leaderBattle" in enemy_timings or
            "defending" in _timings(target,cards)))
        # Account only for costs with no immediate gain or known payoff.
        # Any other outcomes, e.g. playing a character, are left to rollouts.
        if fact.get("emptyTargets") and "ownDiscard" not in abilities:
            resources[i,0] = -int(hand>=0)
            resources[i,1] = -tax
        if attack and not in_range and not reacts:
            resources[i,2] = -1
        if k=="attach" and not active and not _don_text(card) and "donGiven" not in abilities:
            resources[i,1] = -1
        selected = [units[j] for j in m.get("targets") or () if j in units]
        cost_card = cards.get(me["hand"][hand],{}) if 0<=hand<len(me["hand"]) else {}
        hit = (m["amount"] - target["power"])/5000 if attack else 0.
        features[i,:] = (
            k=="end",k=="activate",k=="attach",attack,k in ("play","replace"),
            bool(fact.get("emptyTargets")), attack and m.get("target")==face,
            in_range,hit,reacts,active,tax/10,hand>=0,source.get("power",0)/10000,
            cost_card.get("power",0)/10000,cost_card.get("counter",0)/2000,
            len(sources)/5,len(threats)/5, bool(threats), free/10,me["handCount"]/10,
            me["life"]/5,other["life"]/5,other["activeDon"]/10,other["handCount"]/10,
            fact.get("operation")=="rest",fact.get("operation")=="freeze",
            len(selected)/5,sum(u["power"] for u in selected)/10000,
            sum(u["power"]>=me["leader"]["power"] for u in selected)/5,
            sum(u["uid"]==face for u in selected),sum(u["rested"] for u in selected)/5)
    return Changes(resources,groups,features,category)
