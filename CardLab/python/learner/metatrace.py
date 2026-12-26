"""Post-game self-play measurements, kept out of policy and replay inputs."""
from collections import Counter


def _category(phase, kind):
    # Classify the network's first choice, even if exploration played something else.
    if phase in ("counter", "block") or kind in ("block", "counter", "counterEvent"):
        return "guard"
    if kind in ("attack", "attach"):
        return kind
    if kind in ("play", "replace"):
        return "play"
    if phase in ("effect", "trigger") or kind == "activate":
        return "effect"
    return "other"


class MetaTrace:
    """Keep counts and the seats of planned changes, never a view, card or move."""

    def __init__(self):
        self.sides = [Counter(), Counter()]
        self.changes = {}
        self.failed = False

    def record(self, client, point, after, index, advice=None):
        if self.failed:
            return
        try:
            before = point.view
            seat = before["actor"]
            row = self.sides[seat]
            move = point.moves[index]
            kind = move["kind"]
            if kind == "attack":
                row["attacks"] += 1
                face = move["target"] == before["other"]["leader"]["uid"]
                row["face" if face else "board"] += 1
            elif kind in ("play", "replace"):
                row["plays"] += 1
            elif kind == "attach":
                row["attach"] += 1
            elif kind == "block":
                row["blocks"] += 1
            elif kind == "counter":
                row["counters"] += 1
                row["counter_power"] += int(move["amount"])
            elif kind == "counterEvent":
                row["counter_events"] += 1
            if advice is not None and advice.report["status"] == "compared":
                row["plan"] += 1
                if advice.challenger is not None:
                    row["plan_changed"] += 1
                    row["plan_followed"] += int(advice.challenger == index)
                    self.changes[before["revision"]] = seat
            # Compact terminal replies omit both players and even public events.
            # Read the public final frame before the continuation tests rewind it.
            if after["actor"] == -1:
                after = client.observe(point.game, -1)
            self._public(after)
        except Exception:
            # Never abort training or report partial tallies as complete games.
            self.failed = True

    def _public(self, view):
        turn = view["turn"]
        if view["phase"] == "mulligan":
            return
        for side in (view["me"], view["other"]):
            row = self.sides[side["seat"]]
            if side["life"] == 0 and not row["zero"]:
                row.update(zero=1, zero_turn=turn)
        for event in view.get("events", ()):
            if event.get("audience", -1) != -1:
                continue
            kind = event["type"]
            seat = event["seat"]
            if kind == "turn" and turn > 1:
                # One public snapshot per opposing turn, including extra turns.
                side = view["other"] if view["me"]["seat"] == seat else view["me"]
                self.sides[1-seat].update(guard_turns=1, guard_don=side["activeDon"],
                                          guard_hand=side["handCount"])
            elif kind == "enter":
                self.sides[seat]["deploy"] += 1
            elif kind == "ko":
                self.sides[seat]["ko_lost"] += 1
            elif kind == "damage":
                # A life payment or a finishing hit at zero is not a damage event.
                row = self.sides[1-seat]
                if not row["damage"]:
                    row["first_damage_turn"] = event.get("turn", turn)
                    row["first_damage"] = int(not self.sides[seat]["damage"])
                row["damage"] += event["amount"]

    def finish(self, episode):
        """Only independently accepted comparisons can mark an initial choice wrong."""
        if not self.failed:
            try:
                for signal in episode.signals:
                    row = self.sides[signal["seat"]]
                    row["tested"] += 1
                    if signal["accepted"]:
                        category = _category(signal["phase"], signal["kind"])
                        row["verified"] += 1
                        row["verified_" + category] += 1
                        if signal["advantage"] < 0:
                            row["errors"] += 1
                            row["error_" + category] += 1
                for report in episode.foresight:
                    if "verified" in report:
                        row = self.sides[self.changes[report["revision"]]]
                        row["plan_checked"] += 1
                        if report["verified"] in ("confirmed", "reversed"):
                            row["plan_" + report["verified"]] += 1
                return [{k: int(v) for k, v in row.items() if v} for row in self.sides]
            except Exception:
                self.failed = True
        return [{"trace_failed": 1}, {"trace_failed": 1}]


class CardTrace:
    """Private per-seat card statistics. Only retain flags and counts, never hand order."""

    def __init__(self):
        self.cards = [{}, {}]
        self.failed = False

    def _hand(self, seat, me, *, opening=False):
        if me["seat"] != seat:
            raise ValueError("Wrong seat for card observation")
        rows = self.cards[seat]
        for cid in me["hand"]:
            row = rows.setdefault(cid, {})
            row["seen"] = 1
            if opening:
                row["opening"] = 1
        return rows

    @staticmethod
    def _use(rows, hand, move, *, played=False):
        kind = move["kind"]
        if kind not in ("play", "replace", "counter", "counterEvent"):
            return
        slot = move["hand"]
        if not 0 <= slot < len(hand):
            raise ValueError("Invalid card slot")
        row = rows[hand[slot]]
        if kind != "counter":
            row["playable"] = 1
            if played:
                row["played"] = row.get("played", 0) + 1
        if kind in ("counter", "counterEvent"):
            row["counterable"] = 1
            if played:
                row["countered"] = row.get("countered", 0) + 1
                if kind == "counterEvent":
                    row["counter_events"] = row.get("counter_events", 0) + 1

    def record(self, point, after, index, redraws):
        if self.failed:
            return
        try:
            before = point.view
            seat, me = before["actor"], before["me"]
            chosen = point.moves[index]
            if chosen["kind"] == "mulligan":
                # Never count the rejected five or infer a redraw from a later hand.
                if after["actor"] == seat:
                    self._hand(seat, after["me"], opening=True)
                else:
                    redraws.append((self, point.game, seat))
                return
            rows = self._hand(seat, me, opening=chosen["kind"] == "keep")
            # All legal chances, including actions the policy filter never presents.
            for move in before["actions"]:
                self._use(rows, me["hand"], move)
            self._use(rows, me["hand"], chosen, played=True)
            if chosen["kind"] == "activate":
                # A hand index here may be a discard cost, not the effect source.
                for unit in (*me["board"], me.get("stage")):
                    if unit and unit["uid"] == chosen["source"]:
                        row = rows.setdefault(unit["id"], {})
                        row["activated"] = row.get("activated", 0) + 1
                        break
        except Exception:
            self.failed = True

    @staticmethod
    def read_redraws(client, redraws):
        """At most two batches per group of games, only after a redraw changes seats."""
        try:
            replies = client.batch([dict(op="observe", game=game, seat=seat)
                                    for _, game, seat in redraws])
            if len(replies) != len(redraws):
                raise ValueError("Missing redraw observation")
        except Exception:
            for trace, _, _ in redraws:
                trace.failed = True
            return
        for (trace, _, seat), view in zip(redraws, replies):
            try:
                trace._hand(seat, view["me"], opening=True)
            except Exception:
                trace.failed = True

    def finish(self):
        if not self.failed:
            try:
                # Insertion order could otherwise disclose the opening hand order.
                return [dict(sorted(rows.items())) for rows in self.cards]
            except Exception:
                self.failed = True
        return [{}, {}]
