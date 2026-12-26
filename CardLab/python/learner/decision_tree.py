"""Batched, observation-bound continuation search on disposable sampled games.

One node represents a *policy* tried in every world. Fork a sibling only when
the actor can make the same choice from the same observation in all worlds.
There is no per-deal maximization. Divergent private draws and replies return
control to the seat policy. The next real observation can start a new search.
"""
from __future__ import annotations

from copy import copy
from dataclasses import dataclass, field
from hashlib import blake2b
import json
from uuid import uuid4

from cardlab import BatchError


def visible_key(view, moves):
    # Compact decisions omit the static catalog. Include actual hand slots,
    # unit identities, selected DON identities, visible events and legal order.
    # Never use the hidden deal, a game handle, or a lossy feature embedding.
    fields = ("turn", "actor", "phase", "turnOwner", "extraTurns", "me", "other",
              "battle", "pending", "choiceFacts", "events")
    state = [view.get(k) for k in fields]
    state.append([(m["key"], m.get("donIds")) for m in moves])
    encoded = json.dumps(state, ensure_ascii=False, sort_keys=True,
                         separators=(",", ":")).encode("utf8")
    return blake2b(encoded, digest_size=24).digest()


@dataclass(frozen=True)
class Decision:
    observation: bytes
    index: int
    kind: str


@dataclass(frozen=True)
class Plan:
    actor: int
    turn: int
    actions: tuple[Decision, ...]

    def cursor(self):
        return Cursor(self)


class Cursor:
    """Execute only the tested prefix; no guessed card or target is remapped."""
    def __init__(self, plan):
        self.plan = plan
        self.position = 0
        self.valid = True

    @property
    def done(self):
        return not self.valid or self.position == len(self.plan.actions)

    def cancel(self):
        self.valid = False

    def matches(self, view, moves):
        if self.done:
            return False
        return (view["actor"] == self.plan.actor and view["turn"] == self.plan.turn
                and self.plan.actions[self.position].observation == visible_key(view,moves))

    def choose(self, view, moves, scores):
        if self.done:
            return None
        if self.plan.turn != view["turn"]:
            return self.cancel()
        if view["actor"] != self.plan.actor or len(moves) == 1:
            return None
        if not self.matches(view,moves):
            return self.cancel()
        action = self.plan.actions[self.position]
        self.position += 1
        return action.index


def distinct(point, probs, *, skip=None):
    """Explore different action types, then other legal objects or amounts."""
    from .continuations import _signature
    from .selection import ordered
    order = ordered(point, probs)
    if skip is not None:
        order = [skip] + [i for i in order if i != skip]
    seen, kinds = set(), set()
    first, rest = [], []
    for i in order:
        m = point.moves[i]
        key = _signature(point.view,m)
        if key in seen:
            continue
        seen.add(key)
        queue = first if m["kind"] not in kinds else rest
        kinds.add(m["kind"])
        if i != skip:
            queue.append(i)
    return first + rest


@dataclass(frozen=True)
class Budget:
    width: int
    extra: int  # Work equivalent of this many full short rollouts per deal.
    capacity: int  # Available groups of engine tables, including the roots.
    reason: str


def allocate(point, prior, *, live, width, capacity):
    """Allocate computation only. No hand-crafted reward or play is inserted."""
    v = point.view
    n = len(point.moves)
    kinds = {m["kind"] for m in point.moves}
    contested = v.get("battle") is not None or v.get("pending")
    urgent = min(v["me"].get("life",5), v["other"].get("life",5)) <= 1
    uncertain = max(prior) < .7
    broad = n >= 6 or len(kinds) >= 3
    reason = ("urgent" if urgent else "sequence" if contested else "wide" if broad
              else "uncertain" if uncertain else "simple")
    complex_case = broad or urgent or bool(contested) or uncertain
    roots = min(n, width + int(broad), capacity)
    extra = (5 if complex_case else 2) if live else (2 if complex_case else 1)
    if live and urgent and broad:
        extra += 2
    return Budget(roots, min(extra, max(0,capacity-roots)), capacity, reason)


@dataclass
class Node:
    root: int
    lines: list
    plan: tuple = ()
    prefix: tuple = ()
    parent: int | None = None
    sealed: bool = False
    visited: set = field(default_factory=set)


class Tree:
    """Grow siblings in lockstep before executing the parent's next action."""
    def __init__(self, point, budget, *, steps):
        self.seat, self.turn = point.view["actor"], point.view["turn"]
        self.budget = budget
        self.steps = steps
        self.max_steps = 0
        self.budget_stops = 0
        self.deferred = {}
        self.replayed = 0
        self.tables_full = False
        self.discarded_steps = 0
        self.discarded = 0
        self.nodes = []
        self.expanded = 0
        self.diverged = 0
        self.shared_steps = 0
        self.max_depth = 1
        self._owner = {}
        self._created = None

    def _register(self, node):
        index = len(self.nodes)
        self.nodes.append(node)
        self.tables_full = len(self.nodes) >= self.budget.capacity
        for line in node.lines:
            self._owner[line.name] = index

    def start(self, choices, rows, created):
        self._created = created
        # Preserve the previous worst-case number of simulated actions.
        # Recycle unused steps, never a fixed number of decision levels.
        self.max_steps = (len(choices)+self.budget.extra)*self.steps*len(rows[0])
        for move,row in zip(choices,rows,strict=True):
            self._register(Node(move,row))

    @property
    def available(self):
        return not self.tables_full

    def _work(self, *, reserve=False):
        # A live line reserves the cost of finishing its short rollout.
        # Completed lines pay only actual steps. Prefixes before fork are
        # shared and must never be charged again for a descendant.
        return self.discarded_steps + sum(self.steps if reserve and line.result is None else line.steps
                   for node in self.nodes for line in node.lines) - self.shared_steps

    def revisit(self):
        # Original rollouts often finish after the last shared decision.
        # Use the released work for one batch of deeper opportunities.
        # Each replay starts at the root, so reserve the full cost again.
        cost = len(self.nodes[0].lines)*self.steps
        room = min(self.budget.capacity, (self.max_steps-self._work())//cost)
        depths = sorted((d for d in self.deferred if d>self.max_depth),reverse=True)
        return [self.deferred[d] for d in depths[:room]]

    def replay(self, parent, plan, row):
        self.replayed += 1
        if not all(x.cursor and x.cursor.done and x.cursor.valid for x in row):
            self.discarded_steps += sum(x.steps for x in row)
            self.discarded += 1
            return False
        self.nodes.append(Node(self.nodes[parent].root,row,plan.actions,parent=parent))
        self.expanded += 1
        self.max_depth = max(self.max_depth,1+len(plan.actions))
        return True

    def plan(self, index):
        actions = self.nodes[index].plan
        return Plan(self.seat, self.turn, actions) if actions else None

    def expand(self, client, decisions):
        if not self.available or not decisions:
            return []
        groups = {}
        for line, point, probs, chosen in decisions:
            j = self._owner[line.name]
            node = self.nodes[j]
            if node.sealed:
                continue
            v = point.view
            if v["turn"] != self.turn:
                node.sealed = True
            elif v["actor"] == self.seat:
                groups.setdefault(j, []).append((line,point,probs,chosen))

        options = []
        for j,group in groups.items():
            node = self.nodes[j]
            if node.sealed:
                continue
            # Partial reachability is itself information about the sampled deal.
            # Do not select a route by discarding the worlds where it failed.
            if len(group) != len(node.lines):
                node.sealed = True
                self.diverged += 1
                continue
            order = {line.name:k for k,line in enumerate(node.lines)}
            group.sort(key=lambda record: order[record[0].name])
            _,p,probs,chosen = group[0]
            key = visible_key(p.view,p.moves)
            if any(i != chosen or visible_key(q.view,q.moves) != key
                   for _,q,_,i in group[1:]):
                node.sealed = True
                self.diverged += 1
                continue
            if key in node.visited:
                node.sealed = True
                continue
            node.visited.add(key)
            head = node.prefix
            node.prefix += (Decision(key,chosen,p.moves[chosen]["kind"]),)
            # One candidate from each parent first. Branch inside unresolved
            # effects and combat as well as across independent main actions.
            alts = distinct(p,probs,skip=chosen)
            for rank,alt in enumerate(alts[:2]):
                priority = (rank, not bool(p.view.get("pending") or p.view.get("battle")),
                            j != 0, -len(head), -float(probs[alt]), j)
                plan = head+(Decision(key,alt,p.moves[alt]["kind"]),)
                options.append((priority,j,group,alt,plan))
        if not options:
            return []
        # Keep the old scheduling width per batch, but reconsider available
        # work at each later choice. A rejected fork need not end a line.
        room = self.budget.capacity-len(self.nodes)
        cap = min(room, (self.budget.extra+1)//2)
        remaining = self.max_steps-self._work(reserve=True)
        selected = []
        for option in sorted(options,key=lambda x:x[0]):
            if len(selected) == cap:
                break
            cost = sum(self.steps-line.steps for line,*_ in option[2])
            if cost <= remaining:
                selected.append(option)
                remaining -= cost
        if not selected:
            self.budget_stops += 1
            # Preserve observations, never a handle, hidden deal or score
            # from after the decision. Use the same choice in every deal.
            for _,j,_,_,plan in sorted(options,key=lambda x:x[0]):
                self.deferred.setdefault(1+len(plan),(j,Plan(self.seat,self.turn,plan)))
            return []
        prefix = "branch_"+uuid4().hex
        forks, children, todo = [], [], []
        for _,j,group,move,plan in selected:
            node = self.nodes[j]
            lines = []
            for original,p,_,chosen in group:
                # Fork strictly below sampledFork. Parent and sibling keep
                # separate loop guards and response summaries.
                child = copy(original)
                child.name = f"{prefix}_{len(forks)}"
                child.reply = set(original.reply)
                child.selector = original.selector.sibling(chosen,move)
                forks.append(dict(op="fork",game=original.name,to=child.name))
                lines.append(child)
                todo.append((child,p,move))
            children.append(Node(node.root,lines,plan,plan,j,visited=set(node.visited)))
        try:
            client.batch(forks)
        except BatchError as exc:
            self._created.extend(f["to"] for k,f in enumerate(forks) if k not in exc.failures)
            raise
        self._created.extend(f["to"] for f in forks)
        for node in children:
            self._register(node)
            self.shared_steps += sum(line.steps for line in node.lines)
            self.expanded += 1
            self.max_depth = max(self.max_depth, 1+len(node.plan))
        return todo

    def report(self, selected):
        return dict(branches=self.expanded, depth=self.max_depth, selected=selected,
                    sharedSteps=self.shared_steps,
                    reason=self.budget.reason, capacity=self.budget.capacity,
                    maxSteps=self.max_steps, spentSteps=self._work(),
                    budgetStops=self.budget_stops, tablesFull=self.tables_full,
                    replayed=self.replayed, discarded=self.discarded,
                    diverged=self.diverged, changed=selected != 0,
                    parents=[node.parent for node in self.nodes],
                    paths=[[act.kind for act in node.plan] for node in self.nodes])
