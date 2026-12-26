"""Matched planning A/B on held-out leader pairings. Never publish model weights."""
from __future__ import annotations

import argparse
from collections import Counter
from functools import partial
import json
from time import perf_counter
from uuid import uuid4

from cardlab import Client, ROOT
from deckstore import DeckStore, EXAM_DECKS, PRESETS
from learner.arena import Budget, Episode, paired_result, play
from learner.model import infer
from learner.opponent import Opponent


def schedule(rounds, seed, skip=0):
    pairs = EXAM_DECKS.split(",")
    n = len(PRESETS)//2
    if skip < 0 or not 1 <= rounds <= len(pairs)//n-skip or not 1 <= seed < 2**31-len(pairs):
        raise ValueError("轮数或种子超出范围")
    for i,pair in enumerate(pairs[n*skip:n*(skip+rounds)]):
        left,right = pair.split(":")
        yield left,right,seed+i,i%2


def duel(client, predict, rounds=1, seed=708031, per_seat=2, skip=0):
    all_games, cases, totals = [], [], Counter()
    store = DeckStore()
    for left,right,s,first in schedule(rounds,seed,skip):
        setup = store.setup(client,left,right)
        games = [Episode(s,first,candidate=seat) for seat in (0,1)]
        started = perf_counter()
        play(client,setup,games,predict,reference=predict,legacy_reference=True,
             budget=Budget(greedy=True,plan_per_seat=per_seat))
        elapsed = perf_counter()-started
        wins = sum(g.final["winner"] == g.candidate for g in games)
        count = games[0].counts+games[1].counts
        detail = {k:v for k,v in count.items() if k.startswith(("tree_","legacy_","plan_"))}
        totals.update(detail)
        cases.append(dict(pair=[left,right],seed=s,first=first,wins=wins,counts=detail,
                          won_by_seat=[g.final["winner"] == g.candidate for g in games],
                          decisions=[g.final["revision"] for g in games],seconds=round(elapsed,2)))
        print(left,right,wins,"/2",detail.get("tree_branches",0),"branches",round(elapsed,1),"s",flush=True)
        all_games.extend(games)
    summary = paired_result(all_games)
    summary.pop("promote")  # This compares planning systems, not learned checkpoints.
    return dict(pairs=cases,counts=dict(totals),result=summary)


def main():
    import torch
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--model",default="learn-007")
    parser.add_argument("--rounds",type=int,default=1)
    parser.add_argument("--skip-rounds",type=int,default=0)
    parser.add_argument("--seed",type=int,default=708031)
    parser.add_argument("--per-seat",type=int,default=2,choices=range(1,9))
    args = parser.parse_args()
    torch.set_num_threads(1)
    ai = Opponent(ROOT,args.model)
    with Client(timeout=90) as c:
        report = duel(c,partial(infer,ai.net),args.rounds,args.seed,args.per_seat,args.skip_rounds)
    report["config"] = vars(args)
    dest = ROOT / "obj" / ("league-planning-"+uuid4().hex[:10]+".json")
    dest.parent.mkdir(parents=True,exist_ok=True)
    dest.write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
    print(dest,report["result"],report["counts"])


if __name__=="__main__":
    main()
