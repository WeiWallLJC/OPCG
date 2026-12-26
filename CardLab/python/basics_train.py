"""Cross-card resource lessons, a frozen comparison and independent game tests."""
from __future__ import annotations

import argparse
from copy import deepcopy
from hashlib import sha256
import json
import re

import torch

from cardlab import Client, ROOT
from deckstore import DeckStore
from drill_train import read
from learner.basics_course import examples, fit
from learner.basics_data import PRACTICE,UNSEEN,base
from learner.features import DECK_SCHEMA, SCHEMA
from learner.opponent import Opponent
from learner.storage import exclusive, write
from train import pairings


def prepare(folder, cfg, args, train, old):
    snapshot = folder/"frozen.pt"
    net = deepcopy(old)
    if snapshot.exists():
        checkpoint = read(snapshot)
        if cfg != checkpoint["config"]:
            raise ValueError("版本、构筑或采样条件已改变，请使用新批次")
        net.load_state_dict(checkpoint["model"])
        return net,checkpoint["stats"],set(checkpoint["seen"])
    seen = set()
    resource,lessons,stats = examples(folder,args,train,old,seen)
    print("可比较局面与样本统计",stats,flush=True)
    fit(net.enable_basics(),resource,lessons,args.seed)
    write(snapshot,dict(config=cfg,model=net.state_dict(),stats=stats,seen=sorted(seen)))
    return net,stats,seen


def train(args):
    torch.set_num_threads(1)
    torch.manual_seed(base(args.seed,"practice"))
    name = f"basics-{args.seed:03d}"
    if not re.fullmatch("[a-zA-Z0-9_-]{1,48}",args.parent) or args.parent==name:
        raise ValueError("训练来源无效")
    folder = ROOT/"runs"/name
    if folder.resolve()!=folder:
        raise ValueError("训练目录异常")
    folder.mkdir(parents=True,exist_ok=True)
    with exclusive(folder):
        if (folder/"complete.json").exists() or (folder/"policy.pt").exists():
            raise ValueError("已验收的版本不会覆盖")
        with Client() as c:
            store = DeckStore()
            train_set,_,_ = pairings(c,store,PRACTICE)
            tests,_,_ = pairings(c,store,UNSEEN)
            rules = c.info()["rules"]
        src = Opponent(ROOT,args.parent)
        reference = Opponent(ROOT,args.reference)
        cfg = {k:v for k,v in vars(args).items() if k not in ("workers","practice_only")}
        digest = sha256(json.dumps([train_set,tests],sort_keys=True).encode())
        for network in (src.net,reference.net):
            for tensor in network.state_dict().values():
                digest.update(tensor.numpy().tobytes())
        cfg.update(run=name,rules=rules,digest=digest.hexdigest(),deck_schema=DECK_SCHEMA)
        print("基础决策",name,"起点",args.parent,flush=True)
        net,stats,seen = prepare(folder,cfg,args,train_set,src.net)
        policy = dict(schema=SCHEMA,model=net.state_dict(),games=src.games)
        write(folder/"candidate.pt",policy)
        print("已冻结候选",name,flush=True)
        if args.practice_only:
            return
        from learner.basics_exam import verify
        result = verify(folder,args,cfg,stats,train_set,tests,src.net,reference.net,net,seen)
        if result["passed"]:
            write(folder/"policy.pt",policy)
        write(folder/"complete.json",dict(promoted=result["passed"]))
        print("检查完成，发布",result["passed"],flush=True)


def options():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--parent",default="turn-000-preview")
    p.add_argument("--reference",default="curriculum")
    p.add_argument("--practice-only",action="store_true")
    bounds = (("workers",6,1,12),("seed",0,0,99),("practice",1280,128,5000),
              ("samples",6,1,16),("exam",384,128,4096),("pairs",128,64,1024))
    for key,default,lo,hi in bounds:
        p.add_argument("--"+key,default=default,type=int,metavar=f"{lo}..{hi}")
    args = p.parse_args()
    for key,_,lo,hi in bounds:
        if not lo<=getattr(args,key)<=hi:
            p.error(f"{key} 应在 {lo} 至 {hi} 之间")
    return args


if __name__=="__main__":
    train(options())
