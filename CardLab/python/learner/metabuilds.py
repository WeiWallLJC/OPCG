"""Offline hypotheses for one-card experiments. No policy, deck or exam is modified."""
from __future__ import annotations

from collections import Counter
import json
import math
import re

WEIGHTS = "环境权重.json"


def read_weights(path, decks):
    leaders = Counter(d["leader"] for d in decks.values())
    if not path.exists():
        # Preserve manual edits. A different deck pool will require explicit new weights.
        try:
            with path.open("x", encoding="utf-8") as file:
                json.dump(dict.fromkeys(leaders, 1), file, indent=2)
        except FileExistsError:
            pass
    weights = json.loads(path.read_text("utf-8-sig"))
    if not isinstance(weights, dict) or not weights or not set(weights) <= leaders.keys():
        raise ValueError("权重文件需填写本轮领袖卡号和对应数值")
    if any(type(x) not in (int, float) or not math.isfinite(x) or x < 0 for x in weights.values()):
        raise ValueError("领袖权重必须是非负数")
    if not 0 < sum(weights.values()) < math.inf:
        raise ValueError("至少一位领袖需要正权重")
    # Multiple builds under a leader share its mass.
    return {uid: weights.get(d["leader"], 0) / leaders[d["leader"]] / sum(weights.values())
            for uid, d in decks.items()}


def _profile(deck, catalog):
    counts = Counter()
    for ident, n in deck["copies"].items():
        c = catalog[ident]
        if c["kind"] != "character":
            continue
        counts["block"] += n * ("blocker" in c["keywords"])
        counts["pressure"] += n * (c["cost"] <= 4 and c["power"] >= 5000)
        counts["large"] += n * (c["cost"] >= 7)
        for cap in range(c["cost"], 11):
            counts[cap] += n
    return counts


def observations(builds, lane, weights):
    """Count opposing characters actually played in the regular lane, without using exam outcomes."""
    from copy import deepcopy
    builds = deepcopy(builds)
    sides = {deck["id"]: deck for deck in lane["decks"]}
    for uid, build in builds.items():
        # The opponent's seat describes their cards in this exact matchup.
        played = {o: sides[o]["vs"].get(uid, {}).get("cards", []) for o in build["opponents"]}
        for other, items in [(None, build["alternatives"]), *build["opponents"].items()]:
            for item in items:
                keys = set(item.pop("targets"))
                ratio = coverage = 0.
                for opp in ([other] if other else played):
                    if not played[opp]:
                        continue
                    games = played[opp][0]["games"]
                    times = sum(c["played"] for c in played[opp] if c["id"] in keys)
                    if other:
                        item["against"] += (f" 历次常规对阵有 {games} 局记录，对方从手牌打出"
                                            f"这类人物共 {times} 次。")
                    elif games >= 5:
                        coverage += weights[opp]
                        ratio += weights[opp] * times / games
                if not other and coverage:
                    item["against"] += (f" 历次常规交手至少 5 局的对手覆盖预设环境 {coverage:.1%}，"
                                        f"在这部分对局中，对方按权重平均每局从手牌打出这类人物 {ratio/coverage:.2f} 次。")
    return builds


def contextualize(lane, weights):
    """Condition on the opposing build. Do not impute unplayed opponents."""
    names = {deck["id"]: deck["name"] for deck in lane["decks"]}
    for deck in lane["decks"]:
        grouped = {}
        for uid, match in deck["vs"].items():
            if not weights.get(uid):
                continue
            for stat in match.get("cards", []):
                if stat["available"] >= 5:
                    grouped.setdefault(stat["id"], []).append((uid, stat))
        for card in deck["cards"]:
            groups = grouped.get(card["id"], [])
            if not groups:
                continue
            coverage = sum(weights[uid] for uid, _ in groups)
            card["environment_coverage"] = coverage
            if sum(s["available"] for _, s in groups) < 20:
                continue
            ratio = sum(weights[uid] * s["used"]/s["available"] for uid, s in groups)/coverage
            card["weighted_usage"] = 100 * ratio
            card["note"] += (f" 对阵至少有 5 局可用才纳入，覆盖预设环境的 {coverage:.1%}，"
                             f"这部分按出场比例加权的使用率为 {ratio:.1%}。")
            if len(groups) >= 2:
                groups.sort(key=lambda p: p[1]["used"]/p[1]["available"])
                lo, hi = groups[0], groups[-1]
                if lo[1]["used"]*hi[1]["available"] != hi[1]["used"]*lo[1]["available"]:
                    card["note"] += " 实际使用局数与可用局数之比，" + "，".join(
                        f"对{names[uid]}为 {s['used']}/{s['available']}" for uid, s in (hi, lo)) + "。"


def _roles(card):
    # A life trigger is not a reliably selectable removal or attack action.
    text = card["description"].split("触发 ·")[0]
    if card["counter"] >= 2000:
        yield "反击", "pressure", f"印刷反击值 {card['counter']}", "费用不高于 4、力量至少 5000 的人物"
    if "blocker" in card["keywords"]:
        yield "防守", "pressure", "可以阻挡", "费用不高于 4、力量至少 5000 的人物"
    if "rush" == card["keywords"]:
        yield "抢攻", "large", "有速攻，可测试抢在高费人物登场前进攻", "费用至少 7 的人物"
    if "攻击不可阻挡" in text and "己方人物" not in text:
        yield "突破", "block", "带有攻击不可阻挡的效果，须满足卡面条件", "印刷关键词为阻挡的人物"
    cost = re.search(r"击倒 至多 1 名对方人物 \[费用≤(\d+)\]", text)
    if cost:
        cap = int(cost.group(1))
        yield "解场", cap, f"有击倒费用不高于 {cap} 的人物的效果，须满足卡面条件", f"费用不高于 {cap} 的人物"


def _matches_text(text, leader, own, catalog, cut):
    """Conservative screen for printed leader/name/trait conditions, not effect simulation."""
    commander = {leader["name"], *leader["traits"]}
    units = set()
    for key, n in own.items():
        if n > int(key == cut):
            units.update([catalog[key]["name"], *catalog[key]["traits"]])
    for prefix, bracket in re.findall(r"([^，。\[\]]*)\[([^\]]+)\]", text):
        if "对方" in prefix and "己方" not in prefix:
            continue
        leader_only = (prefix.rstrip().endswith("领袖") or "领袖，" in bracket) and "领袖或" not in bracket
        allowed = commander if leader_only else units | commander
        for clause in re.findall(r"\(([^()]+)\)", bracket):
            if clause in ("含触发", "含反击"):
                continue
            if not allowed.intersection(clause.split(" 或 ")):
                return False
    return True


def _options(deck, catalog, profiles, popularity):
    leader = catalog[deck["leader"]]
    own = deck["copies"]
    traits = Counter()
    for key, n in own.items():
        for trait in catalog[key]["traits"]:
            traits[trait] += n
    pool = []
    for key, c in catalog.items():
        if key in own or c["kind"] == "leader" or not set(c["colors"]) <= set(leader["colors"]):
            continue
        if c["cost"] > leader.get("donDeckSize", 10):
            continue
        roles = list(_roles(c))
        if not roles:
            continue
        theme = max(c["traits"], key=lambda t: traits[t], default="")
        shared = traits[theme]
        compatible = bool(set(leader["traits"]) & set(c["traits"]))
        if not compatible and shared < 6 and not popularity[key]:
            continue
        incumbents = [x for x in own if catalog[x]["kind"] == c["kind"]]
        if not incumbents:
            continue
        cut = min(incumbents, key=lambda k: (abs(catalog[k]["cost"]-c["cost"]),
                  abs(catalog[k]["counter"]-c["counter"]), -own[k], k))
        old = catalog[cut]
        if not _matches_text(c["description"], leader, own, catalog, cut):
            continue
        if "己方的登场时效果无效" in leader["description"] and "登场 ·" in c["description"]:
            continue
        reason = (f"主牌已有 {shared} 张 {theme} 特征卡" if shared else
                  f"与领袖同特征" if compatible else f"牌库内另有 {popularity[key]} 套主牌使用")
        affinity = 1 + shared/50 + .2*compatible + .07*min(popularity[key], 4)
        for role, measure, effect, target in roles:
            hits = {uid: p[measure] for uid, p in profiles.items()}
            if not max(hits.values()):
                continue
            differences = []
            if c["cost"] > old["cost"]:
                differences.append(f"费用升高 {c['cost']-old['cost']}")
            if c["counter"] < old["counter"]:
                differences.append(f"印刷反击值少 {old['counter']-c['counter']}")
            if c["power"] < old["power"]:
                differences.append(f"基础力量少 {old['power']-c['power']}")
            if "blocker" in old["keywords"] and "blocker" not in c["keywords"]:
                differences.append("少一张阻挡")
            if "rush" in old["keywords"] and "rush" not in c["keywords"]:
                differences.append("少一张速攻人物")
            if not differences:
                differences.append(f"原卡从 {own[cut]} 张减为 {own[cut]-1} 张，抽到它的机会降低")
            item = dict(id=key, name=c["name"], cut=cut, role=role, original=old["description"], measure=measure,
                        reason=f"{c['cost']} 费，{effect}。{reason}。",
                        hold=f"试验位若减一张 {cut} {old['name']}，" + "，".join(differences)
                        + "。没有只换这一张的同条件胜率对照。",
                        description=c["description"])
            pool.append((affinity, hits, target, item))
    return pool


def _select(pool, weights, decks, opponent=None):
    ranked = []
    for affinity, hits, target, item in pool:
        count = hits[opponent] if opponent else sum(hits[uid] * w for uid, w in weights.items())
        if count <= 0:
            continue
        # Relative to a typical number of such cards, not a win probability.
        scale = {"解场": 20, "突破": 8, "抢攻": 10, "反击": 12, "防守": 12}
        score = affinity * count / scale[item["role"]]
        basis = (f"{decks[opponent]['name']}的主牌里有 {count} 张" if opponent else
                 f"按预期出场比例，平均每副对手主牌有 {count:.1f} 张")
        ranked.append((score, dict(item, against=basis + target + "。仅按牌表估算，未计登场率与效果条件。")))
    choices, roles, seen = [], set(), set()
    for _, entry in sorted(ranked, key=lambda x: (-x[0], x[1]["id"])):
        if entry["role"] in roles or entry["id"] in seen:
            continue
        choices.append(entry)
        roles.add(entry["role"])
        seen.add(entry["id"])
        if len(choices) == 3:
            break
    return choices


def prepare(client, decks, weights):
    catalog = client.request("cardCatalog")["cards"]
    profiles = {uid: _profile(d, catalog) for uid, d in decks.items()}
    popularity = Counter(k for d in decks.values() for k in d["copies"])
    targets = {}
    for key in popularity:
        for measure, count in _profile({"copies": {key: 1}}, catalog).items():
            if count:
                targets.setdefault(measure, []).append(key)
    distinct = {d["leader"] for d in decks.values()}
    expected = Counter()
    for uid, w in weights.items():
        expected[decks[uid]["leader"]] += w
    note = (f"默认 {len(distinct)} 个领袖等权。" if max(expected.values()) == min(expected.values()) else
            "预设出场占比靠前的有" + "、".join(f"{k} {v:.1%}" for k, v in expected.most_common(3) if v > 0) + "。")
    note += "按牌表特征筛选，已通过模拟器组牌检查。效果能否稳定发动仍需测试。可调整环境权重.json 重新计算。"
    result = {}
    for uid, deck in decks.items():
        pool = _options(deck, catalog, profiles, popularity)
        # Check each proposed 50-card list against the simulator's full deck restrictions.
        checks = {}
        for _, _, _, option in pool:
            if option["id"] not in checks:
                cards = list(Counter(deck["copies"]).elements())
                cards.remove(option["cut"])
                cards.append(option["id"])
                checks[option["id"]] = dict(op="deckCheck", deck=dict(leader=deck["leader"], cards=cards))
        valid = set()
        keys = list(checks)
        for start in range(0, len(keys), 128):
            group = keys[start:start+128]
            outcomes = client.batch([checks[k] for k in group])
            valid.update(k for k, outcome in zip(group, outcomes, strict=True) if outcome["valid"])
        pool = [option for option in pool if option[-1]["id"] in valid]
        result[uid] = dict(environment_note=note, alternatives=_select(pool, weights, decks),
                           opponents={other: _select(pool, weights, decks, other)
                                      for other in decks if other != uid})
        for group in [result[uid]["alternatives"], *result[uid]["opponents"].values()]:
            for item in group:
                item["targets"] = targets[item.pop("measure")]
    return result
