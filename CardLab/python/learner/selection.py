"""Decision selection and repetition guards for play and self-play."""
from __future__ import annotations

from hashlib import blake2b
import json

from cardlab import Json


def action_signature(view, move):
    """Visible identity of an action independent of a duplicate hand slot."""
    slot = move.get("hand", -1)
    hand = view["me"].get("hand", ())
    card = hand[slot] if 0 <= slot < len(hand) else None
    return (move["kind"], move.get("source"), move.get("target"), tuple(move.get("targets") or ()),
            card, move.get("amount"), move.get("cost"), tuple(sorted(move.get("donIds") or ())),
            move["key"] if slot < 0 else None)


def copy_groups(view):
    """Store only matching indices. Keep every legal action for replay and sampling."""
    hand = view["me"].get("hand", ())
    if len(hand) == len(set(hand)):
        return ()
    groups = {}
    for i, move in enumerate(view["actions"]):
        if (move["kind"] not in ("play","replace","activate","counter","counterEvent","discard","discardCost",
                                 "deploy","deployPermanent")
                or not 0 <= move.get("hand",-1) < len(hand)
                or move.get("don") and not move.get("donIds")):
            continue
        groups.setdefault(action_signature(view,move), []).append(i)
    return tuple(tuple(g) for g in groups.values() if len(g)>1 and
                 len({view["actions"][i]["hand"] for i in g}) == len(g))


def subset_copy_groups(position, indices):
    """Reindex equivalent moves after selecting a subset in arbitrary order."""
    groups = getattr(position, "copy_groups", ())
    if not groups:
        return ()
    membership = {i:k for k,group in enumerate(groups) for i in group}
    kept = {}
    for new, old in enumerate(indices):
        if old in membership:
            kept.setdefault(membership[old], []).append(new)
    return tuple(tuple(group) for group in kept.values() if len(group)>1)


def preferred(probs, position=None, tried=()):
    """Compare total guard vs hit probability, then pick the payment.

    Only fixed character counters have an exact partition. At the payment
    level, combine exact copies. Sampling from the original distribution
    already has the same group probabilities.
    """
    available = [i for i in range(len(probs)) if i not in tried]
    top = max(available, key=probs.__getitem__)
    facts = getattr(position, "facts", None)
    if getattr(facts,"category",None) == "paidGuard":
        # A free target choice for the last battle-only boost can settle
        # this lethal hit now. Keep explicit plans and stochastic play intact.
        cover = [i for i in available if facts.groups[i]]
        if cover and any(probs[i] > 0 for i in cover):
            return max(cover, key=probs.__getitem__)
        return top
    if getattr(facts,"category",None) == "counter":
        totals = [0., 0.]
        for i in available:
            totals[facts.groups[i]] += float(probs[i])
        guard = int(facts.groups[top]) if totals[0]==totals[1] else int(totals[1]>totals[0])
        available = [i for i in available if facts.groups[i] == guard]
        top = max(available, key=probs.__getitem__)
    copies = getattr(position, "copy_groups", ())
    if not copies:
        return top
    allowed = set(available)
    mass = {}
    for group in copies:
        total = sum(float(probs[i]) for i in group if i in allowed)
        mass.update((i,total) for i in group)
    return max(available, key=lambda i: (mass.get(i,probs[i]), probs[i]))


def ordered(point, probs):
    first = preferred(probs, getattr(point, "position", None))
    return sorted(range(len(probs)), key=lambda i: (i != first, -float(probs[i])))


def _visible(view, moves):
    # Ignore transient action announcements and revision. Include all visible
    # resources, exact instances, available payments and the legal order.
    fields = ("turn", "actor", "phase", "turnOwner", "extraTurns", "me", "other",
              "pending", "battle", "choiceFacts")
    visible = [view.get(k) for k in fields]
    visible.append([(m["key"], m.get("donIds")) for m in moves])
    return visible


def _fingerprint(visible):
    raw = json.dumps(visible, ensure_ascii=False, sort_keys=True, separators=(",", ":"))
    return blake2b(raw.encode(), digest_size=16).digest()


def _window(view, moves):
    return _fingerprint(_visible(view, moves))


class _BranchWindow:
    """A disposable branch receives a fresh read-only snapshot at every step.

    Most windows never recur. Index cheaply and only serialize for a possible
    repeat. The signature still includes the entire original observation,
    including exact DON, payment order, and costs. Never retain the catalog.
    """
    __slots__ = ("visible", "bucket", "signature")

    def __init__(self, view, moves):
        self.visible = _visible(view, moves)
        self.bucket = hash((view["actor"], view["phase"], len(moves),
                            moves[0]["key"], moves[-1]["key"]))
        self.signature = None

    def __hash__(self):
        return self.bucket

    def _key(self):
        if self.signature is None:
            self.signature = _fingerprint(self.visible)
        return self.signature

    def __eq__(self, other):
        if not isinstance(other, _BranchWindow):
            return NotImplemented
        return (self.bucket == other.bucket and self.visible == other.visible
                and self._key() == other._key())


class SamplingGuard:
    """Avoid resampling a cancelled route from the identical main window.

    A route can have several choices. A failed branch closes its parent
    only when every continuation has returned to the starting position.
    The ordinary exploration distribution still applies to all other moves.
    """

    def __init__(self):
        self._path = []
        self._closed = {}
        self._node = None
        self._owner = None
        self._move = None

    def observe(self, view, moves):
        """Return True when the last attempt can be removed from learning."""
        self._node = None
        if not self._path:
            return False
        # A rival response, reveal or other intervening information can change
        # the value of a new attempt even if no card moved permanently.
        events = view.get("events", ())
        if ((view["turn"], view["actor"]) != self._owner
                or view["phase"] not in ("effect", "main")
                or view["me"].get("search") or view["me"].get("inspectedLife")
                or len(events) > 1 or (events and events[0].get("type") != self._move)):
            self._reset()
            return False
        key = _window(view, moves)
        if view["phase"] == "effect":
            # The same effect can be reached from two different choices.
            self._node = (tuple(i for _, i, _ in self._path), key)
            return False
        if ((), key) != self._path[0][0]:
            self._reset()
            return False
        self._node = ((), key)
        for node, index, count in reversed(self._path):
            closed = self._closed.setdefault(node, set())
            closed.add(index)
            if len(closed) < count:
                break
        self._path.clear()
        return True

    def _reset(self):
        self._path.clear()
        self._closed.clear()
        self._node = None
        self._owner = None
        self._move = None

    def exhausted(self, moves):
        return len(self._closed.get(self._node, ())) == len(moves)

    def restrict(self, weights):
        """Mask only exhausted paths, before normalising and recording odds."""
        closed = self._closed.get(self._node)
        if closed and len(closed) < len(weights):
            for i in closed:
                weights[i] = 0.

    def record(self, view, moves, index):
        if view["phase"] == "main":
            if moves[index]["kind"] != "activate":
                self._reset()
                return
            self._owner = view["turn"], view["actor"]
            self._node = ((), _window(view, moves))
        if self._node is not None:
            self._path.append((self._node, index, len(moves)))
            self._move = moves[index]["kind"]


class Selector:
    """Pick the preferred decision, breaking ties in legal action order.

    Some optional effects can return to exactly the same observation. Retrying
    the same choice indefinitely would stall both the web table and evaluations.
    Exclude already tried choices only at that observation in this turn.
    """

    def __init__(self, *, branch=False):
        self._turn = None
        self._window = _BranchWindow if branch else _window
        self._tried: dict[bytes | _BranchWindow, set[int]] = {}
        self._last = None

    def sibling(self, original, chosen):
        """Clone the repetition guard as if the latest action had differed."""
        child = Selector(branch=self._window is _BranchWindow)
        child._turn = self._turn
        child._tried = {key:set(tried) for key,tried in self._tried.items()}
        revision, key, index = self._last
        if index != original:
            raise ValueError("推演分支与当前选择不一致")
        child._tried[key].discard(original)
        child._tried[key].add(chosen)
        child._last = revision, key, chosen
        return child

    def commit(self, view, moves, index):
        """Record an already selected action with the usual loop guard."""
        weights = [0.] * len(moves)
        weights[index] = 1.
        return self.choose(view, moves, weights)

    def choose(self, view: Json, moves: list[Json], probs, position=None) -> int:
        if not moves or len(moves) != len(probs):
            raise ValueError("合法操作和模型输出不一致")
        if len(moves) == 1:
            return 0
        if view["turn"] != self._turn:
            self._tried.clear()
            self._turn = view["turn"]
            self._last = None

        key = self._window(view, moves)
        revision = view["revision"]
        if self._last is not None and self._last[:2] == (revision, key):
            return self._last[2]
        tried = self._tried.setdefault(key, set())
        if len(tried) == len(moves):
            tried.clear()
        index = preferred(probs, position, tried)
        tried.add(index)
        self._last = (revision, key, index)
        return index
