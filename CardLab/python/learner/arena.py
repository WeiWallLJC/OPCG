"""Batched self-play and held-out, paired games. No card-specific policy."""
from __future__ import annotations

from collections import Counter, defaultdict
from dataclasses import dataclass, field
from contextlib import suppress
from math import comb
from uuid import uuid4

import numpy as np

from cardlab import Client, Json
from .metatrace import CardTrace, MetaTrace
from .search import Point, Tree, advance_history, alternatives, search
from .selection import SamplingGuard, Selector, preferred
from .terminal_log import TerminalTrace


@dataclass(frozen=True)
class Budget:
    rate: float = .12
    simulations: int = 6
    depth: int = 5
    rollout: float = .75
    matched: bool = False
    greedy: bool = False
    recheck_worlds: int = 0
    plan_per_seat: int = 0
    # In specialist training the other seat uses the frozen reference.
    learner_seat: int | None = None
    collect_outlook: bool = False
    # Frozen at the beginning of a self-play batch. Off for normal evaluation.
    pacing: object | None = None


@dataclass
class Episode:
    seed: int
    first: int
    # During evaluation the candidate controls this seat. In training it controls both.
    candidate: int | None = None
    history: tuple = field(default_factory=lambda: ([], []))
    decisions: list = field(default_factory=list)
    samples: list = field(default_factory=list)
    searched_samples: list = field(default_factory=list)
    preferences: list = field(default_factory=list)
    # Verified choices on an unplayed continuation have no real game return.
    branch_comparisons: list = field(default_factory=list)
    # Judge-only provenance. Shared worlds are counted once across all arms.
    proof_sources: dict[int,tuple[int,...]] = field(default_factory=dict,kw_only=True)
    branch_sources: list[tuple[int,...]] = field(default_factory=list,kw_only=True)
    proof_kinds: dict[int,str] = field(default_factory=dict,kw_only=True)
    branch_kinds: list[str] = field(default_factory=list,kw_only=True)
    examples: list = field(default_factory=list)
    counts: Counter = field(default_factory=Counter)
    final: Json = field(default_factory=dict)
    log: Json | None = None
    depth: int = 0
    focus: str | None = None
    signals: list = field(default_factory=list)
    milestones: list = field(default_factory=list)
    recoveries: list = field(default_factory=list)
    # Judge-only output. Neither this nor log is included in training inputs.
    terminal_audit: Json | None = None
    foresight: list = field(default_factory=list)
    meta_sides: list[dict[str, int]] = field(default_factory=lambda: [{}, {}])
    meta_cards: list[dict[str, dict[str, int]]] = field(default_factory=lambda: [{}, {}])
    # Weak estimates remain separate from independently confirmed preferences.
    estimates: list = field(default_factory=list)
    pace_events: list = field(default_factory=list)
    targeted: bool = False

    def __post_init__(self):
        # The simulator's shuffle and the player's random choices are independent.
        self.rng = np.random.default_rng([self.seed, 0xBC16])

    def finish(self, view, *, matched=False):
        if view["winner"] not in (0, 1):
            raise RuntimeError("没有正常分出胜负，本局不加入训练")
        self.final = view
        for seat, position, target, value, index, searched in self.decisions:
            z = 1. if view["winner"] == seat else -1.
            # In paired training the final result supervises the value only.
            # A sampled play on the winning side can still be a mistake.
            if not searched and not matched:
                target = outcome_policy(target, index, value, z)
            self.samples.append((position, target, z))
            if searched:
                self.searched_samples.append(self.samples[-1])
        self.decisions.clear()


class _SampleStart:
    """Save indices before an optional main activation, before review runs."""

    def __init__(self, game):
        self.index = len(game.decisions)
        self.estimates = len(game.estimates)
        self.examples = len(game.examples)
        self.plans = len(game.foresight)
        self.pace_events = len(game.pace_events)
        self.counts = game.counts.copy()

    def discard(self, game, probes):
        # Only the suffix can be discarded. All earlier sample indices stay
        # valid for review, distillation, weak estimates and targeted repairs.
        game.counts["cancelled_routes"] += 1
        game.counts["cancelled_samples"] += len(game.decisions) - self.index
        del game.decisions[self.index:]
        del probes[self.index:]
        del game.estimates[self.estimates:]
        del game.examples[self.examples:]
        del game.foresight[self.plans:]
        del game.pace_events[self.pace_events:]
        # Keep the actual moves, planning work and complete referee replay.
        # Learning coverage and the number of probes count retained rows only.
        for key in game.counts:
            if key.startswith(("learn_", "samples_seat_", "odds_")) or key in (
                    "decisions", "learner_decisions", "top", "concentrated", "searched",
                    "tried", "plan_estimates"):
                game.counts[key] = self.counts[key]


def _settle_exhausted(point):
    """Every retained move and every observed continuation led straight back.

    A mandatory loss on passing the turn can leave only empty activations
    after rule filtering. Play the original legal end action and let the
    referee resolve it. Never turn an action-count limit into a result.
    """
    facts = point.view.get("choiceFacts") or {}
    if point.policy_indices is not None:
        for i, move in enumerate(alternatives(point.view)):
            if (move["kind"] == "end" and i not in point.policy_indices and
                    facts.get(move["key"], {}).get("terminalOutcome") == -1):
                return Point(point.game, point.view, point.history, [move], (), (i,))
    raise RuntimeError("主阶段所有操作都返回原局面，裁判未提供可结算的结束回合操作")


def outcome_policy(prior, chosen, value, z):
    """Bounded advantage step on the chosen action; no loss reward for a specific move."""
    target = prior.astype(np.float64)
    advantage = z - value
    if advantage >= 0:
        target *= 1 - .25 * advantage
        target[chosen] += .25 * advantage
    else:
        # Transfer a fraction of the chosen probability to the other actions,
        # retaining their relative likelihood even when the choice set is large.
        amount = -.25 * advantage * target[chosen]
        others = target.copy()
        others[chosen] = 0
        if others.sum() < 1e-8:
            others.fill(1.)
            others[chosen] = 0
        target[chosen] -= amount
        target += amount * others / others.sum()
    return (target / target.sum()).astype(np.float32)


def label(p, i):
    move = p.moves[i]
    text = move["label"]
    if move.get("donIds"):
        text += "（咚 " + "、".join(map(str, move["donIds"])) + "）"
    return text


def example(p, tree, prior, chosen):
    v, root = p.view, tree.root
    me, other = v["me"], v["other"]
    top = int(root.policy().argmax())
    return (p.position, prior.copy(), {
        "turn": v["turn"], "revision": v["revision"], "seat": v["actor"],
        "leader": me["leader"]["id"], "vs": other["leader"]["id"],
        "life": [me["life"], other["life"]], "don": [me["activeDon"], other["activeDon"]],
        "hand": [me["handCount"], other["handCount"]], "board": [len(me["board"]), len(other["board"])],
        "labels": [label(p, i) for i in range(len(prior))], "chosen": chosen,
        "suggested": top, "kind": p.moves[top]["kind"],
        "visits": int(root.visits[top]), "trials": int(root.visits.sum()),
        "different": int(np.count_nonzero(root.visits)),
    })


def play(client: Client, setup: Json, games: list[Episode], predict, *, reference=None,
         budget=Budget(), save_first=False, legacy_reference=False, defer_review=False):
    """One engine, one deck pairing. Each controller receives only its own encoded inputs."""
    from .experience import arm_index, arm_mass
    if not 1 <= len(games) <= 128:
        raise ValueError("Expected 1 to 128 simultaneous games")
    specialist = budget.learner_seat is not None
    if specialist and (budget.learner_seat not in (0, 1) or reference is None
                       or not budget.matched or budget.greedy):
        raise ValueError("单侧学习需要指定学习席、固定对手和成对复测")
    training = reference is None or specialist
    if defer_review and (not training or not budget.matched or specialist or len(games) != 1):
        raise ValueError("只能单独调度一场双方学习的自对弈复验")

    def uses_policy(actor, game):
        if specialist:
            return actor == budget.learner_seat
        return training or actor == game.candidate
    if legacy_reference and training:
        raise ValueError("旧推演仅用于独立对照")
    if any(training != (g.candidate is None) for g in games):
        raise ValueError("Mixed training and evaluation games")
    catalog = {x["id"]: x for x in setup["cards"]}
    prefix = "match_" + uuid4().hex
    names = [f"{prefix}_{i}" for i in range(len(games))]
    probes = [[] for _ in games]
    first_main = [set() for _ in games]
    traces = [TerminalTrace() for _ in games] if training else None
    meta = [MetaTrace() for _ in games] if training else None
    cards = [CardTrace() for _ in games] if training else None
    planners = []
    if budget.plan_per_seat:
        from .foresight import Planner, LIVE
        if len(games) + LIVE.worlds*LIVE.width > 128:
            raise ValueError("没有足够的推演桌位")
        planners = [Planner(client,LIVE,free_tables=128-len(games),
                            collect=training and budget.matched and bool(budget.recheck_worlds))
                    for _ in games]
        for g in games:
            g.counts["plan_games"] += 1
    if budget.greedy or specialist:
        selectors = [Selector() for _ in games]
    guards = [SamplingGuard() for _ in games] if training and not budget.greedy else []
    starts = [None] * len(games)
    try:
        client.batch([dict(op="new", game=name, setup=setup, seed=g.seed, first=g.first)
                      for name, g in zip(names, games)])
        replies = client.batch([dict(op="decision", game=name, compact=True) for name in names])
        live = dict(enumerate(replies))
        while live:
            points, groups, predictions, trees = {}, defaultdict(list), {}, {}
            for i, view in live.items():
                g = games[i]
                if view["revision"] >= 2000:
                    raise RuntimeError(f"对局未完成，种子 {g.seed}，不计为平局")
                p = points[i] = Point.make(names[i], view, g.history, catalog)
                if guards and guards[i].observe(view, p.moves):
                    starts[i].discard(g, probes[i])
                    if planners:
                        planners[i].cancel_route()
                    if guards[i].exhausted(p.moves):
                        p = points[i] = _settle_exhausted(p)
                        g.counts["exhausted_windows"] += 1
                if planners:
                    if legacy_reference:
                        planners[i].generic = view["actor"] == g.candidate
                    planners[i].notice(p)
                if p.policy_indices is not None:
                    g.counts["terminal_filtered"] += 1
                    if len(p.moves) == 1:
                        g.counts["terminal_forced"] += 1
                if len(p.moves) > 1:
                    groups[uses_policy(view["actor"], g)].append(i)
            for use_new, indices in groups.items():
                model = predict if use_new else reference
                results = model([points[i].position for i in indices])
                for i, (prior, value) in zip(indices, results, strict=True):
                    predictions[i] = prior, value
                    g = games[i]
                    if training and not budget.matched and g.rng.random() < budget.rate:
                        trees[i] = Tree.start(points[i], prior, value, g.rng)
            if trees:
                room = 128-len(games)
                if not room:
                    raise ValueError("模拟器没有空余桌位用于采样搜索")
                roots = list(trees.values())
                for start in range(0,len(roots),room):
                    search(client, roots[start:start+room], catalog, predict, budget.simulations,
                           budget.depth, budget.rollout)
            requests = []
            picked = {}
            for i, p in points.items():
                g = games[i]
                v = p.view
                index, note = 0, None
                if guards and uses_policy(v["actor"], g) and v["phase"] == "main" and any(
                        m["kind"] == "activate" for m in p.moves):
                    starts[i] = _SampleStart(g)
                if i in predictions:
                    student = uses_policy(v["actor"], g)
                    learning = training and student
                    greedy = budget.greedy or (specialist and not student)
                    if specialist:
                        g.counts["learner_decisions" if student else "rival_decisions"] += 1
                    prior, value = predictions[i]
                    tree = trees.get(i)
                    target = tree.root.policy() if tree else prior
                    advice = None
                    # The same seat budget applies to both controllers. A
                    # simulated rival uses this actor's model, never a read
                    # of the hidden opponent's policy or actual hand.
                    if planners and planners[i].scheduled(p, prior, budget.plan_per_seat):
                        controller = predict if student else reference
                        # In the dedicated swap test the other seat always
                        # uses full planning, even after a change of priority.
                        if budget.pacing is not None:
                            regular = student and not (specialist or g.focus or g.targeted)
                            planners[i].pacing = budget.pacing if regular else None
                        advice = planners[i].think(p, prior, controller)
                        report = advice.report
                        if event := getattr(advice, "pace", None):
                            key, mode, verdict = event
                            g.counts["pace_eligible"] += 1
                            if mode == "skip":
                                g.counts["pace_skipped"] += 1
                                g.counts["pace_skipped_" + v["phase"]] += 1
                            else:
                                g.counts["pace_" + verdict] += 1
                                terminal = report.get("tree", {}).get("terminal") or {}
                                g.counts["pace_full_steps"] += terminal.get("steps", 0)
                                if mode == "audit":
                                    g.counts["pace_audited"] += 1
                                    g.counts["pace_audit_changed"] += int(verdict == "miss")
                            if learning:
                                g.pace_events.append((len(g.decisions), report["original"], key, mode, verdict))
                        g.counts["live_windows"] += 1
                        # Count proposals separately from validated training labels.
                        if combo := report.get("combination"):
                            g.counts["combo_windows"] += 1
                            g.counts["combo_routes"] += combo["checked"]
                            if combo.get("selected"):
                                g.counts["combo_selected_"+combo["confirmation"]] += 1
                        if saved := report.get("conservation"):
                            g.counts["conserved_"+saved["reason"]] += 1
                        if finish := report.get("finishCheck"):
                            g.counts["finish_windows"] += 1
                            g.counts["finish_selected"] += int(finish.get("selected") is not None)
                            for wins in finish.get("defenseWins",{}).values():
                                g.counts["finish_defense_checked"] += 1
                                g.counts["finish_defense_veto"] += int(wins < finish["worlds"])
                        if report.get("outlook") or report.get("deploymentOutlook"):
                            g.counts["outlook_checks"] += 1
                        if report.get("revisited"):
                            g.counts["outlook_revisited"] += 1
                        if outlook := report.get("outlook"):
                            g.counts["outlook_routes"] += len(outlook.get("futureTests",()))
                            g.counts["outlook_reserved"] += int(bool(outlook.get("followUp")))
                        if learning and budget.matched:
                            for estimate in planners[i].estimates:
                                g.estimates.append((len(g.decisions),*estimate))
                                g.counts["plan_estimates"] += 1
                        if legacy_reference:
                            version = "tree" if planners[i].generic else "legacy"
                            g.counts[version+"_calls"] += 1
                            g.counts[version+"_switched"] += int(advice.challenger is not None)
                            g.counts[version+"_work"] += report.get("steps",0)
                        g.counts["plan_"+report["status"]] += 1
                        g.counts["plan_branches"] += report.get("branches",0)
                        g.counts["plan_steps"] += report.get("steps",0)
                        if info := report.get("tree"):
                            g.counts.update(tree_positions=1,tree_branches=info["branches"],
                                            tree_depth_total=info["depth"],tree_changes=int(info["changed"]),
                                            tree_diverged=info["diverged"])
                            if check := info.get("terminal"):
                                g.counts.update(tree_retests=1,tree_retest_swaps=int(check["changed"]))
                                if control := check.get("continuationCheck"):
                                    g.counts.update(tree_control_tests=1,
                                                    tree_control_verified=int(control["verified"]),
                                                    tree_control_opening=int(control["keptOpening"]))
                                if info.get("exploratory"):
                                    g.counts.update(tree_extra_tests=1,tree_extra_swaps=int(check["changed"]))
                            if "question" in info:
                                g.counts["tree_questions"] += 1
                        if report.get("continuation"):
                            g.counts["tree_continuations"] += 1
                    policy = advice.scores if advice is not None else target
                    weights = policy.astype(np.float64)
                    if learning:
                        if getattr(p.position,"deck",None) is not None:
                            g.counts["odds_known" if p.position.deck[1][0,36] else "odds_unknown"] += 1
                        weights = .96 * weights + .04 / len(weights)
                        if guards:
                            guards[i].restrict(weights)
                    weights /= weights.sum()
                    index = (selectors[i].choose(v,p.moves,policy,p.position) if greedy else
                             int(g.rng.choice(len(weights), p=weights)))
                    baseline = preferred(prior,p.position)
                    first_arm = arm_index(p.position,baseline)
                    played_arm = arm_index(p.position,index)
                    challenge = advice.challenger if advice is not None else None
                    if challenge is not None and arm_index(p.position,challenge)==first_arm:
                        challenge = None
                    if advice is not None and index != preferred(policy, p.position):
                        planners[i].cancel_route()
                    if challenge is not None:
                        g.counts["plan_changed"] += 1
                        g.counts["plan_followed"] += int(played_arm == arm_index(p.position,challenge))
                        if learning:
                            g.foresight.append(dict(turn=v["turn"],revision=v["revision"],
                                leader=v["me"]["leader"]["id"], vs=v["other"]["leader"]["id"],
                                life=[v["me"]["life"],v["other"]["life"]],played=index,
                                seed=g.seed, **advice.report))
                    if learning:
                        if budget.matched:
                            from .continuations import Probe
                            g.counts[f"samples_seat_{v['actor']}"] += 1
                            question = advice.report.get("tree",{}).get("question") if advice else None
                            probes[i].append(Probe(p,prior,index,len(g.decisions),challenge,question,
                                                   baseline=baseline,
                                                   segment=g.counts["rival_decisions"]))
                            g.counts["learn_phase_"+v["phase"]] += 1
                            for kind in {a["kind"] for a in p.moves}:
                                g.counts["learn_"+kind] += 1
                        g.decisions.append((v["actor"], p.position, target, value, index, bool(tree)))
                    if tree:
                        g.depth = max(g.depth, tree.deepest)
                        g.counts["searched"] += 1
                        g.counts["tried"] += int(np.count_nonzero(tree.root.visits))
                        if len(g.examples) < 64:
                            g.examples.append(example(p, tree, prior, index))
                    g.counts["decisions"] += 1
                    g.counts["top"] += int(played_arm==first_arm)
                    g.counts["concentrated"] += int(arm_mass(p.position,prior,baseline) > .98)
                    if i == 0 and save_first:
                        note = {"policy": "sampled-search-v1" if tree else "cardlab-network-v1",
                                "actorValue": float(value), "prior": float(prior[index]),
                                "sampleProbability": 1. if greedy else float(weights[index])}
                        if advice is not None:
                            note["foresight"] = advice.report
                            if event := getattr(advice, "pace", None):
                                key, mode, verdict = event
                                note["planning"] = dict(situation=key[0], mode=mode, result=verdict)
                        if tree:
                            note["alternatives"] = [
                                {"label": label(p, int(j)), "visits": int(tree.root.visits[j]),
                                 "meanValue": round(float(tree.root.returns[j]/tree.root.visits[j]), 4)}
                                for j in np.flatnonzero(tree.root.visits)[:24]]
                if guards and uses_policy(v["actor"], g):
                    guards[i].record(v, p.moves, index)
                if i == 0 and save_first and p.policy_indices is not None:
                    if note is None:
                        note = {"policy":"terminal-rule", "sampleProbability":1.0}
                    note["terminalFilter"] = True
                if ((budget.collect_outlook or (training and budget.matched))
                        and v["phase"]=="main" and v["actor"]==v["turnOwner"]
                        and (not specialist or v["actor"]==budget.learner_seat)):
                    from .resources import vector
                    entering = v["turn"] not in first_main[i]
                    passing = p.moves[index]["kind"]=="end"
                    if entering or passing:
                        first_main[i].add(v["turn"])
                        for ending in ((False,True) if entering and passing else (passing,)):
                            g.milestones.append((v["actor"],vector(v,catalog,passing=ending)))
                g.counts["move_" + p.moves[index]["kind"]] += 1
                if training:
                    picked[i] = (index, (prior, target, weights) if i in predictions else None,
                                 advice if i in predictions else None)
                act = p.step(index)
                if note:
                    act["analysis"] = note
                requests.append(act)
                g.history = advance_history(g.history, v)
            replies = client.batch(requests)
            live = {}
            redraws = []
            for i, view in zip(points, replies, strict=True):
                if training:
                    index, scores, advice = picked[i]
                    games[i].terminal_audit = traces[i].record(
                        client, points[i], view, index, scores, greedy=budget.greedy or
                        (specialist and points[i].view["actor"] != budget.learner_seat))
                    meta[i].record(client, points[i], view, index, advice)
                    cards[i].record(points[i], view, index, redraws)
                if view["actor"] == -1:
                    games[i].finish(view,matched=budget.matched)
                    if (i == 0 and save_first) or games[i].terminal_audit is not None:
                        games[i].log = client.replay(names[i])
                else:
                    live[i] = view
            if redraws:
                CardTrace.read_redraws(client, redraws)
        if defer_review:
            # The review worker restores this exact trajectory before probing.
            # Its private replay is separate from the optional saved example.
            game = games[0]
            log = game.log if game.log is not None else client.replay(names[0])
            return game, probes[0], meta[0], cards[0].finish(), log, names[0]
        if training and budget.matched:
            from .continuations import compare
            controllers = predict
            if specialist:
                controllers = (predict, reference) if budget.learner_seat == 0 else (reference, predict)
            compare(client, catalog, controllers, games, probes, names, budget)
        if training:
            for game, trace, card_trace in zip(games, meta, cards, strict=True):
                game.meta_sides = trace.finish(game)
                game.meta_cards = card_trace.finish()
        return games
    finally:
        with suppress(Exception):
            client.batch([dict(op="drop", game=name) for name in names])


def paired_result(games):
    """One independent observation per shuffle, with swapped controllers."""
    won = split = lost = 0
    if len(games) % 2:
        raise ValueError("Incomplete pair")
    for a, b in zip(games[::2], games[1::2]):
        if (a.seed, a.first) != (b.seed, b.first) or (a.candidate, b.candidate) != (0, 1):
            raise ValueError("Unmatched pairs")
        wins = (a.final["winner"] == 0) + (b.final["winner"] == 1)
        won += wins == 2
        split += wins == 1
        lost += wins == 0
    n = won + lost
    p = sum(comb(n, k) for k in range(won, n+1)) / 2**n
    return dict(pairs=len(games)//2, wins=2*won + split, sweep=won, split=split,
                swept=lost, p=p, promote=len(games) >= 40 and p <= .05 and won > lost)
