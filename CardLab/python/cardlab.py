"""Python 3.11 host for the local CardLab simulator. No third-party packages."""
from __future__ import annotations

import json
import queue
import subprocess
import threading
from collections.abc import Callable, Iterator, Sequence
from itertools import combinations
from pathlib import Path
from typing import Any

Json = dict[str, Any]
ROOT = Path(__file__).resolve().parents[1]


class ProtocolError(RuntimeError):
    """The simulator disconnected or sent an invalid response."""


def _don_ids(ids: list[int]) -> list[int]:
    if (not isinstance(ids, list) or any(type(x) is not int or not 1 <= x <= 20 for x in ids)
            or len(set(ids)) != len(ids)):
        raise ValueError("Expected a list of distinct DON identifiers in 1..20")
    return ids.copy()


def don_combinations(action: Json) -> Iterator[list[int] | None]:
    """Expand only the chosen action's DON selections, preserving engine order.

    A non-payment action (including older recordings) yields one None. Each
    combination is a distinct set, so a cost of 2 among 3 produces 3 options,
    not 6 permutations. Use next(...) or iterate lazily to avoid a large batch.
    """
    spec = action.get("don")
    if spec is None:
        yield None
        return
    if not isinstance(spec, dict):
        raise ProtocolError("Malformed DON choice")
    try:
        eligible = _don_ids(spec.get("eligible"))
    except ValueError as exc:
        raise ProtocolError("Malformed DON candidate list") from exc
    count = spec.get("count")
    if (type(count) is not int or not 1 <= count <= len(eligible) <= 10
            or spec.get("zone") not in ("active", "rested", "field", "attached", "cost")
            or (spec.get("zone") == "cost" and spec.get("destination") != "attached")
            or spec.get("destination") not in ("active", "rested", "attached", "deck")
            or (spec.get("zone") == "field") != (spec.get("destination") == "deck")):
        raise ProtocolError("Malformed DON choice")
    for selection in combinations(eligible, count):
        yield list(selection)


class EngineError(RuntimeError):
    """The engine rejected a request and remains available."""

    def __init__(self, code: str, message: str):
        super().__init__(f"{code}: {message}")
        self.code = code
        self.message = message


class BatchError(RuntimeError):
    """Successful items have already executed. Do not retry the whole batch."""

    def __init__(self, results: list):
        self.results = results
        self.failures = {i: x for i, x in enumerate(results) if isinstance(x, EngineError)}
        super().__init__(f"Rejected batch items: {list(self.failures)}")


def _unwrap(reply: Json) -> Any:
    if isinstance(reply, dict):
        if reply.get("ok") is True and "result" in reply:
            return reply["result"]
        if reply.get("ok") is False and isinstance(error := reply.get("error"), dict):
            if "code" in error and "message" in error:
                raise EngineError(error["code"], error["message"])
    raise ProtocolError("Malformed response envelope")


def _pump(stream, replies: queue.SimpleQueue) -> None:
    # A thread keeps the read timeout portable to Windows pipes.
    try:
        for line in stream:
            replies.put(line)
    finally:
        replies.put(None)


class Client:
    """One simulator worker. Use a separate worker per parallel process."""

    def __init__(self, command: Sequence[str] | None = None, *, timeout: float = 30):
        if timeout <= 0:
            raise ValueError("timeout must be positive")
        if command is None:
            dll = ROOT / "bin" / "Release" / "net8.0" / "CardLab.dll"
            if not dll.is_file():
                raise FileNotFoundError(f"Build CardLab in Release mode first: {dll}")
            command = ["dotnet", str(dll), "serve"]
        self._timeout = timeout
        self._lock = threading.RLock()
        self._closed = False
        self._replies = queue.SimpleQueue()
        self._proc = subprocess.Popen(
            list(command), cwd=ROOT, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
        self._reader = threading.Thread(target=_pump, args=(self._proc.stdout, self._replies), daemon=True)
        self._reader.start()

    def __enter__(self) -> Client:
        return self

    def __exit__(self, *_):
        self.close()

    def close(self) -> None:
        with self._lock:
            if self._closed:
                return
            self._closed = True
            try:
                self._proc.stdin.close()
            except OSError:
                pass
            try:
                self._proc.wait(timeout=2)
            except subprocess.TimeoutExpired:
                self._proc.kill()
                self._proc.wait()
            self._reader.join(timeout=2)
            self._proc.stdout.close()

    def _exchange(self, request: Json) -> Json:
        payload = json.dumps(request, ensure_ascii=False, allow_nan=False, separators=(",", ":"))
        with self._lock:
            if self._closed:
                raise ProtocolError("Worker is closed")
            try:
                self._proc.stdin.write(payload.encode("utf-8") + b"\n")
                self._proc.stdin.flush()
                line = self._replies.get(timeout=self._timeout)
                if line is None:
                    raise ProtocolError("Worker exited before replying")
                response = json.loads(line)
                if not isinstance(response, dict):
                    raise ProtocolError("Expected an object from the worker")
                return response
            except (queue.Empty, ValueError, OSError, ProtocolError) as exc:
                # Retrying a mutation after a timeout could silently apply it twice.
                self.close()
                if isinstance(exc, queue.Empty):
                    raise ProtocolError("Worker timed out. Session closed.") from exc
                raise ProtocolError(f"Lost simulator connection: {exc}") from exc

    def request(self, op: str, **args: Any) -> Any:
        return _unwrap(self._exchange({"op": op, **args}))

    def info(self) -> Json:
        return self.request("info")

    def validate(self, setup: Json) -> Json:
        return self.request("validate", setup=setup)

    def new(self, game: str, seed: int, first: int = 0, setup: Json | None = None,
            *, sample: str | None = None) -> Json:
        if sample is not None and setup is not None:
            raise ValueError("Specify either a sample or a custom setup")
        options = {"game": game, "seed": seed, "first": first}
        if setup is not None:
            options["setup"] = setup
        if sample is not None:
            options["sample"] = sample
        return self.request("new", **options)

    def observe(self, game: str, seat: int) -> Json:
        return self.request("observe", game=game, seat=seat)

    def status(self, game: str) -> Json:
        return self.request("status", game=game)

    def estimate(self, game: str, seat: int, revision: int, *, seed: int, samples: int,
                 keys: list[str] | None = None, open_decks: bool = False,
                 hypothesis: Json | None = None) -> Json:
        """Uniform-policy baseline only. Seed is independent of the match seed."""
        args: Json = {"game": game, "seat": seat, "revision": revision,
                      "seed": seed, "samples": samples}
        if keys is not None:
            args["keys"] = keys
        if open_decks:
            args["assumeDecks"] = "open"
        if hypothesis is not None:
            args["hypothesis"] = hypothesis
        return self.request("estimate", **args)

    def step(self, game: str, seat: int, revision: int, key: str, *, analysis: Json | None = None,
             don_ids: list[int] | None = None) -> Json:
        """Select physical DON tokens or let the referee choose equivalent ones."""
        options = {"game": game, "seat": seat, "revision": revision, "key": key}
        if don_ids is not None:
            options["donIds"] = _don_ids(don_ids)
        if analysis is not None:
            options["analysis"] = analysis
        return self.request("step", **options)

    def fork(self, game: str, to: str) -> Json:
        """Branch the complete state. For trusted simulation, never a live UI hint."""
        return self.request("fork", game=game, to=to)

    def undo(self, game: str, count: int = 1) -> Json:
        return self.request("undo", game=game, count=count)

    def replay(self, game: str) -> Json:
        """Private, reproducible host log. Never pass this to either policy."""
        return self.request("replay", game=game)

    def journal(self, game: str, audience: str = "public") -> Json:
        return self.request("journal", game=game, audience=audience)

    def load(self, game: str, replay: Json) -> Json:
        return self.request("load", game=game, replay=replay)

    def drop(self, game: str) -> None:
        self.request("drop", game=game)

    def batch(self, requests: Sequence[Json]) -> list:
        """Ordered operations, no transaction. See BatchError.results for mixed replies."""
        replies = self.request("batch", requests=list(requests))
        if not isinstance(replies, list) or len(replies) != len(requests):
            raise ProtocolError("Unexpected batch length")
        items = []
        for reply in replies:
            try:
                items.append(_unwrap(reply))
            except EngineError as exc:
                items.append(exc)
        if any(isinstance(x, EngineError) for x in items):
            raise BatchError(items)
        return items


Policy = Callable[[Json], str | tuple[str, Json | None] | tuple[str, Json | None, list[int] | None]]
Observer = Callable[[Json], None]


def rollout(client: Client, game: str, status: Json, policies: tuple[Policy, Policy],
            *, max_steps: int = 2000,
            observers: tuple[Observer, Observer] | None = None) -> tuple[Json, list[Json]]:
    """Finish an existing game. The two policies get separate, current-seat views.

    The trajectory is host metadata only. Each decision refers to the state just
    before that action, on this replay branch. A timeout does not imply a draw.
    Optional seat-specific observers receive every revision, including terminal
    state and actions where only the other seat gets to decide.
    Policies return key, (key, analysis), or (key, analysis, don_ids).
    The host records the physical DON selected by the referee even when the
    policy leaves the payment implicit. The action key stays unchanged.
    """
    trajectory = []
    payments = []
    while True:
        if observers is not None:
            frames = client.batch([{"op": "observe", "game": game, "seat": s} for s in (0, 1)])
            for i, frame in enumerate(frames):
                if (frame["seat"], frame["revision"]) != (i, status["revision"]):
                    raise ProtocolError("Mismatched observer frame")
                observers[i](frame)
        if status["actor"] == -1:
            if payments:
                # One authoritative read per game, including a resumed suffix.
                # Neither policy receives the private record or the other view.
                steps = client.replay(game)["steps"]
                for move in payments:
                    entry = steps[move["revision"]]
                    if entry["key"] != move["key"] or not entry.get("donIds"):
                        raise ProtocolError("Missing or inconsistent DON payment in replay")
                    move["donIds"] = _don_ids(entry["donIds"])
            return status, trajectory
        if len(trajectory) >= max_steps:
            raise RuntimeError("Incomplete game: decision budget reached")
        seat, revision = status["actor"], status["revision"]
        view = client.observe(game, seat)
        if (view["seat"], view["actor"], view["revision"]) != (seat, seat, revision):
            raise ProtocolError("Game moved while the host was observing")
        offered = {move["key"]: (move["kind"], bool(move.get("don"))) for move in view["actions"]}
        response = policies[seat](view)
        if isinstance(response, tuple) and len(response) == 3:
            key, analysis, don_ids = response
        else:
            key, analysis = response if isinstance(response, tuple) else (response, None)
            don_ids = None
        if analysis is not None and not isinstance(analysis, dict):
            raise TypeError("Decision annotations must be a dictionary")
        if key not in offered:
            raise ValueError("Policy returned an unavailable action key")
        next_status = client.step(game, seat, revision, key, analysis=analysis, don_ids=don_ids)
        kind, uses_don = offered[key]
        trajectory.append({"revision": revision, "turn": status["turn"],
                           "seat": seat, "phase": status["phase"],
                           "key": key, "kind": kind})
        if uses_don:
            payments.append(trajectory[-1])
        if analysis is not None:
            trajectory[-1]["analysis"] = analysis.copy()
        status = next_status
