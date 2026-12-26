"""Descriptive card usage for one exact deck list, independent of training.

An observation is a seat with complete card logging. A card's opportunities
are games with a legal hand play or counter, never counts of repeated prompts.
Its usage interval treats those games as independent Bernoulli trials with a
constant usage probability. Shared seeds, mirrors and policy changes can make
that interval optimistic. The display threshold is not a significance test.
"""

from __future__ import annotations

from collections import Counter
from math import sqrt

MIN_AVAILABLE = 20
CARD_NOTE = (
    f"使用分是 AI 在可用对局中实际打出或用于反击的百分比，满 {MIN_AVAILABLE} 局可用才显示。"
    "反击事件可同时计入打出和反击，使用局数只计一次。区间按各局独立估算，仅供参考。"
    "上手和打出时的胜率受对阵、局长和场面影响，不能据此直接决定起手换牌或调整构筑。"
)

_FIELDS = (
    "opening", "opening_wins", "seen", "seen_wins", "playable", "counterable",
    "available", "used", "used_wins", "played", "played_games", "played_wins",
    "countered", "countered_games", "counter_events", "activated",
)


def _interval(used: int, available: int) -> tuple[float, float]:
    """Approximate 95% Wilson interval in percentage points."""
    if not available:
        return 0., 100.
    z = 1.96
    center = used + z * z / 2
    margin = z * sqrt(used * (available - used) / available + z * z / 4)
    scale = 100 / (available + z * z)
    low = (center - margin) * scale if used else 0.
    high = (center + margin) * scale if used < available else 100.
    return low, high


def _note(games: int, counts: Counter, low: float, high: float) -> str:
    n, used = counts["available"], counts["used"]
    if not games:
        return "暂无这套构筑的单卡记录。"
    if not n:
        if counts["seen"]:
            return f"上手 {counts['seen']} 局，未见合法打出或反击机会。"
        if counts["activated"]:
            return f"未记录到上手，场上主动发动过 {counts['activated']} 次。"
        return f"有记录的 {games} 局中都未见上手。"
    if n < MIN_AVAILABLE:
        return f"距显示使用分还差 {MIN_AVAILABLE - n} 局可用记录。"
    if low > 50:
        trend = "多数可用局都会使用"
    elif high < 50:
        trend = "多数可用局没有使用"
    else:
        trend = "使用频率是否超过一半尚不明确"
    if used:
        if not counts["played"]:
            trend += "，目前仅用于反击"
        elif not counts["countered"]:
            trend += "，目前只见直接打出"
        else:
            trend += f"，有 {counts['countered_games']} 局曾用于反击"
    return trend + "。"


class Cards:
    """Accumulate only the cards in the main deck, once per logged seat."""

    def __init__(self, copies: dict[str, int]):
        self.copies = {key: int(n) for key, n in copies.items() if n > 0}
        self.games = 0
        self.counts = {key: Counter() for key in self.copies}

    def add(self, cards: dict[str, dict[str, int]], won: bool) -> None:
        """An empty mapping is a logged game. Skip calling for absent logs."""
        self.games += 1
        for key, row in cards.items():
            if key not in self.counts:
                continue
            counts = self.counts[key]
            played = row.get("played", 0)
            countered = row.get("countered", 0)
            opening = bool(row.get("opening"))
            playable = bool(row.get("playable") or played)
            counterable = bool(row.get("counterable") or countered)
            available = playable or counterable
            # A counter event is both actions but only one game with use.
            used = bool(played or countered)
            seen = bool(row.get("seen") or opening or available)
            counts["opening"] += opening
            counts["opening_wins"] += opening and won
            counts["seen"] += seen
            counts["seen_wins"] += seen and won
            counts["playable"] += playable
            counts["counterable"] += counterable
            counts["available"] += available
            counts["used"] += used
            counts["used_wins"] += used and won
            counts["played"] += played
            counts["played_games"] += bool(played)
            counts["played_wins"] += bool(played) and won
            counts["countered"] += countered
            counts["countered_games"] += bool(countered)
            counts["counter_events"] += row.get("counter_events", 0)
            # Field effects do not imply the card was seen in hand.
            counts["activated"] += row.get("activated", 0)

    def view(self) -> list[dict]:
        result = []
        for key, copies in self.copies.items():
            counts = self.counts[key]
            n = counts["available"]
            usage = 100 * counts["used"] / n if n >= MIN_AVAILABLE else None
            low, high = _interval(counts["used"], n)
            result.append(dict(id=key, copies=copies, games=self.games,
                               **{field: counts[field] for field in _FIELDS},
                               usage=usage, low=low, high=high,
                               note=_note(self.games, counts, low, high)))
        return result
