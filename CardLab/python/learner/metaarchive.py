"""Private training ledger. Only aggregate reports may leave this analysis layer."""
from __future__ import annotations

import base64
from collections import Counter
import hashlib
from io import BytesIO
import json
from pathlib import Path
import zlib

VERSION = 1
ARCHIVE = "环境经验.json"
KEYS = ("definitions", "eval_definitions", "rules", "decks", "eval_decks")


def compact(obj):
    return json.dumps(obj, ensure_ascii=False, sort_keys=True, separators=(",", ":"), allow_nan=False)


def digest(obj):
    return hashlib.sha256(compact(obj).encode()).hexdigest()


def pool_id(state):
    return digest({key: state.get(key) for key in KEYS})


def create(run, identity, setups, exam, previous=None):
    from deckstore import PRESETS
    pool = pool_id(identity)
    if previous is not None:
        if (previous.get("version"), previous.get("pool"), previous.get("run"), previous.get("seed")) != (
                VERSION, pool, run, identity["seed"]):
            raise ValueError("存档中的环境版本、构筑或任务不一致")
        return previous
    decks = {}

    def index(items):
        pairs = []
        for setup in items:
            pair = []
            for side in setup["decks"]:
                leader = side["leader"]
                # Copy counts matter. List order and deck display name do not.
                uid = leader + "-" + digest(sorted(side["cards"]))[:12]
                if uid not in decks:
                    name = PRESETS.get("meta-" + leader.lower(), leader).split(" · ")[0]
                    decks[uid] = dict(id=uid, name=name, leader=leader, copies=dict(Counter(side["cards"])))
                pair.append(uid)
            pairs.append(pair)
        return pairs

    training = index(setups)
    evaluation = index(exam)
    for deck in decks.values():
        if sum(other["leader"] == deck["leader"] for other in decks.values()) > 1:
            deck["name"] += " · " + deck["id"][-6:]
    return dict(version=VERSION, run=run, seed=identity["seed"], pool=pool, rules=identity["rules"],
                parent=identity.get("parent"), from_candidate=identity.get("from_candidate"),
                decks=decks, training=training, evaluation=evaluation, separate="eval_decks" in identity,
                batches=[])


def capture(book, total, games, plan, kinds, ordered_seeds, budget):
    """Read only completed games, never rollouts, revisits or hypothetical decisions."""
    finished = {game.seed: game for game in games}
    batch = []
    for offset, (seed, (pair, first, focus), kind) in enumerate(zip(ordered_seeds, plan, kinds, strict=True), 1):
        g = finished[seed]
        if g.first != first or g.final["winner"] not in (0, 1) or g.candidate is not None:
            raise ValueError("环境记录的场次、先手或胜者不一致")
        batch.append(dict(number=total + offset, at=total, pair=pair, seed=seed, kind=kind, focus=focus,
                          first=first, winner=g.final["winner"], steps=g.final["revision"],
                          turn=g.final.get("turn"), reason=g.final["reason"], sides=g.meta_sides,
                          cards=getattr(g, "meta_cards", None),
                          plan_per_seat=budget))
    if book["batches"] and book["batches"][-1]["end"] > total:
        raise ValueError("环境批次重复")
    data = base64.b64encode(zlib.compress(compact(batch).encode(), level=3)).decode("ascii")
    book["batches"].append(dict(start=total + 1, end=total + len(batch), data=data))


def rows(book, offset=0):
    last = book["batches"][offset - 1]["end"] if offset else 0
    for block in book["batches"][offset:]:
        items = json.loads(zlib.decompress(base64.b64decode(block["data"], validate=True)))
        if block["start"] <= last or len(items) != block["end"] - block["start"] + 1:
            raise ValueError("环境批次存在重叠或缺失")
        for i, item in enumerate(items, block["start"]):
            if (item["number"] != i or item["kind"] not in ("regular", "focused", "targeted")
                    or item["winner"] not in (0, 1) or item["first"] not in (0, 1)
                    or not 0 <= item["pair"] < len(book["training"]) or len(item["sides"]) != 2):
                raise ValueError("逐局环境记录无效")
            yield item
        last = block["end"]


def project(book, games, target, tests):
    # tests already contains the most recent report.eval. Do not count it twice.
    checks, seen = [], set()
    for test in tests:
        for pair in test.get("matchups", []):
            if pair["seed"] in seen:
                continue
            seen.add(pair["seed"])
            if (not 0 <= pair["pair"] < len(book["evaluation"]) or pair["first"] not in (0, 1)
                    or not all(isinstance(pair[k], bool) for k in ("leftWon", "rightWon"))):
                raise ValueError("换边验证缺少席位或结果")
            checks.append(dict(at=test["games"], kind="final" if test.get("final", test["games"] == target) else "eval",
                               pair=pair["pair"], seed=pair["seed"], first=pair["first"],
                               leftWon=pair["leftWon"], rightWon=pair["rightWon"],
                               plan_per_seat=test.get("plan_per_seat", 0), reference=test.get("reference", 0)))
    return dict(book, games=games, target=target, checks=checks)


def read_state(path):
    import torch
    # Release the file immediately. The trainer may replace it during deserialization.
    return torch.load(BytesIO(path.read_bytes()), map_location="cpu", weights_only=True)


def from_state(folder, state, template=None):
    """Import only recorded paired tests when a legacy snapshot has no training ledger."""
    book = state.get("environment")
    if book is None:
        if template is None or pool_id(state) != template["pool"]:
            return None
        book = {**template, "run": folder.name, "seed": state["seed"], "batches": [],
                "parent": state.get("parent"), "from_candidate": state.get("from_candidate")}
    if (book["pool"] != pool_id(state) or book["seed"] != state["seed"]
            or book["run"] != folder.name or book["version"] != VERSION):
        raise ValueError("环境记录与训练档不匹配")
    return project(book, state["games"], state["target"], state.get("tests", []))


def history(folder: Path, template, warnings):
    """Load compatible siblings once, not all snapshots at every training step."""
    for other in sorted(folder.parent.iterdir()):
        if other == folder or other.is_symlink() or not other.is_dir():
            continue
        archive = other / ARCHIVE
        latest = other / "latest.pt"
        try:
            if archive.is_file() and (not latest.exists() or archive.stat().st_mtime_ns >= latest.stat().st_mtime_ns):
                data = json.loads(archive.read_text("utf-8"))
                if data["pool"] != template["pool"]:
                    continue
                if data["run"] != other.name or data["version"] != VERSION:
                    raise ValueError("档案标识不一致")
            elif latest.is_file():
                metrics_file = other / "metrics.json"
                metrics = json.loads(metrics_file.read_text("utf-8")) if metrics_file.exists() else {}
                if not archive.exists() and metrics and not metrics.get("environment") and (
                        not any(t.get("matchups") for t in metrics.get("tests", []))
                        or (template["separate"] and metrics.get("deck_count") != len(template["decks"]))):
                    continue
                data = from_state(other, read_state(latest), template)
                if data is None or data["pool"] != template["pool"]:
                    continue
            else:
                continue
            if (data["training"] != template["training"] or data["evaluation"] != template["evaluation"]
                    or data["seed"] == template["seed"]):
                warnings.append(f"{other.name} 的对阵表不一致或与本轮共用种子，已略过。")
                continue
            yield data
        except Exception as exc:
            warnings.append(f"{other.name} 无法读取，已略过。{exc}")
