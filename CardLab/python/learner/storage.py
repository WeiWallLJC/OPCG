"""Local, bounded replay memory and atomic snapshots with no pickled user objects."""
from __future__ import annotations

import json
import os
import tempfile
import time
from contextlib import contextmanager
from hashlib import blake2b
from pathlib import Path

import numpy as np
import torch


_RULE_MEMORY = "cardlab.rule-memory.v1"
_COPY_MEMORY = "cardlab.copy-groups.v1"


def _copies(groups, count):
    """Only local, disjoint action indices. Never infer copies from a card ID."""
    if not isinstance(groups,(tuple,list)):
        raise ValueError("同卡操作分组格式无效")
    seen = set()
    result = []
    for group in groups:
        if not isinstance(group,(tuple,list)) or len(group)<2:
            raise ValueError("同卡操作分组格式无效")
        for index in group:
            if type(index) is not int or not 0<=index<count or index in seen:
                raise ValueError("同卡操作分组下标无效")
            seen.add(index)
        result.append(tuple(group))
    return tuple(result)


def add_decision_inputs(digest, position, *, copies=True):
    """Legacy snapshots may lack either part of the current decision inputs."""
    rules = getattr(position,"rules",None)
    if rules is not None:
        digest.update(rule_digest(rules))
    groups = getattr(position,"copy_groups",())
    if copies and groups:
        digest.update(_COPY_MEMORY.encode())
        for group in _copies(groups,len(position[2])):
            digest.update(len(group).to_bytes(4,"little"))
            digest.update(np.asarray(group,dtype="<i4").tobytes())


def rule_digest(rules):
    """Identify exactly the visible rule rows, including their local order."""
    h = blake2b(digest_size=16, person=b"cardlab-rules-v1")
    h.update(len(rules.cards).to_bytes(4, "little"))
    for tags, nums in rules.cards:
        h.update(len(tags).to_bytes(4, "little"))
        for a in (tags, nums):
            h.update(a if a.flags.c_contiguous else a.tobytes())
    for a in (rules.state, rules.moves, rules.facts, rules.links):
        h.update(a.nbytes.to_bytes(8,"little"))
        h.update(a if a.flags.c_contiguous else a.tobytes())
    if rules.printed is not None:
        h.update(b"printed")
        h.update(rules.printed.tobytes())
    return h.digest()


def _pack_rules(records):
    """One tensor bank per snapshot, never pickle objects or per-match catalogues."""
    from . import effect_tokens, rule_features
    from .printed_rules import LABELS
    present, rows, cards = [], [], []
    printed = []
    shared, unique = {}, {}
    for data in records:
        if data is None:
            rows.append(None)
            continue
        present.append(data)
        refs = []
        for ids, nums in data.cards:
            # Within a game most arrays are identical objects. Equal rows
            # returned from separate worker processes can still share storage.
            pair = (id(ids), id(nums))
            if pair not in shared:
                key = (ids.tobytes(), nums.tobytes())
                if key not in unique:
                    unique[key] = len(cards)
                    cards.append((ids, nums))
                shared[pair] = unique[key]
            refs.append(shared[pair])
        if data.printed is None:
            rows.append((refs, len(data.links)))
        else:
            marks = data.printed
            if (not isinstance(marks,np.ndarray) or marks.dtype != np.uint8
                    or marks.shape != (len(refs),len(LABELS)) or (marks > 1).any()):
                raise ValueError("卡面机制标记无效")
            rows.append((refs, len(data.links), True))
            printed.append(marks)
    def column(k, width, dtype):
        if not cards:
            return torch.empty((0, width), dtype=dtype)
        return torch.from_numpy(np.concatenate([row[k] for row in cards]))
    def join(key):
        return torch.from_numpy(np.concatenate([getattr(r, key) for r in present]))
    # Most moves have no known pre-resolution facts. Keep the full presence
    # masks of nonempty rows: a known zero and an unknown value are distinct.
    facts = np.concatenate([r.facts for r in present])
    active = np.flatnonzero(facts.any(axis=1)).astype(np.int32)
    result = dict(schema=_RULE_MEMORY, tokens=effect_tokens.SCHEMA, visible=rule_features.SCHEMA,
                fields=rule_features.FIELDS, rows=rows, lengths=[len(ids) for ids,_ in cards],
                ids=column(0, effect_tokens.TOKEN_FIELDS, torch.int32),
                nums=column(1, effect_tokens.NUM_FIELDS, torch.float32),
                state=join("state"), moves=join("moves"), links=join("links"),
                active=torch.from_numpy(active), facts=torch.from_numpy(facts[active]))
    if printed:
        result.update(labels=LABELS,printed=torch.from_numpy(np.concatenate(printed)))
    return result


def _unpack_rules(data, sizes):
    from .effect_tokens import TOKEN_FIELDS, NUM_FIELDS, VOCAB, SCHEMA as TOKENS
    from .printed_rules import LABELS
    from .rule_features import RuleInput, FACT_DIM, FIELDS, SCHEMA as VISIBLE

    if (data.get("tokens") != TOKENS or data.get("visible") != VISIBLE or data.get("fields") != FIELDS):
        raise ValueError("效果记忆版本不兼容")

    def read(key, dtype=np.int32, width=None):
        item = data.get(key)
        if not isinstance(item, torch.Tensor):
            raise ValueError("效果记忆缺少张量")
        a = item.cpu().numpy()
        if (a.dtype != dtype or a.shape[1:] != (() if width is None else (width,))
                or a.ndim == 0 or (dtype == np.float32 and not np.isfinite(a).all())):
            raise ValueError("效果记忆格式无效")
        return a

    ids = read("ids", width=TOKEN_FIELDS)
    nums = read("nums", np.float32, NUM_FIELDS)
    state = read("state")
    moves = read("moves", width=3)
    links = read("links", width=3)
    active = read("active")
    values = read("facts", np.float32, FACT_DIM)
    printed = None
    if "printed" in data or "labels" in data:
        printed = read("printed", np.uint8, len(LABELS))
        if data.get("labels") != LABELS or (printed > 1).any():
            raise ValueError("卡面机制版本或标记无效")
    lengths, rows = data.get("lengths"), data.get("rows")
    if (not isinstance(rows,list) or len(rows) != len(sizes)
            or not isinstance(lengths,list) or any(type(n) is not int or n<0 for n in lengths)
            or sum(lengths) != len(ids) or len(ids) != len(nums)
            or (ids < 0).any() or (ids >= VOCAB).any()
            or len(active) != len(values) or (np.diff(active.astype(np.int64)) <= 0).any()
            or (active < 0).any() or (active >= len(moves)).any()):
        raise ValueError("效果记忆内容或长度无效")
    table = []
    off = 0
    for n in lengths:
        tags, fields = ids[off:off+n].copy(), nums[off:off+n].copy()
        tags.flags.writeable = fields.flags.writeable = False
        table.append((tags, fields))
        off += n
    s = a = l = f = p = 0
    result = []
    for item, (ns, na, _) in zip(rows, sizes.tolist(), strict=True):
        if item is None:
            result.append(None)
            continue
        if not isinstance(item,(tuple,list)) or len(item) not in (2,3):
            raise ValueError("效果记忆引用无效")
        refs, nl = item[:2]
        if (type(nl) is not int or nl < 0 or ns < 1 or na < 1 or not isinstance(refs,list)
                or s+ns > len(state) or a+na > len(moves) or l+nl > len(links)
                or any(type(i) is not int or not 0 <= i < len(table) for i in refs)):
            raise ValueError("效果记忆引用无效")
        sr, ar, lr = state[s:s+ns], moves[a:a+na], links[l:l+nl]
        if ((sr < 0).any() or (sr > len(refs)).any() or (ar < 0).any() or (ar > len(refs)).any()
                or (lr < 0).any() or (lr >= (na,ns,2)).any()):
            raise ValueError("效果记忆的局面、动作或对象索引无效")
        end = int(active.searchsorted(np.int32(a+na)))
        facts = np.zeros((na, FACT_DIM), np.float32)
        facts[active[f:end]-a] = values[f:end]
        marks = None
        if len(item) == 3:
            if item[2] is not True or printed is None or p+len(refs)>len(printed):
                raise ValueError("卡面机制引用无效")
            marks = printed[p:p+len(refs)].copy()
            p += len(refs)
        result.append(RuleInput(tuple(table[i] for i in refs), sr.copy(), ar.copy(), facts, lr.copy(), marks))
        s,a,l,f = s+ns,a+na,l+nl,end
    if (s,a,l,f) != (len(state),len(moves),len(links),len(active)):
        raise ValueError("效果记忆长度与索引不一致")
    if printed is not None and p != len(printed):
        raise ValueError("卡面机制长度与索引不一致")
    return result


def training_copy(source, *, continuation):
    """Rebuild train.py's parameter order without inheriting temporary freezes.

    A published course starts with fresh optimizer moments. The source may
    have trained only one head, and the reader and late encoder must stay frozen.
    """
    from .model import Network
    with torch.random.fork_rng(devices=[]):
        model = Network(width=source.width,layers=source.layers)
        model.load_state_dict(source.state_dict(),strict=True)
    if continuation:
        for head in (model.tactics,model.turn_head,model.basics):
            if head is not None:
                head.requires_grad_(False)
    opt = torch.optim.AdamW((p for p in model.parameters() if p.requires_grad),
                            lr=.00009 if continuation else .00045,weight_decay=.01)
    return model,opt


def write(path: Path, payload):
    """A crash cannot partially overwrite a previously published model or report."""
    with tempfile.NamedTemporaryFile(dir=path.parent, delete=False, suffix=".tmp") as out:
        temp = Path(out.name)
        try:
            if path.suffix == ".pt":
                torch.save(payload, out)
            else:
                if not isinstance(payload, str):
                    payload = json.dumps(payload, ensure_ascii=False, allow_nan=False, indent=2)
                out.write(payload.encode("utf-8"))
            out.flush()
            os.fsync(out.fileno())
            out.close()
            # Windows can deny replacement briefly while a reader is opening
            # the current file. Retry the rename only, with the same contents.
            for attempt in range(9):
                try:
                    temp.replace(path)
                    break
                except PermissionError:
                    if attempt == 8:
                        raise
                    time.sleep(min(.025 * 2**attempt, .6))
        finally:
            out.close()
            temp.unlink(missing_ok=True)


@contextmanager
def exclusive(folder):
    # OS releases the writer lock even after an interrupted process.
    with (folder / "writer.lock").open("a+b") as handle:
        handle.seek(0)
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(handle.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError as exc:
            raise RuntimeError("这条训练已在运行，请勿重复启动") from exc
        yield


def pack(buffer):
    if not buffer:
        return []
    rows = [(*p, dist) for p, dist, _ in buffer]
    sizes = [(len(s), len(a), int(z)) for (s, _, a, _), _, z in buffer]
    packed = [torch.tensor(sizes, dtype=torch.int32),
            *(torch.from_numpy(np.concatenate(arrays)) for arrays in zip(*rows))]
    # Store numeric corrections alongside action rows. An older six-tensor
    # checkpoint never had a resource head and remains readable.
    facts = [getattr(p, "facts", None) for p, _, _ in buffer]
    present = [x for x in facts if x is not None]
    if present:
        packed.append([x.category if x is not None else None for x in facts])
        packed.extend(torch.from_numpy(np.concatenate([getattr(x, k) for x in present]))
                      for k in ("resources", "groups", "actions"))
    copies = [(i,_copies(p.copy_groups,len(p[2]))) for i,(p,_,_) in enumerate(buffer)
              if getattr(p,"copy_groups",())]
    if copies:
        packed.append(dict(schema=_COPY_MEMORY,rows=copies))
    rules = [getattr(p, "rules", None) for p, _, _ in buffer]
    if any(r is not None for r in rules):
        packed.append(_pack_rules(rules))
    # Repeated positions from one build share the same unordered composition.
    decks = [getattr(p, "deck", None) for p, _, _ in buffer]
    if any(d is not None for d in decks):
        from .features import DECK_SCHEMA
        lookup, table, indices = {}, [], []
        for deck in decks:
            if deck is None:
                indices.append(-1)
                continue
            key = tuple(a.tobytes() for a in deck)
            if key not in lookup:
                lookup[key] = len(table)
                table.append([torch.from_numpy(a.copy()) for a in deck])
            indices.append(lookup[key])
        packed.append(dict(schema=DECK_SCHEMA, indices=indices, table=table))
    return packed


def unpack(memory):
    if not memory:
        return []
    from .consequences import Position, Changes
    sizes, si, sf, ai, af, policy = (t.cpu().numpy() for t in memory[:6])
    decks = [None] * len(sizes)
    from .features import DECK_SCHEMA, STATE_DIM, TOKEN_FIELDS, VOCAB
    if isinstance(memory[-1], dict) and memory[-1].get("schema") == DECK_SCHEMA:
        data, memory = memory[-1], memory[:-1]
        if len(data["indices"]) != len(sizes):
            raise ValueError("构筑记忆版本或长度无效")
        table = []
        for tags, nums in data["table"]:
            ids, values = tags.cpu().numpy().copy(), nums.cpu().numpy().copy()
            if (ids.dtype != np.int32 or values.dtype != np.float32 or not len(ids)
                    or ids.shape != (len(ids), TOKEN_FIELDS) or values.shape != (len(ids), STATE_DIM)
                    or ids.min() < 0 or ids.max() >= VOCAB or not np.isfinite(values).all()
                    or (values[:,3] <= 0).any()):
                raise ValueError("构筑记忆内容无效")
            ids.flags.writeable = values.flags.writeable = False
            table.append((ids, values))
        for i, key in enumerate(data["indices"]):
            if type(key) is not int or key < -1 or key >= len(table):
                raise ValueError("构筑记忆索引无效")
            if key != -1:
                decks[i] = table[key]
    rules = [None] * len(sizes)
    if isinstance(memory[-1], dict) and memory[-1].get("schema") == _RULE_MEMORY:
        rules = _unpack_rules(memory[-1], sizes)
        memory = memory[:-1]
    copies = {}
    if isinstance(memory[-1], dict) and memory[-1].get("schema") == _COPY_MEMORY:
        rows, memory = memory[-1].get("rows"), memory[:-1]
        if not isinstance(rows,list):
            raise ValueError("同卡操作分组记录无效")
        for row in rows:
            if not isinstance(row,(list,tuple)) or len(row)!=2:
                raise ValueError("同卡操作分组记录无效")
            i, groups = row
            if type(i) is not int or not 0<=i<len(sizes) or i in copies:
                raise ValueError("同卡操作分组局面下标无效")
            copies[i] = _copies(groups,int(sizes[i,1]))
    if len(memory) not in (6,10):
        raise ValueError("训练记忆格式无效")
    kinds = (memory[6] if len(memory)>6 else [None]*len(sizes))
    supplemental = [t.cpu().numpy() for t in memory[7:]]
    cursor = 0
    start_s = start_a = 0
    result = []
    for (ns, na, z), kind, deck, rule in zip(sizes.tolist(), kinds, decks, rules, strict=True):
        s, a = slice(start_s, start_s+ns), slice(start_a, start_a+na)
        # Never pin a whole generation after dropping a single old position.
        position = (si[s].copy(), sf[s].copy(), ai[a].copy(), af[a].copy())
        extra = None
        if kind is not None:
            extra = Changes(*(t[cursor:cursor+na].copy() for t in supplemental), kind)
            cursor += na
        if extra is not None or deck is not None or rule is not None or len(result) in copies:
            position = Position(position, extra, deck)
            position.copy_groups = copies.get(len(result),())
            if rule is not None:
                position.rules = rule
        result.append((position, policy[a].copy(), float(z)))
        start_s += ns
        start_a += na
    if start_s != len(si) or start_a != len(ai) or any(len(t)!=cursor for t in supplemental):
        raise ValueError("训练记忆长度与索引不一致")
    return result
