"""Local comprehension practice. No victory labels or player replays."""
from __future__ import annotations

from hashlib import sha256
import json
import pickle
from pathlib import Path
from types import SimpleNamespace
import numpy as np
import torch
from torch import nn
from torch.nn import functional as F

from cardlab import ROOT, Client
from deckstore import DeckStore, DRILL_PRACTICE, DRILL_EXAM
from .effect_tokens import effect_tokens, rule_key
from .features import _tag, _card_id
from .model import _batch
from .rule_features import SCHEMA, FIELDS, SCALES
from .rule_model import RuleReader, WIDTH, batch_rules
from .search import Point
from .storage import write

SEED = 139127
DEV = torch.device("cpu")


def _catalog(client):
    ids = sorted(client.request("cardCatalog")["cards"])
    cards = {}
    for i in range(0,len(ids),128):
        group = ids[i:i+128]
        response = client.request("cardRules",ids=group)["cards"]
        if sorted(card["id"] for card in response)!=group:
            raise ValueError("规则卡库返回的卡号不完整")
        cards.update((card["id"],card) for card in response)
    return cards


def _setups(client,schedule):
    store = DeckStore()
    return [store.setup(client,*pair.split(":")) for pair in schedule.split(",")]


def _split(cards,practice,exam):
    # A reprint of an identical effect belongs to the same split. The actor
    # can see every card of a practice deck, even when it was never played.
    known = {rule_key(card) for s in practice for card in s["cards"]}
    held = {rule_key(card) for s in exam for card in s["cards"]} - known
    train, test = [], []
    for card in cards.values():
        key = rule_key(card)
        unseen = key in held or (key not in known and int.from_bytes(key[:4],"little")%5==0)
        (test if unseen else train).append(card)
    return train,test


def _printed(cards):
    from .printed_rules import printed_targets
    data = [effect_tokens(c) for c in cards]
    lengths = np.array([len(x[0]) for x in data])
    refs = np.cumsum(lengths>0,dtype=np.int64) * (lengths>0)
    rows = np.repeat(refs,lengths)
    r = SimpleNamespace(ids=torch.from_numpy(np.concatenate([x[0] for x in data])),
                        numbers=torch.from_numpy(np.concatenate([x[1] for x in data])),
                        count=int(refs.max())+1,card=torch.from_numpy(rows),refs=torch.from_numpy(refs))
    return r,torch.from_numpy(np.stack([printed_targets(c) for c in cards])).float()


def _score(y,pred):
    y,pred = y.bool(),pred.bool()
    tp = int((y & pred).sum())
    actual, guessed = int(y.sum()), int(pred.sum())
    return dict(positive=actual,predicted=guessed,correct=tp,
                precision=tp/max(1,guessed),recall=tp/max(1,actual),
                f1=2*tp/max(1,actual+guessed))


def _practice_printed(reader,train,rounds,rng,task=None):
    from .printed_rules import LABELS
    calibrating = task is not None
    if not calibrating:
        task = nn.Linear(WIDTH,len(LABELS))
        nn.init.constant_(task.bias,-2.)
    labels = _printed(train)[1]
    weights = ((len(labels)-labels.sum(0))/labels.sum(0).clamp_min(1)).sqrt()
    optimizer = torch.optim.AdamW([*reader.parameters(),*task.parameters()],
                                  lr=.002 if calibrating else .004)
    # In the full public library a few operations occur on < 0.5% of cards.
    # Balance by label frequency alone, with no assumptions about game value.
    repeat = np.ones(len(train),np.int64)
    if calibrating:
        repeat = (labels*weights).amax(1).div(4).ceil().clamp(1,6).long().numpy()
    rows = np.repeat(np.arange(len(train)),repeat)
    for _ in range(rounds):
        order = rng.permutation(rows)
        for start in range(0,len(order),128):
            data,y = _printed([train[j] for j in order[start:start+128]])
            pred = task(reader.cards(data)[data.refs])
            loss = F.binary_cross_entropy_with_logits(pred,y,pos_weight=weights)
            optimizer.zero_grad(set_to_none=True)
            loss.backward()
            nn.utils.clip_grad_norm_(reader.parameters(),1.,error_if_nonfinite=True)
            optimizer.step()
    return task


@torch.no_grad()
def _printed_exam(reader,task,cards):
    from .printed_rules import LABELS
    data,y = _printed(cards)
    got = task(reader.cards(data)[data.refs])>0
    return dict(cards=len(cards),overall=_score(y,got),
                labels={k:_score(y[:,i],got[:,i]) for i,k in enumerate(LABELS)})


def _scenes(client,setups,per_pair,seed):
    for j,setup in enumerate(setups):
        name = "rule-"+str(j)
        catalog = {c["id"]:c for c in setup["cards"]}
        client.new(name,seed,setup=setup)
        try:
            for i in range(0,per_pair,16):
                batch = client.request("basicsWindows",game=name,seed=seed+j*per_pair+i,
                                       first=(j+i//16)%2,count=min(16,per_pair-i),samples=1,
                                       salt=SEED,score=False)
                for item in batch["rows"]:
                    v = item["view"]
                    if not v.get("ruleFacts"):
                        continue
                    if v["seat"]!=v["actor"] or v["other"].get("hand") is not None:
                        raise ValueError("规则练习只允许当前玩家视角")
                    history = [[],[]]
                    history[v["actor"]] = item["history"]
                    p = Point.make(name,v,tuple(history),catalog)
                    if p.position.rules is not None and p.position.rules.facts[:,len(FIELDS):].any():
                        yield p.position
        finally:
            client.drop(name)


def _lesson(positions):
    inputs,_ = _batch(positions,DEV)
    r = batch_rules(positions,inputs)
    tags = inputs[0][:,:,0]
    own = (tags==_tag("zone","hand")) & (inputs[1][:,:,0]>0)
    board = (tags==_tag("zone","board")) | (tags==_tag("zone","leader")) | (tags==_tag("zone","stage"))
    mask = torch.stack((own,board),dim=1).index_select(0,inputs[5])
    y,known = r.facts.chunk(2,dim=1)
    mask &= known[:,[FIELDS.index("deployable"),FIELDS.index("targets")],None].bool()
    target = torch.zeros_like(mask,dtype=torch.float32)
    if len(r.links):
        move,row,kind = r.links.long().unbind(1)
        target[move,kind,row%tags.shape[1]] = 1.
    # Erase the entire teacher channel, including keys and missingness.
    hidden = r._replace(facts=torch.zeros_like(r.facts),links=r.links[:0],
                        printed=torch.zeros_like(r.printed))
    return inputs,hidden,y,known,mask,target


def _predictions(reader,lesson):
    args,r,*_ = lesson
    h,unit,_,_ = reader(args,r)
    values,fields = reader.predict(h).chunk(2,dim=1)
    # Payment for the legal action is public. Only the extra DON!! in
    # subsequent instructions needs to be inferred.
    public_cost = torch.zeros_like(values)
    public_cost[:,FIELDS.index("payDon")] = args[3][:,0]
    return values+public_cost,fields,reader.eligible(h,unit,args[5])


def _practice_scenes(reader,rows,rounds,rng):
    # Freeze the card representation learned above. Natural matches teach
    # interactions with the actual board, not a replacement rule text.
    modules = (reader.roles, reader.action, reader.entity, reader.predict, reader.query)
    params = [p for m in modules for p in m.parameters()]
    opt = torch.optim.AdamW(params,lr=.003)
    order = rng.permutation(len(rows))
    lessons = [_lesson([rows[j] for j in order[k:k+32]]) for k in range(0,len(rows),32)]
    for _ in range(rounds):
        for k in rng.permutation(len(lessons)):
            lesson = lessons[k]
            _,_,y,known,mask,expected = lesson
            values,fields,links = _predictions(reader,lesson)
            active = known.any(1)
            error = ((values-y).square()*known).sum(0)/known.sum(0).clamp_min(1)
            loss = error.sum() + F.binary_cross_entropy_with_logits(fields[active],known[active])
            if mask.any():
                loss = loss + F.binary_cross_entropy_with_logits(links[mask],expected[mask])
            reader.zero_grad(set_to_none=True)
            loss.backward()
            nn.utils.clip_grad_norm_(params,1.,error_if_nonfinite=True)
            opt.step()


@torch.no_grad()
def _scene_exam(reader,positions,unseen):
    truth, predictions, valid, link_pairs = [],[],[],[[],[]]
    for i in range(0,len(positions),32):
        lesson = _lesson(positions[i:i+32])
        args,_,y,known,mask,expected = lesson
        ids = args[2]
        # On activation a hand slot can denote the *cost*, not the source.
        card = torch.where(ids[:,0]==_tag("action","activate"),ids[:,1],ids[:,3])
        keep = torch.tensor([int(c) in unseen for c in card])
        values,_,links = _predictions(reader,lesson)
        truth.append(y[keep])
        valid.append(known[keep].bool())
        predictions.append(values[keep])
        for j in (0,1):
            allow = mask[:,j] & keep[:,None]
            link_pairs[j].append(torch.stack((expected[:,j][allow],links[:,j][allow]),1))
    truth,predictions,valid = map(torch.cat,(truth,predictions,valid))
    result = {}
    for j,key in enumerate(FIELDS):
        use = valid[:,j]
        if use.any():
            real = (truth[use,j]*SCALES[j]).round()
            guess = (predictions[use,j]*SCALES[j]).round()
            if SCALES[j]==1:
                guess = guess.clamp(0,1)
            result[key] = dict(n=int(len(real)),correct=int((real==guess).sum()),
                               majority=int(real.unique(return_counts=True)[1].max()))
    for k,pairs in zip(("eligibleHand","eligibleTargets"),link_pairs):
        actual,pred = torch.cat(pairs).unbind(1)
        result[k] = dict(n=len(actual),**_score(actual,pred>0))
    return dict(actions=int(valid.any(1).sum()),fields=result)


def _identity():
    # Exclude neither card text nor deck membership from the cache key.
    # Fetching visible lists from the public presets needs no match state.
    from . import effect_tokens, printed_rules, rule_features, rule_model, features, search, model
    decks = sorted(set((DRILL_PRACTICE+","+DRILL_EXAM).replace(":",",").split(",")))
    builds = DeckStore()
    content = [[key,builds.load(key)["cards"]] for key in decks]
    digest = sha256(json.dumps([SCHEMA,DRILL_PRACTICE,DRILL_EXAM,content]).encode())
    for module in (effect_tokens,printed_rules,rule_features,rule_model,features,search,model):
        digest.update(Path(module.__file__).read_bytes())
    digest.update(Path(__file__).read_bytes())
    digest.update((ROOT/"bin"/"Release"/"net8.0"/"CardLab.dll").read_bytes())
    for path in sorted((ROOT/"inputs").glob("*.tsv")):
        digest.update(path.read_bytes())
    return digest.hexdigest()


def describe(stats):
    printed = stats["printed"]
    scores = printed["overall"]
    live = stats["scenes"]
    text = ["# 出牌前的规则练习", "",
            "先留出部分规则做独立检验，保存当时的模型和成绩。随后让实战用的读卡器补学全部公开卡面。"
            "出牌是否划算，仍需另用对局结果学习。", "",
            f'卡库共 {stats["cards"]:,} 张。用 {stats["trainCards"]:,} 张练习读卡，'
            f'另留 {printed["cards"]:,} 张测试。同一套效果的重印卡不会跨组。',
            f'场面练习用 {stats["trainScenes"]:,} 个决策点，检验用 {stats["testScenes"]:,} 个。'
            f'只统计没参加过练习的卡牌作为出牌或发动来源的 {live["actions"]:,} 个操作。', "",
            "## 第一次遇到这种效果组合，能读出什么", "",
            f'模型报出的效果有 {scores["precision"]:.1%} 正确，'
            f'实际存在的效果中识别了 {scores["recall"]:.1%}。同一张牌可以同时有多个效果。',
            "表中既列出漏认也列出多认。没有测试样本的项目无法评价。", "",
            "| 卡面效果 | 实际有 | 识别对 | 漏认 | 多认 |","|---|---:|---:|---:|---:|"]
    for k,s in printed["labels"].items():
        text.append(f'| {k} | {s["positive"]} | {s["correct"]} | {s["positive"]-s["correct"]} | {s["predicted"]-s["correct"]} |')
    names = dict(zip(FIELDS,("能否触发及首步条件","达标人数","要求人数","还差人数","自己回底",
        "可选目标数","可带出的已知手牌数","抽牌数","弃牌数","支付咚数","施加登场限制","含可选操作",
        "后续有不确定因素","移除生命数","直接取胜","退回咚数","登场已被限制"),strict=True))
    text += ["","## 遮住裁判的提示后，能否判断当前场面", "",
             "逐项只检查裁判给出该字段的操作。数量取最接近的整数。“只猜最多的一项”使用这套检验题中出现最多的答案，用于识别偏斜样本。", "",
             "| 内容 | 有答案的操作 | 预测正确 | 只猜最多的一项 |","|---|---:|---:|---:|"]
    for key,label in names.items():
        row = live["fields"].get(key,{})
        text.append(f'| {label} | {row.get("n",0)} | {row.get("correct","—")} | {row.get("majority","—")} |')
    for key,label in (("eligibleHand","可以带出来的手牌"),("eligibleTargets","场上的可选对象")):
        row = live["fields"][key]
        text += ["",f'{label}共 {row["positive"]} 个合法对象，识别对 {row["correct"]} 个，'
                 f'多认 {row["predicted"]-row["correct"]} 个。']
    known = stats["library"]
    score = known["overall"]
    text += ["","## 补学全部公开卡面后", "",
             f'在已经练过的 {known["cards"]:,} 张牌上，{score["positive"]:,} 个效果标记中认对了 '
             f'{score["correct"]:,} 个，另有 {score["predicted"]-score["correct"]:,} 个误报。'
             '这里检查的是已学卡面，不能用来估计新卡表现。', "",
             "| 卡面效果 | 实际有 | 识别对 | 漏认 | 多认 |","|---|---:|---:|---:|---:|"]
    for k,s in known["labels"].items():
        text.append(f'| {k} | {s["positive"]} | {s["correct"]} | {s["positive"]-s["correct"]} | {s["predicted"]-s["correct"]} |')
    return "\n".join(text+["","实战直接使用能从卡面读取的机制和裁判能确认的事实。以上练习没有胜负奖励，也不代表实战胜率。",""])


def _fit(identity):
    print("读取公开卡库，按不同效果划分练习和检验。",flush=True)
    with Client(timeout=180) as client:
        cards = _catalog(client)
        practice,exam = _setups(client,DRILL_PRACTICE),_setups(client,DRILL_EXAM)
        train,test = _split(cards,practice,exam)
        print("由裁判生成独立的规则练习场面。",flush=True)
        scenes = list(_scenes(client,practice,96,1_997_000_000))
        held = list(_scenes(client,exam,32,1_998_000_000))
    if not scenes or not held or not test:
        raise RuntimeError("没有可核对的规则练习，请检查裁判版本及卡库")
    rng = np.random.default_rng(SEED)
    with torch.random.fork_rng(devices=[]):
        torch.random.default_generator.manual_seed(SEED)
        reader = RuleReader()
        task = _practice_printed(reader,train,48,rng)
        _practice_scenes(reader,scenes,12,rng)
        reader.eval()
        printed = _printed_exam(reader,task,test)
        live = _scene_exam(reader,held,{_card_id(c["id"]) for c in test})
        # Preserve the exact blind checkpoint. The deployment copy may study
        # all printed rules, but never learns from the held-out game states.
        blind = {k:v.clone() for k,v in reader.state_dict().items()}
        head = {k:v.clone() for k,v in task.state_dict().items()}
        print("独立检验完成，补学全部公开卡面和低频效果。",flush=True)
        catalog = list(cards.values())
        _practice_printed(reader,catalog,24,rng,task)
        _practice_scenes(reader,scenes,6,rng)
        library = _printed_exam(reader,task,catalog)
    if live["actions"]==0 or _identity()!=identity:
        raise RuntimeError("无法验证新卡或练习期间卡库发生变化，请重试")
    report = dict(schema=SCHEMA,identity=identity,cards=len(cards),trainCards=len(train),
                  trainScenes=len(scenes),testScenes=len(held),printed=printed,scenes=live,
                  library=library)
    return dict(report=report,reader=reader.state_dict(),printedHead=task.state_dict(),
                blindReader=blind,blindHead=head)


def _valid(saved,identity):
    from .printed_rules import LABELS
    if saved["report"]["identity"]!=identity or saved["report"]["schema"]!=SCHEMA:
        return False
    with torch.random.fork_rng(devices=[]):
        for name,net in (("reader",RuleReader()),("printedHead",nn.Linear(WIDTH,len(LABELS)))):
            net.load_state_dict(saved[name],strict=True)
            if not all(torch.isfinite(p).all() for p in net.parameters()):
                return False
    describe(saved["report"])
    return True


def prepare(folder=None,*,refresh=False):
    """Create or reuse one reader per public engine/card/feature version."""
    folder = Path(folder) if folder else ROOT/"runs"/"rule-course"
    folder.mkdir(exist_ok=True,parents=True)
    path = folder/"reader.pt"
    identity = _identity()
    if path.is_file() and not refresh:
        try:
            saved = torch.load(path,map_location="cpu",weights_only=True)
            if _valid(saved,identity):
                return saved
        except (OSError,ValueError,RuntimeError,KeyError,EOFError,TypeError,
                AttributeError,IndexError,pickle.UnpicklingError):
            pass
    previous = torch.get_num_threads()
    try:
        torch.set_num_threads(1)
        data = _fit(identity)
    finally:
        torch.set_num_threads(previous)
    write(folder/"规则练习.md",describe(data["report"]))
    write(folder/"metrics.json",data["report"])
    write(path,data)
    return data


if __name__ == "__main__":
    data = prepare()["report"]
    print(f'已读取 {data["cards"]} 张卡，独立检验 {data["printed"]["cards"]} 张，'
          f'场面检验 {data["scenes"]["actions"]} 个操作。')
    print(ROOT/"runs"/"rule-course"/"规则练习.md")
