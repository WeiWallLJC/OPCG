"""Stage II. Automatic numbered batches, immutable parent and isolated tests."""
from __future__ import annotations

import argparse
from copy import deepcopy
import json
import re

import torch

from cardlab import ROOT, Client
from drill_train import course_data, read
from learner.drills import cache_prior, course_head
from learner.features import SCHEMA
from learner.model import Network
from learner.storage import exclusive, write
from learner.turn_course import learn
from learner.turn_data import collect, TASKS


def next_job(runs):
    def published(path):
        return all((path/f).is_file() for f in ("policy.pt","latest.pt"))
    source = next((p.name for p in sorted(runs.glob("curriculum*"), reverse=True)
                   if re.fullmatch(r"curriculum(-\d{3})?",p.name) and published(p)),None)
    for seed in range(200):
        folder = runs/f"turn-{seed:03d}"
        if (folder/"complete.json").is_file():
            if json.loads((folder/"complete.json").read_text("utf-8"))["promoted"]:
                if not published(folder):
                    raise ValueError("已通过的模型文件不完整，请检查 "+str(folder))
                source = folder.name
            continue
        if (folder/"config.json").is_file():
            source = json.loads((folder/"config.json").read_text("utf-8"))["source"]
        if not source or not re.fullmatch(r"(?:curriculum(?:-\d{3})?|turn-\d{3})", source):
            raise ValueError("先用 05 斩杀和防守 练出一个通过验证的专项模型")
        return source, folder.name, seed
    raise ValueError("回合训练批号已用完")


def options():
    p = argparse.ArgumentParser(description="回合进攻与防守训练，自动续接最近一次未完成的任务")
    ranges = (
        ("workers",6,1,12), ("samples",8,1,16), ("practice",1536,128,10000),
        ("quiz",384,96,5000), ("rounds",8,3,40), ("steps",90,1,500),
        ("exam",4096,32,5000), ("retention",384,32,5000), ("pairs",128,20,1024))
    for key, default, low, high in ranges:
        p.add_argument("--"+key,type=int,default=default,metavar=f"{low}..{high}")
    p.add_argument("--practice-only",action="store_true",help="保存候选模型，暂不考试")
    a = p.parse_args()
    for key, _, low, high in ranges:
        if not low <= getattr(a,key) <= high:
            p.error(f"{key} 应在 {low} 至 {high} 之间")
    return a


def previous_candidate(folder, config):
    """Continue the learning branch independently of the live opponent."""
    if config["seed"] == 0:
        return None
    previous = folder.parent/f"turn-{config['seed']-1:03d}"
    if previous.resolve()!=previous or not (previous/"complete.json").is_file():
        return None
    if json.loads((previous/"complete.json").read_text("utf-8"))["promoted"]:
        return None
    if not (previous/"config.json").is_file() or not (previous/"candidate.pt").is_file():
        return None
    other = json.loads((previous/"config.json").read_text("utf-8"))
    if any(config[k]!=other.get(k) for k in ("source","weights","rules","decks","train_definitions",
                                             "exam_decks","definitions")):
        return None
    return previous.name


def prepare(folder, args, parent, specs, config):
    checkpoint = folder/"course.pt"
    resume = read(checkpoint) if checkpoint.is_file() else None
    if resume and resume["config"] != config:
        raise ValueError("训练参数与断点不一致")
    old = Network()
    old.load_state_dict(parent["model"])
    old.eval()
    net = deepcopy(old)
    head = course_head(net,turn=True,candidate=True)
    if resume and resume.get("complete"):
        head.load_state_dict(resume["head"])
        return old, net, resume["progress"], set(resume["seen"])
    if not resume and config.get("warm"):
        previous = read(folder.parent/config["warm"]/"candidate.pt")["model"]
        head.load_state_dict({k.removeprefix("turn_head."):v for k,v in previous.items()
                              if k.startswith("turn_head.")})
        print("接着上次候选练习，考试仍对比正式模型",config["warm"],flush=True)
    parts, stats, seen = [], {}, set()
    for split in ("practice","quiz"):
        print("生成回合"+("练习" if split=="practice" else "小测"), flush=True)
        data = collect(folder,split,specs,args,seen)
        cache_prior(old,data,turn=True)
        parts.append(data)
        counts = {t:[len(data.groups[t,i]) for i in (1,2,3)] for t in TASKS}
        stats[split] = dict(counts=counts, totals=dict(data.count))
        print(split,stats[split],flush=True)
    def save(state):
        write(checkpoint,dict(config=config, **state))
    progress = dict(learn(head,*parts,args,resume,save),**stats)
    save(dict(complete=True, head=head.state_dict(), progress=progress, seen=sorted(seen)))
    return old,net,progress,seen


def start(args):
    torch.set_num_threads(1)
    args.source, args.run, args.seed = next_job(ROOT/"runs")
    torch.manual_seed(2026+args.seed)
    base, folder = (ROOT/"runs"/k for k in (args.source,args.run))
    if any(path.resolve()!=path for path in (base,folder)):
        raise ValueError("训练目录路径异常")
    folder.mkdir(parents=True,exist_ok=True)
    with exclusive(folder):
        if (folder/"complete.json").is_file():
            raise ValueError("此批已结束")
        print("回合训练",args.run,"起点",args.source,flush=True)
        settings = folder/"config.json"
        prior = json.loads(settings.read_text("utf-8")) if settings.exists() else None
        if prior:
            for key in ("practice","quiz","exam","samples","rounds","steps","pairs","retention"):
                setattr(args,key,prior[key])
            print("恢复原任务，沿用已保存的规模与参数",flush=True)
        parent = read(base/"latest.pt")
        if not any(k.startswith("tactics.") for k in parent["model"]):
            raise ValueError("需要已完成第一阶段的模型")
        with Client() as c:
            parent, specs, exams, identity = course_data(c, parent)
        config = {k:v for k,v in vars(args).items() if k not in ("workers","practice_only")}
        config.update(identity)
        if not prior or "warm" in prior:
            config["warm"] = previous_candidate(folder,config)
        if prior and config != prior:
            raise ValueError("断点与源模型、卡牌或规则不符")
        write(settings,config)
        old, net, progress, seen = prepare(folder,args,parent,specs,config)
        write(folder/"progress.json",progress)
        policy = dict(games=parent["games"],schema=SCHEMA,model=net.state_dict())
        write(folder/"candidate.pt",policy)
        print("已保存第",progress["selected"],"轮候选",flush=True)
        if not args.practice_only:
            from learner.turn_exam import final_exam
            final_exam(folder,args,parent,old,net,config,progress,seen,exams)


if __name__ == "__main__":
    start(options())
