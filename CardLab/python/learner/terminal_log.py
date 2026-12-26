"""Post-game evidence for unusual endings. Nothing here enters a policy or checkpoint."""
from __future__ import annotations

import hashlib
import json


def _seats(view):
    """Stable seat order even as the active player changes."""
    a, b = view["me"], view["other"]
    return (a, b) if a["seat"] == 0 else (b, a)


def _battle(view):
    b = view.get("battle")
    if not b:
        return None
    units = {u["uid"]: u["id"] for side in _seats(view)
             for u in (side["leader"], *side["board"])}
    return dict(b, attackerCard=units.get(b["attacker"]), targetCard=units.get(b["target"]))


def _choice(point, index, scores, greedy, final):
    v = point.view
    facts = v.get("choiceFacts") or {}
    allowed = {m["key"] for m in point.moves}
    legal = []
    for m in v["actions"]:
        fact = facts.get(m["key"], {})
        legal.append(dict(key=m["key"], label=m["label"], kind=m["kind"],
                          considered=m["key"] in allowed,
                          terminalOutcome=fact.get("terminalOutcome"),
                          forcedOutcome=fact.get("forcedOutcome"), forcedReason=fact.get("forcedReason"),
                          terminalReason=fact.get("terminalReason")))
    considered = []
    for j, m in enumerate(point.moves):
        entry = dict(key=m["key"], label=m["label"], donIds=m.get("donIds"))
        if scores is not None:
            prior, target, weights = scores
            entry.update(policy=float(prior[j]), target=float(target[j]),
                         sampleProbability=float(j == index) if greedy else float(weights[j]))
        considered.append(entry)
    row = dict(turn=v["turn"], revision=v["revision"], seat=v["actor"], phase=v["phase"],
               life=[s["life"] for s in _seats(v)], battle=_battle(v),
               legal=legal, considered=considered, chosen=index,
               policyTop=int(scores[0].argmax()) if scores is not None else None,
               selection=("greedy" if greedy else "sampled") if scores is not None else
                         ("ruleOnly" if any(not a["considered"] for a in legal) else "onlyMove"),
               endedGame=final is not None)
    if final is not None:
        row.update(actualReason=final["reason"], actualWinner=final["winner"])
    if v["phase"] in ("block", "counter") and v.get("battle"):
        # Arithmetic in the acting player's own current view. Passing a block
        # may trigger effects, so this must not be reported as guaranteed survival.
        me, b = v["me"], v["battle"]
        counters = me["handCounters"]
        row["ordinaryCounter"] = dict(seat=me["seat"], values=counters, total=sum(counters),
            activeDon=me["activeDon"], targetIsLeader=me["leader"]["uid"] == b["target"],
            exceedsAtShownPower=b["defensePower"] + sum(counters) > b["attackPower"],
            note="仅按当前力量和手牌普通反击值计算，未计事件、后续效果或能否实际使用。")
    return row


class TerminalTrace:
    """Keep only life changes and special choices. Export only when a real game ends."""

    def __init__(self):
        self.life = []
        self.decisions = []
        self.previews = set()

    def record(self, client, point, after, index, scores, *, greedy=False):
        before = point.view
        facts = before.get("choiceFacts")
        special = False
        if facts:
            for fact in facts.values():
                reason = fact.get("terminalReason")
                if reason and reason != "damage" and fact.get("terminalOutcome") in (-1, 1):
                    special = True
                    self.previews.add(reason)
        final = after if after["actor"] == -1 else None
        if final is not None:
            if after["reason"] == "damage" and not self.previews:
                return None
            # The compact result intentionally omits both seats. Ask only after
            # a selected game has ended; no judge view goes back into play.
            after = client.observe(point.game, -1)
        if before["phase"] != "mulligan" or after["phase"] != "mulligan":
            a, b = _seats(after)
            if not self.life or self.life[-1]["life"] != [a["life"], b["life"]]:
                self.life.append(dict(revision=after["revision"], turn=after["turn"],
                    life=[a["life"], b["life"]], action=point.moves[index]["label"],
                    seat=before["actor"], battle=_battle(before),
                    events=[e["text"] for e in after.get("events", ()) if e.get("audience", -1) == -1]))
        if special or final is not None:
            self.decisions.append(_choice(point, index, scores, greedy, final))
        if final is not None:
            return dict(schema="cardlab.terminal-audit.v1", audience="judge",
                        leaders=[s["leader"]["id"] for s in _seats(after)],
                        lifeHistory=self.life, previewReasons=sorted(self.previews),
                        decisions=self.decisions, result=dict(reason=final["reason"],
                            winner=final["winner"], revision=final["revision"], turn=final["turn"]),
                        note="仅供赛后裁判复盘。领袖和生命按座位 0、1 排列。备选的终局标记以行动方为准。"
                             "首选和实选为 considered 中从 0 开始的序号，只有一个可选动作时未查询模型。")


def archive(folder, number, game, counts):
    """One private, append-only directory per distinct completed training game."""
    from .storage import write

    audit = game.terminal_audit
    if game.candidate is not None or audit is None:
        return
    reason = game.final["reason"]
    counts["special_actual"] += int(reason != "damage")
    counts["block_win_actual"] += int(reason == "blockWin")
    counts["special_previews"] += int(bool(audit["previewReasons"]))
    counts["block_win_previews"] += int("blockWin" in audit["previewReasons"])
    report = dict(audit, game=number, seed=game.seed, first=game.first, replay="复盘.json")
    try:
        if game.log is None:
            raise ValueError("缺少完整裁判复盘")
        raw = json.dumps([game.log, report], sort_keys=True, ensure_ascii=False, allow_nan=False)
        digest = hashlib.sha256(raw.encode()).hexdigest()[:16]
        path = folder / "特殊对局_仅裁判" / f"第{number:07d}局-{game.seed}-{digest}"
        if path.resolve() != path.absolute():
            raise ValueError("请勿使用目录链接")
        path.mkdir(parents=True, exist_ok=True)
        for name, data in (("复盘.json", game.log), ("核查.json", report)):
            dest = path / name
            if dest.resolve() != dest.absolute():
                raise ValueError("请勿使用文件链接")
            # An interrupted batch can be replayed before the next snapshot.
            if not dest.exists():
                write(dest, data)
            elif json.loads(dest.read_text("utf-8")) != data:
                raise ValueError(f"已有同名文件内容不同，已保留原文件 {dest}")
    except (OSError, TypeError, ValueError) as exc:
        print(f"第 {number} 局的特殊对局存档未完成，训练继续。{exc}", flush=True)
        return
    counts["special_replays"] += 1
