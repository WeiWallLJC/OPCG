"""Sparse rules for one visible card. The caller controls which cards are known.

One row per ability and instruction carries its timing, operation, aim and
amount/count together. Extra rows retain each constraint, selector, payment,
keyword and continuous modifier in that same context. Only wire defaults
that are identical to an omitted property are elided. The regular card
encoder supplies printed stats and identity separately.

IDs:     path, field, timing, operation, aim, categorical value.
Numbers: raw value, scaled value, numeric, boolean, ability, step, item, filter hint.
Ability, step and list item positions are one-based, or zero if inapplicable.
Steps in the alternative plan have a distinct path. The raw value is for
exact supervision; use the scaled value for the neural input.
"""
from __future__ import annotations

from copy import deepcopy
from functools import lru_cache
from hashlib import blake2b
from zlib import crc32

import numpy as np


SCHEMA = "cardlab.effect-tokens.v1"
VOCAB = 16384
TOKEN_FIELDS = 6
NUM_FIELDS = 8

# Card.Id and Card.Name never participate in the encoding. A name *inside*
# an effect, e.g. where.excludedName, is part of that rule and is retained.
_RULES = ("abilities", "modifiers", "passive", "keywords", "copyLimit",
          "deckTrait", "maxDeckCost", "maxDeckEventCost", "donDeckSize")
_ABILITY_DEFAULTS = {"minAttached": 0, "maxHand": 100, "donCost": 0,
                     "optional": False, "maxCost": 100}
_PLAN_DEFAULTS = {"allowDiscardInstead": False}
_STEP_DEFAULTS = {"all": False}
_TESTS = frozenset(("anyZeroCost", "fewerUnits", "emptyDeck", "whileSourceRested",
                    "behindDon", "donBehind", "handDeficit", "boardDeficit",
                    "differentNames", "eitherPower", "eitherDon", "trashAtLeast",
                    "lessLife", "atMostLife", "rivalTurnOnly", "leaderAttribute",
                    "whileActive", "whileRested", "leaderName", "opponentOnly"))

# Generated against all 3,043 rule definitions. In descending vocabulary
# size, pick the first CRC seed assigning distinct tags within the domain
# and avoiding every tag already assigned in earlier domains. Keep these
# stable across runs and card subsets. Check new terms before expanding.
_SEED = {"field": 4, "label": 50869, "op": 2851, "path": 18, "when": 21, "aim": 0}


@lru_cache(maxsize=8192)
def tag(domain, value):
    """Stable tags for paths, fields, when/op/aim and label values; 0 is padding."""
    if value is None:
        return 0
    return 1 + crc32(f"{domain}:{value}".encode("utf8"), _SEED.get(domain, 0)) % (VOCAB-1)


def _arrays(rows, width, dtype):
    # bytes-backed storage prevents callers from re-enabling writes on a
    # shared array. A card without effects contributes no padding tokens.
    data = np.asarray(rows, dtype=dtype).tobytes()
    return np.frombuffer(data, dtype=dtype).reshape(-1, width)


def _encode(card):
    ids, nums = [], []

    def emit(path, field, value, ctx, item=0, condition=False):
        ability, step, timing, op, aim = ctx
        flag = isinstance(value, bool)
        numeric = not flag and isinstance(value, (int, float))
        raw = value if numeric or flag else 0
        # Power and counter values are in thousands. Ordinary payments,
        # draw counts, life and cost limits are expressed in single units.
        scale = 1 if flag else 10000 if abs(raw) > 100 else 10
        label = tag("label", value) if not numeric and not flag else 0
        ids.append((tag("path", path), tag("field", field), timing, op, aim, label))
        nums.append((raw, raw/scale, numeric, flag, ability, step, item, condition))

    def walk(path, field, value, ctx, item=0, condition=False):
        if value is None:
            return
        if isinstance(value, dict):
            # A non-null, empty filter can still denote an unrestricted
            # target. Preserve its existence as a distinct token.
            if not value:
                emit(path, field, "{}", ctx, item, condition)
            # This marks selectors and thresholds, not their truth value.
            # Nested instructions such as a discount have effect values as
            # well as filters. Keep the latter distinct from the magnitude.
            nested = condition or field not in (
                "modifiers", "passive", "discount", "protect", "trashBonus",
                "boardBonus", "partner", "handDiscount", "saveByDiscard",
                "powerPerTrashGroup", "ownPowerPerTrashGroup")
            for key in sorted(value):
                walk(f"{path}.{field}", key, value[key], ctx, item, nested)
        elif isinstance(value, (list, tuple)):
            for j, child in enumerate(value, 1):
                walk(path, field, child, ctx, j, condition)
        else:
            test = condition or field in _TESTS or field.startswith(("min", "max", "require", "only"))
            emit(path, field, value, ctx, item, test)

    def operation(path, ab, index, step, timing):
        name = "count" if step else "amount"
        op = ab.get("op", "sequence" if ab.get("plan") else None)
        ctx = (index, step, timing, tag("op", op), tag("aim", ab.get("aim", "none")))
        emit(path, name, ab.get(name, 1), ctx)
        defaults = _STEP_DEFAULTS if step else _ABILITY_DEFAULTS
        for k in sorted(ab):
            if k in ("op", "aim", "when", name, "plan") or ab[k] == defaults.get(k):
                continue
            walk(path, k, ab[k], ctx)
        plan = ab.get("plan") or {}
        for k in sorted(plan):
            if k in ("steps", "alternative") or plan[k] == _PLAN_DEFAULTS.get(k):
                continue
            walk(path+".plan", k, plan[k], ctx, condition=True)
        for branch in ("steps", "alternative"):
            for j, instruction in enumerate(plan.get(branch) or (), 1):
                operation(path+".plan."+branch, instruction, index, j, timing)

    for i, ability in enumerate(card.get("abilities") or (), 1):
        operation("abilities", ability, i, 0, tag("when", ability.get("when")))
    empty = (0, 0, 0, 0, 0)
    for field in _RULES[1:]:
        value = card.get(field)
        if field == "keywords" and isinstance(value, str):
            value = [s.strip() for s in value.split(",") if s.strip() not in ("", "none")]
        walk("card", field, value, empty)
    tags = _arrays(ids, TOKEN_FIELDS, np.int32)
    numbers = _arrays(nums, NUM_FIELDS, np.float32)
    digest = blake2b(digest_size=16, person=b"cardlab-efx-v1")
    digest.update(tags.tobytes())
    digest.update(numbers.tobytes())
    return digest.digest(), tags, numbers


_cache = {}


def effect_data(card):
    """Return (stable rules key, immutable IDs, immutable numbers).

    A card ID is only a cache index. Compare with a private snapshot to
    detect changed rules even when the caller edits a nested list in place.
    """
    cid = card.get("id")
    hit = _cache.get(cid)
    if hit is not None and hit[0] == card:
        return hit[1]
    entry = _encode(card)
    if len(_cache) >= 8192:
        _cache.clear()
    _cache[cid] = (deepcopy(card), entry)
    return entry


def effect_tokens(card):
    return effect_data(card)[1:]


def rule_key(card):
    return effect_data(card)[0]
