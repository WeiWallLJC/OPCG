"""Within-turn credit assignment for paired training.

Sample adjacent choices without using the game result. Verify later choices
first. Earlier actions face the same observation-bound policy in both arms,
including the veto control. A reference to a later sample is not a label.
"""
from __future__ import annotations

from dataclasses import dataclass
from collections import deque

from .decision_tree import Decision, Plan, visible_key


def edges(points, repeats):
    """Only consecutive genuine choices. Never cross a player's decision."""
    result = {}
    for i, (a,b) in enumerate(zip(points,points[1:])):
        if i in repeats or i+1 in repeats:
            continue
        v,w = a.point.view,b.point.view
        if (v["actor"] != w["actor"] or v["turn"] != w["turn"]
                or getattr(a,"segment",0) != getattr(b,"segment",0)
                or v["phase"] == "mulligan" or v["revision"] >= w["revision"]
                or a.point.game != b.point.game):
            continue
        if visible_key(v,a.point.moves) != visible_key(w,b.point.moves):
            result[i] = i+1
    return result


def _pair(probe):
    """Prefer the observed continuation without testing duplicate copies."""
    top = probe.first()
    for j in (probe.played,probe.challenge,probe.question):
        if j is not None and not probe.same(j,top):
            return top,j
    return top,max(probe.options(top),key=probe.mass)


def reserve(points, links, chosen, reserved, slots, rng):
    """Spend directed slots beside existing probes. Keep random coverage."""
    selected = set(chosen)
    extra = {}
    while slots:
        options = []
        for i,j in links.items():
            need = [k for k in (i,j) if k not in selected]
            if not need or len(need)>slots:
                continue
            q = points[i]
            if i in reserved and not any(q.same(q.played,k) for k in reserved[i]):
                continue
            # Favour links with an actual policy disagreement. Either end
            # may be the initial suggestion. Do not inspect terminal results.
            disputed = any(not points[k].same(points[k].played,points[k].first())
                           or points[k].challenge is not None for k in (i,j))
            continuation = points[j].point.view["phase"] != "main"
            options.append(((disputed, len(need)==1, continuation, rng.random()), need))
        if not options:
            break
        _, need = max(options)
        for k in need:
            q = points[k]
            extra[k] = _pair(q)
            selected.add(k)
        slots -= len(need)
    return extra


@dataclass(frozen=True)
class Lesson:
    plan: Plan
    revision: int
    label: str


def certified(probe, pair, check):
    """Build a policy patch only after fresh outcomes and the veto test."""
    if not check["accepted"] or not check["advantage"]:
        return None
    from .arena import label
    p = probe.point
    v = p.view
    win = pair[int(check["advantage"]<0)]
    decision = Decision(visible_key(v,p.moves),win,p.moves[win]["kind"])
    tail = ()
    # A different opening may never reach the observed continuation.
    if (probe.lesson is not None and probe.same(win,probe.played) and
            check.get("sequence",{}).get("complete",0)):
        tail = probe.lesson.plan.actions
    return Lesson(Plan(v["actor"],v["turn"],(decision,)+tail),v["revision"],label(p,win))


def batches(tasks, parents, limit, pending=()):
    """Keep backwards cursor order per game and finish dependencies first."""
    if not parents and not pending:
        for start in range(0,len(tasks),limit):
            yield tasks[start:start+limit]
        return
    queues = {}
    for job in tasks:
        queues.setdefault(job[1].point.game,deque()).append(job)
    while queues:
        block = []
        blocked = set()
        for name,queue in list(queues.items()):
            while queue and len(block)<limit:
                probe = queue[0][1]
                if id(probe) in blocked:
                    break
                if id(probe) in parents:
                    blocked.add(id(parents[id(probe)]))
                block.append(queue.popleft())
                # Keep the actual cursor after an untested predecessor.
                # It can be rewound if this later choice passes the veto.
                if id(probe) in pending:
                    break
            if not queue:
                del queues[name]
            if len(block)==limit:
                break
        yield block


def earlier(episode, probe, lesson, simulations):
    """Preselect an arm without examining future outcomes or the hidden deal."""
    pair = _pair(probe)
    from .continuations import _seeds
    import numpy as np
    rng=np.random.default_rng([episode.seed,probe.index,0xC51D])
    probe.lesson = lesson
    return episode,probe,pair,_seeds(rng,simulations//2)


class Intervention:
    """One branch, one preverified suffix. Departure returns to the model."""
    def __init__(self, lesson):
        self.cursor = lesson.plan.cursor()
        self.changed = False

    def choose(self, point, probs, selector):
        from .selection import preferred
        index = self.cursor.choose(point.view,point.moves,probs)
        if index is None:
            return selector.choose(point.view,point.moves,probs,point.position)
        actual = selector.commit(point.view,point.moves,index)
        if actual != index:
            self.cursor.cancel()
        elif actual != preferred(probs,point.position):
            self.changed = True
        return actual

    def stats(self):
        return (self.cursor.position>0 and self.cursor.valid,
                self.cursor.done and self.cursor.valid, self.changed)


def results(episode, probe, pair, check, fresh_hits):
    """Count all deals. Never filter by whether a given path was reached."""
    if probe.lesson is None:
        return
    c = episode.counts
    c["sequence_conditioned"] += 1
    # An identical physical copy can represent the played opening. The
    # suffix itself still has to match its exact visible decision key.
    i = next(k for k,arm in enumerate(pair) if probe.same(arm,probe.played))
    hits = fresh_hits[i::2]
    seen = sum(t[0] for t in hits)
    complete = sum(t[1] for t in hits)
    changed = sum(t[2] for t in hits)
    selected = check["accepted"] and int(check["advantage"]<0)==i
    check["sequence"] = dict(next_revision=probe.lesson.revision,
        next_action=probe.lesson.label, depth=1+len(probe.lesson.plan.actions),
        matched=seen, complete=complete, changed=changed, worlds=len(hits))
    c.update(sequence_retested=int(bool(hits)),sequence_reached=int(bool(complete)),
             sequence_applied=int(bool(changed)),sequence_verified=int(bool(selected and complete)),
             sequence_opposed=int(bool(check["accepted"] and not selected and complete)))
