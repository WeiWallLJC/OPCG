"""A rival deck hypothesis from one player's visible information.

Use a public market list as a prior, never the match's joint catalogue. The
referee checks the hypothesis, fixes all known locations and samples the rest.
No inference here identifies the contents or the order of a hidden zone.
"""
from __future__ import annotations

from collections import Counter
from functools import lru_cache

from deckstore import DeckStore, PRESETS


# In these public events the seat owns the card. Other events may describe a
# target, a reference or a leader. In particular don't parse human-readable text.
_PUBLIC_CARDS = frozenset({
    "play", "replace", "enter", "show", "showTop", "knownDraw", "found",
    "showLife", "trashLife", "lifeToBottom", "discard", "mill", "banish",
    "returnToDeck", "returned", "bottomDone", "counter", "counterEvent", "trigger",
})


@lru_cache(maxsize=64)
def _prior(leader):
    key = "meta-" + leader.lower()
    if key not in PRESETS:
        return None  # Never fall through to loading a user deck.
    row = DeckStore().load(key)
    if row["leader"] != leader or len(row["cards"]) != 50:
        return None
    cards = tuple(sorted(row["cards"]))
    return cards, Counter(cards)


def matches_prior(leader, proposed):
    """An off-list reveal must not inherit trust from the standard public list."""
    base = _prior(leader)
    return base is not None and tuple(proposed) == base[0]


def _revealed(view, history):
    """Lower bounds on copies, counting disjoint positions only once."""
    other = view["other"]
    seat, leader = other["seat"], other["leader"]["id"]
    known = Counter(other.get("trash", ()))
    known.update(u["id"] for u in other.get("board", ()))
    if stage := other.get("stage"):
        known[stage["id"]] += 1
    shown = other.get("shownHand") or ()
    if len(shown) > other.get("handCount", 50):
        return None
    known.update(shown)
    # The public trigger is already out of Life and not yet in hand or trash.
    if other.get("viewedPublic") and other.get("viewed"):
        known[other["viewed"]] += 1

    life = {}
    for item in other.get("knownLife", ()):
        n, card = item["position"], item["id"]
        if type(n) is not int or not 1 <= n <= other.get("life", 50) or life.setdefault(n, card) != card:
            return None
    inspected = view["me"].get("inspectedLife")
    if inspected and inspected["seat"] == seat:
        if not other.get("life", 50) or life.setdefault(1, inspected["id"]) != inspected["id"]:
            return None
    known.update(life.values())

    # Only the viewer's top-card peek and a public top are exposed on the
    # opponent. Known bottom, private look and search belong to the opponent.
    top = other.get("knownTop") or ()
    if public := other.get("publicTop"):
        if top and top[0] != public:
            return None
        top = top or (public,)
    if len(top) > other.get("deckCount", 50):
        return None
    known.update(top)

    # A revealed card might have moved repeatedly. Neither events nor effect
    # references establish an extra copy beyond the current visible locations.
    if len(history) == 2 and all(isinstance(events, (list, tuple)) for events in history):
        history = history[view["seat"]]
    for events in (history, view.get("events", ())):
        for e in events:
            if (e.get("audience", -1) == -1 and e.get("seat") == seat
                    and e.get("type") in _PUBLIC_CARDS and (cid := e.get("card")) and cid != leader):
                known.setdefault(cid, 1)
    for pending in view.get("pending", ()):
        if pending["seat"] == seat and pending["id"] != leader:
            known.setdefault(pending["id"], 1)
    return known


def observe(view, history=(), *, known: Counter) -> bool:
    """Accumulate max simultaneous copies; supply a fresh Counter per game and seat.

    Keep the perspective tag outside the counts. Never merge two players'
    evidence (even in a mirror match), or reflexively count a card twice
    because it moved from a shown hand to the board and then the trash.
    """
    try:
        seat = view["seat"]
        if (not isinstance(known, Counter) or type(seat) is not int or seat not in (0, 1)
                or view.get("audience") in ("public", "judge")
                or view["me"]["seat"] != seat or view["other"]["seat"] != 1-seat):
            return False
        leader = view["other"]["leader"]["id"]
        perspective = (seat, leader)
        if (not isinstance(leader, str) or not leader or
                getattr(known, "_cardlab_viewer", perspective) != perspective):
            return False
        seen = _revealed(view, history)
        if (seen is None or leader in seen or
                any(not isinstance(k, str) or not k for k in seen)):
            return False
        if known.total() + sum(max(0, n - known[k]) for k,n in seen.items()) > 50:
            return False
        known._cardlab_viewer = perspective
        known |= seen
        return True
    except (KeyError, TypeError, ValueError, AttributeError):
        return False


def rival_deck(view, history=(), *, known: Counter | None = None) -> list[str] | None:
    """Return a plausible 50-card multiset in canonical order, or abstain.

    The only supported prior is the local popular list for the public leader.
    If a new ID or extra copies are shown, retain every observed floor and
    remove just enough unobserved copies to make room. Card-specific legality
    including exceptions to the four-copy limit is checked by the referee.
    """
    if known is None:
        known = Counter()
    if view.get("actor") != view.get("seat") or not observe(view, history, known=known):
        return None
    prior = _prior(view["other"]["leader"]["id"])
    if prior is None:
        return None
    cards, base = prior
    if known <= base:
        return list(cards)
    guess = base | known
    for _ in range(guess.total() - 50):
        # Trim the largest pool of unconfirmed duplicates first. Ties use
        # canonical prior order, independent of which evidence arrived first.
        donor = max(base, key=lambda k: guess[k] - known[k])
        guess[donor] -= 1
    return sorted(guess.elements())
