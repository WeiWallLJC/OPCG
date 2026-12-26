"""The web table and self-play use the same local, ID-only deck lists."""
from __future__ import annotations

import json
import os
from pathlib import Path
import re
import secrets
import tempfile

from cardlab import ROOT, Client, EngineError, Json

MARKET = ROOT / "inputs" / "market"
_ROWS = json.loads((MARKET / "index.json").read_text(encoding="utf-8"))
_META = {row["id"]: row for row in _ROWS}
if (len(_ROWS) != len(_META) or len(_META) < 4 or
        any(not re.fullmatch(r"meta-[a-z]+[0-9]+-[0-9]{3}", key)
            or key != "meta-" + row["leader"].lower() for key, row in _META.items())):
    raise ValueError("热门构筑索引缺少领袖、卡号不符或重复")
PRESETS = {key: row["name"] for key, row in _META.items()}


def _league(keys):
    """Round robin. Reserve complete rounds so the exam covers every leader."""
    ring = list(keys)
    if len(ring) % 2:
        ring.append(None)
    practice, exam = [], []
    for r in range(len(ring) - 1):
        pool = exam if r % 5 == 2 else practice
        for i in range(len(ring) // 2):
            a, b = ring[i], ring[-1-i]
            if a and b:
                if (r if i == 0 else i) % 2:
                    a, b = b, a
                pool.append(f"{a}:{b}")
        ring = ring[:1] + ring[-1:] + ring[1:-1]
    return ",".join(practice), ",".join(exam)


def _drill(keys, schedule):
    """Keep specialist practice out of the league exam, and vice versa."""
    uncovered = set(keys)
    pairs = [pair.split(":") for pair in schedule.split(",")]
    pairs = [pair for pair in pairs if uncovered.issuperset(pair)]
    selected = []
    while uncovered:
        best = max(pairs, key=lambda pair: len(uncovered.intersection(pair)), default=[])
        if uncovered.isdisjoint(best):
            raise ValueError("专项牌组有领袖缺少同组对手，请核对训练与检验分组")
        selected.append(":".join(best))
        uncovered.difference_update(best)
    return ",".join(selected)


TRAIN_DECKS, EXAM_DECKS = _league(PRESETS)
DRILL_PRACTICE = _drill(list(PRESETS)[::2], TRAIN_DECKS)
DRILL_EXAM = _drill(list(PRESETS)[1::2], EXAM_DECKS)


def _ids(data: Json) -> Json:
    leader, cards = data.get("leader"), data.get("cards")
    if not isinstance(leader, str) or not leader or not isinstance(cards, list):
        raise EngineError("deck", "请先选一张领袖")
    if len(cards) > 50 or any(not isinstance(c, str) or len(c) > 32 for c in cards):
        raise EngineError("deck", "主牌最多 50 张，请检查卡号和张数")
    return {"leader": leader, "cards": cards.copy()}


def _preset(key: str) -> Json:
    meta = _META[key]
    lines = (MARKET / (key + ".deck")).read_text(encoding="utf-8-sig").splitlines()
    pile = []
    for line in lines:
        if line.strip():
            n, card = line.strip().split("x", 1)
            pile.extend([card] * int(n))
    if len(pile) != 51 or pile[0] != meta["leader"]:
        raise EngineError("deck", f"{key} 与领袖或主牌数量不符")
    return {"id": key, "name": PRESETS[key], "leader": pile[0], "cards": pile[1:],
            "preset": True, "sourceUrl": meta["sourceUrl"]}


class DeckStore:
    def __init__(self, root: Path = ROOT):
        self.root = root.resolve()
        self.folder = self.root / "user-decks"
        self.catalog = None
        self.presets = None

    def _file(self, key: str) -> Path:
        if not isinstance(key, str) or not re.fullmatch("[0-9a-f]{32}", key):
            raise EngineError("deck", "请选择本机保存的卡组")
        path = self.folder / (key + ".json")
        if self.folder.resolve() != self.folder or path.resolve() != path:
            raise EngineError("deck", "本机卡组目录不可使用链接")
        return path

    def load(self, key: str) -> Json:
        if isinstance(key, str) and key in PRESETS:
            return _preset(key)
        path = self._file(key)
        try:
            data = json.loads(path.read_text(encoding="utf-8-sig"))
            if not isinstance(data, dict) or data.get("id") != key or not isinstance(data.get("name"), str):
                raise ValueError()
            return {"id": key, "name": data["name"], "preset": False, **_ids(data)}
        except (ValueError, OSError, RecursionError) as err:
            raise EngineError("deck", "该卡组已删除或无法读取，请刷新列表") from err

    def setup(self, client: Client, left: str, right: str) -> Json:
        return client.request("deckSetup", left=_ids(self.load(left)), right=_ids(self.load(right)))

    def list(self, client: Client) -> Json:
        if self.presets is None:
            built = [_preset(k) for k in PRESETS]
            self.presets = self._check(client, built)
        custom, warnings = [], []
        for file in sorted(self.folder.glob("*.json")):
            try:
                custom.append(self.load(file.stem))
            except EngineError:
                warnings.append("无法读取 " + file.name)
        custom.sort(key=lambda d: d["name"].casefold())
        return {"decks": self.presets + self._check(client, custom), "warnings": warnings}

    @staticmethod
    def _check(client: Client, decks: list[Json]) -> list[Json]:
        for offset in range(0, len(decks), 256):
            group = decks[offset:offset+256]
            checks = client.batch([{"op": "deckCheck", "deck": _ids(d)} for d in group])
            for deck, check in zip(group, checks, strict=True):
                deck.update(check)
        return decks

    def _save(self, client: Client, data: Json) -> Json:
        name = data.get("name")
        if (not isinstance(name, str) or not 1 <= len(name.strip()) <= 48
                or not name.strip().isprintable()):
            raise EngineError("deck", "请填写 1 到 48 个字符的卡组名称")
        name = name.strip()
        ident = data.get("id")
        if ident is not None:
            if not self._file(ident).is_file():
                raise EngineError("deck", "旧卡组不存在，请另存")
        else:
            ident = secrets.token_hex(16)
        if any(d["name"].casefold() == name.casefold() and d["id"] != ident
               for d in self.list(client)["decks"] if not d["preset"]):
            raise EngineError("deck", "已经保存过同名卡组，请换一个名称或编辑原卡组")
        ids = _ids(data)
        cards = self._catalog(client)["cards"]
        if cards.get(ids["leader"], {}).get("kind") != "leader":
            raise EngineError("deck", "无效的领袖卡号")
        for card in ids["cards"]:
            if card not in cards or cards[card]["kind"] == "leader":
                raise EngineError("deck", f"主牌卡号无效或是领袖 {card}")
        target = self._file(ident)
        self.folder.mkdir(exist_ok=True, mode=0o700)
        deck = {"id": ident, "name": name, **ids}
        result = client.request("deckCheck", deck=ids)
        temp = None
        try:
            with tempfile.NamedTemporaryFile(dir=self.folder, suffix=".tmp", mode="w",
                                             encoding="utf-8", delete=False) as f:
                temp = Path(f.name)
                json.dump(deck, f, ensure_ascii=False)
                f.flush()
                os.fsync(f.fileno())
            temp.replace(target)
        finally:
            if temp is not None:
                temp.unlink(missing_ok=True)
        return {"deck": {**deck, "preset": False, **result}}

    def _catalog(self, client: Client) -> Json:
        if self.catalog is None:
            self.catalog = client.request("cardCatalog")
        return self.catalog

    def call(self, client: Client, data: Json) -> Json:
        try:
            op = data["op"]
            if op == "catalog":
                return {**self._catalog(client), **self.list(client)}
            if op == "decks":
                return self.list(client)
            if op == "checkDeck":
                return client.request("deckCheck", deck=_ids(data))
            if op == "saveDeck":
                return self._save(client, data)
            if op == "deleteDeck":
                self._file(data.get("id")).unlink()
                return {"deleted": True}
            raise EngineError("invalidRequest", "未知的构筑操作")
        except OSError as exc:
            raise EngineError("deckIO", "读写失败，请确认本机卡组文件可用") from exc
