"""A shared, identity-free reader of rules. The referee provides facts, never scores."""
from __future__ import annotations

from typing import NamedTuple
import numpy as np
import torch
from torch import nn

from .effect_tokens import TOKEN_FIELDS, NUM_FIELDS, VOCAB
from .features import STATE_DIM, ACTION_DIM
from .rule_features import FACT_DIM
from .printed_rules import LABELS


class RuleBatch(NamedTuple):
    ids: torch.Tensor
    numbers: torch.Tensor
    card: torch.Tensor
    state: torch.Tensor
    roles: torch.Tensor
    facts: torch.Tensor
    links: torch.Tensor
    valid: torch.Tensor
    count: int
    printed: torch.Tensor


def batch_rules(positions, inputs):
    """Pack visible rules once per distinct shared definition, never per move."""
    rows = [getattr(p,"rules",None) for p in positions]
    if all(r is None for r in rows):
        return None
    b,n = inputs[0].shape[:2]
    m = len(inputs[2])
    state = np.zeros((b,n),np.int32)
    roles = np.zeros((m,3),np.int32)
    facts = np.zeros((m,FACT_DIM),np.float32)
    valid = np.zeros(b,bool)
    refs, ids, numbers, links = {}, [], [], []
    empty = np.zeros(len(LABELS),np.uint8)
    printed = [empty]
    offset = 0
    for i,(p,r) in enumerate(zip(positions,rows,strict=True)):
        end = offset+len(p[2])
        if r is not None:
            local = [0]
            for j,(x,y) in enumerate(r.cards):
                k = id(x),id(y),r.printed is None
                if k not in refs:
                    refs[k] = len(ids)+1
                    ids.append(x)
                    numbers.append(y)
                    printed.append(empty if r.printed is None else r.printed[j])
                local.append(refs[k])
            ix = np.asarray(local,dtype=np.int32)
            state[i,:len(r.state)] = ix[r.state]
            roles[offset:end] = ix[r.moves]
            facts[offset:end] = r.facts
            if len(r.links):
                links.append(r.links + np.array([offset,i*n,0],np.int32))
            valid[i] = True
        offset = end
    tags = np.concatenate(ids) if ids else np.empty((0,TOKEN_FIELDS),np.int32)
    nums = np.concatenate(numbers) if numbers else np.empty((0,NUM_FIELDS),np.float32)
    which = np.repeat(np.arange(1,len(ids)+1,dtype=np.int64),
                      np.asarray(list(map(len,ids)),dtype=np.int64))
    edges = np.concatenate(links) if links else np.empty((0,3),np.int32)
    return RuleBatch(*(torch.from_numpy(x).to(inputs[0].device)
                       for x in (tags,nums,which,state,roles,facts,edges,valid)),len(ids)+1,
                     torch.as_tensor(np.asarray(printed),device=inputs[0].device,dtype=torch.float32))


WIDTH = 48
EMBED = 8


class RuleReader(nn.Module):
    """Predict conditions from printed effects and the current visible board.

    The comprehension path never reads the facts or eligible links. They
    enter the separate policy/value readout only after prediction.
    """
    def __init__(self):
        super().__init__()
        self.words = nn.Embedding(VOCAB,EMBED,padding_idx=0)
        self.roles = nn.Embedding(VOCAB,EMBED,padding_idx=0)
        self.instruction = nn.Sequential(nn.Linear(EMBED*TOKEN_FIELDS+NUM_FIELDS-1,80),
                                         nn.SiLU(),nn.Linear(80,WIDTH))
        self.combine = nn.Sequential(nn.Linear(2*WIDTH,WIDTH),nn.LayerNorm(WIDTH),nn.SiLU())
        self.entity = nn.Sequential(nn.Linear(STATE_DIM+WIDTH+EMBED,WIDTH),nn.SiLU())
        self.action = nn.Sequential(nn.Linear(ACTION_DIM+EMBED+WIDTH*5,64),nn.SiLU(),
                                    nn.Linear(64,WIDTH),nn.SiLU())
        self.predict = nn.Linear(WIDTH,FACT_DIM)
        self.query = nn.Linear(WIDTH,2*WIDTH)

    def cards(self,r):
        # Column 0 is the original, unscaled value for inspection. The
        # network sees only scaled quantities and ordered positions.
        values = torch.cat((r.numbers[:,1:2].asinh(),r.numbers[:,2:4],
                            r.numbers[:,4:7]/10,r.numbers[:,7:]),1)
        x = self.instruction(torch.cat((self.words(r.ids).flatten(1),values),1))
        ix = r.card[:,None].expand_as(x)
        table = x.new_zeros((r.count,WIDTH))
        peak = table.scatter_reduce(0,ix,x,"amax",include_self=False)
        mean = table.scatter_reduce(0,ix,x,"mean",include_self=False)
        cards = self.combine(torch.cat((peak,mean),1))
        # Empty printed cards use the null reference, as in live play.
        return torch.cat((table[:1],cards[1:]),0)

    def forward(self,inputs,r):
        si,s,ai,a,padding,owner = inputs[:6]
        definitions = self.cards(r)
        # Only zone, action type, public stats and rules. In particular no
        # card ID or all-in-one hash of a card's text enters this reader.
        unit = self.entity(torch.cat((self.roles(si[:,:,0]),s,definitions[r.state.long()]),2))
        mask = padding[:,1:,None]
        unit = unit.masked_fill(mask,0.)
        pooled = torch.cat((unit.sum(1)/(~mask).sum(1).clamp_min(1),
                            unit.masked_fill(mask,-torch.inf).amax(1)),1)
        role = definitions[r.roles.long()].flatten(1)
        selected = torch.cat((self.roles(ai[:,0]),a,role,pooled.index_select(0,owner)),1)
        return self.action(selected),unit,pooled,role

    def eligible(self,h,unit,owner):
        """Auxiliary task: which own card or field unit matches an action?"""
        return torch.bmm(self.query(h).reshape(-1,2,WIDTH),
                         unit.index_select(0,owner).transpose(1,2))/WIDTH**.5


def _readout(dim):
    layer = nn.Sequential(nn.Linear(dim,32),nn.SiLU(),nn.Linear(32,1,bias=False))
    nn.init.zeros_(layer[-1].weight)
    return layer


class RuleAdapter(nn.Module):
    """First learn what a card does. Only gameplay can teach its value."""
    def __init__(self):
        super().__init__()
        self.reader = RuleReader().requires_grad_(False)
        size = WIDTH*6+FACT_DIM+5*len(LABELS)
        self.policy = _readout(size)
        self.finishing = _readout(size)
        self.value = _readout(size+2*WIDTH)

    def forward(self,inputs,r,finishing_rows):
        h,unit,pooled,role = self.reader(inputs,r)
        owner = inputs[5]
        links = h.new_zeros(len(h)*2,WIDTH+len(LABELS))
        if len(r.links):
            action,row,kind = r.links.long().unbind(1)
            match = unit.flatten(0,1).index_select(0,row)
            match = torch.cat((match,r.printed[r.state.flatten().index_select(0,row).long()]),1)
            links.index_add_(0,2*action+kind,match)
        # Exact results always include a presence mask. Unknown quantities
        # are not taught as zeros. The reader cannot overrule legality.
        printed = r.printed[r.roles.long()].flatten(1)
        features = torch.cat((h,role,printed,links.reshape(len(h),-1),r.facts),1)
        logits = self.policy(features).squeeze(1)
        if finishing_rows is not None and len(finishing_rows):
            gated = finishing_rows.index_select(0,owner)
            logits = torch.where(gated,self.finishing(features).squeeze(1),logits)
        mean = features.new_zeros(len(pooled),features.shape[1]).index_add_(0,owner,features)
        values = self.value(torch.cat((pooled,mean/inputs[-1].sum(1,keepdim=True)),1)).squeeze(1)
        return logits*r.valid.index_select(0,owner),values*r.valid
