"""One fixed-size independent replication and controller isolation for the first turn head."""
from __future__ import annotations

import argparse
from copy import deepcopy
import json
import re
from types import SimpleNamespace

import torch

from cardlab import ROOT, Client
from drill_train import course_data, read
from learner.drill_exam import arena
from learner.model import Network
from learner.storage import exclusive, write
from learner.turn_data import collect, start_seed, TASKS
from learner.turn_exam import _play, statistics
from learner.turn_report import markdown, followup


def isolate(old, net, task):
    if old.turn_head is not None or task not in TASKS:
        raise ValueError("分开测试仅支持首次加入回合模块")
    weights = deepcopy(net.state_dict())
    # Zero the other output row. All layers before the turn module remain frozen.
    weights["turn_head.delta.2.weight"][1-TASKS.index(task)].zero_()
    return weights


def report(folder):
    def load(name):
        return json.loads((folder/name).read_text("utf-8"))
    verify = load("confirm.json") if (folder/"confirm.json").is_file() else None
    probes = {t:load(t+"-only.json")["result"] for t in TASKS if (folder/(t+"-only.json")).is_file()}
    write(folder/"回合训练报告.md",markdown(load("exam.json"))+followup(verify,probes))


def check(folder, probes, workers):
    cfg = json.loads((folder/"config.json").read_text("utf-8"))
    if not re.fullmatch(r"curriculum(?:-\d{3})?",cfg["source"]):
        raise ValueError("仅适用于第一阶段晋级后的首个回合模块")
    args = SimpleNamespace(**cfg,workers=workers,confirm=4096)
    args.pairs = 128
    src = read(folder.parent/args.source/"latest.pt")
    with Client() as c:
        _, _, exams, identity = course_data(c, src)
        if any(cfg.get(key) != value for key, value in identity.items()):
            raise ValueError("对照模型、规则或考试构筑已改变，不能混用旧复核结果")
    old, net = Network(), Network()
    old.load_state_dict(src["model"])
    net.load_state_dict(read(folder/"candidate.pt")["model"])
    if not all(torch.equal(net.state_dict()[k],v) for k,v in old.state_dict().items()):
        raise ValueError("候选更改了基础模型")
    if probes:
        for i, task in enumerate(TASKS):
            path = folder/(task+"-only.json")
            if not path.exists():
                result, detail = arena(args,exams,old.state_dict(),isolate(old,net,task),
                                       base=start_seed(args.seed,"arena")+10000*(i+1))
                write(path,dict(result=result, games=detail))
                print(task,result,flush=True)
        report(folder)
        return
    with exclusive(folder):
        path = folder/"confirm.json"
        if path.exists():
            raise ValueError("该候选的独立复核已完成")
        seen = set(read(folder/"course.pt")["seen"])
        # Exclude all observations from the first two live sets too.
        for split in ("exam","retention"):
            collect(folder,split,exams,args,seen)
        data = collect(folder,"confirm",exams,args,seen)
        print("新增独立局面",sum(map(len,data.blind.values())),flush=True)
        rows = _play(folder,[data],exams,args,old,net)
        write(folder/"confirm-blind.json",rows)
        result = statistics(rows)
        write(path,{t:result[t] for t in TASKS})
        report(folder)
        for task in TASKS:
            print(task,result[task]["total"],flush=True)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--run",default="turn-000")
    p.add_argument("--workers",type=int,default=6,choices=range(1,13))
    p.add_argument("--isolate",action="store_true")
    opts = p.parse_args()
    root = ROOT/"runs"/opts.run
    if not re.fullmatch(r"turn-\d{3}",opts.run) or root.resolve()!=root:
        p.error("任务名无效")
    torch.set_num_threads(1)
    check(root,opts.isolate,opts.workers)
