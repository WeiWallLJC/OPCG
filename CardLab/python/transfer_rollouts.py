"""Independent paired rollouts for unseen visible positions.

The caller fixes the position, two legal move indices and all hidden-world
seeds before evaluation. Both arms share the uncalibrated policy for all
subsequent decisions. The scorer neither learns nor selects additional arms.
"""
from functools import partial
from numbers import Integral

import numpy as np

from learner.continuations import MAX_WORLDS, Probe, _run
from learner.model import infer


def _summary(results, seat, turn):
    """Aggregate whole pairs in input order. A missing outcome is not a loss."""
    wins, immediate, votes, immediate_votes = [0,0], [0,0], [0,0], [0,0]
    paired = 0
    for a,b in zip(results[::2],results[1::2],strict=True):
        if any(x[0] not in (-1,0,1) for x in (a,b)):
            raise ValueError("推演胜者无效")
        if a[0]==-1 or b[0]==-1:
            continue
        paired += 1
        outcomes = [x[0]==seat for x in (a,b)]
        current = [won and x[2]==turn for won,x in zip(outcomes,(a,b))]
        for i in (0,1):
            wins[i] += int(outcomes[i])
            immediate[i] += int(current[i])
            votes[i] += int(outcomes[i] and not outcomes[1-i])
            immediate_votes[i] += int(current[i] and not current[1-i])

    worlds = len(results)//2
    delta = wins[0]-wins[1]
    immediate_delta = immediate[0]-immediate[1]
    # Do not use timing to break a tied aggregate when a move sacrificed
    # a win on even one of the paired deals. No verdict on incomplete data.
    signal, gap = "none", 0
    if worlds==paired:
        if delta:
            signal, gap = "terminal", delta
        elif not any(votes) and immediate_delta:
            signal, gap = "immediate", immediate_delta
    return dict(worlds=worlds,paired=paired,unfinished=worlds-paired,
                wins=wins,losses=[paired-w for w in wins],immediate=immediate,
                votes=votes,immediate_votes=immediate_votes,
                delta=delta,immediate_delta=immediate_delta,
                signal=signal,direction=(gap>0)-(gap<0))


def run_pairs(client, point, pair, seeds, catalog, net):
    """Compare A vs B from the current actor's perspective, with open deck lists.

    Return JSON-ready counts. Positive deltas favour A. Direction is a
    descriptive sign, not an acceptance threshold or an independent win rate.
    The cursor stays on the original decision, even when simulation fails.
    """
    seat,turn = point.view["actor"],point.view["turn"]
    if seat not in (0,1) or point.view.get("seat",seat)!=seat:
        raise ValueError("评测必须从当前决策方视角开始")
    if getattr(net,"calibration",None) is not None:
        raise ValueError("对照续打需要不含待测校正层的冻结模型")
    pair,seeds = tuple(pair),tuple(seeds)
    def valid(n,stop):
        return isinstance(n,Integral) and not isinstance(n,bool) and 0<=n<stop
    if len(pair)!=2 or not all(valid(i,len(point.moves)) for i in pair):
        raise ValueError("需要两个合法的操作下标")
    if not seeds or not all(valid(s,2**31) for s in seeds) or len(set(seeds))!=len(seeds):
        raise ValueError("每组发牌都需要独立的非负 31 位种子")
    pair = tuple(map(int,pair))
    # A neutral placeholder is only used for the equivalence check in _run.
    # The first moves were already chosen by the caller.
    probe = Probe(point,np.full(len(point.moves),1/len(point.moves)),pair[0],0)
    if probe.same(*pair):
        raise ValueError("不能比较同一操作的等价副本")
    predict = partial(infer,net)
    results = []
    for start in range(0,len(seeds),MAX_WORLDS):
        group = seeds[start:start+MAX_WORLDS]
        chunk = [(None,probe,pair,group)]
        block = _run(client,chunk,catalog,predict,{point.game:point.view["revision"]})
        if len(block)!=2*len(group):
            raise RuntimeError("评测缺失分支，无法配对")
        results.extend(block)
    return _summary(results,seat,turn)
