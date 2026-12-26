"""Read-only regression diagnostics for a local CardLab replay.

Each row conditions on the recorded prefix, even if a new policy would have
deviated earlier. The recording is validated by the simulator. Its judge
fields, future actions, and results are never inputs to a prediction.
"""
from __future__ import annotations

from contextlib import contextmanager
from uuid import uuid4

import numpy as np

from cardlab import Client, Json
from .model import Network, infer
from .search import Point, advance_history, alternatives


@contextmanager
def _cursor(client, replay):
    name = "review_" + uuid4().hex
    status = client.load(name, replay)
    try:
        yield name, status
    finally:
        client.drop(name)


def _history(previous, view):
    # On the other player's turn the live controller receives the acting
    # player's view. Only public events survive that intersection.
    if view["actor"] != view["seat"]:
        view = {"events": [e for e in view["events"] if e.get("audience", -1) < 0]}
    return advance_history(previous, view)


def _chosen(point, decision, moves=None):
    # alternatives() collapses interchangeable physical DON payments. Preserve
    # different hosts, zones and frozen status, including split payments.
    groups = {d["uid"]: (d["zone"], d["target"], bool(d.get("frozen")))
              for side in ("me", "other") for d in point.view[side].get("don", ())}

    def payment(move):
        return sorted(groups[i] for i in move.get("donIds", ()))

    matches = [i for i, move in enumerate(point.moves if moves is None else moves)
               if move["key"] == decision["key"] and payment(move) == payment(decision)]
    if len(matches) != 1:
        raise ValueError("无法将复盘操作唯一对应到玩家可选动作")
    return matches[0]


def _probabilities(models, point):
    if not models:
        raise ValueError("请指定待比较模型")
    result = {}
    for name, model in models.items():
        (p, _), = infer(model, [point.position])
        p = np.asarray(p, dtype=np.float64)
        if (p.shape != (len(point.moves),) or not np.isfinite(p).all()
                or np.any(p < 0) or not np.isclose(p.sum(), 1.)):
            raise ValueError("复盘操作概率无效")
        result[name] = (p / p.sum()).tolist()
    return result


def run_review(client: Client, replay: Json, models: dict[str, Network], seat: int = 1) -> list[Json]:
    """Evaluate each recorded move by seat, including forced moves. Keep rows private."""
    if seat not in (0, 1) or not models:
        raise ValueError("需要玩家座位和待比较模型")
    rows, history = [], ([], [])
    with _cursor(client, replay) as (name, _):
        frames = client.journal(name, "p" + str(seat))["frames"]
        for frame, following in zip(frames, frames[1:]):
            v = frame["view"]
            if v["actor"] == seat:
                point = Point.make(name, v, history, v["cards"])
                probabilities = _probabilities(models, point)
                # Recorded moves can include a known loss chosen by a player
                # or an older policy. Score today's choices but show all of
                # yesterday's legal actions, including equivalent DON groups.
                moves = point.moves
                if point.policy_indices is not None:
                    moves = alternatives(v)
                    for key, probs in probabilities.items():
                        full = [0.] * len(moves)
                        for i, prob in zip(point.policy_indices, probs, strict=True):
                            full[i] = prob
                        probabilities[key] = full
                chosen = _chosen(point, following["decision"], moves)
                rows.append(dict(revision=v["revision"], turn=v["turn"], phase=v["phase"], actor=seat,
                                 life=v["me"]["life"], other_life=v["other"]["life"],
                                 active_don=v["me"]["activeDon"], chosen=chosen, probabilities=probabilities,
                                 actions=[a["label"] for a in moves], kinds=[a["kind"] for a in moves],
                                 keys=[a["key"] for a in moves], amounts=[a["amount"] for a in moves],
                                 chosen_don_ids=following["decision"].get("donIds", []),
                                 donIds=[a.get("donIds", []) for a in moves]))
            history = _history(history, v)
    return rows


def _ordinary(view, seat, fight):
    battle, moves = view.get("battle"), view["actions"]
    if (view["actor"] != seat or view["phase"] != "counter" or not battle
            or (battle["attacker"], battle["target"]) != fight
            or any(a["kind"] not in ("resolve", "counter") for a in moves)
            or sum(a["kind"] == "resolve" for a in moves) != 1):
        raise ValueError("当前分支存在其他效果或不属于纯普通反击窗口")
    counters = [a for a in moves if a["kind"] == "counter"]
    if (len({a["hand"] for a in counters}) != len(counters)
            or any(a["amount"] <= 0 or a["target"] != battle["target"] for a in counters)
            or sum(a["amount"] for a in counters) + battle["defensePower"] > battle["attackPower"]):
        raise ValueError("无法确认全部普通反击仍然不足")
    return len(counters)


def counter_tree(client: Client, replay: Json, revision: int, models: dict[str, Network],
                 *, max_nodes: int = 512) -> dict[str, list[float]]:
    """Return P(use exactly k ordinary counters), indexed by model then k.

    Enumerate every payment order, including off-record branches. A tied battle
    still hits. If any branch permits events, can defend, or exceeds the budget,
    reject the entire estimate. Never silently assign cut probability to pass.
    """
    if type(revision) is not int or type(max_nodes) is not int or not 1 <= max_nodes <= 4096:
        raise ValueError("反击检查范围无效")
    with _cursor(client, replay) as (name, end):
        if not 0 <= revision <= end["revision"]:
            raise ValueError("记录中没有该局面")
        status = client.undo(name, end["revision"] - revision) if end["revision"] > revision else end
        if status["phase"] != "counter":
            raise ValueError("该局面未进入反击窗口")
        seat = status["actor"]
        frames = client.journal(name, "p" + str(seat))["frames"]
        history = ([], [])
        for frame in frames[:-1]:
            history = _history(history, frame["view"])
        root = frames[-1]["view"]
        fight = root["battle"]["attacker"], root["battle"]["target"]
        n = _ordinary(root, seat, fight)
        nodes = 1
        for count in range(1, n+1):
            nodes = 1 + count * nodes
            if nodes > max_nodes:
                raise ValueError("反击分支超出预算")

        def visit(v, past, depth):
            if _ordinary(v, seat, fight) != n-depth:
                raise ValueError("反击后可用的反击牌数量发生额外变化")
            point = Point.make(name, v, past, v["cards"])
            probabilities = _probabilities(models, point)
            result = {key: np.zeros(n+1) for key in models}
            following = _history(past, v)
            for i, move in enumerate(point.moves):
                if move["kind"] == "resolve":
                    for key, p in probabilities.items():
                        result[key][depth] += p[i]
                    continue
                client.step(name, seat, v["revision"], move["key"])
                child = visit(client.observe(name, seat), following, depth+1)
                client.undo(name)
                for key, p in probabilities.items():
                    result[key] += p[i] * child[key]
            return result

        return {key: p.tolist() for key, p in visit(root, history, 0).items()}
