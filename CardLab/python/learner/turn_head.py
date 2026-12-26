"""Learn a correction to the actor's logits in multi-attack windows.

The routing predicates mirror TurnWindows. They choose positions, never an
action. Everything below operates on actor-relative features.v1 tensors only.
"""
from __future__ import annotations

import numpy as np
import torch
from torch import nn

from .consequences import Position
from .features import ACTION_DIM, STATE_DIM, _tag
from .tactics import KINDS


CONTEXT, LEADER, BOARD, HAND = (_tag("zone", z) for z in ("context", "leader", "board", "hand"))
MAIN, BLOCK, COUNTER = (_tag("phase", p) for p in ("main", "block", "counter"))


def compact(position):
    """Keep the rows used by this module after caching full parent logits."""
    si, sf, ai, af = position
    keep = np.isin(si[:, 0], (CONTEXT, LEADER, BOARD, HAND))
    result = Position((si[keep], sf[keep], ai, af), deck=getattr(position, "deck", None))
    result.copy_groups = getattr(position, "copy_groups", ())
    return result


class TurnHead(nn.Module):
    """Pool field, hand, attackers and legal alternatives without ordering moves."""

    def __init__(self):
        super().__init__()
        self.register_buffer("kinds", torch.tensor([_tag("action", k) for k in KINDS]), persistent=False)
        self.card = nn.Sequential(nn.Linear(STATE_DIM + 2, 16), nn.SiLU())
        self.action = nn.Sequential(nn.Linear(ACTION_DIM + len(KINDS) + 4, 48), nn.SiLU(),
                                    nn.Linear(48, 32), nn.SiLU())
        self.context = nn.Sequential(nn.Linear(2 * STATE_DIM + 4 * 16 + 4 + 2 * 32, 48), nn.SiLU(),
                                     nn.Linear(48, 32), nn.SiLU())
        # Separate readouts let guarding and attacking be learned from different
        # batches. Start as the exact parent, including its first-stage module.
        self.delta = nn.Sequential(nn.Linear(3 * 32, 48), nn.SiLU(), nn.Linear(48, 2, bias=False))
        nn.init.zeros_(self.delta[-1].weight)

    def forward(self, s_ids, s, a_ids, a, owner):
        mine = s[:, 0]
        phase, zone = s_ids[:, 0, 2], s_ids[:, :, 0]
        own, leader = s[:, :, 0] > 0, zone == LEADER
        units = leader | (zone == BOARD)
        other = (s * ((zone == CONTEXT) & ~own).unsqueeze(-1)).sum(1)

        # Host numbers are signed 1..6 (leader, then characters), scaled
        # by 7. Count distinct sources even with alternative payments.
        kinds = a_ids[:, 0:1] == self.kinds
        face = kinds[:, KINDS.index("attack")] & ((a[:, 6] + 1/7).abs() < .001)
        slots = (a[:, 7] * 7).round().long().clamp(0, 7)
        legal = a.new_zeros((len(s), 8))
        legal.index_put_((owner, slots), face.to(a.dtype), accumulate=True)
        sources = (legal > 0).sum(1)
        offense = ((phase == MAIN) & (mine[:, 1] > 0) & (other[:, 7] > 0) &
                   (sources > 0) & ((sources >= 2) | (mine[:, 14] > 0)))

        # During a battle we cannot query an opponent's future legal moves.
        # Public readiness is a proxy. Exclude the current attacker, rested,
        # attack/rest locked and fresh units without the Rush keyword.
        future = (units & ~own & (s[:, :, 53] == 0) & (s[:, :, 36] == 0) &
                  (s[:, :, 42] == 0) & (s[:, :, 44] == 0) &
                  ((s[:, :, 37] == 0) | (s[:, :, 31] > 0)))
        guard = (((phase == BLOCK) | (phase == COUNTER)) & (mine[:, 1] == 0) &
                 (mine[:, 7] > 0) & ((mine[:, 38] - 1/7).abs() < .001) &
                 (mine[:, 42] > 0) & future.any(1))
        # Context[6] is log(1 + number of moves)/5. Ignore forced actions.
        active = (offense | guard) & (mine[:, 6] > .2)
        if s.device.type == "cpu" and not active.any():
            return a.new_zeros(len(a))

        field_slots = (s[:, :, 4] * 7).round().long().clamp(0, 7)
        attackers = torch.where(offense[:, None], units & own & (legal.gather(1, field_slots) > 0), future)
        groups = torch.stack((units & own, units & ~own, (zone == HAND) & own, attackers), 1)
        flags = torch.stack((leader, attackers), 2)
        cards = self.card(torch.cat((s, flags.to(s.dtype)), 2))
        # Sums retain differences in card counts and available threats.
        pooled = torch.bmm(groups.to(s.dtype), cards).flatten(1) / 4
        defending = torch.where(offense[:, None], ~own, own) & leader
        power = (s[:, :, 5] * defending).sum(1)
        gap = s[:, :, 5] - power[:, None]
        threats = torch.stack((power, attackers.sum(1)/5, ((gap >= 0) & attackers).sum(1)/5,
                               (gap * attackers).sum(1)), 1)

        # A move can address a currently available attacker, e.g. when
        # attaching DON. Include its power relative to the opposing leader.
        available = legal[owner, slots] > 0
        diff = a[:, 8] - power.index_select(0, owner)
        relations = torch.stack((face, available, diff, diff >= 0), 1)
        choice = self.action(torch.cat((a, kinds.to(a.dtype), relations), 1))
        index = owner[:, None].expand_as(choice)
        output = choice.new_zeros((len(s), choice.size(1)))
        best = output.scatter_reduce(0, index, choice, "amax", include_self=False)
        mean = output.scatter_reduce(0, index, choice, "mean", include_self=False)
        summary = self.context(torch.cat((mine, other, pooled, threats, best, mean), 1))
        table = summary.index_select(0, owner)
        raw = self.delta(torch.cat((choice, table, table * choice), 1))
        scores = torch.where(guard.index_select(0, owner), raw[:, 1], raw[:, 0])
        return torch.where(active.index_select(0, owner), 6 * torch.tanh(scores/6), 0.)
