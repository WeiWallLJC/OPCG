"""Paired counterfactuals from real self-play decisions, using only the actor's information.

Sample complete unseen worlds once per pair. Play both continuations to a real
terminal result with the frozen policy used by the table, including all costs,
timing windows, reactions and subsequent turns. No heuristic leaf scores.
"""
from __future__ import annotations

from collections import Counter
from contextlib import suppress
from dataclasses import dataclass, field, replace
from math import comb
from uuid import uuid4

import numpy as np

from .search import BranchBatch, Point, advance_history, alternatives
from .selection import action_signature as _signature, preferred
from . import ability_paths, sequences

# These are training filters, not thresholds for releasing a new opponent.
MIN_DECISIVE = 3
MAX_TAIL = 1/8
MAX_WORLDS = 32
IMMEDIATE_SCALE = .125
# A policy share, not a predicted game win probability. Never used as a label.
CONFIDENT = np.float32(.9)
FOLLOWUPS = frozenset(("effect", "attackCost", "trigger"))


@dataclass
class Probe:
    point: Point
    prior: np.ndarray
    played: int
    index: int
    challenge: int | None = None
    question: int | None = None
    lesson: sequences.Lesson | None = None
    segment: int = 0  # Counts opponent choices excluded from a single-seat training stream.
    challenge_first: bool = field(default=False, kw_only=True)
    question_first: bool = field(default=False, kw_only=True)
    pressure: bool = field(default=False, kw_only=True)
    # The live policy can choose a different card from the individual
    # maximum (guard vs damage, paid targets, identical hand copies).
    baseline: int | None = field(default=None, kw_only=True)
    inspect_arm: int | None = field(default=None, kw_only=True)
    proof_seeds: tuple[int,...] = field(default=(),init=False,repr=False,compare=False)

    def __post_init__(self):
        if self.challenge is None and self.question is None:
            return
        if self.baseline is None:
            # Manually constructed legacy probes can put a planner proposal
            # on arm zero. Preserve their order, including dataclass.replace.
            top = int(self.prior.argmax())
            if top in (self.challenge, self.question):
                self.baseline = top
                grouped = preferred(self.prior,self.point.position)
                if self.challenge == top:
                    self.challenge, self.challenge_first = grouped, True
                if self.question == top:
                    self.question, self.question_first = grouped, True
        top = self.first()
        if self.same(self.challenge,top):
            self.challenge, self.challenge_first = None,False
        if self.same(self.question,top):
            self.question, self.question_first = None,False

    def first(self):
        return self.baseline if self.baseline is not None else preferred(self.prior,self.point.position)

    def same(self,a,b):
        if a is None or b is None:
            return False
        from .experience import arm_index
        return a==b or arm_index(self.point.position,a)==arm_index(self.point.position,b)

    def mass(self,i):
        from .experience import arm_mass
        return arm_mass(self.point.position,self.prior,i)

    def options(self,*taken):
        """One actual legal index per remaining action, never its twin."""
        if not getattr(self.point.position,"copy_groups",()):
            return [j for j in range(len(self.prior)) if j not in taken]
        from .experience import arm_index
        excluded = {arm_index(self.point.position,i) for i in taken}
        best = {}
        for j,prob in enumerate(self.prior):
            arm = arm_index(self.point.position,j)
            if arm not in excluded and (arm not in best or prob>self.prior[best[arm]]):
                best[arm] = j
        return list(best.values())


def _pressure_pair(point, pair):
    from .pressure import lethal_attacks
    return ({point.moves[j]["kind"] for j in pair}=={"attack","end"}
            and not set(pair).isdisjoint(lethal_attacks(point)))


def candidates(prior, rng, probe=None):
    """Challenge the current favourite. Every alternative has positive support."""
    champion = int(prior.argmax()) if probe is None else probe.first()
    if probe is None:
        rest = np.delete(np.arange(len(prior)),champion)
        weights = prior[rest].astype(np.float64)
    else:
        rest = probe.options(champion)
        weights = np.asarray([probe.mass(j) for j in rest],np.float64)
    if not len(rest):
        raise ValueError("没有不同的操作可以比较")
    if weights.sum() > 0:
        weights /= weights.sum()
    else:
        weights.fill(1 / len(rest))
    return champion, int(rng.choice(rest, p=.5*weights + .5/len(rest)))


def _main_probes(points, catalog, rng, conflicts=None):
    """Reserve one activation comparison per eligible seat, never an action label.

    Rank only from that actor's current observation and their chosen move.
    Keep the original favourite as arm zero, as required by retesting and
    attribution. The normal simulator still resolves every subsequent choice.
    """
    best = {}
    repeats = set()
    windows = {}
    for i, probe in enumerate(points):
        p, prior = probe.point, probe.prior
        v = p.view
        if len(p.moves)<2 or any(len(g)==len(p.moves) for g in getattr(p.position,"copy_groups",())):
            # Harmless copies are not a second decision. Also exclude them
            # from linked probes and third-arm controls.
            repeats.add(i)
            continue
        if v["phase"] != "main":
            continue
        activations = [j for j, m in enumerate(p.moves) if m["kind"] == "activate"]
        if not activations:
            continue
        seat, me = v["actor"], v["me"]
        # Declining an optional payment can reopen exactly the same window.
        # History and revision change even when nothing on the table changed.
        seen = windows.setdefault((seat, v["turn"]), [])
        if any(me == q.view["me"] and v["other"] == q.view["other"] and p.moves == q.moves for q in seen):
            repeats.add(i)
            continue
        seen.append(p)
        champion = probe.first()
        played = p.moves[probe.played]
        spend = 1 if played["kind"] == "attach" else played.get("cost", 0)
        don = me.get("activeDon", 0)
        for j in ([champion] if champion in activations else activations):
            move = p.moves[j]
            steps = ability_paths.steps(v, move, catalog)
            fee = ability_paths.fee(v, move, catalog)
            deploy = any(s.get("op") in ("deploy", "deployPermanent") for s in steps)
            facts = (v.get("choiceFacts") or {}).get(move.get("key"), {})
            usable = (fee <= don and not facts.get("emptyTargets") and
                      (not deploy or bool(ability_paths.targets(v, move, catalog))))
            paid = len(steps) > 1 and (fee > 0 or any(s["op"].endswith("Cost") for s in steps))
            closing = played["kind"] == "end" or don - spend < fee <= don
            leader = move.get("source") == me.get("leader", {}).get("uid")
            # When an action spends the last affordable DON, compare before
            # this choice disappears, not only after more resources arrive.
            exact = 0 < fee == don and spend > 0
            reversed_choice = (bool(conflicts) and i in conflicts and
                               any(probe.same(j,k) for k in conflicts[i][1]))
            rank = (usable, reversed_choice, paid, closing, exact, leader, j == probe.challenge, rng.random())
            if seat in best and rank <= best[seat][0]:
                continue
            alternative = j
            if j == champion:
                # If the network already favours activation, compare against
                # something else. Do not blindly replace a planner disagreement.
                other = probe.options(j)
                alternative = max(other, key=lambda k: (probe.same(k,probe.challenge), k not in activations, probe.mass(k)))
            best[seat] = rank, i, (champion, alternative)
    return {i: pair for _, i, pair in best.values()}, repeats


def _deploy_probes(points, slots, rng):
    """Spend spare slots on actual effect targets, including declining a summon.

    Compare the policy favourite with a *different* outcome. Indexing another
    copy of the same card must not consume a distinct-target comparison.
    """
    if slots <= 0:
        return {}
    best = {}
    for i, q in enumerate(points):
        p = q.point
        if p.view["phase"] != "effect" or len(p.moves) < 2:
            continue
        first = q.first()
        if p.moves[first]["kind"] not in ("deploy", "deployPermanent"):
            continue
        signature = _signature(p.view, p.moves[first])
        choices = {}
        for j in q.options(first):
            move = p.moves[j]
            key = _signature(p.view, move)
            if key != signature:
                choices.setdefault(key, j)
        if not choices:
            continue
        options = list(choices.values())
        other = q.challenge if any(q.same(j,q.challenge) for j in options) else int(rng.choice(options))
        seat = p.view["actor"]
        rank = (other == q.challenge, rng.random())
        if seat not in best or rank > best[seat][0]:
            best[seat] = rank, i, (first,other)
    return {i:pair for _,i,pair in sorted(best.values(), reverse=True)[:slots]}


def _explore(points, remaining, slots, rng):
    """Spend unused comparison slots, without any additional rollouts.

    Each cycle reserves one draw per source. Shuffle even a partial cycle so a
    one-slot game is not locked to a single source. The type draw samples a
    phase and alternative kind before the position and individual move: one
    choice of a rare kind can compete with dozens of targets of a common kind.
    Use visible facts to prioritize confident choices. No future outcomes,
    positions of hidden cards or card-specific advice are used.
    """
    if not slots:
        return {}, Counter()
    pools = {"random": [], "confident": [], "followup": []}
    groups = {}
    for i in remaining:
        q = points[i]
        phase = q.point.view["phase"]
        top = q.first()
        options = [q.challenge] if q.challenge is not None else q.options(top)
        if not options:
            continue
        pools["random"].append(i)
        if q.mass(top) >= CONFIDENT:
            pools["confident"].append(i)
        if phase in FOLLOWUPS:
            pools["followup"].append(i)
        # A pending planner disagreement is already a concrete alternative.
        for j in options:
            if j != top:
                key = (phase, q.point.moves[j]["kind"])
                groups.setdefault(key, {}).setdefault(i, []).append(j)
    for pool in pools.values():
        rng.shuffle(pool)
    from .blindspots import prioritize
    challenges = prioritize(points, pools["confident"])
    # Index groups once. Lazy removal keeps a root selected by a different
    # source from being resampled, even when it offered many action kinds.
    buckets = {k: list(indices) for k, indices in groups.items()}
    for bucket in buckets.values():
        rng.shuffle(bucket)
    kinds = list(buckets)
    result, counts = {}, Counter()
    if challenges:
        counts["blindspot_candidates"] = len(challenges)

    def draw(pool):
        while pool:
            i = pool.pop()
            if i not in result:
                return i
        return None

    cycle = []
    budget = min(slots, len(pools["random"]))
    for _ in range(budget):
        if not cycle:
            cycle = [*pools, "kind"]
            rng.shuffle(cycle)
            # In a full cycle, don't accidentally use the sole targeted
            # question for an unrelated random alternative. Partial cycles
            # remain shuffled and all four sources keep their usual share.
            if challenges and budget-len(result) >= len(cycle):
                cycle.remove("confident")
                cycle.append("confident")
        source = cycle.pop()
        i = alt = None
        if source == "kind":
            while kinds:
                k = kinds[int(rng.integers(len(kinds)))]
                i = draw(buckets[k])
                if i is not None:
                    alt = int(rng.choice(groups[k][i]))
                    break
                kinds.remove(k)
        else:
            i = draw(pools[source])
        if i is None:
            source = "random"
            i = draw(pools[source])
        if alt is None:
            alt = points[i].challenge
        prior = points[i].prior
        if source == "confident" and i in challenges:
            result[i] = challenges[i]
        else:
            result[i] = candidates(prior, rng, points[i]) if alt is None else (points[i].first(), alt)
        counts["explore_" + source] += 1
    return result, counts


def safe_history(point):
    # In the sampled world the other player's former private observations
    # describe the wrong hand. Keep only their public history.
    actor = point.view["actor"]
    return tuple(rows if i == actor else [e for e in rows if e.get("audience",-1)<0]
                 for i, rows in enumerate(advance_history(point.history, point.view)))


class _Trace:
    """Only collect root-legal follow-ups, never private branch observations."""
    def __init__(self, point):
        self.phase = point.view["phase"]
        self.turn = point.view["turn"]
        self.actor = point.view["actor"]
        battle = point.view.get("battle") or {}
        self.combat = battle.get("attacker"),battle.get("target")
        self.found = []
        self.legal = {}
        for i, move in enumerate(point.moves):
            key = _signature(point.view, move)
            self.legal[key] = i if key not in self.legal else None

    def note(self, view, move):
        battle = view.get("battle") or {}
        if (view["actor"] == self.actor and view["turn"] == self.turn
                and view["phase"] == self.phase
                and (battle.get("attacker"),battle.get("target")) == self.combat):
            i = self.legal.get(_signature(view, move))
            if i is not None and i not in self.found:
                self.found.append(i)


def finish(client, games, catalog, predict, *, trace=None, guidance=None, timelines=None):
    """games maps branch name to (post-action view, history). Never truncate a loss."""
    from .selection import Selector
    selectors = {name:Selector(branch=True) for name in games}
    results = {}
    while games:
        batch = BranchBatch(catalog)
        scored, forced, pending = [], [], {}
        for name, (v, h) in games.items():
            if v["actor"] == -1:
                if v["winner"] not in (0, 1):
                    raise RuntimeError("推演未正常结束")
                results[name] = (v["winner"],v["revision"],v["turn"])
                continue
            pending[name] = advance_history(h,v)
            if len(v["actions"]) == 1:
                moves = alternatives(v)
                if len(moves) == 1:
                    forced.append(Point(name, v, h, moves, ()))
                    continue
            point = batch.point(name, v, h)
            if len(point.moves) == 1:
                forced.append(point)
            else:
                scored.append(point)
        if not pending:
            break
        if isinstance(predict, tuple):
            # Each continuation uses the same two controllers as the live table.
            decisions = [None] * len(scored)
            for seat, controller in enumerate(predict):
                rows = [i for i, p in enumerate(scored) if p.view["actor"] == seat]
                if rows:
                    output = controller([scored[i].position for i in rows])
                    for i, decision in zip(rows, output, strict=True):
                        decisions[i] = decision
        else:
            decisions = predict([p.position for p in scored]) if scored else []
        requests = []
        def take(p, index):
            if timelines and p.game in timelines:
                timelines[p.game].note(p.view,p.moves[index])
            if trace and p.game in trace:
                trace[p.game].note(p.view, p.moves[index])
            requests.append(p.step(index))
        for p,(probs,_) in zip(scored,decisions,strict=True):
            guide = guidance.get(p.game) if guidance else None
            if guide is None:
                take(p, selectors[p.game].choose(p.view,p.moves,probs,p.position))
            else:
                take(p,guide.choose(p,probs,selectors[p.game]))
        for p in forced:
            take(p, 0)
        games = {req["game"]:(v,pending[req["game"]])
                 for req,v in zip(requests, client.batch(requests), strict=True)}
    return results


def _run(client, chunk, catalog, predict, cursors, *, anchors=None, paths=None, hits=None,
         prospects=None):
    """Rewind once, then keep an optional disposable root for each retest.

    Only a sampled, pre-action world is ever copied. Never fork the real game.
    The caller owns the temporary anchors even on partial batch failure.
    """
    # Check every root before changing even one rewind cursor. A control
    # may have only one arm, but a comparison must contain distinct moves.
    if any(len(pair) not in (1, 2) or (len(pair)==2 and q.same(*pair)) for _,q,pair,_ in chunk):
        raise ValueError("复验不能重复比较同一操作")
    prefix = "line_" + uuid4().hex
    requests, starts, names, trace = [], [], [], {}
    guidance = {}
    timelines = {}
    try:
        for i, (episode, probe, pair, seeds) in enumerate(chunk):
            point = probe.point
            name, rev = point.game, point.view["revision"]
            count = cursors[name]-rev
            if count < 0:
                raise RuntimeError("推演局面顺序错误")
            if count:
                requests.append(dict(op="undo",game=name,count=count))
                cursors[name] = rev
            history = safe_history(point)
            for trial,seed in enumerate(seeds):
                for arm, action in enumerate(pair):
                    branch = f"{prefix}_{len(names)}"
                    names.append(branch)
                    if prospects is not None:
                        from .prospects import timeline
                        line = timeline(predict,point,catalog)
                        if line is not None:
                            timelines[branch] = line
                            line.note(point.view, point.moves[action])
                    if probe.pressure and point.moves[action]["kind"]=="attack":
                        from .prospects import PressureTest
                        guidance[branch] = PressureTest(point.view["actor"],point.view["turn"])
                    elif probe.lesson:
                        guidance[branch] = sequences.Intervention(probe.lesson)
                    if paths is not None and len(point.moves)>2:
                        trace[branch] = _Trace(point)
                    requests.append(dict(op="sampledFork", game=name, to=branch,
                                         revision=rev, seat=point.view["actor"],
                                         seed=int(seed), assumeDecks="open"))
                    if anchors and trial==0 and arm==0:
                        requests.append(dict(op="fork",game=branch,to=anchors[i]))
                    starts.append((branch,len(requests),history))
                    requests.append(point.step(action,branch))
        replies = client.batch(requests)
        results = finish(client,{name:(replies[i],h) for name,i,h in starts},catalog,predict,
                         **({"timelines":timelines} if timelines else {}),
                         **({"trace":trace} if trace else {}),
                         **({"guidance":guidance} if guidance else {}))
        if hits is not None:
            hits.extend(guidance[name].stats() if name in guidance else (False,False,False)
                        for name in names)
        if paths is not None:
            paths.extend(trace[name].found if name in trace else [] for name in names)
        if prospects is not None:
            prospects.extend(timelines.get(name) for name in names)
        return [results[name] for name in names]
    finally:
        with suppress(Exception):
            client.batch([dict(op="drop", game=name) for name in names])


def evidence(results,seat,turn):
    """Prioritize terminal wins. A strict same-world tie can reveal a missed win now."""
    outcomes = np.array([seat==winner for winner,_,_ in results],dtype=int).reshape(-1,2)
    immediate = np.array([seat==winner and end==turn for winner,_,end in results],
                         dtype=int).reshape(-1,2)
    wins = outcomes.sum(0).tolist()
    now = immediate.sum(0).tolist()
    advantage = (wins[0]-wins[1])/len(outcomes)
    if np.array_equal(outcomes[:,0],outcomes[:,1]):
        # Only if neither arm sacrifices a win in ANY of the paired worlds.
        # No reward for an extra action, an earlier loss or a specific card.
        advantage = IMMEDIATE_SCALE*(now[0]-now[1])/len(outcomes)
    return wins,now,advantage


def assess(screen, extra, seat, turn, *, pressure=False):
    """Use only fresh pairs to check the direction proposed on the screen.

    Conditional on the first sample, the proposed winner and outcome measure
    are fixed. A tied world adds no votes. The sign tail concerns training
    evidence for just this comparison, not the strength of the model.
    """
    wins0, now0, proposed = evidence(screen,seat,turn)
    wins, now, raw = evidence([*screen,*extra],seat,turn)
    terminal = wins0[0]!=wins0[1]
    # Register the stronger claim from the screen alone. Winning now
    # against both delayed wins AND losses used to be *harder* to learn
    # than winning now against delayed wins only. Count at most one vote
    # per fresh deal, with no fallback test if a single finish is missed.
    winner = int(proposed<0)
    sweep = bool(pressure and proposed and now0[winner]==len(screen)//2
                 and now0[1-winner]<now0[winner])
    if sweep:
        terminal = False
        raw = IMMEDIATE_SCALE*(now[0]-now[1])/((len(screen)+len(extra))//2)
    signal = ("terminal" if terminal else "immediate") if proposed else "none"
    accepted = False
    votes = [0,0]
    wins1, now1, tail = [0,0], [0,0], None
    status = "no_signal"
    if extra:
        if not proposed:
            raise ValueError("初筛没有差异，不能事后选择比较方向")
        wins1, now1, _ = evidence(extra,seat,turn)
        changed_winner = False
        for a,b in zip(extra[::2],extra[1::2],strict=True):
            changed_winner |= a[0]!=b[0]
            left = a[0]==seat and (terminal or a[2]==turn)
            right = b[0]==seat and (terminal or b[2]==turn)
            if left!=right:
                votes[int(right)] += 1
        n = sum(votes)
        supporting = votes[int(proposed<0)]
        tail = sum(comb(n,k) for k in range(supporting,n+1)) / 2**n
        if sweep and now1[winner]!=len(extra)//2:
            status = "outcome_changed" if changed_winner else "missed_finish"
        elif not terminal and not sweep and changed_winner:
            # An earlier win can never justify sacrificing a terminal win.
            status = "outcome_changed"
        elif n<MIN_DECISIVE:
            status = "too_few"
        elif raw*proposed<=0 or 2*supporting<=n:
            status = "disagrees"
        elif tail>MAX_TAIL:
            status = "inconclusive"
        else:
            accepted, status = True, "accepted"
            if sweep and not wins[1-winner]:
                # Every paired outcome was also a strict terminal win.
                signal, raw = "terminal", (1. if winner==0 else -1.)
    elif proposed:
        status = "unverified"
    return dict(accepted=accepted, advantage=raw if accepted else 0.,
                status=status, signal=signal, worlds=(len(screen)+len(extra))//2,
                branches=len(screen)+len(extra), wins=wins, immediate=now,
                screen_wins=wins0, screen_immediate=now0, screen_worlds=len(screen)//2,
                recheck_wins=wins1, recheck_immediate=now1, recheck_worlds=len(extra)//2,
                decisive=sum(votes), votes=votes, p=tail, min_decisive=MIN_DECISIVE,
                max_tail=MAX_TAIL, **({"turnSweep":True} if sweep else {}))


def _seeds(rng, count, exclude=()):
    used = set(exclude)
    result = []
    while len(result)<count:
        seed = int(rng.integers(1,2**31-1))
        if seed not in used:
            used.add(seed)
            result.append(seed)
    return result


def _control(probe, pair, winner, paths):
    """Pre-register one more root action using only the screen and the root prior."""
    if len(probe.point.moves)==len(pair):
        return None
    if len(probe.prior) != len(probe.point.moves):
        raise ValueError("无法从根局面选择对照操作")
    choices = probe.options(*pair)
    if not choices:
        return None
    # Try the earliest independent follow-up directly. A winning continuation
    # may be carrying an unnecessary first move along with it.
    seen = Counter()
    for path in paths[winner::2]:
        follow = next((i for i in path if not any(probe.same(i,j) for j in pair)), None)
        if follow is not None:
            seen[follow] += 1
    if seen:
        return seen.most_common(1)[0][0], "followup"
    return max(choices, key=probe.mass), "prior"


def _guard(check, extra, control, seat, turn, action, source, reordered, *, same_attack_test=False):
    """Veto if a third line refutes attribution to the winning opening.

    All fresh seeds count, including lines where the original action is
    revisited. The control can only veto, never generate a new target.
    """
    winner = int(check["advantage"] < 0)
    paired = list(zip(extra[winner::2], control, strict=True))
    identical = all(a[0]==b[0] for a,b in paired)
    immediate = check["signal"] == "immediate" or identical
    def outcome(row):
        return int(row[0] == seat and (not immediate or row[2] == turn))
    left, right = zip(*[(outcome(a), outcome(b)) for a,b in paired])
    better = sum(a>b for a,b in zip(left,right))
    worse = sum(a<b for a,b in zip(left,right))
    n = better + worse
    tail = sum(comb(n,i) for i in range(better,n+1)) / 2**n
    # Timing cannot justify giving up an eventual win on even one deal.
    safe = not immediate or identical or (check.get("turnSweep",False) and all(left))
    ok = safe and n>=MIN_DECISIVE and better>worse and tail<=MAX_TAIL
    reason = ("confirmed" if ok else "outcome_changed" if not safe else
              "tie" if not n else "weaker" if worse>=better else "uncertain")
    detail = dict(source=source, action=action, proposed=winner, worlds=len(control), reordered=reordered,
                  signal="immediate" if immediate else "terminal",
                  wins=[sum(left),sum(right)], votes=[better,worse], p=tail, status=reason)
    check.update(control=detail, branches=check["branches"]+len(control))
    # Both permutations won NOW in every fresh world. We verified the
    # attack-vs-end comparison, never a preference between those attackers.
    if same_attack_test and identical and all(left) and all(right):
        detail["status"] = "both_attack_orders_win"
        return check
    if ok:
        scale = IMMEDIATE_SCALE if immediate else 1.
        cap = scale * (better - worse) / len(paired)
        check["advantage"] = max(-cap, min(cap, check["advantage"]))
    else:
        check.update(accepted=False, advantage=0., status="control_"+reason)
    return check


def _retest(client, chunk, catalog, predict, cursors, trials, available):
    """Screen many revisions together, then spend extra work only on signals."""
    from .attribution import confirm, risk
    names = [q.point.game for _,q,_,_ in chunk]
    anchors = []
    if len(set(names))!=len(names):
        # A single mutable game may already be several moves *before* a
        # promising root when the first batch finishes. Pin its information
        # set instead of attempting to move a rewind cursor forward again.
        prefix = "pin_"+uuid4().hex
        anchors = [f"{prefix}_{i}" for i in range(len(chunk))]
    limit = min(64,available-len(anchors))//2
    if sum(len(job[-1]) for job in chunk)>limit:
        raise ValueError("模拟器分支超过容量")
    try:
        paths = []
        from .resources import reader
        from .prospects import differences, propose, recovery_pair
        use_value = any((h:=reader(predict,s)) is not None and h.ready for s in (0,1))
        marks = []
        results = _run(client,chunk,catalog,predict,cursors,anchors=anchors,paths=paths,
                       **({"prospects":marks} if use_value else {}))
        # The root and suffix have independent deals and labels. Never
        # propagate a successful suffix as a verdict on the parent action.
        disputed = set()
        for i,(episode,q,_,seeds) in enumerate(chunk):
            if q.inspect_arm is not None and episode is not None:
                from .branch_review import review
                if review(client,catalog,predict,episode,q,anchors[i] if anchors else q.point.game,
                          seeds,trials,available-len(anchors)):
                    disputed.add(i)
        repair, fresh_marks = {}, [[] for _ in chunk]
        screen, extra, follow = [], [], []
        hits = [[] for _ in chunk]
        controls, unassisted = {}, {}
        rechecks = {}
        offset = 0
        pinned = {}
        for i,(g,probe,pair,seeds) in enumerate(chunk):
            p = probe.point
            v = p.view
            stop = offset+2*len(seeds)
            first, lines = results[offset:stop], paths[offset:stop]
            offset = stop
            screen.append(first)
            extra.append([])
            proposal = evidence(first,v["actor"],v["turn"])[2]
            if i in disputed and not proposal:
                continue
            if not proposal:
                # A tied winning line, a mixed screen or a different actor's
                # defeat never teaches this actor to trade off a victory.
                if (not use_value or g is None or g.final.get("winner")!=1-v["actor"]
                        or probe.lesson is not None or probe.pressure
                        or any(x[0]==v["actor"] for x in first)):
                    continue
                observed = marks[stop-len(first):stop]
                g.counts["defeat_examined"] += 1
                if not propose(differences(observed)):
                    continue
                repair[i] = observed
                alternative = None
            else:
                alternative = _control(probe,pair,int(proposal<0),lines)
            if anchors:
                p = replace(p,game=anchors[i])
                probe = replace(probe,point=p)
            pinned[p.game] = v["revision"]
            # An independent stream per root prevents extra tests from
            # changing which later actions or initial worlds are sampled.
            rng = np.random.default_rng([0xAB13,*seeds])
            fresh = _seeds(rng,trials,seeds)
            # The control and unassisted arms deliberately reuse these worlds.
            rechecks[i] = tuple(fresh)
            if alternative is not None:
                controls[i] = (probe,alternative,fresh)
            if probe.pressure and p.moves[pair[int(proposal<0)]]["kind"]=="end":
                unassisted[i] = (replace(probe,pressure=False), fresh)
            for seed in fresh:
                follow.append((i,(g,probe,pair,[seed])))
        for start in range(0,len(follow),limit):
            block = follow[start:start+limit]
            reached = []
            more = []
            rows = _run(client,[j for _,j in block],catalog,predict,pinned,hits=reached,
                        **({"prospects":more} if any(i in repair for i,_ in block) else {}))
            for j,(i,_) in enumerate(block):
                extra[i].extend(rows[2*j:2*j+2])
                if i in repair:
                    fresh_marks[i].extend(more[2*j:2*j+2])
                hits[i].extend(reached[2*j:2*j+2])
        checked = [assess(first,[] if i in repair else second,q.point.view["actor"],q.point.view["turn"],
                          pressure=q.pressure)
                   for i,((_,q,_,_),first,second) in enumerate(zip(chunk,screen,extra,strict=True))]
        for i,observed in repair.items():
            episode,q,pair,_ = chunk[i]
            test = recovery_pair(observed,fresh_marks[i],screen[i],extra[i],q.point.view["actor"])
            episode.counts.update(defeat_reviewed=1,defeat_branches=len(extra[i]),branches=len(extra[i]))
            # Keep these independent of the confirmed win bank and its statistics.
            extra[i] = []
            if test is None:
                episode.counts["defeat_vetoed"] += 1
                continue
            checked[i]["resources"] = test
            if test["confirmed"]:
                good = int(test["margin"]<0)
                reason = risk(q.point.position,pair[good],pair[1-good])
                if reason:
                    test.update(confirmed=False,attribution_risk=reason)
                    checked[i]["status"] = "attribution_rejected"
                    episode.counts.update(defeat_vetoed=1,attribution_recovery_veto=1)
                    continue
                episode.counts["defeat_supported"] += 1
                v=q.point.view
                b=v.get("battle")
                kinds=[q.point.moves[j]["kind"] for j in pair]
                if b:
                    test["battle"] = dict(leader=b["target"]==v["me"]["leader"]["uid"],
                                          attack=b["attackPower"],defense=b["defensePower"])
                if (b and v["phase"]=="counter" and v["me"]["life"]
                        and b["target"]==v["me"]["leader"]["uid"]
                        and b["attackPower"]>=b["defensePower"] and "resolve" in kinds
                        and any(k in ("counter","counterEvent") for k in kinds)):
                    good=kinds[int(test["margin"]<0)]
                    episode.counts["defeat_accept_hit" if good=="resolve" else "defeat_counter"] += 1
                episode.recoveries.append((q.index,int(pair[0]),int(pair[1]),test["margin"]))
        for i,(probe,(choice,source),fresh) in controls.items():
            check = checked[i]
            if not check["accepted"]:
                continue
            point = probe.point
            winner = chunk[i][2][int(check["advantage"]<0)]
            rows, later = [], []
            # Only the third arm needs more simulator slots. Reuse precisely
            # the fresh world seeds of the two existing branches in order.
            for start in range(0,len(fresh),limit):
                job = (None,probe,(choice,),fresh[start:start+limit])
                rows.extend(_run(client,[job],catalog,predict,pinned,paths=later))
            from .arena import label
            same_attack_test = False
            if probe.pressure:
                from .pressure import lethal_attacks
                attacks = lethal_attacks(point)
                same_attack_test = winner in attacks and choice in attacks
            _guard(check, extra[i], rows, point.view["actor"],point.view["turn"],
                   label(point,choice), source, sum(winner in line for line in later),
                   same_attack_test=same_attack_test)
        for i,((episode,q,pair,_),check,matches) in enumerate(zip(chunk,checked,hits,strict=True)):
            if q.pressure:
                attack = next(j for j,k in enumerate(pair) if q.point.moves[k]["kind"]=="attack")
                tried = matches[attack::2]
                report = check["pressure"] = dict(arm=attack, worlds=len(tried),
                    continued=sum(t[0] for t in tried), changed=sum(t[2] for t in tried))
                if i in unassisted and check["accepted"] and report["changed"]:
                    # Losing after a forced extra attack cannot by itself
                    # teach ending to be better than the original attack.
                    bare,fresh = unassisted[i]
                    rows = []
                    for start in range(0,len(fresh),limit):
                        job = (None,bare,(pair[attack],),fresh[start:start+limit])
                        rows.extend(_run(client,[job],catalog,predict,pinned))
                    v = q.point.view
                    guard = _guard(check.copy(),extra[i],rows,v["actor"],v["turn"],
                                   "attack","unassisted",0)
                    report["unassisted"] = guard["control"]
                    check["branches"] = guard["branches"]
                    check["advantage"] = guard["advantage"]
                    if not guard["accepted"]:
                        check.update(accepted=False,status="control_unassisted")
            if i in disputed and (not check["accepted"] or
                    q.same(q.inspect_arm,pair[int(check["advantage"]>0)])):
                # A verified mistake downstream disqualifies negative
                # credit on the opening until a later independent retest.
                check.update(accepted=False,advantage=0.,status="effect_pending")
                episode.counts["effect_deferred"] += 1
        replications = confirm(client,catalog,predict,chunk,anchors,pinned,checked,controls,limit,trials)
        for i,((episode,q,pair,seeds),check,matches) in enumerate(zip(chunk,checked,hits,strict=True)):
            q.proof_seeds = ()
            if check["accepted"]:
                fresh, repeated = rechecks.get(i,()), replications.get(i,())
                draws = tuple(map(int,(*seeds,*fresh,*repeated)))
                if (len(seeds)==check["screen_worlds"] and len(fresh)==check["recheck_worlds"]
                        and len(repeated)==check.get("attribution",{}).get("worlds",0)
                        and len(set(draws))==len(draws)):
                    q.proof_seeds = draws
            sequences.results(episode,q,pair,check,matches)
            # Only fresh terminal returns. An inconclusive result is never
            # put in the confirmed bank or counted as a recommendation.
            if (hasattr(episode,"estimates") and q.lesson is None and not q.pressure
                    and check["signal"]=="terminal" and check["status"] in ("too_few","inconclusive")):
                a,b = check["recheck_wins"]
                if a!=b:
                    best = int(b>a)
                    if risk(q.point.position,pair[best],pair[1-best]):
                        check["status"] = "attribution_rejected"
                        episode.counts["attribution_estimate_veto"] += 1
                        continue
                    episode.estimates.append((q.index,int(pair[0]),int(pair[1]),
                                              (a-b)/check["recheck_worlds"],"paired"))
                    episode.counts["paired_estimates"] += 1
        return list(zip(screen,extra,checked,strict=True))
    finally:
        if anchors:
            with suppress(Exception):
                client.batch([dict(op="drop",game=n) for n in anchors])


def recheck_pair(client,point,catalog,predict,pair,*,seed,screen_worlds=2,recheck_worlds=6):
    """Evaluate an exact pair at the current cursor, leaving it untouched.

    The caller supplies one frozen prediction function for both players.
    The same zero-life attack-vs-end test applies to repair probes and
    ordinary training. The returned pressure field reports any intervention.
    A positive accepted advantage favours pair[0]. Insufficient evidence
    always returns zero. The legal move index includes physical DON choices.
    """
    a,b = pair
    from .experience import arm_index
    if (any(isinstance(i,(bool,np.bool_)) or not isinstance(i,(int,np.integer))
            or not 0<=i<len(point.moves) for i in pair)
            or arm_index(point.position,a)==arm_index(point.position,b)):
        raise ValueError("需要两个不同的合法操作编号")
    if (type(screen_worlds) is not int or not 1<=screen_worlds<=MAX_WORLDS
            or type(recheck_worlds) is not int or not MIN_DECISIVE<=recheck_worlds<=MAX_WORLDS):
        raise ValueError("初筛需要 1 至 32 组，复验需要 3 至 32 组")
    v = point.view
    prior = predict([point.position])[0][0] if len(point.moves)>2 else np.empty(0)
    probe = Probe(point,prior,-1,-1,pressure=_pressure_pair(point,pair))
    task = (None,probe,(int(a),int(b)),_seeds(np.random.default_rng(seed),screen_worlds))
    (_,_,check), = _retest(client,[task],catalog,predict,{point.game:v["revision"]},
                              recheck_worlds,64)
    return check


def _proof_kind(check):
    # The primary pair and its independent replication share this endpoint.
    # A third arm can cap the margin without changing the primary outcome.
    return {"terminal":"win","immediate":"tempo"}.get(check.get("signal"),"")


def _record(episode, probe, pair, results, check=None):
    from .arena import label
    from .blindspots import Challenge, nominate
    p = probe.point
    v, prior = p.view, probe.prior
    seat = v["actor"]
    wins,now,advantage = evidence(results,seat,v["turn"])
    trials = len(results)//2
    episode.depth = max(episode.depth, max(end-v["revision"] for _,end,_ in results))
    c = episode.counts
    c.update(searched=1, tried=2, branches=2*trials, unequal=int(wins[0]!=wins[1]),
             win_now=int(wins[0]==wins[1] and advantage!=0),
             alternative_won=int(wins[0]<wins[1]))
    discovery = {}
    if isinstance(pair, Challenge) and check is None:
        raise ValueError("主动抽查的选择必须经过独立复测流程")
    if check is not None:
        accepted = check["accepted"]
        advantage = check["advantage"] if accepted else 0.
        if isinstance(pair, Challenge):
            discovery = dict(blindspot=nominate(probe)[1], top_probability=probe.mass(pair[0]))
            c.update(blindspot_tested=1, blindspot_rechecked=int(check["recheck_worlds"]>0),
                     blindspot_supported=int(advantage>0), blindspot_overturned=int(advantage<0),
                     blindspot_uncertain=int(not advantage))
        signal = check["signal"]!="none"
        c.update(screened=1, screen_signals=int(signal), no_signal=int(not signal),
                 rechecked=int(check["recheck_worlds"]>0),
                 accepted=int(accepted), uncertain=int(signal and not accepted),
                 screen_branches=2*check["screen_worlds"],
                 recheck_branches=2*check["recheck_worlds"],
                 accepted_terminal=int(accepted and check["signal"]=="terminal"),
                 accepted_immediate=int(accepted and check["signal"]=="immediate"),
                 accepted_alternative=int(advantage<0))
        # These are overlapping slices of the existing comparisons. An
        # inconclusive signal or a third-arm veto is never a discovered error.
        for group, include in (("confident", probe.mass(pair[0]) >= CONFIDENT),
                               ("followup", v["phase"] in FOLLOWUPS)):
            if include:
                c[group+"_tested"] += 1
                c[group+"_accepted"] += int(accepted)
                c[group+"_overturned"] += int(accepted and advantage < 0)
        if signal and not accepted:
            c["uncertain_"+check["status"]] += 1
        # A weaker planner estimate from this decision must not bypass
        # verification when the attack sequence or its control was inconclusive.
        if not accepted and (check.get("pressure") or check["status"] in ("effect_pending","attribution_rejected") or signal and (
                check["status"] in ("disagrees","outcome_changed") or check.get("control"))):
            if hasattr(episode,"estimates"):
                episode.estimates[:] = [item for item in episode.estimates if item[0]!=probe.index]
            if hasattr(episode,"revoked_estimates"):
                episode.revoked_estimates.add(probe.index)
        if control := check.get("control"):
            c.update(controls=1, control_vetoes=int(not accepted),
                     control_followups=int(control["source"]=="followup"),
                     control_reorders=control["reordered"], control_branches=control["worlds"],
                     branches=control["worlds"])
        if pressure := check.get("pressure"):
            attack = pressure["arm"]
            supported = accepted and int(advantage<0)==attack
            c.update(pressure_tested=1, pressure_continued=pressure["continued"],
                     pressure_changed=pressure["changed"], pressure_supported=int(supported),
                     pressure_corrected=int(supported and attack==1))
            if bare := pressure.get("unassisted"):
                c.update(pressure_controls=1, control_branches=bare["worlds"],branches=bare["worlds"])
        episode.signals.append(dict(seat=seat,phase=v["phase"],kind=p.moves[pair[0]]["kind"],
                                    accepted=accepted, advantage=advantage))
    # The evaluated policy may have needed a second attack absent in the
    # planner's original suggestion. Keep that route distinct in the log.
    assisted = (check or {}).get("pressure",{}).get("changed",0)
    if not assisted and probe.same(pair[1],probe.question) and check is not None:
        support = advantage if probe.question_first else -advantage
        c.update(tree_question_tested=1, tree_question_supported=int(support>0),
                 tree_question_rejected=int(support<0))
    if not assisted and probe.same(pair[1],probe.challenge) and check is not None:
        support = advantage if probe.challenge_first else -advantage
        c["plan_checked"] += 1
        c["plan_confirmed"] += int(support>0)
        c["plan_reversed"] += int(support<0)
        for row in episode.foresight:
            if row["revision"] == v["revision"]:
                row["verified"] = "confirmed" if support>0 else "reversed" if support else "unclear"
                row["testedWins"] = wins[::-1] if probe.challenge_first else wins
                row["testedWorlds"] = trials
    if advantage:
        if hasattr(episode,"proof_sources"):
            if any(row[0]==probe.index for row in episode.preferences):
                episode.proof_sources.pop(probe.index,None)
                getattr(episode,"proof_kinds",{}).pop(probe.index,None)
            elif check and check["accepted"] and getattr(probe,"proof_seeds",()):
                episode.proof_sources[probe.index] = probe.proof_seeds
                if hasattr(episode,"proof_kinds") and (kind:=_proof_kind(check)):
                    episode.proof_kinds[probe.index] = kind
        episode.preferences.append((probe.index,*pair,advantage))
    c["compared_phase_"+v["phase"]] += 1
    for kind in {p.moves[j]["kind"] for j in pair}:
        c["compared_"+kind] += 1
    active = [j for j in pair if p.moves[j]["kind"] == "activate"]
    if active and v["phase"] == "main":
        leader = any(p.moves[j]["source"] == v["me"]["leader"]["uid"] for j in active)
        verified = bool(check and check["accepted"])
        c.update(ability_compared=1, ability_accepted=int(verified),
                 ability_preferred=int(verified and pair[int(advantage < 0)] in active),
                 ability_leader_compared=int(leader), ability_leader_accepted=int(leader and verified))
    me, other = v["me"], v["other"]
    if len(episode.examples)<64:
        recommended = pair[int(advantage<0)]
        episode.examples.append((p.position,prior,{
            "turn":v["turn"],"revision":v["revision"],"seat":seat,
            "leader":me["leader"]["id"],"vs":other["leader"]["id"],
            "life":[me["life"],other["life"]],"don":[me["activeDon"],other["activeDon"]],
            "hand":[me["handCount"],other["handCount"]],
            "board":[len(me["board"]),len(other["board"])],
            "labels":[label(p,j) for j in range(len(prior))],
            "tested":[label(p,j)+("，接续进攻" if assisted and p.moves[j]["kind"]=="attack" else "")
                      for j in pair], "wins":wins, "worlds":trials,
            "immediate":now,"preference":advantage,**(check or {}),**discovery,
            "chosen":probe.played,"suggested":recommended,
            "kind":p.moves[recommended]["kind"],"trials":check["branches"] if check else 2*trials,
            "different":3 if check and check.get("control") else 2}))


def compare(client, catalog, predict, episodes, roots, names, budget):
    """Use the completed game handles as rewind cursors after logs have been saved."""
    chunks, parents, revisit = prepare_reviews(catalog, predict, episodes, roots, budget)
    cursors = {n:g.final["revision"] for n,g in zip(names,episodes,strict=True)}
    run_reviews(client, catalog, predict, budget, cursors, chunks, parents, revisit)


def prepare_reviews(catalog, predict, episodes, roots, budget):
    """Freeze all questions and worlds before any results from this batch are known."""
    if not 2 <= budget.simulations <= 64 or budget.simulations % 2:
        raise ValueError("配对分支数应为 2 到 64 之间的偶数")
    trials = getattr(budget,"recheck_worlds",0)
    if type(trials) is not int or (trials!=0 and not MIN_DECISIVE<=trials<=MAX_WORLDS):
        raise ValueError("复验需要 3 至 32 组，旧任务使用 0")
    available = 128-len(episodes)
    limit = min(64,available)//budget.simulations
    if limit<1:
        raise ValueError("并行对局过多，模拟器无法分配推演空间")
    if trials:
        # An isolated task needs no pin. Multiple tasks may each need one.
        limit = min(limit,max(1,available//(budget.simulations+1)))
    tasks = []
    parents = {}
    revisit = {}
    for g, points in zip(episodes,roots,strict=True):
        # A targeted practice game reserves up to half the regular probe
        # budget for a previously weak decision type, never a preferred move.
        rng = np.random.default_rng([g.seed,0xAFF1])
        count = max(1,round(len(points)*budget.rate)) if points and budget.rate else 0
        if not count:
            continue
        from .revision import disagreements as expert_conflicts
        conflicts = expert_conflicts(predict,points) if trials else {}
        reserved, repeats = _main_probes(points, catalog, rng, conflicts)
        if conflicts:
            g.counts["expert_disagreements"] += len(conflicts)
        # Reserve a missed zero-life attack before deployment and generic
        # questions can exhaust the budget, including a one-slot game.
        missed = None
        if trials:
            from .prospects import combat_question
            missed = combat_question(points,repeats,rng,missed_only=True)
            if missed:
                i,pair = missed
                limit_before = max(count,len(reserved))
                reserved.pop(i,None)
                if len(reserved)>=limit_before:
                    # Keep the original work budget. A random tie-breaker
                    # prevents a given seat always losing its activation.
                    reserved.pop(int(rng.choice(list(reserved))))
                reserved[i] = pair
                g.counts["combat_questions"] += 1
                g.counts["missed_attack_questions"] += 1
        g.counts.update(ability_reserved=len(reserved)-int(bool(missed)), ability_extra=max(0, len(reserved)-count),
                        ability_repeats=len(repeats))
        count = min(len(points)-len(repeats), max(count, len(reserved)))
        followups = _deploy_probes(points, count-len(reserved), rng)
        g.counts["deployment_reserved"] += len(followups)
        reserved.update(followups)
        chosen = list(reserved)
        # Do not let recurring focus errors and planner suggestions fill every
        # remaining slot. With at least two free slots, preserve both routes.
        free = count - len(chosen)
        open_slots = min(free-1, max(1, count//4)) if trials and free >= 2 else 0
        directed = count - open_slots
        if trials and len(chosen)<directed and getattr(g,"final",{}).get("winner") in (0,1):
            from .resources import reader
            from .prospects import life_question
            seat = 1-g.final["winner"]
            head = reader(predict,seat)
            if head is not None and head.ready:
                question = life_question(points,set(chosen)|repeats,seat,rng)
                if question:
                    i,pair = question
                    reserved[i] = pair
                    chosen.append(i)
                    g.counts["life_questions"] += 1
        if trials and not missed and len(chosen)<directed:
            question = combat_question(points,set(chosen)|repeats,rng)
            if question:
                i,pair = question
                reserved[i] = pair
                chosen.append(i)
                g.counts["combat_questions"] += 1
        if conflicts and len(chosen)<directed:
            # Spend one existing directed slot, never a random exploration
            # slot. A disagreement receives the same paired test and veto
            # as every other proposal.
            eligible = [i for i in conflicts if i not in chosen and i not in repeats
                        and points[i].challenge is None and points[i].question is None]
            if eligible:
                i = max(eligible,key=lambda j:conflicts[j][2])
                reserved[i] = (points[i].first(),conflicts[i][0])
                chosen.append(i)
        if g.focus and count:
            matches = [i for i,q in enumerate(points)
                       if i not in repeats and q.point.view["phase"]+":"+q.point.moves[q.first()]["kind"] == g.focus]
            overlap = sum(i in reserved for i in matches)
            options = [i for i in matches if i not in reserved]
            n = min(len(options), directed-len(chosen), max(0, (count+1)//2-overlap))
            if n:
                chosen.extend(rng.choice(options,n,replace=False))
            g.counts.update(focus_games=1, focus_hits=int(n+overlap>0), focus_probes=n+overlap)
        # Give disagreements first access to part of the original budget.
        # An online prediction is a question for independent full games,
        # never an extra win, label or automatic training target.
        disagreements = [i for i,q in enumerate(points)
                         if q.challenge is not None and i not in chosen and i not in repeats]
        take = min(len(disagreements), directed-len(chosen), (count+1)//2)
        if take:
            chosen.extend(rng.choice(disagreements,take,replace=False))
        if trials and len(chosen) < directed:
            # Give an unconfirmed proposal a separate test, without taking
            # slots reserved for exploration or giving it a positive label.
            pending = [i for i,q in enumerate(points) if q.question is not None
                       and q.challenge is None and i not in chosen and i not in repeats]
            if pending:
                i = int(rng.choice(pending))
                reserved[i] = (points[i].first(), points[i].question)
                chosen.append(i)
        links = {}
        if trials and g.samples:
            links = sequences.edges(points,repeats)
            slots = min(directed-len(chosen),(count-len(chosen))//2)
            linked = sequences.reserve(points,links,chosen,reserved,slots,rng)
            reserved.update(linked)
            chosen.extend(linked)
            g.counts["sequence_reserved"] += len(linked)
        if trials and len(chosen)<count:
            exclude = set(chosen) | repeats
            rest = [i for i in range(len(points)) if i not in exclude]
            probes, stats = _explore(points, rest, count-len(chosen), rng)
            g.counts.update(stats)
            reserved.update(probes)
            chosen.extend(probes)
        elif len(chosen)<count:
            rest = np.setdiff1d(np.arange(len(points)), [*chosen,*repeats])
            chosen.extend(rng.choice(rest,count-len(chosen),replace=False))
        for i,j in links.items():
            if j in chosen and i not in chosen:
                revisit[id(points[j])] = points[i]
        inspect = []
        for idx in sorted(chosen,reverse=True):
            q = points[idx]
            q.lesson = None
            q.inspect_arm = None
            pair = reserved.get(idx)
            if pair is None:
                pair = (candidates(q.prior,rng,q) if q.challenge is None
                        else (q.first(),q.challenge))
            if idx in conflicts and any(q.same(k,pair[1]) for k in conflicts[idx][1]):
                g.counts["expert_questions"] += 1
                for arm in pair:
                    if (not q.same(arm,q.played) and
                            q.point.moves[arm]["kind"] in ("activate","play","deploy","deployPermanent")):
                        inspect.append((conflicts[idx][2],idx,arm))
            q.pressure = bool(trials and _pressure_pair(q.point,pair))
            seeds = (_seeds(rng,budget.simulations//2) if trials else
                     rng.integers(1,2**31-1,size=budget.simulations//2))
            tasks.append((g,q,pair,seeds))
            if (not q.pressure and idx in links and links[idx] in chosen
                    and any(q.same(q.played,arm) for arm in pair)):
                parents[id(points[links[idx]])] = q
                g.counts["sequence_links"] += 1
        if inspect:
            # One unobserved continuation of the strongest dispute per
            # game. All real-game comparisons retain their original quota.
            _,idx,arm = max(inspect)
            points[idx].inspect_arm = arm
    return sequences.batches(tasks,parents,limit,revisit), parents, revisit


def run_reviews(client, catalog, predict, budget, cursors, chunks, parents, revisit):
    trials = getattr(budget, "recheck_worlds", 0)
    available = 128-len(cursors)
    for chunk in chunks:
        if trials:
            tested = _retest(client,chunk,catalog,predict,cursors,trials,available)
            earlier = []
            for (g,probe,pair,_),(screen,extra,check) in zip(chunk,tested,strict=True):
                _record(g,probe,pair,screen+extra,check)
                # A verified attacking line may require a later swing. It
                # cannot be replayed as a single certified action upstream.
                if check.get("pressure",{}).get("changed"):
                    continue
                if id(probe) in parents:
                    parents[id(probe)].lesson = sequences.certified(probe,pair,check)
                if id(probe) in revisit and check["accepted"]:
                    lesson = sequences.certified(probe,pair,check)
                    if lesson:
                        earlier.append(sequences.earlier(g,revisit[id(probe)],lesson,budget.simulations))
                        g.counts.update(sequence_links=1,sequence_extra=1)
            if earlier:
                checks = _retest(client,earlier,catalog,predict,cursors,trials,available)
                for (g,q,pair,_),(screen,extra,check) in zip(earlier,checks,strict=True):
                    _record(g,q,pair,screen+extra,check)
            continue
        results = _run(client,chunk,catalog,predict,cursors)
        for i,(episode,probe,pair,_) in enumerate(chunk):
            lo = i*budget.simulations
            _record(episode,probe,pair,results[lo:lo+budget.simulations])
