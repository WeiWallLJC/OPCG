"""Paired evaluation on a fixed deck against frozen, held-out rivals."""
from math import comb

from .arena import Budget, Episode


def _summary(rows):
    gained = sum(r["after"] and not r["before"] for r in rows)
    lost = sum(r["before"] and not r["after"] for r in rows)
    # Exact one-sided McNemar test. Unchanged wins/losses are concordant pairs.
    n = gained + lost
    p = sum(comb(n, k) for k in range(gained, n + 1)) / 2**n
    return dict(pairs=len(rows), first=sum(r["first"] == 0 for r in rows),
                before_wins=sum(r["before"] for r in rows),
                after_wins=sum(r["after"] for r in rows),
                gained=gained, lost=lost, tied=len(rows) - n, p=p)


def _result(rows, leader, rivals):
    result = _summary(rows)
    supported = len(rows) >= 20 and result["gained"] > result["lost"] and result["p"] <= .05
    result.update(leader=leader, supported=supported,
                  verdict="在本次专项评测中有提升" if supported else "提升证据不足",
                  by_rival={r: _summary([x for x in rows if x["rival"] == r]) for r in rivals},
                  matchups=rows)
    return result


def evaluate(execute, setups, policy, reference, seed, pairs=65, *, start=None):
    """Replay each deal once per left-seat policy. The rival always uses reference."""
    from train import game_seed

    if not setups or pairs < len(setups) or reference is None:
        raise ValueError("专项评测需要冻结对手，并且每个对手至少有一对牌序")
    left = setups[0]["decks"][0]
    rivals = [s["decks"][1]["leader"] for s in setups]
    if (any(s["decks"][0] != left for s in setups) or left["leader"] in rivals
            or len(set(rivals)) != len(rivals)):
        raise ValueError("专项评测需要固定左侧套牌，右侧应为不同的其他领袖")

    budget = Budget(rate=0, greedy=True, plan_per_seat=0)
    baselines = (reference,) if start is None else (reference, start)
    jobs, batches = [], []
    for j, setup in enumerate(setups):
        keys = [(game_seed(seed, i, True), (j + i // len(setups)) % 2)
                for i in range(j, pairs, len(setups))]
        for offset in range(0, len(keys), 16):
            batch = keys[offset:offset + 16]
            batches.append((rivals[j], batch))
            for weights in (*baselines, policy):
                games = [Episode(shuffle, first, candidate=0) for shuffle, first in batch]
                jobs.append((setup, games, weights, reference, budget, False))

    results = iter(execute(jobs))
    comparisons = [[] for _ in baselines]
    # Each group contains all baselines, then the one shared final result.
    for (rival, batch), *group in zip(batches, *([results] * (len(baselines) + 1)), strict=True):
        for (shuffle, first), *games in zip(batch, *group, strict=True):
            for game in games:
                if ((game.seed, game.first, game.candidate) != (shuffle, first, 0)
                        or game.final.get("winner") not in (0, 1)):
                    raise RuntimeError("专项评测对局未配对或缺少胜负结果")
            after_won = games[-1].final["winner"] == 0
            for rows, base in zip(comparisons, games[:-1], strict=True):
                rows.append(dict(rival=rival, seed=shuffle, first=first,
                                 before=base.final["winner"] == 0, after=after_won))

    result = _result(comparisons[0], left["leader"], rivals)
    if start is not None:
        result["start_evaluation"] = _result(comparisons[1], left["leader"], rivals)
    return result
