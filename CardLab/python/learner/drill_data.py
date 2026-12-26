"""Generate reproducible, disjoint sets of natural decision points with bounded disk caching."""
from __future__ import annotations

from collections import Counter
from concurrent.futures import ThreadPoolExecutor
import gzip
from hashlib import sha256
import json
from pathlib import Path
import tempfile

from cardlab import Client, ROOT
from .drills import Collection


def plan(split, total, decks, samples, seed):
    # These ranges do not overlap ordinary self-play, arena, or earlier probes.
    lane = ("practice", "quiz", "exam").index(split)
    if total < 1 or total > 50000 or decks < 1:
        raise ValueError("专项轨迹局数超出范围")
    base = 2_110_000_000 + seed * 200000 + lane*50000
    if seed < 0 or seed >= 180 or base + total >= 2**31:
        raise ValueError("专项批号应在 0 到 179 之间")
    result = []
    for n, start in enumerate(range(0, total, 8)):
        result.append((n%decks, dict(seed=base+start, first=n//decks%2, count=min(8, total-start),
                                      samples=samples, salt=901+seed*3+lane)))
    return result


def pack(path, rows):
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False, suffix=".tmp") as out:
        name = Path(out.name)
        try:
            blob = json.dumps(rows, separators=(",", ":"), ensure_ascii=False).encode()
            out.write(gzip.compress(blob, compresslevel=1, mtime=0))
            out.close()
            name.replace(path)
        finally:
            out.close()
            name.unlink(missing_ok=True)


def read_windows(path, setup):
    """Verify a cached actor view against its source, never fill in hidden fields."""
    with gzip.open(path, "rt", encoding="utf-8") as stream:
        rows = json.load(stream)
    decks = setup["decks"]
    counts = [Counter(deck["cards"]) for deck in decks]
    for row in rows:
        view = row["view"]
        actor = view["actor"]
        if view["other"].get("startingDeck") is not None:
            raise ValueError("局面缓存包含对方的初始构筑")
        me = view["me"]
        if (actor not in (0, 1) or me["seat"] != actor or
                me["leader"]["id"] != decks[actor]["leader"] or me.get("startingDeck") != counts[actor]):
            raise ValueError("局面缓存与己方初始构筑不匹配")
    return rows


def materialize(folder, name, total, setups, args, *, jobs=None, op="drillWindows"):
    if jobs is None:
        jobs = plan(name, total, len(setups), args.samples, args.seed)
    dll = ROOT/"bin"/"Release"/"net8.0"/"CardLab.dll"
    identity = sha256(dll.read_bytes()+json.dumps([op, setups, jobs], sort_keys=True).encode()).hexdigest()
    cache = folder/"windows"/(name+"-"+identity[:16])
    cache.mkdir(parents=True, exist_ok=True)
    files = [cache/f"{i:05d}.json.gz" for i in range(len(jobs))]
    pending = [i for i, path in enumerate(files) if not path.exists()]
    if not pending:
        return jobs, files
    def collect(indices):
        active = set()
        with Client(timeout=180) as client:
            for i in indices:
                deck, spec = jobs[i]
                game = f"d{deck}"
                if game not in active:
                    client.new(game, 17, setup=setups[deck])
                    active.add(game)
                response = client.request(op, game=game, **spec)
                if response["games"] != spec["count"]:
                    raise RuntimeError("采集返回的局数不完整")
                pack(files[i], response["rows"])
    count = min(args.workers, len(pending))
    # Keep the pipe and the deck definitions on the same worker for the full shard.
    with ThreadPoolExecutor(max_workers=count) as pool:
        list(pool.map(collect, [pending[i::count] for i in range(count)]))
    return jobs, files


def collect_set(folder, name, total, setups, args, excluded):
    jobs, files = materialize(folder, name, total, setups, args)
    data = Collection(name)
    catalogs = [{x["id"]:x for x in setup["cards"]} for setup in setups]
    for (deck, spec), path in zip(jobs, files, strict=True):
        rows = read_windows(path, setups[deck])
        if any(not spec["seed"] <= row["seed"] < spec["seed"]+spec["count"] for row in rows):
            raise ValueError(f"样本来源不符 {path}")
        data.add(rows, deck, catalogs[deck], excluded)
    excluded.update(data.fingerprints)
    return data
