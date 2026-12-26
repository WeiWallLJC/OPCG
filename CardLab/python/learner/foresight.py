"""Bounded lookahead, conditioned exclusively on the deciding player's view.

Every first move faces the same hypothesized opposing hand and draw orders.
The simulation policy observes only its current seat. It does not recursively
call the planner or reach into a real opponent's model, hand or deck.
"""
from __future__ import annotations

from collections import Counter
from dataclasses import dataclass, field
from hashlib import blake2b
from uuid import uuid4

import numpy as np

from cardlab import BatchError, EngineError
from .belief import observe, rival_deck
from .search import BranchBatch, Point, advance_history
from .selection import Selector, ordered, preferred
from .threats import defense_move, include_threat, threat_move, threat_moves


@dataclass(frozen=True)
class Horizon:
    worlds: int
    width: int
    steps: int

    def __post_init__(self):
        if not (2 <= self.worlds <= 8 and 2 <= self.width <= 6 and 1 <= self.steps <= 128):
            raise ValueError("推演预算超出范围")


LIVE = Horizon(4, 3, 64)
PRACTICE = Horizon(3, 2, 40)


def candidates(point, probs, width):
    """Retain the favourite. Compare distinct decisions before equivalent copies."""
    moves = point.moves
    order = ordered(point, probs)
    if len(order) <= width:
        return order
    chosen, kinds = [], set()
    for i in order:
        kind = moves[i]["kind"]
        if kind not in kinds:
            chosen.append(i)
            kinds.add(kind)
            if len(chosen) == width:
                return chosen
    # Prefer a different card to spending the third line on the same
    # counter in another slot. Keep the actual hand index for execution.
    from .continuations import _signature
    tried = {_signature(point.view, moves[i]) for i in chosen}
    for i in order:
        key = _signature(point.view, moves[i])
        if key not in tried:
            tried.add(key)
            chosen.append(i)
            if len(chosen) == width:
                return chosen
    for i in order:
        if i not in chosen:
            chosen.append(i)
            if len(chosen) == width:
                break
    return chosen


def _sampling_key(point):
    # Keep paired deals stable across additive feature upgrades. Observations
    # used for inference/cache identity still distinguish the rule inputs.
    if isinstance(point,Point):
        return point.information_key(rules=False)[1]
    return point.information_key()[1]


def _seeds(point, count):
    # The digest covers the encoded ACTOR view, including legal actions and
    # known deck counts. Never use the true shuffle seed or a process RNG.
    key = _sampling_key(point)
    raw = blake2b(key, digest_size=16, person=b"cardlab-ahead-v1").digest()
    rng = np.random.default_rng(int.from_bytes(raw, "little"))
    return [int(x) for x in rng.choice(2**31-2, count, replace=False)+1]


def _independent(point, exclude, n, tag=b"tree-confirm"):
    key = _sampling_key(point)
    raw = blake2b(key, digest_size=16, person=tag).digest()
    rng = np.random.default_rng(int.from_bytes(raw,"little"))
    used, result = set(exclude), []
    while len(result) < n:
        seed = int(rng.integers(1,2**31-1))
        if seed not in used:
            result.append(seed)
            used.add(seed)
    return result


def _completed(row):
    return all(x.cursor is None or (x.cursor.done and x.cursor.valid) for x in row)


def _extra_cost(point, original, proposed):
    """An unchanged immediate result would cost an extra card or resource.

    Different ways of paying a necessary counter can preserve different
    cards. Only flag an extra payment over a free settlement. Events and
    variable powers are excluded by the ordinary counter calculation.
    """
    facts = getattr(getattr(point,"position",None), "facts", None)
    if facts is None or original == proposed or facts.groups[original] != facts.groups[proposed]:
        return False
    if facts.category == "counter":
        if point.moves[original]["kind"] != "resolve":
            return False
    elif facts.category not in ("ready", "search", "main", "block"):
        return False
    before, after = facts.resources[original], facts.resources[proposed]
    return bool((before >= after).all() and (before > after).any())


def _history(point):
    # In the actor's sampled world even the *history* of the other seat
    # must not contain any private observation from the actual opponent.
    seat = point.view["actor"]
    visible = point.history[seat]
    public = [e for e in visible if e.get("audience", -1) < 0]
    return advance_history((visible,public) if seat == 0 else (public,visible), point.view)


@dataclass
class _Line:
    name: str
    history: tuple
    selector: Selector = field(default_factory=lambda: Selector(branch=True))
    result: float | None = None
    won: int = 0
    lost: int = 0
    reply: set = field(default_factory=set)
    steps: int = 1
    turns: int = 0
    cursor: object | None = None
    timeline: object | None = None
    intent: object | None = None
    boundary: tuple | None = None


def _advance(client, origin, lines, views, catalog, predict, horizon, *, deep=False, tree=None,
             finish=False, check_pass=None, prefixes=None, defend=False):
    seat = origin["actor"]
    pending = lines
    shared = []
    while pending:
        batch = BranchBatch(catalog)
        needs, forced = [], []
        for line, v in zip(pending, views, strict=True):
            line.turns = v["turn"] - origin["turn"]
            if hasattr(line.cursor,"observe"):
                line.cursor.observe(v)
            if v["actor"] == -1:
                if v["winner"] not in (0,1):
                    raise RuntimeError("推演分支未正常结束")
                line.won = int(v["winner"] == seat)
                line.lost = 1 - line.won
                line.result = float(line.won - line.lost)
                continue
            if line.turns and line.boundary is None and getattr(line.cursor,"observe_board",False):
                from .combinations import boundary
                line.boundary = boundary(v,seat)
            if finish and (line.turns or line.steps >= horizon.steps):
                # A surviving defender, an unresolved effect and a new turn
                # are never evidence of a win on the attacking turn.
                line.result = 0.
                continue
            stop = line.steps >= (256 if deep else horizon.steps) or (not deep and line.turns >= 2)
            if not stop and len(v["actions"]) == 1 and not v["actions"][0].get("don"):
                forced.append((line, Point(line.name, v, line.history, v["actions"], ()), 0))
                continue
            p = batch.point(line.name, v, line.history)
            if not stop and len(p.moves) == 1:
                forced.append((line, p, 0))
            else:
                needs.append((line, p, stop))
        scored = predict([p.position for _,p,_ in needs]) if needs else []
        decisions = []
        for (line, p, stop), (probs, value) in zip(needs, scored, strict=True):
            if stop:
                # Leaf values are estimates, not extra wins. Use the correct
                # perspective even if effect windows retain or change priority.
                line.result = float(value) if p.view["actor"] == seat else -float(value)
            else:
                use = None
                if finish and p.view["actor"] == seat and p.view["phase"] == "main":
                    use = threat_move(p,probs)
                    if use is None:
                        line.result = 0.
                        continue
                if defend and p.view["actor"]!=seat:
                    use = defense_move(p,probs,catalog)
                if line.cursor is not None and not line.cursor.done:
                    use = line.cursor.choose(p.view, p.moves, probs)
                if use is None and line.intent is not None:
                    use = line.intent.choose(p,probs,catalog)
                if (use is None and check_pass is not None and p.view["phase"] == "main"
                        and p.view["other"].get("life") in (0,1)
                        and p.moves[preferred(probs,p.position)]["kind"] == "end"):
                    use = check_pass(p,probs)
                if use is None:
                    chosen = line.selector.choose(p.view,p.moves,probs,p.position)
                else:
                    chosen = line.selector.commit(p.view,p.moves,use)
                    if chosen != use:
                        if line.cursor is not None:
                            line.cursor.cancel()
                        line.intent = None
                forced.append((line, p, chosen))
                if tree is not None and tree.available:
                    decisions.append((line, p, probs, chosen))
        if tree is not None and decisions:
            forced.extend(tree.expand(client, decisions))
        pending, req = [], []
        groups, completed = {}, {}
        for line, p, i in forced:
            if line.timeline is not None:
                line.timeline.note(p.view,p.moves[i])
            if line.cursor is not None and not line.cursor.done and len(p.moves)==1:
                line.cursor.choose(p.view, p.moves, (1.,))
            if line.intent is not None and line.intent.route and len(p.moves)==1:
                line.intent.choose(p,(1.,),catalog)
            if p.view["actor"] != seat:
                line.reply.add(p.moves[i]["kind"])
            if prefixes is not None:
                # Only deployment routes start with a common seed and an
                # identical root. Refine this partition by EVERY action,
                # including draws, DON payments and the defender's choices.
                # Once both plans have ended the remaining policies coincide.
                # Never join different hidden deals on a matching board.
                key = (prefixes[line.name],i)
                prefixes[line.name] = groups.setdefault(key,len(groups))
                if line.cursor.done and line.intent is None:
                    first = completed.setdefault(key,line)
                    if first is not line:
                        shared.append((line,first))
                        continue
            line.history = advance_history(line.history, p.view)
            line.steps += 1
            pending.append(line)
            req.append(p.step(i,line.name))
        views = client.batch(req) if req else []
    # Keep each route's own validity and count only actual simulator steps.
    for duplicate, first in reversed(shared):
        duplicate.result,duplicate.won,duplicate.lost = first.result,first.won,first.lost
        duplicate.turns,duplicate.timeline,duplicate.reply = first.turns,first.timeline,first.reply


def _paired(rows):
    """Use paired differences, keeping the prior on ties and unstable evidence."""
    scores = np.asarray([[x.result for x in row] for row in rows], dtype=float)
    if not np.isfinite(scores).all() or np.any(np.abs(scores)>1.00001):
        raise ValueError("无效的推演结果")
    winner = 0
    for j in np.argsort(-scores.mean(axis=1), kind="stable"):
        if j == 0:
            break
        delta = scores[j]-scores[0]
        # Do not let one lucky hand decide. Dropping the most favourable
        # world must still leave an advantage. Small leaf-only differences
        # can be noise; require a margin for estimates, never call it a win.
        decisive = any(x.won != y.won or x.lost != y.lost for x,y in zip(rows[j],rows[0]))
        if (np.count_nonzero(delta > 0) * 3 >= 2*len(delta)
                and (delta.sum()-delta.max())/(len(delta)-1) > (0 if decisive else .10)):
            winner = int(j)
            break
    return winner


@dataclass
class Advice:
    scores: np.ndarray
    report: dict
    challenger: int | None = None
    pace: tuple | None = None


def _describe(point, indices, rows, prior, horizon, *, best=None):
    best = _paired(rows) if best is None else best
    best_index = indices[best]
    scores = prior.astype(np.float64, copy=True)
    if best:
        # Probability mass for exploration is local to this choice, never a
        # supervised learning target. Post-game tests use the raw network prior.
        votes = sum(x.result > y.result for x,y in zip(rows[best],rows[0]))
        share = votes / horizon.worlds
        scores *= 1-share
        scores[best_index] += share
    data = []
    for i, row in zip(indices, rows, strict=True):
        m = point.moves[i]
        wins, losses = sum(x.won for x in row), sum(x.lost for x in row)
        data.append(dict(index=i, key=m["key"], label=m["label"][:180], donIds=m.get("donIds"),
                         wins=wins, losses=losses, unfinished=len(row)-wins-losses,
                         score=round(sum(x.result for x in row)/len(row),5),
                         opponentAttacked=sum("attack" in x.reply for x in row),
                         opponentBlocked=sum("block" in x.reply for x in row),
                         opponentCountered=sum("counter" in x.reply for x in row),
                         opponentCounterEvent=sum("counterEvent" in x.reply for x in row),
                         crossedTurn=sum(x.turns>0 for x in row)))
    report = dict(status="compared", worlds=horizon.worlds, limit=horizon.steps,
                  source="visible-market-v1", original=indices[0], preferred=best_index,
                  branches=sum(len(r) for r in rows), steps=sum(x.steps for r in rows for x in r),
                  alternatives=data)
    return Advice(scores, report, best_index if best_index != indices[0] else None)


class Planner:
    """One per game. This is the sole bridge to the engine for online planning."""
    def __init__(self, client, horizon=LIVE, *, generic=None, free_tables=127, collect=False):
        self.client, self.horizon = client, horizon
        self.generic = horizon in (LIVE, PRACTICE) if generic is None else generic
        self.free_tables = free_tables
        self.collect = collect
        self.estimates = []
        self.pacing = None
        self._definitions = None
        self._key = None
        self._rejected = set()
        self._known = (Counter(), Counter())
        self._used = [0,0]
        self._turn = [-1,-1]
        self._extended = [None, None]
        self._rechecked = [None, None]
        self._windows = [set(),set()]
        self._future = [None,None]
        self._explored = [False, False]
        self._cursors = [None,None]
        self._seat = 0
        self._reply_checks = {}
        self._extra_work = Counter()

    @property
    def _cursor(self):
        return self._cursors[self._seat]

    @_cursor.setter
    def _cursor(self, value):
        self._cursors[self._seat] = value

    def notice(self, point):
        seat = point.view["actor"]
        self._seat = seat
        observe(point.view, point.history[seat], known=self._known[seat])
        if self._cursor and len(point.moves) == 1:
            self._cursor.choose(point.view, point.moves, (1.,))

    def cancel_route(self):
        self._future[self._seat] = None
        if self._cursor is not None:
            self._cursor.cancel()

    def scheduled(self, point, prior, limit):
        """Allocate scarce self-play time, without scoring or preferring any move."""
        v = point.view
        seat = v["actor"]
        self._seat = seat
        if self._cursor and not self._cursor.done:
            if hasattr(self._cursor,"matches") and self._cursor.matches(v,point.moves):
                return True
            if (not hasattr(self._cursor,"matches") and self._cursor.turn==v["turn"]
                    and v["phase"]==("effect" if hasattr(self._cursor,"route") else "counter")):
                return True
            self._cursor.cancel()
        # A future test is part of the plan already paid for. Revalidate
        # against the actual hand on refresh, even after using the last slot.
        future = self._future[seat]
        if future and v["turn"]>future[0] and v["turnOwner"]==seat and v["phase"]=="main":
            if future[1] in v["me"]["hand"]:
                self._turn[seat] = v["turn"]
                return True
            self._future[seat] = None
        remaining = limit-self._used[seat]
        if remaining < 1 or self._turn[seat] == v["turn"] or v["phase"] == "mulligan":
            return False
        life = min(v["me"]["life"], v["other"]["life"])
        # Keep one look for a late decision. Allocate the others across
        # turns and types of decision, favouring uncertain policy rankings.
        if life > 1:
            if remaining == 1 or v["turn"] < 3:
                return False
            key = int.from_bytes(_sampling_key(point)[:4],"little") / 2**32
            threshold = (1-float(max(prior)))/8
            from .prospects import opportunity_key
            if key > threshold and not (self.horizon==LIVE and opportunity_key(point)):
                return False
        self._used[seat] += 1
        self._turn[seat] = v["turn"]
        return True

    def _catalog(self, view, rival):
        # Build a standard catalog exclusively from the actor's starting list
        # and our guess. In particular don't pass the real joint setup here.
        me, other = view["me"], view["other"]
        own = tuple(sorted(me["startingDeck"].items()))
        key = (me["leader"]["id"], own, other["leader"]["id"], tuple(rival))
        if key in self._rejected:
            return None
        if key != self._key:
            left = dict(leader=key[0], cards=[cid for cid,n in own for _ in range(n)])
            right = dict(leader=key[2], cards=rival)
            try:
                setup = self.client.request("deckSetup", left=left, right=right)
            except EngineError:
                # Only deckSetup is inside this try. An invalid combination of
                # inferred cards cannot be repaired by asking for the real list.
                self._rejected.add(key)
                return None
            self._definitions = {c["id"]:c for c in setup["cards"]}
            self._key = key
        return self._definitions

    def think(self, point, prior, predict):
        self.estimates = []
        self._reply_checks.clear()
        self._extra_work.clear()
        v = point.view
        if v.get("seat") not in (0,1) or v["seat"] != v.get("actor") or v.get("audience")=="judge":
            raise ValueError("必须从当前玩家的观察开始推演")
        if len(prior) != len(point.moves):
            raise ValueError("推演行动数量有误")
        self._seat = v["actor"]
        if len(prior) < 2 or not v["me"].get("startingDeck"):
            return Advice(prior, dict(status="unavailable"))
        if self._cursor and not self._cursor.done:
            action = self._cursor.choose(v, point.moves, prior)
            if action is not None and (_extra_cost(point,preferred(prior,point.position),action)
                                       or (point.moves[action]["kind"]=="end" and threat_move(point,prior) is not None)):
                self.cancel_route()
                action = None
            if action is not None:
                scores = np.zeros(len(prior),dtype=float)
                scores[action] = 1.
                original = preferred(prior, point.position)
                status = "compared" if hasattr(self._cursor,"plan") else "continuation"
                return Advice(scores,dict(status=status, preferred=action, original=original,
                                          alternatives=[dict(index=i,label=point.moves[i].get("label",point.moves[i]["kind"])[:180])
                                                        for i in dict.fromkeys((original,action))],
                                          continuation=True, branches=0, steps=0),
                              action if action != original else None)
        rival = rival_deck(v, point.history[v["actor"]], known=self._known[v["actor"]])
        inferred = False
        if rival is None and self.generic:
            from .public_prior import fallback
            rival = fallback(self.client,v,point.history[v["actor"]],self._known[v["actor"]])
            inferred = rival is not None
        if rival is None:
            return Advice(prior, dict(status="no_prior"))
        catalog = self._catalog(v, rival)
        if not catalog:
            return Advice(prior, dict(status="no_hypothesis"))
        if self.generic:
            check = self._finish_check(point,prior,rival,catalog,predict,self.free_tables,root=True)
            if check and check["selected"] is not None:
                chosen = check["selected"]
                base = preferred(prior,point.position)
                scores = np.zeros(len(prior),dtype=float)
                scores[chosen] = 1.
                self.cancel_route()
                advice = Advice(scores,dict(status="compared",original=base,preferred=chosen,
                                source="visible-market-v1",steps=0,branches=0,
                                alternatives=[dict(index=i,label=point.moves[i]["label"][:180])
                                              for i in dict.fromkeys([base,*check["indices"]])]),
                                chosen if chosen != base else None)
            else:
                advice = self._tree_search(point, prior, rival, catalog, predict, inferred=inferred)
                if self.horizon == LIVE:
                    from .combinations import challenge
                    challenge(self,point,advice,rival,catalog,predict)
                from .conservation import conserve
                revised = conserve(point,advice,catalog)
                if revised is not advice:
                    self.cancel_route()
                    advice = revised
            if check:
                advice.report["finishCheck"] = check
            if self._extra_work:
                advice.report["attackChecks"] = dict(self._extra_work)
                for k in ("branches","steps"):
                    advice.report[k] = advice.report.get(k,0) + self._extra_work[k]
            if inferred:
                advice.report["source"] = "visible-neighbours-v1"
            return advice
        horizon = self.horizon
        choices = candidates(point, prior, horizon.width)
        seat = v["actor"]
        seeds = _seeds(point,horizon.worlds)
        rows = self._simulate(point, choices, seeds, rival, catalog, predict)
        if not rows:
            return Advice(prior, dict(status="incompatible"))
        advice = _describe(point, choices, rows, prior, horizon)
        if horizon != LIVE:
            return advice
        if all(line.lost for line in rows[0]):
            from .continuations import _signature
            unique = {_signature(v, point.moves[i]) for i in choices}
            more = []
            for j in sorted(range(len(prior)), key=lambda i: -prior[i]):
                key = _signature(v,point.moves[j])
                if key not in unique:
                    more.append(j)
                    unique.add(key)
                if len(more)==8:
                    break
            if more:
                extra = self._simulate(point,more,seeds,rival,catalog,predict)
                if extra:
                    choices = choices+more
                    rows += extra
                    advice = _describe(point, choices, rows, prior, horizon)
                    advice.report["expanded"] = len(more)
        if v["phase"] == "main" and self._extended[seat] != v["turn"]:
            from .turnpaths import openings
            failed = all(line.lost for row in rows for line in row)
            baseline = int(advice.scores.argmax())
            options = openings(point,baseline,catalog,rescue=failed)
            if options:
                self._extended[seat] = v["turn"]
                self._deep(point, prior, advice, baseline, options[:4], rival, catalog, predict)
        return advice

    def _tree_search(self, point, prior, rival, catalog, predict, *, inferred=False):
        from .decision_tree import Tree, allocate, distinct
        from .turnpaths import openings, chain_options
        v, horizon = point.view, self.horizon
        seat, turn = v["actor"], v["turn"]
        live = horizon == LIVE
        capacity = self.free_tables // horizon.worlds
        if capacity < 2:
            return Advice(prior, dict(status="unavailable"))
        budget = allocate(point,prior,live=live,width=horizon.width,capacity=capacity)
        tree = Tree(point,budget,steps=horizon.steps)
        ordered = distinct(point,prior)
        revisit = self._future[seat]
        target = None
        if revisit and v["phase"]=="main" and turn>revisit[0] and v["turnOwner"]==seat:
            self._future[seat] = None
            if revisit[1] in v["me"]["hand"]:
                target = revisit[1]
                # Re-test against the actual new hand, payments and board.
                # No sampled action indices or unknown card positions survive.
                def follows(i):
                    m = point.moves[i]
                    slot = m.get("hand",-1)
                    return (m["kind"] in ("play","replace") and 0<=slot<len(v["me"]["hand"])
                            and v["me"]["hand"][slot]==target)
                ordered[1:] = sorted(ordered[1:],key=lambda i:not follows(i))
        choices = include_threat(point,prior,ordered,budget.width)
        if len(choices) < 2:
            return Advice(prior,dict(status="equivalent"))
        seeds = _seeds(point,horizon.worlds)
        rows = self._simulate(point,choices,seeds,rival,catalog,predict,tree=tree)
        if not rows:
            return Advice(prior,dict(status="incompatible"))
        if pending := tree.revisit():
            replay = self._simulate(point,[tree.nodes[j].root for j,_ in pending],seeds,
                                    rival,catalog,predict,plans=[plan for _,plan in pending])
            if replay:
                for (parent,plan),row in zip(pending,replay,strict=True):
                    if tree.replay(parent,plan,row):
                        rows.append(row)
        indices = [node.root for node in tree.nodes]
        plans = [tree.plan(j) for j in range(len(indices))]
        expanded = 0
        if live and all(line.lost for line in rows[0]):
            more = ordered[len(choices):len(choices)+min(8,capacity)]
            if more:
                extra = self._simulate(point,more,seeds,rival,catalog,predict)
                if extra:
                    expanded = len(more)
                    indices.extend(more)
                    plans.extend([None]*expanded)
                    rows.extend(extra)
        best = _paired(rows)
        proposed = best
        # Never let an estimate alone authorize a switch. A loss in one
        # line and a survivor in the other is direct evidence of danger, not
        # a win. Otherwise compare the whole route against the original on
        # independent paired deals. This is separate from training labels.
        observed = any((a.won,a.lost)!=(b.won,b.lost)
                       for a,b in zip(rows[best],rows[0],strict=True))
        needs_proof = best != 0 and (not observed or plans[best] is not None or
                                     _extra_cost(point,indices[0],indices[best]))
        worlds = 8 if live else 4
        room = self.free_tables//worlds
        available = self._rechecked[seat] != turn and room >= 2
        from .resources import reader
        head = reader(predict,seat)
        extended = head is not None and head.ready and live and room>=2
        opportunity = None
        if extended:
            from .prospects import opportunity_key
            opportunity = opportunity_key(point)
            if target:
                opportunity = (turn,"revisit",target)
            if opportunity in self._windows[seat]:
                opportunity = None
            if opportunity is not None:
                self._windows[seat].add(opportunity)
                available = True
        late = None
        pace = None
        exploratory = False
        if needs_proof:
            if available:
                self._rechecked[seat] = turn
                late = self._long_check(point,rows,indices,plans,0,rival,catalog,predict,
                                        seeds,worlds,proposal=best)
            best = late["selected"] if late else 0
        elif (horizon == PRACTICE and available and not best and not self._explored[seat]
              and (max(prior) >= .90 or budget.reason == "urgent") and
              not all(line.won for line in rows[0])):
            # A confident short-horizon value is a poor discovery gate.
            # Reserve one full-game challenge per seat even with no prior
            # disagreement. Preselect it before seeing any fresh outcomes.
            possible = [j for j,row in enumerate(rows) if j and not all(x.lost for x in row)]
            if possible:
                exploratory = self._explored[seat] = True
                self._rechecked[seat] = turn
                proposed = max(possible,key=lambda j:(sum(x.result for x in rows[j]),plans[j] is not None))
                late = self._long_check(point,rows,indices,plans,0,rival,catalog,predict,
                                        seeds,worlds,proposal=proposed)
                best = late["selected"] if late else 0
        elif live and opportunity is not None and not best:
            # Cross-turn decisions can look equivalent until a new main phase.
            # Compare distinct openings, even when short leaf scores agree.
            if self.pacing is not None and not (inferred or revisit or expanded):
                from .belief import matches_prior
                if matches_prior(v["other"]["leader"]["id"], rival):
                    pace = self.pacing.decide(point, prior, indices[0], rows, budget.reason)
            if not pace or pace[1] != "skip":
                late = self._long_check(point,rows,indices,plans,0,rival,catalog,predict,seeds,worlds,
                                        proposal=next((i for i,x in enumerate(indices) if x!=indices[0]),None))
            if late:
                best = late["selected"]
        elif (live and available and not best and tree.expanded and
              budget.reason in ("urgent","sequence") and
              not all(x.lost for r in rows for x in r)):
            self._rechecked[seat] = turn
            late = self._long_check(point,rows,indices,plans,0,rival,catalog,predict,seeds,worlds)
            if late:
                best = late["selected"]
        # A victory at the longer horizon can have no short-horizon votes.
        advice = _describe(point,indices,rows,prior,horizon,best=best)
        if late and late["changed"]:
            advice.scores[:] = 0.
            advice.scores[indices[best]] = 1.
        self._cursor = plans[best].cursor() if plans[best] else None
        if late and late.get("outlook",{}).get("fullPayment"):
            from .counter_options import Payment
            self._cursor = Payment.start(point,indices[best],catalog,late["outlook"].get("followUp"))
        info = tree.report(best)
        info["proposed"] = proposed
        info["exploratory"] = exploratory
        info["needsProof"] = needs_proof
        if not best and proposed and indices[proposed] != indices[0]:
            # A failed estimate can still be a useful question for the
            # independent training comparison. Never treat it as advice.
            info["question"] = indices[proposed]
        advice.report["steps"] += tree.discarded_steps-tree.shared_steps
        advice.report["branches"] += tree.discarded*horizon.worlds
        info["paths"].extend([[] for _ in range(expanded)])
        info["parents"].extend([None]*expanded)
        info["roots"] = len(choices)+expanded
        advice.report["tree"] = info
        if expanded:
            advice.report["expanded"] = expanded
        if late:
            info["terminal"] = late
            if "outlook" in late:
                advice.report["outlook"] = late["outlook"]
                if card := late["outlook"].get("followUp"):
                    self._future[seat] = (turn,card)
            advice.report["branches"] += late["branches"]
            advice.report["steps"] += late["steps"]
        # Retain the optional, longer deployment comparison. It now
        # competes against the searched plan, not its bare first action.
        if live and v["phase"]=="main" and self._extended[seat]!=turn and self.free_tables>=16:
            failed = all(line.lost for row in rows for line in row)
            options = openings(point,indices[best],catalog,rescue=failed or bool(target))
            if target:
                advice.report["revisited"] = target
                options.sort(key=lambda r:r.card!=target)
                if not options or options[0].card!=target:
                    from .turnpaths import Route
                    direct = next((i for i in ordered if follows(i)),None)
                    if direct is not None and direct!=indices[best]:
                        options.insert(0,Route(direct,played=target))
            if options:
                self._extended[seat] = turn
                variants = chain_options(point,options,catalog)
                # Retain both flexible and two-stage deployments. The number
                # of parallel groups follows available tables, not hand order.
                # Leave space for the other seat to verify a possible finish.
                capacity = max(1,(self.free_tables-2)//8-1)
                flexible = [r for r in variants if r.follow is None]
                chains = [r for r in variants if r.follow is not None]
                flexible.sort(key=lambda r: not any(c.move==r.move and c.card==r.card for c in chains))
                from itertools import zip_longest
                groups = zip_longest(options,chains,flexible)
                batch = [r for group in groups for r in group if r is not None][:capacity]
                self._deep(point,prior,advice,indices[best],batch,
                           rival,catalog,predict,baseline_plan=plans[best])
                if extended := advice.report.get("extended"):
                    extended.update(offered=len(options)+len(variants),tested=len(batch))
                if advice.report.get("extended",{}).get("selected"):
                    info["superseded"] = True
        if pace:
            from .pacing import outcome
            advice.pace = (*pace, outcome(late, advice))
        return advice

    def _observe(self, indices, rows, valid, *, conditional=()):
        """Preselected root comparisons, never leaf values or the planner's pick.

        A continuation has to beat its own unguided opening AND the rival
        on both halves. Its failure says nothing about the opening alone.
        """
        if not self.collect or not valid[0]:
            return
        from .turnpaths import compare
        from .prospects import margin, propose, verify
        def finished(i):
            return valid[i] and _completed(rows[i]) and all(x.won or x.lost for x in rows[i])
        if not finished(0):
            return
        base = rows[0]
        for j,action in enumerate(indices[1:],1):
            if indices[0]==action or not finished(j):
                continue
            row = rows[j]
            if j in conditional:
                k = conditional[j]
                if (not finished(k) or not compare([rows[k],row]) or not compare([base,row])):
                    continue
            diff = sum(x.won-y.won for x,y in zip(row,base,strict=True))/len(base)
            source = "route" if j in conditional else "plan"
            if not diff and not any(x.won for x in row+base) and j not in conditional:
                shifts = [margin(x.timeline,y.timeline) for x,y in zip(row,base,strict=True)]
                diff = verify(propose(shifts[:2]),shifts[2:])["margin"]
                source = "resources"
            if diff:
                self.estimates.append((int(action),int(indices[0]),float(diff),source))

    def _long_check(self, point, rows, indices, plans, best, rival, catalog, predict,
                    seeds, count, *, proposal=None):
        from .turnpaths import compare, paired, pair_bounds
        # Preselect a small number of distinct routes without consulting
        # the terminal sample. Keep the policy favourite as a control.
        ranked = sorted(range(len(rows)),key=lambda i: -sum(x.result for x in rows[i]))
        branch = next((i for i in ranked if plans[i] is not None and i != best),None)
        picks = [best]
        for i in (proposal,branch,*ranked):
            if len(picks) >= min(3 if self.horizon == LIVE else 2,self.free_tables//count):
                break
            if i is not None and i not in picks:
                picks.append(i)
        if self.horizon==LIVE:
            from .resources import reader
            head = reader(predict,point.view["actor"])
            if head is not None and head.ready:
                # Include the unforced first move of each candidate. A short
                # sequence cannot crowd out taking life or using another card.
                for i in range(len(indices)):
                    if len(picks)>=self.free_tables//count:
                        break
                    if (plans[i] is None and i not in picks and
                            all(indices[k]!=indices[i] or plans[k] is not None for k in picks)):
                        picks.append(i)
        worlds = _independent(point,seeds,count,tag=b"tree-terminal")
        def run(batch):
            return self._simulate(point,[indices[i] for i in picks],batch,rival,catalog,predict,
                                  plans=[plans[i] for i in picks],deep=True)
        # The acceptance rule requires a gain in both halves. Stop early
        # when the first half already rules out the candidate.
        screened = self.horizon == PRACTICE and len(picks)==2
        trial = run(worlds[:count//2] if screened else worlds)
        if not trial:
            return None
        if screened:
            gain,loss,risk = pair_bounds(trial[1],trial[0])
            if gain>loss+risk and _completed(trial[1]):
                extra = run(worlds[count//2:])
                for row,more in zip(trial,extra):
                    row.extend(more)
        finished = len(trial[0]) == count
        which = compare(trial) if finished and _completed(trial[0]) else 0
        # Is the improvement from the opening alone? Keep the exact first
        # move and the same deals, but release the continuation to the usual
        # policy. Require a separate advantage before enforcing later steps.
        control = None
        if which and plans[picks[which]] is not None:
            route = picks[which]
            bare = indices.index(indices[route])
            if bare != best:
                if bare not in picks:
                    extra = self._simulate(point,[indices[bare]],worlds,rival,catalog,predict,
                                           deep=True)
                    if not extra:
                        return None
                    picks.append(bare)
                    trial.extend(extra)
                simple = picks.index(bare)
                gained, lost = paired(trial[which],trial[simple])
                verified = bool(compare([trial[simple],trial[which]]))
                if not verified:
                    which = simple if compare([trial[0],trial[simple]]) else 0
                control = dict(route=route, opening=bare, gained=gained, lost=lost,
                               verified=verified, keptOpening=which==simple)
        outlook = None
        tests = []
        roots = len(trial)
        if finished and self.horizon==LIVE and getattr(trial[0][0],"timeline",None) is not None:
            from .prospects import review, subjects
            valid = [_completed(row) and plans[picks[i]] is None for i,row in enumerate(trial)]
            # Keep the original, unguided continuations as controls. No
            # resource estimate can override a demonstrated terminal gain.
            if not which and valid[0]:
                cases = [(i,c) for i,c in subjects(point,[indices[k] for k in picks],catalog)
                         if valid[i]][:self.free_tables//count]
                if cases:
                    more = self._simulate(point,[indices[picks[i]] for i,_ in cases],
                                          worlds,rival,catalog,predict,deep=True,
                                          intents=[c for _,c in cases])
                    for (i,c),row in zip(cases,more):
                        reached = sum(bool(x.intent and x.intent.used) for x in row)
                        complete = all(x.intent and (x.intent.route is None or x.intent.used)
                                       for x in row)
                        tests.append(dict(card=c,control=i,index=len(trial),reached=reached,
                                          valid=bool(reached and complete)))
                        valid.append(tests[-1]["valid"])
                        picks.append(picks[i])
                        trial.append(row)
                    contenders = [0]+[t["index"] for t in tests if t["valid"]
                                       and compare([trial[t["control"]],trial[t["index"]]])]
                    which = contenders[compare([trial[i] for i in contenders])]
            outlook = review(trial,valid,terminal=which)
            if not which and outlook.get("selected") and _completed(trial[0]):
                which = outlook["selected"]
            if tests:
                outlook["futureTests"] = tests
                for test in tests:
                    if test["index"]==which:
                        outlook["followUp"] = test["card"]
            outlook["selected"] = which
            from .counter_options import Payment
            if isinstance(trial[which][0].cursor,Payment) and _completed(trial[which]):
                outlook["fullPayment"] = True
        # The best of several routes can win a few deals just by chance.
        # Freeze this one challenger and repeat against the free/cheaper
        # option on new deals. Never screen another arm on the same sample.
        confirmation = None
        if which and _extra_cost(point,indices[best],indices[picks[which]]):
            route = picks[which]
            fresh = _independent(point,[*seeds,*worlds],count,tag=b"resource-cost")
            card = (outlook or {}).get("followUp")
            repeat = self._simulate(point,[indices[best],indices[route]],fresh,rival,catalog,predict,
                                    plans=[plans[best],plans[route]],deep=True,
                                    **({"intents":[None,card]} if card else {}))
            verified = bool(repeat and _completed(repeat[0]) and compare(repeat))
            if card and verified:
                verified = (any(x.intent and x.intent.used for x in repeat[1]) and
                            all(x.intent and (x.intent.route is None or x.intent.used) for x in repeat[1]))
            gain, loss, risk = pair_bounds(repeat[1],repeat[0]) if repeat else (0,0,0)
            # Apply the same independent-deal sign test used to validate
            # learned resource choices. A 3-to-1 split can win both halves
            # and still be too weak to spend another card or blocker.
            from .prospects import verify
            evidence = verify(1, [1]*gain + [-1]*(loss+risk) + [0]*(count-gain-loss-risk))
            verified = verified and evidence["confirmed"]
            confirmation = dict(row=route, verified=verified, gained=gain, lost=loss, atRisk=risk,
                                tail=evidence["tail"],
                                branches=sum(map(len,repeat)), steps=sum(x.steps for row in repeat for x in row))
            if not verified:
                which = 0
                if outlook:
                    outlook.update(selected=0,basis="unconfirmed_cost")
                    outlook.pop("followUp",None)
                    outlook.pop("fullPayment",None)
        if finished and self.collect:
            allowed = [plans[j] is None for j in picks[:roots]]+[t["valid"] for t in tests]
            for i,j in enumerate(picks):
                if _extra_cost(point,indices[best],indices[j]) and i != which:
                    allowed[i] = False
            self._observe([indices[j] for j in picks],trial,allowed,
                          conditional={t["index"]:t["control"] for t in tests})
        data = []
        for j,row in zip(picks,trial,strict=True):
            wins, losses = sum(x.won for x in row),sum(x.lost for x in row)
            gained,lost = paired(row,trial[0])
            data.append(dict(row=j,wins=wins,losses=losses,unfinished=len(row)-wins-losses,
                             gained=gained,lost=lost,executed=_completed(row)))
        return dict(selected=picks[which],changed=bool(which),
                    branches=sum(map(len,trial))+(confirmation or {}).get("branches",0),
                    steps=sum(x.steps for row in trial for x in row)+(confirmation or {}).get("steps",0),
                    worlds=len(trial[0]),
                    **({"costCheck":confirmation} if confirmation else {}),
                    screenedOut=not finished,results=data,continuationCheck=control,
                    **({"outlook":outlook} if outlook else {}))

    def _deep(self, point, prior, advice, baseline, options, rival, catalog, predict, *, baseline_plan=None):
        from .turnpaths import Route, Cursor, compare, paired, pair_bounds
        routes = [Route(baseline), *options]
        seeds = _seeds(point,8)
        kwargs = dict(plans=[baseline_plan]+[None]*len(options)) if baseline_plan else {}
        rows = self._simulate(point,[r.move for r in routes],seeds,rival,catalog,predict,routes,**kwargs)
        if not rows:
            return
        which = compare(rows) if _completed(rows[0]) else 0
        # A specific continuation identified on the PREVIOUS turn gets a
        # prospective two-batch test. The first group must favour it before
        # spending the second. Never retest a succession of losing guesses.
        target = advice.report.get("revisited")
        variants = any(r.payment or r.follow for r in options)
        if (target and not variants and not which and (routes[1].card or routes[1].played)==target
                and _completed(rows[0]) and _completed(rows[1])):
            gained,lost,risk = pair_bounds(rows[1],rows[0])
            if gained>lost+risk:
                extra = _independent(point,seeds,len(seeds),tag=b"refresh-route")
                subset = dict(plans=[baseline_plan,None]) if baseline_plan else {}
                retry = self._simulate(point,[r.move for r in routes[:2]],extra,rival,catalog,
                                       predict,routes[:2],**subset)
                if retry:
                    a,b = paired(retry[1],retry[0])
                    if _completed(retry[0]) and _completed(retry[1]):
                        which = compare([x+y for x,y in zip(rows[:2],retry,strict=True)])
                    advice.report["refreshCheck"] = dict(gained=a,lost=b,worlds=len(extra),
                                                        confirmed=bool(which))
                    advice.report["steps"] += sum(x.steps for row in retry for x in row)
                    advice.report["branches"] += sum(map(len,retry))
        elif variants and _completed(rows[0]):
            # One challenger, fixed before seeing the independent deals. Even
            # a promising route can owe its lead to searching many payments.
            # If an unconstrained continuation ties, retain its freedom to
            # use a newly drawn card on the actual turn.
            candidates = []
            for j,r in enumerate(routes[1:],1):
                if not _completed(rows[j]):
                    continue
                gain,loss,risk = pair_bounds(rows[j],rows[0])
                if gain > loss+risk:
                    candidates.append((gain-loss-risk,-loss-risk,r.follow is None,r.payment is None,-j))
            which = 0
            if candidates:
                j = -max(candidates)[-1]
                fresh = _independent(point,seeds,len(seeds),tag=b"deploy-confirm")
                subset = dict(plans=[baseline_plan,None]) if baseline_plan else {}
                subset_routes = [routes[0],routes[j]]
                retry = self._simulate(point,[r.move for r in subset_routes],fresh,rival,catalog,
                                       predict,subset_routes,**subset)
                if retry:
                    gain,loss = paired(retry[1],retry[0])
                    if all(_completed(row) for row in retry) and compare(
                            [rows[0]+retry[0],rows[j]+retry[1]]):
                        which = j
                    advice.report["deploymentCheck"] = dict(candidate=j,worlds=len(fresh),
                        gained=gain,lost=loss,confirmed=bool(which),
                        wins=[sum(x.won for x in row) for row in retry])
                    advice.report["steps"] += sum(x.steps for row in retry for x in row)
                    advice.report["branches"] += sum(map(len,retry))
        if getattr(rows[0][0],"timeline",None) is not None:
            from .prospects import review
            valid = [_completed(row) and (not variants or not (r.follow or r.payment))
                     for row,r in zip(rows,routes,strict=True)]
            if check := advice.report.get("deploymentCheck"):
                valid[check["candidate"]] = check["confirmed"]
            comparison = review(rows,valid,terminal=which)
            advice.report["deploymentOutlook"] = comparison
            if not which and _completed(rows[0]):
                which = comparison["selected"]
        entry = routes[which]
        results = []
        for route,row in zip(routes,rows,strict=True):
            wins, losses = sum(x.won for x in row), sum(x.lost for x in row)
            gained, lost = paired(row,rows[0])
            results.append(dict(index=route.move, deploy=route.card, payment=route.payment,
                                follow=route.follow, wins=wins, losses=losses,
                                unfinished=len(row)-wins-losses, gained=gained, lost=lost,
                                resolved=sum(x.cursor.done and x.cursor.valid for x in row)))
        advice.report["extended"] = dict(worlds=len(seeds), selected=which, alternatives=results)
        advice.report["steps"] += sum(x.steps for row in rows for x in row)
        advice.report["branches"] += sum(map(len,rows))
        if which:
            self._cursor = Cursor(entry,point.view)
            advice.scores = np.zeros(len(prior),dtype=float)
            advice.scores[entry.move] = 1.
            advice.report["preferred"] = entry.move
            advice.challenger = entry.move if entry.move != int(prior.argmax()) else None

    def _finish_check(self,point,prior,rival,catalog,predict,room,*,root=False):
        """Challenge passing with an actual attack sequence on fresh hidden deals.

        Test the same declared attack in every deal. Later attackers are chosen
        from the new public board after the defender's real response. No search
        inside this test and no re-use of a sampled defender's actual hand.
        """
        hits = threat_moves(point,prior)
        if not hits or room < 2:
            return None
        end = next((i for i,m in enumerate(point.moves) if m["kind"]=="end"),None)
        if end is None:
            return None
        count = self.horizon.worlds * (2 if root else 1)
        indices = [end, *(hits if root else hits[:1])]
        worlds = _independent(point,_seeds(point,self.horizon.worlds),count,tag=b"turn-pressure")
        # Split by deal when the parent already occupies most branch tables.
        indices = indices[:room]
        rows = [[] for _ in indices]
        width = room//len(indices)
        for k in range(0,count,width):
            trial = self._simulate(point,indices,worlds[k:k+width],rival,catalog,predict,finish=True)
            if not trial:
                return None
            for dst,src in zip(rows,trial,strict=True):
                dst.extend(src)
            self._extra_work.update(branches=sum(map(len,trial)),
                                    steps=sum(x.steps for row in trial for x in row))
        wins = [sum(x.won and not x.turns for x in row) for row in rows]
        # A partial success is a hypothesis for normal search, never a forced
        # action. In particular allow a winning end-of-turn effect to stand.
        verified = [i for i,w in zip(indices[1:],wins[1:]) if w==count and w>wins[0]]
        # A passive model on defence is not proof. Repeat promising lines
        # against legal defensive responses with the exact same hidden deals.
        defended = {}
        if verified and catalog:
            for k in range(0,count,width):
                trial = self._simulate(point,verified,worlds[k:k+width],rival,catalog,predict,
                                       finish=True,defend=True)
                if not trial:
                    return None
                for i,row in zip(verified,trial,strict=True):
                    defended[i] = defended.get(i,0)+sum(x.won and not x.turns for x in row)
                self._extra_work.update(branches=sum(map(len,trial)),
                                        steps=sum(x.steps for row in trial for x in row))
            verified = [i for i in verified if defended[i]==count]
        best = max(verified,key=prior.__getitem__,default=None)
        self._extra_work.update(tested=1,verified=int(best is not None))
        return dict(worlds=count,indices=indices,turnWins=wins,selected=best,
                    **({"defenseWins":defended} if defended else {}))

    def _check_reply(self,point,prior,predict,room):
        """Reconstruct the acting seat's belief, even inside the other seat's plan."""
        v = point.view
        if room<2 or not v["me"].get("startingDeck") or threat_move(point,prior) is None:
            return None
        from .decision_tree import visible_key
        key = (visible_key(v,point.moves),point.information_key())
        if key not in self._reply_checks:
            rival = rival_deck(v,point.history[v["actor"]])
            catalog = self._catalog(v,rival) if rival else None
            result = self._finish_check(point,prior,rival,catalog,predict,room) if catalog else None
            self._reply_checks[key] = result["selected"] if result else None
        return self._reply_checks[key]

    def _simulate(self, point, choices, seeds, rival, catalog, predict, routes=None,
                  *, tree=None, plans=None, deep=False, intents=None, finish=False, defend=False):
        from .turnpaths import Cursor
        v = point.view
        prefix = "ahead_" + uuid4().hex
        # No true fork, open list, replay, undo or observation of a real
        # opponent. Each root starts from the same single-seat information set.
        history = _history(point)
        lines, forks, commands = [], [], []
        for i,j in enumerate(choices):
            for seed in seeds:
                name = f"{prefix}_{len(lines)}"
                cursor = Cursor(routes[i], v) if routes else None
                if plans and plans[i] is not None:
                    cursor = plans[i].cursor()
                line = _Line(name, history, cursor=cursor)
                if intents:
                    from .prospects import AfterRefresh
                    line.intent = AfterRefresh(v["actor"],v["turn"],intents[i])
                if deep or routes:
                    from .prospects import timeline
                    line.timeline = timeline(predict,point,catalog)
                    if line.timeline is not None:
                        line.timeline.note(v,point.moves[j])
                        if deep and self.horizon==LIVE and cursor is None and v["phase"]=="counter":
                            from .counter_options import Payment
                            line.cursor = Payment.start(point,j,catalog,intents[i] if intents else None)
                if self.generic:
                    line.selector.commit(v,point.moves,j)
                lines.append(line)
                forks.append(dict(op="sampledFork", game=point.game, to=name,
                                  revision=v["revision"], seat=v["actor"], seed=seed,
                                  rivalDeck=rival))
                commands.append(point.step(j,name))
        created = []
        try:
            try:
                self.client.batch(forks)
                created = [x.name for x in lines]
            except BatchError as exc:
                created = [line.name for n,line in enumerate(lines) if n not in exc.failures]
                if all(e.code == "knowledge" for e in exc.failures.values()):
                    return []
                raise
            views = self.client.batch(commands)
            rows = [lines[i:i+len(seeds)] for i in range(0,len(lines),len(seeds))]
            if tree is not None:
                tree.start(choices,rows,created)
            def check_pass(p,probs):
                return self._check_reply(p,probs,predict,self.free_tables-len(created))
            prefixes = None
            if routes and tree is None and not intents and not plans and self.generic:
                prefixes = {line.name:(seed,choice) for choice,row in zip(choices,rows,strict=True)
                            for seed,line in zip(seeds,row,strict=True)}
            _advance(self.client, v, lines, views, catalog, predict, self.horizon,
                     deep=deep or bool(routes),tree=tree,finish=finish,defend=defend,
                     prefixes=prefixes,
                     check_pass=check_pass if self.generic and not finish else None)
            return [node.lines for node in tree.nodes] if tree is not None else rows
        finally:
            if created:
                self.client.batch([dict(op="drop", game=n) for n in created])
