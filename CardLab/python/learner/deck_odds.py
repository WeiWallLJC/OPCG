"""Current draw odds using only the player's own observation.

Unlocated copies are exchangeable across unknown draw slots and hidden Life.
An unordered whole-deck search identifies which copies are in the draw pile,
so Life drops out of that pool. No inference from prior choices or future
effects is assumed. Probabilities describe the pile *before* the next action.
"""
from __future__ import annotations

from collections import Counter
from collections.abc import Iterable
from dataclasses import dataclass
from functools import lru_cache
from math import comb


@dataclass(frozen=True, slots=True)
class CardOdds:
    """Counts refer to disjoint zones. Board includes the stage, never the leader.

    Top and bottom count fixed positions (an overlap belongs to top). Life
    counts known Life only. Viewed is a damage card awaiting a trigger choice.
    Unknown counts copies in the random draw pool of size pool_size.
    """
    unknown: int
    draw: float
    top5: float
    held: int
    pool_size: int
    top: int
    bottom: int
    life: int
    board: int
    trash: int
    viewed: int


@dataclass(slots=True)
class _Pool:
    start: dict[str, int]
    hand: Counter
    board: Counter
    trash: Counter
    life: Counter
    viewed: Counter
    top: list[str]
    bottom: list[str]
    unknown: Counter
    size: int
    deck_count: int

    def window(self, n):
        n = min(n, self.deck_count)
        top = self.top[:n]
        bottom = self.bottom[:max(0, n - self.deck_count + len(self.bottom))]
        return set(top + bottom), n - len(top) - len(bottom)


def _pool(obs) -> _Pool | None:
    """Fail closed on missing, inconsistent or non-player projections."""
    me = obs.get("me")
    if not me or obs.get("audience") in ("judge", "public"):
        return None
    seat = obs.get("seat", me.get("seat"))
    if seat not in (0, 1) or me.get("seat", seat) != seat:
        return None
    start = me.get("startingDeck")
    count, life_count = me.get("deckCount"), me.get("life")
    if (not isinstance(start, dict) or not start or
            any(not isinstance(cid, str) or not cid or type(n) is not int or n <= 0
                for cid, n in start.items()) or
            type(count) is not int or count < 0 or type(life_count) is not int or life_count < 0):
        return None
    try:
        hand = Counter(me["hand"])
        if me.get("handCount", len(me["hand"])) != len(me["hand"]):
            return None
        board = Counter(unit["id"] for unit in me.get("board", ()))
        if stage := me.get("stage"):
            board[stage["id"]] += 1
        # Events are already in trash when scheduled. Pending effects, history
        # and shownHand are references to existing cards, never extra copies.
        trash = Counter(me.get("trash", ()))
        viewed = Counter([me["viewed"]]) if me.get("viewed") else Counter()
        known_life = {}
        for item in me.get("knownLife", ()):
            pos, cid = item["position"], item["id"]
            if (type(pos) is not int or not 1 <= pos <= life_count or
                    known_life.setdefault(pos, cid) != cid):
                return None
        inspected = me.get("inspectedLife")
        if inspected and inspected["seat"] == seat:
            if not life_count or known_life.setdefault(1, inspected["id"]) != inspected["id"]:
                return None
        life = Counter(known_life.values())

        # A search is still inside Draw. A normal look is an ordered prefix;
        # deckSearch instead returns the whole pile sorted by ID, never by draw.
        top = list(me.get("knownTop", ()))
        bottom = list(me.get("knownBottom", ()))  # already in future draw order
        search = me.get("search", ())
        whole = me.get("deckSearch", False)
        if not whole and search:
            shared = min(len(top), len(search))
            if top[:shared] != list(search[:shared]):
                return None
            if len(search) > len(top):
                top = list(search)
        if public := me.get("publicTop"):
            if top and top[0] != public:
                return None
            if not top:
                top = [public]
        if max(len(top), len(bottom)) > count:
            return None
        overlap = len(top) + len(bottom) - count
        if overlap > 0:
            if top[-overlap:] != bottom[:overlap]:
                return None
            bottom = bottom[overlap:]

        remaining = Counter(start)
        for zone in (hand, board, trash, life, viewed):
            remaining.subtract(zone)
        hidden_life = life_count - len(known_life)
        if remaining.total() != count + hidden_life or any(n < 0 for n in remaining.values()):
            return None
        if whole:
            unknown = Counter(search)
            if unknown.total() != count or not unknown <= remaining:
                return None
        else:
            unknown = remaining
        unknown.subtract(top)
        unknown.subtract(bottom)
        if any(n < 0 for n in unknown.values()):
            return None
        return _Pool(start, hand, board, trash, life, viewed, top, bottom,
                     unknown, unknown.total(), count)
    except (KeyError, TypeError, IndexError):
        return None


@lru_cache(maxsize=4096)
def _hit(size: int, copies: int, slots: int) -> float:
    """At least one success, sampling without replacement."""
    if not slots or not copies:
        return 0.0
    if slots == 1:
        return copies / size
    total = comb(size, slots)
    return (total - comb(size - copies, slots)) / total


def hit_probability(obs: dict, card_ids: Iterable[str], n: int) -> float | None:
    """Probability of any target in the first min(n, deckCount) cards."""
    if type(n) is not int or n < 0:
        raise ValueError("n must be a non-negative integer")
    pool = _pool(obs)
    if pool is None:
        return None
    targets = {card_ids} if isinstance(card_ids, str) else set(card_ids)
    fixed, slots = pool.window(n)
    if not fixed.isdisjoint(targets):
        return 1.0
    return _hit(pool.size, sum(pool.unknown[cid] for cid in targets), slots)


def deck_odds(obs: dict) -> dict[str, CardOdds]:
    """One entry per starting main-deck ID, or {} for insufficient evidence."""
    pool = _pool(obs)
    if pool is None:
        return {}
    first, one = pool.window(1)
    five, slots = pool.window(5)
    top, bottom = Counter(pool.top), Counter(pool.bottom)
    return {
        cid: CardOdds(
            pool.unknown[cid],
            1.0 if cid in first else _hit(pool.size, pool.unknown[cid], one),
            1.0 if cid in five else _hit(pool.size, pool.unknown[cid], slots),
            pool.hand[cid], pool.size, top[cid], bottom[cid], pool.life[cid],
            pool.board[cid], pool.trash[cid], pool.viewed[cid],
        )
        for cid in sorted(pool.start)
    }
