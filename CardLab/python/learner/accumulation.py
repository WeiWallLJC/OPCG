"""Accumulate support from independent self-play comparisons, never from replay."""
from collections import Counter, defaultdict
import math
import struct

from .drills import fingerprint
from .families import classify
from .revision import evidence_step


def _tag(pos,a,b,d):
    good,bad = (a,b) if d>0 else (b,a)
    return (fingerprint(pos).hex(),int(good),int(bad),struct.pack("!f",abs(d)).hex())


def _verified(game):
    for i,a,b,d in game.preferences:
        yield (game.samples[i][0],a,b,d,getattr(game,"proof_sources",{}).get(i),
               getattr(game,"proof_kinds",{}).get(i))
    branches = getattr(game,"branch_comparisons",())
    sources = getattr(game,"branch_sources",())
    kinds = getattr(game,"branch_kinds",())
    aligned = len(branches)==len(sources)==len(kinds)
    for i,((pos,_,_),pair) in enumerate(branches):
        yield pos,*pair,sources[i] if aligned else None,kinds[i] if aligned else None


def _bonus(votes):
    # Never count an item's own support twice. Subtract the strongest
    # agreeing comparison, and charge all contrary evidence at full weight.
    # A divided family cannot reverse an individual comparison.
    sides = {1:[], -1:[]}
    for _,d,_ in votes.values():
        if d:
            sides[1 if d>0 else -1].append(evidence_step(d))
    direction = 1 if len(sides[1])>len(sides[-1]) else -1
    yes,no = sides[direction],sides[-direction]
    if len(yes)<2 or len(yes)<=len(no):
        return 0.
    return direction*max(0.,math.fsum(sorted(yes)[:-1])-math.fsum(no))


class Ledger:
    """One vote per real game, decision family and outcome measure.

    The retained training bank owns positions. This ledger holds only
    fingerprints, seed provenance and signed comparison strengths.
    """
    def __init__(self):
        self.groups = defaultdict(dict)
        self.used = defaultdict(set)
        self.grown = set()

    def _add(self,key,root,draws,d,tag,stats):
        votes = self.groups[key]
        used = self.used[key]
        if root in votes:
            seeds,old,original = votes[root]
            if old*d<0:
                votes[root] = (seeds,0.,original)
                stats["family_conflict"] += 1
            else:
                stats["family_duplicate"] += 1
            return
        if root in used or not used.isdisjoint(draws):
            stats["family_overlap"] += 1
            return
        votes[root] = (draws,d,tag)
        used.add(root)
        used.update(draws)
        stats["family_recorded"] += 1
        stats["family_"+key[0]] += 1
        if any(other*d<0 for _,other,_ in votes.values()):
            stats["family_opposed"] += 1

    def observe(self,games):
        stats = Counter()
        previous = {}
        for game in games:
            for pos,a,b,d,draws,kind in _verified(game):
                root = getattr(game,"seed",None)
                if (kind not in ("win","tempo") or not draws or not 0<abs(d)<=1
                        or type(root) is not int or root<0 or root in draws
                        or any(type(x) is not int or x<0 for x in draws)
                        or len(set(draws))!=len(draws)):
                    stats["family_missing"] += 1
                    continue
                result = classify(pos,a,b)
                if not result:
                    stats["family_unclassified"] += 1
                    continue
                family,sign = result
                key = kind,family
                if key not in previous:
                    previous[key] = _bonus(self.groups[key])
                self._add(key,root,tuple(draws),float(sign*d),_tag(pos,a,b,d),stats)
        self.grown = set()
        for key,old in previous.items():
            new = _bonus(self.groups[key])
            if new and (old*new<=0 or abs(new)>abs(old)):
                self.grown.add(key)
                stats["family_reinforced"] += 1
                stats["family_reinforced_"+key[0]] += 1
        return stats

    def plan(self,bank):
        # Join only to comparisons with recorded provenance. The same
        # family on its own never labels a new or untested decision.
        eligible = {}
        for key,votes in self.groups.items():
            if len(votes)<2 or not (bonus:=_bonus(votes)):
                continue
            if key[0]=="tempo" and any(d*bonus<0 for _,d,_ in
                                       self.groups.get(("win",key[1]),{}).values()):
                continue
            for _,d,tag in votes.values():
                if d*bonus>0:
                    eligible[tag] = (key,abs(bonus))
        limits,refresh = {},set()
        if eligible:
            for (pos,_,_),(a,b,d) in bank:
                match = eligible.get(_tag(pos,a,b,d))
                if match:
                    key,bonus = match
                    address = (id(pos),a,b,d>0)
                    limits[address] = evidence_step(d)+bonus
                    if key in self.grown:
                        refresh.add(address)
        return limits,refresh

    def replicated(self, bank):
        """Only an actual independently retested pair may replace an old prior.

        A family resemblance, a second read from replay, a heuristic reward
        or a contradicted observation cannot confer this permission.
        """
        supported = set()
        for (kind,family),votes in self.groups.items():
            signs = {(d>0)-(d<0) for _,d,_ in votes.values()}
            if len(signs)!=1 or 0 in signs:
                continue
            if kind=="tempo" and any((d>0)-(d<0) not in signs
                                     for _,d,_ in self.groups.get(("win",family),{}).values()):
                continue
            supported.update((family,tag,d>0) for draws,d,tag in votes.values() if len(draws)>1)
        for i,((pos,_,_),(a,b,d)) in enumerate(bank):
            match = classify(pos,a,b)
            if match and (match[0],_tag(pos,a,b,d),match[1]*d>0) in supported:
                yield i

    def dump(self):
        return dict(version=1,records=[(*key,root,*vote) for key,votes in self.groups.items()
                                       for root,vote in votes.items()])

    @classmethod
    def restore(cls,payload):
        ledger = cls()
        if payload is None:
            return ledger
        if not isinstance(payload,dict) or payload.get("version")!=1:
            raise ValueError("未知的独立复验记录版本")
        for kind,family,root,draws,d,tag in payload["records"]:
            key = kind,family
            seeds = (root,*draws)
            if (kind not in ("win","tempo") or not isinstance(family,str)
                    or not draws or len(set(seeds))!=len(seeds)
                    or any(type(x) is not int or x<0 for x in seeds)
                    or not ledger.used[key].isdisjoint(seeds)
                    or not -1<=d<=1 or len(tag)!=4 or len(tag[0])!=64):
                raise ValueError("独立复验记录重复或无效")
            ledger.used[key].update(seeds)
            ledger.groups[key][root] = tuple(draws),d,tuple(tag)
        return ledger
