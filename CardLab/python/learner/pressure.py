"""Propose an observable attack sequence. Only the referee can score it."""
from __future__ import annotations


def lethal_attacks(point):
    """In-range attacks on a leader with no Life, not guaranteed wins."""
    v = point.view
    if v.get("phase") != "main" or v.get("other", {}).get("life") != 0:
        return []
    face = v["other"].get("leader", {})
    if "uid" not in face or "power" not in face:
        return []
    return [i for i, m in enumerate(point.moves)
            if m["kind"] == "attack" and m.get("target") == face["uid"]
            and m.get("amount", -1) >= face["power"]]


def pressure_move(point, probs):
    return max(lethal_attacks(point),
               key=lambda i: (point.moves[i]["amount"], float(probs[i])), default=None)


def include_attack(point, prior, order, width):
    """Keep the control and the full search width, adding a missing threat."""
    chosen = order[:width]
    attack = pressure_move(point, prior)
    if attack is not None and attack not in chosen and width > 1:
        # Do not drop or repeat the displaced choice during later expansion.
        j = order.index(attack)
        order[width-1], order[j] = order[j], order[width-1]
    return order[:width]
