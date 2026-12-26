"""Local report written only from frozen tests. No player data in this file."""
from .basics_exam import NAMES


def percent(value):
    return f"{value:.3%}" if value>=.00001 else "<0.001%"


def report(result):
    cfg, stats = result["config"],result["stats"]
    title = "通过检查，已保留两个先前版本。" if result["passed"] else "未通过全部检查，保留原对手。"
    lines = ["# 基础决策实测","",f"{cfg['run']} 从 {cfg['parent']} 继续学习。{title}","",
             "## 完整对局","",
             "两批对局都用本次练习未使用的构筑，各自独立发牌。每组固定洗牌、先手和两边套牌，两版交换位置。","",
             "| 对手 | 胜 | 负 | 胜率 | 双胜 | 各胜一局 | 双负 | 配对单侧 p |",
             "|---|---:|---:|---:|---:|---:|---:|---:|"]
    for group,key in (("reference","reference"),("arena","parent")):
        game=result["matches"][group]
        n=game["pairs"]*2
        lines.append(f"| {cfg[key]} | {game['wins']} | {n-game['wins']} | {game['wins']/n:.1%} | "
                     f"{game['sweep']} | {game['split']} | {game['swept']} | {game['p']:.3g} |")
    lines += ["","这只是对指定模型的战绩，不能推算真人胜率。","",
              "## 同一局面下选到这些操作的概率","",
              "对每个局面把相关选择的概率相加，再按局面取平均。各类可能重叠。表中数值低通常代表少消耗资源，个别对局仍可能有特殊收益。",""]
    for split,lbl in (("exam","练过的构筑，另发新牌"),("unseen","本次练习未使用的构筑")):
        lines += [f"### {lbl}","",f"| 场景 | 局面 | {cfg['reference']} | {cfg['parent']} | 本版 |",
                  "|---|---:|---:|---:|---:|"]
        table=result["behaviour"][split]
        for k,text in NAMES.items():
            if k in table:
                row=table[k]
                lines.append(f"| {text} | {row['n']} | "+" | ".join(map(percent,row["mass"]))+" |")
        lines.append("")
    lines += ["## 学了什么，还有哪些限制","",
              f"用了 {cfg['practice']:,} 条随机合法轨迹。其中 {stats['ordered']:,} 个局面可以比较资源。"
              "每个选项的效果来自规则结算、可见卡牌和手牌组合。相同战斗结果下保留更多资源是人为设置的辅助目标。"
              "涉及可用反击事件或不能确定反击值的局面沿用原模型，不作普通反击的简化判断。","",
              "另用主阶段和选目标的续局胜负学习情境修正。假设双方构筑公开，每个选项在相同的未知牌样本上随机续打，"
              f"每批 {cfg['samples']} 个样本，超过 256 步的未决选项排除。保留全部合法操作。"
              "效果判断只覆盖可识别的简单情形，不能保证所有卡牌组合都选对。","",
              "验收只看本次练习未使用的构筑，每类至少 20 个局面。前六类平均概率不高于 2%，其余不高于 10%，"
              "相对两名对手中更好的结果最多上浮 0.5 个百分点。"
              "完整对局需在配对检验中胜过第一阶段基准，并且对起点模型赢下至少一半。"]
    failed=[NAMES.get(k,k) for k,v in result["checks"].items() if not v]
    if failed:
        lines += ["","未过项目包括"+"、".join(failed)+"。"]
    return "\n".join(lines)+"\n"
