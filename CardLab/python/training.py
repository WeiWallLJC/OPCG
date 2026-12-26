"""可信裁判端的逐手导出器。先编译，再在 CardLab 目录执行

python -B python/training.py game.private.json --out steps.jsonl

整份数据集含双方分时视角，只能在可信训练端使用。策略输入只能用当前
obs。nextObs 始终属于本步座位，outcome 是本步座位最终胜负（+1 / -1）。
同一开局的所有分支按 group 共用 split，勿再随机按行切分训练与验证。
selected 是操作类别和目标的下标。若该操作需要咚，donIds 另存实际编号。
可通过 cardlab.don_combinations(obs["actions"][selected]) 枚举同动作的可选支付。
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import uuid
from collections.abc import Iterable
from pathlib import Path

from cardlab import Client, Json, ProtocolError, _don_ids


def _digest(value: object) -> str:
    encoded = json.dumps(value, ensure_ascii=False, allow_nan=False, sort_keys=True,
                         separators=(",", ":")).encode()
    return hashlib.sha256(encoded).hexdigest()


def _episode(log: Json) -> str:
    # Preserve legacy identities byte-for-byte when no decision has DON data.
    steps = [[s["key"], s["donIds"]] if s.get("donIds") else s["key"] for s in log["steps"]]
    return _digest(["episode-v1", log["initial"], steps])


def _compact(record: Json) -> Json:
    if isinstance(record, dict) and (record.get("schema") == "private-trajectory-v1" or
            (record.get("schema") == "cardlab.journal.v1" and record.get("audience") == "judge")):
        record = record.get("replay")
    required = {"schema", "rules", "setup", "first", "seed", "source", "initial", "steps"}
    if not isinstance(record, dict) or not required.issubset(record) or not isinstance(record["steps"], list):
        raise ValueError("需要裁判端完整的 compact replay，公开复盘不含重建信息")
    for i, step in enumerate(record["steps"]):
        if (not isinstance(step, dict) or step.get("revision") != i or
                step.get("seat") not in (0, 1) or not {"key", "check"}.issubset(step)):
            raise ValueError(f"第 {i} 步记录不完整")
    return record


def _policy(entry: Json) -> Json:
    # Analysis is untrusted commentary, not covered by the engine state checks.
    # Only opt in for logs produced by your own policy. Never copy raw notes.
    notes = entry.get("analysis") or {}
    result = {}
    if "policy" in notes:
        policy = notes["policy"]
        if not isinstance(policy, str) or not re.fullmatch(r"[A-Za-z0-9_.-]{1,80}", policy):
            raise ValueError("policy 必须是简短的模型版本号")
        result["policy"] = policy
    if "sampleProbability" in notes:
        p = notes["sampleProbability"]
        if type(p) not in (int, float) or not 0 < p <= 1:
            raise ValueError("sampleProbability 应在 (0, 1] 内")
        result["sampleProbability"] = p
    return result


def _view(frame: Json, seat: int, revision: int) -> Json:
    v = frame["view"]
    if (v["seat"] != seat or v["revision"] != revision or
            v["me"]["seat"] != seat or v["other"]["seat"] != 1 - seat or
            {"privateState", "replay", "analysis", "seed", "setup", "check"}.intersection(v) or
            {"hand", "viewed", "startingDeck"}.intersection(v["other"]) or
            any(e["audience"] not in (-1, seat) for e in v["events"]) or
            bool(v["actions"]) != (v["actor"] == seat)):
        raise ProtocolError("座位视角或可见范围异常")
    return v


def transitions(client: Client, record: Json, *, keep_policy: bool = False) -> list[Json]:
    """Verify a complete replay before returning any labeled decisions."""
    log = _compact(record)
    name = "export_" + uuid.uuid4().hex
    final = client.load(name, log)  # Replays every legal action and verifies each check.
    try:
        if final["winner"] not in (0, 1) or final["actor"] != -1:
            raise ValueError("未结束的对局不能产生胜负标签")
        steps = log["steps"]
        # Request seat projections, never the judge's omniscient frames.
        frames = [client.journal(name, f"p{s}")["frames"] for s in (0, 1)]
        if final["revision"] != len(steps) or any(len(f) != len(steps) + 1 for f in frames):
            raise ProtocolError("复算帧数不匹配")
    finally:
        client.drop(name)

    # Opaque lineage is for splitting only. It never goes into a seat view.
    group = _digest(["opening-v1", log["rules"], log["first"], log["seed"], log["setup"]["decks"]])
    episode = _episode(log)
    split = "valid" if int(group[:8], 16) % 10 == 0 else "train"
    rows = []
    for i, entry in enumerate(steps):
        seat, key = entry["seat"], entry["key"]
        obs = _view(frames[seat][i], seat, i)
        after = _view(frames[seat][i + 1], seat, i + 1)
        legal = [m["key"] for m in obs["actions"]]
        done = i + 1 == len(steps)
        expected_actor = -1 if done else steps[i + 1]["seat"]
        if (obs["actor"] != seat or len(set(legal)) != len(legal) or key not in legal or
                after["actor"] != expected_actor or after["winner"] != (final["winner"] if done else -1)):
            raise ProtocolError(f"第 {i} 步行动或结果不符")
        row = dict(schema="cardlab.transition.v1", rules=log["rules"], episode=episode, group=group,
                   split=split, step=i, seat=seat, obs=obs, legal=legal, selected=legal.index(key),
                   key=key, nextObs=after, nextActor=after["actor"], done=done,
                   outcome=1 if seat == final["winner"] else -1)
        payment = obs["actions"][row["selected"]].get("don")
        if entry.get("donIds") is not None:
            ids = _don_ids(entry["donIds"])
            if (not payment or len(ids) != payment["count"]
                    or not set(ids).issubset(payment["eligible"])):
                raise ProtocolError(f"第 {i} 步的咚编号与可支付列表不符")
            row["donIds"] = ids
        elif payment and log["rules"] not in ("lab-rules-1", "lab-rules-2"):
            raise ProtocolError(f"第 {i} 步缺少实际咚编号")
        if keep_policy:
            row.update(_policy(entry))
        rows.append(row)
    return rows


def write_jsonl(client: Client, records: Iterable[Json], output: Path | str, *, keep_policy: bool = False) -> int:
    """Write one row per action, refusing to overwrite an existing dataset."""
    dest = Path(output)
    count = 0
    stream = dest.open("x", encoding="utf-8", newline="\n")
    try:
        with stream:
            for record in records:
                for row in transitions(client, record, keep_policy=keep_policy):
                    stream.write(json.dumps(row, ensure_ascii=False, allow_nan=False, separators=(",", ":")) + "\n")
                    count += 1
            if count == 0:
                raise ValueError("没有可用对局")
    except BaseException:
        dest.unlink(missing_ok=True)
        raise
    return count


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inputs", nargs="+", type=Path, help="裁判端对局 JSON")
    parser.add_argument("--out", required=True, type=Path, help="新建 JSONL 文件")
    parser.add_argument("--keep-policy", action="store_true", help="保留可信策略附注中的 policy 和 sampleProbability")
    args = parser.parse_args()
    with Client() as client:
        records = (json.loads(p.read_text(encoding="utf-8-sig")) for p in args.inputs)
        count = write_jsonl(client, records, args.out, keep_policy=args.keep_policy)
    print(f"通过复算 {len(args.inputs)} 局，已导出 {count} 步")


if __name__ == "__main__":
    main()
