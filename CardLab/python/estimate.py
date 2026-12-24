"""Attach an explicit random-policy baseline to one decision of a private replay."""
from __future__ import annotations
import argparse
import json
from pathlib import Path
from cardlab import Client
from training import _compact


def main():
    p = argparse.ArgumentParser(description="在已知构筑或给定构筑假设下，对某一步的全部候选独立做随机续局。")
    p.add_argument("log", type=Path)
    p.add_argument("--step", required=True, type=int, help="界面上的步数，从 0 开始")
    p.add_argument("--seed", required=True, type=int, help="独立的采样种子，不能复用裁判种子")
    p.add_argument("--samples", type=int, default=32)
    p.add_argument("--out", type=Path, help="另存有附注的完整私密复盘，可在网页中导入")
    group = p.add_mutually_exclusive_group(required=True)
    group.add_argument("--open-decks", action="store_true", help="此局双方构筑视为已公开")
    group.add_argument("--hypothesis", type=Path, help="自定义构筑假设，格式与引擎 setup 一致")
    args = p.parse_args()
    log = _compact(json.loads(args.log.read_text(encoding="utf-8-sig")))
    if args.seed == log["seed"]:
        p.error("请使用独立采样种子")
    if not 0 <= args.step < len(log["steps"]):
        p.error("所选帧之后没有决策")
    assumption = json.loads(args.hypothesis.read_text(encoding="utf-8-sig")) if args.hypothesis else None
    with Client(timeout=180) as client:
        end = client.load("review", log)
        state = client.undo("review", end["revision"] - args.step)
        seat = state["actor"]
        labels = {m["key"]: m["label"] for m in client.observe("review", seat)["actions"]}
        result = client.estimate("review", seat, args.step, seed=args.seed, samples=args.samples,
                                 open_decks=args.open_decks, hypothesis=assumption)
        print(f"第 {args.step} 步 · {seat+1} 号位 · 均匀随机续局，仅供检查接口")
        for row in result["estimates"]:
            row["label"] = labels[row["key"]]
            print(f"{row['label']}    {row['wins']}/{row['samples']}    "
                  f"{row['rate']:.1%}   区间 {row['lower95']:.1%} ~ {row['upper95']:.1%}")
        if args.out:
            annotations = log["steps"][args.step].setdefault("analysis", {})
            annotations["randomBaseline"] = result
            if client.load("check", log) != end:
                raise RuntimeError("附注改变了复算结果")
            with args.out.open("x", encoding="utf8") as out:
                json.dump(log, out, ensure_ascii=False, allow_nan=False, separators=(",", ":"))
            print("私密裁判档", args.out)


if __name__ == "__main__":
    main()
