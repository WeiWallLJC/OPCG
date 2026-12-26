"""Test an effect decision that only exists on an unplayed branch."""
from __future__ import annotations

from contextlib import suppress
from uuid import uuid4

import numpy as np

from .decision_tree import visible_key
from .search import Point, advance_history
from .selection import preferred


def _question(client,catalog,predict,root,name,view,rng):
    """Walk the actor's own effect chain, never through an opponent reply."""
    from .continuations import Probe, candidates, safe_history
    from .revision import disagreements
    history = safe_history(root)
    turn,seat = root.view["turn"],root.view["actor"]
    fn = predict[seat] if isinstance(predict,tuple) else predict
    seen = set()
    prompts = []
    while view["actor"]==seat and view["turn"]==turn and view["phase"]=="effect":
        point = Point.make(name,view,history,catalog)
        key = visible_key(view,point.moves)
        if key in seen:
            break
        seen.add(key)
        choice = 0
        if len(point.moves)>1:
            prior = fn([point.position])[0][0]
            choice = preferred(prior,point.position)
            q = Probe(point,prior,choice,-1,baseline=choice)
            options = q.options(choice)
            # Prefer testing a real disagreement. Identical hand slots can
            # collectively outrank the highest single card. Neither ranking
            # is a label and the third-arm veto applies here as usual.
            single = int(prior.argmax())
            if not q.same(choice,single):
                return q,(choice,single)
            if options:
                prompts.append(q)
                payment = point.moves[choice]["kind"]
                if not (payment.endswith("Cost") or payment in ("pay","don")):
                    break
        history = advance_history(history,view)
        view = client.batch([point.step(choice)])[0]
    if not prompts:
        return
    # Cost and target are separate questions. Pick before observing any
    # outcomes, and rewind just this sampled game if a cost was selected.
    q = prompts[int(rng.integers(len(prompts)))]
    distance = view["revision"]-q.point.view["revision"]
    if distance:
        client.undo(name,distance)
    alt = disagreements(predict,[q]).get(0)
    return q,((q.first(),alt[0]) if alt else candidates(q.prior,rng,q))


def review(client,catalog,predict,episode,probe,source,seeds,trials,available):
    """Resample before exploring, then use new paired deals at the child."""
    from .continuations import MAX_WORLDS, _proof_kind, _retest, _seeds
    if available-1 < 2*len(seeds):
        return
    root = probe.point
    v = root.view
    rng = np.random.default_rng([0xEFFE,*seeds])
    seed, = _seeds(rng,1,seeds)
    name = "effect_"+uuid4().hex
    try:
        _,view = client.batch([dict(op="sampledFork",game=source,to=name,revision=v["revision"],
                                   seat=v["actor"],seed=seed,assumeDecks="open"),
                               root.step(probe.inspect_arm,name)])
        question = _question(client,catalog,predict,root,name,view,rng)
        if question is None:
            return
        q,pair = question
        # Precommit before the first result. When grouping common cards
        # reverses the ranking, spend the supported full retest budget on
        # that one disputed effect. No extra retest after a failed result.
        split = bool(getattr(q.point.position,"copy_groups",())) and not q.same(
            q.first(),int(q.prior.argmax()))
        worlds = MAX_WORLDS if split else trials
        job = (None,q,pair,_seeds(rng,len(seeds),[*seeds,seed]))
        (_,_,result), = _retest(client,[job],catalog,predict,
                                {name:q.point.view["revision"]},worlds,available-1)
        episode.counts.update(effect_questions=1,branches=result["branches"],
                              effect_branches=result["branches"],
                              effect_split=int(split),effect_worlds=result.get("recheck_worlds",0))
        if proof:=result.get("attribution"):
            episode.counts.update(attribution_checked=1,attribution_risky=int(bool(proof["risk"])),
                                  attribution_confirmed=int(proof["accepted"]),
                                  attribution_rejected=int(not proof["accepted"]),
                                  attribution_branches=proof["branches"])
        if result["accepted"]:
            # This was not a real game. Zero explicitly masks the value
            # target. Only a rechecked two-arm preference leaves the fork.
            episode.branch_comparisons.append(((q.point.position,q.prior,0.),
                                               (*pair,result["advantage"])))
            # The fork selecting this child is shared by all descendant deals.
            # An older review without draw provenance cannot establish independence.
            if hasattr(episode,"branch_sources"):
                draws = getattr(q,"proof_seeds",())
                source = (seed,*draws) if draws and seed not in draws else ()
                episode.branch_sources.append(source)
                if hasattr(episode,"branch_kinds"):
                    episode.branch_kinds.append(_proof_kind(result) if source else "")
            episode.counts.update(effect_confirmed=1,effect_overturned=int(result["advantage"]<0))
            return result["advantage"]<0
    finally:
        with suppress(Exception):
            client.drop(name)
