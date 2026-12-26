"""Compare all three mechanisms in isolation. No publication or changes to official policies."""
from __future__ import annotations

from argparse import ArgumentParser
from collections import Counter,deque
from copy import deepcopy,copy
from io import BytesIO
import json
from types import SimpleNamespace

import numpy as np
import torch

from cardlab import Client,ROOT
from deckstore import TRAIN_DECKS
from learner.arena import Budget,Episode
from learner.experience import LIMIT
from learner.model import Network,infer
from learner.opponent import Opponent
from learner.resources import FIELDS
from learner.storage import training_copy,write
from learner.workers import workers
from train import MEMORY,cpu_weights,deck_identity,game_seed,learn_every_decision,schedule


def verify(count,folder,seed):
    torch.set_num_threads(1)
    torch.manual_seed(seed)
    head = torch.load(folder/"value.pt",map_location="cpu",weights_only=True)
    model = Opponent(ROOT,head["metadata"]["parent"]).net
    if head["metadata"]["fields"]!=list(FIELDS):
        raise ValueError("资源输入版本不一致")
    model.enable_outlook().load_state_dict(head["outlook"])
    model,optimizer = training_copy(model,continuation=True)
    rng = np.random.default_rng(seed)
    league = TRAIN_DECKS.split(",")
    # Include the difficult real-world matchup and unrelated leaders.
    anchor = next(x for x in league if set(x.split(":"))=={"meta-op09-042","meta-op16-001"})
    pairs = [anchor]+[x for x in rng.permutation(league) if x!=anchor][:count-1]
    with Client() as c:
        setups, labels, _ = deck_identity(c,",".join(pairs))
    budget=Budget(rate=.1,simulations=4,matched=True,recheck_worlds=6,plan_per_seat=2)
    assignments=[(i,[Episode(game_seed(seed,i*2+j,False),j) for j in (0,1)]) for i in range(count)]
    with workers(min(8,count)) as execute:
        games=schedule(execute,setups,assignments,cpu_weights(model),None,budget,False)
    counters=Counter()
    changes=[]
    cases=[]
    for g in games:
        counters.update(g.counts)
        confirmed={x[0] for x in g.preferences}
        for i,a,b,gap in g.recoveries:
            assert g.samples[i][2]==-1 and i not in confirmed
            pos=g.samples[i][0]
            better,worse=(a,b) if gap>0 else (b,a)
            changes.append((pos,better,worse))
            info=next((t for p,_,t in g.examples if p is pos),None)
            case=dict(seed=g.seed,index=i,margin=abs(gap))
            if info:
                case.update(turn=info["turn"],leader=info["leader"],life=info["life"],
                            battle=info.get("resources",{}).get("battle"),
                            better=info["labels"][better],other=info["labels"][worse])
            cases.append(case)
    def measure(net):
        if not changes:
            return [],[]
        values,chosen=[],[]
        for (_,a,b),(p,_) in zip(changes,infer(net,[x[0] for x in changes]),strict=True):
            values.append(float(p[a]-p[b]))
            chosen.append(1 if p.argmax()==a else -1 if p.argmax()==b else 0)
        return values,chosen
    pre,original=measure(model)
    args=SimpleNamespace(recheck_worlds=6,batch_size=48,updates=5)
    # Same positions, optimizer and shuffles. Only omit the isolated defeat review.
    plain,plain_opt=deepcopy((model,optimizer))
    controls=[copy(game) for game in games]
    for game in controls:
        game.recoveries=[]
    with torch.random.fork_rng(devices=[]):
        learn_every_decision(plain,plain_opt,deque(maxlen=MEMORY),controls,deepcopy(rng),
                             args,deque(maxlen=LIMIT))
    control,baseline=measure(plain)
    bank=deque(maxlen=LIMIT)
    results=learn_every_decision(model,optimizer,deque(maxlen=MEMORY),games,rng,args,bank)
    post,chosen=measure(model)
    # Confirm that the ordinary verified bank has no soft labels.
    assert results["preferences"]==len(bank)
    stream=BytesIO()
    torch.save(cpu_weights(model),stream)
    stream.seek(0)
    restored=Network()
    restored.load_state_dict(torch.load(stream,weights_only=True,map_location="cpu"))
    assert torch.equal(restored.outlook.coef,model.outlook.coef)
    output=dict(games=len(games),seed=seed,pairings=labels,decisions=results["covered"],
                review=results.get("recovery"),
                verified=len(bank),outlook=restored.outlook.summary(),
                recovery={key:value for key,value in counters.items() if key.startswith("defeat_")},
                improved=sum(b>a for a,b in zip(pre,post)),compared=len(pre),
                deltas=list(zip(pre,post)),wins=[g.final["winner"] for g in games],
                vs_control=dict(improved=sum(a>b for a,b in zip(post,control)),
                                switched=sum(b==-1 and a==1 for a,b in zip(chosen,baseline)),
                                lost=sum(b==1 and a!=1 for a,b in zip(chosen,baseline))),
                choices=list(zip(original,baseline,chosen)),cases=cases)
    print(json.dumps(output,ensure_ascii=False),flush=True)
    write(folder/f"learning-check-{seed}.json",output)


if __name__=="__main__":
    parser=ArgumentParser()
    parser.add_argument("--pairs",type=int,default=8)
    parser.add_argument("--seed",type=int,default=47209178)
    parser.add_argument("--calibration",default="outlook-002")
    args=parser.parse_args()
    import re
    if not re.fullmatch("outlook-[0-9]{3}",args.calibration) or not 1<=args.pairs<=16:
        parser.error("请检查校准目录和验证对阵数")
    verify(args.pairs,ROOT/"runs"/args.calibration,args.seed)
