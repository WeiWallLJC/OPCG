"""Aggregate public self-play evidence independently from trainer inputs and promotion."""
from __future__ import annotations

from collections import Counter, defaultdict
from datetime import datetime
from functools import lru_cache
from pathlib import Path

from .metaarchive import ARCHIVE, compact, history, rows
from .metarating import fit

LANES = {
    "regular": ("常规自对弈", "双方使用同一批次的模型。只统计按牌库轮转的正常对局。"),
    "practice": ("专项补练", "优先安排薄弱对阵或易错操作，有选样偏差，不计入常规表现。"),
    "eval": ("阶段换边", "训练期间抽查。只观察候选和基准的差异，不计入晋级成绩。"),
    "final": ("结尾换边", "只统计每轮结束的换边验证。结尾验证与阶段抽查分开计数。"),
}


@lru_cache(maxsize=1)
def _names():
    file = Path(__file__).resolve().parents[2] / "inputs" / "review.tsv"
    if not file.exists():
        return {}
    return dict(line.split("\t")[:2] for line in file.read_text("utf-8-sig").splitlines() if "\t" in line)


def _result():
    return Counter(games=0, wins=0, first_games=0, first_wins=0, samples=0)


def _record(counter, won, first, sample):
    counter["games"] += 1
    counter["wins"] += int(won)
    counter["first_games"] += int(first)
    counter["first_wins"] += int(first and won)
    counter["samples"] += int(sample)


def _assessment(score):
    if (not score or score["effective"] < 12 or score["opponents"] < 3
            or min(score["first_effective"], score["second_effective"]) < 3
            or (score["low"] == 0 and score["high"] == 100)):
        return "待积累"
    if score["low"] > 50:
        return "偏强"
    if score["high"] < 50:
        return "偏弱"
    return "接近平均" if score["high"] - score["low"] <= 25 else "待积累"


def _trend(won, lost):
    if min(won["traced"], lost["traced"]) < 5:
        return ""
    comparisons = []
    for desc, numerator, denominator in (
            ("对手先受伤", "first_damage", "traced"), ("攻击角色占比", "board", "attacks"),
            ("自己曾到零血", "zero", "traced")):
        if min(won[denominator], lost[denominator]) >= 5:
            a, b = [r[numerator] / r[denominator] for r in (won, lost)]
            comparisons.append((abs(a-b), f"{desc}在赢局中为 {a:.0%}，输局中为 {b:.0%}。"))
    return max(comparisons)[1] + "这是伴随现象，不能据此指定打法。"


def _review(stats):
    if not stats["verified"]:
        return ""
    changes = [(stats["error_" + k], label) for k, label in (
        ("attack", "攻击"), ("guard", "防守"), ("effect", "效果"),
        ("play", "出牌"), ("attach", "贴咚"), ("other", "其他操作"))]
    n, name = max(changes)
    suffix = f"其中{name}有 {n} 次，值得复盘。" if n else ""
    return f"复测有结论的 {stats['verified']} 次选择里，原首选落败 {stats['errors']} 次。{suffix}"


class Lane:
    def __init__(self, decks):
        self.decks = decks
        self.cards = {}
        self.totals = defaultdict(_result)
        self.pairs = defaultdict(_result)
        self.actions = defaultdict(Counter)
        self.by_result = defaultdict(Counter)
        self.matches = Counter()
        self.counts = Counter()
        self.ends = Counter()

    def observe(self, pair, row, winner, candidate=None):
        training = candidate is None
        sample = candidate != 1
        first = row["first"]
        self.counts["games"] += 1
        self.counts["first"] += int(first == winner)
        self.counts["samples"] += int(sample)
        self.counts[row["kind"]] += 1
        self.counts["planning"] += int(row["plan_per_seat"] > 0)
        self.matches[(*pair, first, winner)] += 1. if training else .5
        if training:
            self.ends[row["reason"]] += 1
        for seat, uid in enumerate(pair):
            won = winner == seat
            total = self.totals[uid]
            match = self.pairs[uid, pair[1-seat]]
            for counter in (total, match):
                _record(counter, won, first == seat, sample)
                if not training:
                    role = "candidate" if seat == candidate else "reference"
                    counter[role + "_wins"] += int(won)
                    counter[role + "_games"] += 1
            if training:
                if row.get("cards") and all(row["cards"]):
                    for key in (uid, (uid, pair[1-seat])):
                        if key not in self.cards:
                            from .metacards import Cards
                            self.cards[key] = Cards(self.decks[uid]["copies"])
                        self.cards[key].add(row["cards"][seat], won)
                stats = row["sides"][seat]
                if not stats or stats.get("trace_failed"):
                    self.counts["missing_sides"] += 1
                    continue
                for dest in (self.actions[uid], self.by_result[uid, won]):
                    dest.update(stats)
                    dest["traced"] += 1
                match["verified"] += stats.get("verified", 0)
                match["errors"] += stats.get("errors", 0)

    def card_view(self, key):
        cards = self.cards[key].view() if key in self.cards else []
        for card in cards:
            card["name"] = _names().get(card["id"], "")
        return cards

    def view(self, book, lane):
        label, note = LANES[lane]
        valid = lane in ("eval", "final")
        if valid:
            note += "同一牌序由候选与基准换边各打一次，评级各计半组。"
            note += "这些对阵留出检验，未用于本轮常规训练。" if book["separate"] else "沿用训练对阵，不是留出对阵。"
        source = book["evaluation" if valid else "training"]
        possible = {tuple(sorted(p)) for p in source if p[0] != p[1]}
        coverage = {tuple(sorted(p)) for p in self.pairs if p[0] != p[1]}
        scores = fit((*key, value) for key, value in self.matches.items())
        default = dict(group=None, rating=None, low=None, high=None, effective=0, opponents=0)
        decks, insights = [], []
        for uid, meta in book["decks"].items():
            total = self.totals[uid]
            score = scores.get(uid, {})
            stats = self.actions[uid]
            won, lost = self.by_result[uid, True], self.by_result[uid, False]
            vs, notes = {}, []
            if total["games"]:
                if valid:
                    notes.append(f"同一套牌由候选操作时赢 {total['candidate_wins']}/{total['candidate_games']}，"
                                 f"由基准操作时赢 {total['reference_wins']}/{total['reference_games']}。")
                else:
                    notes.extend(filter(None, (_trend(won, lost), _review(stats))))
            for other in book["decks"]:
                if (uid, other) not in self.pairs:
                    continue
                record = self.pairs[uid, other]
                remarks = []
                if record["first_games"] in (0, record["games"]):
                    remarks.append("只有一种先后手，无法分开判断先手优势和对阵优劣。")
                if uid == other:
                    remarks.append("同构筑内战。两席均计战绩，强度模型跳过本局。")
                elif valid:
                    remarks.append(f"候选用这套赢 {record['candidate_wins']}/{record['candidate_games']}，"
                                   f"基准用这套赢 {record['reference_wins']}/{record['reference_games']}。")
                elif record["verified"]:
                    remarks.append(f"这组对阵复测有结论 {record['verified']} 次，原首选落败 {record['errors']} 次。")
                vs[other] = dict(record, notes=remarks, cards=self.card_view((uid, other)))
            if not valid:
                both = [(r["wins"]/r["games"], other) for other, r in vs.items()
                        if uid != other and r["samples"] >= 6
                        and 2 <= r["first_games"] <= r["games"] - 2]
                if both:
                    rate, other = min(both)
                    if rate < .5:
                        r = vs[other]
                        notes.append(f"可优先复盘对{book['decks'][other]['name']}的 {r['games']} 局，"
                                     f"只赢了 {r['wins']} 局。暂不认定克制。")
            cards = self.card_view(uid)
            decks.append(dict(**meta, **total, **(score if score.get("effective") else default),
                              cards=cards,
                              grade=_assessment(score), notes=notes, stats=dict(stats), vs=vs,
                              won_stats=dict(won), lost_stats=dict(lost)))
        groups = len({d["group"] for d in decks if d["group"]})
        c = self.counts
        if c["games"]:
            insights.append(f"先手赢 {c['first']}/{c['games']}（{c['first']/c['games']:.1%}）。"
                            f"其中启用出手前推演的对局共 {c['planning']} 局。")
            if groups > 1:
                insights.append(f"已交手的套牌分成 {groups} 个互不连通的分区。只在同一分区内比较强度。")
            if lane == "practice":
                insights.append(f"针对对阵补练 {c['targeted']} 局，针对操作补练 {c['focused']} 局。")
            if c["missing_sides"]:
                insights.append(f"{c['missing_sides']} 个席位没有行为记录，仅计胜负。")
            graded = [d for d in decks if d["grade"] in ("偏强", "偏弱")]
            if not graded:
                insights.append("当前证据还不足以把任何构筑评为偏强或偏弱。")
            else:
                for grade in ("偏强", "偏弱"):
                    names = [d["name"] for d in graded if d["grade"] == grade]
                    if names:
                        insights.append(f"各自在所在分区表现{grade}的有" + "、".join(names) + "。")
        return dict(id=lane, label=label, note=note, games=c["games"], samples=c["samples"],
                    coverage=len(coverage), possible=len(possible), groups=groups, counts=dict(c),
                    endings=dict(self.ends), insights=insights, decks=decks)


class Scope:
    def __init__(self, data):
        self.lanes = {key: Lane(data["decks"]) for key in LANES}
        self.runs = {}

    def update(self, data):
        run = data["run"]
        start, checked = self.runs.get(run, (0, 0))
        for item in rows(data, start):
            lane = "regular" if item["kind"] == "regular" else "practice"
            self.lanes[lane].observe(data["training"][item["pair"]], item, item["winner"])
        for check in data["checks"][checked:]:
            lane = self.lanes[check["kind"]]
            pair = data["evaluation"][check["pair"]]
            lane.observe(pair, check, 0 if check["leftWon"] else 1, 0)
            lane.observe(pair, check, 1 if check["rightWon"] else 0, 1)
        self.runs[run] = len(data["batches"]), len(data["checks"])

    def view(self, data, current):
        lanes = [lane.view(data, key) for key, lane in self.lanes.items()]
        tracked = lanes[0]["games"] + lanes[1]["games"]
        if current:
            note = f"本轮有逐局战绩 {tracked}/{data['games']} 局。早期缺失的战绩不补猜。"
        else:
            note = f"同规则、同构筑、同对阵表的 {len(self.runs)} 轮，共 {tracked} 局可追溯训练。历史 AI 版本和操作水平可能不同。"
        return dict(id="current" if current else "all", label="本轮" if current else "相同牌库历次",
                    runs=list(self.runs), note=note, lanes=lanes)


class Report:
    def __init__(self, folder, data):
        self.current, self.all = Scope(data), Scope(data)
        self.warnings = []
        self.builds, self.weights = {}, None
        seen = {data["seed"]}
        for other in history(folder, data, self.warnings):
            if other["seed"] in seen:
                self.warnings.append(f"{other['run']} 与其他任务共用种子，未重复合并。")
                continue
            # Quarantine a malformed sibling. Never expose partial stats.
            try:
                for check in other["checks"]:
                    if (check["kind"] not in ("final", "eval") or check["pair"] not in range(len(other["evaluation"]))
                            or check["first"] not in (0, 1) or not all(
                                isinstance(check[k], bool) for k in ("leftWon", "rightWon"))):
                        raise ValueError("无法匹配换边记录")
                self.all.update(other)
            except Exception as error:
                self.warnings.append(f"{other['run']} 未合并，{error}")
                # Rebuild prior valid sources if the exception arose midway through a batch.
                accepted = set(self.all.runs)
                self.all = Scope(data)
                for prior in history(folder, data, []):
                    if prior["run"] in accepted:
                        self.all.update(prior)
                continue
            seen.add(other["seed"])

    def build(self, data):
        self.current.update(data)
        self.all.update(data)
        scopes = [self.current.view(data, True), self.all.view(data, False)]
        if self.warnings:
            scopes[1]["note"] += " ".join(self.warnings)
        return dict(version=1, run=data["run"], parent=data["parent"], pool=data["pool"], rules=data["rules"],
                    games=data["games"], target=data["target"], warnings=self.warnings,
                    start=data["batches"][0]["start"] if data["batches"] else None,
                    updated=datetime.now().strftime("%Y-%m-%d %H:%M:%S"), scopes=scopes)

    def suggestions(self, output, book, payload):
        from . import metabuilds
        from cardlab import Client
        decks = book["decks"]
        if not all(sum(d["copies"].values()) == 50 for d in decks.values()):
            return
        weights = metabuilds.read_weights(output / metabuilds.WEIGHTS, decks)
        if self.weights != weights:
            with Client(timeout=60) as client:
                self.builds = metabuilds.prepare(client, decks, weights)
            self.weights = weights
        regular = payload["scopes"][1]["lanes"][0]
        payload.update(builds=metabuilds.observations(self.builds, regular, weights), weights=weights)
        for scope in payload["scopes"]:
            for lane in scope["lanes"]:
                if lane["id"] == "regular":
                    metabuilds.contextualize(lane, weights)


def publish(folder, data, report=None, *, save_archive=True):
    from .storage import write
    from .metahtml import render
    if save_archive:
        write(folder / ARCHIVE, compact(data))
    report = report or Report(folder, data)
    payload = report.build(data)
    output = folder.parent / "环境分析"
    output.mkdir(exist_ok=True)
    try:
        report.suggestions(output, data, payload)
    except Exception as error:
        warning = f"本次没有构筑备选，{error}"
        print(warning, flush=True)
        payload["warnings"] = [*payload["warnings"], warning]
        for scope in payload["scopes"]:
            scope["note"] += " " + warning
    page = render(payload)
    write(output / "环境分析.json", compact(payload))
    write(output / "环境分析.html", page)
    return report
