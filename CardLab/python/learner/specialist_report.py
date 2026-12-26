"""Player-facing summary of one leader's practice and paired evaluation."""
import re


def render(report, names) -> str:
    def card(key):
        name = names.get(key, "").removeprefix(key + " ").split(" · ")[0]
        return (f"{key} {name}" if name else key).replace("|", r"\|")

    def move(label):
        return re.sub(r"(?<![A-Z0-9])[A-Z]+\d*-\d{3}(?!\d)", lambda m: card(m[0]), label)

    def score(wins, games):
        return f"{wins}/{games}（{wins / games:.1%}）" if games else "—"

    def practice(row):
        g, w, f, fw = (row[k] for k in ("games", "wins", "first", "first_wins"))
        return f"{score(w, g)} | {score(fw, f)} | {score(w-fw, g-f)} |"

    def check(row, baseline=None):
        n = row["pairs"]
        values = [score(row["before_wins"], n)]
        if baseline:
            values.append(score(baseline["before_wins"], n))
        compared = baseline or row
        values += [score(row["after_wins"], n), str(compared["gained"]), str(compared["lost"])]
        return " | ".join(values) + " |"

    leader = report["leader"]
    start = report.get("start_model") or report["parent"]
    continued = start != report["parent"]
    inherited = report.get("inherited_games", 0)
    both_from = report.get("both_from")
    if both_from is None:
        learning = "训练只学习我方的出牌选择。"
    elif both_from == 1:
        learning = "从第 1 局起，模型同时学习我方和对手的出牌选择。"
    else:
        learning = (f"前 {both_from - 1} 局只学习我方的出牌选择。"
                    f"从第 {both_from} 局起，模型同时学习双方的选择，对手的数据从这局开始累计。")
    state = {"training": "训练中", "evaluating": "独立检验中", "complete": "已完成"}
    lines = [
        f"# {card(leader)} 专项训练",
        "",
        f"{state[report['status']]} · 本轮 {report['games']}/{report['target']} 局 · "
        f"训练用时 {report['seconds']/60:.1f} 分钟 · 从 `{start}` 练到 `{report['run']}`",
        "",
    ]
    if continued:
        lines += [
            f"接续上次专项的 {inherited:,} 局，当前模型累计专项训练 **{inherited+report['games']:,} 局**。"
            "下文的训练战绩和学习记录只统计本轮。",
            "",
            f"沿用起点模型和优化器，保留此前 {report['inherited_updates']:,} 次更新的进度。"
            f"带入 {report['inherited_memory']:,} 个决策样本、{report['inherited_bank']:,} 条复验记录"
            f"和 {report['inherited_trials']:,} 条推演比较。",
            "",
        ]
    elif report.get("ledger_source"):
        lines += [f"模型从正式版开始。只沿用 `{report['ledger_source']}` 的同类经验统计，"
                  "此前的专项训练局数不计入本轮。", ""]
    lines += [
        f"我方始终是 {card(leader)}。{learning}以下胜负都从我方视角统计。",
        "",
        "## 练完后能多赢几局？",
        "",
        f"独立检验的对手始终使用正式版 `{report['parent']}`。双方关闭推演，检验期间都不更新。",
        "",
    ]
    ev = report.get("evaluation")
    if ev:
        baseline = report.get("start_evaluation")
        compared = baseline or ev
        label = "本轮起点" if baseline else "正式版"
        net = compared["after_wins"] - compared["before_wins"]
        lines += [
            f"与{label}相比，**{compared['verdict']}**。同样的 {ev['pairs']} 组开局，"
            f"{label}赢 {compared['before_wins']} 局，"
            f"训练后赢 {ev['after_wins']} 局，净变化 {net:+d} 局。",
            "",
        ]
        if baseline:
            lines += [f"正式版在同一批开局中赢 {ev['before_wins']} 局。本轮结束后相对正式版"
                      f"有 {ev['gained']} 局转胜、{ev['lost']} 局转负，{ev['verdict']}。", ""]
        elif continued:
            lines += ["缺少本轮起点的同牌序结果，无法判断相对上次专项的变化。", ""]
        lines += [
            "每组都用相同的对手、牌序和先后手，让各版本各打一局。"
            f"下表的转胜和转负均相对{label}统计。单个对阵局数少，先看总计。",
            "",
            "| 对手 | 正式版 | " + ("本轮起点 | " if baseline else "") + "训练后 | 转胜 | 转负 |",
            "|---|---:|---:|---:|---:|" + ("---:|" if baseline else ""),
            "| 总计 | " + check(ev, baseline),
        ]
        for key, row in ev["by_rival"].items():
            prior = baseline["by_rival"][key] if baseline else None
            lines.append(f"| {card(key)} | " + check(row, prior))
    else:
        lines.append("独立检验尚未出结果。训练时会试不同打法，单看训练胜率无法判断进步。")

    lines += [
        "",
        "## 训练时的战绩",
        "",
        "下表只统计训练局，按我方先后手列出胜局数和总局数。独立检验另算。",
        "",
        "| 对手 | 总战绩 | 我方先手 | 我方后手 |",
        "|---|---:|---:|---:|",
        "| 总计 | " + practice(report),
    ]
    lines.extend(f"| {card(key)} | {practice(row)}" for key, row in report["by_rival"].items())
    counts = report["counts"]
    from .summary import recovery_notes,planning_notes,revision_notes
    lines += planning_notes(counts)
    lines += revision_notes(counts)
    if details:=report.get("bank_alignment"):
        old,now,change = details["parent"],details["trained"],details["from_parent"]
        lines += ["## 关掉推演后，还能选对练过的打法吗？","",
                  f'用本轮起点和最终模型重做复习库里的 {details["total"]} 个比较，包括以前保留下来的经验。'
                  f'起点有 {old["top_win"]} 次直接选中复验支持的一手，最终模型有 {now["top_win"]} 次。'
                  f'其中 {change["improved"]} 次从较差改为较好，{change["regressed"]} 次从较好改为较差。'
                  f'最终选择两种打法以外的其他操作 {now["top_other"]} 次，优劣未知。'
                  '这些局面可能来自双方，不能用来估计新对局的胜率。',""]
    lines += recovery_notes(counts)
    other_samples = counts.get("opponent_samples", 0) if both_from is not None else 0
    other_checked = counts.get("opponent_screened", 0) if both_from is not None else 0
    other_passed = counts.get("opponent_accepted", 0) if both_from is not None else 0
    lines += [
        "",
        "## 双方各有多少选择用于学习？",
        "",
        "| 出牌方 | 操作样本数 | 比较不同打法的局面数 | 通过复验的局面数 |",
        "|---|---:|---:|---:|",
        f"| 我方 {card(leader)} | {counts.get('learner_decisions', 0)} | "
        f"{counts.get('screened', 0) - other_checked} | {counts.get('accepted', 0) - other_passed} |",
        f"| 对手合计 | {other_samples} | {other_checked} | {other_passed} |",
        "",
        "通过复验的局面也包括支持原打法的情况，不能直接用这个数字判断改了多少手。",
        "",
        "## 我方哪些出牌选择变了？",
        "",
    ]
    seen = set()
    for item in report.get("examples", []):
        if not item.get("accepted", True) or item.get("leader", leader) != leader:
            continue
        pair = item["before"], item["after"]
        if pair[0] == pair[1] or pair in seen or pair[1] != item["suggestion"]:
            continue
        seen.add(pair)
        life, don = item["life"], item["don"]
        lines.append(f"- 对阵 {card(item['vs'])}，第 {item['turn']} 回合，"
                     f"我方 {life[0]} 血、{don[0]} 个可用咚，对方 {life[1]} 血、{don[1]} 个可用咚。"
                     f"首选从「{move(pair[0])}」改为「{move(pair[1])}」。")
        if len(seen) == 4:
            break
    if seen:
        lines += ["", "这些是当批训练前后在同一局面的首选变化，方向与复验建议一致。"
                  "最终版本未必仍这样打，也不能据此断定这手能提高胜率。"]
    else:
        lines.append("本轮新对局留存的我方样例中，未记录当批改选为复验建议的情况。")
    lines += ["", "## 自己打一局", "",
              f"从主入口打开「对战与复盘」，点「刷新卡组和对手」。「对手卡组」选 {card(leader)}，"
              "「对手模型」选该领袖的「专项」版本。核对本轮局数后点「开始对战」。"]
    return "\n".join(lines) + "\n"
