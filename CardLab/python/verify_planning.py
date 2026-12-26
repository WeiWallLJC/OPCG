"""Offline, paired comparison of two planners on fixed, actor-visible replay positions.

Run from CardLab with python/verify_planning.py [--baseline] [--worlds 8].
Use repeated --replay PATH REV[,REV...] to replace the default panel.
The source replays stay private; only aggregate outcomes and move kinds are exported.
"""
from __future__ import annotations

import argparse
from collections import Counter
from contextlib import suppress
from copy import deepcopy
from functools import partial
import json
from pathlib import Path
from statistics import median
from time import perf_counter
from types import SimpleNamespace
from uuid import uuid4

import numpy as np

from cardlab import Client, ROOT
from learner.belief import rival_deck
from learner.foresight import Planner, LIVE, PRACTICE
from learner.opponent import Opponent
from learner.public_prior import fallback
from learner.search import Point, advance_history
from learner.selection import Selector


# Fixed before comparing policies. Keep all listed decisions, even when the
# market has no prior for the rival or a planner abstains. No win-based filter.
PANEL = (
    ("logs/private/web-20261224T232004Z-*.json", {
        4:"search", 42:"attack", 75:"counter", 35:"rest", 55:"counter", 73:"attack"}),
    ("logs/private/web-20261225T140000Z-*.json", {
        26:"discard", 46:"search", 94:"block", 104:"attack",
        33:"main", 59:"main", 98:"block", 128:"main", 129:"removal"}),
    ("runs/learn-006/最近一局.json", {
        5:"search", 111:"attack", 142:"counter", 152:"return_cost",
        37:"don", 138:"attack", 159:"block", 162:"discard"}),
    ("runs/learn-007/最近一局.json", {
        29:"discard", 89:"search", 130:"don", 181:"block",
        21:"discard", 49:"search", 133:"attack", 215:"don"}),
)


class _Audit:
    """Keep the independent test seeds disjoint from every planner search."""
    def __init__(self, client):
        self.client = client
        self.seeds = set()
        self.sampled = set()

    def _check(self, req):
        if req["op"] == "sampledFork":
            if not req.get("rivalDeck") or req.get("assumeDecks"):
                raise ValueError("复验只接受闭牌表推测")
            self.seeds.add(req["seed"])
            self.sampled.add(req["to"])
        elif req["op"] == "fork":
            if req["game"] not in self.sampled:
                raise ValueError("不能复制原局的隐藏信息")
            self.sampled.add(req["to"])
        elif req["op"] == "drop":
            self.sampled.discard(req["game"])

    def batch(self, requests):
        requests = list(requests)
        for req in requests:
            self._check(req)
        return self.client.batch(requests)

    def request(self, op, **kwargs):
        self._check(dict(op=op, **kwargs))
        return self.client.request(op, **kwargs)


def _seeds(source, revision, count, excluded):
    rng = np.random.default_rng([0xB51D7, source, revision])
    seeds = []
    while len(seeds) < count:
        seed = int(rng.integers(1, 2**31-1))
        if seed not in excluded and seed not in seeds:
            seeds.append(seed)
    return seeds


def _holdout_seeds(source, revision, count, excluded):
    # CLI subsets can renumber a replay. Exclude every source number in
    # the fixed panel as well as the current one and all online trials.
    used = set(excluded)
    for j in {*range(len(PANEL)), source}:
        used.update(_seeds(j, revision, 60, excluded))
    return _seeds(0x524636, revision, count, used)


def _visible(history, actor):
    mine = history[actor]
    public = [e for e in mine if e.get("audience", -1) < 0]
    return (public, mine) if actor else (mine, public)


def _positions(client, path, revisions):
    """Use the engine's validated replay, exposing only one actor's view per step."""
    replay = json.loads(path.read_text(encoding="utf-8-sig"))
    game = "panel"
    end = client.load(game, replay)["revision"]
    if not all(0 <= r < end for r in revisions):
        raise ValueError(f"局面编号超出复盘范围 {path.name}")
    views = []
    for high in range(end, 0, -40):
        commands = [cmd for r in range(high-1, max(-1, high-41), -1) for cmd in (
            dict(op="undo", game=game, count=1),
            dict(op="decision", game=game, compact=r not in revisions))]
        views.extend(client.batch(commands)[1::2])
    client.drop(game)
    client.load(game, replay)
    history = ([], [])
    contexts, selected = ([], []), {}
    for v in reversed(views):
        actor = v["actor"]
        if actor != v["seat"] or v["other"].get("hand") is not None:
            raise ValueError("复盘没有提供独立行动者视角")
        visible = _visible(history, actor)
        if v["revision"] in revisions:
            point = Point.make(game, v, visible, v["cards"])
            selected[v["revision"]] = (point, contexts[actor].copy())
        contexts[actor].append(SimpleNamespace(view=v, history=visible, moves=v["actions"]))
        history = advance_history(history, v)
    try:
        cursor = end
        for rev in sorted(selected, reverse=True):
            client.undo(game, cursor-rev)
            cursor = rev
            yield selected[rev]
    finally:
        client.drop(game)


def _decide(client, point, history, prior, predict, horizon, generic):
    planner = Planner(client, horizon, generic=generic)
    for prev in history:
        planner.notice(prev)
    planner.notice(point)
    start = perf_counter()
    advice = planner.think(point, prior.copy(), predict)
    elapsed = perf_counter()-start
    chosen = Selector().choose(point.view, point.moves, advice.scores)
    report = advice.report
    tree = report.get("tree") or {}
    fields = ("branches", "depth", "changed", "reason")
    stats = dict(index=int(chosen), kind=point.moves[chosen]["kind"], status=report["status"],
                 seconds=round(elapsed, 4), branches=report.get("branches", 0),
                 tree={k:tree[k] for k in fields if k in tree})
    if stats["kind"] in ("attack", "block", "attach", "select", "activate"):
        units = {u["uid"]:u["id"] for side in (point.view["me"], point.view["other"])
                 for u in (side["leader"], *side["board"])}
        for field in ("source", "target"):
            uid = point.moves[chosen].get(field)
            if uid in units:
                stats[field] = units[uid]
    cursor = getattr(planner, "_cursor", None)
    return planner, stats, cursor if cursor and not cursor.done else None


def _score(pairs, actor):
    counts = dict(new_only=0, old_only=0, both_win=0, both_lose=0, unresolved=0)
    for old, new in pairs:
        if old not in (0, 1) or new not in (0, 1):
            counts["unresolved"] += 1
        elif old == new:
            counts["both_win" if old == actor else "both_lose"] += 1
        else:
            counts["new_only" if new == actor else "old_only"] += 1
    return counts


def _rollout(client, point, choices, cursors, seeds, rival, catalog, predict):
    """A fresh sampled world per pair. Follow only the bound route, then greedy."""
    v = point.view
    actor = v["actor"]
    names = [f"check_{i}" for i in range(len(seeds)*2)]
    routes = [deepcopy(cursors[i%2]) for i in range(len(names))]
    selectors = [Selector() for _ in names]
    histories = [advance_history(point.history, v) for _ in names]
    actions = [point.step(selectors[i].commit(v, point.moves, choices[i%2]), name)
               for i, name in enumerate(names)]
    winners = [None] * len(names)
    different = set()
    cancelled = 0
    try:
        client.batch([dict(op="sampledFork", game=point.game, to=name, seat=actor,
                           revision=v["revision"], seed=seeds[i//2], rivalDeck=rival)
                      for i, name in enumerate(names)])
        pending = dict(enumerate(actions))
        while pending:
            for i, cmd in pending.items():
                if i%2 == 0 and i+1 in pending:
                    other = pending[i+1]
                    if (cmd["key"], cmd.get("donIds")) != (other["key"], other.get("donIds")):
                        different.add(i//2)
            replies = client.batch(list(pending.values()))
            points, needs = {}, []
            for i, view in zip(pending, replies, strict=True):
                if view["actor"] == -1:
                    winners[i] = view["winner"]
                elif view["revision"] < 2000:
                    p = points[i] = Point.make(names[i], view, histories[i], catalog)
                    if len(p.moves) > 1:
                        needs.append(i)
            scores = dict(zip(needs, predict([points[i].position for i in needs]), strict=True))
            pending = {}
            for i, p in points.items():
                probs = scores[i][0] if i in scores else (1.,)
                route = routes[i]
                index = None
                if p.view["actor"] == actor and route and not route.done:
                    index = route.choose(p.view, p.moves, probs)
                if index is None:
                    index = selectors[i].choose(p.view, p.moves, probs)
                else:
                    actual = selectors[i].commit(p.view, p.moves, index)
                    if actual != index:
                        route.cancel()
                        cancelled += 1
                    index = actual
                histories[i] = advance_history(histories[i], p.view)
                pending[i] = p.step(index)
    finally:
        with suppress(Exception):
            client.batch([dict(op="drop", game=name) for name in names])
    # Bound prefixes can be different while every actual decision stays the
    # same. Those controls do not contribute wins to either planner.
    result = _score(((winners[2*i], winners[2*i+1]) for i in different), actor)
    return dict(result, worlds=len(seeds), diverged=len(different), repeat_cancelled=cancelled)


def _case(client, point, history, source, category, predict, horizon, worlds, baseline, holdout=False):
    v = point.view
    row = dict(source=source, revision=v["revision"], category=category or v["phase"],
               leader=v["me"]["leader"]["id"], rival=v["other"]["leader"]["id"],
               actor=v["actor"], turn=v["turn"], phase=v["phase"], legal=len(point.moves),
               observation=point.information_key()[1].hex())
    if len(point.moves) < 2:
        return dict(row, skip="forced")
    audit = _Audit(client)
    prior = predict([point.position])[0][0]
    planner, row["old"], old = _decide(audit, point, history, prior, predict, horizon, False)
    if baseline:
        return row
    _, row["new"], new = _decide(audit, point, history, prior, predict, horizon, True)
    choices = row["old"]["index"], row["new"]["index"]
    row["changed"] = choices[0] != choices[1]
    if not row["changed"] and old is None and new is None:
        return row
    known = planner._known[v["actor"]].copy()
    rival = rival_deck(v, point.history[v["actor"]], known=known)
    if rival is None:
        rival = fallback(audit, v, point.history[v["actor"]], known)
    catalog = planner._catalog(v, rival) if rival else None
    if not catalog:
        return dict(row, skip="unavailable_prior")
    sample = _holdout_seeds if holdout else _seeds
    seeds = sample(source, v["revision"], worlds, audit.seeds)
    row["test"] = _rollout(client, point, choices, (old, new), seeds, rival, catalog, predict)
    return row


def _panel(requests):
    if not requests:
        return PANEL
    selected = {}
    for path, raw in requests:
        revisions = raw.split(",")
        if not all(i.isascii() and i.isdigit() for i in revisions):
            raise ValueError("请输入逗号分隔的复盘操作序号")
        selected.setdefault(Path(path).resolve(strict=True), {}).update({int(i):None for i in revisions})
    return tuple(selected.items())


def verify(client, predict, *, horizon=LIVE, worlds=8, baseline=False, panel=PANEL, holdout=False):
    if not 1 <= worlds <= 60:
        raise ValueError("复验每处需要 1 到 60 组")
    rows = []
    for source, (pattern, revisions) in enumerate(panel):
        paths = [Path(pattern)] if Path(pattern).is_absolute() else sorted(ROOT.glob(pattern))
        if len(paths) != 1 or not paths[0].is_file():
            raise ValueError(f"需要唯一的本地复盘 {pattern}")
        for point, history in _positions(client, paths[0], revisions):
            row = _case(client, point, history, source, revisions[point.view["revision"]],
                        predict, horizon, worlds, baseline, holdout)
            rows.append(row)
            print(f"{len(rows)} {row['leader']} r{row['revision']} {row['category']} "
                  f"{row.get('old', {}).get('kind')} → {row.get('new', {}).get('kind')} "
                  f"{row.get('test', row.get('skip', ''))}", flush=True)
    return rows


def _coverage(rows):
    trees = [r["new"]["tree"] for r in rows if r.get("new", {}).get("tree")]
    return dict(positions=len(rows), searched=len(trees),
                branched=sum(t.get("branches", 0) > 0 for t in trees),
                extra_branches=sum(t.get("branches", 0) for t in trees),
                max_depth=max((t.get("depth", 0) for t in trees), default=0),
                root_changes=sum(bool(r.get("changed")) for r in rows),
                divergent_positions=sum(bool(r.get("test", {}).get("diverged")) for r in rows))


def _performance(rows, key):
    entries = [r[key] for r in rows if key in r]
    times = [r["seconds"] for r in entries if r["status"] == "compared"]
    return dict(status=dict(Counter(r["status"] for r in entries)),
                seconds=round(sum(r["seconds"] for r in entries), 3),
                median_seconds=round(median(times), 3) if times else None,
                max_seconds=max(times, default=None))


def summarize(rows):
    tests = Counter()
    for row in rows:
        tests.update(row.get("test", {}))
    tested = [r for r in rows if r.get("new", r.get("old", {})).get("status") == "compared"]
    categories = Counter(r["category"] for r in rows)
    return dict(**_coverage(rows), leaders=len({r["leader"] for r in rows}),
                compared_leaders=len({r["leader"] for r in tested}),
                categories=dict(categories),
                by_category={key:_coverage([r for r in rows if r["category"] == key])
                             for key in categories},
                tested_positions=sum("test" in r for r in rows),
                old_wins=tests["old_only"] + tests["both_win"],
                new_wins=tests["new_only"] + tests["both_win"],
                pairs=dict(tests), old=_performance(rows, "old"), new=_performance(rows, "new"))


def main():
    import torch
    from learner.model import infer
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--worlds", type=int, default=8)
    parser.add_argument("--baseline", action="store_true")
    parser.add_argument("--holdout", action="store_true",
                        help="用另一批暗牌复核改选，排除固定面板和出手前已用的抽样")
    parser.add_argument("--practice", action="store_true")
    parser.add_argument("--replay", nargs=2, action="append", metavar=("PATH", "REVISIONS"),
                        help="本地裁判复盘和逗号分隔的操作序号，可以重复传入，默认使用固定面板")
    args = parser.parse_args()
    panel = _panel(args.replay)
    torch.set_num_threads(1)
    model = Opponent(ROOT, "learn-007")
    start = perf_counter()
    horizon = PRACTICE if args.practice else LIVE
    with Client(timeout=90) as client:
        rows = verify(client, partial(infer, model.net), horizon=horizon,
                      worlds=args.worlds, baseline=args.baseline, panel=panel, holdout=args.holdout)
    report = dict(model=model.model_id, seconds=round(perf_counter()-start, 3),
                  baseline=args.baseline, holdout=args.holdout, horizon=vars(horizon), requested_worlds=args.worlds,
                  limitations=[
                      "固定复盘中的不同决策可能互相关联，不代表完整环境或真人对战胜率。",
                      "仅对首选不同或有后续计划的局面另行抽样，双方均依据各自视角使用固定贪心策略。",
                      "对手构筑是假设，未完成的配对不计胜负，不能用短期估值替代终局。"],
                  sources=[src.name if isinstance(src, Path) else src for src, _ in panel],
                  totals=summarize(rows), rows=rows)
    dest = ROOT / "obj" / f"planning-{uuid4().hex[:10]}.json"
    dest.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(dest, report["totals"], report["seconds"])


if __name__ == "__main__":
    main()
