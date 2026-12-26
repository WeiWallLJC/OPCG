"""Training notes for players. Do not publish complete observations or legal move lists."""
from __future__ import annotations

from html import escape
import re


def _text(value) -> str:
    """Keep a user-supplied name or move label on one line of Markdown."""
    line = " ".join(str(value).split())
    return re.sub(r"([\\*_\[\]|\x60])", r"\\\1", escape(line, quote=False))


def _topic(move: str) -> str:
    """Group similar examples for display only. Labels come from the engine."""
    if any(part in move for part in ("反击", "阻挡", "结算攻击", "事件 +")):
        return "防守"
    if move.startswith(("保留起手", "整手重抽")):
        return "起手"
    if move.startswith("贴 "):
        return "贴咚"
    if move.startswith(("登场 ", "替换 ")):
        return "登场"
    if move.startswith("结束回合"):
        return "结束回合"
    if re.search(r"\d+ → .+ \d+", move):
        return "攻击"
    return "用牌与效果"


def _select(examples: list[dict], limit: int = 3) -> list[dict]:
    # Prefer changed first choices. Then diversify by type of move and shuffle.
    choices = [x for x in examples if x["before"] != x["after"]
               or abs(x["new_prob"] - x["old_prob"]) >= .001]
    selected = []
    topics, seeds = set(), set()

    def priority(x):
        return (x.get("accepted",True), x["before"] != x["after"], _topic(x["after"]) not in topics,
                x.get("seed") not in seeds, abs(x["new_prob"] - x["old_prob"]))

    while choices and len(selected) < limit:
        example = max(choices, key=priority)
        selected.append(example)
        topics.add(_topic(example["after"]))
        seeds.add(example.get("seed"))
        choices = [x for x in choices if (x["before"], x["after"]) !=
                   (example["before"], example["after"])]
    return selected


def _decisions(batch: int, examples: list[dict]) -> list[str]:
    selected = _select(examples)
    lines = ["## 同一局面，更新后会怎么选", ""]
    if not selected:
        note = ("保留的例子里没有首选改变，首选概率的变化也都不到 0.1 个百分点。"
                if examples else "没有保留可对照的推演局面，本轮无法列出具体改选。")
        return lines + [note, ""]
    lines += [
        f"以下比较最后一批 {batch} 局更新前后的同一局面，优先展示不同类型的改选。"
        "模型分配的概率表示偏好，实战优先选最高分。少量分支的结果不能当作真实胜率。", "",
    ]
    for x in selected:
        before, after = _text(x["before"]), _text(x["after"])
        prob = f'{x["old_prob"]:.1%} → {x["new_prob"]:.1%}'
        title = f"从「{before}」改选「{after}」" if before != after else f"仍首选「{after}」"
        lines += [f'### 第 {x["turn"]} 回合 · {title}', ""]
        context = [f'{_text(x["leader"])} 对 {_text(x["vs"])}']
        for key, label in (("life", "生命"), ("don", "可用咚"), ("hand", "手牌"), ("board", "场上人物")):
            mine, theirs = x[key]
            context.append(f"{label} {mine} 对 {theirs}")
        suggestion, played = _text(x["suggestion"]), _text(x["played"])
        choice = (f"推演推荐和当时实际选择的都是「{played}」。" if suggestion == played
                  else f"当时推演推荐「{suggestion}」，自我对局实际选择「{played}」。")
        if "tested" in x:
            a,b = map(_text,x["tested"])
            wa,wb = x["wins"]
            n = x["worlds"]
            choice = (f"这局实际选「{played}」。在同样的 {n} 组假设暗牌下，"
                      f"「{a}」赢 {wa} 局，「{b}」赢 {wb} 局。")
            if wa == wb and x.get("preference"):
                same,other = x["immediate"]
                choice += f"两手终局相同，当回合获胜分别为 {same} 局和 {other} 局。"
            elif wa == wb:
                choice += "两手打平，没有从分支得出偏好。"
            if "accepted" in x:
                choice += (f'其中 {x["recheck_worlds"]} 组为新发的复测暗牌，也支持同一方向，纳入练习。'
                           if x["accepted"] else "这组比较未采信。若首选变化，也可能来自其他练习。")
            if control := x.get("control"):
                choice += f'另用相同复测牌序对照「{_text(control["action"])}」。'
        lines += [
            "，".join(context) + "。以上均为行动方在前。", "",
            f'- 「{after}」的选择概率为 **{prob}**。',
            "- " + choice,
            f'- 推演试过 {x["different"]} 种第一步。种子 {x["seed"]}，局面编号 {x["revision"]}。', "",
        ]
    return lines


def _by_deck(data: dict) -> list[str]:
    """Compare each build with itself under the two controllers."""
    labels = data.get("eval_pairings")
    records = (data.get("eval") or {}).get("matchups")
    if not labels or not records:
        return []
    rows = {}
    first = second = 0
    for record in records:
        decks = labels[record["pair"]].split(" 对阵 ", 1)
        won = (record["leftWon"], record["rightWon"])
        first += won[record["first"]]
        second += won[1-record["first"]]
        for seat, name in enumerate(decks):
            # In the reverse leg, the opponent uses this same deck.
            row = rows.setdefault(name, [0, 0, 0])
            row[0] += 1
            row[1] += won[seat]
            row[2] += not won[1-seat]
    n = len(records)
    lines = [f"换边后，新模型先手 {first} 胜 {n-first} 负，后手 {second} 胜 {n-second} 负。", "",
             "<details><summary>逐套对照同一构筑的表现</summary>", "",
             "每一行都比较两版模型拿同一副牌、面对相同牌序时的胜场。单套场次少，不能据此给领袖排名。", "",
             "| 构筑 | 每版局数 | 新版获胜 | 对照版获胜 |", "|---|---:|---:|---:|"]
    for name, (games, current, previous) in sorted(rows.items()):
        lines.append(f"| {_text(name)} | {games} | {current} | {previous} |")
    return lines + ["", "</details>", ""]


def _comparison(data: dict) -> list[str]:
    test = data.get("eval")
    if not test or not test.get("pairs"):
        if not data.get("tests"):
            return ["尚无可用的换边对照结果，暂时不能判断模型是否变强。", ""]
        latest = data["tests"][-1]
        return [f'上次在第 {latest["games"]:,} 局做的阶段换边测试为 {latest["wins"]} 胜 '
                f'{2*latest["pairs"]-latest["wins"]} 负。正式晋级以最后一轮完整验证为准。', ""]
    ref = data["reference"]
    opponent = f"累计训练 {ref:,} 局的基准模型" if ref else "未训练的初始网络"
    if data.get("parent"):
        opponent = f'实战版 {data["parent"]}'
    wins, games = test["wins"], test["pairs"] * 2
    verdict = "达到本次晋级条件" if test["promote"] else "本次未达到晋级条件"
    if games < 40:
        verdict = "本次未满晋级所需的 40 局"
    if test.get("arena_passed") and not test.get("regression_passed"):
        verdict = "换边成绩达标，独立场面检查未通过，保留原版"
    if test["split"] == test["pairs"]:
        breakdown = f'{test["pairs"]} 组全部各赢一局，换边对照没能分出强弱。'
    else:
        breakdown = (f'{test["pairs"]} 组中，新模型两局全胜 {test["sweep"]} 组，'
                     f'各赢一局 {test["split"]} 组，两局全负 {test["swept"]} 组。')
    lines = [
        f"最近一次对阵{opponent}，新模型 **{wins} 胜 {games-wins} 负**"
        f"（{wins/games:.1%}），{verdict}。", "",
        f"每组固定洗牌种子和先手方，交换模型再打一局。{breakdown}"
        "结果只适用于此次对照，无法据此推算对真人的胜率。", "",
    ]
    if test.get("plan_per_seat"):
        lines += [f'两边每人每场最多发起 {test["plan_per_seat"]} 次推演，执行后续计划和复查另计。本轮对照共给出 '
                  f'{test["plan_compared"]:,} 次建议（含沿用前一步计划），建议改变首选 {test["plan_changed"]:,} 次。', ""]
    lines += _by_deck(data)
    tests = data.get("tests") or []
    if len(tests) > 1:
        lines += ["中途换边只看趋势，晋级只用最后一轮完整验收。", "",
                  "| 累计训练局数 | 对照版本或局数 | 换边组数 | 胜 | 负 |", "|---:|---:|---:|---:|---:|"]
        for row in tests[-5:]:
            lines.append(f'| {row["games"]:,} | {data.get("parent") or row.get("reference", "—")} | {row["pairs"]} | {row["wins"]} | '
                         f'{2*row["pairs"]-row["wins"]} |')
        lines.append("")
    return lines


def _endings(counts: dict, games: int) -> list[str]:
    if not games:
        return []
    outcomes = []
    if "win_first" in counts:
        first = counts["win_first"]
        outcomes.append(f"先手赢了 {first:,} 局，后手赢了 {games-first:,} 局")
    for key, reason in (("damage", "因一方在零生命时受到伤害而结束"), ("deckOut", "因一方牌库耗尽而判负"),
                        ("deckOutWin", "由耗尽牌库的一方依领袖规则获胜"), ("blockWin", "由阻挡触发特殊胜利")):
        n = counts.get("end_" + key)
        if n:
            outcomes.append(f"{n:,} 局{reason}")
    lines = ["本次自我对局中，" + "，".join(outcomes) + "。", ""] if outcomes else []
    audited = counts.get("terminal_audited_games", 0)
    if audited:
        lines += [
            f'从本轮第 {games-audited+1:,} 局起，已核查 {audited:,} 局。'
            f'其中 {counts.get("block_win_previews",0):,} 局出现过一旦阻挡就立刻输的局面，'
            f'{counts.get("block_win_actual",0):,} 局实际因阻挡判负。', "",
            f'规则判断影响了 {counts.get("terminal_filtered",0):,} 次选择，'
            f'其中 {counts.get("terminal_forced",0):,} 次只剩一种走法。'
            '这些单选不计作模型自主发现的打法。', ""]
        if counts.get("special_replays"):
            lines += [f'另存 {counts["special_replays"]:,} 局[特殊对局复盘](特殊对局_仅裁判/)。'
                      '记录含双方私密信息，供赛后核查。', ""]
    return lines


def _actions(counts: dict, games: int, depth: int) -> list[str]:
    lines = ["## 本次训练中双方怎么打", ""]

    def count(action):
        return counts.get("move_" + action, 0)

    if games and any(k.startswith("move_") for k in counts):
        redraw = count("mulligan")
        openings = count("keep") + redraw
        if openings:
            lines += [f"双方共做过 {openings:,} 次起手选择，整手重抽 {redraw:,} 次（{redraw/openings:.1%}）。", ""]
        lines += [
            "以下合计双方操作，包含当时只有一种合法选择的步骤。动作次数不代表攻击命中或防守成功的次数。", "",
            "| 操作 | 本次总计 | 平均每局 |", "|---|---:|---:|",
        ]
        for label, keys in (
            ("登场、替换或使用卡牌", ("play", "replace")),
            ("主动发动效果", ("activate",)),
            ("手动贴咚", ("attach",)),
            ("发起攻击", ("attack",)),
            ("使用阻挡", ("block",)),
            ("手牌交反击值", ("counter",)),
            ("使用反击事件", ("counterEvent",)),
            ("发动生命触发", ("trigger",)),
        ):
            n = sum(count(k) for k in keys)
            lines.append(f"| {label} | {n:,} | {n/games:.2f} |")
        lines.append("")
    decisions = counts.get("decisions", 0)
    if decisions:
        other = decisions - counts.get("top", 0)
        lines += [
            f"有多种合法操作的局面共 {decisions:,} 次，其中 {other:,} 次（{other/decisions:.1%}）"
            "实际选了当时模型首选以外的动作。推演和训练时的随机探索都会影响这个数字。", "",
        ]
    searched = counts.get("searched", 0)
    if searched:
        if counts.get("branches"):
            lines += [f'本批累计 {counts["covered"]:,} 个多选局面全部用于更新。抽查 {searched:,} 个局面，'
                      f'共打完 {counts["branches"]:,} 条续局。其中 {counts["unequal"]:,} 个局面分出了胜负差异，'
                      f'另一个选项赢得更多的有 {counts.get("alternative_won",0):,} 个。'
                      f'另有 {counts.get("win_now",0):,} 个局面在相同终局下分出了当回合取胜的差异。', ""]
        else:
            lines += [f'有 {searched:,} 次进行了推演，平均每次试过 {counts["tried"]/searched:.1f} 种第一步，'
                      f'最深推演到第 {depth} 步。', ""]
    if len(lines) == 2:
        lines += ["没有可汇总的操作记录。", ""]
    return lines


def _practice(data):
    plan = data.get("practice")
    if not plan:
        return []
    lines = ["## 哪些地方需要补练", "",
             f'当前轮转记录共 {plan["games"]} 局，常规对阵 {plan["regular"]} 局，'
             f'定向对阵 {plan["targeted"]} 局，优先复核易错操作 {plan["focused"]} 局。'
             f'有 {plan["fallback"]} 个补练名额因证据不足或近期已练过，计入常规对阵。', "",
             f'最近 {plan["window"]} 局中，{plan["accepted"]} 次有充分比较依据，'
             f'其中 {plan["errors"]} 次首选在推演中落后。一次输牌不会触发定向补练。', ""]
    kinds = {"attack":"攻击","activate":"发动效果","end":"结束回合","attach":"贴咚",
             "counter":"交反击","resolve":"结算攻击","play":"登场或用牌","block":"阻挡",
             "mulligan":"重抽","keep":"保留起手","search":"检索","pass":"放弃响应",
             "discardCost":"弃牌支付","counterEvent":"反击事件","decline":"放弃发动"}
    selected = []
    for group in ("leaders","matchups","decisions"):
        for x in [r for r in plan[group] if r["eligible"]][:3]:
            if group == "decisions":
                action = x["focus"].split(":",1)[1]
                label = kinds.get(action,action)
            else:
                label = x["leader"] + (" 对 " + x["vs"] if "vs" in x else "")
            selected.append(f'- {_text(label)}在 {x["error_games"]} 场里有首选落后的证据。')
    lines += selected or ["目前没有达到补练门槛的项目。"]
    return lines + [""]


def _pacing(data):
    p = data.get("pacing")
    if not p:
        return []
    c = data["counts"]
    skipped = c.get("pace_skipped", 0)
    audited = c.get("pace_audited", 0)
    lines = ["## 哪些选择可以少算一次", "",
             f'本轮有 {c.get("pace_eligible",0):,} 处简单选择进入观察，'
             f'省了 {skipped:,} 次额外长线复查。短线推演保留原深度，关键攻防仍做完整推演。', "",
             f'在最近 {p["window"]:,} 局的记录里，目前有 {p["eligible"]:,} 种构筑、对手领袖与局面组合可以抽查。'
             '新组合先做完整推演。', ""]
    if audited:
        lines += [f'在允许省算的局面中，仍做了 {audited:,} 次完整抽查，'
                  f'其中 {c.get("pace_audit_changed",0):,} 次改变了原计划。', ""]
    if veto := c.get("pace_review_veto"):
        lines += [f'赛后另有 {veto:,} 次复验发现原选择吃亏，相关局面重新积累记录。', ""]
    if not skipped:
        return lines + ["这轮没有省去任何长线复查，尚不能判断提速幅度。", ""]
    lines += [f'其中主阶段省了 {c.get("pace_skipped_main",0):,} 次，'
              f'反击阶段省了 {c.get("pace_skipped_counter",0):,} 次。', ""]
    checks = p["checks"]
    if checks:
        lines += [f'额外换边对照中，双方合计推演了 {sum(x["steps"] for x in checks):,} 步。'
                  '省去的复查有长有短，不能直接按次数折算节省时间。', ""]
    active = sum(x["active_pairs"] for x in checks)
    if active:
        wins = sum(x["active_wins"] for x in checks)
        lines += [f'用同一模型、相同发牌换边测试，共 {sum(x["pairs"] for x in checks)} 组，'
                  f'其中 {active} 组实际省过计算。只看这 {active} 组，自适应一方赢了 {wins}/{2*active} 场。'
                  '这项检查只用于发现风险，不参与模型晋级，也不能证明双方实力相同。', ""]
    else:
        lines += ["还没有实际省算的换边对照，暂时无法判断对胜负的影响。", ""]
    if resets := sum(x["reset"] for x in checks):
        lines += [f'有 {resets} 次换边对照中双负多于双胜，已恢复完整推演并重新积累记录。', ""]
    return lines


def _foresight(data):
    c = data["counts"]
    n = c.get("plan_games",0)
    if not n:
        return []
    checked = c.get("plan_checked",0)
    agreed, reversed_ = c.get("plan_confirmed",0), c.get("plan_reversed",0)
    failed = sum(c.get("plan_"+k,0) for k in ("unavailable","incompatible","no_prior","no_hypothesis"))
    continuations = c.get("tree_continuations", 0)
    lines = ["## 出手前想过哪些走法", "",
             f'从第 {data["games"]-n+1:,} 局起，{n:,} 局启用了出手前推演。'
             f'按公开领袖和已展示的牌估计构筑，给出 {c.get("plan_compared",0):,} 次建议，'
             f'共走了 {c.get("plan_branches",0):,} 条分支。{failed:,} 次因无法建立相符的假设，沿用模型判断。', ""]
    if positions := c.get("tree_positions", 0):
        depth = (f'每个局面展开的最长路线平均有 {c["tree_depth_total"]/positions:.1f} 步。'
                 if c.get("tree_depth_total") else "")
        lines += [f'在 {positions:,} 个局面尝试多步推演，额外尝试了 '
                  f'{c.get("tree_branches",0):,} 组后续分支。有 {c.get("tree_changes",0):,} 次建议换路线，'
                  f'其中可能有第一手相同、后续选择不同的情况。{depth}'
                  f'有 {c.get("tree_diverged",0):,} 组分支未到达同一选择或看到的信息不同，停止继续分叉。', ""]
    if continuations:
        lines += [f'有 {continuations:,} 次建议沿用前面已推演的后续走法，这些步骤没有重新推演。', ""]
    if checks := c.get("pressure_tested",0):
        lines += [f'对手零血时，另发暗牌复核了 {checks:,} 次进攻与收手的选择。'
                  f'其中 {c.get("pressure_supported",0):,} 次支持进攻，'
                  f'{c.get("pressure_corrected",0):,} 次纠正了原本想收手的选择。'
                  f'复核时有 {c.get("pressure_continued",0):,} 组暗牌能继续攻击，'
                  f'其中 {c.get("pressure_changed",0):,} 组需要改变原走法才能接着打。'
                  '这些次数记录了训练证据，模型能否在新局面做对还要单独检验。', ""]
    if confirmed := c.get("tree_retests",0):
        lines += [f'出手前另发暗牌核对了 {confirmed:,} 次整条走法，其中 {c.get("tree_retest_swaps",0):,} 次支持换路线。'
                  '到推演上限还没有结果的配对不计胜负。', ""]
    if controls := c.get("tree_control_tests",0):
        lines += [f'有 {controls:,} 次在第一手相同的情况下另查后续计划，'
                  f'{c.get("tree_control_verified",0):,} 次确认继续照计划走更好，'
                  f'{c.get("tree_control_opening",0):,} 次只保留第一手，其余回到原选择。', ""]
    if questions := c.get("tree_questions",0):
        lines += [f'有 {questions:,} 次改选提议在出手前证据不足。赛后单独复查了其中 '
                  f'{c.get("tree_question_tested",0):,} 次的第一步，支持改选 '
                  f'{c.get("tree_question_supported",0):,} 次，支持原选 {c.get("tree_question_rejected",0):,} 次。', ""]
    lines += [f'建议改变当前首选 {c.get("plan_changed",0):,} 次，实际采用 {c.get("plan_followed",0):,} 次。'
             f'赛后另发暗牌复核 {checked:,} 次，支持改选 {agreed:,} 次，支持原选 {reversed_:,} 次，'
             f'证据不足 {checked-agreed-reversed_:,} 次。未获复核支持的建议不作为训练答案。', ""]
    for x in sorted(reversed(data.get("plan_examples",[])),key=lambda r:r.get("verified")!="confirmed")[:2]:
        rows = x.get("alternatives", [])
        if not rows:
            continue
        # The same first action can lead to different follow-ups. Its action
        # index alone cannot identify a branch or that branch's outcomes.
        selected = (x.get("tree") or {}).get("selected")
        extension = x.get("extended") or {}
        finish = x.get("finishCheck") or {}
        if extension.get("selected"):
            # The deployment test can supersede the short tree choice.
            # Its route and its own control are recorded separately.
            selected = None
            arms = extension["alternatives"]
            arm = arms[extension["selected"]]
            cards = " → ".join(c for c in (arm.get("deploy"),arm.get("follow")) if c)
            payment = f'先弃「{_text(arm["payment"])}」，' if arm.get("payment") else ""
            lines += [f'- {_text(x["leader"])} 对 {_text(x["vs"])}，第 {x["turn"]} 回合。'
                      f'比较了 {len(arms)} 种走法。{payment}改走「{_text(cards) or "直接登场"}」后，'
                      f'首轮 {extension["worlds"]} 组里赢了 {arm["wins"]} 组，'
                      f'原路线赢了 {arms[0]["wins"]} 组。', ""]
            continue
        if isinstance(selected, int) and 0 <= selected < len(rows):
            a, b = rows[0], rows[selected]
        else:
            a, b = (next((r for r in rows if r["index"] == x[k]), None)
                    for k in ("original", "preferred"))
            if a is None or b is None:
                continue
        status = {"confirmed":"另发暗牌复核支持改选","reversed":"另发暗牌复核支持原选",
                  "unclear":"复核未分出高下"}.get(x.get("verified"),"未额外复核")
        text = (f'- {_text(x["leader"])} 对 {_text(x["vs"])}，第 {x["turn"]} 回合，'
                f'生命 {x["life"][0]} 对 {x["life"][1]}。')
        if finish.get("selected") is not None:
            n = finish["worlds"]
            text += (f'原先想「{_text(a["label"])}」，试过连续进攻后建议「{_text(b["label"])}」。'
                     f'在 {n} 组假想暗牌中都能于本回合获胜，实战仍须根据对方的应答重新判断。')
        elif x.get("continuation"):
            text += (f'当前首选「{_text(a["label"])}」，按上一步的计划建议「{_text(b["label"])}」。'
                     '这一步没有重新推演。')
        else:
            if a["index"] == b["index"]:
                text += f'第一手都是「{_text(a["label"])}」，比较原路线和另一种后续走法。'
            else:
                text += f'原先想「{_text(a["label"])}」，推演后建议「{_text(b["label"])}」。'
            text += (f'同样的 {x["worlds"]} 组暗牌下，前者 {a["wins"]} 胜 {a["losses"]} 负、{a["unfinished"]} 局未结束，'
                     f'后者 {b["wins"]} 胜 {b["losses"]} 负、{b["unfinished"]} 局未结束。')
        lines += [text + status + "。", ""]
    lines += ["未结束的走法由模型估计后续局面，不算胜局。一次改选不能证明已经学会或实战胜率提高。",""]
    return lines


def _abilities(data):
    """Describe tested first moves, not the number of effects actually resolved."""
    c = data["counts"]
    if not any(key in c for key in ("ability_compared", "ability_reserved", "deployment_reserved")):
        return []
    lines = ["## 主阶段要不要先发动效果", ""]
    followups = []
    if c.get("deployment_reserved"):
        followups = [f'单独抽查了 {c["deployment_reserved"]:,} 个效果结算局面，比较从手牌登场的不同选择。'
                     '这些局面单独计数，不算作发动效果的证据。', ""]
    total = c.get("ability_compared", 0)
    if not total:
        return lines + ["有记录的对局里还没有主动效果对照，暂时无法判断。", ""] + followups

    lines += [f"在 {total:,} 个局面中，AI 用相同的假设暗牌分别试了两种走法。"
              "每组对照里，至少有一种走法先发动领袖、人物或舞台效果。", ""]
    if data.get("config", {}).get("recheck_worlds") and "ability_accepted" in c:
        accepted = c["ability_accepted"]
        result = f"复测后采信 {accepted:,} 个局面"
        if accepted and "ability_preferred" in c:
            preferred = c["ability_preferred"]
            result += f"，其中 {preferred:,} 个支持先发动效果，{accepted-preferred:,} 个支持先做其他操作"
        result += f"。证据不足的有 {total-accepted:,} 个。"
        if "ability_leader_compared" in c and "ability_leader_accepted" in c:
            result += (f'涉及领袖效果的 {c["ability_leader_compared"]:,} 个局面中，'
                       f'采信了 {c["ability_leader_accepted"]:,} 个。')
        lines += [result, ""]
    else:
        lines += ["没有可用的独立复测结果，暂时不能判断哪一手更好。", ""]
    lines += ["这些结果只比较当时的第一步，先做其他操作后仍可能发动效果。"
              "模型有没有变强，要看独立换边对战。", ""]
    if c.get("ability_reserved"):
        note = f'上述对照中有 {c["ability_reserved"]:,} 个局面来自优先抽查，每方每局最多预留一次。'
        if c.get("ability_extra"):
            note += f'其中 {c["ability_extra"]:,} 个是为了让双方都有机会比较而追加的。'
        if c.get("ability_repeats"):
            note += f'跳过了 {c["ability_repeats"]:,} 次回到相同局面的重复选择。'
        lines += [note, ""]
    return lines + followups


def _sequences(data):
    counts = data["counts"]
    if not counts.get("sequence_links"):
        return []
    lines = ["## 连续操作里哪一步值得保留", "",
             f'这次找到了 {counts["sequence_links"]:,} 对相邻选择。先复测后一步，'
             f'其中 {counts.get("sequence_conditioned",0):,} 对找到了有证据的后续选择，'
             '再让不同开头在相同局面下都能用这一步。', "",
             f'前一步有 {counts.get("sequence_retested",0):,} 次进入独立复测，'
             f'{counts.get("sequence_reached",0):,} 次在新发牌里至少一次完整走到已验证的后续。'
             f'其中 {counts.get("sequence_verified",0):,} 次支持保留原开头，'
             f'{counts.get("sequence_opposed",0):,} 次支持换个开头。'
             '同一个回合可能包含多对相邻选择，不能把它们相加当作胜局。', ""]
    if extra := counts.get("sequence_extra"):
        lines += [f'其中有 {extra:,} 个开头本来没有被抽中，在后一步通过复测后追加了独立检查。', ""]
    for row in data.get("examples",[]):
        info = row.get("sequence")
        if not info or not row.get("accepted") or not info["complete"]:
            continue
        lines += [f'例如 {_text(row["leader"])} 对 {_text(row["vs"])} 的第 {row["turn"]} 回合，'
                  f'复测原开头「{_text(row["played"])}」时，{info["worlds"]} 组中有 '
                  f'{info["complete"]} 组走完了从「{_text(info["next_action"])}」开始的后续。'
                  f'比较全部发牌后，支持的开头是「{_text(row["suggestion"])}」。', ""]
        break
    return lines


def _discovery(data):
    """Separate how a root was sampled from the evidence obtained there."""
    c = data["counts"]
    if not data.get("config", {}).get("recheck_worlds"):
        return []
    draws = [c.get("explore_" + k, 0) for k in ("random", "kind", "confident", "followup")]
    groups = (("confident", "模型给首选至少 90% 的选择概率"),
              ("followup", "结算效果、生命触发或支付攻击费用"))
    if not sum(draws) and not any(c.get(k + "_tested") for k, _ in groups):
        return []
    lines = ["## 哪些首选经不起复测", ""]
    if tests := c.get("blindspot_tested"):
        lines += [f'在高把握选择里，按已知资源差异、防守结果或推演分歧重点抽查 {tests:,} 次，'
                  f'其中 {c.get("blindspot_rechecked",0):,} 次另发暗牌复测。'
                  f'支持原选择 {c.get("blindspot_supported",0):,} 次，'
                  f'支持改选 {c.get("blindspot_overturned",0):,} 次，'
                  f'证据不足 {c.get("blindspot_uncertain",0):,} 次。这些次数已包含在下方统计中。', ""]
        for row in data.get("examples",[]):
            if row.get("blindspot") and row.get("accepted") and row["preference"]<0:
                a,b = row["tested"]
                left,right = row["recheck_wins"]
                lines += [f'第 {row["turn"]} 回合，{_text(row["leader"])} 原本有 '
                          f'{row["top_probability"]:.1%} 的概率选「{_text(a)}」。'
                          f'{_text(row["blindspot"])}。另发 {row["recheck_worlds"]} 组暗牌后，'
                          f'原选赢 {left} 组，「{_text(b)}」赢 {right} 组。', ""]
                break
    if sum(draws):
        random, kind, confident, followup = draws
        lines += [f"在原有抽查名额中，随机抽了 {random:,} 次，按操作类型抽了 {kind:,} 次，"
                  f"优先检查模型特别偏好的首选 {confident:,} 次，优先检查后续选择 {followup:,} 次。", ""]
    if any(c.get(k + "_tested") for k, _ in groups):
        lines += ["下面按实际局面统计，包含推演和补练选中的局面。同一局面可以出现在两行。", "",
                  "| 局面 | 对照数 | 支持首选 | 支持改选 | 证据不足 |", "|---|---:|---:|---:|---:|"]
        for k, label in groups:
            n = c.get(k + "_tested", 0)
            if n:
                accepted = c.get(k + "_accepted", 0)
                wrong = c.get(k + "_overturned", 0)
                lines.append(f"| {label} | {n:,} | {accepted-wrong:,} | {wrong:,} | {n-accepted:,} |")
        lines += ["", "选择概率表示模型偏好，不能当作赢面。后续选择只比较实际走到的那一步，"
                  "例如丢哪张牌或选谁登场。复测支持改选，也不能证明整套连招最优。", ""]
    return lines


def _quality(data):
    c = data["counts"]
    if not data.get("config",{}).get("recheck_worlds"):
        return []
    lines = ["## 哪些比较值得学","",
             f'自我对局抽查 {c.get("searched",0):,} 个局面。初筛有 {c.get("no_signal",0):,} 个未分出方向，'
             f'对其余 {c.get("rechecked",0):,} 个另发暗牌复测，'
             f'采信 {c.get("accepted",0):,} 个，暂缓 {c.get("uncertain",0):,} 个。'
             f'其中有 {c.get("accepted_alternative",0):,} 个支持改用原先排在后面的操作。',""]
    if "controls" in c:
        lines += [f'有 {c["controls"]} 次两手比较通过后又对照了第三条路线。'
                  f'其中 {c.get("control_followups",0)} 次直接尝试了原本靠后才做的动作，'
                  f'共有 {c.get("control_vetoes",0)} 次没能确认原有优势，已暂缓学习。', ""]
    for case in data.get("control_examples",[]):
        trial = case["control"]
        left, right = trial["wins"]
        metric = "当回合获胜" if trial["signal"] == "immediate" else "最终获胜"
        first = _text(case["tested"][trial["proposed"]])
        third = _text(trial["action"])
        note = (f'第三条路线有 {trial["reordered"]} 次在同回合又执行原动作，不能据此断定那手多余。'
                if trial["reordered"] else "")
        lines += [f'- {case["leader"]} 对 {case["vs"]}，第 {case["turn"]} 回合。'
                  f'先「{first}」和先「{third}」各试 {trial["worlds"]} 局，'
                  f'{metric}分别为 {left} 局和 {right} 局。没有给原先占优的操作加分。{note}', ""]
    repairs = data.get("repairs") or []
    if repairs:
        accepted = sum(r["accepted"] for r in repairs)
        old = sum(r["parent_better"] for r in repairs)
        lines += [f'另外用补练专用发牌复核了 {sum(r["tried"] for r in repairs)} 处改选，'
                  f'其中 {sum(r["risks"] for r in repairs)} 处出现新的风险提示。'
                  f'复测后有 {old} 处支持原版走法，{accepted-old} 处支持候选走法。'
                  '未通过复测的选择不作训练答案。',""]
    details = data.get("alignment") or {}
    if details.get("prior_challenges"):
        x = details["prior_challenges"]
        lines += ["## 实战首选有没有改变","",
                  f'保留的练习里，采集时的首选有 {x["total"]} 次在复测中落后。'
                  f'更新后，较好一手的相对评分上升了 {x["toward"]} 次。'
                  f'真正改选这手 {x["switched"]} 次，保留原选择 {x["stayed"]} 次，'
                  f'改选没参与这次比较的第三手 {x["other"]} 次。', "",
                  "| 检查时间 | 两手中排对顺序 | 全部操作中首选较好一手 | 另选其他操作 |",
                  "|---|---:|---:|---:|"]
        for label,key in [("原实战版","parent"),("采集该局面时","prior"),("本次训练后","trained")]:
            a = details[key]
            lines.append(f'| {label} | {a["pair_win"]} | {a["top_win"]} | {a["top_other"]} |')
        lines += ["","仅统计训练中留存的比较，未试过的第三手优劣未知。",""]
        for key, group in (("confident_challenges", "原先首选概率至少 90% 的局面"),
                           ("followup_challenges", "结算效果、生命触发或支付攻击费用的局面")):
            x = details.get(key)
            if x and x["total"]:
                lines += [f'留存的练习中，有 {x["total"]:,} 个{group}经复测支持改选。'
                          f'更新后改选这手 {x["switched"]:,} 次，仍选原来那手 {x["stayed"]:,} 次，'
                          f'另选其他操作 {x["other"]:,} 次。', ""]
    exam = data.get("regression")
    if exam:
        from .regression import NAMES
        verdict = "通过" if exam["passed"] else "未通过"
        lines += ["## 旧能力有没有退步","",
                  f'另用 {exam["games"]} 局抽查 {exam["windows"]} 个场面，结果为{verdict}。'
                  '这些局面没有用于补练。以下检查推演前的实际首选。确定胜负逐个局面检查，一次失误即不通过。'
                  '网络单项最高分单独列出，其他行为每副发牌最多计一次。',"",
                  "| 情况 | 可检查数 | 原版 | 候选 | 判断 |","|---|---:|---:|---:|---|"]
        for key,x in exam["groups"].items():
            marker = ("无样本" if not x["n"] else "仅提示" if x["signalOnly"] else
                      ("有失误" if x["candidate"] else "无失误") if x.get("strict") else
                      "未见明显退步" if exam["checks"].get(key) else "退步")
            a, b = x["parent"], x["candidate"]
            if key == "multiShare":
                a, b = (f"{a:.1%}", f"{b:.1%}") if x["n"] else ("—", "—")
            lines.append(f'| {NAMES[key]} | {x["n"]} | {a} | {b} | {marker} |')
        lines += ["","对方还有血时，收手可能是为了避免给对方补牌。普通收手次数只作提示。",""]
        if "multiShare" not in exam["groups"]:
            lines += ["这次检查没有单独统计对方零血时的收手倾向。",""]
        else:
            lines += ["对方零血时，额外抽查同一批发牌里的斩杀机会。按能直接攻击领袖且战力不低于领袖的不同攻击者计数。"
                      "每副发牌每项只计一次，出现一次收手就记入该项。阻挡、反击和卡效仍可能影响结果。",""]
            share = exam["groups"]["multiShare"]
            if share["n"]:
                lines += ["把结束回合和模型最看好的那一拳放在一起，计算结束回合占两者总权重的比例。"
                          "每版取每副发牌里最高的比例再求平均。这个数字衡量出手偏好，不能当作胜率。"
                          f'在 {share["n"]} 副发牌中，候选有 {share["worse"]} 副更倾向收手，'
                          f'{share["better"]} 副更倾向进攻。',""]
            else:
                lines += ["没有足够的出手权重可供比较，无法判断多次攻击时的收手倾向。",""]
            lines += ["零血进攻各项按相同发牌配对比较。收手率或相对权重上升至少 5 个百分点，"
                      "且单侧符号检验达到 5% 显著水平，才会因此拦下晋级。少量样本未发现退步仍可能漏掉问题。",""]
    return lines


def planning_notes(counts):
    if not counts.get("live_windows") and not counts.get("distill_collected"):
        return []
    n = lambda k: counts.get(k,0)
    return ["## 推演经验有没有用到新对局里？","",
            f'比较攻击和结束回合 {n("combat_questions"):,} 次，比较吃血和交反击 {n("life_questions"):,} 次。'
            f'出手前有 {n("outlook_checks"):,} 个局面检查了后续资源，'
            f'其中试过 {n("outlook_routes"):,} 条留牌或检索后再登场的路线。'
            f'实际保留了 {n("outlook_reserved"):,} 个后续计划，重新核对了 {n("outlook_revisited"):,} 次。',"",
            f'出手前推演产生 {n("plan_estimates"):,} 条比较，赛后额外得到 {n("paired_estimates"):,} 条。'
            f'合并重复、排除冲突和已有结论后，留下 {n("distill_collected"):,} 条供尝试学习，同一手可能比较多种打法。'
            '这些记录和严格复验通过的结论分开保存。',"",
            f'尝试更新 {n("distill_attempted"):,} 批，保留 {n("distill_kept"):,} 批。'
            '每批先用较早的对局学习，再看新对局里模型是否更倾向于终局表现较好的一手。'
            '这项检查包含选择概率的变化。是否真的多赢了，要看独立对照结果。',""]


def revision_notes(counts):
    if not any(counts.get(k) for k in ("protected_choices","expert_attempted","expert_disagreements",
                                       "neighbour_checked","attribution_checked","family_recorded",
                                       "calibration_attempted","review_partial","expert_partial")):
        return []
    lines = ["## 旧打法有没有被纠正？",""]
    if counts.get("calibration_attempted"):
        lines += [f'对另发暗牌验证过、原先仍然选错的两种打法，单独校正了 {counts["calibration_attempted"]} 次。'
                  f'其中首选从复验中较差的一手转为较好的一手 {counts.get("calibration_switched",0)} 次。'
                  f'因影响其他选择或调整过多而撤回 {counts.get("calibration_rejected",0)} 批。'
                  '同一局面可跨批复习，重复复习不会增加证据。这是已练局面的结果。',""]
    if counts.get("review_partial") or counts.get("expert_partial"):
        lines += [f'普通出牌评分有 {counts.get("review_partial",0)} 批、旧评分有 '
                  f'{counts.get("expert_partial",0)} 批在复习中逐步接近复验建议，'
                  '尚未换首选。这些变化单独统计。',""]
    if counts.get("family_recorded") or counts.get("family_missing"):
        lines += [f'新增 {counts.get("family_recorded",0)} 条独立记录，其中按最终胜负验证的有 '
                  f'{counts.get("family_win",0)} 条，按能否当回合取胜验证的有 {counts.get("family_tempo",0)} 条。'
                  f'同局重复或复用发牌排除 {sum(counts.get("family_"+k,0) for k in ("duplicate","overlap"))} 条，'
                  f'同局结论冲突 {counts.get("family_conflict",0)} 次，跨局相反 {counts.get("family_opposed",0)} 次。'
                  f'来源不全或无法归类 {counts.get("family_missing",0)+counts.get("family_unclassified",0)} 条。',
                  f'胜负经验得到同类支持 {counts.get("family_reinforced_win",0)} 次，'
                  f'提前取胜经验得到同类支持 {counts.get("family_reinforced_tempo",0)} 次。'
                  f'重新检查旧选择 {counts.get("family_revisited",0)} 次。'
                  f'在累计支持的局面中，选择倾向越过单次调整目标 {counts.get("family_beyond_single",0)} 次，'
                  f'从劣手改为优手 {counts.get("family_switched",0)} 次。以上按批累计，改选不等于实战胜率提高。',""]
    if counts.get("expert_disagreements"):
        lines += [f'暂时去掉旧评分后，{counts["expert_disagreements"]} 次决策的首选发生变化。'
                  f'其中 {counts.get("expert_questions",0)} 次拿有分歧的打法做了对照。'
                  '出现分歧只代表值得查，谁打得更好还要换一批暗牌重打。']
    if counts.get("effect_questions"):
        lines += [f'另外拆开检查了 {counts["effect_questions"]} 次实战没走到的效果选择，'
                  f'其中 {counts.get("effect_confirmed",0)} 次通过复验，'
                  f'{counts.get("effect_overturned",0)} 次支持改选。'
                  f'有 {counts.get("effect_deferred",0)} 次暂缓评价前一步，以免把选错对象算成发动效果有错。']
    if counts.get("attribution_checked"):
        lines += [f'有 {counts["attribution_checked"]} 处初步结论需要换牌再验证，'
                  f'其中 {counts.get("attribution_risky",0)} 处与眼前的效果或资源开销有冲突。'
                  f'最终支持 {counts.get("attribution_confirmed",0)} 处，'
                  f'撤下 {counts.get("attribution_rejected",0)} 处。未通过的结论不用于教模型选招。']
    if counts.get("neighbour_checked"):
        lines += [f'累计检查另外 {counts["neighbour_checked"]} 个相似局面，'
                  f'在尝试更新时发现 {counts.get("neighbour_conflicts",0)} 次新出现的明显资源损失。'
                  f'有 {counts.get("bounded_conflicts",0)} 批选择倾向变化过大。'
                  f'缩小后通过 {counts.get("bounded_reduced",0)} 批，撤回 {counts.get("bounded_rejected",0)} 批。'
                  f'常规更新中有 {counts.get("bounded_switched",0)} 次首选从原比较的劣手转为优手。'
                  '按批统计，同一局面可能重复检查。']
    if counts.get("expert_attempted"):
        lines += [f'旧评分经复验后有 {counts.get("expert_kept",0)} 批修改被保留。'
                  f'单独检查旧评分时有 {counts.get("expert_switched",0)} 次改选，最终结果以整批复核为准。'
                  '同一局面在不同批次可能重复检查，只有在原本选对的复验局面仍然选对时才保留修改。',
                  f'保留的调整涉及回合安排 {counts.get("expert_turn_head",0)} 批、'
                  f'攻防 {counts.get("expert_tactics",0)} 批、资源取舍 {counts.get("expert_basics",0)} 批。'
                  '同一批可以调整多项。']
    if counts.get("protected_choices"):
        lines += [f'普通训练累计回看 {counts["protected_choices"]} 次已验证的正确首选，'
                  f'发现 {counts.get("policy_conflicts",0)} 次冲突，'
                  f'缩小更新后仍有冲突、撤回本批打法更新的有 {counts.get("policy_reverted",0)} 批。'
                  '实战胜负仍用于学习局势估值。']
    return lines + ["这些是训练中的修正记录。能不能多赢，要看独立检验。",""]


def recovery_notes(counts):
    if not counts.get("defeat_examined"):
        return []
    return ["## 败局里有没有更好的选择？","",
            f'抽查到 {counts["defeat_examined"]:,} 个两种打法都输的局面。'
            f'其中 {counts.get("defeat_reviewed",0):,} 个换了暗牌再打，'
            f'{counts.get("defeat_vetoed",0):,} 个复测中出现了赢家，撤销资源判断。',
            f'有 {counts.get("defeat_supported",0):,} 个局面在相同回合比较双方手牌、血量、咚和场面后，'
            f'仍支持其中一种打法。单独复习时有 {counts.get("defeat_switched",0):,} 次首选从较差的一手换成了这手，'
            f'有 {counts.get("defeat_lost",0):,} 次离开了原本受支持的一手。',
            f'其中，领袖有血且攻击能命中的反击窗口里，有 {counts.get("defeat_accept_hit",0):,} 次支持直接结算，'
            f'{counts.get("defeat_counter",0):,} 次支持先交反击。实际伤害还要看卡牌效果。',
            "这些选择只用于练习资源取舍。两条路线最终都输，不能算作翻盘或胜率提升。",""]


def markdown(data: dict) -> str:
    """Summarize one command, its latest update and the paired benchmark separately."""
    total = data["games"]
    games = total - data["start"]
    seconds = data["seconds"]
    duration = f"{seconds:.1f} 秒" if seconds < 60 else f"{seconds/60:.1f} 分钟"
    lines = [
        f"# 自我对局小结 · 累计 {total:,} 局", "",
        f"本次新增 {games:,} 局训练，用时 {duration}。", "",
    ]
    stats = data["counts"]
    if lesson := data.get("ruleCourse"):
        lines += [f'规则预训练先留出 {lesson["examCards"]:,} 张做独立检验，再补学至全部 {lesson["cards"]:,} 张卡。'
                  f'本批有 {stats.get("rule_positions",0):,} 个决策读到了卡面规则，'
                  f'其中 {stats.get("rule_annotated",0):,} 个还收到了裁判给出的效果条件或支付信息。'
                  '次数统计的是输入覆盖，不能表示这些操作都选对了。', ""]
    retired = sum(stats.get("stale_" + key, 0) for key in ("memory","bank","trials"))
    if retired:
        lines += [f"从复习记录中排除了 {retired:,} 条旧局面。它们曾允许在咚不足时发动效果，"
                  "现在不会再用这些局面更新模型。此前已经完成的学习仍保留。", ""]
    if stats.get("cancelled_routes"):
        lines += [f"自我对弈中有 {stats['cancelled_routes']:,} 次发动后取消并回到原局面。"
                  f"已从学习样本中排除这类操作涉及的 {stats['cancelled_samples']:,} 个选择。", ""]
    if data.get("eval_pairings"):
        lines += [f'本轮牌库有 {data["deck_count"]} 套构筑。训练安排了 {len(data["pairings"])} 种对阵，'
                  f'另留 {len(data["eval_pairings"])} 种对阵检验。训练和检验共用领袖，双方的搭配不重复。', ""]
    elif data["pairings"]:
        lines += ["训练对阵包括 " + "、".join(map(_text, data["pairings"])) + "。", ""]
    if data.get("inherited"):
        inherited = data["inherited"]
        if "sha256" in inherited:
            lines += [f'接着 {inherited["source"]} 的 {inherited["games"]:,} 局权重继续训练，'
                      f'带入 {inherited["count"]} 条比较。新增局数单独统计，换边对手为 {data["parent"]}。', ""]
        else:
            lines += [f'本次从 {data["parent"]} 起步，保留了 {inherited["source"]} 的 '
                      f'{inherited["count"]} 条分支比较供复习。',""]
    lines += _endings(data["counts"], games)
    if data.get("odds_schema"):
        c = data["counts"]
        lines += [f'能计算抽牌概率的决策有 {c.get("odds_known",0):,} 次，'
                  f'另有 {c.get("odds_unknown",0):,} 次信息不足，按未知处理。'
                  '估算时把未定位的牌视为等可能分布在未知牌库位置和未知生命区。', ""]
    if data.get("deck_schema"):
        lines += ["双方各自读取开局时自己的主牌卡号和投入张数。出牌时看不到未公开的对方构筑、暗牌和抽牌顺序。", ""]
        if data.get("parent") and data.get("config", {}).get("recheck_worlds"):
            lines += ["自对弈结束后才抽查部分决策。复测假设双方牌表已知，重新分配未知手牌、生命和牌库位置。"
                      "这些结果不能当作实战时已经推算出的胜率。", ""]
        if data.get("skipped_ambiguous"):
            lines += [f'有 {data["skipped_ambiguous"]} 条旧经验无法确定原构筑，本轮跳过。', ""]
    lines += _comparison(data)
    lines += planning_notes(data["counts"])
    lines += revision_notes(data["counts"])
    lines += recovery_notes(data["counts"])
    lines += _foresight(data)
    lines += _pacing(data)
    lines += _sequences(data)
    lines += _abilities(data)
    lines += _discovery(data)
    lines += _practice(data)
    lines += _quality(data)
    if data.get("alignment") and not data.get("config",{}).get("recheck_worlds"):
        x = data["alignment"]
        lines += ["## 在练过的局面上学到了多少","",
                  f'保留的 {x["total"]} 组比较中，模型把分支结果较好的一手排在另一手前面的次数，'
                  f'从 {x["before"]} 组变为 {x["after"]} 组。改对了 {x["gained"]} 组，'
                  f'反向变化 {x["lost"]} 组。只比较试过的两手，其他合法选择也可能排在它们前面。', "",
                  "优先比较最终赢面。每组发牌的赢家都相同时，当回合获胜只作为次要依据。"
                  "这项检查使用训练样本，能反映模型是否跟随训练信号。实战提升要看独立换边结果。",""]
    lines += _decisions(data["batch"], data["examples"])
    lines += _actions(data["counts"], games, data["depth"])
    if data.get("parent"):
        passed = total == data["target"] and not data["pending"] and (data.get("eval") or {}).get("promote")
        status = ("已通过最终换边验证，可在新对局中选择实战版 " + data["config"]["run"]
                  if passed else "本批尚未晋级，保留实战版 " + data["parent"])
        lines += ["## 牌桌使用的模型","",status+"。训练时允许探索，换边验证和实战会综合模型评分与可用的出手前推演。"
                  "同一回合反复回到相同可见局面时，改试尚未尝试的操作。",""]
    else:
        lines += ["## 和这个版本打一局", "",
                  "在「新对局」的「对手策略」里选择对应训练目录的实验模型。"
                  "牌桌使用 `policy.pt`，优先选择得分最高的操作。", ""]
    loss = data.get("loss")
    if loss:
        lines += ["<details><summary>训练指标</summary>", "",
                  f'价值损失 {loss["value_loss"]:.4f}，策略损失 {loss["policy_loss"]:.4f}，'
                  f'梯度范数 {loss["grad_norm"]:.4f}。这些数值用于检查训练过程。', "",
                  "</details>", ""]
    return "\n".join(lines)
