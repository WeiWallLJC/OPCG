"""Hold out leaders for a single training run, then compare two frozen nets.

Call verify(client, before_net, after_net, trained_leaders=..., training_seeds=...).
The baseline alone generates a fixed decision panel on separate shuffles.
Only the paired duels count toward the match result. No examples, private
observations or optimization targets leave this module.
"""
from __future__ import annotations

from collections import Counter
from functools import partial
from numbers import Integral
import re

import numpy as np

from deckstore import DeckStore, EXAM_DECKS, PRESETS
from learner.arena import Budget, Episode, paired_result, play
from learner.continuations import CONFIDENT, FOLLOWUPS
from learner.drills import fingerprint
from learner.features import _tag
from learner.model import infer


_FOLLOWUPS = {_tag("phase", phase) for phase in FOLLOWUPS}
_GREEDY = Budget(rate=0., greedy=True, plan_per_seat=0)


def _leader(key):
    if not isinstance(key, str):
        raise ValueError("请输入训练领袖卡号或热门构筑编号")
    leader = key.strip().upper().removeprefix("META-")
    if not re.fullmatch(r"[A-Z]+[0-9]+-[0-9]{3}", leader):
        raise ValueError(f"无法识别训练领袖编号 {key}")
    return leader


def _seed(value):
    if isinstance(value, bool) or not isinstance(value, Integral) or not 0 <= value < 2**31:
        raise ValueError("发牌种子必须是非负的 31 位整数")
    return int(value)


def _schedule(excluded, used, seed, pairs):
    # Select by coverage only, before any model is evaluated. Resolve ties
    # by covering leaders with fewer remaining opponents first.
    pool = [tuple(x.split(":")) for x in EXAM_DECKS.split(",")]
    pool = [p for p in pool if all(_leader(key) not in excluded for key in p)]
    if not pool:
        raise ValueError("本轮训练领袖之外没有可用的检验对阵")
    if pairs is not None and (type(pairs) is not int or not 1 <= pairs <= len(pool)):
        raise ValueError(f"本轮可用检验对阵为 1 至 {len(pool)} 组")
    unseen = {key for pair in pool for key in pair}
    requested = pairs or len(pool)
    chosen = []
    while len(chosen) < requested and (pairs is not None or unseen):
        frequency = Counter(k for pair in pool for k in pair if k in unseen)
        def priority(pair):
            fresh = unseen.intersection(pair)
            return len(fresh), sum(1/frequency[k] for k in fresh)
        match = max(pool, key=priority)
        pool.remove(match)
        unseen.difference_update(match)
        chosen.append(match)

    # Never reuse a training shuffle, nor a panel shuffle in a duel.
    cursor = _seed(seed)
    fresh = []
    while len(fresh) < 2*len(chosen):
        if cursor not in used:
            fresh.append(cursor)
        cursor = (cursor + 1) % 2**31
    return [(a,b,fresh[2*i],fresh[2*i+1],i%2) for i,(a,b) in enumerate(chosen)]


def _preferences(positions, before, after):
    """Raw network argmax on the same legal set, before the repetition guard."""
    counts = Counter(positions=0, changed=0, changed_kind=0, followup=0,
                     followup_changed=0, confident=0, confident_changed=0)
    variation = 0.
    for start in range(0,len(positions),48):
        batch = positions[start:start+48]
        for pos,(old,_),(new,_) in zip(batch,before(batch),after(batch),strict=True):
            i,j = int(old.argmax()), int(new.argmax())
            follow = int(pos[0][0,2]) in _FOLLOWUPS
            confident = bool(old[i] >= CONFIDENT)
            counts.update(positions=1, changed=int(i != j),
                          changed_kind=int(pos[2][i,0] != pos[2][j,0]),
                          followup=int(follow), followup_changed=int(follow and i != j),
                          confident=int(confident), confident_changed=int(confident and i != j))
            variation += .5 * float(np.abs(new-old).sum())
    return dict(counts, variation_sum=variation)


def verify(client, before_net, after_net, *, trained_leaders, training_seeds,
           seed=2860411, pairs=None):
    """Run a frozen, search-free comparison. Pass all leaders and shuffles
    from this run, including any auxiliary data that trained these weights.
    Exclusions apply to this update, not the history of the base model.
    """
    excluded = {_leader(x) for x in trained_leaders}
    used = {_seed(x) for x in training_seeds}
    if not excluded or not used:
        raise ValueError("必须提供本轮训练使用的全部领袖和发牌种子")
    schedule = _schedule(excluded, used, seed, pairs)
    store = DeckStore()
    before, after = partial(infer,before_net), partial(infer,after_net)
    cases, duels, totals = [], [], Counter()
    seen = set()
    for left,right,panel_seed,duel_seed,first in schedule:
        setup = store.setup(client,left,right)
        positions = []
        def collect(batch):
            for pos in batch:
                key = fingerprint(pos)
                if key not in seen:
                    positions.append(pos)
                    seen.add(key)
            return before(batch)

        # Neither the candidate's choices nor a win/loss filter can affect
        # which positions enter the preference comparison.
        panel = Episode(panel_seed,first,candidate=0)
        play(client,setup,[panel],collect,reference=collect,budget=_GREEDY)
        decisions = _preferences(positions,before,after)
        totals.update(decisions)

        games = [Episode(duel_seed,first,candidate=seat) for seat in (0,1)]
        play(client,setup,games,after,reference=before,budget=_GREEDY)
        duels.extend(games)
        cases.append(dict(leaders=[_leader(left),_leader(right)], first=first,
                          panel_seed=panel_seed, seed=duel_seed, decisions=decisions,
                          won_by_seat=[g.final["winner"] == g.candidate for g in games]))

    result = paired_result(duels)
    result.pop("promote")
    leaders = sorted({x for row in cases for x in row["leaders"]})
    unused = sorted({_leader(k) for k in PRESETS} - excluded - set(leaders))
    variation = totals.pop("variation_sum")
    decisions = dict(totals, mean_variation=variation/totals["positions"] if totals["positions"] else None)
    return dict(result=result, decisions=decisions, leaders=leaders, excluded=sorted(excluded),
                unused=unused, training_seeds=len(used), cases=cases, plan_per_seat=0,
                scope="仅排除本轮训练领袖和发牌。固定局面的首选变化不能单独证明胜率提高。")
