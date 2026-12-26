"""Deterministic practice rotation. Only accepted self-play comparisons count."""
from __future__ import annotations

from collections import Counter, defaultdict, deque
from copy import deepcopy
from hashlib import sha256
import json
import math
import re


VERSION = 1
WINDOW = 512
MIN_ERROR_GAMES = 3
COOLDOWN = 10
MAX_EVENTS = 2000  # The engine's revision limit per game.
_FOCUS = re.compile(r"[A-Za-z][A-Za-z0-9_]{0,47}:[A-Za-z][A-Za-z0-9_]{0,47}")


def _natural(n):
    return type(n) is int and n >= 0


def _rank(history, pairs):
    # Keep counts for the report. Give each source game at most one vote per
    # group so a long battle or repeated decision cannot dominate selection.
    groups = defaultdict(list)
    for deck, rows in history:
        game = defaultdict(Counter)
        for seat, focus, accepted, errors in rows:
            leader = pairs[deck][seat]
            for key in (("leaders", leader), ("matchups", deck, seat), ("decisions", focus)):
                game[key].update(accepted=accepted, errors=errors)
        for key, counts in game.items():
            groups[key].append(counts)
    ranks = {"leaders": [], "matchups": [], "decisions": []}
    for (group, *key), counts in sorted(groups.items()):
        # Shrink sparse rates with three error-free games. This is a priority
        # among verified comparisons, not an estimate of a leader's win rate.
        games = len(counts)
        error_games = sum(x["errors"] > 0 for x in counts)
        score = sum(x["errors"] / x["accepted"] for x in counts) / (games + MIN_ERROR_GAMES)
        row = dict(games=games, error_games=error_games, accepted=sum(x["accepted"] for x in counts),
                   errors=sum(x["errors"] for x in counts), score=score,
                   eligible=error_games >= MIN_ERROR_GAMES and score >= .1)
        if group == "matchups":
            deck, seat = key
            row.update(deck=deck, seat=seat, leader=pairs[deck][seat], vs=pairs[deck][1-seat])
        elif group == "leaders":
            row["leader"] = key[0]
        else:
            row["focus"] = key[0]
        ranks[group].append(row)
    for rows in ranks.values():
        rows.sort(key=lambda r: (r["eligible"], r["score"], r["error_games"]), reverse=True)
    return ranks


class Schedule:
    """Plan each training batch once. Observe one game at a time, even if empty.

    A focus is the phase and the *original favourite's* kind. The caller may
    prioritize matching decision windows, never prescribe an action. Supply
    only training setups, in the same order as the self-play workers.
    """

    def __init__(self, setups, state=None):
        decks = [s["decks"] for s in setups]
        self.pairs = [tuple(d["leader"] for d in pair) for pair in decks]
        if not self.pairs or any(len(pair) != 2 or not all(isinstance(k, str) and k for k in pair)
                                 for pair in self.pairs):
            raise ValueError("补练需要有效的训练对阵")
        self.pool = sha256(json.dumps(decks, sort_keys=True).encode()).hexdigest()
        self.games = self.targeted = self.focused = self.fallback = 0
        self.played = [0] * len(self.pairs)
        self.last_target = [-COOLDOWN] * len(self.pairs)
        # With 260 distinct pairings a 512-game window can never see three
        # unassisted visits to one pairing. Allow at least eight rotations.
        self.history = deque(maxlen=max(WINDOW, 8*len(self.pairs)))
        self._ranks = None
        if state is not None:
            self._restore(state)

    def _restore(self, state):
        if not isinstance(state, dict) or state.get("version") != VERSION or state.get("pool") != self.pool:
            raise ValueError("补练存档的版本、训练对阵或构筑不一致")
        for name in ("games", "targeted", "focused", "fallback"):
            if not _natural(state.get(name)):
                raise ValueError("补练场次无效")
            setattr(self, name, state[name])
        if self.targeted + self.focused + self.fallback > self.games:
            raise ValueError("补练场次超过已安排总数")
        for name in ("played", "last_target"):
            values = state.get(name)
            if not isinstance(values, list) or len(values) != len(self.pairs):
                raise ValueError("补练轮转记录不完整")
            setattr(self, name, values.copy())
        if (not all(map(_natural, self.played)) or sum(self.played) != self.games or
                any(type(i) is not int or not (i == -COOLDOWN or 0 <= i < self.games)
                    for i in self.last_target)):
            raise ValueError("补练轮转位置无效")
        history = state.get("history")
        if not isinstance(history, list) or len(history) > self.history.maxlen:
            raise ValueError("补练证据窗口无效")
        for deck, rows in history:
            self._check_deck(deck)
            total = 0
            for seat, focus, count, wrong in rows:
                if (not _natural(seat) or seat > 1 or not isinstance(focus, str) or not _FOCUS.fullmatch(focus)
                        or not _natural(count) or not count or not _natural(wrong) or wrong > count):
                    raise ValueError("补练证据无效")
                total += count
            if total > MAX_EVENTS:
                raise ValueError("单局补练证据超出范围")
            self.history.append([deck, deepcopy(rows)])

    def _check_deck(self, deck):
        if not _natural(deck) or deck >= len(self.pairs):
            raise ValueError("无效的训练对阵编号")

    def observe(self, deck, events):
        """Record one completed self-play game, ignoring its final result."""
        self._check_deck(deck)
        groups = defaultdict(lambda: [0, 0])
        for i, event in enumerate(events):
            if i >= MAX_EVENTS:
                raise ValueError("单局补练证据超出范围")
            if event.get("accepted") is not True:
                continue
            seat, delta = event.get("seat"), event.get("advantage")
            focus = f"{event.get('phase', '')}:{event.get('kind', '')}"
            if (not _natural(seat) or seat > 1 or not _FOCUS.fullmatch(focus)
                    or not isinstance(delta, (float, int)) or isinstance(delta, bool)
                    or not math.isfinite(delta) or not 0 < abs(delta) <= 1):
                raise ValueError("已采信的比较缺少行动方、决策类型或有效差值")
            # pair[0] is the preferred action, even when exploration actually
            # played another move. A negative verified gap favours pair[1].
            bucket = groups[seat, focus]
            bucket[0] += 1
            bucket[1] += int(delta < 0)
        self.history.append([deck, [[seat, kind, *values] for (seat, kind), values in sorted(groups.items())]])
        self._ranks = None

    def _ranking(self):
        if self._ranks is None:
            self._ranks = _rank(self.history, self.pairs)
        return self._ranks

    def _target(self, ranks, prefer_match):
        if len(self.pairs) < 2:
            return None
        # Alternate specific matchups and practice against varied opponents.
        for group in (("matchups", "leaders") if prefer_match else ("leaders", "matchups")):
            for row in ranks[group]:
                if not row["eligible"]:
                    break
                options = ([row["deck"]] if group == "matchups" else
                           [i for i, pair in enumerate(self.pairs) if row["leader"] in pair])
                available = [i for i in options if self.games - self.last_target[i] >= COOLDOWN]
                if available:
                    return min(available, key=lambda i: (self.played[i], self.last_target[i], i))
        return None

    def plan(self, total, size):
        """Return (setup index, first seat, optional phase:kind) in game order."""
        if not _natural(total) or not _natural(size) or size > 128:
            raise ValueError("训练场次无效或单批超过 128 局")
        if not self.games and total:
            # First use on a legacy checkpoint. Later candidate runs may reset
            # their local total to zero without resetting this lifetime cursor.
            rounds, rest = divmod(total, len(self.pairs))
            self.played = [rounds + int(i < rest) for i in range(len(self.pairs))]
            self.games = total
        ranks = self._ranking()
        focuses = [r["focus"] for r in ranks["decisions"] if r["eligible"]]
        result = []
        self.last_kinds = []
        for _ in range(size):
            slot = self.games % 10
            tag = deck = None
            if slot in (3, 8):
                deck = self._target(ranks, slot == 3)
                if deck is not None:
                    self.last_target[deck] = self.games
                    self.targeted += 1
                else:
                    self.fallback += 1
            elif slot == 6:
                tag = focuses[self.focused % len(focuses)] if focuses else None
                if tag is None:
                    self.fallback += 1
                else:
                    self.focused += 1
            # Record the actual selection. An unfilled practice slot is a normal game.
            self.last_kinds.append("targeted" if deck is not None else "focused" if tag else "regular")
            if deck is None:
                # Focused games use the next regular pairing. Inserting a
                # targeted game must not skip a deck in this rotation.
                deck = (self.games - self.targeted) % len(self.pairs)
            result.append((deck, self.played[deck] % 2, tag))
            self.played[deck] += 1
            self.games += 1
        return result

    def state_dict(self):
        return dict(version=VERSION, pool=self.pool, games=self.games, targeted=self.targeted,
                    focused=self.focused, fallback=self.fallback, played=self.played.copy(),
                    last_target=self.last_target.copy(), history=deepcopy(list(self.history)))

    def summary(self):
        ranks = self._ranking()
        return dict(games=self.games, regular=self.games-self.targeted-self.focused,
                    targeted=self.targeted, focused=self.focused, fallback=self.fallback,
                    window=len(self.history), accepted=sum(x["accepted"] for x in ranks["decisions"]),
                    errors=sum(x["errors"] for x in ranks["decisions"]), **deepcopy(ranks))
