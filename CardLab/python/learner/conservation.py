"""Conserve a known cost when the planner cannot distinguish the outcomes.

This only breaks ties between actions the planner already tried. It neither
removes legal moves nor creates training labels. A route that actually wins
more games, or one that depends on a visible trigger, keeps its recommendation.
"""
from __future__ import annotations

from dataclasses import replace

import numpy as np

from .consequences import _battle_modifier, _don_text, _timings
from .selection import preferred


def _field(side):
    return [u for u in (side["leader"],*side["board"],side.get("stage")) if u]


def _in_range(point,move):
    for target in _field(point.view["other"]):
        if target["uid"]==move["target"]:
            return move["amount"]>=target["power"]
    return None


def _cost(point, index, catalog):
    """Use the engine's legal offer and derived costs, never power alone."""
    v, move = point.view, point.moves[index]
    f = point.position.facts
    kind = move["kind"]
    if kind not in ("counter","block","activate","attach","attack"):
        return None
    fact = (v.get("choiceFacts") or {}).get(move["key"],{})
    if fact.get("terminalOutcome")==1 or fact.get("forcedOutcome")==1:
        return None
    me, other = _field(v["me"]), _field(v["other"])
    if any(u.get("id") not in catalog for u in me+other):
        return None
    own = set().union(*(_timings(u,catalog) for u in me))
    if kind=="counter" and f.category=="counter" and "ownDiscard" not in own:
        # The fixed-counter calculation excludes dynamic boosts and events.
        # The caller still requires the identical outcome for free resolution.
        return "counter", "resolve"
    if kind=="block" and f.category=="block" and f.resources[index,2]<0:
        if own & {"knockedOut","allyLeaves","matchingAllyKO","anyKO","damageOrKO"}:
            return None
        return "block", "pass"
    if f.category!="main":
        return None
    hand,don,ready,_ = f.resources[index]
    if kind=="activate" and (hand<0 or don<0):
        if fact.get("emptyTargets") and "ownDiscard" not in own:
            return "empty_targets", "end"
    source = next((u for u in me if u["uid"]==move.get("source")),None)
    if not source:
        return None
    if kind=="attach" and don<0 and source.get("rested"):
        # Another card may restand the recipient or use an attached DON.
        cards = [u["id"] for u in me] + v["me"]["hand"]
        if all(cid in catalog and not _don_text(catalog[cid]) for cid in cards):
            return "idle_don", "end"
    if kind!="attack" or ready>=0:
        return None
    if _in_range(point,move) is not False:
        return None
    # Changes already checks the attacker, defender and leader triggers.
    # Also allow allied auras, attack payments and reactions to a counter event.
    if (source.get("attackTax") or any(_battle_modifier(u,catalog) for u in me+other)
            or own & {"enemyEvent","enemyEventOrTrigger"}):
        return None
    return "short_attack", "end"


def _observed(report):
    """Match bare openings, not another contingent plan with the same index."""
    rows = report.get("alternatives",())
    tree = report.get("tree",{})
    terminal = tree.get("terminal",{})
    if terminal and not terminal.get("screenedOut"):
        # The terminal sample is independent of the initial screen. Its row
        # number refers to the search tree, not the legal move index.
        results = {}
        for trial in terminal.get("results",()):
            results.setdefault(trial["row"],trial)
    else:
        results = dict(enumerate(rows))
    openings = {}
    seen = set()
    for i,move in enumerate(rows):
        index = move["index"]
        if index in seen:
            continue
        seen.add(index)
        r = results.get(i)
        # Keep the original if saving the resource loses a paired win.
        if (not r or not r.get("executed",True) or r.get("unfinished")!=0 or r.get("lost",0)
                or "wins" not in r or "losses" not in r):
            continue
        if r["wins"]+r["losses"]>0:
            openings[index] = (r["wins"],r["losses"])
    return openings


def conserve(point, advice, catalog):
    """Return the same advice unless an observed equivalent saves a resource."""
    f = getattr(point.position,"facts",None)
    report = advice.report
    if (not catalog or f is None or f.category not in ("main","block","counter")
            or report.get("status")!="compared" or report.get("continuation")
            or report.get("conservation") or report.get("extended",{}).get("selected")
            or report.get("combination",{}).get("selected")
            or report.get("tree",{}).get("terminal",{}).get("changed")):
        return advice
    chosen = preferred(advice.scores,point.position)
    if chosen!=report.get("original") or chosen!=report.get("preferred"):
        return advice
    cost = _cost(point,chosen,catalog)
    if not cost:
        return advice
    reason,free = cost
    observed = _observed(report)
    if chosen not in observed:
        return advice
    wins,losses = observed[chosen]
    def measured(i):
        return i in observed and sum(observed[i])==wins+losses

    def comparable(i):
        if not measured(i) or f.groups[i]!=f.groups[chosen]:
            return False
        fact = (point.view.get("choiceFacts") or {}).get(point.moves[i]["key"],{})
        return (observed[i][0]>=wins
                and fact.get("terminalOutcome")!=-1 and fact.get("forcedOutcome")!=-1)

    alternative = next((i for i,m in enumerate(point.moves) if m["kind"]==free and comparable(i)),None)
    if free=="end":
        # Never pass over another plausible use of the turn. For the same
        # attacker, hitting a reachable target can keep the battle live.
        viable = [i for i,m in enumerate(point.moves) if m["kind"]!="end" and i!=chosen
                  and not _cost(point,i,catalog)]
        if viable and (alternative is None or not all(measured(i) and observed[alternative][0]>observed[i][0]
                                                       for i in viable)):
            hits = [i for i in viable if reason=="short_attack" and comparable(i)
                    and point.moves[i]["kind"]=="attack"
                    and (alternative is None or observed[i][0]>=observed[alternative][0])
                    and _in_range(point,point.moves[i])
                    and point.moves[i]["source"]==point.moves[chosen].get("source")]
            alternative = max(hits,key=lambda i:(observed[i][0],advice.scores[i]),default=None)
    if alternative is None:
        return advice
    scores = np.zeros_like(advice.scores)
    scores[alternative] = 1.
    detail = dict(reason=reason, previous=chosen, selected=alternative,
                  wins=[wins,observed[alternative][0]], worlds=wins+losses)
    updated = dict(report,preferred=alternative,conservation=detail)
    if "tree" in updated:
        updated["tree"] = dict(updated["tree"],superseded=True)
    return replace(advice,scores=scores,report=updated,challenger=alternative)
