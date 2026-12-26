"""Independent local deck lab. The only path into DeckStore is explicit export."""
from __future__ import annotations

from copy import deepcopy
from hashlib import sha256
import json
import re
import secrets

from cardlab import ROOT, Client
from deckstore import PRESETS, DeckStore
from learner import buildsearch as search
from learner.metabuilds import read_weights, WEIGHTS
from learner.opponent import latest_verified, is_verified

VERSION = 1
COLORS = dict(Red="红", Yellow="黄", Green="绿", Blue="蓝", Purple="紫", Black="黑")
ROOT_NAME = "构筑研究"


def _folder(leader):
    if not isinstance(leader, str) or not re.fullmatch(r"[A-Z]+[0-9]*-[0-9]{3}", leader):
        raise ValueError("请选择有效领袖卡号。")
    folder = ROOT / "runs" / ROOT_NAME / leader
    if folder.resolve() != folder:
        raise ValueError("构筑目录不可使用链接。")
    return folder


def leaders():
    aliases = {k[5:].upper(): v.split(" · ")[0] for k, v in PRESETS.items()}
    with Client(timeout=60) as client:
        cards = client.request("cardCatalog")["cards"]
    return [dict(id=k, name=((aliases[k]+" · ") if k in aliases else "") + c["name"],
                 colors="".join(COLORS.get(color, color) for color in c["colors"]))
            for k, c in sorted(cards.items(), key=lambda x: (x[0] not in aliases, x[0]))
            if c["kind"] == "leader"]


def load(leader):
    file = _folder(leader) / "state.json"
    if not file.exists():
        return None
    state = json.loads(file.read_text("utf-8"))
    if state.get("leader") != leader or state.get("version") != VERSION:
        raise ValueError("构筑档不匹配，已保留原记录。")
    return state


def _pool():
    store = DeckStore(ROOT)
    return {key: store.load(key) for key in PRESETS}


def _weights(pool):
    path = ROOT / "runs" / "环境分析" / WEIGHTS
    path.parent.mkdir(parents=True, exist_ok=True)
    return read_weights(path, pool)


def _fingerprint(model, rules, pool):
    if not isinstance(model, str) or not re.fullmatch(r"(?:learn|basics)-[0-9]+", model):
        raise ValueError("请先完成基础训练并验收一个可用的对战模型。")
    folder = ROOT / "runs" / model
    if not is_verified(folder):
        raise ValueError("原构筑使用的实战模型缺失或未通过校验，已停止比较。")
    fingerprint = sha256((folder / "policy.pt").read_bytes())
    fingerprint.update(json.dumps([rules, sorted((k, d["leader"], d["cards"]) for k,d in pool.items())],
                                  sort_keys=True).encode())
    return fingerprint.hexdigest()


def _brief(state):
    return {key: deepcopy(value) for key, value in state.items() if key != "search"}


def _save(folder, state, progress):
    from learner.storage import write
    state["progress"] = progress
    write(folder / "state.json", state)


def setup(leader):
    from learner.storage import exclusive
    from learner.construction import Builder
    folder = _folder(leader)
    folder.mkdir(parents=True, exist_ok=True)
    with exclusive(folder):
        existing = load(leader)
        if existing:
            return _brief(existing)
        pool = _pool()
        model = latest_verified(ROOT)
        with Client(timeout=60) as client:
            fingerprint = _fingerprint(model, client.info()["rules"], pool)
            builder = Builder(client, pool, _weights(pool))
            draft = builder.build(leader)
            cards = draft["cards"]
            if not client.request("deckCheck", deck=dict(leader=leader, cards=cards))["valid"]:
                raise ValueError("初始构筑未通过模拟器校验。")
            names = {k: builder.catalog[k]["name"] for k in [leader, *cards]}
        state = dict(version=VERSION, leader=leader, model=model, fingerprint=fingerprint,
                     method=draft["method"], names=names, seed=secrets.randbelow(999_999_999)+1,
                     base=cards.copy(), cards=cards, rounds=0, games=0, accepted=0, active=None,
                     explored={}, tested={}, history=[], search=None)
        _save(folder, state, f"基础版已通过 50 张校验，固定 {model}，对手池有 {len(pool)} 副构筑。")
        return _brief(state)


def _summary(entry):
    return {k: v for k, v in entry.items() if k not in ("cards", "records")}


def _status(state):
    job = state["search"]
    stage = job["stage"]
    label, size = search.STAGES[stage]
    done = job["offset"] - sum(n for _, n in search.STAGES[:stage])
    current = [job["trials"][i] for i in job["survivors"]]
    state["active"] = _summary(max(current, key=lambda x: x["gained"]-x["lost"]))
    return f"第 {job['index']} 轮 · {label} {done}/{size} 组 · 还在比较 {len(current)} 个方案"


def _explain(state, job):
    lines = [f"# {state['leader']} 第 {job['index']} 轮构筑比较", "",
             f"固定实战模型 {state['model']}，原版对局由各候选共用。本轮实际打了 {job['games']} 局。",
             "胜局按每个方案实际参与的牌序统计。各方案参与轮数不同，最终决定只看胜出方案的新牌序复验。",
             "试验会同时改动多张牌，胜负说明整套变化的效果。", ""]
    for i, trial in enumerate(job["trials"], 1):
        lines.extend([f"## 方案 {i} · " + ("采用" if trial.get("adopted") else "保留原版"),
                      "", trial["changes"], "", trial["reason"], "",
                      f"共 {trial['pairs']} 组，原版赢 {trial['base_wins']} 局，试验版赢 {trial['trial_wins']} 局。",
                      trial["summary"], "", "| 对手 | 原版胜 | 试验版胜 | 组数 |", "| --- | ---: | ---: | ---: |"])
        for key in sorted({r["opponent"] for r in trial["records"]}):
            rows = [r for r in trial["records"] if r["opponent"] == key]
            name = PRESETS.get(key, key)
            lines.append(f"| {name} | {sum(r['base'] for r in rows)} | {sum(r['trial'] for r in rows)} | {len(rows)} |")
        lines.append("")
    return "\n".join(lines)


def _finish(folder, state):
    from learner.storage import write
    job = state["search"]
    state["retry"] = None
    for trial in job["trials"]:
        result = trial.get("confirmation")
        if (result and not result["accepted"] and not trial.get("retest")
                and result["gained"] > result["lost"]):
            state["retry"] = dict(cards=trial["cards"])
            trial["summary"] += " 下轮保留一次重新参试的机会，胜负从零开始。"
    record = folder / f"round-{job['index']:05d}.json"
    # Archive first. Replaying an interrupted last chunk writes the same filenames.
    write(record, dict(job, model=state["model"], leader=state["leader"], fingerprint=state["fingerprint"]))
    write(record.with_suffix(".md"), _explain(state, job))
    targets = set()
    state["rounds"] += 1
    adopted = None
    for trial in job["trials"]:
        state["history"].append(dict(_summary(trial), round=job["index"], adopted=bool(trial.get("adopted"))))
        if trial.get("target"):
            targets.add(trial["target"])
        for k in set(trial["add"].split("、")):
            score = state["explored"].setdefault(k, [0, 0])
            score[0] += trial["pairs"]
            score[1] += trial["trial_wins"] - trial["base_wins"]
        if trial.get("adopted"):
            adopted = trial
            state["cards"] = trial["cards"]
            state["accepted"] += 1
    for k in targets:
        state["tested"][k] = state["tested"].get(k, 0) + 1
    state["history"] = state["history"][-150:]
    state["active"] = state["search"] = None
    outcome = "采用 " + adopted["changes"] if adopted else "没有通过独立复验的方案，保留原版。"
    if state["retry"]:
        outcome += " 领先方案留待下轮重测。"
    return f"第 {job['index']} 轮完成，{outcome}"


def run(leader, rounds, workers, report, stop):
    from learner.buildarena import BuildArena
    from learner.construction import Builder
    from learner.storage import exclusive
    if type(rounds) is not int or rounds < 0 or type(workers) is not int or not 1 <= workers <= 4:
        raise ValueError("轮数不能为负，并行数请选 1 至 4。")
    if not load(leader):
        setup(leader)
    folder = _folder(leader)
    with exclusive(folder), Client(timeout=60) as client:
        state = load(leader)
        pool = _pool()
        if state["fingerprint"] != _fingerprint(state["model"], client.info()["rules"], pool):
            raise ValueError("已冻结的对手牌表、规则或模型发生变化，本次未混用不同条件的结果。")
        goal = state["rounds"]+rounds
        builder, weights = None, None
        with BuildArena(state["model"], workers=workers, plan=0) as arena:
            while not rounds or state["rounds"] < goal:
                if stop.is_set():
                    _save(folder, state, "已暂停。重新启动本领袖可从最近一组继续。")
                    report(_brief(state))
                    break
                job = state.get("search")
                if job is None:
                    current = _weights(pool)
                    if weights != current:
                        weights = current
                        builder = Builder(client, pool, weights)
                    trials = search.propose(builder, client, state)
                    for trial in trials:
                        for key in trial["cards"]:
                            state["names"][key] = builder.catalog[key]["name"]
                    state["search"] = search.begin(state, trials, weights)
                    _save(folder, state, _status(state))
                    report(_brief(state))
                    continue
                stage = job["stage"]
                end = sum(n for _, n in search.STAGES[:stage+1])
                # Bound pause latency and rework while sharing the baseline across trials.
                batch = max(1, min(8, (workers*12)//(len(job["survivors"])+1)))
                start = job["offset"]
                plan = job["plan"][start:min(end,start+batch)]
                original = dict(leader=leader, cards=job["original"])
                variants = [dict(leader=leader, cards=job["trials"][i]["cards"]) for i in job["survivors"]]
                results = arena.screen(original, variants, pool, plan)
                state["games"] += search.record(job, plan, results)
                status = _finish(folder, state) if search.advance(job) else _status(state)
                _save(folder, state, status)
                report(_brief(state))
    return _brief(state)


def export_deck(leader):
    state = load(leader)
    if not state:
        raise ValueError("请先生成基础构筑。")
    store = DeckStore(ROOT)
    deck = dict(leader=leader, cards=state["cards"])
    with Client(timeout=60) as client:
        if not client.request("deckCheck", deck=deck)["valid"]:
            raise ValueError("当前牌表没有通过模拟器校验，未导出。")
        names = {d["name"] for d in store.list(client)["decks"]}
        base = f"AI构筑 {leader} 第{state['rounds']}轮"
        name = base
        i = 1
        while name in names:
            i += 1
            name = f"{base} ({i})"
        store.call(client, dict(deck, op="saveDeck", name=name))
    return name
