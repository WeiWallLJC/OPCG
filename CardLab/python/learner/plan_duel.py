"""Compare adaptive and full planning on fresh, paired training-deck shuffles."""
from __future__ import annotations

import torch

from .arena import Episode


# Self-play and promotion end at 2 billion, regression ends before this
# lane, and the earlier paired probes start at 2,020,000,000.
_START = 2_018_000_000
_SIZE = 2_020_000_000 - _START


def _plan(seed, offset, pairs, decks):
    if (type(seed) is not int or not 0 <= seed < 2**31 or not decks
            or type(offset) is not int or offset < 0 or type(pairs) is not int
            or pairs < 1 or offset + pairs > _SIZE):
        raise ValueError("自适应推演对照的种子、牌组或换边组数无效")
    # Resume by absolute pair index. Each pass covers all matchups and the
    # next pass reverses the starting player for every matchup.
    rows = []
    for i in range(offset, offset + pairs):
        lap, slot = divmod(i, decks)
        shuffle = _START + (seed * 104729 + i) % _SIZE
        rows.append(((seed + slot) % decks, shuffle, (slot + lap) % 2))
    return rows


def _counts(rows):
    won = sum(r["leftWon"] and r["rightWon"] for r in rows)
    split = sum(r["leftWon"] != r["rightWon"] for r in rows)
    return dict(pairs=len(rows), wins=2*won + split, sweep=won,
                split=split, swept=len(rows) - won - split)


def compare(execute, setups, weights, seed, offset, pairs, budget):
    """Swap the adaptive seat, preserving the deal, first player and weights.

    Pass only the self-play setups. This is a separate diagnostic, never a
    promotion test or source of policy updates. Keep the full pair whenever
    either game actually skipped a planning window, including its control.
    """
    if (weights is None or not budget.greedy or budget.learner_seat is not None
            or budget.plan_per_seat <= 0 or budget.pacing is None):
        raise ValueError("推演对照需要同一份冻结模型和已启用的自适应推演")
    plan = _plan(seed, offset, pairs, len(setups))
    jobs = [(setups[deck], [Episode(shuffle, first, seat) for seat in (0, 1)],
             weights, weights, budget, False) for deck, shuffle, first in plan]
    rows = []
    # A single-process executor can initialize an additional CPU controller
    # in the caller. Restore the caller's torch RNG even if a job fails.
    with torch.random.fork_rng(devices=[]):
        for (deck, shuffle, first), games in zip(plan, execute(jobs), strict=True):
            if len(games) != 2:
                raise RuntimeError("推演对照缺少换边对局")
            skipped = steps = 0
            for seat, g in enumerate(games):
                if ((g.seed, g.first, g.candidate) != (shuffle, first, seat)
                        or type(g.final.get("winner")) is not int or g.final["winner"] not in (0, 1)):
                    raise RuntimeError("推演对照的发牌、先手、席位或胜负不匹配")
                count = g.counts.get("pace_skipped", 0)
                if type(count) is not int or count < 0:
                    raise RuntimeError("推演对照的跳过次数无效")
                skipped += count
                steps += g.counts.get("plan_steps", 0)
            rows.append(dict(pair=deck, seed=shuffle, first=first, skipped=skipped, steps=steps,
                             leftWon=games[0].final["winner"] == 0,
                             rightWon=games[1].final["winner"] == 1))
    active = _counts([r for r in rows if r["skipped"]])
    return {**_counts(rows), **{"active_" + k: v for k, v in active.items()},
            "offset": offset, "skipped": sum(r["skipped"] for r in rows),
            "steps": sum(r["steps"] for r in rows), "matchups": rows}
