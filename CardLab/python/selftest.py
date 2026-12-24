"""Exercise the built simulator through its public JSON transport."""
from __future__ import annotations

import json
from collections import Counter

from cardlab import BatchError, Client, EngineError, Json, don_combinations, rollout
from example import random_policy


def check(condition, message: str) -> None:
    if not condition:
        raise AssertionError(message)


def views(client: Client, game: str) -> list[Json]:
    return client.batch([{"op": "observe", "game": game, "seat": i} for i in (0, 1)])


def check_view(view: Json, seat: int) -> None:
    check(view["seat"] == seat, "Seat mismatch")
    check(isinstance(view["me"]["hand"], list), "Missing own hand")
    check("handCount" in view["other"] and "hand" not in view["other"], "Opponent hand leak")
    check("seed" not in view and "replay" not in view, "Private replay data in observation")
    check(bool(view["actions"]) == (view["actor"] == seat), "Wrong action visibility")
    keys = [a["key"] for a in view["actions"]]
    check(len(set(keys)) == len(keys), "Duplicate action key")
    if "don" in view["me"]:
        ids = set()
        for side in (view["me"], view["other"]):
            pieces = side["don"]
            check(len(pieces) == 10, "DON pieces missing")
            for don in pieces:
                check(don["seat"] == side["seat"] and don["uid"] not in ids, "Duplicate or misplaced DON")
                ids.add(don["uid"])
            for zone in ("active", "rested"):
                check(sum(don["zone"] == zone for don in pieces) == side[zone+"Don"], "Wrong zone count")
        check(ids == set(range(1, 21)), "DON identity changed")
        for action in view["actions"]:
            if spec := action.get("don"):
                usable = {d["uid"] for d in view["me"]["don"] if d["zone"] == spec["zone"]}
                check(set(spec["eligible"]) <= usable, "Opponent or exhausted DON was offered")


def main() -> None:
    with Client() as client:
        start = client.new("a", seed=123, first=0)
        check(client.status("a") == start, "Initial status mismatch")
        setup = client.replay("a")["setup"]
        check(client.validate(setup)["version"] == client.info()["rules"], "Wrong setup version")
        client.new("configured", seed=123, first=0, setup=setup)
        check(views(client, "configured") == views(client, "a"), "Custom setup did not match")
        client.drop("configured")
        seat, rev = start["actor"], start["revision"]
        initial = views(client, "a")
        for i, v in enumerate(initial):
            check_view(v, i)
            check(v["other"]["handCount"] == len(initial[1-i]["me"]["hand"]), "Hand counts disagree")
        public = client.observe("a", -1)
        check(not public["actions"] and all("hand" not in public[k] for k in ("me", "other")),
              "Spectator received private actions or cards")
        check(all(e["audience"] == -1 for e in public["events"]), "Spectator received private events")
        actions = initial[seat]["actions"]
        check(len(actions) >= 2, "Expected two opening choices")
        key = actions[0]["key"]
        for wrong in [(1-seat, rev, key), (seat, rev+1, key), (seat, rev, "not-a-move")]:
            try:
                client.step("a", *wrong)
            except EngineError:
                pass
            else:
                raise AssertionError("Illegal action accepted")
        check(initial == views(client, "a"), "Rejected request mutated game")
        check(client.fork("a", "b") == start and initial == views(client, "b"), "Fork mismatch")
        client.step("b", seat, rev, actions[1]["key"])
        check(views(client, "a") == initial, "Fork modified original")
        meta = {"policy": "trace-test", "comment": "只对裁判可见"}
        next_a = client.step("a", seat, rev, key, analysis=meta)
        check(client.replay("a") != client.replay("b"), "Alternative was lost")
        check(client.undo("b") == start and views(client, "b") == initial, "Undo mismatch")
        check(client.step("b", seat, rev, key) == next_a, "Replayed step changed status")
        check(views(client, "a") == views(client, "b"), "Undo changed randomness or observations")
        check(client.journal("a", "judge")["frames"][-1]["decision"]["analysis"] == meta,
              "Lost host metadata")
        if "don" in initial[0]["me"]:
            # Keep the remaining hand, then attempt an illegal payment using
            # an opponent's physical card. Neither the revision nor board may move.
            keep = next(m for m in client.observe("b", 1)["actions"] if m["kind"] == "keep")
            main_b = client.step("b", 1, next_a["revision"], keep["key"])
            turn = client.observe("b", 0)
            attach = next(m for m in turn["actions"] if m["kind"] == "attach")
            ids = next(don_combinations(attach))
            check(len(ids) == 1 and attach["don"]["destination"] == "attached", "Missing attach request")
            try:
                client.step("b", 0, main_b["revision"], attach["key"], don_ids=[turn["other"]["don"][0]["uid"]])
            except EngineError as exc:
                check(exc.code == "don", "Expected invalid DON rejection")
            else:
                raise AssertionError("Opponent's DON accepted")
            check(client.observe("b", 0) == turn, "Invalid payment mutated the board")
            client.step("b", 0, main_b["revision"], attach["key"], don_ids=ids)
            applied = client.observe("b", 0)
            attached = next(d for d in applied["me"]["don"] if d["uid"] == ids[0])
            check(attached["zone"] == "attached" and attached["target"] == attach["target"],
                  "Selected DON placed on wrong target")
            check(client.observe("b", 1)["other"]["don"] == applied["me"]["don"],
                  "DON visibility changed with observer")
            client.undo("b")
            check(client.observe("b", 0) == turn, "Undo lost original DON positions")
            check(client.undo("b") == next_a, "Failed to unwind payment test")
        for audience in ("public", "p0", "p1"):
            sanitized = client.journal("a", audience)
            check("replay" not in sanitized and all("privateState" not in f
                  and "analysis" not in f.get("decision", {}) for f in sanitized["frames"]),
                  "Unsanitized journal")
        try:
            client.batch([{"op": "observe", "game": g, "seat": seat} for g in ("a", "missing", "b")])
        except BatchError as exc:
            check(list(exc.failures) == [1] and exc.results[0] == exc.results[2], "Batch error isolation")
        else:
            raise AssertionError("Expected a failed batch item")
        client.drop("b")
        calls = Counter()
        explicit = {}

        def checked_policy(who):
            choose = random_policy(914 + who)

            def decide(own_view):
                check_view(own_view, who)
                calls[who] += 1
                chosen, notes = choose(own_view)
                if who == 1:
                    action = next(a for a in own_view["actions"] if a["key"] == chosen)
                    if action.get("don"):
                        # Exercise a non-default choice where the payment is interchangeable.
                        ids = list(don_combinations(action))[-1]
                        explicit[own_view["revision"]] = ids
                        return chosen, notes, ids
                return chosen, notes

            return decide

        history = [[], []]
        end, moves = rollout(client, "a", next_a, (checked_policy(0), checked_policy(1)),
                             observers=(history[0].append, history[1].append))
        for i, events in enumerate(history):
            check(len(events) == len(moves) + 1, "Incomplete observer history")
            for frame in events:
                check_view(frame, i)
        check(calls[0] and calls[1] and sum(calls.values()) == len(moves), "Policies were not called")
        check(end["actor"] == -1 and end["winner"] in (0, 1), "Game did not finish")
        private_log = json.loads(json.dumps(client.replay("a")))
        if "don" in initial[0]["me"]:
            check(bool(explicit), "Policy did not submit any explicit DON selection")
            check(any(m.get("donIds") and m["seat"] == 0 for m in moves), "Missing default DON selection")
        for action in moves:
            step = action["revision"]
            check(action.get("donIds") == private_log["steps"][step].get("donIds"), "DON trajectory mismatch")
            if step in explicit:
                check(set(explicit[step]) == set(action["donIds"]), "Explicit payment ignored")
        check(client.load("c", private_log) == end, "Replay result mismatch")
        check(views(client, "c") == views(client, "a"), "Replay observation mismatch")
        check(client.replay("c") == private_log, "Replay record mismatch")
        for i, v in enumerate(views(client, "c")):
            check_view(v, i)
        check(client.undo("c", len(moves)) == next_a, "Deep undo mismatch")
        for action in moves:
            restored = client.step("c", action["seat"], action["revision"], action["key"],
                                   analysis=action.get("analysis"), don_ids=action.get("donIds"))
        check(restored == end and client.replay("c") == private_log, "Decision replay mismatch")
        client.drop("c")
        client.drop("a")
        print(f"PASS views, validation, forks, undo, batch, replay | steps={len(moves)+1}")


if __name__ == "__main__":
    main()
