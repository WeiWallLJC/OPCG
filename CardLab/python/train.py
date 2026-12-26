"""Train from local self-play and evaluate controllers at equal planning budgets."""
from __future__ import annotations

import argparse
from collections import Counter, deque
from copy import deepcopy
from dataclasses import replace
import hashlib
from itertools import chain
import json
import re
import time

import numpy as np
import torch

from cardlab import Client, ROOT
from deckstore import DeckStore, EXAM_DECKS, TRAIN_DECKS, PRESETS
from learner.arena import Budget, Episode, paired_result
from learner.features import DECK_SCHEMA, ODDS_SCHEMA, SCHEMA
from learner.adaptive import Schedule
from learner.experience import LIMIT, previous as previous_pairs, remember, restore_comparisons, save_comparisons
from learner.model import Network, finishing_window, infer, update
from learner.storage import exclusive, pack, unpack, write
from learner.terminal_log import archive
from learner.workers import workers

FORMAT = 1
DEFAULT_DECKS = TRAIN_DECKS
MEMORY = 4096


def options(argv=None):
    p = argparse.ArgumentParser(description="本机自对弈，自动续接同名训练。牌组用 ID 或保存的名称。")
    goal = p.add_mutually_exclusive_group()
    goal.add_argument("--games", type=int, help="增加的自对弈场数，默认 16")
    goal.add_argument("--until", type=int, help="续练到累计场数，重启也不会重复加量")
    p.add_argument("--run", default="first")
    p.add_argument("--parent", help="接续已验收实战模型，使用独立的 learn-编号 目录")
    p.add_argument("--from-candidate", help="从已完成的候选继续学习，仍与 --parent 实战版对照")
    p.add_argument("--decks", help="如 meta-op17-039:meta-op09-042。默认按热门牌库分开训练和检验")
    p.add_argument("--list-decks", action="store_true")
    p.add_argument("--seed", type=int, default=None)
    p.add_argument("--parallel", type=int, default=16, help="每批对局数")
    p.add_argument("--workers", type=int, default=4, help="并行模拟器数量")
    p.add_argument("--simulations", type=int, help="实战续练初筛分支总数，默认 4 条，即两组暗牌")
    p.add_argument("--recheck-worlds", type=int, help="初筛出现差异时另发多少组暗牌复测，默认 6 组")
    p.add_argument("--depth", type=int, default=5)
    p.add_argument("--plan-per-seat", type=int, help="实战续练每局每人出手前推演次数上限，默认 2，0 关闭")
    p.add_argument("--planning", choices=("full","adaptive"), default="full",
                   help="训练中的额外长线复查。full 全量，adaptive 根据近期推演证据抽查")
    p.add_argument("--search-rate", type=float, help="抽取多选局面做额外比较的比例")
    p.add_argument("--rollout-weight", type=float, default=.75)
    p.add_argument("--updates", type=int, default=5, help="每场对应的更新次数")
    p.add_argument("--batch-size", type=int, default=48)
    p.add_argument("--eval-pairs", type=int, help="结尾的换边验证组数")
    p.add_argument("--eval-every", type=int, default=200, help="每隔几场追加 8 组观察，不参与晋级")
    p.add_argument("--device", choices=("cpu", "cuda", "auto"), default="auto")
    a = p.parse_args(argv)
    fresh = bool(re.fullmatch(r"learn-[0-9]{3,42}", a.run))
    if a.plan_per_seat is None:
        a.plan_per_seat = 2 if fresh else 0
    if a.plan_per_seat and not fresh:
        p.error("出手前推演适用于有实战模型的续练任务")
    if a.planning == "adaptive" and not a.plan_per_seat:
        p.error("自适应推演需要开启出手前推演")
    if fresh != bool(a.parent) or (a.parent and not re.fullmatch(r"(?:basics-[0-9]{3}|learn-[0-9]{3,42})", a.parent)):
        p.error("续练须同时指定 --run learn-编号 和 --parent 已验收模型名")
    if a.from_candidate is not None and (not fresh or not re.fullmatch(r"learn-[0-9]{3,42}", a.from_candidate)
                                         or int(a.from_candidate[6:]) >= int(a.run[6:])):
        p.error("候选续练须指定更早的 learn-编号，且使用新的训练目录")
    if a.run.lower().startswith(("basics-", "learn-", "turn-", "curriculum")) and not fresh:
        p.error("不能把自我训练写入已有的实战或专项模型目录")
    if a.simulations is None:
        a.simulations = 4 if fresh else 6
    if a.eval_pairs is None:
        a.eval_pairs = 32 if fresh else 8
    if a.recheck_worlds is None:
        a.recheck_worlds = 6 if fresh else None
    if a.recheck_worlds is not None and (not fresh or not 3<=a.recheck_worlds<=32):
        p.error("追加复测只适用于实战续练，每个局面可另发 3 至 32 组暗牌")
    if a.search_rate is None:
        a.search_rate = .1 if fresh else .12
    if fresh and a.search_rate<=0:
        p.error("实战续练需要启用分支比较，请给 --search-rate 指定大于零的比例")
    if fresh and (a.simulations % 2 or a.simulations>64 or a.parallel>64):
        p.error("使用配对推演时每批最多 64 局，分支总数是 2 到 64 的偶数")
    if not re.fullmatch("[a-zA-Z0-9_-]{1,48}", a.run) or a.run.lower() == "random":
        p.error("训练名限 1 到 48 个英文字母、数字、横线或下划线，random 为保留字")
    for key, lo, hi in [("games", 1, 10000000), ("until", 1, 10000000), ("parallel", 1, 128),
                        ("workers", 1, 12), ("seed", 0, 2**31-1), ("simulations", 2, 256),
                        ("depth", 1, 64), ("search_rate", 0., 1.), ("rollout_weight", 0., 1.),
                        ("updates", 1, 256), ("batch_size", 1, 512),
                        ("eval_pairs", 0, 10000), ("eval_every", 0, 10000000), ("plan_per_seat", 0, 64)]:
        if getattr(a, key) is not None and not lo <= getattr(a, key) <= hi:
            p.error(f"{key} 应在 {lo} 到 {hi} 范围内")
    return a


def pairings(client, store, text):
    decks = store.list(client)["decks"]

    def find(token):
        choices = [d for d in decks if token == d["id"]] or [d for d in decks if token == d["name"]]
        if len(choices) != 1:
            raise ValueError(f"请用 --list-decks 核对卡组名或 ID，无法唯一匹配 {token}")
        deck = choices[0]
        if not deck["valid"]:
            raise ValueError(deck["name"] + " 尚未组好。" + " ".join(deck["issues"]))
        return deck

    setups, labels, keys = [], [], []
    for group in text.split(","):
        left, right = (find(token.strip()) for token in group.split(":"))
        setups.append(store.setup(client, left["id"], right["id"]))
        labels.append(left["name"] + " 对阵 " + right["name"])
        keys.append(left["id"] + ":" + right["id"])
    return setups, labels, ",".join(keys)


def game_seed(seed, index, test):
    # Disjoint ranges. Each index in a run gets a fresh shuffle, even after a restart.
    return 1 + (seed + index * 104729) % 1_000_000_000 + int(test) * 1_000_000_000


def cpu_weights(model):
    return {k: t.detach().cpu() for k, t in model.state_dict().items()}


def schedule(execute, setups, groups, policy, reference, budget, save):
    jobs = [(setups[i % len(setups)], episodes, policy, reference, budget, save and n == 0)
            for n, (i, episodes) in enumerate(groups)]
    if (budget.matched and reference is None and budget.learner_seat is None
            and budget.rate and hasattr(execute, "selfplay")):
        return execute.selfplay(jobs)
    return list(chain.from_iterable(execute(jobs)))


def evaluate(execute, setups, policy, reference, seed, offset, n, args):
    chunk = min(16,max(1, (n + args.workers-1)//args.workers))
    jobs = []
    for deck in range(len(setups)):
        keys = [i for i in range(offset,offset+n) if i%len(setups)==deck]
        for start in range(0,len(keys),chunk):
            group = [Episode(game_seed(seed,i,True), (i//len(setups))%2, seat)
                     for i in keys[start:start+chunk] for seat in (0,1)]
            jobs.append((deck,group))
    # A single work queue keeps the next swap pair available to the first
    # idle worker. schedule still restores the input order for paired_result.
    games = schedule(execute,setups,jobs,policy,reference,
                     Budget(greedy=bool(args.parent),plan_per_seat=getattr(args,"plan_per_seat",0)),False)
    result = paired_result(games)
    result["plan_per_seat"] = getattr(args,"plan_per_seat",0)
    result["plan_compared"] = sum(g.counts.get("plan_compared",0) for g in games)
    result["plan_changed"] = sum(g.counts.get("plan_changed",0) for g in games)
    # Retain the matched shuffles for analysis without exposing private cards.
    result["matchups"] = [
        dict(pair=deck, seed=g.seed, first=g.first, leftWon=g.final["winner"] == 0,
             rightWon=h.final["winner"] == 1)
        for deck, g, h in zip((d for d, group in jobs for _ in group[::2]),
                              games[::2], games[1::2], strict=True)]
    return result


def learn(model, optimizer, memory, games, rng, args, bank=None, trials=None, *, ledger=None):
    rows = list(chain.from_iterable(g.samples for g in games))
    if not rows:
        raise RuntimeError("没有可训练的选择，停止更新")
    if args.parent:
        return learn_every_decision(model,optimizer,memory,games,rng,args,bank,trials,ledger=ledger)
    # Keep some previous games in every batch and sample from all current seats.
    rng.shuffle(rows)
    memory.extend(rows)
    pool = list(memory)
    # Most decisions have only one noisy final result. Balance these against
    # positions with multiple counterfactual continuations, without selecting
    # for any particular action type, card, leader, or winner.
    searched = list(chain.from_iterable(g.searched_samples for g in games))
    reserved = args.batch_size // 2 if searched else 0
    metrics = []
    for _ in range(args.updates * len(games)):
        batch = [pool[i] for i in rng.integers(len(pool), size=args.batch_size-reserved)]
        if reserved:
            batch.extend(searched[i] for i in rng.integers(len(searched), size=reserved))
        metrics.append(update(model, optimizer, batch))
    return {k: float(np.mean([m[k] for m in metrics])) for k in metrics[0]}


def learn_every_decision(model, optimizer, memory, games, rng, args,bank=None,trials=None,*,ledger=None):
    """One complete pass, then revisit comparisons and prior experience."""
    from learner.step_guard import PolicyCheck, safe_preference
    confirmed = bool(getattr(args,"recheck_worlds",None))
    training = {}
    if confirmed and any(getattr(g,"milestones",None) for g in games):
        model.enable_outlook().learn(games)
    fresh, compared, repairs = [], [], []
    for game in games:
        pref = {index:(a,b,delta) for index,a,b,delta in game.preferences}
        recovery = {i:(a,b,gap) for i,a,b,gap in getattr(game,"recoveries",())}
        for i,row in enumerate(game.samples):
            if (confirmed and i not in pref and i in recovery and row[2]<0
                    and (model.finishing is None or not finishing_window(row[0]))):
                # Isolated review. Keep the actual game loss in memory. Never
                # persist a resource tie-break as a confirmed victory.
                sample = (row,recovery[i])
                if safe_preference(sample):
                    repairs.append(sample)
                else:
                    game.counts["attribution_recovery_veto"] += 1
            fresh.append((row,pref.get(i)))
            if i in pref:
                compared.append(fresh[-1])
    protected = None
    suffixes = []
    limits = {}
    revisit = []
    if confirmed and bank is not None:
        # Preserve chronological order when conflicting labels arrive in
        # the same batch, before shuffling for stochastic optimization.
        suffixes = [entry for game in games for entry in getattr(game,"branch_comparisons",())]
        remember(bank,[*compared,*suffixes],trials=trials)
        if games:
            from learner.accumulation import Ledger
            if ledger is None:
                ledger = Ledger()
            games[-1].counts.update(ledger.observe(games))
            limits,refresh = ledger.plan(bank)
            # A new independent result can unlock an older comparison.
            # Review its policy once, without replaying its game return.
            incoming = {id(item) for item in (*compared,*suffixes)}
            for item in bank:
                (pos,prior,_),(a,b,d) = item
                if id(item) not in incoming and (id(pos),a,b,d>0) in refresh:
                    revisit.append(((pos,prior,0.),item[1]))
            games[-1].counts.update(family_revisited=len(revisit),family_supported=len(limits))
        if bank:
            from learner.revision import protect_policy
            protected = protect_policy(model,bank)
        retained = {id(item) for item in bank}
        suffixes = [item for item in suffixes if id(item) in retained]
        fresh = [item if item[1] is None or id(item) in retained else (item[0],None) for item in fresh]
    rng.shuffle(fresh)
    # Store the actual estimate. Only the matched pair carries a label.
    memory.extend(row for row,_ in fresh)
    pool = list(memory)
    inspection = None
    controls = pool
    if confirmed and (bank or compared or repairs or any(getattr(g,"estimates",None) for g in games)):
        from learner.distillation import observations
        weak = [*list(trials or ()),*((row,test) for g in games for row,test,_ in observations(g))]
        inspection = PolicyCheck(model,pool,bank or compared,repairs,exclude=weak,limits=limits)
        controls = inspection.controls(pool)
    size = args.batch_size
    metrics = []
    def step(items):
        if confirmed:
            pairs = [(i,*test) for i,(_,test) in enumerate(items) if test is not None]
            metrics.append(update(model,optimizer,[row for row,_ in items],pairs,independent_value=True,
                                  verified=[test is not None for _,test in items],
                                  value_only=not pairs,limits=limits))
            return
        pairs = [(i,*test) for i,(_,test) in enumerate(items) if test is not None]
        metrics.append(update(model,optimizer,[row for row,_ in items],pairs))

    # Every current multi-action window receives gradients, even when
    # the requested number of extra updates or the replay capacity is small.
    # Decisions observed only on a sampled continuation carry no played
    # outcome and must never enter the ordinary value replay memory.
    lessons = fresh+suffixes+revisit
    for i in range(0,len(lessons),size):
        step(lessons[i:i+size])
    if bank is not None:
        if not confirmed:
            bank.extend(compared)
        compared = list(bank)
    # A repeated draw from a short bank is not another experiment. The
    # review below can still revisit missed choices under its original cap.
    quota = size//3 if compared and not confirmed else 0
    while len(metrics)<args.updates*len(games):
        batch = [(pool[i],None) for i in rng.integers(len(pool),size=size-quota)]
        if quota:
            batch.extend(compared[i] for i in rng.integers(len(compared),size=quota))
        step(batch)
    if confirmed and bank:
        from learner.coach import review_policy
        if protected:
            training["policy_guard"] = protected(optimizer)
            if games:
                games[-1].counts.update(training["policy_guard"])
        training["review"] = review_policy(model,optimizer,bank,controls,rng,limits=limits)
    if confirmed and repairs:
        from learner.coach import review_policy
        training["recovery"] = review_policy(model,optimizer,repairs,controls,rng,
                                             protect=bank or (),relative=True)
    # Run last so that the trial cannot alter which ordinary reviews are
    # selected, and the guard also protects this batch's newly verified pairs.
    if confirmed and any(getattr(g,"estimates",None) for g in games):
        from learner.distillation import distill
        audit = distill(model,optimizer,trials,games,bank,controls)
        training["distillation"] = audit
    if inspection:
        audit = inspection.finish(optimizer)
        games[-1].counts.update(audit)
        if bank and ledger is not None:
            from learner.calibration import calibrate
            training["calibration"] = calibrate(model,bank,ledger,inspection,limits)
            games[-1].counts.update(training["calibration"])
        if audit.get("bounded_rejected"):
            for key in ("review","recovery","distillation"):
                record = training.get(key,{})
                for field in ("kept","switched","partial","expert_partial","expert_kept","expert_switched",
                              "expert_basics","expert_turn_head","expert_tactics"):
                    if field in record:
                        record[field] = 0
        if reviewed:=training.get("review"):
            games[-1].counts.update({k:v for k,v in reviewed.items() if k.startswith("expert_")})
            games[-1].counts.update(review_partial=reviewed.get("partial",0))
        if reviewed:=training.get("recovery"):
            games[-1].counts.update(defeat_switched=reviewed["switched"],defeat_lost=reviewed["lost"])
        if trial:=training.get("distillation"):
            games[-1].counts.update({"distill_"+k:trial[k] for k in
                ("collected","attempted","kept","checked_games","improved","regressed")})
    if getattr(model,"outlook",None) is not None:
        training["outlook"] = model.outlook.summary()
    return {**training, **{k:float(np.mean([m[k] for m in metrics])) for k in metrics[0]},
            "covered":len(fresh),"preferences":sum(len(g.preferences) for g in games)+len(suffixes),
            "updates":len(metrics)}


def changes(model, games, *, allow_unchanged=False):
    from learner.experience import choice_index, arm_index, arm_mass
    items = [(g.seed, p, prior, info) for g in games for p, prior, info in g.examples]
    if not items:
        return [], None
    results, delta = [], []
    for start in range(0, len(items), 64):
        part = items[start:start+64]
        after = infer(model, [entry[1] for entry in part])
        for (seed, position, old, item), (new, _) in zip(part, after, strict=True):
            entry = item.copy()
            labels = entry.pop("labels")
            index = choice_index(position,new)
            delta.append(float(np.abs(new-old).sum()/2))
            entry.update(seed=seed, before=labels[choice_index(position,old)], after=labels[index],
                         suggestion=labels[arm_index(position,entry.pop("suggested"))], played=labels[entry.pop("chosen")],
                         old_prob=arm_mass(position,old,index), new_prob=arm_mass(position,new,index))
            results.append(entry)
    if not np.isfinite(delta).all():
        raise RuntimeError("更新后出现无效的行动概率")
    # A batch with no confirmed preference can legitimately be value-only.
    if not allow_unchanged and max(delta) < 1e-8 and not any(g.counts.get("branches") for g in games):
        raise RuntimeError("更新未改变任何被检查的行动概率，请检查模型")
    results.sort(key=lambda x: (x.get("accepted",True),bool(x.get("control")),x["before"] != x["after"], x["after"] == x["suggestion"],
                                x["new_prob"]-x["old_prob"]), reverse=True)
    return results[:32], float(np.mean(delta))


def deck_identity(client, decks):
    setups, names, keys = pairings(client, DeckStore(), decks)
    digest = hashlib.sha256(json.dumps(setups, sort_keys=True).encode()).hexdigest()
    return setups, names, dict(rules=client.info()["rules"], schema=SCHEMA, decks=keys, definitions=digest)


EVIDENCE_VERSION = 3


def parent_identity(args, content):
    identity = dict(format=4 if args.recheck_worlds else 3, parent=args.parent,
                    parent_sha256=hashlib.sha256(content).hexdigest(),
                    comparisons=[args.search_rate, args.simulations], pairs=args.eval_pairs)
    if args.recheck_worlds:
        identity["evidence"] = dict(version=EVIDENCE_VERSION, recheck_worlds=args.recheck_worlds)
    return identity


def _upgrade_evidence(old, identity):
    expected = identity.get("evidence") or {}
    prior = old.get("evidence")
    return (expected.get("version") == EVIDENCE_VERSION and isinstance(prior,dict)
            and type(prior.get("version")) is int and prior["version"] in (1,2)
            and prior == dict(expected,version=prior["version"]))


def _pace_record(stored, binding, *, resuming, upgrade):
    """Discard trust learned from retired labels without relaxing settings checks."""
    if stored and stored.get("binding") != binding:
        if resuming:
            prior = stored.get("binding") or {}
            if not (upgrade and _upgrade_evidence(prior,binding)
                    and dict(prior,evidence=binding["evidence"]) == binding):
                raise ValueError("自适应推演的规则、构筑或推演设置不一致")
        stored = None
    if upgrade:
        return None
    if resuming and not stored:
        raise ValueError("续练存档缺少自适应推演记录")
    if stored and not resuming:
        return dict(stored,checks=[],due=0)
    return stored


def candidate_start(runs, args, identity):
    """Import learning state only. Deal new games and keep the verified opponent independent."""
    from io import BytesIO
    source = runs / args.from_candidate
    marker, weights, state = (source/n for n in ("complete.json", "candidate.pt", "latest.pt"))
    if any(not p.is_file() or p.resolve() != p for p in (marker, weights, state)):
        raise ValueError("候选缺少完整训练记录，无法续练")
    meta = json.loads(marker.read_text("utf-8"))
    count = meta.get("games")
    if (meta.get("promoted") is not False or type(count) is not int or count <= 0
            or meta.get("target") != count or meta.get("parent") != args.parent):
        raise ValueError("请选择与当前对照版匹配、已完成且未晋级的候选")
    raw = weights.read_bytes()
    candidate = torch.load(BytesIO(raw), map_location="cpu", weights_only=True)
    old = torch.load(state, map_location="cpu", weights_only=True)
    required = ("format", "rules", "schema", "definitions", "decks", "parent", "parent_sha256",
                "comparisons")
    upgrade = _upgrade_evidence(old, identity)
    if not upgrade:
        required += ("evidence",)
    if (old.get("format") != 4 or any(old.get(k) != identity[k] for k in required)
            or old.get("games") != count or old.get("target") != count or old.get("pending") != 0
            or candidate.get("games") != count or candidate.get("schema") != identity["schema"]
            or old["model"].keys() != candidate["model"].keys()
            or not all(torch.equal(v, candidate["model"][k]) and torch.isfinite(v).all()
                       for k,v in old["model"].items())):
        raise ValueError("候选与存档、规则、构筑、比较设置或实战版不符")
    info = dict(source=args.from_candidate, games=count, sha256=hashlib.sha256(raw).hexdigest(),
                count=0 if upgrade else len(old["experience"]["labels"]), weights_only=upgrade)
    return old, info


def with_compositions(memory, bank, setups):
    """Upgrade only old samples whose original, hash-checked list is unambiguous."""
    from learner.consequences import Position
    from learner.features import _card_id, _tag, starting_deck
    rows = list(memory) + [row for row, test in bank]
    if all(getattr(p, "deck", None) is not None for p, _, _ in rows):
        return 0
    builds = {}
    for setup in setups:
        cards = {card["id"]: card for card in setup["cards"]}
        for d in setup["decks"]:
            key = _card_id(d["leader"])
            counts = Counter(d["cards"])
            versions = builds.setdefault(key, {})
            signature = tuple(sorted(counts.items()))
            if signature not in versions:
                versions[signature] = starting_deck(counts, cards)

    def upgrade(row):
        pos, policy, z = row
        if getattr(pos, "deck", None) is not None:
            return row
        tags, values = pos[:2]
        leader = tags[(tags[:,0] == _tag("zone","leader")) & (values[:,0] == 1), 1]
        versions = builds.get(int(leader[0]), {}) if len(leader) == 1 else {}
        if len(versions) != 1:
            return None
        return Position(pos, getattr(pos, "facts", None), next(iter(versions.values()))), policy, z

    updated = [new for row in memory if (new := upgrade(row)) is not None]
    compared = [(new, test) for row, test in bank if (new := upgrade(row)) is not None]
    memory.clear()
    memory.extend(updated)
    bank.clear()
    bank.extend(compared)
    return len(rows) - len(memory) - len(bank)


def retire_stale_offers(setups, memory, bank, trials):
    """Never shift action indices in a previously scored position."""
    from learner.features import field_fees, stale_field_offer
    fees = field_fees(setups)
    removed = {}
    for name, rows in (("memory", memory), ("bank", bank), ("trials", trials)):
        fresh = [entry for entry in rows if not stale_field_offer(
            entry[0] if name == "memory" else entry[0][0], fees)]
        removed[name] = len(rows) - len(fresh)
        rows.clear()
        rows.extend(fresh)
    return removed


def enable_finishing(model, reference, optimizer):
    """Upgrade Adam by parameter identity, in the order used by a fresh load."""
    if model.finishing is not None:
        return False
    # A pre-isolation specialist may already contain a rule reader. Reinsert
    # it after the new scorer, exactly like Network._configure. Adam states
    # are keyed by parameter object until serialization.
    reader = model.rule_adapter
    if reader is not None:
        del model.rule_adapter
    try:
        model.enable_finishing(reference)
    finally:
        if reader is not None:
            model.rule_adapter = reader
    optimizer.param_groups[0]["params"] = [p for p in model.parameters() if p.requires_grad]
    return True


def enable_rule_learning(model, optimizer):
    """Add a frozen, tested card reader after restoring the original Adam state."""
    from learner.rule_course import prepare
    if model.rule_adapter is not None:
        raise ValueError("已有规则模型不能用新读卡器覆盖")
    lesson = prepare()
    with torch.random.fork_rng(devices=[]):
        # Preserve sampling and other random streams through the upgrade.
        branch = model.enable_rules(lesson["reader"])
    optimizer.param_groups[0]["params"].extend(p for p in branch.parameters() if p.requires_grad)
    stats = lesson["report"]
    return {k:stats[k] for k in ("schema","identity","cards","trainCards","trainScenes","testScenes")} | {
        "examCards":stats["printed"]["cards"],"examActions":stats["scenes"]["actions"]}


def train(args, folder):
    started = time.perf_counter()
    path = folder / "latest.pt"
    saved = torch.load(path, map_location="cpu", weights_only=True) if path.exists() else {}
    planning = getattr(args,"planning","full")
    if saved and saved.get("planning","full") != planning:
        raise ValueError("续练时请保留原有推演模式")
    seed = args.seed if args.seed is not None else saved.get("seed", 20261225)
    start = total = saved.get("games", 0)
    goal = args.until or start + (args.games or 16)
    if args.parent:
        if (folder/"complete.json").exists():
            if saved and total==goal and saved.get("parent")==args.parent:
                print("本次训练与验证已完成")
                return
            raise ValueError("该批训练已经结束，请使用新的训练编号")
        if saved and saved["target"]!=goal:
            raise ValueError("续练时请保留本批原目标")
        if not saved and (folder/"policy.pt").exists():
            raise ValueError("不能覆盖已有模型")
    device = ("cuda" if torch.cuda.is_available() else "cpu") if args.device == "auto" else args.device
    torch.manual_seed(seed)
    rng = np.random.default_rng(seed)
    with Client(timeout=60) as client:
        setups, names, identity = deck_identity(client, args.decks or saved.get("decks", DEFAULT_DECKS))
        exam, exam_names = setups, names
        if identity["decks"] == DEFAULT_DECKS:
            exam, exam_names, holdout = deck_identity(client, EXAM_DECKS)
            identity.update(eval_decks=holdout["decks"], eval_definitions=holdout["definitions"])
        identity.update(format=FORMAT, seed=seed)
    if args.parent:
        from learner.opponent import is_verified
        source = ROOT / "runs" / args.parent
        if not is_verified(source):
            raise ValueError("训练起点未通过实战验收或文件已损坏")
        content = (source/"policy.pt").read_bytes()
        # Resume an already-started v3 trial with its original evidence rules.
        if saved and saved.get("format")==3:
            args.recheck_worlds = None
        identity.update(parent_identity(args, content))
    if args.from_candidate:
        identity["from_candidate"] = args.from_candidate
    if saved and (saved.get("from_candidate") != args.from_candidate
                  or any(saved.get(k) != v for k, v in identity.items()
                         if k != "evidence" or not _upgrade_evidence(saved,identity))):
        raise ValueError("与存档的牌表、规则、特征或种子不一致，请换用新的 --run 名称")
    model = Network().to(device)
    if saved:
        model.load_state_dict(saved["model"])
    elif args.parent:
        from io import BytesIO
        parent = torch.load(BytesIO(content),map_location="cpu",weights_only=True)
        if parent["schema"] != SCHEMA:
            raise ValueError("训练起点版本不一致")
        model.load_state_dict(parent["model"],strict=True)
    # Freeze the comparison policy before adding any new inputs or loading a candidate.
    reference = saved.get("reference", deepcopy(cpu_weights(model)))
    inherited = None
    previous_state = saved
    if args.from_candidate and not saved:
        previous_state, inherited = candidate_start(folder.parent, args, identity)
        model.load_state_dict(previous_state["model"], strict=True)
    if args.parent:
        # Keep the historical Adam layout. Only the reversible review on
        # independent matched comparisons may train the inherited experts.
        for head in (model.tactics, model.turn_head, model.basics):
            if head is not None:
                head.requires_grad_(False)
    optimizer = torch.optim.AdamW((p for p in model.parameters() if p.requires_grad),
                                  lr=.00009 if args.parent else .00045, weight_decay=.01)
    memory = deque(maxlen=MEMORY)
    bank = deque(maxlen=LIMIT)
    trials = deque(maxlen=LIMIT)
    rotation = previous_state.get("practice")
    upgrade = _upgrade_evidence(previous_state, identity)
    ledger_payload = None
    if upgrade:
        # Earlier comparisons lack the new attribution checks. Their targets
        # also survive in replay memory, scheduling and optimizer momentum.
        rotation = None
        print("沿用旧版网络和已有进度。旧复验记录不参与本轮学习，重新积累优化器和推演经验。",flush=True)
    elif previous_state:
        optimizer.load_state_dict(previous_state["optimizer"])
        memory.extend(unpack(previous_state["memory"]))
        if args.parent:
            bank.extend(restore_comparisons(previous_state["experience"]))
            ledger_payload = previous_state.get("ledger")
            if "trials" in previous_state:
                trials.extend(restore_comparisons(previous_state["trials"]))
    elif args.parent:
        source_name, earlier, rotation, ledger_payload = previous_pairs(
            folder,identity,schedule=True,ledger=True)
        if earlier or ledger_payload is not None:
            bank.extend(earlier)
            inherited = {"source":source_name, "count":len(earlier)}
    ledger = None
    if args.recheck_worlds:
        from learner.accumulation import Ledger
        ledger = Ledger.restore(ledger_payload)
    del ledger_payload
    if saved:
        inherited = saved.get("inherited")
        rng.bit_generator.state = saved["rng"]
    if previous_state.get("deck_schema") not in (None, DECK_SCHEMA):
        raise ValueError("训练档中的构筑输入版本不兼容")
    if previous_state.get("odds_schema") not in (None, ODDS_SCHEMA):
        raise ValueError("训练档中的抽牌概率版本不兼容")
    if model.deck_reader is None:
        # Adam's existing state still addresses exactly the old parameters.
        # New parameters are appended in the same order as a native checkpoint.
        reader = model.enable_deck()
        optimizer.param_groups[0]["params"].extend(reader.parameters())
    elif model.deck_reader.stock is None:
        optimizer.param_groups[0]["params"].extend(model.deck_reader.enable_stock().parameters())
    if args.parent and args.recheck_worlds and model.finishing is None:
        enable_finishing(model, model.state_dict() if saved else reference, optimizer)
        print("零血进攻已独立学习，沿用原有评分，只有复核过的比较会更新打法。", flush=True)
    if args.recheck_worlds:
        model.separate_experts()
        remember(bank,(),trials=trials)
    source_info = previous_state or (parent if args.parent else {})
    rule_course = source_info.get("ruleCourse")
    if not saved and model.rule_adapter is None:
        rule_course = enable_rule_learning(model,optimizer)
        print(f'已接入规则预训练，独立检验 {rule_course["examCards"]} 张后，'
              f'补学至全部 {rule_course["cards"]} 张卡。规则分支将随对局学习取舍。',flush=True)
    del source_info
    identity.update(deck_schema=DECK_SCHEMA, odds_schema=ODDS_SCHEMA)
    practice = Schedule(setups,rotation) if args.recheck_worlds else None
    pacing = None
    if planning == "adaptive":
        from learner.pacing import Experience
        if not practice or not args.plan_per_seat:
            raise ValueError("自适应推演需要能独立复验的续练任务")
        # Only inherit from the exact source of these weights. Never pick up
        # another candidate's trust simply because it has the same card pool.
        binding = dict(rules=identity["rules"],schema=SCHEMA,definitions=identity["definitions"],
                       evidence=identity["evidence"],plan_per_seat=args.plan_per_seat)
        source_state = previous_state if previous_state else parent
        stored = _pace_record(source_state.get("pace_state"),binding,
                              resuming=bool(saved),upgrade=upgrade)
        pacing = Experience(stored, window=practice.history.maxlen)
        del stored, source_state
        print(f"自适应推演已开启，参考最近 {len(pacing.history)} 局。关键攻防和正式验收保留完整推演。",flush=True)
    skipped = with_compositions(memory, bank, setups)
    retired = retire_stale_offers(setups, memory, bank, trials)
    if any(retired.values()):
        print(f"排除旧版费用不足仍可发动的局面，普通选择 {retired['memory']}，"
              f"已验证比较 {retired['bank']}，待验证比较 {retired['trials']}。", flush=True)
    if inherited and not saved:
        inherited["count"] = len(bank)
        print(f"已恢复 {inherited['source']} 的 {len(bank)} 条比较和 {len(memory)} 个选择。",flush=True)
    if skipped:
        print(f"跳过 {skipped} 条无法唯一确定原构筑的旧记录。",flush=True)
    del previous_state
    verified = None
    if args.recheck_worlds:
        verified = Network()
        verified.load_state_dict(reference,strict=True)
        verified.eval()
    base = saved.get("reference_games", 0)
    evaluated = saved.get("evaluated", 0)
    tests = saved.get("tests", [])
    # When recovering during the final holdout, replay exactly that evaluation.
    pending = saved.get("pending", 0) if saved.get("target")==goal else 0
    target = saved.get("target")
    previous = saved.get("report", {}) if target == goal else {}
    environment = saved.get("environment")
    analysis = None
    try:
        from learner import metaarchive
        environment = metaarchive.create(args.run, identity, setups, exam, environment)
        track_environment = True
    except Exception as error:
        # Preserve unknown ledger versions in the snapshot. Never block play.
        track_environment = False
        print(f"环境记录初始化失败，训练继续。{error}", flush=True)
    del saved
    counts = Counter(previous.get("counts", {}))
    for source, count in retired.items():
        if count:
            counts["stale_" + source] += count
    depth = previous.get("depth", 0)
    budget = Budget(args.search_rate,args.simulations,args.depth,args.rollout_weight,
                    matched=bool(args.parent),recheck_worlds=args.recheck_worlds or 0,
                    plan_per_seat=args.plan_per_seat)
    plan_examples = list(previous.get("plan_examples",[]))
    if args.plan_per_seat:
        print(f"每人每局最多发起 {args.plan_per_seat} 次实战推演，后续执行和下回合复查另计，换边双方同预算。",flush=True)
    repairs = list(previous.get("repairs",[]))
    control_examples = list(previous.get("control_examples",[]))
    review_totals = Counter(previous.get("review_totals",{}))
    origin = previous.get("start", start)
    print(f"{args.run}　{total} → {goal} 局，{args.workers} 个模拟器，更新设备 {device}", flush=True)
    if exam is not setups:
        print(f"热门牌库共 {len(PRESETS)} 套，训练 {len(names)} 种对阵，另留 {len(exam)} 种对阵检验。", flush=True)
    else:
        print("  /  ".join(names), flush=True)
    if args.parent:
        print(f"从 {args.from_candidate or args.parent} 继续学习。全部多选决策用于训练，另抽取 {args.search_rate:.1%} 比较到终局。",flush=True)
    if verified is not None:
        print(f"每手初筛 {args.simulations//2} 组暗牌，有差异再发 {args.recheck_worlds} 组复测。"
              "有其他合法路线时，再与预先选定的第三手比较。",flush=True)
        print("正常轮转中最多两成补练薄弱对阵、一成优先复核易错操作。证据不足时照常轮转。",flush=True)

    def snapshot():
        if rule_course:
            report["ruleCourse"] = rule_course
        if track_environment:
            batches = environment["batches"]
            report["environment"] = dict(start=batches[0]["start"] if batches else None,
                tracked=sum(b["end"]-b["start"]+1 for b in batches), pool=environment["pool"])
        write(path, {**identity, "games":total, "model":cpu_weights(model),"ruleCourse":rule_course,
                     "planning":planning,
                     "pace_state":dict(pacing.state_dict(),binding=binding) if pacing else None,
                     "environment":environment,
                     "ledger":ledger.dump() if ledger is not None else None,
                     "trials":save_comparisons(trials),
                     "optimizer":optimizer.state_dict(), "memory":pack(memory),
                     "rng":rng.bit_generator.state, "reference":reference, "reference_games":base,
                     "tests":tests, "evaluated":evaluated, "pending":pending, "target":goal,
                     "practice":practice.state_dict() if practice else None,
                     "inherited":inherited,"experience":save_comparisons(bank),"report":report})

    def publish():
        nonlocal analysis
        from learner.summary import markdown
        if args.parent and total==goal and not pending and bank:
            from learner.experience import alignment_details
            report["alignment"] = alignment_details(bank,reference,model)
        write(folder/"metrics.json", report)
        summary = markdown(report)
        if track_environment:
            try:
                from learner.metareport import publish as publish_analysis
                data = metaarchive.project(environment,total,goal,tests)
                analysis = publish_analysis(folder, data, analysis)
                tracked = report.get("environment", {}).get("tracked", 0)
                summary += (f"\n\n## 环境观察\n\n本轮可按构筑追溯 {tracked}/{total} 局自对弈。"
                            "[查看常规战绩、补练、换边与对阵表](../环境分析/环境分析.html)（最近更新的训练任务）。\n")
            except Exception as error:
                analysis = None
                print(f"环境报告生成失败，可从训练档恢复。训练继续。{error}", flush=True)
                summary += "\n\n本次环境报告未刷新。可双击 07 环境分析 重新生成。\n"
        write(folder/"训练总结.md", summary)
        policy = dict(model=cpu_weights(model), games=total, schema=SCHEMA,
                      deck_schema=DECK_SCHEMA, odds_schema=ODDS_SCHEMA)
        if rule_course:
            policy["ruleCourse"] = rule_course
        if not args.parent:
            write(folder/"policy.pt", policy)
            return
        if total != goal or pending:
            return
        if pacing:
            policy["pace_state"] = dict(pacing.state_dict(),binding=binding)
        write(folder/"candidate.pt",policy)
        if bank or practice:
            write(folder/"comparisons.pt",dict(identity=identity,
                  ledger=ledger.dump() if ledger is not None else None,
                  practice=practice.state_dict() if practice else None,**save_comparisons(bank)))
        result = report.get("eval") or {}
        promoted = bool(result.get("promote"))
        if verified is not None:
            promoted = promoted and bool(report.get("regression",{}).get("passed"))
        complete = dict(games=total,target=goal,parent=args.parent,promoted=promoted,
                        candidateSha256=hashlib.sha256((folder/"candidate.pt").read_bytes()).hexdigest())
        if complete["promoted"]:
            write(folder/"policy.pt",policy)
            complete["policySha256"] = hashlib.sha256((folder/"policy.pt").read_bytes()).hexdigest()
        write(folder/"complete.json",complete)

    def elapsed():
        return round(previous.get("seconds", 0) + time.perf_counter()-started, 2)

    if total >= goal and not pending:
        if args.parent and previous:
            report = previous
            publish()
        print("已达到目标")
        return
    with workers(min(args.workers, max(1, goal-start,pending))) as execute:
        while total < goal or pending:
            if not pending:
                size = min(args.parallel, goal-total)
                chunk = max(1, (args.parallel + args.workers-1)//args.workers)
                plan = (practice.plan(total,size) if practice else
                        [(j%len(setups), (j//len(setups))%2, None) for j in range(total,total+size)])
                by_deck = {}
                for j,(deck,first,focus) in enumerate(plan,total):
                    episode = Episode(game_seed(seed,j,False),first,focus=focus)
                    if pacing:
                        episode.targeted = practice.last_kinds[j-total] == "targeted"
                    by_deck.setdefault(deck,[]).append(episode)
                groups = [(deck,group[k:k+chunk]) for deck,group in by_deck.items()
                          for k in range(0,len(group),chunk)]
                # Keep the default budget for promotion, practice, and all
                # post-game comparisons. Freeze allocations before this batch.
                online = replace(budget, pacing=pacing.profile()) if pacing else budget
                games = schedule(execute, setups, groups, cpu_weights(model), None, online, True)
                performance = getattr(execute, "last_batch", None)
                if performance:
                    print(f"本批 {size} 局分为 {performance['blocks']} 组独立复验，"
                          f"并行任务用时 {performance['seconds']:.1f} 秒，"
                          f"工作进程占用率 {performance['occupancy']:.1%}。",flush=True)
                    if "longest_deal_seconds" in performance:
                        steps = sum(g.counts.get("plan_steps", 0) for g in games)
                        idle = (performance["idle_before_last_deal_worker_seconds"] +
                                performance["idle_after_last_deal_worker_seconds"])
                        print(f"局中推演共 {steps:,} 步，最长一局含推演 {performance['longest_deal_seconds']:.1f} 秒，"
                              f"最长一组赛后复验 {performance['longest_review_seconds']:.1f} 秒，"
                              f"平均每个进程等其他任务完成 {idle/performance['workers']:.1f} 秒。", flush=True)
                if practice:
                    # Restore chronological order after parallel grouped execution.
                    finished = {g.seed:g for g in games}
                    games = [finished[game_seed(seed,j,False)] for j in range(total,total+size)]
                    for (deck,_,_),g in zip(plan,games,strict=True):
                        practice.observe(deck,g.signals)
                if pacing:
                    pacing.observe(games)
                    batch_stats = sum((g.counts for g in games),Counter())
                    print(f"本批有 {batch_stats['pace_eligible']} 处简单选择，"
                          f"自适应推演省去 {batch_stats['pace_skipped']} 次额外长线复查，"
                          f"保留抽查 {batch_stats['pace_audited']} 次，抽查改选 {batch_stats['pace_audit_changed']} 次。",
                          flush=True)
                if track_environment:
                    try:
                        metaarchive.capture(environment, total, games, plan,
                            practice.last_kinds if practice else ["regular"] * size,
                            [game_seed(seed,j,False) for j in range(total,total+size)], args.plan_per_seat)
                    except Exception as error:
                        print(f"本批逐局记录缺失，训练继续。{error}", flush=True)
                losses = learn(model, optimizer, memory, games, rng, args,bank,trials,ledger=ledger)
                if rule_course:
                    for g in games:
                        for pos,_,_ in g.samples:
                            r = getattr(pos,"rules",None)
                            if r is not None:
                                counts["rule_positions"] += 1
                                counts["rule_annotated"] += int(r.facts.any())
                if args.parent:
                    counts["covered"] += losses["covered"]
                if losses.get("review"):
                    review_totals.update(losses["review"])
                if any(g.terminal_audit is not None for g in games):
                    numbers = {game_seed(seed,j,False):j+1 for j in range(total,total+size)}
                    for g in games:
                        if g.terminal_audit is not None:
                            archive(folder, numbers[g.seed], g, counts)
                counts["terminal_audited_games"] += len(games)
                for g in games:
                    depth = max(depth, g.depth)
                    plan_examples.extend(g.foresight)
                    counts.update(g.counts)
                    counts["steps"] += g.final["revision"]
                    counts["win_first"] += g.final["winner"] == g.first
                    counts["end_"+g.final["reason"]] += 1
                plan_examples = plan_examples[-12:]
                total += size
                checkpoint = args.eval_every and total//args.eval_every > (total-size)//args.eval_every
                if total == goal:
                    pending = args.eval_pairs
                elif checkpoint:
                    pending = min(8, args.eval_pairs)
                if verified is not None and (total==goal or pending):
                    from learner.revisit import revisit
                    print(f"{total}/{goal} 局已训练，开始用独立练习检查改选。",flush=True)
                    check = revisit(execute,folder,args,setups,verified,model,optimizer,cpu_weights(model),
                                    bank,memory,rng,budget,total)
                    # Keep a compact summary in checkpoints. The detailed log
                    # contains no private hands or release-exam examples.
                    write(folder/f"revisit-{total}.json",check)
                    repairs.append({k:val for k,val in check.items() if k!="comparisons"})
                    print(f"复核 {check['tried']} 处改选，采信 {check['accepted']} 条。",flush=True)
                if pacing and pacing.due and (total == goal or checkpoint):
                    duel = pacing.check(execute,setups,cpu_weights(model),seed,budget,total,
                                        counts,final=total == goal)
                    if duel:
                        active = duel["active_pairs"]
                        result = (f"其中 {active} 组实际省算，自适应一方赢 {duel['active_wins']}/{2*active} 场。"
                                  if active else "双方都做了完整推演，无法判断省算的影响。")
                        print(f"同模型换边对照 {duel['pairs']} 组。" + result
                              + ("已恢复全量推演，重新积累经验。" if duel["reset"] else ""),flush=True)
                examples, shift = changes(model, games, allow_unchanged=bool(args.recheck_worlds))
                for row in examples:
                    if row.get("control") and not row["accepted"]:
                        control_examples.append({key:row[key] for key in (
                            "leader","vs","turn","revision","seed","tested","control")})
                control_examples = control_examples[-4:]
                report = dict(games=total, start=origin, target=goal, batch=size, pairings=names,parent=args.parent,
                              deck_schema=DECK_SCHEMA, odds_schema=ODDS_SCHEMA, skipped_ambiguous=skipped,
                              practice=practice.summary() if practice else None,
                              control_examples=control_examples,
                              plan_examples=plan_examples,
                              counts=dict(counts), examples=examples, eval=None, reference=base,
                              loss=losses, shift=shift, depth=depth, seconds=elapsed(), tests=tests,
                              config=vars(args), samples=len(memory), pending=pending,inherited=inherited,
                              comparisons=len(bank),repairs=repairs,review_totals=dict(review_totals))
                if performance:
                    report["parallel_review"] = performance
                if pacing:
                    report["pacing"] = pacing.summary()
                if verified is not None and total==goal and not pending:
                    from learner.regression import assess
                    report["regression"] = assess(folder,args,exam,verified,model,games=128)
                    report["seconds"] = elapsed()
                if exam is not setups:
                    report.update(deck_count=len(PRESETS), eval_pairings=exam_names)
                write(folder/"最近一局.json", games[0].log)
                snapshot()
                publish()
                evidence = (f"　复验 {counts['rechecked']}　采信 {counts['accepted']}"
                            if verified is not None else "")
                print(f"{total}/{goal}　有效选择 {counts['decisions']}　搜索 {counts['searched']}{evidence}　"
                      f"策略变化 {shift or 0:.4f}　用时 {elapsed():.0f} 秒", flush=True)
            else:
                report = previous.copy() if total == start else report
                print(f"开始独立换边验证，{pending} 组，共 {pending*2} 场", flush=True)
                result = evaluate(execute, exam, cpu_weights(model), reference, seed, evaluated, pending, args)
                if verified is not None and total==goal:
                    from learner.regression import assess
                    from learner.revisit import verdict
                    check = assess(folder,args,exam,verified,model,games=128)
                    result = verdict(result,check)
                    report["regression"] = check
                    print(f"独立场面检查 {check['windows']} 处，通过 {check['passed']}",flush=True)
                evaluated += pending
                pending = 0
                tests.append(dict(games=total, reference=base, final=total == goal, **result))
                report.update(eval=result, tests=tests, pending=0, seconds=elapsed())
                if result["promote"] and not args.parent:
                    base = total
                    reference = deepcopy(cpu_weights(model))
                    write(folder/"champion.pt", dict(model=reference, games=base, schema=SCHEMA))
                snapshot()
                publish()
                print(f"验证赢 {result['wins']}/{2*result['pairs']}，双胜 {result['sweep']}，"
                      f"各胜一场 {result['split']}，双负 {result['swept']}，晋级 {result['promote']}",
                      flush=True)
    print(folder/"训练总结.md", flush=True)


def main():
    args = options()
    torch.set_num_threads(1)
    if args.list_decks:
        with Client() as c:
            for deck in DeckStore().list(c)["decks"]:
                print(deck["id"], deck["name"], "可用" if deck["valid"] else "草稿")
        return
    folder = ROOT / "runs" / args.run
    if folder.resolve() != folder:
        raise ValueError("请勿使用目录链接")
    folder.mkdir(parents=True, exist_ok=True)
    with exclusive(folder):
        train(args, folder)


if __name__ == "__main__":
    main()
