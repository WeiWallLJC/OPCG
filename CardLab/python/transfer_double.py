"""Freeze a two-card holdout using only the two single-card input panels."""
from collections import Counter, defaultdict
from hashlib import sha256
import json

from cardlab import BatchError, Client
from learner.drills import fingerprint
from recover_specialist_scenes import _evidence, _same_inputs
from verify_situation_transfer import FOLDER, _deal, _exclude, _indices, _log, _replay, _same_public


def _singles(source, suffix):
    path = FOLDER/f"{source}{suffix}-panel.json"
    if path.resolve()!=path:
        raise ValueError("单张换牌面板不能使用链接")
    panel = json.loads(path.read_text("utf-8"))
    if panel["source"]!=source:
        raise ValueError("两个面板必须来自同一份专项存档")
    grouped = defaultdict(list)
    for row in panel["rows"]:
        if type(row["seed"]) is not int or type(row["rev"]) is not int:
            raise ValueError("面板对局编号或步骤无效")
        grouped[row["seed"],row["rev"]].append(row)
    return grouped


def _compatible(first,last,seat):
    a,x,y = first["swap"]
    b,i,j = last["swap"]
    # A repeated deck slot would be a three-card rotation. A card returned
    # to the hand by the other swap would leave a one-card test in disguise.
    return (a==b==seat and len({x,y,i,j})==4 and
            not {first["remove"],last["remove"]} & {first["add"],last["add"]})


def _replaced(before,after,first,last,pinned):
    if len(before)!=len(after) or len(before)<2:
        return False
    changes = [i for i,(a,b) in enumerate(zip(before,after)) if a!=b]
    if len(changes)!=2 or changes[1]!=len(before)-1 or pinned.intersection(changes):
        return False
    removed = [first["remove"],last["remove"]]
    added = [first["add"],last["add"]]
    # Check physical slots and the net unordered difference independently.
    return ([before[i] for i in changes]==removed and [after[i] for i in changes]==added
            and Counter(before)-Counter(after)==Counter(removed)
            and Counter(after)-Counter(before)==Counter(added))


def _pair_order(first,last):
    return sha256(f'double-v1/{first["position"]}/{last["position"]}'.encode()).digest()


def prepare_double(source,data):
    if source!=data["identity"]["run"]:
        raise ValueError("训练存档和换牌面板来源不符")
    early,late = _singles(source,"-earlier"),_singles(source,"")
    if not early or early.keys()!=late.keys():
        raise ValueError("两个单卡面板的原始局面不匹配")
    old,records = _exclude(data),_evidence(data)
    seen,rows = set(),[]
    with Client(timeout=180) as client:
        for seed,rev in sorted(early):
            log = _log(seed)
            catalog = {c["id"]:c for c in log["setup"]["cards"]}
            root = _replay(client,log,rev,catalog)
            client.drop("probe")
            (a,b,d), = [test for p,test in records[seed] if _same_inputs(root.position,p)]
            keys = [[root.moves[i]["key"],root.moves[i].get("donIds",[])]
                    for i in ((a,b) if d>0 else (b,a))]
            before = root.view["me"]["hand"]
            pinned = {root.moves[i].get("hand",-1) for i in (a,b)}
            seat = root.view["actor"]
            first_rows,last_rows = early[seed,rev],late[seed,rev]
            if any(r["keys"]!=keys or r["turn"]!=root.view["turn"] for r in first_rows+last_rows):
                raise ValueError("单卡面板的对照动作或回合不符")
            start = len(rows)
            for first in sorted(first_rows,key=lambda r:r["position"]):
                # Rank without predictions or outcomes. At most one valid
                # double replacement per early-slot variant.
                for last in sorted(last_rows,key=lambda r:_pair_order(first,r)):
                    if not _compatible(first,last,seat):
                        continue
                    swap = [first["swap"],last["swap"]]
                    try:
                        point = _replay(client,log,rev,catalog,swap)
                    except BatchError as exc:
                        if next(iter(exc.failures.values())).code not in ("illegal","don","seat","actor","finished"):
                            raise
                        continue
                    finally:
                        client.drop("probe")
                    after = point.view["me"]["hand"]
                    hand = tuple(sorted(after))
                    if (hand in seen or not _same_public(root.view,point.view)
                            or not _replaced(before,after,first,last,pinned)
                            or _indices(point,keys) is None or fingerprint(point.position,rules=False) in old):
                        continue
                    seen.add(hand)
                    rows.append(dict(seed=seed,rev=rev,turn=root.view["turn"],swap=swap,keys=keys,
                                     remove=[first["remove"],last["remove"]],add=[first["add"],last["add"]],
                                     position=fingerprint(point.position).hex()))
                    break
            if len(rows)==start:
                raise ValueError(f"第 {rev} 步没有合法的独立双换手牌")
            print(seed,rev,"独立双换手牌",len(rows)-start,flush=True)
    if len({r["position"] for r in rows})!=len(rows):
        raise ValueError("双换面板包含重复场面")
    # _deal reserves existing draws before assigning fresh blocks. Reserve
    # both input panels' seeds without modifying either source panel.
    rows[0]["draws"] = [block for groups in (early,late) for singles in groups.values()
                        for row in singles for block in row["draws"]]
    _deal(rows,data,"transfer-double-v1")
    return dict(source=source,rows=rows)
