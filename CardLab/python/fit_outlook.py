"""Local resource-value calibration. Only the training league supplies labels."""
from __future__ import annotations

from argparse import ArgumentParser
from hashlib import sha256
from io import BytesIO
import re

import numpy as np
import torch

from cardlab import Client, ROOT
from deckstore import TRAIN_DECKS, EXAM_DECKS, DeckStore
from learner.arena import Budget, Episode
from learner.resources import ResourceValue, FIELDS
from learner.opponent import is_verified, Opponent
from learner.storage import write, exclusive
from learner.workers import workers
from train import schedule, game_seed, cpu_weights


def preview(source, output, calibration):
    """Create a separately selectable trial. No changes to the source policy."""
    if (not re.fullmatch(r"specialist-[a-z]+[0-9]+-[0-9]{3}-[0-9]{3,}",source)
            or not re.fullmatch(re.escape(source.rsplit("-",1)[0])+r"-[0-9]{3,}",output)
            or not re.fullmatch(r"outlook-[0-9]{3}",calibration)):
        raise ValueError("试验版模型名称或领袖无效")
    runs = ROOT/"runs"
    base = Opponent(ROOT,source)
    head = torch.load(runs/calibration/"value.pt",map_location="cpu",weights_only=True)
    data = head["metadata"]
    parent = runs/base.specialist["parent"]
    with Client() as client:
        if (data["rules"]!=client.info()["rules"] or data["fields"]!=list(FIELDS)
                or data["parent"]!=parent.name or not is_verified(parent)
                or data["digest"]!=sha256((parent/"policy.pt").read_bytes()).hexdigest()
                or data["heldout"]["squared_error"]>=data["heldout"]["coin"]):
            raise ValueError("资源估值与实战版或规则不一致，或未通过检验")
    base.net.enable_outlook().load_state_dict(head["outlook"])
    if not base.net.outlook.ready:
        raise ValueError("尚未学到可靠的资源估值")
    from learner.features import SCHEMA, DECK_SCHEMA, ODDS_SCHEMA
    info = {k:base.specialist[k] for k in ("leader","games","target","parent")}
    info.update(format=1,run=output,source=source,outlook=calibration,schema=SCHEMA)
    folder = runs/output
    folder.mkdir(exist_ok=False)
    with exclusive(folder):
        path = folder/"preview.pt"
        write(path,dict(**info,model=cpu_weights(base.net),deck_schema=DECK_SCHEMA,
                        odds_schema=ODDS_SCHEMA))
        write(folder/"preview.json",dict(**info,previewSha256=sha256(path.read_bytes()).hexdigest()))
    return Opponent(ROOT,output).specialist


def evaluate(head, games):
    scores, baseline, correct = [], [], []
    for game in games:
        err = []
        hits = []
        for seat,row in game.milestones:
            actual = float(seat==game.final["winner"])
            p = (float(head.estimate(row).mean())+1)/2
            err.append((p-actual)**2)
            hits.append(float((p>.5)==bool(actual)))
        scores.append(np.mean(err))
        baseline.append(.25)
        correct.append(np.mean(hits))
    return dict(games=len(games), squared_error=float(np.mean(scores)),
                coin=float(np.mean(baseline)), correct=float(np.mean(correct)))


def samples(execute, client, store, text, rounds, state, seed, exam=False):
    """Eight distinct deals per pairing, four per starting player."""
    keys = [s.split(":") for s in text.split(",")]
    rng = np.random.default_rng(seed+int(exam))
    pairs = [keys[i] for i in rng.permutation(len(keys))]
    setups = [store.setup(client,a,b) for a,b in pairs[:rounds]]
    games = []
    for start in range(0,len(setups),8):
        jobs = [(i,[Episode(game_seed(seed,8*i+k,exam),k%2,0) for k in range(8)])
                for i in range(start,min(start+8,len(setups)))]
        played = schedule(execute,setups,jobs,state,state,Budget(greedy=True,collect_outlook=True),False)
        for g in played:
            if not g.milestones or g.final.get("winner") not in (0,1):
                raise RuntimeError("校准对局不完整")
            g.history = ([],[])
        games.extend(played)
        print("留出检验" if exam else "资源估值", len(games), flush=True)
    return games


def main():
    p = ArgumentParser()
    p.add_argument("--parent",required=True)
    p.add_argument("--output",required=True)
    p.add_argument("--workers",type=int,default=6)
    p.add_argument("--seed",type=int,default=4021829)
    args = p.parse_args()
    if not re.fullmatch(r"outlook-[0-9]{3}",args.output) or not re.fullmatch(r"learn-[0-9]{3,}",args.parent):
        p.error("请检查模型名")
    torch.set_num_threads(1)
    parent = ROOT/"runs"/args.parent
    if not is_verified(parent):
        raise ValueError("需要已验收的实战模型")
    raw = (parent/"policy.pt").read_bytes()
    state = torch.load(BytesIO(raw),map_location="cpu",weights_only=True)["model"]
    folder = parent.parent/args.output
    folder.mkdir(exist_ok=True)
    with exclusive(folder), Client(timeout=90) as client, workers(args.workers) as execute:
        if (folder/"value.pt").exists():
            raise ValueError("请使用新的校准目录，保留已有结果")
        store = DeckStore()
        head = ResourceValue()
        practice = samples(execute,client,store,TRAIN_DECKS,40,state,args.seed)
        head.learn(practice)
        test = samples(execute,client,store,EXAM_DECKS,10,state,args.seed,True)
        summary = dict(parent=args.parent, digest=sha256(raw).hexdigest(), seed=args.seed,
                       rules=client.info()["rules"], fields=list(FIELDS),
                       fit=head.summary(), heldout=evaluate(head,test))
        write(folder/"metrics.json",summary)
        print(summary["fit"],summary["heldout"],flush=True)
        if head.ready and summary["heldout"]["squared_error"]<summary["heldout"]["coin"]:
            write(folder/"value.pt",dict(metadata=summary,outlook=head.state_dict()))


if __name__=="__main__":
    main()
