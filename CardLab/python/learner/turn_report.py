"""A player-readable, conservative explanation of each completed run."""
from .turn_data import NAMES, TASKS


def _line(title, item):
    def arm(key):
        return f"{item[key]}/{item['n']}（{item[key]/item['n']:.1%}）" if item["n"] else "无样本"
    return f"| {title} | {arm('before')} | {arm('after')} | {item['gained']} | {item['lost']} | {item['cuts']} |"


def markdown(data):
    cfg, duel, report, progress = (data[k] for k in ("config","duel","blind","progress"))
    n, won = duel["pairs"]*2, duel["wins"]
    decision = ("已通过全部验证，保留原版并发布新版。" if data["promoted"] else
                "未通过全部验证，保留候选供复核，正式对手保持原版。")
    lines = ["# 回合进攻与防守训练", "",
             f"原版为 {cfg['source']}，候选为 {cfg['run']}。{decision}", "",
             "## 交换座位打完整对局", "",
             f"每组固定发牌、构筑和先手，交换双方使用的模型。新版取得 **{won} 胜 {n-won} 负**，胜率 {won/n:.1%}。"
             f"{duel['sweep']} 组双胜，{duel['split']} 组各赢一场，{duel['swept']} 组双负。"
             f"配对单侧 p = {duel['p']:.3g}。这只反映对原版的表现。", "",
             "## 如果只换一个回合，最终能不能多赢", "",
             "对相同起手、相同牌序、相同决策点分别续打。只有受测一方在当前回合的余下时间可使用候选，"
             "下回合起双方都用原版。每个原局每项最多抽一次，表中的得失按最终胜负统计。", "",
             "| 起点 | 原版赢 | 新版赢 | 负转胜 | 胜转负 | 未完成 |",
             "|---|---:|---:|---:|---:|---:|"]
    for task in TASKS:
        r = report[task]
        lines.append(_line(NAMES[task],r["total"]))
        for i in (1,2,3):
            label = ("对方 " if task=="offense" else "己方 ")+str(i)+(" 血及以上" if i==3 else " 血")
            lines.append(_line(label,r["life"][str(i)]))
    lines += ["","## 实际打法变化",""]
    for task in TASKS:
        r = report[task]
        a, b, total = r["before"], r["after"], r["total"]
        verdict = "达到提升门槛" if total["improved"] else "尚不能确认有提升"
        lines += [f"### {NAMES[task]}", "",
                  f"{total['n']} 对局面中有 {r['changed']} 对改变了出牌。{verdict}，配对单侧 p = {total['p']:.3g}。", ""]
        if task == "offense":
            lines += [f"从抽取的时点到该回合结束，攻击对面领袖的次数合计从 {a['leader_attacks']} 变为 {b['leader_attacks']}，"
                      f"给咚操作从 {a['attaches']} 次变为 {b['attaches']} 次，"
                      f"当回合直接获胜从 {a['turn_success']} 次变为 {b['turn_success']} 次。",""]
        else:
            lines += [f"第一刀实际掉血从 {a['accepted']} 次变为 {b['accepted']} 次，"
                      f"该回合余下时间用掉的反击牌合计从 {a['spent']} 张变为 {b['spent']} 张，"
                      f"使用阻挡从 {a['blocks']} 次变为 {b['blocks']} 次，"
                      f"撑过本回合从 {a['turn_success']} 次变为 {b['turn_success']} 次。"
                      "掉血可能是守不住，不能由此推断主动接血的意图。",""]
        case = r.get("example")
        if case and case.get("first_change") is not None:
            result = "胜转负" if case["before"] else "负转胜"
            lines += [f"一例{result}的复盘，局号 {case['seed']}，第 {case['revision']+case['first_change']} 步首次分歧。"
                      f"原版选择「{case['before_change_label']}」，新版选择「{case['after_change_label']}」。"
                      "后续操作也可能变化，单例不能证明这一步最优。",
                      f"[原版复盘](复盘/{case['before_replay']}) · [新版复盘](复盘/{case['after_replay']})",""]
    lines += ["## 第一阶段复测","",
              "| 原任务 | 原版达成 | 新版达成 | 新增 | 失去 | 未完成 |",
              "|---|---:|---:|---:|---:|---:|"]
    for task,label in (("lethal","在本回合斩杀"),("defense","本次攻击领袖未受伤")):
        r = report[task]
        lines += [_line(label,r["total"]),_line("其中零生命",r["life"]["0"])]
    if cfg.get("warm"):
        lines += ["",f"这批从 {cfg['warm']} 的回合模块继续学习。原版对照未变。"]
    lines += ["","## 如何训练和验证","",
              f"练习来自 {cfg['practice']:,} 条模拟轨迹，小测来自另 {cfg['quiz']:,} 条。"
              f"每个操作复用相同的 {cfg['samples']} 组未知牌和随机续局条件，假设双方牌表公开。"
              "后续操作从合法选项中均匀抽取，胜负带有噪声。每次推演最多 256 步，未结束的操作排除。"
              "只根据打到终局的胜负学习，没有为接血或打脸设奖励。","",
              "| 练习 | 基础 | 进阶 | 复杂 |", "|---|---:|---:|---:|"]
    for task in TASKS:
        counts = progress["practice"]["counts"][task]
        lines.append(f"| {NAMES[task]} | " + " | ".join(map(str,counts))+" |")
    stats = progress["practice"]["totals"]
    lines += ["",f"共模拟 {stats['trials']:,} 个练习分支，其中 {stats['cuts']:,} 个未结束。"
              f"由简单到复杂，保留复习，按独立小测选择第 {progress['selected']} 轮。小测只用于选模型。","",
              "训练使用"+"、".join(cfg["train_names"])+"。","",
              "回合盲测和第一阶段复测分别使用独立发牌，构筑为"+"、".join(cfg["exam_names"])+"。"
              "起点来自随机合法对局，可能与真人常见局面分布不同。完整对局使用考试构筑，另行洗牌。","",
              "两项回合考试分别至少 100 对有效样本、无截断且配对单侧 p ≤ 0.025。"
              "两项第一阶段复测分别至少 100 对、无截断、达成率下降不超过 2 个百分点，零生命至少 30 对且不能丢掉原有成功样本。"
              "整局换边至少 20 组，配对单侧 p ≤ 0.05。所有条件都满足才发布。","",
              "在对战和复盘里导入同编号的前后两份文件即可对比。裁判复盘包含暗牌，请勿公开。"]
    return "\n".join(lines)+"\n"


def followup(confirm, probes):
    lines = ["", "## 扩大复核与分开测试", "",
             "模型保持冻结。以下测试在初次成绩出来后追加，单独列出，不合并计分，也不改变晋级结果。", ""]
    if probes:
        lines += ["把另一项的分数增量清零，单独测这项在整场对局里能带来多少变化。"
                  "两次各用新的发牌，均与原版换边对打。","",
                  "| 全程启用 | 胜负 | 胜率 | 双胜 | 各赢一局 | 双负 | 配对单侧 p |",
                  "|---|---:|---:|---:|---:|---:|---:|"]
        for task, r in probes.items():
            n = r["pairs"]*2
            lines.append(f"| 仅{NAMES[task]} | {r['wins']} 胜 {n-r['wins']} 负 | {r['wins']/n:.1%} | "
                         f"{r['sweep']} | {r['split']} | {r['swept']} | {r['p']:.3g} |")
        lines.append("")
    if confirm:
        lines += ["用 4,096 条新轨迹复核只换一个回合的表现。每项每条轨迹最多计一次，得失按最终胜负计算。", "",
                  "| 起点 | 原版赢 | 新版赢 | 负转胜 | 胜转负 | 未完成 |",
                  "|---|---:|---:|---:|---:|---:|"]
        for task in TASKS:
            lines.append(_line(NAMES[task],confirm[task]["total"]))
            for n in (1,2,3):
                owner = "对方" if task == "offense" else "己方"
                lines.append(_line(f"{owner} {n} 血"+("及以上" if n==3 else ""),confirm[task]["life"][str(n)]))
        for task in TASKS:
            r = confirm[task]
            a, b, total = r["before"], r["after"], r["total"]
            meaning = ("当回合斩杀","turn_success") if task=="offense" else ("第一刀实际掉血","accepted")
            label, key = meaning
            direction = "有提升证据" if total["improved"] else "未能确认提升"
            lines += ["",f"{NAMES[task]}改变了 {r['changed']} 对局面的打法，{label}从 {a[key]} 次变为 {b[key]} 次。"
                      f"按最终胜负看，{direction}，配对单侧 p = {total['p']:.3g}。"]
            if task == "offense":
                lines += ["",f"对领袖宣攻从 {a['leader_attacks']:,} 次变为 {b['leader_attacks']:,} 次，"
                          f"贴咚从 {a['attaches']:,} 次变为 {b['attaches']:,} 次。"]
            else:
                lines += ["",f"交反击从 {a['spent']:,} 张变为 {b['spent']:,} 张，阻挡从 {a['blocks']} 次变为 {b['blocks']} 次，"
                          f"活过本回合从 {a['turn_success']:,} 次变为 {b['turn_success']:,} 次。"]
            one = r["life"]["1"]
            if one["n"]:
                diff = total["after"] - total["before"] - one["after"] + one["before"]
                lines += ["",f"一血局面最终净胜场变化为 {one['after']-one['before']:+d}，两血及以上为 {diff:+d}。"
                          "按血量细分仅用于观察，不单独判定晋级。"]
            case = r.get("example")
            if case and case.get("first_change") is not None:
                lines += ["",f"局号 {case['seed']}，局面编号 {case['revision']+case['first_change']}。"
                          f"原版「{case['before_change_label']}」，新版「{case['after_change_label']}」。"
                          f"最终{'由负转胜' if case['after'] else '由胜转负'}。",
                          f"[原版复盘](复盘/{case['before_replay']}) · [新版复盘](复盘/{case['after_replay']})"]
        lines += ["","以上是实打观察。不能据此断言多打领袖、少贴咚或少接血在任何局面都更好。"]
    return "\n".join(lines)+"\n"
