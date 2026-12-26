"""Re-examine old/new disagreements using fresh training positions only."""
from __future__ import annotations

from collections import defaultdict
from contextlib import suppress
from functools import partial
from itertools import chain
from uuid import uuid4

from .arena import label
from .coach import review_policy
from .continuations import recheck_pair
from .drills import fingerprint
from .experience import remember
from .model import infer
from .search import Point


def replay_group(client, setup, examples, model, budget):
    """Worker-side paired rollouts. The parent supplies an alternative, never a label."""
    base = "practice_"+uuid4().hex
    catalog = {c["id"]:c for c in setup["cards"]}
    results = []
    client.new(base,seed=17,setup=setup)
    try:
        for entry in examples:
            cursor = "challenge_"+uuid4().hex
            try:
                v = entry["view"]
                if not 2_001_000_000 <= entry["seed"] < 2_009_000_000:
                    raise ValueError("只允许补练专用分区的局面")
                snap = client.request("drillReplay",game=base,to=cursor,
                                      seed=entry["seed"],first=entry["first"],revision=entry["revision"])
                point = Point.make(cursor,snap["view"],tuple(snap["histories"]),catalog)
                key = fingerprint(point.unfiltered(catalog).position)
                if (v != snap["view"] or entry["history"]!=snap["histories"][v["actor"]]
                        or key[0]&1):
                    raise ValueError("补练局面与原可见信息或训练分区不符")
                (prior,_), = infer(model,[point.position])
                pair = (entry["new"],entry["old"])
                result = recheck_pair(client,point,catalog,partial(infer,model),pair,
                                      seed=entry["comparison_seed"],
                                      screen_worlds=max(4,budget.simulations//2),
                                      recheck_worlds=max(10,budget.recheck_worlds))
                # A practice probe has no played-game value target.
                sample = (((point.position,prior,0.),(*pair,result["advantage"]))
                          if result["accepted"] else None)
                results.append((sample,dict(seed=entry["seed"],revision=entry["revision"],
                                categories=entry["categories"],turn=v["turn"],actor=v["actor"],
                                moves=[label(point,i) for i in pair],**result)))
            finally:
                with suppress(Exception):
                    client.drop(cursor)
    finally:
        client.drop(base)
    return results


def _replace_retested(bank, samples):
    """Share the same replacement rules as regular matched self-play."""
    remember(bank, samples)


def revisit(execute,folder,args,setups,parent,model,optimizer,weights,bank,memory,rng,budget,total):
    """Only train on a confirmed difference, never on the regression flag itself."""
    from .regression import repairs,training_check
    settings = dict(games=64)
    before = training_check(folder,args,setups,parent,model,**settings)
    examples = repairs(folder,args,setups,parent,model,limit=24,**settings)
    grouped = defaultdict(list)
    for entry in examples:
        # New paired worlds even if another check revisits this position.
        entry["comparison_seed"] = [0xAABB,total,entry["seed"],entry["revision"]]
        grouped[entry["deck"]].append(entry)
    jobs = []
    for deck,rows in grouped.items():
        size = min(len(rows),args.workers)
        for i in range(size):
            jobs.append(dict(op="revisit",setup=setups[deck],model=weights,
                             examples=rows[i::size],budget=budget))
    outcomes = list(chain.from_iterable(execute(jobs))) if jobs else []
    logs = [log for _,log in outcomes]
    samples = [sample for sample,_ in outcomes if sample is not None]
    review = None
    after = before
    if samples:
        # Keep the freshest estimate for this exact state and pair, even
        # when the two controllers have exchanged their preferences.
        _replace_retested(bank, samples)
        from .step_guard import PolicyCheck
        inspector = PolicyCheck(model,memory,bank) if model is not None else None
        review = review_policy(model,optimizer,bank,inspector.controls(memory) if inspector else memory,rng)
        if inspector:
            review["validation"] = inspector.finish(optimizer)
        after = training_check(folder,args,setups,parent,model,**settings)
    return dict(games=total,before=before,after=after,tried=len(logs),
                controls=sum("control" in row for row in logs),
                control_vetoes=sum("control" in row and not row["accepted"] for row in logs),
                risks=sum(bool(row["categories"]) for row in logs),
                accepted=len(samples),parent_better=sum(test[2]<0 for _,test in samples),
                branches=sum(q["branches"] for q in logs),review=review,comparisons=logs)


def verdict(arena,exam):
    """A new opponent requires two independent checks on the same frozen weights."""
    return {**arena,"arena_passed":bool(arena["promote"]),
            "regression_passed":bool(exam["passed"]),
            "promote":bool(arena["promote"] and exam["passed"])}
