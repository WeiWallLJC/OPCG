"""Actor-visible card definitions, action roles and pre-resolution facts.

No future state, sampled trace, opponent deck list or outcome enters this
representation. Unknown and false must remain distinct throughout training.
"""
from __future__ import annotations

from typing import NamedTuple

import numpy as np

from .effect_tokens import effect_data
from .printed_rules import LABELS, printed_targets

SCHEMA = "cardlab.visible-effects.v1"
FIELDS = ("gate", "matchingBoard", "requiredBoard", "missingBoard", "selfBottom",
          "targets", "deployable", "draw", "discard", "payDon", "lockHandDeploy",
          "optional", "uncertain", "removeLife", "lethal", "returnDon", "deployLocked")
SCALES = (1,5,5,5,1,5,5,5,5,10,1,1,1,5,1,10,1)
FACT_DIM = 2 * len(FIELDS)


class RuleInput(NamedTuple):
    # A zero reference represents a missing role or a card without effects.
    cards: tuple
    state: np.ndarray
    moves: np.ndarray
    facts: np.ndarray
    links: np.ndarray
    printed: np.ndarray | None = None

    def subset(self, indices):
        ix = np.asarray(indices,dtype=np.intp)
        links = [(new,s,k) for new,old in enumerate(ix) for m,s,k in self.links if m==old]
        return RuleInput(self.cards,self.state,self.moves[ix],self.facts[ix],
                         np.asarray(links,np.int32).reshape(-1,3),self.printed)


_printed = {}


def visible_rules(obs, enc):
    # Resolve card identities *while encoding* using only the same visible
    # entities as the main actor. Never enumerate the joint rules catalogue.
    refs, definitions, markers = {None:0}, [], []
    def index(cid):
        if cid not in refs:
            card = enc.cards.get(cid,{})
            key,ids,numbers = effect_data(card)
            if len(ids):
                definitions.append((ids,numbers))
                refs[cid] = len(definitions)
                if key not in _printed:
                    if len(_printed) >= 8192:
                        _printed.clear()
                    _printed[key] = printed_targets(card).astype(np.uint8)
                markers.append(_printed[key])
            else:
                refs[cid] = 0
        return refs[cid]

    state = np.zeros(len(enc.s_ids),np.int32)
    units, hand = {}, []
    for row,cid,zone,uid in enc.rule_entities:
        state[row] = index(cid)
        if uid is not None:
            units[uid] = row
        if zone=="hand":
            hand.append(row)
    moves = np.asarray([(index(card),index(source),index(target))
                        for card,source,target in enc.rule_roles],np.int32)
    offers = obs.get("ruleFacts") or {}
    if not definitions and not offers:
        return None
    facts = np.zeros((len(enc.moves),FACT_DIM),np.float32)
    links = []
    for i,move in enumerate(enc.moves):
        if not (fact := offers.get(move.get("key"))):
            continue
        for j,key in enumerate(FIELDS):
            if (v := fact.get(key)) is not None:
                if type(v) not in (bool,int) or abs(v)>1000:
                    raise ValueError("非法的出牌前规则信息")
                facts[i,j] = v/SCALES[j]
                facts[i,j+len(FIELDS)] = 1
        for slot in fact.get("eligibleHand",()):
            if type(slot) is not int or not 0<=slot<len(hand):
                raise ValueError("后续登场候选不在己方手牌")
            links.append((i,hand[slot],0))
        for uid in fact.get("eligibleTargets",()):
            if uid not in units:
                raise ValueError("效果对象不在可见场上")
            links.append((i,units[uid],1))
    return RuleInput(tuple(definitions),state,moves,facts,
                     np.asarray(links,np.int32).reshape(-1,3),
                     np.asarray(markers,np.uint8).reshape(-1,len(LABELS)))
