"""Verify two small real continuations in a temporary copy of a specialist."""
from argparse import ArgumentParser, Namespace
from pathlib import Path
import json
import re
import shutil
from tempfile import TemporaryDirectory

import torch

from cardlab import ROOT
from learner.coach import _marks
from learner.experience import restore_comparisons
from learner.opponent import Opponent
from train_specialist import train


def main():
    parser = ArgumentParser()
    parser.add_argument("--source",required=True)
    parser.add_argument("--workers",type=int,default=6)
    parser.add_argument("--games",type=int,default=2)
    parser.add_argument("--pairs",type=int,default=65)
    args = parser.parse_args()
    match = re.fullmatch(r"specialist-([a-z]+[0-9]+-[0-9]{3})-([0-9]{3,42})",args.source)
    if not match or args.games<1 or args.pairs<5 or not 1<=args.workers<=16:
        parser.error("请指定已完成的专项和有效的验证局数")
    torch.set_num_threads(1)
    source = ROOT/"runs"/args.source
    original = torch.load(source/"checkpoint.pt",map_location="cpu",weights_only=True)
    start = original["report"]
    baseline = start["parent"]
    if (not re.fullmatch(r"(?:learn|basics)-[0-9]{3,42}",baseline)
            or start["run"]!=args.source or start["status"]!="complete"):
        raise ValueError("需要已完成的专项存档")
    bank = restore_comparisons(original["experience"])
    before = _marks(Opponent(ROOT,args.source).net,bank)
    lost = 0
    with TemporaryDirectory(dir=ROOT/"obj") as tmp:
        root = Path(tmp)
        runs = root/"runs"
        for folder,files in ((baseline,("policy.pt","complete.json")),
                             (args.source,("checkpoint.pt","preview.pt","preview.json",
                                           "progress.json","训练进度.md"))):
            (runs/folder).mkdir(parents=True)
            for file in files:
                shutil.copyfile(ROOT/"runs"/folder/file,runs/folder/file)
        previous = args.source
        for step in (1,2):
            run = f"specialist-{match[1]}-{int(match[2])+step:03d}"
            out = runs/run
            out.mkdir()
            spec = Namespace(leader=match[1].upper(),run=run,parent=baseline,until=args.games,
                             workers=args.workers,seed=None,only_leader=False,continue_from="auto",
                             recheck_worlds=6,updates=5,batch_size=48,parallel=16,pairs=args.pairs)
            train(spec,out)
            report = json.loads((out/"progress.json").read_text("utf-8"))
            if report["start_model"]!=previous or report["status"]!="complete":
                raise RuntimeError("专项未从预期起点接续")
            after = _marks(Opponent(root,run).net,bank)
            result = dict(run=run,start=previous,total=report["inherited_games"]+report["games"],
                          old_correct=int((before==1).sum()),final_correct=int((after==1).sum()),
                          corrected=int(((before==-1)&(after==1)).sum()),
                          lost=int(((before==1)&(after!=1)).sum()),
                          counts={k:v for k,v in report["counts"].items() if k.startswith("calibration_")})
            for k in ("evaluation","start_evaluation"):
                result[k] = {key:report[k][key] for key in
                             ("pairs","before_wins","after_wins","gained","lost")}
            print(json.dumps(result,ensure_ascii=False),flush=True)
            lost += result["lost"]
            previous = run
    return int(bool(lost))


if __name__=="__main__":
    raise SystemExit(main())
