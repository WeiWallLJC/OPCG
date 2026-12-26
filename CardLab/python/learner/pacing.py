"""Ask whether a *second*, optional endgame comparison is worth running.

The policy and the short tree must first agree. We predict how often the
additional comparison would change the decision, never the chance of winning.
Only completed training games can affect a later batch's allocation.
"""
from __future__ import annotations

from collections import Counter, defaultdict, deque
from dataclasses import dataclass, replace
from hashlib import blake2b
import json
import math

from .adaptive import WINDOW


VERSION = 1
# Conservative pilot. With n consecutive clean games, the one-sided 95%
# zero-event bound is 1 - .05**(1/n). Require it below 10% before any saving.
# This is a scheduling heuristic, not a statistical claim about the changing net.
MISS_LIMIT = .10
TAIL = .05
PILOT_LIMIT = .5  # Keep at least as many full checks as shortcuts in expectation.


def _build(leader, counts):
    data = json.dumps([leader, sorted(counts.items())], separators=(",", ":"))
    return blake2b(data.encode(), digest_size=16).hexdigest()


def _context(point, prior, first, rows, reason):
    """Return a coarse situation plus own exact build and public rival leader."""
    v, moves = point.view, point.moves
    me, other = v["me"], v["other"]
    if (v.get("seat") != v.get("actor") or v.get("audience") in ("public","judge")
            or not me.get("startingDeck") or min(me["life"],other["life"]) <= 1
            or v.get("pending") or v.get("extraTurns") or point.policy_indices is not None
            or any(f.get("terminalOutcome") or f.get("forcedOutcome")
                   for f in (v.get("choiceFacts") or {}).values())
            or any(x.won or x.lost for row in rows for x in row)):
        return None
    from .continuations import CONFIDENT
    if not CONFIDENT <= prior[first] <= 1.:
        return None
    kind = moves[first]["kind"]
    kinds = {m["kind"] for m in moves}
    if v["phase"] == "main":
        # Keep multi-attacker orders, broad menus and multi-target effects.
        if (v.get("battle") or len({m["source"] for m in moves if m["kind"] == "attack"}) > 1
                or any(m.get("targets") for m in moves)
                or not kinds <= {"play","activate","attack","attach","end"}):
            return None
        if reason != "simple":
            return None
        group = "main:" + kind + ":" + ",".join(sorted(kinds))
    elif v["phase"] == "counter":
        # Only uncomplicated, non-lethal leader battles. Keep events, pressure
        # from further attackers and any possible multi-card payment in full.
        battle = v.get("battle")
        facts = getattr(point.position, "facts", None)
        # When the first choice spends a character, the longer check also
        # tests keeping that exact card for a future turn. Never omit it.
        if (kind != "resolve" or not battle or me["life"] <= 2 or battle["target"] != me["leader"]["uid"]
                or kinds != {"counter","resolve"} or getattr(facts,"category",None) != "counter"
                or (facts.resources[:,0] < -1).any() or me.get("knownLife")):
            return None
        fighters = [other["leader"], *other["board"]]
        attacker = next((u for u in fighters if u["uid"] == battle["attacker"]),None)
        if (not attacker or attacker.get("combatDouble")
                or {"doubleAttack","banish"}.intersection((attacker.get("keywords") or "").split(", "))
                or any(not u.get("rested") for u in fighters if u is not attacker)):
            return None
        hit = battle["attackPower"] >= battle["defensePower"]
        group = "counter:" + kind + (":safe" if not hit else ":guard" if facts.groups.any() else ":hit")
    else:
        return None
    return group, _build(me["leader"]["id"],me["startingDeck"]), other["leader"]["id"]


@dataclass(frozen=True)
class Profile:
    """Read-only for a whole batch. No policy RNG or true deal seed is read."""
    generation: int
    chance: dict

    def decide(self, point, prior, first, rows, reason):
        key = _context(point, prior, first, rows, reason)
        if key is None:
            return None
        chance = self.chance.get(key, 0.)
        mode = "collect"
        if chance:
            data = self.generation.to_bytes(8,"little") + point.information_key()[1]
            draw = blake2b(data, digest_size=8, person=b"plan-audit-v1").digest()
            mode = "skip" if int.from_bytes(draw,"little") / 2**64 < chance else "audit"
        return key, mode


def outcome(late, advice):
    """No vote for missing, inconclusive or truncated comparisons."""
    if (advice.challenger is not None
            or advice.report.get("extended",{}).get("selected")
            or advice.report.get("tree",{}).get("changed")):
        return "miss"
    if not late or late.get("screenedOut"):
        return "unknown"
    if (late["changed"] or (late.get("outlook") or {}).get("followUp")
            or (late.get("outlook") or {}).get("fullPayment")):
        return "miss"
    rows = late["results"]
    if any(not r["executed"] or r["unfinished"] for r in rows):
        return "unknown"
    rivals = rows[1:]
    if not rivals or any(r["gained"] > r["lost"] for r in rivals):
        return "unknown"
    return "agree" if any(r["lost"] > r["gained"] for r in rivals) else "unknown"


class Experience:
    """One vote per game per situation. A disagreement clears older trust."""
    def __init__(self, state=None, *, window=WINDOW):
        self.history = deque(maxlen=window)
        self.games = self.offset = self.due = 0
        self.checks = []
        if state is not None:
            self._restore(state)

    def _restore(self, state):
        if state.get("version") != VERSION:
            raise ValueError("自适应推演记录版本不匹配")
        for name in ("games","offset","due"):
            n = state.get(name)
            if type(n) is not int or not 0 <= n < 2**63:
                raise ValueError("自适应推演计数无效")
            setattr(self,name,n)
        if len(state["history"]) > min(self.history.maxlen,self.games):
            raise ValueError("自适应推演记录超出范围")
        for rows in state["history"]:
            clean = []
            seen = set()
            previous = {}
            for group, build, rival, result in rows:
                if (not all(isinstance(s,str) and s for s in (group,build,rival))
                        or (group, build, rival) in seen
                        or previous.get(group, result == "miss") != (result == "miss")
                        or result not in ("agree","miss","unknown")):
                    raise ValueError("自适应推演记录无效")
                seen.add((group, build, rival))
                previous[group] = result == "miss"
                clean.append((group,build,rival,result))
            self.history.append(clean)
        self.checks = list(state["checks"])

    def state_dict(self):
        return dict(version=VERSION,games=self.games,history=list(self.history),
                    offset=self.offset,due=self.due,checks=list(self.checks))

    def observe(self, games):
        for game in games:
            self.games += 1
            evidence = defaultdict(dict)
            worse = {(i, a if gap < 0 else b) for i,a,b,gap in game.preferences if gap}
            for i, first, key, mode, verdict in game.pace_events:
                if mode == "skip":
                    self.due += 1
                if (i,first) in worse:
                    verdict = "miss"
                    game.counts["pace_review_veto"] += 1
                if verdict == "unknown" and mode=="skip":
                    continue
                group = evidence[key[0]]
                if verdict == "miss" or group.get(key,"unknown") == "unknown":
                    group[key] = verdict
            rows = []
            for votes in evidence.values():
                # A single disagreement outweighs all agreements in this game.
                miss = "miss" in votes.values()
                rows.extend((*k,r) for k,r in votes.items() if not miss or r=="miss")
            self.history.append(rows)

    def profile(self):
        totals = Counter()
        own = defaultdict(Counter)
        rivals = defaultdict(Counter)
        seen = defaultdict(set)
        for rows in self.history:
            builds, leaders = set(),set()
            for group, build, rival, verdict in rows:
                if verdict == "miss":
                    totals[group] = 0
                    own[group].clear()
                    rivals[group].clear()
                    seen[group].clear()
                else:
                    seen[group].add((build, rival))
                if verdict == "agree":
                    builds.add((group,build))
                    leaders.add((group,rival))
            totals.update({g for g,_ in builds})
            for group,build in builds:
                own[group][build] += 1
            for group,rival in leaders:
                rivals[group][rival] += 1
        chance = {}
        for group,n in totals.items():
            if not n:
                continue
            upper = -math.expm1(math.log(TAIL)/n)
            if upper >= MISS_LIMIT:
                continue
            for build,rival in seen[group]:
                # Require prior exposure to this pairing AND repeated support
                # for both the build and the opposing leader in this situation.
                if own[group][build] > 1 and rivals[group][rival] > 1:
                    chance[group,build,rival] = min(PILOT_LIMIT,1-upper/MISS_LIMIT)
        return Profile(self.games,chance)

    def check(self, execute, setups, weights, seed, budget, total, counts, *, final=False):
        """Use additional paired training shuffles only after actual savings."""
        if not self.due:
            return None
        profile = self.profile()
        matchups = set((build,rival) for _,build,rival in profile.chance)
        def familiar(decks):
            return any((_build(d["leader"],Counter(d["cards"])),decks[1-i]["leader"]) in matchups
                       for i,d in enumerate(decks))
        indices = [i for i,s in enumerate(setups) if familiar(s["decks"])]
        choices = [setups[i] for i in indices]
        if not choices:
            self.due = 0
            return None
        # Pool small savings across checkpoints. Estimate the cost of a
        # skipped comparison from observed full checks. Reserve at most half
        # of that estimate for diagnostics, except for one final safety pair.
        full = counts["pace_eligible"] - counts["pace_skipped"]
        per_check = counts["pace_full_steps"] / max(1, full)
        per_pair = 2 * counts["plan_steps"] / max(1, counts["plan_games"])
        if self.checks:
            observed = sum(x["steps"] for x in self.checks) / sum(x["pairs"] for x in self.checks)
            per_pair = max(per_pair, observed)
        earned = int(self.due * per_check / (2 * per_pair)) if per_pair else 0
        pairs = min(8, max(int(final), earned))
        if not pairs:
            return None
        from .plan_duel import compare
        trial = replace(budget, matched=False, rate=0., greedy=True, pacing=profile)
        result = compare(execute,choices,weights,seed,self.offset,pairs,trial)
        for row in result["matchups"]:
            row["pair"] = indices[row["pair"]]
        self.offset += pairs
        self.due = 0
        # A loss in the affected pairs is a precautionary stop, not proof
        # that a particular action was wrong. Rebuild evidence from scratch.
        reset = result["active_swept"] > result["active_sweep"]
        if reset:
            self.history.clear()
        result.update(at=total,reset=reset)
        self.checks.append(result)
        return result

    def summary(self):
        return dict(eligible=len(self.profile().chance), games=self.games,
                    window=len(self.history),due=self.due,checks=list(self.checks))
