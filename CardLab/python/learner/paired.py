"""Branch comparisons for optional refinement. Both actions get the same hidden worlds."""
from __future__ import annotations

import numpy as np
import torch

from .consequences import Position
from .search import Point, advance_history
from .selection import subset_copy_groups
from .model import _batch, finishing_window, scores


def compare_moves(client, point, rng, trials):
    # The estimate endpoint uses canonical DON payment. Avoid labelling a
    # different payment or treating two payments of the same key as a pair.
    first = {}
    for i, a in enumerate(point.moves):
        first.setdefault(a["key"], i)
    duplicates = {i for group in getattr(point.position,"copy_groups",()) for i in group[1:]}
    candidates = [i for i in first.values() if i not in duplicates]
    if len(candidates) < 2:
        return None
    indices = rng.choice(candidates, 2, replace=False)
    keys = [point.moves[i]["key"] for i in indices]
    reply = client.estimate(point.game, point.view["actor"], point.view["revision"],
                            seed=int(rng.integers(1, 2**31-1)), samples=trials, keys=keys, open_decks=True)
    a, b = reply["estimates"]
    if [a["key"], b["key"]] != keys:
        raise ValueError("比较动作与返回结果不一致")
    advantage = (a["wins"] - b["wins"]) / trials
    si, sf, ai, af = point.position
    # Retain the acting player's deck and keep per-action facts aligned with
    # the selected pair, including when the pair is in reverse legal order.
    facts = getattr(point.position, "facts", None)
    if facts is not None:
        facts = facts._replace(resources=facts.resources[indices], groups=facts.groups[indices],
                               actions=facts.actions[indices])
    position = Position((si, sf, ai[indices], af[indices]), facts, getattr(point.position, "deck", None))
    position.copy_groups = subset_copy_groups(point.position,indices)
    if getattr(point.position,"rules",None) is not None:
        position.rules = point.position.rules.subset(indices)
    return position, advantage


def sample(client, setup, seed, first, trials):
    rng = np.random.default_rng([seed, 4321])
    cards = {x["id"]:x for x in setup["cards"]}
    client.new("probe", seed, first, setup)
    try:
        history = ([], [])
        v = client.request("decision", game="probe", compact=True)
        data = []
        while v["actor"] != -1:
            point = Point.make("probe", v, history, cards)
            pair = compare_moves(client, point, rng, trials)
            if pair is not None:
                data.append(pair)
            history = advance_history(history, v)
            v, = client.batch([point.step(int(rng.integers(len(point.moves))))])
        return data
    finally:
        client.drop("probe")


def improve(model, pairs, seed, passes):
    """Fit relative policy preference; keep the original feature and value networks fixed."""
    # Random continuations are not independently confirmed. They must never
    # train the protected finishing policy or the legacy specialist heads.
    if model.finishing is not None:
        pairs = [(p,d) for p,d in pairs if not finishing_window(p)]
    if not pairs:
        return model
    flags = {p:p.requires_grad for p in model.parameters()}
    training = model.training
    try:
        return _fit(model,pairs,seed,passes)
    finally:
        for p,enabled in flags.items():
            p.requires_grad_(enabled)
        model.train(training)


def _fit(model, pairs, seed, passes):
    rng = np.random.default_rng(seed)
    for name, p in model.named_parameters():
        p.requires_grad_(name.startswith(("action_input.", "action_norm.", "policy.", "deck_reader.policy.")))
    model.eval()
    optimizer = torch.optim.AdamW([p for p in model.parameters() if p.requires_grad], lr=.0007)
    # Center preference updates on the old odds. Tied comparisons anchor
    # previously learned choices, and only differences supply a direction.
    chunks = []
    rng.shuffle(pairs)
    for start in range(0, len(pairs), 96):
        part = pairs[start:start+96]
        positions = [row[0] for row in part]
        batch, lengths = _batch(positions, torch.device("cpu"))
        advantage = torch.tensor([row[1] for row in part], dtype=torch.float32)
        with torch.no_grad():
            old, _ = scores(model, batch, positions, lengths)
            target = torch.sigmoid(old[:, 0]-old[:, 1] + 5 * advantage)
        chunks.append((batch, positions, lengths, target, .2 + advantage.abs()))
    for _ in range(passes):
        rng.shuffle(chunks)
        for batch, positions, lengths, target, weight in chunks:
            pred, _ = scores(model, batch, positions, lengths)
            delta = pred[:, 0]-pred[:, 1]
            loss = torch.nn.functional.binary_cross_entropy_with_logits(delta, target, weight=weight)
            optimizer.zero_grad(set_to_none=True)
            loss.backward()
            torch.nn.utils.clip_grad_norm_(model.parameters(), 1., error_if_nonfinite=True)
            optimizer.step()
    return model
