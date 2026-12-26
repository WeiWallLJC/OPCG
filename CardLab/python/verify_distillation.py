"""Local paired diagnostic. Never publish or replace an arena or training checkpoint."""
from argparse import ArgumentParser
from collections import Counter, deque
from copy import deepcopy
from types import SimpleNamespace
from functools import partial
import re
import time

import numpy as np
import torch

from cardlab import ROOT, Client
from deckstore import TRAIN_DECKS
from learner.arena import Budget, Episode
from learner.experience import LIMIT, arm_index, arm_mass, choice_index, restore_comparisons, save_comparisons
from learner.selection import preferred
from learner.model import Network, infer
from learner.storage import pack, unpack, write
from learner.workers import workers
from train import MEMORY, cpu_weights, deck_identity, game_seed, learn_every_decision, schedule


def sample(state, seed, count, parallel):
    league = TRAIN_DECKS.split(",")
    rng = np.random.default_rng(seed)
    pairs = rng.choice(league,count,replace=False).tolist()
    with Client() as c:
        setups, _, identity = deck_identity(c,",".join(pairs))
    budget = Budget(rate=.1,simulations=4,matched=True,recheck_worlds=6,plan_per_seat=2)
    assignments = [(i,[Episode(game_seed(seed,i,False),i%2)]) for i in range(count)]
    start = time.perf_counter()
    with workers(min(parallel,count)) as execute:
        games = schedule(execute,setups,assignments,state["model"],None,budget,False)
    return dict(seconds=time.perf_counter()-start,pairs=pairs,definitions=identity["definitions"],
                games=[dict(seed=g.seed,first=g.first,winner=g.final["winner"],
                            samples=pack(g.samples),counts=dict(g.counts),estimates=g.estimates,
                            milestones=[(s,torch.tensor(x)) for s,x in g.milestones],
                            preferences=g.preferences,recoveries=g.recoveries) for g in games])


def restore(data):
    games = []
    for entry in data["games"]:
        g = Episode(entry["seed"],entry["first"])
        g.samples = list(unpack(entry["samples"]))
        g.final = dict(winner=entry["winner"])
        g.counts.update(entry["counts"])
        g.milestones = [(seat,x.numpy()) for seat,x in entry["milestones"]]
        g.estimates,g.preferences,g.recoveries = (list(entry[k]) for k in ("estimates","preferences","recoveries"))
        games.append(g)
    return games


def fit(state, saved, seed, use_estimates):
    games = restore(saved)
    if not use_estimates:
        for g in games:
            g.estimates.clear()
    model = Network()
    model.load_state_dict(state["model"])
    for head in (model.tactics,model.turn_head,model.basics):
        if head is not None:
            head.requires_grad_(False)
    opt = torch.optim.AdamW((p for p in model.parameters() if p.requires_grad),lr=.00009)
    opt.load_state_dict(deepcopy(state["optimizer"]))
    bank = deque(restore_comparisons(state["experience"]),maxlen=LIMIT)
    memory = deque(unpack(state["memory"]),maxlen=MEMORY)
    trials = deque(maxlen=LIMIT)
    settings = state["report"]["config"]
    args = SimpleNamespace(**{k:settings[k] for k in ("recheck_worlds","batch_size","updates")})
    metrics = learn_every_decision(model,opt,memory,games,np.random.default_rng(seed),args,bank,trials)
    assert len(trials)==len(restore_comparisons(save_comparisons(trials)))
    print(dict(extra=use_estimates,distillation=metrics.get("distillation"),
               strong=metrics["preferences"],bank=len(bank),trials=len(trials)),flush=True)
    return model,metrics


def measure(control, model, groups, differing=None):
    from learner.distillation import observations
    from learner.drills import fingerprint
    from learner.features import _tag
    counts = Counter()
    margins = []
    names = {_tag("action",k):k for k in ("end","attack","attach","play","activate","counter",
                                         "counterEvent","resolve","block","search","deploy","replace")}
    changes = Counter()
    for g in groups:
        seen = {}
        for i in range(0,len(g.samples),48):
            rows = [x[0] for x in g.samples[i:i+48]]
            for p,(a,_),(b,_) in zip(rows,infer(control,rows),infer(model,rows),strict=True):
                x,y = preferred(a,p),preferred(b,p)
                seen[id(p)] = a,b
                counts["decisions"] += 1
                if arm_index(p,x)!=arm_index(p,y):
                    counts["changed"] += 1
                    if differing is not None:
                        differing.setdefault(g.seed,[]).append((fingerprint(p),x,y))
                    changes[tuple(names.get(int(p[2][j,0]),"other") for j in (x,y))] += 1
        tests = [(g.samples[i],(a,b,d),"verified") for i,a,b,d in g.preferences]
        tests.extend((x,t,"estimate") for x,t,terminal in observations(g) if terminal)
        scores = []
        for (p,_,_),(a,b,d),kind in tests:
            u,v = seen[id(p)]
            if d<0:
                a,b = b,a
            a,b = arm_index(p,a),arm_index(p,b)
            if a==b:
                continue
            counts[kind] += 1
            ua,ub = arm_mass(p,u,a),arm_mass(p,u,b)
            va,vb = arm_mass(p,v,a),arm_mass(p,v,b)
            if kind=="estimate" and ua+ub>0 and va+vb>0:
                delta = va/(va+vb)-ua/(ua+ub)
                scores.append(abs(d)*delta)
                counts["toward"] += int(delta>0)
                counts["away"] += int(delta<0)
            x,y = choice_index(p,u),choice_index(p,v)
            for key,z in (("control",x),("extra",y)):
                counts[kind+"_"+key+"_preferred"] += int(z==a)
            if x==b and y==a:
                counts[kind+"_improved"] += 1
            if x==a and y==b:
                counts[kind+"_regressed"] += 1
        if scores:
            margins.append(sum(scores)/len(scores))
    return dict(**counts,changes=[[list(k),n] for k,n in changes.most_common()],
                scored_games=len(margins),better_games=sum(x>0 for x in margins),
                mean_gain=float(np.mean(margins)) if margins else None)


def review_changes(state, holdout, differing, parallel):
    """Reproduce changed decisions and retest both openings on fresh deals.

    Replay keys drive the engine only. Neither model receives a replay or
    access to the other player's observations. This never calls a trainer.
    """
    from learner.search import Point,advance_history
    from learner.arena import label
    from learner.drills import fingerprint
    from learner.continuations import recheck_pair
    if not differing:
        return []
    selected = [(p,g) for p,g in zip(holdout["pairs"],holdout["games"],strict=True)
                if g["seed"] in differing]
    with Client() as c:
        setups,_,_ = deck_identity(c,",".join(p for p,_ in selected))
    jobs = [(setup,[Episode(g["seed"],g["first"])],state["model"],None,
             Budget(rate=0,matched=True,recheck_worlds=6,plan_per_seat=2),True)
            for setup,(_,g) in zip(setups,selected,strict=True)]
    with workers(min(len(jobs),parallel)) as execute:
        logs = [one.log for one, in execute(jobs)]
    frozen = Network()
    frozen.load_state_dict(state["model"])
    results = []
    with Client(timeout=90) as c:
        for log,setup in zip(logs,setups,strict=True):
            todo = list(differing[log["seed"]])
            catalog = {x["id"]:x for x in setup["cards"]}
            c.new("check",log["seed"],first=log["first"],setup=setup)
            history = ([],[])
            v = c.request("decision",game="check",compact=True)
            for step in log["steps"]:
                p = Point.make("check",v,history,catalog)
                if len(p.moves)>1 and fingerprint(p.position)==todo[0][0]:
                    _,old,new = todo.pop(0)
                    # Older captured samples may lack the copy metadata
                    # now present in the reconstructed actor observation.
                    if arm_index(p.position,old)!=arm_index(p.position,new):
                        check = recheck_pair(c,p,catalog,partial(infer,frozen),(old,new),
                                             seed=[0xD158,log["seed"],v["revision"]],
                                             screen_worlds=12,recheck_worlds=12)
                        results.append(dict(seed=log["seed"],turn=v["turn"],revision=v["revision"],
                                            leader=v["me"]["leader"]["id"],vs=v["other"]["leader"]["id"],
                                            old=label(p,old),new=label(p,new),**check))
                    if not todo:
                        break
                history = advance_history(history,v)
                v = c.request("act",game="check",compact=True,
                              **{k:step[k] for k in ("key","seat","revision","donIds") if k in step})
            c.drop("check")
            if todo:
                raise ValueError("复盘未匹配原始可见局面，停止核验")
    return results


def main():
    cli = ArgumentParser()
    cli.add_argument("--source",required=True)
    cli.add_argument("--seed",type=int,default=32192743)
    cli.add_argument("--games",type=int,default=16)
    cli.add_argument("--workers",type=int,default=6)
    cli.add_argument("--sample",action="store_true")
    cli.add_argument("--compare",action="store_true")
    cli.add_argument("--holdout",type=int)
    cli.add_argument("--review-changes",action="store_true")
    cli.add_argument("--duels",type=int,default=0)
    args = cli.parse_args()
    if (args.review_changes and not args.holdout) or ((args.duels or args.holdout) and not args.compare):
        cli.error("复验改选需要 --holdout，换边或检查独立样本需要 --compare")
    if (not re.fullmatch("learn-[0-9]+",args.source) or not 2<=args.games<=64
            or not 1<=args.workers<=16 or args.seed<=0 or not 0<=args.duels<=32):
        cli.error("请检查候选模型、抽样规模和种子")
    torch.set_num_threads(1)
    torch.manual_seed(args.seed)
    source = ROOT/"runs"/args.source/"latest.pt"
    folder = ROOT/"runs"/f"distill-{args.source}-{args.seed}"
    folder.mkdir(exist_ok=True)
    path = folder/"sample.pt"
    state = torch.load(source,map_location="cpu",weights_only=True)
    if args.sample:
        if path.exists():
            cli.error("该种子已有抽样，请换一个种子")
        data = sample(state,args.seed,args.games,args.workers)
        write(path,dict(**data,generation=state["games"]))
    saved = torch.load(path,map_location="cpu",weights_only=True)
    games = restore(saved)
    if saved["generation"]!=state["games"] or len(games)!=args.games:
        cli.error("候选训练进度或抽样规模发生变化")
    counts = sum((g.counts for g in games),Counter())
    print(dict(games=len(games),seconds=round(saved["seconds"],1),decisions=sum(len(g.samples) for g in games),
               confirmed=sum(len(g.preferences) for g in games),estimates=Counter(x[-1] for g in games for x in g.estimates),
               **{k:v for k,v in counts.items() if k.startswith(("outlook_","plan_","live_","combat_","life_"))}),
          flush=True)
    if not args.compare:
        return
    if not set(saved["pairs"])<=set(state["decks"].split(",")):
        cli.error("这次抽样超出原训练牌组")
    control,standard = fit(state,saved,args.seed,False)
    model,metrics = fit(state,saved,args.seed,True)
    assert metrics.get("distillation") or not any(g.estimates for g in games)
    assert standard=={k:v for k,v in metrics.items() if k!="distillation"}
    base = control.state_dict()
    changed = [k for k,tensor in model.state_dict().items() if not torch.equal(tensor,base[k])]
    assert all(k.startswith("policy.") for k in changed)
    assert bool(changed)==bool(metrics.get("distillation",{}).get("kept"))
    result = dict(source=args.source,games=len(games),seed=args.seed,training=metrics,changed_weights=changed,
                  in_sample=measure(control,model,games))
    print("in sample",result["in_sample"],flush=True)
    if args.holdout:
        test = torch.load(ROOT/"runs"/f"distill-{args.source}-{args.holdout}"/"sample.pt",
                          map_location="cpu",weights_only=True)
        used = {frozenset(pair.split(":")) for pair in saved["pairs"]}
        unique = [g for g,p in zip(restore(test),test["pairs"],strict=True)
                  if frozenset(p.split(":")) not in used]
        if (not unique or test["generation"]!=saved["generation"] or
                set(g.seed for g in games)&set(g.seed for g in unique)):
            cli.error("需要来自同一版、与本批练习分开的对阵和种子")
        differing = {}
        result.update(holdout=args.holdout,unseen_games=len(unique),unseen=measure(control,model,unique,differing))
        print("unseen",len(unique),result["unseen"],flush=True)
        if args.review_changes:
            result["review"] = review_changes(state,test,differing,args.workers)
            write(folder/"changes.json",result["review"])
            print("review",[(r["old"],r["new"],r["wins"],r["status"]) for r in result["review"]],flush=True)
    if args.duels:
        from train import evaluate
        with Client() as c:
            exam,_,identity = deck_identity(c,state["eval_decks"])
        assert state["eval_definitions"]==identity["definitions"]
        config = SimpleNamespace(workers=args.workers,plan_per_seat=2,parent=True)
        with workers(args.workers) as execute:
            result["duels"] = evaluate(execute,exam,cpu_weights(model),cpu_weights(control),
                                       args.seed,0,args.duels,config)
        print("duels",result["duels"],flush=True)
    write(folder/("isolated.json" if args.duels else "decision-check.json"),result)


if __name__=="__main__":
    main()
