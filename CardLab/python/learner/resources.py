"""Actor-visible economy at main-phase boundaries, fitted against match results.

Only simulator outcomes set the prices. Two disjoint sets of whole games
independently fit the same features. Their estimates are never game results.
"""
from __future__ import annotations

import numpy as np
import torch
from torch import nn

from .deck_odds import deck_odds


def _compatible(card, where):
    # A printed synergy, not a legality test. The simulation handles restrictions.
    from .ability_paths import _matches
    return card.get("kind")=="character" and _matches(card,where,card["cost"])


def _deploy(card, timing):
    for ability in card.get("abilities", ()):
        if ability.get("when") != timing:
            continue
        cost, discard = ability.get("donCost",0), 0
        for step in ability.get("plan",{}).get("steps",()):
            cost += step.get("pay",0)
            if step["op"] == "discardCost":
                discard += step.get("count",1)
            if step["op"] == "deploy":
                yield cost, discard, step.get("where",{})


def _links(view, catalog, hand, budget):
    """Count distinct physical hand slots. Never spend a target as its own cost."""
    me = view["me"]
    source = catalog.get(me["leader"]["id"],{})
    modes = list(_deploy(source,"main"))
    pairs = set()
    paths = [list(_deploy(c,"played")) for c in hand]
    for i, deployment in enumerate(paths):
        for cost, discard, where in deployment:
            for j, other in enumerate(hand):
                if i != j and len(hand) >= discard+2 and _compatible(other,where):
                    pairs.add((i,j))
    slots, usable = set(), set()
    for cost, discard, where in modes:
        for i, card in enumerate(hand):
            if _compatible(card,where):
                slots.add(i)
                if budget >= cost and len(hand) >= discard+1:
                    usable.add(i)
    combos = {(i,j) for i,j in pairs if i in usable and any(
        len(hand) >= 2+drop+fee and budget >= need+pay and _compatible(hand[i],root)
        and _compatible(hand[j],where)
        for need,drop,root in modes for pay,fee,where in paths[i])}
    odds = deck_odds(view) if modes or pairs or any(paths) else {}
    def fills(cid):
        c = catalog.get(cid,{})
        return (any(_compatible(c,q) for _,_,q in modes) or
                any(_compatible(c,q) for moves in paths for _,_,q in moves))
    return (len(slots),len(usable),sum(hand[i].get("power",0) for i in usable)/1000,
            len(pairs),len(combos),sum(row.draw for cid,row in odds.items() if fills(cid)))


def _board(side):
    units = side["board"]
    ready = [x for x in units if not x["rested"]]
    blockers = [x for x in ready if "blocker" in str(x.get("keywords","")).lower()
                and not x.get("noBlock") and not x.get("silenced") and not side.get("blockersLocked")]
    return (side["life"], int(side["life"]==0), side["handCount"], side["deckCount"],
            side["totalDon"], side["activeDon"], len(units), len(ready), len(blockers),
            sum(x["power"] for x in blockers)/1000, sum(x["power"] for x in units)/1000,
            sum(x["cost"] for x in units), side["leader"]["power"]/1000,
            int("doubleattack" in str(side["leader"].get("keywords","")).lower()))


SIDE = ("life","empty","hand","deck","don","available","units","ready","blockers",
        "blocking_power","power","cost","leader_power","double")
FIELDS = ("turn","passing","extra") + tuple(s+k for s in ("own_","rival_") for k in SIDE) + (
    "counter","counter_cards","counter_events","playable","next_playable","attackers",
    "threats","leader_targets","funded_targets","target_power","pairs","chains",
    "draw_target","counter_under_pressure","guards_under_pressure","attacks_per_life")


def vector(view, catalog, *, passing=False):
    """Called only at a main window for the player who owns that turn."""
    if (view.get("phase")!="main" or view.get("actor")!=view.get("turnOwner")
            or view.get("actor")!=view.get("seat") or view.get("seat") not in (0,1)
            or view.get("audience")=="judge"):
        raise ValueError("跨回合估值需要行动方自己的主阶段视角")
    me, rival = view["me"], view["other"]
    hand = [catalog.get(k,{}) for k in me["hand"]]
    counters = me["handCounters"]
    costs = me["handCosts"]
    # Nominal next refresh. Actual turn changes and DON adjustments are simulated by the engine.
    future = min(10,me["totalDon"]+2)
    attack = sum(not u.get("noAttack") and u["power"] >= rival["leader"]["power"]
                 for u in [me["leader"],*me["board"]])
    threats = sum(not u.get("noAttack") and u["power"] >= me["leader"]["power"]
                  for u in [rival["leader"],*rival["board"]])
    own = _board(me)
    pressure = threats/(1+me["life"])
    result = (view["turn"], int(passing), view.get("extraTurns",0), *own, *_board(rival),
              sum(counters)/1000, sum(x>0 for x in counters),
              sum(any(a.get("when")=="counter" for a in c.get("abilities",())) for c in hand),
              sum(0<=x<=me["activeDon"] for x in costs), sum(0<=x<=future for x in costs),
              attack,threats,*_links(view,catalog,hand,future if passing else me["activeDon"]),
              pressure*sum(counters)/1000, pressure*own[SIDE.index("blockers")],
              attack/(1+rival["life"]))
    return np.asarray(result,dtype=np.float64)


class ResourceValue(nn.Module):
    """Online ridge regressions. Sufficient statistics persist with the policy.

    One unit of weight per game regardless of the number of actions or turns.
    Each fold is tested on the other fold against a constant predictor.
    The activation test and variance use no exam or human match data.
    """
    def __init__(self):
        super().__init__()
        size = len(FIELDS)+1
        self.register_buffer("gram",torch.zeros((2,size,size),dtype=torch.float64))
        self.register_buffer("target",torch.zeros((2,size),dtype=torch.float64))
        self.register_buffer("coef",torch.zeros((2,size),dtype=torch.float64))
        self.register_buffer("skill",torch.zeros(2,dtype=torch.float64))
        self.register_buffer("games",torch.zeros(2,dtype=torch.long))

    @property
    def ready(self):
        return bool((self.skill>0).all())

    @torch.no_grad()
    def learn(self, games):
        before = int(self.games.sum())
        for g in games:
            rows = getattr(g,"milestones",())
            if not rows:
                continue
            winner = g.final.get("winner")
            if winner not in (0,1):
                raise ValueError("未结束的对局不能用于学习资源价值")
            fold = int(np.random.default_rng([g.seed,0xF016]).integers(2))
            x = np.stack([features for _,features in rows])
            y = np.array([1. if seat==winner else -1. for seat,_ in rows])
            if x.shape!=(len(rows),len(FIELDS)) or not np.isfinite(x).all():
                raise ValueError("资源样本无效")
            design = np.column_stack((np.ones(len(rows)),x))
            self.gram[fold].add_(torch.from_numpy(design.T @ design / len(rows)).to(self.gram.device))
            self.target[fold].add_(torch.from_numpy(design.T @ y / len(rows)).to(self.target.device))
            self.games[fold] += 1
        if int(self.games.sum())==before:
            return
        self.skill.zero_()
        for i in (0,1):
            fit, test = self.gram[i], self.gram[1-i]
            n = int(self.games[i])
            if n<2 or self.games[1-i]<2:
                continue
            # Standardize using only the fitting fold. Penalize deviations
            # from the mean, never the intercept. Shrink less as data grow.
            regularizer = (fit.diag()-fit[0].square()/n).clamp_min(0)/n
            regularizer[0] = 0
            regularizer[1:].clamp_min_(torch.finfo(fit.dtype).eps**.5)
            weights = torch.linalg.solve(fit+torch.diag(regularizer*n**.5),self.target[i])
            if not torch.isfinite(weights).all():
                raise ValueError("资源估值拟合失败")
            self.coef[i].copy_(weights)
            base = self.target[i,0]/n
            baseline = test[0,0]*(1+base.square())-2*base*self.target[1-i,0]
            loss = test[0,0]+weights @ test @ weights - 2*weights @ self.target[1-i]
            if baseline>0:
                self.skill[i] = 1-loss/baseline

    def estimate(self, row):
        weights = self.coef.detach().cpu().numpy()
        # A hard clamp made very difficult positions indistinguishable.
        # Map signed scores smoothly and assess that same map out of sample.
        return np.tanh(weights[:,0]+weights[:,1:] @ row)

    def summary(self):
        return dict(games=int(self.games.sum()),ready=self.ready,skill=self.skill.tolist())


def reader(predict, seat):
    """Only use the controller's own model (arena workers bind infer with partial)."""
    func = predict[seat] if isinstance(predict,tuple) else predict
    net = getattr(func,"args",())
    return getattr(net[0],"outlook",None) if net else None
