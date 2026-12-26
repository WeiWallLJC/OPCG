"""Local seat 1 opponent. Listing runs needs only the Python standard library."""
from __future__ import annotations

from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
import pickle
import re

from cardlab import Json
from .selection import Selector, preferred


_SPECIALIST = re.compile(r"specialist-([a-z]+[0-9]+-[0-9]{3})-[0-9]{3,}")
_LEARN = re.compile(r"learn-[0-9]{3,42}")
_CANDIDATE = re.compile(r"(learn-[0-9]{3,42})-preview")


def _record(path: Path) -> Json:
    try:
        if path.resolve(strict=True) == path and path.is_file():
            data = json.loads(path.read_text(encoding="utf-8"))
            if isinstance(data, dict):
                return data
    except (OSError, RuntimeError, RecursionError, ValueError):
        pass
    return {}


def _candidate_info(checkpoint: Path, payload: bytes | None = None) -> Json:
    """Completed, unpublished self-play weights have a separate, manual ID."""
    folder = checkpoint.parent
    data = _record(folder / "complete.json")
    count, target, parent = (data.get(k) for k in ("games", "target", "parent"))
    if (data.get("promoted") is not False or (folder / "policy.pt").exists()
            or type(count) is not int or type(target) is not int or count <= 0 or count != target
            or not isinstance(parent, str) or not re.fullmatch(r"learn-[0-9]{3,42}|basics-[0-9]{3}", parent)
            or checkpoint.resolve(strict=True) != checkpoint or not checkpoint.is_file()
            or not checkpoint.stat().st_size):
        raise ValueError("候选模型尚未完成训练、已经晋级或记录不完整")
    # Older runs only recorded a release digest for promoted policies.
    if "candidateSha256" in data:
        digest = sha256(payload if payload is not None else checkpoint.read_bytes()).hexdigest()
        if data["candidateSha256"] != digest:
            raise ValueError("候选模型与完成记录不一致")
    return dict(games=count, parent=parent)


def _training_info(folder: Path) -> Json:
    """Only expose aggregate training facts. Missing old reports are optional."""
    complete = _record(folder / "complete.json")
    games = complete.get("games")
    if type(games) is not int or games <= 0:
        return {}
    info = dict(games=games)
    parent = complete.get("parent")
    if isinstance(parent, str) and re.fullmatch(r"learn-[0-9]{3,42}|basics-[0-9]{3}", parent):
        info["parent"] = parent
    metrics = _record(folder / "metrics.json")
    def section(name):
        obj = metrics.get(name)
        return obj if isinstance(obj, dict) else {}
    config = section("config")
    if (metrics.get("games") != games or metrics.get("parent") != parent
            or config.get("run") != folder.name or metrics.get("pending")):
        return info
    source = config.get("from_candidate")
    if isinstance(source, str) and _LEARN.fullmatch(source):
        info["source"] = source
    counts = section("counts")
    def positive(x):
        return type(x) is int and x > 0
    outlook = section("loss").get("outlook")
    if isinstance(outlook, dict) and positive(outlook.get("games")):
        info["resourceGames"] = outlook["games"]
    if positive(counts.get("outlook_checks")):
        info["focus"] = "跨回合规划"
    elif positive(counts.get("tree_positions")):
        info["focus"] = "多步推演"
    elif positive(counts.get("plan_games")):
        info["focus"] = "出手前推演"
    else:
        info["focus"] = "基础自我对弈"
    if positive(counts.get("plan_games")):
        info["planned"] = counts["plan_games"]
    if config.get("planning") == "adaptive":
        info["adaptive"] = True
    result = section("eval")
    wins, pairs = result.get("wins"), result.get("pairs")
    if positive(pairs) and type(wins) is int and 0 <= wins <= 2 * pairs:
        info.update(wins=wins, matches=2 * pairs)
    return info


def _specialist_info(run: str, data: Json) -> Json:
    """The run name binds a manually chosen preview to its trained leader."""
    from deckstore import PRESETS

    match = _SPECIALIST.fullmatch(run)
    if (not match or not isinstance(data, dict) or data.get("run") != run
            or type(data.get("format")) is not int or data["format"] != 1
            or data.get("leader") != match[1].upper()
            or type(data.get("games")) is not int or type(data.get("target")) is not int
            or not 0 < data["games"] <= data["target"]
            or not isinstance(data.get("parent"), str)
            or not re.fullmatch(r"(learn|basics)-[0-9]{3,}", data["parent"])):
        raise ValueError("专项模型的领袖或训练进度不匹配")
    name = PRESETS.get("meta-" + match[1], data["leader"]).split(" · ")[0]
    info = {"title": name.split(" ", 1)[-1] + "专项", "leader": data["leader"],
            "games": data["games"], "target": data["target"], "parent": data["parent"]}
    if "start_model" in data or "inherited_games" in data:
        start, inherited = data.get("start_model"), data.get("inherited_games")
        if type(inherited) is not int or inherited < 0 or not isinstance(start, str):
            raise ValueError("专项训练起点或继承局数无效")
        if inherited:
            previous = _SPECIALIST.fullmatch(start)
            if (not previous or previous[1] != match[1]
                    or int(start.rsplit("-", 1)[1]) >= int(run.rsplit("-", 1)[1])):
                raise ValueError("专项训练起点与当前版本不匹配")
        elif start != data["parent"]:
            raise ValueError("专项训练缺少继承局数")
        info.update(startModel=start, inheritedGames=inherited)
    if "outlook" in data:
        if not isinstance(data["outlook"],str) or not re.fullmatch(r"outlook-[0-9]{3}",data["outlook"]):
            raise ValueError("跨回合试验版编号无效")
        info["title"] += " · 跨回合试验版"
        info["outlook"] = data["outlook"]
    return info


def _preview_marker(checkpoint: Path) -> tuple[Json, str]:
    marker = checkpoint.with_name("preview.json")
    try:
        if marker.resolve(strict=True) == marker and marker.is_file():
            data = json.loads(marker.read_text(encoding="utf-8"))
            info = _specialist_info(checkpoint.parent.name, data)
            digest = data.get("previewSha256")
            if isinstance(digest, str) and re.fullmatch("[0-9a-f]{64}", digest):
                return info, digest
    except (OSError, RuntimeError, RecursionError, ValueError):
        pass
    raise ValueError("专项模型进度尚未就绪，请刷新卡组和对手")


def is_verified(folder: Path) -> bool:
    """Verify release markers without importing torch or following redirects."""
    if not re.fullmatch(r"learn-[0-9]{3,42}|basics-[0-9]{3}", folder.name):
        return False
    try:
        folder = folder.absolute()
        policy, marker = folder / "policy.pt", folder / "complete.json"
        if any(path.resolve(strict=True) != path or not path.is_file()
               for path in (policy, marker)):
            return False
        data = json.loads(marker.read_text(encoding="utf-8"))
        if not isinstance(data, dict) or data.get("promoted") is not True or not policy.stat().st_size:
            return False
        # Older basics releases predate checksums. Every learn release must
        # match its published weights, including when a model ID is typed in.
        if folder.name.startswith("basics-") and "policySha256" not in data:
            return True
        return data.get("policySha256") == sha256(policy.read_bytes()).hexdigest()
    except (OSError, RuntimeError, ValueError):
        return False


def latest_verified(root: Path) -> str | None:
    """Use the same ordering as the desktop's list of verified opponents."""
    return next((m["id"] for m in models(root) if m.get("verified")), None)


def _policy(root: Path, model_id: str) -> Path:
    if not isinstance(model_id, str) or not (
            re.fullmatch("[a-zA-Z0-9_-]{1,48}", model_id) or _CANDIDATE.fullmatch(model_id)):
        raise ValueError("模型名称无效")
    try:
        # Neither a directory junction nor a symlinked file may redirect this
        # lookup to a checkpoint outside the named run.
        runs = root.resolve(strict=True) / "runs"
        if preview := _CANDIDATE.fullmatch(model_id):
            checkpoint = runs / preview[1] / "candidate.pt"
            _candidate_info(checkpoint)
            return checkpoint
        if model_id.lower().startswith(("learn-", "basics-")) and not is_verified(runs / model_id):
            raise ValueError("实战模型尚未通过验证或文件损坏")
        if model_id.lower().startswith("specialist-"):
            if not _SPECIALIST.fullmatch(model_id):
                raise ValueError("专项模型名称无效")
            path = runs / model_id / "preview.pt"
        elif re.fullmatch(r"turn-\d{3}-preview", model_id):
            folder = runs / model_id.removesuffix("-preview")
            marker = folder / "complete.json"
            if not marker.is_file() or marker.resolve(strict=True) != marker or (folder/"policy.pt").exists():
                raise ValueError("该候选尚未完成验证或已经发布")
            path = folder / "candidate.pt"
        else:
            path = runs / model_id / "policy.pt"
        if path.resolve(strict=True) == path and path.is_file():
            return path
    except (OSError, RuntimeError):
        pass
    raise ValueError("找不到所选的实验模型")


def models(root: Path) -> list[Json]:
    """List completed checkpoints without importing NumPy or PyTorch."""
    found = []
    try:
        runs = root.resolve(strict=True) / "runs"
        if runs.resolve(strict=True) != runs:
            return []
        for item in sorted(runs.iterdir(), key=lambda path: path.name):
            key = item.name
            if re.fullmatch(r"turn-\d{3}-preview", key) or _CANDIDATE.fullmatch(key):
                continue
            if _LEARN.fullmatch(key) and not (item / "policy.pt").exists():
                try:
                    info = _candidate_info(item / "candidate.pt")
                    training = _training_info(item)
                    name = "候选版 · " + training.get("focus", "通用对战") + " · " + key
                    found.append(dict(id=key+"-preview", name=name, candidate=info, training=training))
                except (OSError, RuntimeError, ValueError):
                    pass
                continue
            if re.fullmatch(r"turn-\d{3}", key) and not (item/"policy.pt").exists():
                key += "-preview"
            try:
                checkpoint = _policy(root, key)
                if _SPECIALIST.fullmatch(key):
                    # The progress marker can briefly trail the weights. Check
                    # their digest only when starting a match, not in the menu.
                    info, _ = _preview_marker(checkpoint)
                    found.append({"id": key, "specialist": info,
                                  "name": f"{info['title']} · {info['games']}/{info['target']} 局"})
                    continue
            except ValueError:
                continue
            title = "专项模型 · " if re.fullmatch(r"curriculum(-\d{3})?",item.name) else "实验模型 · "
            if re.fullmatch(r"turn-\d{3}(-preview)?", key):
                title = "回合候选（未晋级） · " if key.endswith("-preview") else "回合模型 · "
            if key.startswith(("learn-", "basics-")):
                training = _training_info(item)
                focus = training.get("focus", "基础攻防" if key.startswith("basics-") else "通用对战")
                found.append(dict(id=key, name=f"正式版 · {focus} · {key}", verified=True, training=training))
                continue
            found.append({"id": key, "name": title + item.name})
    except (OSError, RuntimeError):
        return []
    # A new learn release supersedes basics, then the numeric run number
    # decides. Preserve the original alphabetical order of all other runs.
    def rank(model):
        if model.get("candidate"):
            return (1, int(model["id"].split("-")[1]))
        if not model.get("verified"):
            return (0, 0)
        family, number = model["id"].split("-")
        return (3 if family == "learn" else 2, int(number))
    return sorted(found, key=rank, reverse=True)


class Opponent:
    """Play the top policy choice. No access to the live game handle."""

    def __init__(self, root: Path, model_id: str):
        checkpoint = _policy(root, model_id)
        try:
            import torch
            from .features import SCHEMA, DECK_SCHEMA, ODDS_SCHEMA
            from .model import Network
        except (ImportError, OSError) as exc:
            raise ValueError("当前 Python 环境缺少可用的 PyTorch 或 NumPy") from exc
        try:
            payload = checkpoint.read_bytes()
            self.specialist = None
            self.candidate = (_candidate_info(checkpoint, payload)
                              if _CANDIDATE.fullmatch(model_id) else None)
            if _SPECIALIST.fullmatch(model_id):
                self.specialist, digest = _preview_marker(checkpoint)
                if digest != sha256(payload).hexdigest():
                    # The trainer replaces the two files separately.
                    payload = checkpoint.read_bytes()
                    self.specialist, digest = _preview_marker(checkpoint)
                    if digest != sha256(payload).hexdigest():
                        raise ValueError("专项模型正在更新或文件损坏，请刷新卡组和对手后重试")
            data = torch.load(BytesIO(payload), map_location="cpu", weights_only=True)
            if (not isinstance(data, dict) or data.get("schema") != SCHEMA
                    or type(data.get("games")) is not int or data["games"] < 0):
                raise ValueError("模型版本或对局计数不匹配")
            if self.specialist and self.specialist != _specialist_info(model_id, data):
                raise ValueError("专项模型与进度文件不一致，请刷新卡组和对手")
            if self.candidate and data["games"] != self.candidate["games"]:
                raise ValueError("候选模型的训练局数与完成记录不匹配")
            net = Network()
            net.load_state_dict(data["model"], strict=True)
            if self.specialist and self.specialist.get("outlook") and (
                    net.outlook is None or not net.outlook.ready):
                raise ValueError("跨回合试验版缺少可用的资源估值")
            if data.get("deck_schema") is not None and (
                    data["deck_schema"] != DECK_SCHEMA or net.deck_reader is None):
                raise ValueError("模型的构筑输入版本不匹配")
            if data.get("odds_schema") is not None and (
                    data["odds_schema"] != ODDS_SCHEMA or net.deck_reader is None
                    or net.deck_reader.stock is None):
                raise ValueError("模型的概率输入版本不匹配")
            if not all(torch.isfinite(p).all().item() for p in net.parameters()):
                raise ValueError("模型权重含有无效数值")
        except (OSError, EOFError, KeyError, TypeError, RuntimeError, IndexError,
                pickle.UnpicklingError) as exc:
            raise ValueError("模型文件损坏或结构不兼容") from exc
        self.net = net.eval()
        self.model_id = model_id
        self.games = data["games"]
        self._history = []
        self._selector = Selector()

    def record(self, view: Json) -> None:
        """After a successful action, record its pre-decision observation once."""
        from .search import advance_history

        if view.get("seat") not in (0, 1) or view.get("audience") == "judge":
            raise ValueError("对战记录需要玩家视角")
        self._history = advance_history(([], self._history), view)[1]

    def choose(self, view: Json, *, planner=None) -> tuple[Json, Json]:
        """Evaluate the current observation without appending its events twice."""
        from .features import encode
        from .model import infer
        from .search import Point, policy_moves

        if view.get("seat") != 1 or view.get("actor") != 1 or not view.get("actions"):
            raise ValueError("当前没有轮到实验模型行动")
        moves, indices = policy_moves(view)
        position = encode({**view, "actions": moves}, self._history)
        try:
            (probs, value), = infer(self.net, [position])
        except (RuntimeError, FloatingPointError) as exc:
            raise ValueError("模型未能给出有效的行动概率") from exc
        advice = None
        scores = probs
        if planner is not None:
            point = Point("live", view, ([], self._history), moves, position, indices)
            planner.notice(point)
            if len(moves) > 1:
                from functools import partial
                advice = planner.think(point, probs, partial(infer, self.net))
                scores = advice.scores
        index = self._selector.choose(view, moves, scores, position)
        selection = "argmax"
        if index != int(probs.argmax()):
            category = getattr(position.facts, "category", None)
            selection = {"paidGuard":"counter-target","counter":"counter-group"}.get(category,"same-card")
        if index != preferred(probs, position):
            selection = "foresight"
        if index != preferred(scores, position):
            selection = "avoid-repeat"
            if planner is not None:
                planner.cancel_route()
        info = {"policy": "cardlab-network-v1", "model": self.model_id,
                "games": self.games, "prior": float(probs[index]),
                "selection": selection, "sampleProbability": 1.0,
                "actorValue": value}
        if advice is not None:
            info["foresight"] = advice.report
        if indices is not None:
            info["terminalFilter"] = True
            if len(moves) == 1:
                info["selection"] = "terminal-rule"
        return moves[index], info
