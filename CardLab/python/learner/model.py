"""Actor-relative policy and value. Action rows are scored in their input order."""
from __future__ import annotations

from copy import deepcopy

import numpy as np
import torch
from torch import nn
from torch.nn import functional as F

from .features import ACTION_DIM, STATE_DIM, TOKEN_FIELDS, VOCAB, STOCK, _tag


class DeckReader(nn.Module):
    """Count-weighted build summary and a second read conditioned on this turn."""

    def __init__(self, input_size, width):
        super().__init__()
        self.card = nn.Sequential(nn.Linear(input_size, width), nn.GELU(), nn.LayerNorm(width))
        self.query = nn.Linear(width, width)
        self.policy = nn.Linear(2 * width, width, bias=False)
        self.value = nn.Linear(2 * width, width, bias=False)
        # An upgrade must reproduce the parent until evidence changes its weights.
        nn.init.zeros_(self.policy.weight)
        nn.init.zeros_(self.value.weight)
        self.stock = None

    def enable_stock(self):
        if self.stock is None:
            self.stock = nn.Linear(STOCK.stop-STOCK.start, self.query.out_features,
                                   bias=False).to(self.query.weight.device)
            nn.init.zeros_(self.stock.weight)
        return self.stock

    def forward(self, cards, counts, summary, independent_value, stock):
        items = self.card(cards)
        if self.stock is not None:
            items = items + self.stock(stock)
        query = self.query(summary).unsqueeze(-1)
        relevance = (items @ query).squeeze(-1) / items.size(-1)**.5
        # Zero multiplicity is padding. An extra copy contributes an extra vote.
        weights = (relevance + counts.log()).softmax(1)
        frequency = counts / counts.sum(1, keepdim=True)
        reads = torch.stack((frequency, weights), dim=1) @ items
        context = reads.flatten(1)
        return self.policy(context), self.value(context.detach() if independent_value else context)


def _tensors(arrays, device):
    tensors = tuple(map(torch.from_numpy, arrays))
    if device == torch.device("cpu"):
        return tensors
    return tuple(t.to(device) for t in tensors)


def _deck_batch(positions, device):
    decks = [getattr(p, "deck", None) for p in positions]
    if any(deck is None for deck in decks):
        raise ValueError("此模型需要己方初始构筑，请使用新版模拟器的玩家视角")
    shape = len(decks), max(len(ids) for ids, _ in decks)
    ids = np.zeros((*shape, TOKEN_FIELDS), np.int32)
    nums = np.zeros((*shape, STATE_DIM), np.float32)
    for i, (tags, values) in enumerate(decks):
        n = len(tags)
        ids[i, :n], nums[i, :n] = tags, values
    return _tensors((ids, nums), device)


_MAIN = _tag("phase", "main")
_CONTEXT = _tag("zone", "context")
_ATTACK = _tag("action", "attack")


def finishing_window(position):
    """Route the entire decision, never a particular attack or its target."""
    si, sf, ai, af = position
    return bool(si[0, 2] == _MAIN and
                np.any((si[:, 0] == _CONTEXT) & (sf[:, 0] < 0) & (sf[:, 7] == 0)) and
                np.any((ai[:, 0] == _ATTACK) & (af[:, 22] == 1)))


class _Actor(nn.Module):
    def _inputs(self, ids, numbers):
        return torch.cat([self.tokens(ids).flatten(-2), numbers], dim=-1)

    def _context(self, s_ids, s_num, padding, deck, independent_value):
        x = self.state_input(self._inputs(s_ids, s_num))
        x = torch.cat([self.query.expand(len(x), -1, -1), x], dim=1)
        for block in self.blocks:
            x = block(x, src_key_padding_mask=padding)
        summary = self.norm(x[:, 0, :])
        # A terminal result can teach the value estimator without rewarding
        # every action or indirectly moving the shared policy representation.
        value_input = summary.detach() if independent_value else summary
        if self.deck_reader is not None:
            if deck is None:
                raise ValueError("缺少初始构筑特征")
            ids, numbers = deck
            # Preserve v1 card projections exactly. New odds only enter the new
            # trainable layer. The optimiser sees no predetermined card values.
            stock = numbers[:, :, STOCK]
            numbers = numbers.clone()
            numbers[:, :, STOCK] = 0.
            actor, critic = self.deck_reader(self._inputs(ids, numbers), numbers[:, :, 3],
                                             summary, independent_value, stock)
            summary = summary + actor
            value_input = value_input + critic
        return summary, value_input

    def _actions(self, a_ids, a_num, owner, deck, summary):
        # Flatten actions, including when one position has thousands of search
        # or ordering choices. Only scalar logits need a rectangular mask.
        a = self.action_norm(self.action_input(self._inputs(a_ids, a_num)))
        if self.deck_reader is not None and self.deck_reader.stock is not None:
            ids, numbers = deck
            stock = numbers[:, :, STOCK]
            # Direct connection for actions involving a specific card (hand,
            # search, etc.). No guessed identity for a hidden target.
            matches = (ids[:, :, 1].index_select(0, owner) == a_ids[:, 3:4]) & (a_ids[:, 3:4] != 0)
            facts = torch.bmm(matches.to(stock.dtype).unsqueeze(1),
                              stock.index_select(0, owner)).squeeze(1)
            a = a + self.deck_reader.stock(facts)
        context = summary.index_select(0, owner)
        return self.policy(torch.cat([a, context, a * context], dim=-1)).squeeze(-1)


class FinishingPolicy(_Actor):
    """Keep the verified encoder fixed while learning a separate action scorer."""

    def __init__(self, source):
        super().__init__()
        self.register_buffer("query", source.query.detach().clone())
        for name in ("tokens", "state_input", "blocks", "norm", "deck_reader"):
            layer = deepcopy(getattr(source, name))
            setattr(self, name, layer.requires_grad_(False) if layer is not None else None)
        for name in ("action_input", "action_norm", "policy"):
            setattr(self, name, deepcopy(getattr(source, name)))

    def match_reader(self, source, state, prefix):
        # The verified parent can predate deck or draw-odds inputs. Preserve
        # its exact interface even if the ordinary scorer has since upgraded.
        if prefix+"deck_reader.card.0.weight" not in state:
            self.deck_reader = None
            return
        stock = prefix+"deck_reader.stock.weight" in state
        if source.deck_reader is None or (stock and source.deck_reader.stock is None):
            raise ValueError("正式模型的构筑特征与当前输入不匹配")
        if self.deck_reader is None or (stock and self.deck_reader.stock is None):
            self.deck_reader = deepcopy(source.deck_reader).requires_grad_(False)
        if not stock:
            self.deck_reader.stock = None

    def forward(self, raw, rows, s_ids, s_num, padding, a_ids, a_num, owner, deck):
        # A sparse second pass keeps other decisions (and every value) unchanged.
        selected = rows.nonzero().flatten()
        if not len(selected):
            return raw
        actions = rows.index_select(0, owner).nonzero().flatten()
        local = (rows.long().cumsum(0)-1).index_select(0, owner.index_select(0, actions))
        if deck is not None:
            deck = tuple(v.index_select(0, selected) for v in deck)
        summary, _ = self._context(s_ids.index_select(0, selected), s_num.index_select(0, selected),
                                   padding.index_select(0, selected), deck, True)
        logits = self._actions(a_ids.index_select(0, actions), a_num.index_select(0, actions),
                               local, deck, summary)
        return raw.index_copy(0, actions, logits)


def _finishing_rows(s_ids, s_num, a_ids, a_num, owner):
    main = s_ids[:, 0, 2] == _MAIN
    empty = ((s_ids[:, :, 0] == _CONTEXT) & (s_num[:, :, 0] < 0) & (s_num[:, :, 7] == 0)).any(1)
    face = (a_ids[:, 0] == _ATTACK) & (a_num[:, 22] == 1)
    attacks = main.new_zeros(len(main), dtype=torch.int32).index_add_(0, owner, face.int())
    return main & empty & (attacks > 0)


class Network(_Actor):
    """State Transformer with a shared, variable-size legal-action scorer."""

    def __init__(self, width=64, layers=2):
        super().__init__()
        if width < 4 or layers < 1:
            raise ValueError("Network requires width >= 4 and at least one layer")
        self.width, self.layers = width, layers
        heads = next(h for h in (4, 2, 1) if width % h == 0)
        dim = max(width // 4, 4)
        self.tokens = nn.Embedding(VOCAB, dim, padding_idx=0)
        # Concatenation makes e.g. selecting A to target B different from B
        # targeting A while still sharing the underlying card embedding.
        self.state_input = nn.Linear(TOKEN_FIELDS * dim + STATE_DIM, width)
        self.action_input = nn.Linear(TOKEN_FIELDS * dim + ACTION_DIM, width)
        self.query = nn.Parameter(torch.randn(1, 1, width) * 0.02)
        self.blocks = nn.ModuleList(
            nn.TransformerEncoderLayer(width, heads, width*2, dropout=0.,
                                       activation="gelu", batch_first=True, norm_first=True)
            for _ in range(layers))
        self.norm = nn.LayerNorm(width)
        self.action_norm = nn.LayerNorm(width)
        self.value = nn.Sequential(nn.Linear(width, width), nn.GELU(), nn.Linear(width, 1), nn.Tanh())
        self.policy = nn.Sequential(nn.Linear(3 * width, width), nn.GELU(), nn.Linear(width, 1))

        self.tactics = None
        self.turn_head = None
        self.basics = None
        self.deck_reader = None
        self.outlook = None
        self.finishing = None
        self.rule_adapter = None
        self.finish_experts = None
        self.calibration = None

    def separate_experts(self):
        """The endgame gets its own copy before a specialist is revised.

        Historical advisors have no Adam slots in the main optimizer. Only
        the independent, reversible review of confirmed decisions trains
        these weights, so changing one head cannot leak across this boundary.
        """
        if self.finishing is None or self.finish_experts is not None:
            return
        copies = {k:deepcopy(getattr(self,k)).requires_grad_(False)
                  for k in ("tactics","turn_head","basics") if getattr(self,k) is not None}
        if copies:
            self.finish_experts = nn.ModuleDict(copies)

    def enable_rules(self, reader=None):
        """Start with a neutral readout. Never reset an inherited strategy."""
        if self.rule_adapter is None:
            from .rule_model import RuleAdapter
            self.rule_adapter = RuleAdapter().to(self.query.device)
        if reader is not None:
            self.rule_adapter.reader.load_state_dict(reader,strict=True)
        return self.rule_adapter

    def enable_finishing(self, reference=None):
        """Upgrade once from verified weights, preserving a resumed branch."""
        if self.finishing is None:
            branch = FinishingPolicy(self)
            if reference is not None:
                prefix = "finishing." if "finishing.query" in reference else ""
                branch.match_reader(self, reference, prefix)
                weights = {k:reference[prefix+k] for k in branch.state_dict() if prefix+k in reference}
                branch.load_state_dict(weights, strict=True)
            self.finishing = branch
        return self.finishing

    def enable_outlook(self):
        from .resources import ResourceValue
        if self.outlook is None:
            self.outlook = ResourceValue().to(self.query.device)
        return self.outlook

    def enable_deck(self, *, stock=True):
        if self.deck_reader is None:
            self.deck_reader = DeckReader(self.state_input.in_features, self.width).to(self.query.device)
        if stock:
            self.deck_reader.enable_stock()
        else:
            self.deck_reader.stock = None
        return self.deck_reader

    def enable_basics(self):
        from .basics import Basics
        if self.basics is None:
            self.basics = Basics().to(self.query.device)
        return self.basics

    def enable_tactics(self):
        from .tactics import TacticalHead
        if self.tactics is None:
            self.tactics = TacticalHead().to(self.query.device)
        return self.tactics

    def enable_turn(self):
        from .turn_head import TurnHead
        if self.turn_head is None:
            self.turn_head = TurnHead().to(self.query.device)
        return self.turn_head

    def load_state_dict(self, state_dict, strict=True, assign=False):
        # Optional modules initialize on CPU before loading their saved values.
        # Loading a policy into a worker must not advance its sampling stream.
        with torch.random.fork_rng(devices=[]):
            self._configure(state_dict)
        return super().load_state_dict(state_dict, strict=strict, assign=assign)

    def _configure(self, state_dict):
        # Old checkpoints and mixed-version arena games remain supported.
        if "calibration.states" in state_dict:
            from .calibration import Calibration
            self.calibration = Calibration.empty_like(state_dict,self.query.device)
        else:
            self.calibration = None
        if "outlook.gram" in state_dict:
            self.enable_outlook()
        else:
            self.outlook = None
        if any(k.startswith("tactics.") for k in state_dict):
            self.enable_tactics()
        elif self.tactics is not None:
            self.tactics = None
        if any(k.startswith("turn_head.") for k in state_dict):
            self.enable_turn()
        elif self.turn_head is not None:
            self.turn_head = None
        if any(k.startswith("basics.") for k in state_dict):
            self.enable_basics()
        else:
            self.basics = None
        if any(k.startswith("deck_reader.") for k in state_dict):
            self.enable_deck(stock="deck_reader.stock.weight" in state_dict)
        else:
            self.deck_reader = None
        if "finishing.query" not in state_dict:
            self.finishing = None
        else:
            self.enable_finishing().match_reader(self, state_dict, "finishing.")
        if "rule_adapter.reader.words.weight" in state_dict:
            self.enable_rules()
        else:
            self.rule_adapter = None
        if any(k.startswith("finish_experts.") for k in state_dict):
            if self.finish_experts is None or set(self.finish_experts) != {
                    k for k in ("tactics","turn_head","basics") if getattr(self,k) is not None}:
                self.finish_experts = None
                self.separate_experts()
        else:
            self.finish_experts = None

    def forward(self, s_ids, s_num, a_ids, a_num, padding, owner, columns, legal, *,
                deck=None, independent_value=False, finishing_rows=None, consult_experts=True):
        summary, value_input = self._context(s_ids, s_num, padding, deck, independent_value)
        values = self.value(value_input).squeeze(-1)
        raw = self._actions(a_ids, a_num, owner, deck, summary)
        if self.finishing is not None and (finishing_rows is None or len(finishing_rows)):
            if finishing_rows is None:
                finishing_rows = _finishing_rows(s_ids, s_num, a_ids, a_num, owner)
            raw = self.finishing(raw, finishing_rows, s_ids, s_num, padding, a_ids, a_num, owner, deck)
        split = self.finish_experts is not None and finishing_rows is not None and len(finishing_rows)
        for name in (("tactics","turn_head") if consult_experts else ()):
            head = getattr(self,name)
            if head is None:
                continue
            delta = head(s_ids,s_num,a_ids,a_num,owner)
            if split:
                late = self.finish_experts[name](s_ids,s_num,a_ids,a_num,owner)
                delta = torch.where(finishing_rows.index_select(0,owner),late,delta)
            raw = raw + delta
        logits = raw.new_full(legal.shape, -torch.inf)
        logits[owner, columns] = raw
        return logits, values


def _batch(positions, device):
    n = len(positions)
    sl = [len(p[0]) for p in positions]
    al = [len(p[2]) for p in positions]
    if min(sl) < 1 or min(al) < 1:
        raise ValueError("Cannot score an empty position or an empty legal set")
    s_ids = np.zeros((n, max(sl), TOKEN_FIELDS), np.int32)
    s_num = np.zeros((n, max(sl), STATE_DIM), np.float32)
    a_ids = np.empty((sum(al), TOKEN_FIELDS), np.int32)
    a_num = np.empty((sum(al), ACTION_DIM), np.float32)
    offset = 0
    for i, (si, sf, ai, af) in enumerate(positions):
        if (si.shape != (sl[i], TOKEN_FIELDS) or sf.shape != (sl[i], STATE_DIM)
                or ai.shape != (al[i], TOKEN_FIELDS) or af.shape != (al[i], ACTION_DIM)):
            raise ValueError("Mismatched state or action feature shape")
        s_ids[i, :sl[i]], s_num[i, :sl[i]] = si, sf
        end = offset + al[i]
        a_ids[offset:end], a_num[offset:end] = ai, af
        offset = end
    if (min(s_ids.min(), a_ids.min()) < 0 or max(s_ids.max(), a_ids.max()) >= VOCAB
            or not np.isfinite(s_num).all() or not np.isfinite(a_num).all()):
        raise ValueError("Invalid token index or non-finite features")
    # Column zero is the learned pooling query, never padding.
    padding = np.arange(max(sl)+1)[None, :] > np.asarray(sl)[:, None]
    legal = np.arange(max(al))[None, :] < np.asarray(al)[:, None]
    owner, columns = np.nonzero(legal)
    tensors = _tensors((s_ids, s_num, a_ids, a_num, padding, owner, columns, legal), device)
    return tensors, al


def scores(model, inputs, positions, lengths, *, independent_value=False, finishing_rows=None,
           consult_experts=True):
    """Identical scoring for optimizer, frozen arena and live client."""
    deck = _deck_batch(positions, inputs[0].device) if model.deck_reader is not None else None
    if model.finishing is not None and finishing_rows is None:
        # Test the original CPU observations before launching extra kernels.
        # Empty indices skip even the gather when every decision is ordinary.
        active = np.fromiter(map(finishing_window, positions), dtype=bool, count=len(positions))
        finishing_rows = torch.from_numpy(active).to(inputs[0].device) if active.any() else ()
    logits, values = model(*inputs, deck=deck, independent_value=independent_value,
                           finishing_rows=finishing_rows,consult_experts=consult_experts)
    if model.rule_adapter is not None:
        from .rule_model import batch_rules
        rules = batch_rules(positions,inputs)
        if rules is not None:
            adjustment, estimate = model.rule_adapter(inputs,rules,finishing_rows)
            owner,columns = inputs[5:7]
            logits = logits.index_put((owner,columns),logits[owner,columns]+adjustment)
            values = values + (1-values.abs())*estimate.tanh()
    if consult_experts and model.basics is not None:
        changes = [getattr(p, "facts", None) for p in positions]
        if (model.calibration is None and torch.is_inference_mode_enabled()
                and not any(x is not None for x in changes)):
            return logits, values
        owner, columns = inputs[5:7]
        corrected = model.basics.adjust(logits[owner,columns], changes, lengths)
        if model.finish_experts is not None and finishing_rows is not None and len(finishing_rows):
            late = model.finish_experts["basics"].adjust(logits[owner,columns],changes,lengths)
            corrected = torch.where(finishing_rows.index_select(0,owner),late,corrected)
        logits = logits.index_put((owner, columns), corrected)
    if model.calibration is not None:
        delta = model.calibration(model,inputs,positions,logits)
        if delta is not None:
            owner, columns = inputs[5:7]
            logits = logits.index_put((owner,columns),logits[owner,columns]+delta)
    return logits, values


@torch.inference_mode()
def infer(model, positions, *, consult_experts=True):
    """Return each position's legal probabilities and value for its own actor."""
    if not positions:
        return []
    inputs, lengths = _batch(positions, next(model.parameters()).device)
    training = model.training
    if training:
        model.eval()
    try:
        logits, values = scores(model, inputs, positions, lengths,consult_experts=consult_experts)
        result = torch.cat([values[:, None], logits.float().softmax(dim=1)], dim=1).cpu().numpy()
        if not np.isfinite(result).all():
            raise FloatingPointError("Model produced non-finite policy or value")
        return [(row[1:1+size].copy(), float(row[0])) for size, row in zip(lengths, result)]
    finally:
        if training:
            model.train()


def preference_loss(logits, pairs):
    """Each row is (batch index, first, second, win-rate difference).

    Compare only the two tried moves, with no credit assigned to untried
    alternatives. A draw gives exactly zero directional gradient.
    """
    idx = torch.tensor([x[:3] for x in pairs], device=logits.device, dtype=torch.long)
    row, a, b = idx.unbind(1)
    advantage = logits.new_tensor([x[3] for x in pairs])
    gap = logits[row, a] - logits[row, b]
    if (not torch.isfinite(gap).all() or not torch.isfinite(advantage).all()
            or (idx < 0).any() or (a == b).any() or (advantage.abs() > 1).any()):
        raise ValueError("无效的分支比较")
    return (advantage.abs() * F.softplus(-gap * advantage.sign())).mean()


def update(model, optimizer, batch, pairs=(), *, independent_value=False, value_only=False,
           verified=None, limits=None):
    """One supervised update from search distributions and actor-relative returns."""
    if not batch:
        raise ValueError("Empty training batch")
    positions, policies, returns = zip(*batch)
    device = next(model.parameters()).device
    inputs, lengths = _batch(positions, device)
    target = np.zeros((len(batch), max(lengths)), np.float32)
    for i, (size, probs) in enumerate(zip(lengths, policies)):
        probs = np.asarray(probs, dtype=np.float32)
        if (probs.shape != (size,) or not np.isfinite(probs).all() or (probs < 0).any()
                or not np.isclose(probs.sum(), 1., atol=1e-5)):
            raise ValueError("Each policy must be a normalized distribution over the legal set")
        target[i, :size] = probs
    z = np.asarray(returns, dtype=np.float32)
    if z.shape != (len(batch),) or not np.isfinite(z).all() or np.abs(z).max() > 1.:
        raise ValueError("Expected finite returns in [-1, 1]")
    model.train()
    optimizer.zero_grad(set_to_none=True)
    finishing = None
    if model.finishing is not None and verified is not None:
        finishing = _finishing_rows(*inputs[:4], inputs[5])
    logits, values = scores(model, inputs, positions, lengths,
                            independent_value=independent_value or value_only, finishing_rows=finishing)
    legal = inputs[-1]
    # Avoid 0 * -inf at padded entries. Forced steps still train the value
    # head but never dilute the mean policy loss over actual decisions.
    logp = F.log_softmax(logits.float(), dim=1).masked_fill(~legal, 0.)
    decisions = legal.sum(1) > 1
    if verified is not None:
        # Self-play priors describe what the old network did. Replaying
        # them as labels would actively undo a successful correction.
        confirmed = torch.as_tensor(verified, device=device, dtype=torch.bool)
        if confirmed.shape != decisions.shape or not independent_value:
            raise ValueError("自对弈学习需要逐手独立复核记录")
        decisions &= confirmed
        value_only = value_only or not bool(decisions.any())
    cross_entropy = -(torch.from_numpy(target).to(device) * logp).sum(1)
    policy_loss = (cross_entropy * decisions).sum() / decisions.sum().clamp_min(1)
    # A zero in the replay of verified practice comparisons denotes that
    # there was no actual played game. Real self-play always returns +/-1.
    observed = torch.from_numpy(z).to(device)
    if independent_value:
        value_loss = ((values.float()-observed).square()*(observed!=0)).sum()/(observed!=0).sum().clamp_min(1)
    else:
        value_loss = F.mse_loss(values.float(), observed)
    if pairs and verified is not None:
        # Confirmed comparisons rank the two tested options. No need to
        # reproduce the actor's old distribution over every untested move.
        from .revision import comparison_loss
        if sorted(i for i,*_ in pairs)!=decisions.nonzero().flatten().tolist():
            raise ValueError("已验证的对照与训练局面不匹配")
        subset = [i for i,*_ in pairs]
        direction = comparison_loss(logits[subset],[(batch[i],(a,b,d)) for i,a,b,d in pairs],limits=limits)
        if direction is None:
            if not z.any():
                # Already inside the bounded target, and no real game
                # outcome. Even an empty Adam step would move the policy.
                return {"policy_loss":0.,"value_loss":0.,"grad_norm":0.}
            value_only = True
            policy_loss = policy_loss.detach()*0.
        else:
            policy_loss = direction
    elif pairs:
        policy_loss = policy_loss + .25 * preference_loss(logits, pairs)
    if independent_value and not z.any():
        if value_only:
            raise ValueError("没有实战胜负可用于局势更新")
        # A zero gradient would still apply Adam momentum and weight decay.
        value_loss = value_loss.detach()
    (value_loss if value_only else policy_loss + value_loss).backward()
    if finishing is not None and not value_only:
        # A zero gradient still advances Adam's moments and weight decay.
        if not (decisions & finishing).any():
            model.finishing.zero_grad(set_to_none=True)
            if model.rule_adapter is not None:
                model.rule_adapter.finishing.zero_grad(set_to_none=True)
        if not (decisions & ~finishing).any():
            for name, p in model.named_parameters():
                if not name.startswith(("finishing.", "value.", "deck_reader.value.",
                                        "rule_adapter.finishing.", "rule_adapter.value.")):
                    p.grad = None
    norm = nn.utils.clip_grad_norm_(model.parameters(), max_norm=1., error_if_nonfinite=True)
    optimizer.step()
    return {"policy_loss": policy_loss.item(), "value_loss": value_loss.item(),
            "grad_norm": norm.item()}
