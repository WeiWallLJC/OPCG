"""Paired play from real decision windows. No solver scores enter the match."""
from __future__ import annotations

from contextlib import suppress
from dataclasses import dataclass, field
from pathlib import Path
from uuid import uuid4

import numpy as np

from cardlab import Client, Json
from .model import infer
from .search import History, Point, advance_history
from .storage import write


TURN_TASKS = ("offense", "guard")


def _outcome(task, seat, turn, view):
    """Return None while the trial is open, including pending damage replacement."""
    if view["actor"] == -1:
        if view["winner"] not in (0, 1):
            raise RuntimeError("Unfinished game returned a terminal decision")
        return view["winner"] == seat
    if task in TURN_TASKS:
        # Finishing the turn, protecting the leader and retaining resources
        # are diagnostics only. Neither arm has a score until the game ends.
        return None
    if task == "lethal":
        # An extra turn for the same player also ends this opportunity.
        return False if view["turn"] != turn else None
    if any(e["type"] == "damage" and e["seat"] == seat for e in view["events"]):
        return False
    # CombatResult clears Fight before asking whether to prevent damage.
    # A blocker redirect is still a battle and can have a loss trigger.
    if view.get("battle") or any(a["kind"] == "acceptDamage" for a in view["actions"]):
        return None
    return True


def _streams(seed, turn=None):
    # Pair subsequent turns independently: an extra counter in this turn
    # must not shift every draw from the policy RNG for the rest of the game.
    suffix = () if turn is None else (turn,)
    return tuple(np.random.default_rng((*seed, side, *suffix)) for side in range(2))


@dataclass
class _Trial:
    name: str
    task: str
    seat: int
    turn: int
    view: Json
    history: History
    candidate: bool
    seed: tuple
    streams: tuple = field(init=False)
    outcome: bool | None = None
    steps: int = 0
    spent: int = 0
    counter: int = 0
    don: int = 0
    first_kind: str = ""
    first_label: str = ""
    turn_success: bool | None = None
    leader_attacks: int = 0
    accepted: bool | None = None
    turn_steps: int = 0
    action_counts: dict = field(default_factory=dict)
    choices: list = field(default_factory=list)

    def __post_init__(self):
        self.streams = _streams(self.seed)
        # The starting guard attack was declared before the fork.
        self.leader_attacks = int(self.task == "guard")

    def uses_candidate(self):
        return self.candidate and self.view["actor"] == self.seat and self.view["turn"] == self.turn

    def observe(self, view):
        self.outcome = _outcome(self.task, self.seat, self.turn, view)
        if self.task in TURN_TASKS:
            if self.task == "guard" and self.accepted is None:
                # Track the first battle through redirection, replacement and
                # damage triggers. Subsequent attacks cannot change this flag.
                if self.outcome is not None:
                    self.accepted = not self.outcome and view.get("reason") == "damage"
                else:
                    safe = _outcome("defense", self.seat, self.turn, view)
                    if safe is not None:
                        self.accepted = not safe
            if self.turn_success is None:
                if view["turn"] != self.turn:
                    self.turn_success = self.task == "guard"
                elif self.outcome is not None:
                    self.turn_success = self.outcome
            if self.outcome is None and view["turn"] != self.view["turn"]:
                self.streams = _streams(self.seed, view["turn"])
        self.view = view

    def act(self, point, prediction):
        v = self.view
        index, chance = 0, 1.
        if prediction is not None:
            weights = np.asarray(prediction[0], dtype=np.float64)
            weights = weights / weights.sum()
            index = int(self.streams[v["actor"]].choice(len(weights), p=weights))
            chance = float(weights[index])
        move = point.moves[index]
        if self.steps == 0:
            self.first_kind = move["kind"]
            self.first_label = move["label"]
        if self.task in TURN_TASKS and v["turn"] == self.turn:
            self.turn_steps += 1
            if move["kind"] == "attack" and move["target"] == v["other"]["leader"]["uid"]:
                self.leader_attacks += 1
            if v["actor"] == self.seat:
                kind = move["kind"]
                self.action_counts[kind] = self.action_counts.get(kind, 0) + 1
                self.choices.append((self.steps, move["key"], move.get("donIds"), move["label"]))
        if v["actor"] == self.seat and v["turn"] == self.turn:
            # Counts response cards paid, not the net change after draws and triggers.
            if move["kind"] in ("counter", "counterEvent"):
                self.spent += 1
            if move["kind"] == "counter":
                self.counter += move["amount"]
            self.don += move["cost"]
        self.steps += 1
        self.history = advance_history(self.history, v)
        req = point.step(index)
        req["analysis"] = {"policy": "blind-network-v1", "sampleProbability": chance,
                           "candidate": self.uses_candidate()}
        return req


def _open_pair(row, start, names):
    v = start["view"]
    actor = v["actor"]
    history = tuple(start["histories"])
    task = row["task"]
    if (v["revision"] != row["revision"] or v != row["view"]
            or history[actor] != row["history"]):
        raise ValueError("The replay does not reproduce the sampled decision")
    if task in ("lethal", "offense"):
        valid = actor == v["turnOwner"] and v["phase"] == "main"
    elif task in ("defense", "guard"):
        valid = (actor != v["turnOwner"] and v["phase"] in ("block", "counter") and
                 v["battle"]["target"] == v["me"]["leader"]["uid"])
    else:
        valid = False
    if not valid:
        raise ValueError("The decision is outside the requested window")

    seed = (0xB17D, row["seed"] & 0xffffffff, row["first"], row["revision"])
    return [_Trial(name, task, actor, v["turn"], v, history, candidate, seed)
            for name, candidate in zip(names, (False, True), strict=True)]


def _point(t, catalog):
    # A forced move without payment options needs no network features.
    moves = t.view["actions"]
    if len(moves) == 1 and not moves[0].get("don"):
        return Point(t.name, t.view, t.history, moves, ())
    return Point.make(t.name, t.view, t.history, catalog)


def _play(client, trials, catalog, old, new, limit):
    active = trials
    for _ in range(limit):
        points = [_point(t, catalog) for t in active]
        groups = ([], [])
        for i, (t, point) in enumerate(zip(active, points)):
            if len(point.moves) > 1:
                groups[int(t.uses_candidate())].append(i)
        predictions = {}
        for model, indices in zip((old, new), groups):
            if indices:
                result = infer(model, [points[i].position for i in indices])
                predictions.update(zip(indices, result, strict=True))
        moved = client.batch([t.act(p, predictions.get(i)) for i, (t, p) in enumerate(zip(active, points))])
        pending = []
        for t, view in zip(active, moved, strict=True):
            t.observe(view)
            if t.outcome is None:
                pending.append(t)
        if not pending:
            break
        active = pending


def _result(row, pair):
    data = {k: row[k] for k in ("task", "seed", "first", "revision")}
    if "level" in row:
        data["level"] = row["level"]
    v = row["view"]
    data.update(seat=v["actor"], phase=v["phase"], turn=v["turn"],
                life=v["me" if row["task"] in ("defense", "guard") else "other"]["life"],
                truncated=any(t.outcome is None for t in pair))
    for label, t in zip(("before", "after"), pair):
        data[label] = t.outcome
        for field in ("spent", "counter", "don", "steps", "first_kind", "first_label"):
            data[label+"_"+field] = getattr(t, field)
        if t.task in TURN_TASKS:
            for field in ("turn_success", "leader_attacks", "accepted", "turn_steps", "action_counts"):
                data[label+"_"+field] = getattr(t, field)
            data[label+"_attaches"] = t.action_counts.get("attach", 0)
            data[label+"_blocks"] = t.action_counts.get("block", 0)
    if row["task"] in TURN_TASKS:
        data.update(first_change=None, before_change_label=None, after_change_label=None)
        for left, right in zip(pair[0].choices, pair[1].choices):
            if left[:3] != right[:3]:
                data.update(first_change=left[0], before_change_label=left[3], after_change_label=right[3])
                break
    return data


def _save_pair(client, folder, pair, data):
    """Optional local judge files. Never pass either replay back to a policy."""
    folder = Path(folder)
    folder.mkdir(parents=True, exist_ok=True)
    stem = f"blind-{data['task']}-{data['seed']}-{data['revision']}"
    for label, trial in zip(("before", "after"), pair):
        replay = client.replay(trial.name)
        check = "verify_" + uuid4().hex
        end = client.load(check, replay)
        try:
            if any(end[k] != trial.view[k] for k in ("revision", "turn", "actor", "winner")):
                raise RuntimeError("Replay ended at the wrong decision")
        finally:
            client.drop(check)
        path = folder / f"{stem}-{label}.json"
        write(path, replay)
        data[label+"_replay"] = path.name


def run_blind(client: Client, setup: Json, rows, old, new, *, save_dir=None,
              max_steps=256, batch_size=16) -> list[Json]:
    """Replay the exact same prefix twice, swapping only the side under test.

    For offense/guard, switch both sides to the reference after the starting
    turn and play to the actual winner. Resource counts and first_change
    (zero-based offset from the fork) describe only that turn. For guard,
    accepted measures actual damage in the first combat, not intent.
    The frozen reference plays the other side throughout. Each truncated arm
    gets None and its entire pair must be excluded from outcome comparisons.
    Optionally save the first disagreement per task, including both arms.
    """
    if not 1 <= batch_size <= 48 or not 1 <= max_steps <= 2000:
        raise ValueError("Invalid trial budget")
    rows = list(rows)
    if not rows:
        return []
    catalog = {c["id"]: c for c in setup["cards"]}
    output, saved = [], set()
    prefix = "blind_" + uuid4().hex
    client.new(prefix, seed=1, setup=setup)
    try:
        for offset in range(0, len(rows), batch_size):
            group = rows[offset:offset+batch_size]
            names = [(f"{prefix}_a{i}", f"{prefix}_b{i}") for i in range(len(group))]
            requests = []
            for row, (a, b) in zip(group, names):
                # The engine restores a real cursor and both visibility-filtered
                # histories without transferring the referee's private state.
                requests.append(dict(op="drillReplay", game=prefix, to=a, seed=row["seed"],
                                     first=row["first"], revision=row["revision"]))
                requests.append(dict(op="fork", game=a, to=b))
            try:
                starts = client.batch(requests)[::2]
                pairs = [_open_pair(row, start, handles)
                         for row, start, handles in zip(group, starts, names, strict=True)]
                _play(client, [t for pair in pairs for t in pair], catalog, old, new, max_steps)
                for row, pair in zip(group, pairs):
                    result = _result(row, pair)
                    if (save_dir is not None and result["task"] not in saved and
                            not result["truncated"] and result["before"] != result["after"]):
                        _save_pair(client, save_dir, pair, result)
                        saved.add(result["task"])
                    output.append(result)
            finally:
                # A failed batch may have created some, but not all, cursors.
                with suppress(Exception):
                    client.batch([dict(op="drop", game=name) for handles in names for name in handles])
    finally:
        client.drop(prefix)
    return output
