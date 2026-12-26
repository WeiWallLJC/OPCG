"""Closed-list fallback for a public leader with no published preset."""
from __future__ import annotations

from collections import Counter
from weakref import WeakKeyDictionary, proxy

from cardlab import EngineError
from deckstore import DeckStore, PRESETS
from .belief import observe
from .construction import Builder


# Keep only public inputs per engine. In particular never cache observed
# copies by leader or reuse the opponent setup of another game.
_markets = WeakKeyDictionary()


def _baseline(client, leader):
    if client not in _markets:
        store = DeckStore()
        # Only keys from the shipped market index. Do not enumerate saved
        # player decks, use custom matchup weights, or query a live game.
        pool = {key: store.load(key) for key in PRESETS}
        if not pool:
            return None
        model = Builder(proxy(client), pool, dict.fromkeys(pool, 1))
        _markets[client] = model, {}
    model, baselines = _markets[client]
    if model.catalog.get(leader, {}).get("kind") != "leader":
        return None
    if leader not in baselines:
        # Fit type, cost, counter and copy frequencies to nearby leaders.
        # Builder checks the proposed list against the public rule engine.
        baselines[leader] = tuple(model.build(leader)["cards"])
    return baselines[leader]


def fallback(client, view, history=(), known=None):
    """Return a sorted, legal 50-card hypothesis or abstain.

    The caller supplies one seat's persistent observations, never a deck
    from a match setup. Observed copies are lower bounds, not estimates.
    """
    if known is None:
        known = Counter()
    try:
        if (view.get("actor") != view.get("seat") or not isinstance(known, Counter)
                or any(not isinstance(k, str) or type(n) is not int or n < 1
                       for k, n in known.items())):
            return None
        leader = view["other"]["leader"]["id"]
        if not isinstance(leader, str) or "meta-" + leader.lower() in PRESETS:
            return None
        if not observe(view, history, known=known):
            return None
        cards = _baseline(client, leader)
        if not cards:
            return None
        base = Counter(cards)
        if known <= base:
            return sorted(cards)
        guess = base | known
        # Make room only among unconfirmed copies. Do not impose a generic
        # four-copy cap on evidence; some standard cards have higher limits.
        for _ in range(guess.total() - 50):
            donor = max(base, key=lambda k: guess[k] - known[k])
            if guess[donor] <= known[donor]:
                return None
            guess[donor] -= 1
        result = sorted(guess.elements())
        checked = client.request("deckCheck", deck=dict(leader=leader, cards=result))
        return result if checked["valid"] else None
    except (EngineError, OSError, ValueError, KeyError, TypeError, AttributeError):
        return None
