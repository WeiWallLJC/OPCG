"""CardLab actor view -> sets of state tokens and one row per legal action.

Slot indices within either side are relative to the actor. Card and action rows
share an embedding vocabulary. No replay, seed, setup, draw pile, outcomes or
policy labels are inputs. Changes to the slot layout require a new SCHEMA.
"""
from __future__ import annotations

from collections import Counter
from copy import deepcopy
from functools import lru_cache
from itertools import starmap
import json
import math
from struct import Struct
from zlib import crc32

import numpy as np

SCHEMA = "cardlab.features.v1"
DECK_SCHEMA = "cardlab.starting-deck.v1"
ODDS_SCHEMA = "cardlab.visible-odds.v1"
STOCK = slice(36, 48)
VOCAB = 16384
TOKEN_FIELDS = 12
STATE_DIM = ACTION_DIM = 64
HISTORY = 12

# Each row has a fixed width and native byte order. Pack it in one pass
# instead of having NumPy rediscover the shape and convert every scalar.
_IDS = Struct(f"={TOKEN_FIELDS}i")
_STATE = Struct(f"={STATE_DIM}f")
_ACTION = Struct(f"={ACTION_DIM}f")
_ID_PADDING = tuple((0,) * (TOKEN_FIELDS - 1 - n) for n in range(TOKEN_FIELDS))


def _matrix(rows, layout, dtype):
    # Each observation owns its buffer, including on repeated calls.
    data = bytearray().join(starmap(layout.pack, rows))
    return np.frombuffer(data, dtype=dtype).reshape(len(rows), -1)


@lru_cache(maxsize=32768)
def _tag(domain: str, value) -> int:
    # The upper half is feature hashing, independent of Python's hash seed.
    if value is None or value == "" or value == ():
        return 0
    return 8192 + (crc32(f"{domain}:{value}".encode()) & 8191)


_PACKS = {"OP": (0, 128, 32), "ST": (4096, 32, 48),
          "EB": (5632, 64, 12), "PRB": (6400, 64, 8)}


@lru_cache(maxsize=8192)
def _card_id(cid: str | None) -> int:
    """Collision-free for the local catalogue. 0 always denotes no entity."""
    if not cid:
        return 0
    pack, _, num = cid.partition("-")
    if num.isdecimal():
        n = int(num)
        if pack == "P" and 1 <= n < 1024:
            return 7168 + n
        if pack[:-2] in _PACKS and pack[-2:].isdecimal():
            start, stride, sets = _PACKS[pack[:-2]]
            k = int(pack[-2:])
            if 1 <= n <= stride and 1 <= k <= sets:
                return start + (k - 1) * stride + n
    return _tag("custom-card", cid)


def _signature(value) -> int:
    return _tag("rules", json.dumps(value, sort_keys=True, separators=(",", ":")))


_COLORS = ("Red", "Green", "Blue", "Purple", "Black", "Yellow")
_WHEN = ("main", "played", "attack", "counter", "trigger", "knockedOut", "end")
_KEYWORDS = ("rush", "blocker", "doubleAttack", "banish", "rushCharacter")
_UNITS = ("rested", "fresh", "used", "frozen", "silenced", "reacted", "noAttack",
          "noBlock", "noRest", "unblockable", "canAttackActive", "battledCharacter",
          "koShield", "effectShield", "rivalEffectShield", "battleShield", "savedOnce")
_LOCKS = ("handDeployLocked", "characterReadyDonLocked", "paidPlayLocked", "deckOutPending",
          "noOwnLifeToHand", "leaderTargetLocked", "handTrashed", "lostLife", "characterKO",
          "ownEffectDrawLocked", "blockersLocked", "onPlayLocked", "onPlaySuppressed")


@lru_cache(maxsize=128)
def _keywords(text):
    names = text.split(", ")
    return tuple(name in names for name in _KEYWORDS)


# A replay or custom match can supply different rules for the same card ID.
# A value comparison against a private snapshot prevents these from aliasing.
_cache = {}


def _static(cid, card):
    hit = _cache.get(cid)
    if hit and hit[0] == card:
        return hit[1]
    traits = card.get("traits") or ()
    abilities = card.get("abilities") or ()
    mod = card.get("modifiers") or {}
    steps = [step for ab in abilities for step in ((ab.get("plan") or {}).get("steps") or [ab])]
    timing = {ab["when"] for ab in abilities}
    words = card.get("keywords", "none")
    colors = card.get("colors", ())
    rules = (abilities, mod, card.get("passive"), card.get("aliases"), traits,
             card.get("deckTrait"), card.get("maxDeckCost"), card.get("maxDeckEventCost"))
    ids = (_card_id(cid), _tag("kind", card.get("kind")), _tag("name", card.get("name")),
           _tag("attribute", card.get("attribute")),
           *[_tag("trait", t) for t in traits[:3]], *([0] * max(0, 3 - len(traits))),
           _tag("op", steps[0]["op"]) if steps else 0,
           _tag("op", steps[1]["op"]) if len(steps) > 1 else 0,
           _tag("keywords", words), _signature(rules))
    power, cost, counter = card.get("power", 0), card.get("cost", 0), card.get("counter", 0)
    # 5:14 current stats (overridden on the field/in hand), then printed
    # stats, colours, ability timing, magnitude and keyword flags.
    numbers = (power/10000, cost/10, counter/2000, power/10000, 0.,
               power/10000, cost/10, counter/2000, card.get("life", 0)/5,
               *(c in colors for c in _COLORS), *(t in timing for t in _WHEN),
               len(steps)/6, bool(mod or card.get("passive")),
               max([mod.get("minAttached", 0)] + [ab.get("minAttached", 0) for ab in abilities])/5,
               max([0] + [step.get("value", 0) for step in steps])/10000,
               *_keywords(words))
    entry = (ids, numbers)
    if len(_cache) >= 8192:
        _cache.clear()
    _cache[cid] = (deepcopy(card), entry)
    return entry


def _amount(n):
    return n / (10000 if abs(n) >= 100 else 10)


def _at(seq, pos):
    return seq[pos] if 0 <= pos < len(seq) else None


def _combat(attack, defense):
    """Immediate resolution before any new triggers, blocks or counters.

    Equality hits. One ordinary +1000 step beyond the tie is sufficient.
    No assumptions about unplayed events, hidden counters or a player's plan.
    """
    diff = attack - defense
    return (attack/10000, defense/10000, diff/5000, diff >= 0,
            max(0, diff + 1)/5000, max(0, diff//1000 + 1)/5)


def _reject_non_actor(obs):
    seat = obs.get("seat")
    if (obs.get("audience") == "judge" or seat not in (0, 1) or seat != obs.get("actor") or
            seat != obs["me"]["seat"] or 1-seat != obs["other"]["seat"] or
            not obs.get("actions")):
        raise ValueError("Expected a nonterminal decision from the acting player's observation")
    other = obs["other"]
    if (any(other.get(k) is not None for k in
            ("hand", "handCosts", "handCounters", "search", "knownBottom", "inspectedLife", "startingDeck"))
            or (other.get("viewed") is not None and not other.get("viewedPublic"))):
        raise ValueError("An opponent-private field is present")


@lru_cache(maxsize=512)
def _composition(entries):
    ids = np.zeros((len(entries), TOKEN_FIELDS), np.int32)
    numbers = np.zeros((len(entries), STATE_DIM), np.float32)
    for i, (count, (tags, printed)) in enumerate(entries):
        ids[i] = (_tag("zone", "startingDeck"), *tags)
        numbers[i, 0] = 1
        numbers[i, 3] = count / 4
        numbers[i, 5:36] = printed
    ids.flags.writeable = numbers.flags.writeable = False
    return ids, numbers


def starting_deck(counts, cards):
    """Canonical initial multiset. Never infer membership from the joint catalog."""
    if counts is None:
        return None  # Legacy observations are valid inputs for earlier networks.
    if not isinstance(counts, dict) or not counts or any(
            not isinstance(cid, str) or not cid or cid not in cards
            or type(n) is not int or n <= 0 for cid, n in counts.items()):
        raise ValueError("己方初始构筑的卡号、张数或卡牌资料无效")
    return _composition(tuple((counts[cid], _static(cid, cards[cid])) for cid in sorted(counts)))


# A DON payment, attack declaration or unrelated effect often leaves every
# draw-pile fact unchanged. Cache only STOCK, never the printed definition
# (custom games can change a card without changing its ID).
_stock_cache = {}


def _stock_key(obs, counts):
    """Immutable actor inputs used by deck_odds._pool, including validation."""
    me = obs["me"]
    inspected = me.get("inspectedLife")
    stage = me.get("stage")
    # deck_odds rejects booleans and floats even when equal to integers.
    life = tuple((p["position"], p["id"]) for p in me.get("knownLife", ()))
    if (type(me["deckCount"]) is not int or type(me["life"]) is not int
            or any(type(pos) is not int for pos, _ in life)
            or any(isinstance(me.get(k), dict) for k in ("hand", "trash", "search"))):
        return None
    return (obs.get("audience"), obs.get("seat"), me.get("seat"), tuple(counts.items()),
            me["deckCount"], me["life"], me.get("handCount", len(me["hand"])), tuple(me["hand"]),
            tuple(u["id"] for u in me.get("board", ())), (stage["id"],) if stage else None,
            tuple(me.get("trash", ())), me.get("viewed"), life,
            (inspected["seat"], inspected["id"]) if inspected else None,
            tuple(me.get("knownTop", ())), tuple(me.get("knownBottom", ())),
            tuple(me.get("search", ())), me.get("deckSearch", False), me.get("publicTop"))


def _stock(obs, counts):
    from .deck_odds import deck_odds
    try:
        key = _stock_key(obs, counts)
        cached = _stock_cache.get(key)
    except (KeyError, TypeError, IndexError):
        # Leave malformed observations to the original fail-closed checks.
        key = cached = None
    if cached is not None:
        return cached
    estimated = deck_odds(obs)
    if not estimated:
        return None
    stock = np.asarray([(1., d.unknown/4, d.draw, d.top5, d.held/4, d.pool_size/50,
                         d.top/4, d.bottom/4, d.life/4, d.board/4, d.trash/4, d.viewed/4)
                        for d in (estimated[cid] for cid in sorted(counts))], dtype=np.float32)
    stock.flags.writeable = False
    if key is not None:
        if len(_stock_cache) >= 512:
            _stock_cache.clear()
        _stock_cache[key] = stock
    return stock


def _visible_deck(obs):
    """Augment the immutable opening definition with actor-local facts only."""
    counts = obs["me"].get("startingDeck")
    deck = starting_deck(counts, obs["cards"])
    if deck is None:
        return None
    stock = _stock(obs, counts)
    if stock is None:
        return deck  # zero presence bit distinguishes unavailable odds from zero hits
    ids, static = deck
    numbers = static.copy()
    numbers[:, STOCK] = stock
    numbers.flags.writeable = False
    return ids, numbers


class _Encoder:
    def __init__(self, obs):
        self.seat = obs["seat"]
        self.me, self.other = obs["me"], obs["other"]
        self.cards = obs["cards"]
        self.turn, self.owner = obs["turn"], obs["turnOwner"]
        self.battle = obs.get("battle") or {}
        self.phase = obs["phase"]
        self.moves = obs["actions"]
        self.pending = {p["source"]: p for p in reversed(obs.get("pending", []))}
        self.units = {}
        self.hosts = {}
        self.don = {}
        self.s_ids, self.s_float = [], []
        self.rule_entities, self.rule_roles = [], []
        for sign, side in ((1, self.me), (-1, self.other)):
            for pos, unit in enumerate([side["leader"], *side["board"], side.get("stage")], 1):
                if unit:
                    self.units[unit["uid"]] = unit
                    self.hosts[unit["uid"]] = sign * (7 if unit is side.get("stage") else pos)
            for d in side.get("don", []):
                self.don[d["uid"]] = d

    def _row(self, zone, owner, ids=(), pos=0, count=1):
        self.s_ids.append((_tag("zone", zone),) + ids + _ID_PADDING[len(ids)])
        row = [0.] * STATE_DIM
        row[:4] = [1 if owner == self.seat else -1, owner == self.owner, pos, count/4]
        self.s_float.append(row)
        return row

    def _context(self, side, extra):
        seat = side["seat"]
        discount = side.get("nextPlayDiscount") or {}
        row = self._row("context", seat, (_card_id(side["leader"]["id"]),
                                        _tag("phase", self.phase),
                                        _signature(discount) if discount else 0))
        battle = self.battle
        row[4:23] = (self.turn/20, extra/3, math.log1p(len(self.moves))/5, side["life"]/5,
                     side["handCount"]/10, side["deckCount"]/50, len(side["trash"])/50,
                     len(side["board"])/5, bool(side.get("stage")), side["totalDon"]/10,
                     side["activeDon"]/10, side["restedDon"]/10,
                     (side["totalDon"] - side["activeDon"] - side["restedDon"])/10,
                     len(side.get("knownLife", []))/5, len(side.get("shownHand", []))/10,
                     side.get("highestEvent", 0)/10, side.get("restAtMain", 0)/10,
                     side.get("turnsTaken", 0)/10, side.get("blockPlayFromCost", 0)/10)
        row[23:36] = [bool(side.get(k)) for k in _LOCKS]
        if battle:
            row[36:45] = [1., self.hosts.get(battle["attacker"], 0)/7,
                          self.hosts.get(battle["target"], 0)/7,
                          *_combat(battle["attackPower"], battle["defensePower"])]
        if seat == self.seat:
            counters = side.get("handCounters", ())
            actions = Counter(m["kind"] for m in self.moves)
            # Only ordinary counter values currently in hand. No bound on
            # what events or other effects could do is inferred from this.
            row[45:49] = [sum(counters)/10000, counters.count(1000)/5, counters.count(2000)/5,
                          actions["counterEvent"]/5]
            if battle and self.phase == "counter":
                row[49] = (battle["defensePower"] + sum(counters) - battle["attackPower"])/5000
            row[50:55] = [actions[kind]/5
                          for kind in ("attack", "activate", "play", "block", "counter")]
        row[55:64] = [discount.get("amount", 0)/10, len(side.get("don", ()))/10,
                      len(side.get("knownTop", ()))/10, len(side.get("knownBottom", ()))/10,
                      bool(side.get("publicTop")), bool(side.get("viewed")),
                      bool(side.get("viewedPublic")), bool(side.get("deckSearch")),
                      len(side.get("search", ()))/50]

    def _card(self, zone, side, cid, pos=0, count=1, unit=None):
        self.rule_entities.append((len(self.s_ids),cid,zone,unit["uid"] if unit else None))
        ids, vals = _static(cid, self.cards.get(cid, {}))
        row = self._row(zone, side["seat"], ids, pos, count)
        row[5:36] = vals
        if unit:
            uid = unit["uid"]
            row[4] = self.hosts[uid]/7
            row[5:10] = [unit["power"]/10000, unit["cost"]/10, row[7],
                         unit["basePower"]/10000, unit["attached"]/10]
            row[31:36] = _keywords(unit.get("keywords", "none"))
            row[36:53] = [bool(unit.get(k)) for k in _UNITS]
            row[53:64] = [uid == self.battle.get("attacker"), uid == self.battle.get("target"),
                          unit.get("attackTax", 0)/5, unit.get("givenThisTurn", 0)/10,
                          unit.get("turnCost", 0)/10, unit.get("throughCost", 0)/10,
                          unit.get("throughPower", 0)/10000, unit.get("untilOwnEnd", 0)/10000,
                          unit.get("powerUntilStart", 0)/10000, bool(unit.get("combatDouble")),
                          bool(unit.get("bottomAfterBattle"))]
        return row

    def _side(self, side, extra):
        self._context(side, extra)
        self._card("leader", side, side["leader"]["id"], unit=side["leader"])
        for unit in side["board"]:
            self._card("board", side, unit["id"], unit=unit)
        if s := side.get("stage"):
            self._card("stage", side, s["id"], unit=s)
        if side is self.me:
            for i, cid in enumerate(side["hand"]):
                row = self._card("hand", side, cid, (i+1)/10)
                row[6:8] = [side["handCosts"][i]/10, side["handCounters"][i]/2000]
        for zone in ("trash", "shownHand"):
            for cid, count in Counter(side.get(zone, ())).items():
                self._card(zone, side, cid, count=count)
        for zone in ("knownTop", "knownBottom", "search"):
            cards = side.get(zone, ())
            if zone == "search" and side.get("deckSearch"):
                for cid, count in Counter(cards).items():
                    self._card("deckSearch", side, cid, count=count)
            else:
                for i, cid in enumerate(cards):
                    self._card(zone, side, cid, (i+1)/10)
        for zone in ("publicTop", "viewed"):
            if cid := side.get(zone):
                self._card(zone, side, cid)[36] = zone == "publicTop" or side.get("viewedPublic", False)
        for obj in side.get("knownLife", ()):
            row = self._card("life", side, obj["id"], obj["position"]/5)
            row[36:38] = [obj["faceUp"], obj["isPublic"]]
        if seen := side.get("inspectedLife"):
            self._row("inspected", seen["seat"], (_card_id(seen["id"]),))
        for entry in side.get("atEnd", ()):
            row = self._row("atEnd", side["seat"], (_card_id(entry["id"]), _tag("step", entry["description"])))
            row[4] = self.hosts.get(entry["uid"], 0)/7
        # Grouping by zone and host preserves each physical DON position
        # without materializing twenty largely identical tokens every turn.
        groups = {}
        for d in side.get("don", ()):
            key = d["zone"], d["target"], bool(d.get("frozen"))
            if key not in groups:
                zone, host, frozen = key
                row = self._row("don", side["seat"], (_tag("don", zone),
                                _card_id(self.units.get(host, {}).get("id"))), count=0)
                row[4:6] = [self.hosts.get(host, 0)/7, frozen]
                groups[key] = row
            row = groups[key]
            row[3] += 0.1
            row[6 + (d["uid"]-1)%10] = (d["position"]+1)/10

    def _history(self, obs, history):
        for i, entry in enumerate(obs.get("pending", [])):
            row = self._row("pending", entry["seat"],
                            (_card_id(entry["id"]), _tag("step", entry.get("description"))), i/5)
            row[4:7] = [self.hosts.get(entry["source"], 0)/7, entry["step"]/10, entry["total"]/10]
        current = obs.get("events", [])
        if any(e.get("audience", -1) not in (-1, self.seat)
               for events in (history, current) for e in events):
            raise ValueError("Opponent-private event in actor history")
        recent = [*history[-HISTORY:], *current][-HISTORY:]
        for age, event in enumerate(reversed(recent)):
            row = self._row("event", event["seat"], (_card_id(event.get("card")),
                            _tag("event", event["type"]), _tag("don", event.get("from")),
                            _tag("don", event.get("to"))), age/HISTORY)
            row[4:10] = [self.hosts.get(event.get("source"), 0)/7, self.hosts.get(event.get("target"), 0)/7,
                         _amount(event.get("amount", 0)), age < len(current),
                         (self.turn - event.get("turn", self.turn))/10, event.get("audience", -1) == self.seat]
            for uid in event.get("donIds", ()):
                row[10 + (uid-1)%10] = 1.

    def _action(self, a):
        kind, src, tgt = a["kind"], a.get("source", -1), a.get("target", -1)
        amount, cost, slot = a.get("amount", 0), a.get("cost", 0), a.get("hand", -1)
        slots = a.get("targets") or ()
        hand, trash = self.me["hand"], self.me["trash"]
        card = _at(hand, slot)
        selected = ()
        # Numeric positions belong to separate namespaces. In particular,
        # opponent blind positions never index a real hand or a known card.
        if kind in _HAND_GROUPS:
            selected = tuple(_at(hand, i) for i in slots)
        elif kind in {"trashEvent", "recycle", "returnPair"}:
            card = _at(trash, tgt)
        elif kind == "recycleRival":
            card = _at(self.other["trash"], tgt)
        elif kind in {"orderTrash", "saveTrash", "fromTrash", "recover", "bottomCost"} or (
                kind == "addFaceLife" and slot < 0):
            card = _at(trash, amount-1)
        elif kind in {"search", "playSeen", "bottom", "orderTop", "orderBottom"}:
            search = self.me.get("search", ())
            card = _at(search, amount-1)
            selected = tuple(_at(search, i-1) for i in slots)
        elif kind in {"playTop", "keepTop", "bottomTop"}:
            card = _at(self.me.get("search", ()), 0)
        elif kind in {"deckPlay", "deckTake"} and amount:
            # Amount indexes a filtered list that can contain trash as well
            # as the inspected deck. Use the first visible card in the label
            # (a second card could be the character being replaced).
            allowed = (*self.me.get("search", ()), *trash)
            card = next((word for word in a.get("label", "").replace("，", " ").split()
                         if word in allowed), None)
        elif kind in {"trigger", "take"}:
            card = self.me.get("viewed")
        elif kind in {"orderLife", "lifeToTop"}:
            # Reordering can apply to either player's inspected life.
            card = next((x["id"] for side in (self.me, self.other) for x in side["knownLife"]
                         if x["position"] == amount and x["id"] in a.get("label", "")), None)
        elif kind in {"playLife", "takeLife", "trashLifeCost", "flipDown", "showLife"}:
            pos = 1 if kind == "playLife" or tgt == 1 else self.me["life"]
            if kind in {"flipDown", "showLife"}:
                pos = self.me["life"] - tgt
            card = next((x["id"] for x in self.me["knownLife"] if x["position"] == pos), None)
        elif kind in {"trashLife", "oppLifeBottom", "oppTake"} and tgt != 0:
            card = next((x["id"] for x in self.other["knownLife"] if x["position"] == 1), None)
        elif kind == "placeLife":
            card = (self.me.get("inspectedLife") or {}).get("id")
        if not card and selected:
            card = selected[0]
        source = self.units.get(src, {})
        target = self.units.get(tgt, {}) if kind not in _NON_UNITS else {}
        self.rule_roles.append((card,source.get("id"),target.get("id")))
        body = self.cards.get(card, {})
        pending = self.pending.get(src, {})
        if not selected and slots and kind not in _NON_UNITS:
            selected = tuple(self.units.get(i, {}).get("id") for i in slots)
        don = a.get("don") or {}
        involved = a.get("donIds")
        if involved is None:
            involved = (amount,) if kind in _DON_AMOUNTS and amount else don.get("eligible", ())
            if kind in {"restMixed", "freezeAny"}:
                # The simulator tags DON UID n as -1-n in mixed target lists.
                involved = tuple(-1-i for i in slots if i < 0)
        row = [0.] * ACTION_DIM
        attached = rested = frozen = 0
        for num in involved:
            d = self.don.get(num, {})
            host = self.hosts.get(d.get("target"), 0)
            attached += d.get("zone") == "attached"
            rested += d.get("zone") == "rested"
            frozen += bool(d.get("frozen"))
            row[54+(num-1)%10] = (1 if d.get("seat") == self.seat else -1) * (1 + abs(host)/7)
        selector = tuple(slots) if kind in _NON_UNITS or kind in _HAND_GROUPS else tuple(
            self.hosts.get(i, i) for i in slots)
        identity = _tag("selection", (kind, selector, selected)) if slots else _tag("kind2", kind)
        ids = (_tag("action", kind), _card_id(source.get("id")), _card_id(target.get("id")),
               _card_id(card), _card_id(_at(selected, 1)), _card_id(_at(selected, 2)),
               _card_id(pending.get("id")), _tag("step", pending.get("description")),
               _tag("don", don.get("zone")), _tag("don", don.get("destination")),
               _tag("option", a.get("label")) if kind in _CHOICE_TEXT else _tag("kind", body.get("kind")),
               identity)
        row[:8] = [cost/10, _amount(amount), len(slots)/5, slot >= 0, (slot+1)/10,
                   tgt >= 0, (self.hosts[tgt]/7 if target else (tgt+1)/10), self.hosts.get(src, 0)/7]
        for start, piece in ((8, source), (16, target)):
            if piece:
                row[start:start+8] = [piece["power"]/10000, piece["basePower"]/10000, piece["cost"]/10,
                                      piece["attached"]/10, piece["rested"], piece["fresh"],
                                      self.cards.get(piece["id"], {}).get("kind") == "leader", piece["used"]]
        if card:
            row[24:32] = [body.get("power", 0)/10000, body.get("cost", 0)/10, body.get("counter", 0)/2000,
                          self.me["handCosts"][slot]/10 if slot >= 0 else 0.,
                          self.me["handCounters"][slot]/2000 if slot >= 0 else 0.,
                          body.get("kind") == "character", body.get("kind") == "event",
                          any(ab["when"] == "trigger" for ab in body.get("abilities", ()))]
        # Keep legal actions unchanged, including attacks currently below the
        # target and counters that might be used for their secondary effects.
        if kind == "attack" and source and target:
            row[32:38] = _combat(source["power"], target["power"])
        elif self.battle:
            atk, defense = self.battle["attackPower"], self.battle["defensePower"]
            row[32:38] = _combat(atk, defense)
            if kind == "block" and source:
                row[38:40] = [(source["power"] - atk)/5000, source["power"] > atk]
            elif kind in {"counter", "counterEvent"} and amount and tgt == self.battle["target"]:
                row[38:40] = [(defense+amount-atk)/5000, defense+amount > atk]
        row[40:43] = [pending.get("step", 0)/10, pending.get("total", 0)/10, len(selected)/5]
        if selected:
            row[43] = sum(self.cards.get(c, {}).get("counter", 0) for c in selected)/5000
            row[44] = sum(self.cards.get(c, {}).get("power", 0) for c in selected)/25000
        row[45:48] = [(self.me["activeDon"] - cost)/10, bool(source), bool(target)]
        row[48:54] = [don.get("count", 0)/10, len(involved)/10, "donIds" in a,
                      rested/10, attached/10, frozen/10]
        if slots and not involved:
            # Order and duplicate card positions matter even if the hashed
            # selection and first three card IDs coincide.
            for i, x in enumerate(selector[:10]):
                row[54+i] = (x + 1)/10 if kind in _NON_UNITS or kind in _HAND_GROUPS else x/7
        return ids, row


_DON_AMOUNTS = {"restDon", "freezeDon", "giveRivalDon"}
_HAND_GROUPS = {"reveal", "revealAttach", "discardCost", "discard", "saveDiscard", "handBottom"}
_NON_UNITS = {"takeLife", "drawOrHeal", "oppLifeBottom", "oppTake", "orderLife", "lifeToTop",
              "trashLife", "heal", "trashEvent", "millSide", "declareCost", "recycle",
              "recycleRival", "trashLifeCost", "flipDown", "showLife", "keyword", "returnPair",
              "inspectLife", "placeLife",
              "handBottom", "search", "orderTop", "orderBottom", "blindDiscard", "revealEnemy"}
_CHOICE_TEXT = {"mode", "keyword", "turnKeyword", "effect"}


def field_fees(setups):
    """Identify legacy actor offers which changed when first-step fees were enforced."""
    result = {}
    for setup in setups:
        for card in setup["cards"]:
            if card["kind"] == "event":
                continue
            for ability in card.get("abilities", ()):
                if ability["when"] != "main":
                    continue
                plan = ability.get("plan") or {}
                branches = [plan.get("steps") or ()]
                if plan.get("alternative"):
                    branches.append(plan["alternative"])
                if all(path and path[0]["op"] == "payDon" for path in branches):
                    key = _card_id(card["id"])
                    if key < 8192:  # Only collision-free printed catalogue IDs.
                        result[key] = min(path[0]["count"] for path in branches)
    return result


def stale_field_offer(position, fees):
    """Use the actor's v1 context and printed source, with no hidden-zone lookup."""
    ids, state, actions, costs = position
    if (not fees or not len(ids) or ids[0,0] != _tag("zone", "context")
            or ids[0,2] != _tag("phase", "main")):
        return False
    ready = round(float(state[0,14])*10)
    for i in np.flatnonzero(actions[:,0] == _tag("action", "activate")):
        if (fee := fees.get(int(actions[i,1]))) and ready < fee + round(float(costs[i,0])*10):
            return True
    return False


def encode(obs, history=()):
    """Return (state IDs, state numbers, action IDs, action numbers).

    Use actor-only observations. Pass chronological event history visible to
    that same seat excluding the current observation. Never pass a judge log.
    The 12 most recent events, including current ones, are retained. State
    tokens are not truncated. The action order exactly matches obs['actions'].
    """
    _reject_non_actor(obs)
    enc = _Encoder(obs)
    for side in (enc.me, enc.other):
        enc._side(side, obs.get("extraTurns", 0))
    enc._history(obs, history)
    a_ids, a_float = zip(*(enc._action(a) for a in enc.moves))
    rows = (_matrix(enc.s_ids, _IDS, np.int32), _matrix(enc.s_float, _STATE, np.float32),
            _matrix(a_ids, _IDS, np.int32), _matrix(a_float, _ACTION, np.float32))
    from .consequences import Position, derive
    from .selection import copy_groups
    position = Position(rows, derive(obs), _visible_deck(obs))
    position.copy_groups = copy_groups(obs)
    from .rule_features import visible_rules
    position.rules = visible_rules(obs,enc)
    return position
