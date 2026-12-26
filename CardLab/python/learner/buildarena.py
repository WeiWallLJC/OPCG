"""Paired deck experiments with one frozen, verified controller on both seats."""
from __future__ import annotations

import atexit
from collections import Counter
from concurrent.futures import ProcessPoolExecutor
from contextlib import ExitStack, suppress
from functools import partial
from math import ceil
import multiprocessing
from pathlib import Path

from cardlab import ROOT, BatchError, Client
from deckstore import _ids
from .opponent import Opponent, is_verified


def _deck(data):
    deck = _ids(data)
    if len(deck["cards"]) != 50:
        raise ValueError("构筑实测需要 50 张主牌")
    return deck["leader"], tuple(deck["cards"])


def _align(original, trial):
    """Preserve shared slots even when the editor has regrouped identical cards."""
    leader, before = original
    if trial[0] != leader:
        raise ValueError("比较构筑时不能更换领袖")
    after = trial[1]
    changed = [i for i, cid in enumerate(before) if cid != after[i]]
    remaining = Counter(after[i] for i in changed)
    result, holes = list(before), []
    for i in changed:
        if remaining[before[i]]:
            remaining[before[i]] -= 1
        else:
            holes.append(i)
    # Keep explicitly edited positions where possible, including repeated IDs.
    for i in holes:
        if remaining[after[i]]:
            result[i] = after[i]
            remaining[after[i]] -= 1
    empty = (i for i in holes if result[i] == before[i])
    for i, cid in zip(empty, remaining.elements(), strict=True):
        result[i] = cid
    return leader, tuple(result)


def _batch(client, predict, limit, games):
    """Batch different matchups for inference while retaining per-table observations."""
    from .foresight import Planner, PRACTICE
    from .search import Point, advance_history
    from .selection import Selector, preferred

    def ids(deck):
        return dict(leader=deck[0], cards=list(deck[1]))

    pairs = list(dict.fromkeys((left, right) for left, right, _, _ in games))
    setups = client.batch([dict(op="deckSetup", left=ids(left), right=ids(right))
                           for left, right in pairs])
    tables = {pair: (setup, {c["id"]: c for c in setup["cards"]})
              for pair, setup in zip(pairs, setups, strict=True)}
    names = [f"build_{i}" for i in range(len(games))]
    histories = [([], []) for _ in games]
    selectors = [Selector() for _ in games]
    planners = [Planner(client, PRACTICE, free_tables=128-len(games)) for _ in games] if limit else None
    results = [None] * len(games)
    try:
        client.batch([dict(op="new", game=name, setup=tables[left, right][0], seed=seed, first=first)
                      for name, (left, right, seed, first) in zip(names, games, strict=True)])
        live = dict(enumerate(client.batch([dict(op="decision", game=n, compact=True) for n in names])))
        while live:
            points = {}
            for i, view in live.items():
                if view["revision"] >= 2000:
                    raise RuntimeError(f"构筑实测未完成，种子 {games[i][2]}")
                points[i] = Point.make(names[i], view, histories[i], tables[games[i][:2]][1])
                if planners:
                    planners[i].notice(points[i])
            choices = [i for i, p in points.items() if len(p.moves) > 1]
            predictions = predict([points[i].position for i in choices]) if choices else []
            indices = {}
            for i, (prior, _) in zip(choices, predictions, strict=True):
                p = points[i]
                if planners and planners[i].scheduled(p, prior, limit):
                    prior = planners[i].think(p, prior, predict).scores
                indices[i] = selectors[i].choose(p.view, p.moves, prior, p.position)
                if planners and indices[i] != preferred(prior, p.position):
                    planners[i].cancel_route()
            replies = client.batch([p.step(indices.get(i, 0)) for i, p in points.items()])
            live = {}
            for (i, p), view in zip(points.items(), replies, strict=True):
                if view["actor"] != -1:
                    histories[i] = advance_history(histories[i], p.view)
                    live[i] = view
                elif view["winner"] in (0, 1):
                    results[i] = (view["winner"] == 0, view["turn"])
                else:
                    raise RuntimeError("构筑实测没有分出胜负")
        return results
    finally:
        with suppress(Exception):
            client.batch([dict(op="drop", game=name) for name in names])


def _controller(model):
    from .model import infer
    return partial(infer, Opponent(ROOT, model).net)


def _run(client, predict, limit, games):
    try:
        return _batch(client, predict, limit, games)
    except BatchError as exc:
        # Engine exceptions carry custom constructors and cannot cross a process pool.
        raise RuntimeError("构筑实测失败，" + str(next(iter(exc.failures.values())))) from None


def _init_worker(model, limit):
    global _runner
    import torch
    torch.set_num_threads(1)
    client = Client(timeout=90)
    atexit.register(client.close)
    _runner = partial(_run, client, _controller(model), limit)


def _work(games):
    return _runner(games)


class BuildArena:
    """One independent simulation service per worker. No replay or optimizer state."""

    def __init__(self, model: str, workers: int = 2, plan: int = 0):
        if type(workers) is not int or workers < 1 or type(plan) is not int or plan < 0:
            raise ValueError("并行数必须为正整数，推演次数不能为负")
        self.model, self.workers, self.plan = model, workers, plan
        self._execute = None

    def __enter__(self):
        if self._execute is not None:
            raise RuntimeError("构筑实测已启动")
        if (not isinstance(self.model, str) or Path(self.model).name != self.model
                or not is_verified(ROOT / "runs" / self.model)):
            raise ValueError("构筑实测需要已验收的正式模型")
        with ExitStack() as stack:
            if self.workers == 1:
                import torch
                stack.callback(torch.set_num_threads, torch.get_num_threads())
                torch.set_num_threads(1)
                with torch.random.fork_rng(devices=[]):
                    predict = _controller(self.model)
                client = stack.enter_context(Client(timeout=90))
                self._execute = partial(map, partial(_run, client, predict, self.plan))
            else:
                pool = stack.enter_context(ProcessPoolExecutor(
                    max_workers=self.workers, mp_context=multiprocessing.get_context("spawn"),
                    initializer=_init_worker, initargs=(self.model, self.plan)))
                self._execute = partial(pool.map, _work)
            self._stack = stack.pop_all()
        return self

    def __exit__(self, *_):
        self._execute = None
        self._stack.close()

    def compare(self, original: dict, trial: dict, opponents: dict[str, dict],
                plan: list[tuple[str, int, int]]) -> list[dict]:
        return self.screen(original, [trial], opponents, plan)[0]

    def screen(self, original: dict, trials: list[dict], opponents: dict[str, dict],
               plan: list[tuple[str, int, int]]) -> list[list[dict]]:
        if self._execute is None:
            raise RuntimeError("请在构筑实测上下文中运行")
        base = _deck(original)
        variants = [base, *(_align(base, _deck(t)) for t in trials)]
        rivals = {}
        for key, seed, first in plan:
            if key not in opponents:
                raise ValueError(f"缺少实测对手 {key}")
            if type(first) is not int or first not in (0, 1) or type(seed) is not int or not 0 <= seed < 2**31:
                raise ValueError("实测先后手或随机种子无效")
            if key not in rivals:
                rivals[key] = _deck(opponents[key])
        if not plan or not trials:
            return [[] for _ in trials]
        # Contiguous groups share the opponent, shuffle and turn order. There is
        # exactly one baseline per request row, independent of the number of edits.
        games = [(deck, rivals[key], seed, first)
                 for key, seed, first in plan for deck in variants]
        size = min(32, ceil(len(games) / self.workers))
        jobs = (games[i:i + size] for i in range(0, len(games), size))
        outcomes = [row for batch in self._execute(jobs) for row in batch]
        results = [[] for _ in trials]
        for i in range(0, len(games), len(variants)):
            won, turns = outcomes[i]
            for j, rows in enumerate(results, 1):
                trial_won, trial_turns = outcomes[i+j]
                rows.append(dict(base=won, trial=trial_won, base_turns=turns, trial_turns=trial_turns))
        return results
