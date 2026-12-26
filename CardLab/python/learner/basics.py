"""Shared action correction. No card identifiers, solver or hand-coded logits."""
from __future__ import annotations

import numpy as np
import torch
from torch import nn

from .consequences import WIDTH


def _sumlogits(values, group, size):
    top = values.new_full((size,),-torch.inf).scatter_reduce_(0,group,values,"amax")
    sums = values.new_zeros(size).index_add_(0,group,(values-top[group]).exp())
    return top[group] + sums[group].log()


class Basics(nn.Module):
    """Learn a common price for resources, plus a context-dependent correction.

    Keep the total probability of defending vs taking unchanged when both
    outcomes are possible. The module can still find a cheaper way to defend.
    """
    def __init__(self):
        super().__init__()
        self.price = nn.Linear(4,1,bias=False)
        self.context = nn.Sequential(nn.Linear(WIDTH,48), nn.SiLU(),
                                     nn.Linear(48,24),nn.SiLU(),nn.Linear(24,1))
        nn.init.zeros_(self.price.weight)
        nn.init.zeros_(self.context[-1].weight)
        nn.init.zeros_(self.context[-1].bias)

    def delta(self,resources,features):
        # Context is learned only on positions scored by terminal rollouts.
        raw = self.context(features).squeeze(-1)
        effect = torch.where(features.abs().sum(1)>0, 5*torch.tanh(raw/5), 0.)
        return self.price(resources).squeeze(-1) + effect

    def adjust(self,base,changes,lengths):
        if not any(item is not None for item in changes):
            return base
        rows,groups,features,indices = [],[],[],[]
        offset = 0
        for i,(x,n) in enumerate(zip(changes,lengths,strict=True)):
            if x is not None:
                if len(x.groups)!=n:
                    raise ValueError("可见操作结果与候选次序不符")
                indices.append(np.arange(offset,offset+n,dtype=np.int64))
                rows.append(x.resources)
                features.append(x.actions)
                groups.append(x.groups+2*i)
            offset+=n
        def tensor(items):
            return torch.from_numpy(np.concatenate(items)).to(base.device)
        index,group = tensor(indices).long(),tensor(groups).long()
        parent = base[index]
        scores = parent + self.delta(tensor(rows),tensor(features))
        count = 2*len(changes)
        shift = _sumlogits(parent,group,count) - _sumlogits(scores,group,count)
        return base.index_copy(0,index,scores+shift)
