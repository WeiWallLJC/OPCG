"""Nominate tests from visible discrepancies. Only paired rollouts may label them."""
from __future__ import annotations

from typing import NamedTuple
import numpy as np


class Challenge(NamedTuple):
    """A tagged action pair. Index order and the original Probe stay unchanged."""
    favourite: int
    alternative: int


def nominate(probe):
    """Return one falsifiable, actor-local question, or leave discovery random.

    Do not add up unlike resources, assign them prices, or assume that the
    apparent saving is good strategy. Even an apparently wasted payment can
    be useful later. Keep planner disagreements attached to their own move.
    """
    prior, point = probe.prior, probe.point
    top = probe.first()
    if probe.challenge is not None:
        # Confirmed online disagreements already have their own quota.
        return None
    if probe.question is not None and not probe.same(top,probe.question):
        return Challenge(top, probe.question), "推演发现另一手，尚需复查"
    facts = getattr(point.position, "facts", None)
    if facts is None:
        return None
    group, resources = facts.groups, facts.resources
    same = group == group[top]
    # Changes.resources is ordered by increasing resources retained. Compare
    # complete ordinary counter chains where available, not just card one.
    alt = top
    distinct = np.ones(len(prior),dtype=bool)
    for group in getattr(point.position,"copy_groups",()):
        if top in group:
            distinct[list(group)] = False
    while True:
        preserves = (same & distinct & (resources >= resources[alt]).all(axis=1)
                     & (resources > resources[alt]).any(axis=1))
        if not preserves.any():
            break
        variants = np.flatnonzero(preserves)
        # Prefer changing just the object or amount over changing move kind.
        alt = max(variants, key=lambda j: (
            point.moves[j]["kind"] == point.moves[top]["kind"], probe.mass(j), prior[j]))
    if alt != top:
        reason = ("当前反击的可行性相同，可对照更省资源的选择"
                  if facts.category == "counter" else "两手对可见资源的影响不同")
        return Challenge(top, int(alt)), reason
    if (distinct & ~same).any():
        alt = max(np.flatnonzero(distinct & ~same), key=lambda j:(probe.mass(j),prior[j]))
        return Challenge(top, int(alt)), "换一手会改变当前能否防住"
    return None


def prioritize(points, pool):
    """Order the shuffled confident pool for pop(), keeping random tie breaks."""
    challenges = {}
    for i in pool:
        question = nominate(points[i])
        if question:
            challenges[i] = question[0]

    def priority(i):
        if i not in challenges:
            return (False,)
        q = points[i]
        pair = challenges[i]
        facts = getattr(q.point.position, "facts", None)
        # Test actual dissent and apparent resource losses before merely
        # checking the opposite combat outcome. The confidence is policy
        # mass exposed to a correction, not an estimate of win probability.
        dissent = q.question is not None
        saved = facts is not None and facts.groups[pair[0]] == facts.groups[pair[1]]
        return (True, dissent or saved, q.mass(pair[0]))

    pool.sort(key=priority)
    return challenges
