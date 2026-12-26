"""Fit a leave-one-leader-out nearest-neighbour deck prior for local trials.

The labels are copy counts in other lists, never game outcomes. Similarity,
curve penalties and matchup coverage are proposal heuristics, not win rates.
Catalog text is a projection of the engine. Static checks below recognize
common printed requirements, not dynamic costs, zones or sequencing.
"""
from __future__ import annotations

from collections import Counter, defaultdict
from functools import lru_cache
import math
import re

from .metabuilds import _profile, _roles


_KIND = {"character": "人物", "event": "事件", "stage": "舞台", "leader": "领袖"}
_FILTER = re.compile(r"([^，。·\[\]]*)\[([^\]]+)\]")
_BRANCH = re.compile(r"二选一（([^（）]+?) / ([^（）]+?)）")
_NUMERIC = re.compile(r"(?:原本|当前|基础|原始)?(力量|费用)([≥≤])(\d+)")
_TOKENS = ("生命", "咚卡组", "废弃区", "事件", "舞台", "牌顶", "登场", "击倒", "横置", "反击", "重置")


def _tags(card):
    tags = {card["name"], *card.get("aliases", []), *card["traits"], _KIND[card["kind"]],
            "属性 " + card.get("attribute", ""), *("颜色 " + c for c in card["colors"])}
    if "触发 ·" in card["description"]:
        tags.add("含触发")
    if "反击 ·" in card["description"] or card["counter"]:
        tags.add("含反击")
    if not card["description"]:
        tags.add("原本无效果")
    tags.add("有阻挡" if "blocker" in card["keywords"] else "无阻挡")
    tags.add("有登场时效果" if "登场 ·" in card["description"] else "没有登场时效果")
    return tags - {"NONE"}


def _legal(leader, card):
    if card["kind"] not in ("character", "event", "stage"):
        return False
    return (set(card["colors"]) <= set(leader["colors"])
            and (not leader.get("deckTrait") or leader["deckTrait"] in card["traits"])
            and (leader.get("maxDeckCost") is None or card["cost"] <= leader["maxDeckCost"])
            and (card["kind"] != "event" or leader.get("maxDeckEventCost") is None
                 or card["cost"] <= leader["maxDeckEventCost"]))


def _axes(card):
    return ("type", card["kind"]), ("cost", card["cost"]), ("counter", card["counter"])


def _limit(card):
    # Restrict trials to 0-4 copies even for special unlimited printed cards.
    return min(4, card.get("copyLimit") or 4)


def _filters(text):
    for prefix, raw in _FILTER.findall(text):
        if ("对方" in prefix and "己方" not in prefix) or "没有" in prefix or "不符合" in prefix:
            continue
        commander = prefix.rstrip().endswith("领袖") or "领袖" in raw.split("，")
        yield commander, raw, "领袖或" in prefix or "领袖与" in prefix or "领袖或" in raw


def _similarity(a, b):
    def overlap(x, y):
        return len(x & y) / max(1, len(x | y))

    def effects(card):
        return {word for word in _TOKENS if word in card["description"]}

    return (2 * overlap(set(a["colors"]), set(b["colors"]))
            + 2 * overlap(set(a["traits"]) - {"NONE"}, set(b["traits"]) - {"NONE"})
            + overlap(effects(a), effects(b)) + (a["name"] == b["name"])
            + .25 * (a.get("life") == b.get("life")))


class Builder:
    """Build a fresh list or propose independent single-copy experiments."""

    def __init__(self, client, pool: dict[str, dict], weights: dict[str, float]):
        self.client = client
        self.catalog = client.request("cardCatalog")["cards"]
        self.pool = {uid: (d["leader"], Counter(d["cards"])) for uid, d in pool.items()}
        if (not weights.keys() <= self.pool.keys()
                or any(not math.isfinite(w) or w < 0 for w in weights.values())
                or (pool and not 0 < sum(weights.values()) < math.inf)):
            raise ValueError("对手比例需对应本地牌表，非负且合计大于零")
        self.expected = Counter()
        total = sum(weights.values())
        for uid, mass in weights.items():
            profile = _profile({"copies": self.pool[uid][1]}, self.catalog)
            for key, count in profile.items():
                self.expected[key] += mass / total * count
        self.by_tag = defaultdict(set)
        for key, card in self.catalog.items():
            for tag in _tags(card):
                self.by_tag[tag].add(key)
        # Cache only in this catalog. Different workers may have different rules.
        self._targets = lru_cache(maxsize=1536)(self._targets)
        self._model = lru_cache(maxsize=2)(self._model)

    def _targets(self, raw):
        """Resolve catalog filters against printed stats, names, aliases and traits."""
        options = None
        exclude = set()
        for term in raw.split("，"):
            if term.startswith("除 "):
                exclude.update(self.by_tag.get(term[2:], ()))
                continue
            if term.startswith("(") and term.endswith(")"):
                tags = term[1:-1].split(" 或 ")
            elif term.startswith("属性 "):
                tags = ["属性 " + t for t in term[3:].split(" 或 ")]
            elif term in self.by_tag or term.startswith("颜色 "):
                tags = [term]
            elif " 且 " in term:
                for trait in term.split(" 且 "):
                    ids = self.by_tag.get(trait, set())
                    options = ids.copy() if options is None else options & ids
                continue
            else:
                continue
            ids = set().union(*(self.by_tag.get(tag, ()) for tag in tags))
            options = ids if options is None else options & ids
        if options is None:
            options = set(self.catalog)
        for stat, direction, amount in _NUMERIC.findall(raw):
            attr = "power" if stat == "力量" else "cost"
            n = int(amount)
            options = {k for k in options if (self.catalog[k][attr] >= n if direction == "≥"
                                               else self.catalog[k][attr] <= n)}
        return frozenset(options - exclude)

    def _usable(self, leader, text):
        """Remove inaccessible branches *before* crediting the effects they contain."""
        def allowed(part):
            for n in re.findall(r"己方领袖(?:至少 |颜色≥)(\d+)", part):
                if len(self.catalog[leader]["colors"]) < int(n):
                    return False
            supply = self.catalog[leader].get("donDeckSize", 10)
            for n in re.findall(r"(?<!对方)(?<!任一方)(?<!或)(?:场上|活动)咚≥(\d+)", part):
                if int(n) > supply:
                    return False
            return all(leader in self._targets(raw) for lock, raw, _ in _filters(part) if lock)

        for match in _BRANCH.finditer(text):
            choices = [part for part in match.groups() if allowed(part)]
            if not choices:
                return None
            text = text.replace(match[0], " / ".join(choices))
        return text if allowed(text) else None

    def _learn(self, leader):
        # A leader's own list is never used to estimate its picks or curves.
        captain = self.catalog[leader]
        others = [(uid, l, cards) for uid, (l, cards) in self.pool.items() if l != leader]
        similar = [(uid, l, cards) for uid, l, cards in others
                   if set(captain["colors"]).intersection(self.catalog[l]["colors"])]
        nearest = sorted(((math.exp(_similarity(captain, self.catalog[l])), uid, cards)
                          for uid, l, cards in similar or others), reverse=True)[:8]
        total = sum(w for w, _, _ in nearest)
        picks, shape = Counter(), Counter()
        for w, _, cards in nearest:
            shape["distinct"] += w * len(cards) / total
            for key, n in cards.items():
                expected = w * n / total
                picks[key] += expected
                for axis in _axes(self.catalog[key]):
                    shape[axis] += expected
        return len(nearest), picks, shape

    def _model(self, leader):
        if self.catalog.get(leader, {}).get("kind") != "leader":
            raise ValueError(f"无法识别领袖卡号 {leader}")
        captain = self.catalog[leader]
        ability = captain["description"]
        targets = [self._targets(raw) for lock, raw, _ in _filters(ability) if not lock]
        neighbors, picks, shape = self._learn(leader)
        options = {}
        for key, card in self.catalog.items():
            if not _legal(captain, card):
                continue
            # Avoid cards above the total DON supply or suppressed on-play text.
            if card["cost"] > captain.get("donDeckSize", 10):
                continue
            if "己方的登场时效果无效" in ability and "登场 ·" in card["description"]:
                continue
            text = self._usable(leader, card["description"])
            if text is None:
                continue
            gates, linked = [], False
            for names in re.findall(r"己方人物同时有 (.+?)(?: 且基础力量均为 \d+)? 时", text):
                gates.extend(self._targets(f"人物，({name})") for name in names.split(" 和 "))
            for lock, raw, leader_allowed in _filters(text):
                if lock:
                    linked = True
                elif "(" in raw or "属性 " in raw or " 且 " in raw:
                    ids = self._targets(raw)
                    if not leader_allowed or leader not in ids:
                        gates.append(ids)
            score = math.log1p(2 * picks[key])
            reasons = []
            if picks[key]:
                reasons.append(f"近邻牌表加权平均投入 {picks[key]:.1f} 张")
            if linked:
                score += 1.6
                reasons.append("符合领袖条件")
            if (set(captain["traits"]) & set(card["traits"])) - {"NONE"}:
                score += 1.
                reasons.append("与领袖同特征")
            if any(key in ids for ids in targets):
                score += 1.5
                reasons.append("符合领袖效果的卡面筛选条件")
            roles = [(self.expected[measure], role, target)
                     for role, measure, _, target in _roles(dict(card, description=text))]
            if roles:
                count, role, target = max(roles)
                if count:
                    score += math.log1p(count / 8)
                    reasons.append(f"测试{role}，按预设比例对手平均带 {count:.1f} 张{target}")
            axes = _axes(card)
            if neighbors:
                for axis in axes:
                    shape.setdefault(axis, 0.)
            options[key] = (score, axes, gates, "，".join(reasons))
        return neighbors, shape, options

    def compatible(self, deck: dict) -> bool:
        """Static screen for a complete list, including cross-card named targets.

        Always call deckCheck on a multi-card combination as a separate final step.
        """
        leader = deck.get("leader")
        if len(deck.get("cards", ())) != 50 or self.catalog.get(leader, {}).get("kind") != "leader":
            return False
        _, _, options = self._model(leader)
        counts = Counter(deck["cards"])
        return all(k in options and n <= _limit(self.catalog[k])
                   and all(not ids.isdisjoint(counts) for ids in options[k][2])
                   for k, n in counts.items())

    def _checked(self, decks):
        requests = [dict(op="deckCheck", deck=dict(leader=d["leader"], cards=d["cards"])) for d in decks]
        return self.client.batch(requests)

    def build(self, leader: str) -> dict:
        neighbors, shape, options = self._model(leader)
        counts, curve = Counter(), Counter()
        distinct = round(shape["distinct"]) if neighbors else math.ceil(50 / 4)
        for _ in range(50):
            # Greedy fit to the learned marginal curves. Avoid filling every
            # slot with a single cost or counter value just because it is popular.
            bonus = {axis: .65 * (target - curve[axis]) / (1 + math.sqrt(target))
                     for axis, target in shape.items()}
            best, choice = -math.inf, None
            for key, (base, axes, gates, _) in options.items():
                if counts[key] >= _limit(self.catalog[key]):
                    continue
                if any(ids.isdisjoint(counts) for ids in gates):
                    continue
                score = base - .14 * counts[key] + sum(bonus.get(a, 0.) for a in axes)
                if not counts[key]:
                    score -= .55 * max(0, len(counts) + 1 - distinct)
                if score > best:
                    best, choice = score, key
            if choice is None:
                raise ValueError(f"领袖 {leader} 按颜色、费用、特征、卡效目标和张数限制仅能选出 "
                                 f"{sum(counts.values())} 张，无法组成 50 张主牌")
            counts[choice] += 1
            curve.update(options[choice][1])
        cards = sorted(counts.elements())
        method = (f"排除同领袖牌表，从 {neighbors} 套近邻构筑学习投入张数、费用、类型和反击分布。"
                  if neighbors else "没有其他领袖的参考牌表，回退到领袖条件和卡面特征筛选。")
        deck = dict(leader=leader, cards=cards,
                    method=method + "结合领袖效果和预设对手比例选牌，实际配合仍需对战验证。")
        result, = self._checked([deck])
        if not result["valid"]:
            raise ValueError("模拟器未通过构筑检查，" + "，".join(result.get("issues", [])))
        return deck

    def candidates(self, deck: dict, limit: int = 40) -> list[dict]:
        """Round-robin between additions, varying cuts and allowing more copies."""
        if limit <= 0:
            return []
        if not self.compatible(deck):
            raise ValueError("当前构筑未通过张数、领袖或卡效目标筛选，请先检查牌表")
        leader, cards = deck["leader"], deck["cards"]
        _, _, options = self._model(leader)
        counts = Counter(cards)
        pending = []
        for add, (score, axes, _, reason) in options.items():
            if counts[add] >= _limit(self.catalog[add]):
                continue
            for cut in counts:
                if add == cut:
                    continue
                old_score, old_axes, _, _ = options[cut]
                # Prefer swaps that preserve kind, printed cost and counter.
                gap = sum(a != b for a, b in zip(axes, old_axes))
                distance = abs(self.catalog[add]["cost"] - self.catalog[cut]["cost"])
                value = score - old_score - .55 * gap - .12 * distance
                pending.append((-value, add, cut))
        pending.sort()
        result, tested = [], set()
        # Alternate between increasing current picks and introducing new cards.
        # Keep variety in the removed cards for multi-card experiments.
        while pending and len(result) < limit:
            chosen, cuts = set(), set()
            trials, proposals = [], []
            for existing in (True, False):
                quota = max(1, limit // 3) if existing else limit
                taken = 0
                for _, add, cut in pending:
                    if (add in counts) != existing or (add, cut) in tested or add in chosen:
                        continue
                    if cut in cuts and len(cuts) < min(6, len(counts)):
                        continue
                    tested.add((add, cut))
                    swapped = cards.copy()
                    swapped.remove(cut)
                    swapped.append(add)
                    trial = dict(leader=leader, cards=swapped)
                    if not self.compatible(trial):
                        continue
                    chosen.add(add)
                    cuts.add(cut)
                    trials.append(trial)
                    reason = options[add][3] or "补充其他费用或反击组合进行对照"
                    proposals.append(dict(add=add, cut=cut, reason=reason + "。"))
                    taken += 1
                    if taken >= quota or len(trials) >= min(128, limit - len(result)):
                        break
                if len(trials) >= min(128, limit - len(result)):
                    break
            if not trials:
                break
            outcomes = self._checked(trials)
            result.extend(p for p, r in zip(proposals, outcomes, strict=True) if r["valid"])
        return result
