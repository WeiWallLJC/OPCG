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
from deckstore import DRILL_PRACTICE, DeckStore


def playable(client: Client, store: DeckStore) -> dict[str, str]:
    return {d["id"]: d["name"] for d in store.list(client)["decks"] if d["valid"]}


def random_policy(policy_seed: int) -> Policy:
    # Each instance sees only its seat's view. The deck seed is not a policy input.
    rng = random.Random(policy_seed)

    def policy(own_view: Json) -> tuple[str, Json]:
        actions = own_view["actions"]
        return rng.choice(actions)["key"], {"policy": "uniform-v1", "sampleProbability": 1/len(actions)}

    return policy


def play_chunk(indices: list[int], output: Path | None, setup: Json) -> list[tuple[int, int, int]]:
    # Never share a pipe or Client across process boundaries.
    scores = []
    with Client() as host:
        for i in indices:
            state = host.new("match", seed=17001 + i, first=i % 2, setup=setup)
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
    parser.add_argument("--list-decks", action="store_true", help="列出能对战的热门套牌和自建套牌")
    parser.add_argument("--sample", default=DRILL_PRACTICE.split(",")[0], metavar="A:B",
                        help="两副套牌的 ID，以英文冒号分隔。可用 --list-decks 查看")
    parser.add_argument("--out", type=Path, help="Opt in to saving private logs to this folder")
    args = parser.parse_args()
    if args.games < 1 or not 1 <= args.workers <= args.games:
        parser.error("Expected 1 <= workers <= games")
    with Client() as host:
        store = DeckStore()
        decks = playable(host, store)
        if args.list_decks:
            for key, name in decks.items():
                print(key, name)
            return
        pair = args.sample.split(":")
        if len(pair) != 2 or any(k not in decks for k in pair):
            parser.error("请用 --list-decks 核对两个可用的卡组 ID")
        setup = store.setup(host, *pair)
    if args.out is not None:
        args.out.mkdir(parents=True, exist_ok=True)
    chunks = [list(range(i, args.games, args.workers)) for i in range(args.workers)]
    if args.workers == 1:
        scores = play_chunk(chunks[0], args.out, setup)
    else:
        with ProcessPoolExecutor(max_workers=args.workers,
                                 mp_context=multiprocessing.get_context("spawn")) as pool:
            tasks = [pool.submit(play_chunk, chunk, args.out, setup) for chunk in chunks]
            scores = [row for task in tasks for row in task.result()]
    print(json.dumps({"games": len(scores), "steps": sum(row[2] for row in scores),
                      "seat0Wins": sum(row[1] == 0 for row in scores),
                      "seat1Wins": sum(row[1] == 1 for row in scores)}))


if __name__ == "__main__":
    main()
