"""Blind transfer checks. Prepare legal variants before scoring any policy.

Only the fixed specialist's reviewed examples may train the correction.
The engine re-deals by permuting cards of the same list, then replays the
legal prefix. The policy never sees the judge replay or the hidden deck.
"""
from argparse import ArgumentParser
from collections import Counter
from concurrent.futures import ProcessPoolExecutor
from copy import deepcopy
from hashlib import sha256
import json
import re

import torch

from cardlab import ROOT, Client, BatchError
from learner.drills import fingerprint
from learner.experience import arm_index, choice_index, restore_comparisons
from learner.model import Network, infer
from learner.search import Point, advance_history
from learner.storage import unpack, write
from recover_specialist_scenes import _evidence, _same_inputs
from transfer_rollouts import run_pairs

FOLDER = ROOT/"obj"/"transfer_inputs"


def _model(saved):
    model = Network()
    model.load_state_dict(saved["model"])
    model.eval()
    if model.calibration is not None:
        raise ValueError("对照模型应为校正前的冻结版本")
    return model


def _load(source):
    if not re.fullmatch(r"specialist-[a-z]+[0-9]+-[0-9]{3}-[0-9]{3,42}",source):
        raise ValueError("需要专项编号")
    path = ROOT/"runs"/source/"checkpoint.pt"
    data = torch.load(path,map_location="cpu",weights_only=True,mmap=True)
    if data["identity"]["run"]!=source or data["report"]["status"]!="complete":
        raise ValueError("需要已完成的同一份专项")
    return data


def _log(seed):
    return json.loads((FOLDER/f"{seed}.json").read_text("utf-8"))


def _move(step,game="probe",full=False):
    return dict(op="act" if full else "step",game=game,key=step["key"],
                seat=step["seat"],revision=step["revision"],compact=True,
                **({"donIds":step["donIds"]} if "donIds" in step else {}))


def _replay(client,log,revision,catalog,swap=None,full=True):
    setup = log["setup"]
    if swap is not None:
        setup = dict(setup,decks=deepcopy(setup["decks"]))
        for seat,left,right in ([swap] if isinstance(swap[0],int) else swap):
            cards = setup["decks"][seat]["cards"]
            cards[left],cards[right] = cards[right],cards[left]
    client.new("probe",log["seed"],log["first"],setup)
    decision = dict(op="decision",game="probe",compact=True)
    steps = [_move(s,full=full) for s in log["steps"][:revision]]
    if not full:
        return client.batch([*steps,decision])[-1]
    views = client.batch([decision,*steps])
    history = ([],[])
    for view in views[:-1]:
        history = advance_history(history,view)
    return Point.make("probe",views[-1],history,catalog)


def _same_public(root,view):
    # Every other visible part of the table must agree. The actor's new
    # legal set and card effects are computed afresh, never copied.
    def public(v):
        return {k:v.get(k) for k in ("actor","phase","turn","turnOwner","revision",
                                        "extraTurns","other","battle","pending")}
    def me(v):
        return {k:t for k,t in v["me"].items() if k not in ("hand","handCosts","handCounters")}
    return public(root)==public(view) and me(root)==me(view)


def _same_table(root,view,earlier=False):
    if not _same_public(root,view):
        return False
    left,right = root["me"]["hand"],view["me"]["hand"]
    diff = [i for i,(a,b) in enumerate(zip(left,right,strict=True)) if a!=b]
    # Earlier-slot replacements must differ as unordered hands too.
    return len(diff)==1 and (left[diff[0]]!=left[-1] if earlier else diff[0]==len(left)-1)


def _indices(point,keys):
    result = []
    for key in keys:
        matched = [i for i,m in enumerate(point.moves)
                   if (m["key"],tuple(m.get("donIds",())))==(key[0],tuple(key[1]))]
        if len(matched)!=1:
            return None
        result.append(matched[0])
    return result


def _exclude(data):
    positions = [p for p,_,_ in unpack(data["memory"])]
    for bank in ("experience","trials"):
        positions.extend(row[0] for row,_ in restore_comparisons(data[bank]))
    return {fingerprint(p,rules=False) for p in positions}


def prepare(data,earlier=False):
    """One variant per unordered single-card replacement, fixed by deck order."""
    old = _exclude(data)
    records = _evidence(data)
    rows = []
    with Client(timeout=180) as client:
        for ex in data["report"]["examples"]:
            if not ex["accepted"] or ex["before"]==ex["suggestion"]:
                continue
            seed,rev,seat = ex["seed"],ex["revision"],ex["seat"]
            log = _log(seed)
            catalog = {c["id"]:c for c in log["setup"]["cards"]}
            root = _replay(client,log,rev,catalog)
            client.drop("probe")
            (a,b,d), = [test for p,test in records[seed] if _same_inputs(root.position,p)]
            keys = [[root.moves[i]["key"],root.moves[i].get("donIds",[])]
                    for i in ((a,b) if d>0 else (b,a))]
            cards = log["setup"]["decks"][seat]["cards"]
            holding = root.view["me"]["hand"]
            outgoing = set(holding)-{holding[-1]} if earlier else {holding[-1]}
            pinned = {root.moves[i].get("hand",-1) for i in (a,b)}
            found = set()
            for left,cid in enumerate(cards):
                if cid not in outgoing:
                    continue
                for right,other in enumerate(cards):
                    if other==cid or (cid,other) in found:
                        continue
                    swap = [seat,left,right]
                    try:
                        view = _replay(client,log,rev,catalog,swap,False)
                    except BatchError as exc:
                        # A changed draw can make a logged move illegal.
                        if next(iter(exc.failures.values())).code not in ("illegal","don","seat","actor","finished"):
                            raise
                        continue
                    finally:
                        client.drop("probe")
                    if not _same_table(root.view,view,earlier):
                        continue
                    slot = next(i for i,item in enumerate(holding) if item!=view["me"]["hand"][i])
                    if slot in pinned or holding[slot]!=cid or view["me"]["hand"][slot]!=other:
                        continue
                    p = _replay(client,log,rev,catalog,swap)
                    client.drop("probe")
                    if (_indices(p,keys) is None or fingerprint(p.position,rules=False) in old
                            or not _same_table(root.view,p.view,earlier)):
                        continue
                    found.add((cid,other))
                    rows.append(dict(seed=seed,rev=rev,turn=ex["turn"],swap=swap,keys=keys,
                                     remove=cid,add=other,position=fingerprint(p.position).hex()))
            if not found:
                raise RuntimeError(f"第 {rev} 步没有合法的单卡替换")
            print(seed,rev,"合法独立手牌",len(found),sorted(found),flush=True)
    if not rows or len({r["position"] for r in rows})!=len(rows):
        raise ValueError("缺少新场面或存在重复")
    return rows

def opened(client,row):
    log = _log(row["seed"])
    catalog = {c["id"]:c for c in log["setup"]["cards"]}
    point = _replay(client,log,row["rev"],catalog,row["swap"])
    if fingerprint(point.position).hex()!=row["position"]:
        raise RuntimeError("新场面的可见输入不一致")
    pair = _indices(point,row["keys"])
    if pair is None:
        raise RuntimeError("对照动作不再同时合法")
    return point,pair,catalog


def _outcomes(job):
    source,group = job
    torch.set_num_threads(1)
    frozen = _model(_load(source))
    results = []
    with Client(timeout=180) as client:
        for row in group:
            point,pair,catalog = opened(client,row)
            if "actual" in row:
                pair = tuple(m["first"] for m in row["actual"])
                if any(point.moves[i]["label"]!=m["label"] for i,m in zip(pair,row["actual"])):
                    raise ValueError("首选动作与冻结预测不符")
            tests = [run_pairs(client,point,pair,block,catalog,frozen) for block in row["draws"]]
            results.append((row["position"],tests))
            client.drop("probe")
    return results


def _deal(rows,data,token_prefix="transfer-panel-v1",size=16):
    used = {s for rec in data["ledger"]["records"] for s in (rec[2],*rec[3])}
    used.update(s for row in rows for block in row.get("draws",()) for s in block)
    # Allocate disjoint blocks before looking at any decisions or winners.
    for row in rows:
        row["draws"] = []
        for run in (0,1):
            seeds = []
            for i in range(size):
                token = f"{token_prefix}-{row['position']}-{run}-{i}".encode()
                seed = int.from_bytes(sha256(token).digest()[:4],"big") % (2**31)
                while seed in used:
                    seed = (seed+1) % (2**31)
                used.add(seed)
                seeds.append(seed)
            row["draws"].append(seeds)


def manifest(source,data,earlier=False):
    rows = prepare(data,earlier)
    _deal(rows,data)
    return dict(source=source,rows=rows)


def digest(panel):
    return sha256(json.dumps(panel,sort_keys=True).encode()).hexdigest()


def _review(data, transfer):
    from learner.accumulation import Ledger
    from learner.calibration import calibrate
    from learner.step_guard import PolicyCheck
    model = _model(data)
    bank = restore_comparisons(data["experience"])
    ledger = Ledger.restore(data["ledger"])
    limits,_ = ledger.plan(bank)
    check = PolicyCheck(model,unpack(data["memory"]),bank,
                        exclude=restore_comparisons(data["trials"]),limits=limits)
    stats = calibrate(model,bank,ledger,check,limits,transfer=transfer)
    if not stats.get("calibration_centers"):
        raise ValueError("复验没有形成可比较的校正层")
    print("new" if transfer else "old",stats,flush=True)
    # Test the same state-dict round trip used by policy workers.
    frozen = Network()
    frozen.load_state_dict(model.state_dict())
    return frozen.eval()


def predict(data,rows):
    # Fit only the original comparisons. No new row, opponent action or
    # independent result enters either optimizer or any rollback check.
    models = {"base":_model(data),"old":_review(data,False),"new":_review(data,True)}
    excluded = _exclude(data)
    results = {}
    with Client(timeout=180) as client:
        for row in rows:
            p,indices,catalog = opened(client,row)
            position = p.position
            if fingerprint(position,rules=False) in excluded:
                raise ValueError("检验局面在训练样本中")
            a,b = (arm_index(position,i) for i in indices)
            result = {}
            for version,model in models.items():
                q = infer(model,[position])[0][0]
                first = choice_index(position,q)
                result[version] = dict(first=first,choice=1 if first==a else -1 if first==b else 0,
                                       label=p.moves[first]["label"])
            results[row["position"]] = result
            client.drop("probe")
    print("已冻结",len(results),"个新场面的首选")
    return results


def _direction(blocks):
    first,second = blocks
    if (first["signal"]==second["signal"] and first["direction"]==second["direction"]
            and first["direction"]!=0):
        return first["signal"],first["direction"]
    return "uncertain",0


def _read(panel,path,name):
    saved = json.loads(path(name).read_text("utf-8"))
    if saved["panel"]!=digest(panel) or set(saved["results"])!={r["position"] for r in panel["rows"]}:
        raise ValueError("面板或样本不一致")
    return saved["results"]


def _evaluate(source,rows,workers):
    if not rows:
        return {}
    with ProcessPoolExecutor(max_workers=workers) as pool:
        groups = [rows[i::workers] for i in range(min(len(rows),workers))]
        results = dict(pair for part in pool.map(_outcomes,[(source,g) for g in groups]) for pair in part)
    if len(results)!=len(rows):
        raise RuntimeError("分支数量不符")
    return results


def confirm(panel,path,data,workers):
    """New deals comparing the actual frozen picks, including third moves."""
    forecasts = _read(panel,path,"predictions")
    rows = deepcopy(panel["rows"])
    _deal(rows,data,"transfer-confirm-v2",32)
    changed = []
    for row in rows:
        picks = forecasts[row["position"]]
        row["actual"] = [picks["new"],picks["old"]]
        if picks["new"]["first"]!=picks["old"]["first"]:
            changed.append(row)
    fixed = dict(panel=digest(panel),predictions=digest(forecasts),rows=changed)
    write(path("actual-panel"),fixed)
    print("冻结新旧首选有变化的场面",len(changed),digest(fixed),flush=True)
    results = _evaluate(panel["source"],changed,workers)
    counts = Counter(unchanged=len(rows)-len(changed),changed=len(changed))
    for tests in results.values():
        verdict,direction = _direction(tests)
        counts[verdict+{1:"_new",-1:"_old",0:""}[direction]] += 1
        for t in tests:
            counts.update(paired=t["paired"],unfinished=t["unfinished"])
            for k,method in enumerate(("new","old")):
                counts[method+"_wins"] += t["wins"][k]
                counts[method+"_immediate"] += t["immediate"][k]
    write(path("actual"),dict(panel=digest(fixed),results=results,counts=dict(counts)))
    print("首选复核完成",dict(counts))


def report(panel,path):
    forecasts = _read(panel,path,"predictions")
    evaluations = _read(panel,path,"outcomes")
    total = Counter()
    results = []
    for row in panel["rows"]:
        key = row["position"]
        blocks = evaluations[key]
        methods = forecasts[key]
        verdict,direction = _direction(blocks)
        choice = {name:m["choice"] for name,m in methods.items()}
        summary = dict(turn=row["turn"],replacement=row["add"],methods=methods,
                       endpoint=verdict,direction=direction,tests=blocks)
        results.append(summary)
        print(row["turn"],row["add"],*choice.values(),verdict,direction,
              [(r["wins"],r["immediate"]) for r in blocks])
        total.update(n=1,paired=sum(t["paired"] for t in blocks),
                     unfinished=sum(t["unfinished"] for t in blocks))
        total[verdict]+=1
        for model,decision in choice.items():
            total[model+"_other"]+=int(decision==0)
            total[model+"_as_original_lesson"]+=int(decision==1)
            if direction:
                total[model+"_supported"]+=int(decision==direction)
                total[model+"_opposed"]+=int(decision==-direction)
                total[model+"_untested"]+=int(decision==0)
        if methods["new"]["first"]!=methods["old"]["first"]:
            total["switch"]+=1
            if not choice["new"] or not choice["old"]:
                total["switch_untested"]+=1
            elif direction:
                total[verdict+("_new" if choice["new"]==direction else "_old")]+=1
            else:
                total["switch_uncertain"]+=1
    write(path("summary"),dict(panel=digest(panel),counts=dict(total),rows=results))
    print(json.dumps(dict(total)))


def main():
    parser = ArgumentParser(description="用新手牌检验经验迁移，整个过程不写模型")
    parser.add_argument("--source",required=True)
    parser.add_argument("--workers",type=int,default=6)
    split = parser.add_mutually_exclusive_group()
    split.add_argument("--earlier",action="store_true",help="保留最后一张牌，替换其他手牌")
    split.add_argument("--double",action="store_true",help="由两组单卡替换构造双卡变化")
    parser.add_argument("--stage",choices=("prepare","outcomes","predict","report","confirm"),required=True)
    args = parser.parse_args()
    if not 1<=args.workers<=16:
        parser.error("并行数应在 1 至 16 之间")
    torch.set_num_threads(1)
    data = _load(args.source)
    def path(name):
        split = "-double" if args.double else "-earlier" if args.earlier else ""
        p = FOLDER/f"{args.source}{split}-{name}.json"
        if p.resolve()!=p:
            raise ValueError("评测目录不能使用链接")
        return p
    if args.stage=="prepare":
        if args.double:
            from transfer_double import prepare_double
            panel = prepare_double(args.source,data)
        else:
            panel = manifest(args.source,data,args.earlier)
        write(path("panel"),panel)
        print("panel",digest(panel))
        return
    panel = json.loads(path("panel").read_text("utf-8"))
    if panel["source"]!=args.source:
        raise ValueError("场面来源不一致")
    rows = panel["rows"]
    if args.stage=="outcomes":
        results = _evaluate(args.source,rows,args.workers)
        write(path("outcomes"),dict(panel=digest(panel),results=results))
        print("独立对照完成",len(results),"个场面")
    elif args.stage=="predict":
        write(path("predictions"),dict(panel=digest(panel),results=predict(data,rows)))
    elif args.stage=="confirm":
        confirm(panel,path,data,args.workers)
    else:
        report(panel,path)


if __name__=="__main__":
    main()
