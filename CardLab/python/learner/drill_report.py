"""Plain-language evidence for a frozen curriculum challenge."""
from .curriculum import BARS
from .drills import TASKS, TITLES, LEVELS


def _score(row, name):
    return f"{row[name]}/{row['n']}（{row[name]/row['n']:.1%}）" if row["n"] else "无样本"


def _line(label, row):
    return f"| {label} | {_score(row,'before')} | {_score(row,'after')} | {row['gained']} | {row['lost']} |"


def markdown(data):
    cfg, play, duel = data["config"], data["blind"], data["duel"]
    lines = [
        "# 斩杀与防守专项实测", "",
        f"以 {cfg['source_games']:,} 局的 {cfg['source']} 为起点。本次只学习动作之间的相对优先级。"
        "局面编码、原策略与价值网络都保持原样。", "",
        "## 在没练过的牌组上能不能打出来", "",
        "从同一真实发牌和决策位置各打一次，旧版和新版使用相同的抽样随机数，对手固定为旧版。"
        "每项每局最多抽一道，不按推演得分筛选。考试过程中不使用解题器。", "",
        "| 目标 | 训练前 | 训练后 | 原先没做到、现在做到 | 原先做到、现在没做到 |",
        "|---|---:|---:|---:|---:|",
    ]
    for t in TASKS:
        label = "本回合击败对手" if t=="lethal" else "这次攻击未让领袖受伤"
        lines.append(_line(label,play[t]["total"]))
        for life in (0,1):
            lines.append(_line(("对方" if t=="lethal" else "己方")+f"剩 {life} 张生命",play[t]["life"][life]))
    lines += [_line("当前打点足以命中时守住", play["threat"]), ""]
    for t in TASKS:
        x=play[t]["total"]
        result="通过配对检验" if x["improved"] else "未达到专项提升的验证门槛"
        lines += [f"{TITLES[t]}{result}。单侧配对检验 p = {x['p']:.3g}，未完成排除 {x['cuts']} 对。", ""]
    safe = play["safe"]
    if safe["n"]:
        lines += [f"在防御力已经高于当前攻击力的 {safe['n']} 次机会里，"
                  f"原版共交了 {safe['before_spent']} 张手牌反击或反击事件，"
                  f"新版交了 {safe['after_spent']} 张。只统计当前攻击，部分操作可能伴随其他效果。", ""]
    if "cases" in play:
        rows = play["cases"]
        lines += ["### 反击窗口细分", "",
                  "| 情况 | 样本 | 训练前 | 训练后 |", "|---|---:|---:|---:|"]
        for k, label, paid in [
            ("single0", "零生命，单张普通反击够守，最终守住", False),
            ("multi", "只能靠组合普通反击守住，最终守住", False),
            ("safe", "原本已经守住，仍然交牌", True),
            ("insufficient", "只有普通反击，全部交出仍不够却交牌", True)]:
            e = rows[k]
            suffix = "_paid" if paid else ""
            lines.append(f"| {label} | {e['n']} | {e['before'+suffix]} | {e['after'+suffix]} |")
        lines += ["", "前两行越高越好，后两行越低越好。按行动前可见打点和反击值分组。"
                  "这里每次攻击最多计一次，已进入反击窗口才计入。样本小的行只说明本次表现。", ""]
    lines += ["## 换边打完整对局", "",
        f"每组用同一批发牌和先手，双方交换位置。新版对原版取得 **{duel['wins']} 胜 "
        f"{2*duel['pairs']-duel['wins']} 负**，胜率 {duel['wins']/(2*duel['pairs']):.1%}。"
        f"{duel['sweep']} 组双胜，{duel['split']} 组各赢一场，{duel['swept']} 组双负。"
        f"单侧配对检验 p = {duel['p']:.3g}。", "",
        ("通过所有门槛，已另存为实验模型 "+cfg["run"]+"，旧模型保留。" if data["promoted"] else
         "未达到全部晋级条件，原模型继续保留，专项候选仅供复核。"), "",
        "两项各需至少 100 道有效实打且无截断，单侧配对检验各需 p ≤ 0.025。"
        "整局换边需至少 20 组并通过 p ≤ 0.05 的单侧检验。只对结果不同的配对检验，不能推算对真人的胜率。", "",
        "## 从简单到复杂", "",
        "分级小测检查模型能否把推演结果较好的选择排在前面。"
        "下面的百分比是操作排序一致率，不能当成实战胜率。难度按可见局面分档，具体题目难度有重叠。", "",
        "| 专项 | 题型 | 练习题 | 升级门槛 | 陌生卡组排序变化 | 实打前 | 实打后 |",
        "|---|---|---:|---:|---:|---:|---:|"]
    progress = data["progress"]
    for t in TASKS:
        for i in range(3):
            k=f"{t}-{i+1}"
            g=data["grades"][k]
            mark=f"{g['before']:.1%} → {g['after']:.1%}" if g["n"] else "无数据"
            live=play[t]["levels"][i]
            lines.append(f"| {TITLES[t]} {i+1} | {LEVELS[t][i]} | {progress['practice']['counts'][k]} | "
                         f"{BARS[t][i]:.0%} | {mark} | {_score(live,'before')} | {_score(live,'after')} |")
    lines += ["","| 轮次 | 斩杀 | 防守 |","|---:|---|---|"]
    for stage in progress["stages"]:
        def cell(task):
            level=min(stage["levels"][task],3)
            q=stage["scores"][task+"-"+str(level)]
            dest=stage["next"][task]
            outcome="通过" if dest==4 else ("回练第 "+str(dest)+" 级" if dest<level else ("继续练" if dest==level else "升至第 "+str(dest)+" 级"))
            return f"{level} 级 {q.get('after',0):.1%}，{outcome}"
        lines.append(f"| {stage['step']} | {cell('lethal')} | {cell('defense')} |")
    lines += ["", "通过新一级时同时复测前面各级。低于门槛会回到最先失守的一级，过关后仍穿插复习。", "",
        "## 题目从哪里来", "",
        f"模拟器按合法操作随机打出 {cfg['practice']:,} 条练习轨迹、{cfg['quiz']:,} 条小测轨迹和 {cfg['exam']:,} 条考试轨迹。"
        "同一原局不会跨组，完全重复的模型输入会被过滤。抽取决策次数不计为完整自对弈训练场数。", "",
        "练习和小测使用 "+"、".join(cfg["train_names"])+"。", "",
        "考试使用 "+"、".join(cfg["exam_names"])+"。同名卡和相同机制可能跨构筑复用。", "",
        f"每道题按决策方可见信息另外抽取 {cfg['samples']} 组未知牌，假定构筑公开。"
        "对抗搜索有步数限制，不把未决分支直接算作失败。斩杀还比较相同暗牌、相同随机数下本回合的实际续局结果，"
        "这些续局使用随机合法操作，有抽样噪声，不能证明必杀。防守先看能否守下当前攻击，相同结果偏向少交牌、反击值和咚。", "",
        "专项仅覆盖被攻击的领袖还剩零或一张生命的特定窗口。防守专项不评价主动接血换取手牌是否更有利。"
        "出题、难度和评价目标由程序指定，具体选哪一手由模型根据结算结果学习。", "",
        "在「对战和复盘」中导入复盘目录内同编号的 before 和 after 文件。"
        "这是首次结果不同的前后对照，可能是进步也可能是退步。裁判视角包含暗牌，勿直接公开。", ""]
    return "\n".join(lines)
