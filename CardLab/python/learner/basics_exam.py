"""Behavioural rates are unconditional probability masses, not game wins."""
from __future__ import annotations

from collections import defaultdict
from hashlib import sha256
import json

import numpy as np

from .basics_course import dominate,proposals
from .basics_data import base
from .drill_exam import arena
from .model import infer
from .storage import write

NAMES = {
    "lost": "仅靠普通反击全交仍守不住却交牌",
    "safe": "已经足防仍交普通反击",
    "over": "有更省的普通反击组合仍多交",
    "blank": "支付费用发动但没有可选目标",
    "search": "普通检索可拿牌却放弃",
    "ready": "可重置咚却选择零张",
    "short": "无已识别攻击收益且当前打点不足仍宣攻",
    "pass": "留有可命中的攻击就结束回合",
    "full": "满咚可出牌或有可命中攻击就结束回合",
}


def measures(point):
    v, moves, f = point.view,point.moves,point.position.facts
    if f is None:
        return
    if f.category=="counter":
        if not f.groups.any() or f.groups.all():
            yield "safe" if f.groups.all() else "lost", [m["kind"]=="counter" for m in moves]
        else:
            _, inferior = dominate(f)
            if len(inferior):
                yield "over",np.unique(inferior)
    elif f.category=="main":
        flags = [v.get("choiceFacts",{}).get(m["key"],{}).get("emptyTargets",False) for m in moves]
        if any(flags):
            yield "blank",flags
        weak = f.resources[:,2]<0
        if weak.any():
            yield "short",weak
        end = [m["kind"]=="end" for m in moves]
        if f.actions[:,7].any():
            yield "pass",end
        if (v["me"]["activeDon"]==v["me"]["totalDon"]>=4 and
                (f.actions[:,7].any() or any(m["kind"]=="play" for m in moves))):
            yield "full",end
    elif f.category in ("search","ready"):
        gain = f.resources[:,0 if f.category=="search" else 1]
        if gain.max()>0 and gain.min()==0:
            yield f.category,gain==0


def rates(folder,args,setups,split,models,seen):
    result, batch = defaultdict(list),[]
    def flush():
        predictions = [infer(net,[p.position for p,_ in batch]) for net in models]
        for i,(_,items) in enumerate(batch):
            for category,mask in items:
                result[category].append([float(ps[i][0][mask].sum()) for ps in predictions])
        batch.clear()
    for _,point in proposals(folder,args,setups,split,seen):
        items = list(measures(point))
        if items:
            batch.append((point,items))
        if len(batch)>=64:
            flush()
    if batch:
        flush()
    return {k:dict(n=len(v),mass=np.mean(v,axis=0).tolist()) for k,v in result.items()}


def gates(tables,matches):
    # Familiar decks remain a diagnostic only. Never count those observations
    # toward the minimum required number of independent exam positions.
    checks = {}
    for k in ("lost","safe","blank","search","ready","over","full","pass","short"):
        row = tables["unseen"].get(k)
        if not row or row["n"] < 20:
            checks[k] = False
            continue
        a,b,c = row["mass"]
        # Do not require a literal improvement on an already near-zero rate.
        limit = .02 if k in ("lost","safe","blank","search","ready","over") else .10
        checks[k] = bool(c<=limit and c<=min(a,b)+.005)
    checks["reference"] = matches["reference"]["promote"]
    checks["parent"] = matches["arena"]["wins"]>=matches["arena"]["pairs"]
    return checks


def verify(folder,args,cfg,stats,train,held,old,ref,net,seen):
    models = (ref,old,net)
    tables = {}
    for split,setups in (("exam",train),("unseen",held)):
        tables[split] = rates(folder,args,setups,split,models,seen)
        print(split,tables[split],flush=True)
    write(folder/"behaviour.json",tables)
    matches = {}
    digest = sha256((folder/"frozen.pt").read_bytes()).hexdigest()
    for name,before in (("reference",ref),("arena",old)):
        path = folder/(name+".json")
        saved = json.loads(path.read_text("utf-8")) if path.is_file() else {}
        if saved.get("digest")!=digest:
            result, games = arena(args,held,before.state_dict(),net.state_dict(),base=base(args.seed,name))
            saved = dict(digest=digest,result=result,games=games)
            write(path,saved)
        matches[name] = saved["result"]
        print(name,matches[name],flush=True)
    checks = gates(tables,matches)
    result = dict(config=cfg,stats=stats,behaviour=tables,matches=matches,checks=checks,passed=all(checks.values()))
    write(folder/"evaluation.json",result)
    print("验收",checks,flush=True)
    from .basics_report import report
    write(folder/"基础决策报告.md",report(result))
    return result
