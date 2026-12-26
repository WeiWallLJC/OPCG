"""Reproducible decision sampling. Test trajectories are generated without scores."""
from __future__ import annotations

from deckstore import DRILL_EXAM as UNSEEN, DRILL_PRACTICE as PRACTICE
from .drill_data import materialize, read_windows

SPLITS = ("practice","exam","unseen","reference","arena")


def base(seed,split):
    if not 0 <= seed < 100:
        raise ValueError("基础课批号超出范围")
    return 2_100_000_000 + 100000*seed + SPLITS.index(split)*20000


def windows(folder, args, setups, split):
    offset = base(args.seed,split)
    total = args.practice if split == "practice" else args.exam
    if not 1 <= total <= 10000:
        raise ValueError("本批轨迹数量超出范围")
    jobs = [(i%len(setups),dict(seed=offset+j,first=(i//len(setups))%2,count=min(8,total-j),
             samples=args.samples if split=="practice" else 1, salt=2407+args.seed,score=split=="practice"))
             for i,j in enumerate(range(0,total,8))]
    return materialize(folder,split,total,setups,args,jobs=jobs,op="basicsWindows")


def rows(folder,args,setups,split):
    catalogs = [{c["id"]:c for c in setup["cards"]} for setup in setups]
    jobs, paths = windows(folder,args,setups,split)
    for (idx, req), path in zip(jobs,paths,strict=True):
        for row in read_windows(path, setups[idx]):
            if not req["seed"] <= row["seed"] < req["seed"]+req["count"]:
                raise ValueError("局面不属于指定的样本批次")
            if split != "practice" and row.get("score") is not None:
                raise ValueError("考试不能带入推演成绩")
            yield row,catalogs[idx]
