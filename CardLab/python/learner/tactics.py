"""One shared, trainable correction to the action logits in endgame windows.

Only existing actor features and the set of currently legal choices are inputs.
No task identifier, curriculum level, sampled outcome or future state is available.
"""
from __future__ import annotations

import torch
from torch import nn

from .features import _tag


KINDS = ("attack", "end", "play", "replace", "attach", "activate",
         "counter", "counterEvent", "resolve", "pass", "block")


class TacticalHead(nn.Module):
    """Permutation-equivariant comparison of actions, initialized to exact identity."""

    def __init__(self):
        super().__init__()
        self.register_buffer("kinds", torch.tensor([_tag("action", k) for k in KINDS]), persistent=False)
        self.action = nn.Sequential(nn.Linear(64+len(KINDS), 48), nn.SiLU(),
                                    nn.Linear(48, 32), nn.SiLU())
        self.context = nn.Sequential(nn.Linear(64*2, 40), nn.SiLU())
        self.delta = nn.Sequential(nn.Linear(40+32*3, 64), nn.SiLU(), nn.Linear(64, 1, bias=False))
        nn.init.zeros_(self.delta[-1].weight)

    def forward(self, s_ids, s, a_ids, a, owner):
        # 'context' is the first row of each side in features.v1.
        mine = s[:, 0]
        other_context = (s_ids[:, :, 0] == _tag("zone", "context")) & (s[:, :, 0] < 0)
        other = (s * other_context.unsqueeze(-1)).sum(1)
        phase = s_ids[:, 0, 2]
        actions = a_ids[:, 0:1] == self.kinds
        # Route only the sampled distribution. This selects an observation,
        # never a preferred move. Other phases retain the full base policy.
        leader_attacks = actions[:, 0] & (a[:, 22] == 1)
        has_attack = mine.new_zeros(len(mine)).index_add_(0, owner, leader_attacks.float()) > 0
        offense = (phase == _tag("phase", "main")) & (other[:, 7] <= .201) & has_attack
        response = (phase == _tag("phase", "counter")) | (phase == _tag("phase", "block"))
        defense = response & (mine[:, 7] <= .201) & ((mine[:, 38] - 1/7).abs() < .001)
        active = (offense | defense).index_select(0, owner)
        # torch.where below would select zero for the entire batch. Only
        # skip frozen inference. Optimizer steps still need the full graph.
        if s.device.type == "cpu" and torch.is_inference_mode_enabled() and not active.any():
            return a.new_zeros(len(a))
        choice = self.action(torch.cat((a, actions.float()), dim=-1))
        summary = self.context(torch.cat((mine, other), dim=-1))
        size = (len(mine), choice.size(1))
        index = owner[:, None].expand_as(choice)
        best = choice.new_full(size, -torch.inf).scatter_reduce(0, index, choice, "amax", include_self=False)
        mean = choice.new_zeros(size).scatter_reduce(0, index, choice, "mean", include_self=False)
        table = torch.cat((summary, best, mean), dim=1).index_select(0, owner)
        raw = self.delta(torch.cat((choice, table), dim=1)).squeeze(1)
        return torch.where(active, 8 * torch.tanh(raw/8), 0.)
