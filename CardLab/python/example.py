"""Random baseline for exercising the transport and indexing private replays."""
from __future__ import annotations

import argparse
import json
import multiprocessing
import random
import uuid
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

from cardlab import Client, Json, Policy, rollout

SAMPLES = {
    "blue": "蓝色研究卡组",
    "demo": "基础机制练习",
    "duel": "艾斯 vs 香克斯 · 研究构筑",
    "reverse": "香克斯 vs 艾斯 · 研究构筑",
    "ace": "艾斯 vs 香克斯 · 原构筑",
    "shanks": "香克斯 vs 艾斯 · 原构筑",
    "newgate": "白胡子 vs 香克斯 · 原构筑",
    "baji": "巴基 vs 艾斯 · 原构筑",
    "mihawk": "鹰眼 vs 路飞 · 原构筑",
    "luffy": "路飞 vs 鹰眼 · 原构筑",
    "yamato": "大和 vs 香克斯 · 原构筑",
    "rbace": "红蓝艾斯 vs 香克斯 · 原构筑",
    "sabo": "萨波 vs 香克斯 · 测试补 2 张 OP04-016",
    "st01": "ST01 路飞 vs ST02 基德",
    "st02": "ST02 基德 vs ST01 路飞",
    "st03": "ST03 克洛克达尔 vs ST04 凯多",
    "st04": "ST04 凯多 vs ST03 克洛克达尔",
    "st05": "ST05 香克斯 vs ST02 基德",
    "st06": "ST06 萨卡斯基 vs ST07 大妈",
    "st07": "ST07 大妈 vs ST06 萨卡斯基",
    "st08": "ST08 路飞 vs ST09 大和",
    "st09": "ST09 大和 vs ST08 路飞",
}


def random_policy(policy_seed: int) -> Policy:
    # Each instance sees only its seat's view. The deck seed is not a policy input.
    rng = random.Random(policy_seed)

    def policy(own_view: Json) -> tuple[str, Json]:
        actions = own_view["actions"]
        return rng.choice(actions)["key"], {"policy": "uniform-v1", "sampleProbability": 1/len(actions)}

    return policy


def play_chunk(indices: list[int], output: Path | None, sample: str) -> list[tuple[int, int, int]]:
    # Never share a pipe or Client across process boundaries.
    scores = []
    with Client() as host:
        for i in indices:
            state = host.new("match", seed=17001 + i, first=i % 2, sample=sample)
            policies = (random_policy(101 + 2*i), random_policy(202 + 2*i))
            end, trajectory = rollout(host, "match", state, policies)
            if output is not None:
                match_id = uuid.uuid4().hex
                record = {
                    "schema": "private-trajectory-v1", "match": match_id,
                    "policyIds": ["uniform-v1", "uniform-v1"],
                    "final": end, "trajectory": trajectory, "replay": host.replay("match"),
                }
                # Index a decision by (match, revision); actor can stay the same.
                with (output / f"{match_id}.private.json").open("x", encoding="utf-8") as f:
                    json.dump(record, f, ensure_ascii=False, allow_nan=False)
            host.drop("match")
            scores.append((i, end["winner"], len(trajectory)))
    return scores


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--games", type=int, default=2)
    parser.add_argument("--workers", type=int, default=1)
    parser.add_argument("--sample", choices=tuple(SAMPLES), default="demo",
                        help=" / ".join(f"{name} = {label}" for name, label in SAMPLES.items()))
    parser.add_argument("--out", type=Path, help="Opt in to saving private logs to this folder")
    args = parser.parse_args()
    if args.games < 1 or not 1 <= args.workers <= args.games:
        parser.error("Expected 1 <= workers <= games")
    if args.out is not None:
        args.out.mkdir(parents=True, exist_ok=True)
    chunks = [list(range(i, args.games, args.workers)) for i in range(args.workers)]
    if args.workers == 1:
        scores = play_chunk(chunks[0], args.out, args.sample)
    else:
        with ProcessPoolExecutor(max_workers=args.workers,
                                 mp_context=multiprocessing.get_context("spawn")) as pool:
            tasks = [pool.submit(play_chunk, chunk, args.out, args.sample) for chunk in chunks]
            scores = [row for task in tasks for row in task.result()]
    print(json.dumps({"games": len(scores), "steps": sum(row[2] for row in scores),
                      "seat0Wins": sum(row[1] == 0 for row in scores),
                      "seat1Wins": sum(row[1] == 1 for row in scores)}))


if __name__ == "__main__":
    main()
