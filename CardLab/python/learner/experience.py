"""Carry paired training evidence across compatible batches. Never load a failed policy."""
from __future__ import annotations

from pathlib import Path
from collections import Counter, defaultdict
from hashlib import sha256
import json
from itertools import islice
from pickle import UnpicklingError
import re

import numpy as np
import torch

from .continuations import CONFIDENT, FOLLOWUPS
from .drills import fingerprint
from .features import _tag
from .selection import preferred
from .storage import pack, rule_digest, unpack

LIMIT = 1024
_FOLLOWUP_TAGS = {_tag("phase", phase) for phase in FOLLOWUPS}


def _copies(position,index):
    return next((group for group in getattr(position,"copy_groups",()) if index in group),(index,))


def arm_index(position,index):
    """A stable representative for equivalent copies, not all ways to defend."""
    return min(_copies(position,index))


def arm_mass(position,scores,index):
    return sum(float(scores[j]) for j in _copies(position,index))


def choice_index(position,scores):
    """Compare the actual policy decision, including guard/take and duplicate cards."""
    return arm_index(position,preferred(scores,position))


def _predictions(pairs, model, reference=None):
    """Read a bank without changing training weights, optimizer or random stream."""
    from .model import Network, infer
    baseline = None
    if reference is not None:
        with torch.random.fork_rng(devices=[]):
            baseline = Network()
            baseline.load_state_dict(reference)
    iterator = iter(pairs)
    while batch := list(islice(iterator,32)):
        positions = [row[0] for row,_ in batch]
        parent = infer(baseline,positions) if baseline is not None else [(None,None)]*len(batch)
        trained = infer(model,positions)
        for item, (p,_), (q,_) in zip(batch,parent,trained,strict=True):
            yield item, p, q


def _snapshot(counts, pos, scores, better, worse):
    top = choice_index(pos,scores)
    good, bad = arm_mass(pos,scores,better),arm_mass(pos,scores,worse)
    if good == bad:
        counts["pair_tie"] += 1
    else:
        counts["pair_win" if good > bad else "pair_loss"] += 1
    counts["top_win" if top == better else "top_loss" if top == worse else "top_other"] += 1
    return top,(good,bad)


def _transition(counts, old, new, better, worse):
    if old == new:
        return
    counts["changed"] += 1
    if old not in (better, worse):
        key = "from_other" if new in (better, worse) else "other_to_other"
    elif new not in (better, worse):
        key = "to_other"
    else:
        key = "improved" if new == better else "regressed"
    counts[key] += 1


def _challenge(counts, prior, trained, choice, better, worse):
    counts["total"] += 1
    counts["switched" if choice == better else "stayed" if choice == worse else "other"] += 1
    # Conditional share among the two tested moves, invariant to mass shifting
    # to untested options. Both can underflow after training, so report that.
    p,q = sum(prior),sum(trained)
    if not p or not q:
        counts["undefined"] += 1
        return
    shift = trained[0]/q - prior[0]/p
    counts["toward" if shift > 1e-6 else "away" if shift < -1e-6 else "unchanged"] += 1


def alignment_details(pairs, reference, model):
    """In-sample only. Compare the parent, collection-time policy and current net.

    'win' refers to the preferred arm in one paired comparison. Untested
    alternatives have unknown quality. Top picks follow the live grouping
    rules before exploration or the live table's repeated-state handling.
    """
    snapshot = ("pair_win","pair_tie","pair_loss","top_win","top_loss","top_other")
    transition = ("changed","improved","regressed","to_other","from_other","other_to_other")
    challenge = ("total","toward","away","unchanged","undefined","switched","stayed","other")
    result = {k:dict.fromkeys(snapshot,0) for k in ("parent","prior","trained")}
    result.update({k:dict.fromkeys(transition,0) for k in ("from_parent","from_prior")})
    for group in ("prior", "confident", "followup"):
        result[group + "_challenges"] = dict.fromkeys(challenge,0)
    total = gained = lost = 0
    for ((pos,prior,_),(a,b,delta)), p, q in _predictions(pairs,model,reference):
        a,b = arm_index(pos,a),arm_index(pos,b)
        if a == b:
            continue
        total += 1
        better, worse = (a,b) if delta > 0 else (b,a)
        parent_top,base = _snapshot(result["parent"],pos,p,better,worse)
        prior_top,initial = _snapshot(result["prior"],pos,prior,better,worse)
        trained_top,final = _snapshot(result["trained"],pos,q,better,worse)
        _transition(result["from_parent"],parent_top,trained_top,better,worse)
        _transition(result["from_prior"],prior_top,trained_top,better,worse)
        if prior_top == worse:
            _challenge(result["prior_challenges"],initial,final,trained_top,better,worse)
            if initial[1] >= CONFIDENT:
                _challenge(result["confident_challenges"],initial,final,trained_top,better,worse)
            if int(pos[0][0,2]) in _FOLLOWUP_TAGS:
                _challenge(result["followup_challenges"],initial,final,trained_top,better,worse)
        old, new = base[0] > base[1], final[0] > final[1]
        gained += int(new and not old)
        lost += int(old and not new)
    result.update(total=total,before=result["parent"]["pair_win"],
                  after=result["trained"]["pair_win"],gained=gained,lost=lost)
    return result


def alignment(pairs, reference, model):
    """Legacy five-counter report, including ties as not strictly preferred."""
    result = alignment_details(pairs,reference,model)
    return {k:result[k] for k in ("total","before","after","gained","lost")}


def _family(item):
    """Approximate phase and directed move kinds from existing feature tags.

    The vocabulary is hashed. A collision can share a scheduling bucket, never
    a state, a label or a training target. No individual card ID is a key.
    """
    (pos, _, _), (a, b, delta) = item
    better, worse = (a,b) if delta > 0 else (b,a)
    return int(pos[0][0,2]), int(pos[2][worse,0]), int(pos[2][better,0])


def _spread(items, ordered, n, selected=()):
    """Take the highest-ranked remaining item per family before its next."""
    counts = Counter(_family(items[i]) for i in selected)
    ranks = []
    for i in ordered:
        key = _family(items[i])
        ranks.append((counts[key], i))
        counts[key] += 1
    ranks.sort(key=lambda row:row[0])
    return [i for _, i in ranks[:n]]


def _pair_key(item):
    """Keep seat-relative board, ordered moves, prices and deck in the base key.

    Old rows lack rule details and/or copy groups. A richer recheck may
    retire a matching old row, never two different known sets of rules.
    """
    (pos,_,_),(a,b,_) = item
    digest = sha256(fingerprint(pos,rules=False))
    facts = getattr(pos,"facts",None)
    if facts is not None:
        digest.update(facts.category.encode())
        for x in (facts.groups,facts.resources,facts.actions):
            digest.update(x.tobytes())
    rules = getattr(pos,"rules",None)
    copies = getattr(pos,"copy_groups",())
    details = (rule_digest(rules) if rules is not None else None,
               tuple(tuple(group) for group in copies) if copies else (),
               tuple(sorted((arm_index(pos,a),arm_index(pos,b)))))
    return digest.digest(),details


def _covers(new,old):
    rules,copies,pair = new
    old_rules,old_copies,prior = old
    if ((old_rules is not None and rules!=old_rules) or
            (old_copies and copies!=old_copies)):
        return False
    if copies and not old_copies:
        # Old checkpoints kept a slot index, but lost its equivalence class.
        prior = tuple(sorted(next((min(g) for g in copies if i in g),i) for i in prior))
    return pair == prior


def _latest(items):
    index = defaultdict(dict)
    for i,item in enumerate(items):
        key,details = _pair_key(item)
        if details[2][0]==details[2][1]:
            continue
        bucket = index[key]
        if any(_covers(other,details) and not _covers(details,other) for other in bucket):
            continue
        for old in list(bucket):
            if _covers(details,old):
                del bucket[old]
        bucket[details] = i
    return [items[i] for i in sorted(i for bucket in index.values() for i in bucket.values())]


def confirmed_filter(bank):
    """Match only the tested pair in the same position, not a third legal option."""
    index = defaultdict(set)
    for item in bank:
        key,details = _pair_key(item)
        index[key].add(details)
    def covered(item):
        key,details = _pair_key(item)
        return any(_covers(d,details) or _covers(details,d) for d in index.get(key,()))
    return covered


def retire_trials(trials,bank):
    """A verified result supersedes weaker signals in either arm order."""
    if not trials or not bank:
        return 0
    covered = confirmed_filter(bank)
    kept = [item for item in trials if not covered(item)]
    removed = len(trials)-len(kept)
    if removed:
        trials.clear()
        trials.extend(kept)
    return removed


def remember(bank, additions, *, trials=None):
    """Keep the latest three quarters plus a cross-section of older evidence.

    Only call on verified comparison banks. Keep chronology and the existing
    packed representation, so resuming has exactly the same eviction policy.
    """
    items = _latest([*bank,*additions])
    retire_trials(trials,items)
    limit = getattr(bank, "maxlen", None)
    if not limit or limit < 4 or len(items) <= limit:
        bank.clear()
        bank.extend(items)
        return
    quota = limit // 4
    boundary = len(items) - (limit - quota)

    def priority(i):
        (pos, prior, _), (a,b,delta) = items[i]
        worse = arm_index(pos,b if delta > 0 else a)
        return choice_index(pos,prior) == worse, arm_mass(pos,prior,worse) >= CONFIDENT, i

    ordered = sorted(range(boundary), key=priority, reverse=True)
    historical = sorted(_spread(items, ordered, quota))
    bank.clear()
    bank.extend(items[i] for i in historical)
    bank.extend(items[boundary:])


def priority_review(pairs, model, limit=None, *, diverse=False):
    """Rank reliable comparisons where the current top is the tested worse arm.

    The priority is the magnitude of the pairwise loss gradient on the score
    gap: |delta| times the worse arm's conditional share. Reliability must be
    established at collection, since delta alone cannot show how many worlds
    were compared. Never penalize an untested third choice.
    """
    if limit is not None and (type(limit) is not int or limit < 0):
        raise ValueError("复习样本上限应为非负整数")
    if limit == 0:
        return []
    ranked = []
    for item, _, scores in _predictions(pairs,model):
        pos = item[0][0]
        a,b,delta = item[1]
        a,b = arm_index(pos,a),arm_index(pos,b)
        better, worse = (a,b) if delta > 0 else (b,a)
        if a!=b and delta and choice_index(pos,scores) == worse:
            good, bad = arm_mass(pos,scores,better),arm_mass(pos,scores,worse)
            ranked.append((abs(delta)*bad/(good+bad),item))
    ranked.sort(key=lambda record:record[0],reverse=True)
    if diverse and limit is not None and len(ranked) > limit and limit >= 4:
        # Most slots still follow loss. Rotate the rest across underrepresented
        # kinds among conflicts only, using the predictions already made.
        items = [item for _, item in ranked]
        quota = limit // 4
        start = limit - quota
        extra = _spread(items, range(start, len(items)), quota, range(start))
        return items[:start] + [items[i] for i in extra]
    return [item for _,item in ranked[:limit]]


def save_comparisons(pairs):
    return {"rows":pack([row for row,_ in pairs]),"labels":[list(test) for _,test in pairs]}


def restore_comparisons(saved):
    rows = unpack(saved["rows"])
    pairs = []
    for row,(a,b,adv) in zip(rows,saved["labels"],strict=True):
        prior = row[1]
        if (type(a) is not int or type(b) is not int or a==b
                or prior.shape != (len(row[0][2]),) or not np.isfinite(prior).all()
                or np.any(prior < 0) or not np.isclose(prior.sum(),1.)
                or not 0 <= a < len(prior) or not 0 <= b < len(prior)
                or type(adv) not in (int,float) or not 0 < abs(adv) <= 1):
            raise ValueError("存档中的分支结果无效")
        pairs.append((row,(a,b,adv)))
    return pairs


def _compatible(saved, current):
    # The old bank only stored a signed margin. It cannot distinguish a
    # one-world fluke from a preference confirmed on fresh hidden hands.
    if any(saved.get(k)!=current[k] for k in
           ("format","rules","schema","definitions","parent","parent_sha256")):
        return False
    if saved.get("evidence") != current.get("evidence"):
        return False
    if "comparisons" not in saved and "comparisons" not in current:
        return True
    # The frequency of choosing a position does not change the evidence
    # for that position. The number of matched continuations does.
    old, new = saved.get("comparisons"), current.get("comparisons")
    return (isinstance(old,(list,tuple)) and isinstance(new,(list,tuple))
            and len(old)==len(new)==2 and old[1]==new[1])


def previous(folder:Path,identity, *, schedule=False, ledger=False):
    # Only the training split from completed, matching runs is reusable.
    # Exclude arena results, private judge logs, other cards and incompatible rules.
    base = folder.parent
    pattern = re.compile("learn-([0-9]{3,42})")
    index = pattern.fullmatch(folder.name)
    def result(name,rows,saved):
        values = (name,rows)
        if schedule:
            values += (saved.get("practice"),)
        if ledger:
            # Old labels provide no independent source identifiers. Never
            # reconstruct those from stored probabilities or match counts.
            values += (saved.get("ledger"),)
        return values
    empty = result(None,[],{})
    if index is None:
        return empty
    older = [(int(m[1]),d) for d in base.iterdir()
             if (m:=pattern.fullmatch(d.name)) and int(m[1])<int(index[1])]
    for _,d in sorted(older,reverse=True):
        meta, path = d/"complete.json",d/"comparisons.pt"
        try:
            if not all(p.is_file() and p.resolve()==p.absolute() for p in (path,meta)):
                continue
            info = json.loads(meta.read_text(encoding="utf-8"))
            if (info.get("parent")!=identity["parent"] or info.get("promoted") is not False
                    or info.get("games")!=info.get("target")):
                continue
            data = torch.load(path,map_location="cpu",weights_only=True)
            if not _compatible(data["identity"],identity):
                continue
            rows = restore_comparisons(data)
            return result(d.name,rows,data)
        except (OSError,ValueError,RuntimeError,KeyError,IndexError,TypeError,AttributeError,EOFError,UnpicklingError):
            continue
    return empty
