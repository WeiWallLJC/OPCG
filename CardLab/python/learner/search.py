"""Batched information-set MCTS on sampled, disposable CardLab branches."""
from __future__ import annotations

from dataclasses import dataclass, field
from hashlib import blake2b
from typing import Callable
from uuid import uuid4

import numpy as np

from cardlab import Client, Json, don_combinations
from .features import encode

Position = tuple[np.ndarray, ...]
Predict = Callable[[list[Position]], list[tuple[np.ndarray, float]]]
History = tuple[list[Json], list[Json]]


def advance_history(history: History, view: Json) -> History:
    """Use only delivered events. A different decision maker cannot inherit private events."""
    rows = view.get("events", ())
    def side(i):
        return (history[i] + [e for e in rows if e.get("audience", -1) in (-1, i)])[-16:]
    return side(0), side(1)


def alternatives(obs: Json) -> list[Json]:
    # Collapse equivalent payments from the same zone/host. Returning a DON
    # attached to a different unit, or a frozen DON, is a different choice.
    pieces = None
    result = []
    for move in obs["actions"]:
        spec = move.get("don")
        if not spec:
            result.append(move)
            continue
        if pieces is None:
            pieces = {d["uid"]: (d["zone"], d["target"], bool(d.get("frozen")))
                      for side in ("me", "other") for d in obs[side].get("don", ())}
        eligible = spec["eligible"]
        if len({pieces[k] for k in eligible}) == 1:
            result.append({**move, "donIds": eligible[:spec["count"]]})
            continue
        seen = set()
        for ids in don_combinations(move):
            group = tuple(sorted(pieces[k] for k in ids))
            if group not in seen:
                seen.add(group)
                result.append({**move, "donIds": ids})
    if not result:
        raise RuntimeError("No legal actions in a non-terminal position")
    return result


def policy_moves(obs: Json, catalog=None) -> tuple[list[Json], tuple[int, ...] | None]:
    """Keep only undominated certified outcomes before any AI exploration.

    The engine certifies a result from the acting seat. Missing facts say
    nothing about the next move or eventual survival. Never infer a result
    from a label, card ID, phase, model score or an opponent's private view.
    The optional indices map a reduced policy back to the full replay order.
    """
    moves = alternatives(obs)
    facts = obs.get("choiceFacts")
    if not facts or len(moves) == 1:
        return moves, None
    wins, possible = [], []
    for i, move in enumerate(moves):
        fact = facts.get(move["key"], {})
        outcome = fact.get("terminalOutcome", fact.get("forcedOutcome"))
        if outcome is not None and (type(outcome) is not int or outcome not in (-1, 1)):
            raise ValueError("无效的即时胜负标记")
        if outcome == 1:
            wins.append(i)
        if outcome != -1:
            possible.append(i)
    keep = wins or possible
    if not keep or len(keep) == len(moves):
        # All choices lose, all win, or the engine cannot distinguish them.
        return moves, None
    if not wins and obs.get("phase") == "counter" and all(moves[i]["kind"] == "counter" for i in keep):
        # If even every ordinary counter together cannot save the leader,
        # filtering resolve alone would *force* a pointless discard.
        from .counter_options import options
        paths = options(dict(obs, actions=moves, cards=catalog if catalog is not None else obs.get("cards")))
        if paths and not any(ok for ok, _, _ in paths):
            return moves, None
    return [moves[i] for i in keep], tuple(keep)


@dataclass
class Point:
    game: str
    view: Json
    history: History
    moves: list[Json]
    position: Position
    policy_indices: tuple[int, ...] | None = None

    @classmethod
    def make(cls, game: str, view: Json, history: History, catalog: dict):
        moves, indices = policy_moves(view, catalog)
        pos = encode({**view, "actions": moves, "cards": catalog}, history[view["actor"]])
        return cls(game, view, history, moves, pos, indices)

    def unfiltered(self, catalog):
        """Reconstruct the original actor offer for audits and split identity."""
        if self.policy_indices is None:
            return self
        moves = alternatives(self.view)
        pos = encode(dict(self.view, actions=moves, cards=catalog), self.history[self.view["actor"]])
        return Point(self.game, self.view, self.history, moves, pos)

    def step(self, i: int, game: str | None = None) -> Json:
        move = self.moves[i]
        request = dict(op="act", game=game or self.game, revision=self.view["revision"],
                       seat=self.view["actor"], key=move["key"], compact=True)
        if "donIds" in move:
            request["donIds"] = move["donIds"]
        return request

    def information_key(self, *, rules=True):
        # A second visit to the same visible position can reuse the tree. Two
        # different observations, including different private options, cannot.
        h = blake2b(digest_size=16)
        for array in self.position:
            h.update(array.tobytes())
        for array in getattr(self.position, "deck", None) or ():
            h.update(array.tobytes())
        if rules:
            from .storage import add_decision_inputs
            add_decision_inputs(h,self.position)
        for move in self.moves:
            h.update(move["key"].encode() + b"\x00")
        return self.view["actor"], h.digest()


class BranchBatch:
    """Reuse encoding only among simultaneous branches of one frozen catalog.

    A match needs both the full actor view (including ordered offers and DON)
    and that actor's delivered history. A different hidden world may give the
    same inputs. Keep the game, histories, and selector separate, and keep all
    original rows in the neural batch to avoid numerical changes.
    """
    __slots__ = ("catalog", "seen")

    def __init__(self, catalog):
        self.catalog = catalog
        self.seen = {}

    def point(self, game, view, history):
        seat = view["actor"]
        me = view.get("me", {})
        bucket = (seat, view.get("revision"), view.get("phase"), len(view["actions"]),
                  me.get("activeDon"), tuple(me.get("hand") or ()))
        previous = self.seen.get(bucket)
        if (previous is not None and previous.history[seat] == history[seat]
                and previous.view == view):
            return Point(game, view, history, previous.moves, previous.position,
                         previous.policy_indices)
        point = Point.make(game, view, history, self.catalog)
        self.seen[bucket] = point
        return point


@dataclass
class Node:
    prior: np.ndarray
    value: float
    visits: np.ndarray = field(init=False)
    returns: np.ndarray = field(init=False)

    def __post_init__(self):
        self.visits = np.zeros(len(self.prior), dtype=np.int32)
        self.returns = np.zeros(len(self.prior), dtype=np.float64)

    def select(self, rng, explore_root: bool) -> int:
        total = int(self.visits.sum())
        # Sample different actions first, even when an untrained prior is sharp.
        if explore_root and total < min(len(self.prior), 3):
            p = (self.prior + 0.02 / len(self.prior)) * (self.visits == 0)
            return int(rng.choice(len(p), p=p / p.sum()))
        q = self.returns / np.maximum(1, self.visits)
        puct = q + 1.65 * self.prior * np.sqrt(total + 1) / (1 + self.visits)
        return int(np.argmax(puct + rng.uniform(0, 1e-7, len(puct))))

    def policy(self) -> np.ndarray:
        # A small simulation budget often gives equal visits. Blend in the
        # backed-up mean with shrinkage instead of discarding those results.
        q = self.returns / (self.visits + 2.0)
        weights = (self.visits + self.prior) * np.exp(2.0 * q)
        return (weights / weights.sum()).astype(np.float32)


@dataclass
class Tree:
    point: Point
    root: Node
    rng: np.random.Generator
    nodes: dict = field(default_factory=dict)
    deepest: int = 0

    @classmethod
    def start(cls, point, prior, value, rng):
        prior = np.asarray(prior, dtype=np.float64)
        prior = 0.8 * prior + 0.2 * rng.dirichlet(np.full(len(prior), 0.4))
        return cls(point, Node(prior, value), rng)

    def seed(self):
        return int(self.rng.integers(1, 2**31 - 1))


def backup(path, seat: int, score: float):
    # A single player can make many consecutive choices during an effect.
    for node, index, actor in path:
        node.visits[index] += 1
        node.returns[index] += score if actor == seat else -score


def search(client: Client, trees: list[Tree], catalog: dict, predict: Predict, simulations: int,
           depth: int, rollout_weight: float) -> None:
    """Each simulation receives a fresh determinization from the root actor's information.

    The network sees only the current actor's projection, including on opponent
    turns. Never use fork() on the true game or pass a referee log to a policy.
    """
    if not trees:
        return
    if not 1 <= depth <= 64 or not 0 <= rollout_weight <= 1 or simulations < 1:
        raise ValueError("Invalid search parameters")
    prefix = "tree_" + uuid4().hex
    branches = [f"{prefix}_{i}" for i in range(len(trees))]
    for _ in range(simulations):
        paths = [[] for _ in trees]
        pending = {i: (tree.point, tree.root) for i, tree in enumerate(trees)}
        leaves = []
        try:
            for level in range(depth):
                requests, active, histories = [], [], {}
                for i, (point, node) in pending.items():
                    tree = trees[i]
                    if level == 0:
                        requests.append(dict(op="sampledFork", game=point.game, to=branches[i],
                                             revision=point.view["revision"], seat=point.view["actor"],
                                             seed=tree.seed(), assumeDecks="open"))
                    act = node.select(tree.rng, level == 0)
                    paths[i].append((node, act, point.view["actor"]))
                    tree.deepest = max(tree.deepest, level + 1)
                    active.append((i, len(requests)))
                    requests.append(point.step(act, branches[i]))
                    if level == 0:
                        from .continuations import safe_history
                        histories[i] = safe_history(point)
                    else:
                        histories[i] = advance_history(point.history, point.view)
                replies = client.batch(requests)
                pending = {}
                fresh = []
                for i, ix in active:
                    view = replies[ix]
                    if view["actor"] == -1:
                        backup(paths[i], view["winner"], 1.0)
                        continue
                    point = Point.make(branches[i], view, histories[i], catalog)
                    key = point.information_key()
                    node = trees[i].nodes.get(key)
                    if node is None:
                        fresh.append((i, key, point))
                    elif level + 1 < depth:
                        pending[i] = point, node
                    else:
                        leaves.append((i, view["actor"], node.value))
                if fresh:
                    preds = predict([p.position for _, _, p in fresh])
                    for (i, key, point), (prior, value) in zip(fresh, preds, strict=True):
                        trees[i].nodes[key] = Node(prior, value)
                        leaves.append((i, point.view["actor"], value))
                if not pending:
                    break
            if leaves and rollout_weight > 0:
                results = client.batch([dict(op="playout", game=branches[i], seed=trees[i].seed())
                                        for i, _, _ in leaves])
                for (i, seat, value), result in zip(leaves, results, strict=True):
                    terminal = 1 if result["winner"] == seat else -1
                    backup(paths[i], seat, (1-rollout_weight)*value + rollout_weight*terminal)
            else:
                for i, seat, value in leaves:
                    backup(paths[i], seat, value)
        finally:
            # A failed batch may already have created a subset of the handles.
            # Do not mask the original engine error or replay a lost mutation.
            import sys
            from contextlib import suppress
            if sys.exc_info()[0] is not None:
                with suppress(Exception):
                    client.batch([dict(op="drop", game=name) for name in branches])
            else:
                client.batch([dict(op="drop", game=name) for name in branches])
