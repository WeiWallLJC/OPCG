"""Read the latest saved self-play status without loading a network or a checkpoint."""
from __future__ import annotations

import json
from pathlib import Path
import re

from learner.opponent import latest_verified


def _file(path):
    try:
        return path.is_file() and path.resolve(strict=True) == path.absolute()
    except (OSError, RuntimeError):
        return False


def _read(path):
    if _file(path):
        try:
            return json.loads(path.read_text(encoding="utf-8-sig"))
        except (OSError, ValueError, RecursionError):
            pass
    return None


def _number(n):
    return n if type(n) is int and n >= 0 else None


def _result(report, games, target):
    if report.get("pending"):
        return "等待验证结果"
    if not target or games != target:
        return "进度已保存" if games else "等待首批结果"
    # The last evaluation can be an earlier checkpoint. Older first runs do
    # not have a final flag, but their checkpoint still has to match this total.
    tests = report.get("tests")
    if isinstance(tests, list) and tests:
        last = tests[-1]
        if (not isinstance(last, dict) or last.get("final") is False
                or last.get("games", games) != games):
            return "已保存"
    result = report.get("eval")
    if isinstance(result, dict):
        pairs, wins = _number(result.get("pairs")), _number(result.get("wins"))
        if pairs and wins is not None and wins <= 2 * pairs:
            return f"{wins:,} 胜 {2*pairs-wins:,} 负 · {wins / (2 * pairs):.1%}"
    return "已保存"


def snapshot(root: Path) -> dict:
    """Verified release and latest job are independent, including after a failed promotion."""
    root = root.resolve()
    data = dict(model=latest_verified(root) or "暂无实战版",
                progress="暂无自对弈记录", result="等待训练", summary=None)
    runs = root / "runs"
    try:
        jobs = sorted((p for p in runs.iterdir() if re.fullmatch(r"learn-[0-9]{1,42}", p.name)),
                      key=lambda p: int(p.name[6:]), reverse=True)
    except OSError:
        return data
    for folder in [*jobs, runs / "first"]:
        report = _read(folder / "metrics.json")
        if not isinstance(report, dict):
            report = _read(folder / "complete.json")
        if not isinstance(report, dict):
            report = {}
        games, target = _number(report.get("games")), _number(report.get("target"))
        if not target:
            args = _read(folder / "job.json")
            if isinstance(args, list):
                target = next((int(s[8:]) for s in args if isinstance(s, str)
                               and re.fullmatch(r"--until=[0-9]{1,12}", s)), None)
        if games is None and not target:
            continue
        if games is None and _file(folder / "latest.pt"):
            progress = "进度暂不可用"
        elif target:
            progress = f"{games or 0:,} / {target:,} 局"
        else:
            progress = f"{games:,} 局"
        summary = folder / "训练总结.md"
        data.update(progress=f"{folder.name} · {progress}",
                    result=_result(report, games, target),
                    summary=summary if _file(summary) else None)
        break
    return data
