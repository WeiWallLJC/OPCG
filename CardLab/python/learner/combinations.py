"""Test an enabling effect and a later action against the incumbent line.

Only visible text proposes a route. Both the payment and the actual removal
are checked in the engine. A fresh cursor binds to live UIDs, never a sampled
hand, a branch's action index, or the opponent's private observation.
"""
from __future__ import annotations

from copy import deepcopy
from dataclasses import dataclass
import numpy as np

from .ability_paths import fee, steps, targets
from .selection import action_signature, preferred
from .turnpaths import Cursor, Route, compare, pair_bounds


def _steps(card,when):
    for action in card.get("abilities",()):
        if action.get("when")==when:
            yield from (action.get("plan") or {}).get("steps",())


def _removes(path):
    return any(s.get("op") in ("sendBottom","bounce","knockOut","trashEnemy")
               and s.get("aim") in ("enemyUnit","enemyField") for s in path)


def _protected(unit,catalog):
    if unit.get("silenced"):
        return False
    effects = catalog.get(unit["id"],{}).get("modifiers") or {}
    return any(effects.get(key) for key in (
        "rivalRemovalImmune","removalImmuneWhenDonRested","removalImmuneAtEitherDon",
        "vulnerableEffectAttribute","ignoreFirstRivalKO","immuneKOByCharacterBase"))


@dataclass(frozen=True)
class Combination:
    move: int
    actor: int
    turn: int
    attacker: int
    target: int
    target_card: str
    opening: tuple
    route: Route
    removal: str

    def cursor(self):
        return Sequence(self)


def proposals(point,catalog,incumbent=None):
    v = point.view
    if v.get("phase")!="main":
        return
    other,me = v["other"],v["me"]
    protected = [u for u in other.get("board",()) if _protected(u,catalog)]
    if not protected:
        return
    units = {u["uid"]:u for u in (me["leader"],*me["board"],me.get("stage")) if u}
    attacks = []
    for i,move in enumerate(point.moves):
        if move["kind"]!="attack":
            continue
        attacker = units.get(move["source"])
        if (attacker and not attacker.get("silenced") and
                any(s.get("op")=="silence" and s.get("aim") in ("enemyUnit","enemyField")
                    for s in _steps(catalog.get(attacker["id"],{}),"attack"))):
            attacks.append((i,move))
    if not attacks:
        return
    # Use a productive attack when possible. Its target can differ from the
    # target of the triggered effect. Still allow attacks on rested units.
    attacks.sort(key=lambda x:x[1]["target"]!=other["leader"]["uid"])
    protected.sort(key=lambda u:-u["power"])
    seen = set()
    for j,m in enumerate(point.moves):
        if m["kind"] not in ("play","replace","activate") or fee(v,m,catalog)>me["activeDon"]:
            continue
        played = me["hand"][m["hand"]] if m.get("hand",-1)>=0 else None
        source = m["source"] if m["kind"]=="activate" else -1
        origin = units.get(source,{}).get("id") if source!=-1 else played
        options = [(cid,cid) for cid in targets(v,m,catalog)
                   if _removes(_steps(catalog[cid],"played"))]
        if origin and _removes(steps(v,m,catalog)):
            options.append((None,origin))
        for card,removal in options:
            payment = (incumbent.payment if incumbent and incumbent.move==j
                       and incumbent.card==card else None)
            route = Route(j,source,card,played if source==-1 else None,payment=payment)
            for i,attack in attacks:
                for u in protected:
                    # A printed unconditional maximum cost already rules
                    # out this choice. Recheck all remaining filters in play.
                    path = (_steps(catalog[card],"played") if card else steps(v,m,catalog))
                    paths = [s for s in path if _removes([s])]
                    if paths and all((s.get("where") or {}).get("maxCost",100)<u["cost"] for s in paths):
                        continue
                    # Do not spend a second branch on another copy of the
                    # same card or on a target with the same live attributes.
                    key = (i,m["kind"],source,played,card,u["id"],u["power"],
                           u.get("rested"),u.get("attached"),u.get("cost"))
                    if key in seen:
                        continue
                    seen.add(key)
                    yield Combination(i,v["actor"],v["turn"],attack["source"],u["uid"],u["id"],
                                      action_signature(v,m),route,removal)


class Sequence:
    """Bind the same protected enemy through attack, response and deployment."""
    observe_board = True
    def __init__(self,combo):
        self.combo = combo
        self.done = False
        self.valid = True
        self.phase = "silence"
        self.deploy = None
        self.removed = False

    def matches(self,v,moves):
        return bool(moves and self.valid and not self.done and v["actor"]==self.combo.actor
                    and v["turn"]==self.combo.turn
                    and v["phase"]==("main" if self.phase=="open" else "effect"))

    def observe(self,v):
        if self.done and self.valid and not self.removed and v["actor"]!=-1:
            side = v["other"] if v["actor"]==self.combo.actor else v["me"]
            self.removed = all(u["uid"]!=self.combo.target for u in side["board"])
            if not self.removed:
                self.cancel()

    def cancel(self):
        self.done,self.valid = True,False

    def choose(self,v,moves,scores):
        if self.done:
            return None
        c = self.combo
        if v["turn"]!=c.turn or not moves:
            return self.cancel()
        if v["actor"]!=c.actor:
            # Neither read nor choose a move from the defender's hand.
            return None
        if v.get("seat",c.actor)!=c.actor:
            return self.cancel()
        unit = next((u for u in v["other"]["board"]
                     if u["uid"]==c.target and u["id"]==c.target_card),None)
        if not unit:
            return self.cancel()
        if self.phase=="open":
            if v["phase"]!="main" or not unit.get("silenced"):
                return self.cancel()
            for i,m in enumerate(moves):
                if action_signature(v,m)==c.opening:
                    self.previous = {x["uid"] for x in v["me"]["board"]}
                    if c.route.card:
                        self.deploy = Cursor(c.route,v)
                        self.phase = "payment"
                    else:
                        self.phase = "remove"
                    return i
            return self.cancel()
        if v["phase"]!="effect":
            return self.cancel()
        if self.phase=="payment":
            action = self.deploy.choose(v,moves,scores)
            if not self.deploy.valid:
                return self.cancel()
            if self.deploy.done:
                self.phase = "remove"
            return action
        for i,move in enumerate(moves):
            if move["kind"]!="select" or move.get("target")!=c.target:
                continue
            src = move.get("source")
            if self.phase=="silence" and src==c.attacker:
                self.phase = "open"
                return i
            if self.phase=="remove" and unit.get("silenced"):
                if not any(p["seat"]==c.actor and p["source"]==src and p["id"]==c.removal
                           for p in v.get("pending",())):
                    continue
                if (c.route.card or c.route.played) and src in self.previous:
                    continue
                if not c.route.card and not c.route.played and src!=c.route.source:
                    continue
                self.done = True
                return i
        return self.cancel()


class Baseline:
    def __init__(self,cursor):
        self.original = cursor

    def cursor(self):
        return Watch(self.original)


class Watch:
    """Record the same public turn boundary even without a pending plan."""
    observe_board = True

    def __init__(self,original):
        self.original = deepcopy(original)

    @property
    def done(self):
        return self.original is None or self.original.done

    @property
    def valid(self):
        return self.original is None or self.original.valid

    def choose(self,v,moves,scores):
        return self.original.choose(v,moves,scores)

    def cancel(self):
        if self.original is not None:
            self.original.cancel()


def boundary(v,seat):
    """Public resources alone. No hand contents from the next player."""
    mine,other = (v["me"],v["other"]) if v["actor"]==seat else (v["other"],v["me"])
    def board(s):
        return (s["life"],s["handCount"],s["activeDon"],
                tuple((u["uid"],u["power"],u["rested"]) for u in s["board"]))
    return board(mine),board(other)


def _durable(line,original):
    """Tie-break only a lost deal. Compare the first opposing turn.

    Both plans must keep at least the same resources and ready defenders
    on our side. The new line must leave fewer or weaker enemy attackers.
    A gain here cannot count as a win or authorize a training label.
    """
    if not line.boundary or not original.boundary:
        return False
    (life,hand,don,units),(enemy,_,_,rivals) = line.boundary
    (l,h,d,old),(before,_,_,prior) = original.boundary
    if (life<l or hand<h or don<d or enemy>before or len(rivals)>len(prior)
            or len(units)<len(old)):
        return False
    present = {uid:(power,rested) for uid,power,rested in units}
    for uid,power,rested in old:
        if uid not in present or present[uid][0]<power or present[uid][1]>rested:
            return False
    def ready(board):
        return sorted((power for _,power,rested in board if not rested),reverse=True)
    now,was = ready(rivals),ready(prior)
    return (len(now)<=len(was) and all(x<=y for x,y in zip(now,was))
            and sum(now)<sum(was))


def _basis(base,row):
    if any(not x.cursor.valid or not x.cursor.done for x in [*base,*row]):
        return None
    if compare([base,row]):
        return "wins"
    if all(x.lost and y.lost and x.cursor.removed and _durable(x,y)
           for x,y in zip(row,base,strict=True)):
        return "board"
    return None


def challenge(planner,point,advice,rival,catalog,predict):
    """Compare the installed plan, including its payment, with a reordered line."""
    from .foresight import _independent, _seeds
    if point.view.get("phase")!="main" or advice.report.get("status")!="compared":
        return
    current = planner._cursor
    route = current.route if isinstance(current,Cursor) else None
    base = preferred(advice.scores,point.position)
    n = planner.horizon.worlds*2
    room = planner.free_tables//n-1
    if room<1:
        return
    options = list(proposals(point,catalog,route))
    if not options:
        return
    # Test transformations of the current play first. Use different
    # protected targets before trying different non-leader attack targets.
    leader = point.view["other"]["leader"]["uid"]
    options.sort(key=lambda c:(c.route.move!=base,point.moves[c.move]["target"]!=leader))
    options = options[:room]
    control = Baseline(current)
    def trial(candidates,seeds):
        return planner._simulate(point,[base,*[c.move for c in candidates]],seeds,
                                 rival,catalog,predict,plans=[control,*candidates],deep=True)
    used = _seeds(point,n)
    screen = _independent(point,used,n,tag=b"combo-screen")
    rows = trial(options,screen)
    if not rows:
        return
    log = advice.report["combination"] = dict(worlds=n,checked=len(options),selected=False)
    def count(batch):
        advice.report["branches"] += sum(map(len,batch))
        advice.report["steps"] += sum(x.steps for row in batch for x in row)
    count(rows)
    ranks = []
    for j,row in enumerate(rows[1:]):
        reason = _basis(rows[0],row)
        if reason:
            gain,loss,risk = pair_bounds(row,rows[0])
            ranks.append((reason=="wins",gain-loss-risk,-j))
    if not ranks:
        return
    wins,_,index = max(ranks)
    option = options[-index]
    fresh = _independent(point,[*used,*screen],n,tag=b"combo-recheck")
    repeat = trial([option],fresh)
    if not repeat:
        return
    count(repeat)
    reason = _basis(*repeat)
    log.update(target=option.target,first=option.move,confirmation=reason,
               wins=[sum(x.won for x in row) for row in repeat],
               removed=sum(x.cursor.removed for x in repeat[1]))
    if reason!=("wins" if wins else "board"):
        return
    planner.cancel_route()
    planner._cursor = option.cursor()
    advice.scores = np.zeros_like(advice.scores)
    advice.scores[option.move] = 1.
    advice.report["preferred"] = option.move
    advice.challenger = option.move if option.move!=advice.report["original"] else None
    log["selected"] = True
    if "tree" in advice.report:
        advice.report["tree"]["superseded"] = True
