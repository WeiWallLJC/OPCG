"""Loopback-only, single-table browser host. See README.md for trust boundaries."""
from __future__ import annotations

import argparse
import http.client
import json
import os
import random
import secrets
import shutil
import tempfile
import threading
import webbrowser
from contextlib import suppress
from datetime import datetime, timezone
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path

from cardlab import ROOT, Client, EngineError, Json, ProtocolError
from deckstore import DeckStore
from card_art import read_art
from learner.opponent import Opponent, models


MAX_BODY = 8 * 1024 * 1024
MAX_STEPS = 2_000
MARKER = b"__CARDLAB_TOKEN__"
RELEASE = ROOT / "bin" / "Release" / "net8.0"
RUNTIME = ROOT / ".runtime"
INSTANCE = RUNTIME / "desktop.json"
WEB_VERSION = 21  # Candidate selection requires a new table. Leave ongoing games intact.
UI_PATH = ROOT / "ui" / "index.html"


class DesktopClient(Client):
    """Use a private runtime so a running match never locks the Release DLL."""

    def __init__(self):
        RUNTIME.mkdir(exist_ok=True)
        self.folder = tempfile.TemporaryDirectory(dir=RUNTIME, prefix="table-")
        dest = Path(self.folder.name) / "net8.0"
        try:
            dest.mkdir()
            for name in ("CardLab.dll", "CardLab.runtimeconfig.json", "CardLab.deps.json"):
                shutil.copy2(RELEASE / name, dest / name)
            self.version = (dest / "CardLab.dll").stat().st_mtime_ns
            super().__init__(["dotnet", str(dest / "CardLab.dll"), "serve"])
        except BaseException:
            self.folder.cleanup()
            raise
        try:
            self.info()
        except BaseException:
            self.close()
            raise

    def close(self):
        super().close()
        with suppress(OSError):
            self.folder.cleanup()


def checked_int(body: Json, key: str, low: int, high: int) -> int:
    value = body.get(key)
    if type(value) is not int or not low <= value <= high:
        raise EngineError("invalidRequest", f"{key} 应是 {low} 到 {high} 的整数")
    return value


def save_replay(root: Path, match: str, replay: Json) -> str:
    """Store only the private compact record. The public HTTP server never serves it."""
    folder = root / "logs" / "private"
    if not folder.resolve().is_relative_to(root):
        raise OSError("Archive directory outside CardLab")
    folder.mkdir(parents=True, exist_ok=True, mode=0o700)
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    destination = folder / f"web-{stamp}-{match}.json"
    temp = None
    try:
        with tempfile.NamedTemporaryFile(dir=folder, suffix=".tmp", mode="w",
                                         encoding="utf-8", delete=False) as output:
            temp = Path(output.name)
            json.dump(replay, output, ensure_ascii=False, separators=(",", ":"), allow_nan=False)
            output.flush()
            os.fsync(output.fileno())
        temp.replace(destination)
    except Exception:
        if temp is not None:
            with suppress(OSError):
                temp.unlink()
        raise
    return destination.relative_to(root).as_posix()


class Table:
    """The host sees both seats. The live browser receives only seat 0."""

    def __init__(self, client: Client, *, root: Path = ROOT):
        self.client = client
        self.root = root.resolve()
        self.decks = DeckStore(self.root)
        self.archive: Json = {}
        self.lock = threading.Lock()
        self.history: list[Json] = []
        self.live = False
        self.session_id = ""
        self.rng = random.Random()
        self.opponent = None
        self.planner = None

    def _player_view(self, view: Json) -> Json:
        return {**view, "opponent": self.opponent.model_id if self.opponent else "random",
                **({"specialist": self.opponent.specialist} if self.opponent and self.opponent.specialist else {}),
                "history": self.history.copy(), "sessionId": self.session_id,
                "stepwise": True, **self.archive}

    @staticmethod
    def _default_decks(decks: list[Json]) -> list[str]:
        choices = [d["id"] for preset in (True, False) for d in decks
                   if d["preset"] == preset and d["valid"]]
        if len(choices) == 1:
            return [choices[0], choices[0]]
        return choices[:2]

    def _start(self, data: Json) -> Json:
        model_id = data.get("opponent", "random")
        try:
            opponent = None if model_id == "random" else Opponent(self.root, model_id)
        except ValueError as exc:
            raise EngineError("model", str(exc)) from exc
        options = {"seed": checked_int(data, "seed", 1, 2**31-1),
                   "first": checked_int(data, "first", 0, 1)}
        if "sample" in data:
            raise EngineError("invalidRequest", "固定对阵已停用，请从卡组列表选择双方卡组。")
        if "left" in data or "right" in data:
            if "setup" in data:
                raise EngineError("invalidRequest", "请选择一种对阵方式")
            options["setup"] = self.decks.setup(self.client, data.get("left"), data.get("right"))
        elif "setup" in data:
            if not isinstance(data["setup"], dict):
                raise EngineError("invalidRequest", "setup 应是构筑对象")
            options["setup"] = data["setup"]
        else:
            library = self.decks.call(self.client, {"op": "decks"})
            defaults = self._default_decks(library["decks"])
            if not defaults:
                raise EngineError("deck", "暂无可对战的卡组，请先完成构筑。")
            if opponent and opponent.specialist:
                leader = opponent.specialist["leader"]
                defaults[1] = next((d["id"] for d in library["decks"]
                                    if d["valid"] and d["leader"] == leader), defaults[1])
            options["setup"] = self.decks.setup(self.client, *defaults)
        if opponent and opponent.specialist:
            decks = options["setup"].get("decks")
            if (not isinstance(decks, list) or len(decks) != 2 or not isinstance(decks[1], dict)
                    or decks[1].get("leader") != opponent.specialist["leader"]):
                raise EngineError("deck", f"「{opponent.specialist['title']}」只能搭配对应领袖的对手卡组。")
        try:
            if (isinstance(self.client, DesktopClient)
                    and (RELEASE / "CardLab.dll").stat().st_mtime_ns != self.client.version):
                # An upgrade is allowed only at an explicit match boundary.
                candidate = DesktopClient()
                try:
                    candidate.new("live", **options)
                except BaseException:
                    candidate.close()
                    raise
                old, self.client = self.client, candidate
                self.decks = DeckStore(self.root)
                old.close()
            else:
                if self.live:
                    # Reject invalid setups before discarding a previous live table.
                    self.client.new("preview", **options)
                    self.client.drop("preview")
                    self.client.drop("live")
                    self.live = False
                self.client.new("live", **options)
        except OSError as err:
            raise EngineError("engineUpdate", "引擎正在更新，请稍后重新开局。") from err
        self.opponent = opponent
        self.planner = None
        if opponent is not None:
            from learner.foresight import Planner
            import torch
            torch.set_num_threads(1)
            self.planner = Planner(self.client)
        self.live = True
        self.session_id = secrets.token_hex(16)
        self.archive = {}
        self.history = []
        return self._advance(single=data.get("single") is True)

    def _advance(self, *, single=False) -> Json:
        """Append events exactly once per revision. Legacy callers still autoplay."""
        while True:
            view = self.client.observe("live", 0)
            self.history.extend(view["events"])
            if view["actor"] == -1 and view["winner"] in (0, 1):
                try:
                    path = save_replay(self.root, self.session_id, self.client.replay("live"))
                    self.archive = {"archive": path}
                except (EngineError, ProtocolError, OSError, ValueError, TypeError, RecursionError):
                    self.archive = {"archiveError": "未能自动保存复盘，请在下一局开始前手动导出裁判档。"}
            if single or view["actor"] in (-1, 0):
                return self._player_view(view)
            self._opponent_step(view)

    def _opponent_step(self, view: Json) -> None:
        if view["actor"] != 1 or view["revision"] >= MAX_STEPS:
            raise EngineError("incomplete", "对局超出决策上限，本局未计胜负")
        opponent = self.client.observe("live", 1)
        if not opponent["actions"]:
            raise EngineError("incomplete", "没有可用操作，本局未计胜负")
        if self.opponent:
            try:
                choice, analysis = self.opponent.choose(opponent, planner=self.planner)
            except ValueError as exc:
                raise EngineError("model", str(exc)) from exc
            self.client.step("live", 1, opponent["revision"], choice["key"],
                             don_ids=choice.get("donIds"), analysis=analysis)
            self.opponent.record(opponent)
            return
        move = self.rng.choice(opponent["actions"])
        self.client.step("live", 1, opponent["revision"], move["key"],
                         analysis={"policy": "uniform-random-v1", "sampleProbability": 1 / len(opponent["actions"])})

    def call(self, data: Json) -> Json:
        with self.lock:
            op = data.get("op")
            if op in ("catalog", "decks", "checkDeck", "saveDeck", "deleteDeck"):
                result = self.decks.call(self.client, data)
                if op in ("catalog", "decks"):
                    result = {**result, "models": models(self.root), "modelSelection": "argmax", "foresight": True,
                              "candidateSelection": True,
                              "defaultDecks": self._default_decks(result["decks"])}
                return result
            if op == "start":
                return self._start(data)
            if op == "import":
                replay = data.get("replay")
                if not isinstance(replay, dict):
                    raise EngineError("invalidRequest", "请选择包含裁判回放的文件")
                audience = data.get("audience", "judge")
                if audience not in ("public", "p0", "p1", "judge"):
                    raise EngineError("invalidRequest", "未知回放视角")
                self.client.load("import", replay)
                try:
                    return self.client.journal("import", audience=audience)
                finally:
                    self.client.drop("import")
            if not self.live:
                raise EngineError("gameNotFound", "请先开局")
            if op == "view":
                return self._player_view(self.client.observe("live", 0))
            if op == "aiStep":
                # Never accept a browser-specified opponent action or expose its POV.
                if data.get("sessionId") != self.session_id:
                    raise EngineError("staleSession", "其他标签页已开启新对局，请刷新页面")
                view = self.client.observe("live", 0)
                if checked_int(data, "revision", 0, MAX_STEPS-1) != view["revision"]:
                    raise EngineError("staleRevision", "其他窗口已推进对局，请同步牌桌")
                if view["actor"] != 1:
                    raise EngineError("wrongActor", "现在没有轮到对手行动")
                self._opponent_step(view)
                return self._advance(single=True)
            if op == "step":
                if data.get("sessionId", self.session_id) != self.session_id:
                    raise EngineError("staleSession", "其他标签页已开启新对局，请刷新页面")
                revision = checked_int(data, "revision", 0, MAX_STEPS-1)
                key = data.get("key")
                if not isinstance(key, str) or not key:
                    raise EngineError("invalidRequest", "缺少合法操作编号")
                don_ids = data.get("donIds")
                if "donIds" in data and (not isinstance(don_ids, list) or len(don_ids) > 10):
                    raise EngineError("invalidRequest", "请提交最多 10 张咚的编号列表")
                try:
                    if self.opponent:
                        before = self.client.observe("live", 0)
                    self.client.step("live", 0, revision, key, don_ids=don_ids,
                                     analysis={"policy": "web-input-v1"})
                    if self.opponent:
                        self.opponent.record(before)
                except ValueError as err:
                    raise EngineError("invalidRequest", "请选择编号为 1 到 20 的咚，不能重复选择") from err
                return self._advance(single=data.get("single") is True)
            if op == "journal":
                audience = data.get("audience")
                if audience not in ("public", "p0", "p1", "judge"):
                    raise EngineError("invalidRequest", "未知回放视角")
                if audience in ("p1", "judge") and self.client.observe("live", 0)["actor"] != -1:
                    raise EngineError("privateUntilEnd", "对局结束后可导出对方和裁判视角")
                return self.client.journal("live", audience=audience)
            raise EngineError("invalidRequest", "不支持该操作")


class LocalServer(ThreadingHTTPServer):
    allow_reuse_address = False

    def __init__(self, table: Table, html: bytes | None = None, port: int = 0):
        self.reload_ui = html is None
        if self.reload_ui:
            html = UI_PATH.read_bytes()
        if MARKER not in html:
            raise ValueError("UI token placeholder is missing")
        self.table = table
        self.token = secrets.token_hex(32)
        self.instance = secrets.token_hex(16)
        self.page = html.replace(MARKER, self.token.encode("ascii"))
        super().__init__(("127.0.0.1", port), Handler)
        self.host = f"127.0.0.1:{self.server_port}"
        self.origin = "http://" + self.host


def reject_constant(_):
    raise ValueError("Expected valid JSON")


class Handler(BaseHTTPRequestHandler):
    server: LocalServer
    timeout = 15

    def log_message(self, *_):
        pass

    def _send(self, payload: bytes, mime: str, status: int) -> None:
        self.send_response(status)
        image = mime.startswith("image/")
        self.send_header("Content-Type", mime if image else mime + "; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.send_header("Cache-Control", "private, max-age=3600" if image else "no-store")
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("X-Frame-Options", "DENY")
        self.send_header("Cross-Origin-Resource-Policy", "same-origin")
        self.send_header("Referrer-Policy", "no-referrer")
        self.send_header("Content-Security-Policy", "default-src 'none'; object-src 'none'; "
                         "base-uri 'none'; frame-ancestors 'none'; connect-src 'self'; "
                         "script-src 'unsafe-inline'; style-src 'unsafe-inline'; "
                         "img-src 'self' data: blob:; font-src data:; form-action 'none'")
        self.end_headers()
        self.wfile.write(payload)

    def _json(self, data: Json, status: int = 200) -> None:
        self._send(json.dumps(data, separators=(",", ":"), allow_nan=False).encode("utf-8"),
                   "application/json", status)

    def _error(self, code: str, message: str, status: int = 200) -> None:
        self._json({"ok": False, "error": {"code": code, "message": message}}, status)

    def do_GET(self):
        if (self.headers.get_all("Host") != [self.server.host]
                or self.headers.get("Origin", self.server.origin) != self.server.origin):
            return self._error("forbidden", "来源不匹配", 403)
        if self.path == "/_cardlab":
            return self._json({"app": "CardLab", "instance": self.server.instance, "web": WEB_VERSION})
        if self.path.startswith("/cards/"):
            art = read_art(self.path)
            if art:
                return self._send(*art, 200)
        if self.path not in ("/", "/index.html"):
            return self._error("notFound", "路径不存在", 404)
        page = self.server.page
        if self.server.reload_ui:
            # During an editor save the file can briefly be missing or incomplete.
            with suppress(OSError):
                template = UI_PATH.read_bytes()
                if MARKER in template and b"</html>" in template:
                    page = template.replace(MARKER, self.server.token.encode("ascii"))
        self._send(page, "text/html", 200)

    def _reject_post(self, code: str, message: str, status: int) -> None:
        # Closing a socket with an unread request body can reset the connection
        # on Windows before the client receives the error. Never parse the data.
        self.close_connection = True
        lengths = self.headers.get_all("Content-Length", [])
        if ("Transfer-Encoding" not in self.headers and len(lengths) == 1
                and len(lengths[0]) <= 5 and lengths[0].isascii() and lengths[0].isdigit()):
            size = int(lengths[0])
            if 0 < size <= 65536:
                self.connection.settimeout(0.25)
                with suppress(OSError):
                    self.rfile.read(size)
        self._error(code, message, status)

    def do_POST(self):
        if self.path != "/api":
            return self._reject_post("notFound", "路径不存在", 404)
        tokens = self.headers.get_all("X-CardLab", [])
        if (self.headers.get_all("Host") != [self.server.host]
                or self.headers.get_all("Origin") != [self.server.origin]
                or len(tokens) != 1 or not tokens[0].isascii()
                or not secrets.compare_digest(tokens[0], self.server.token)):
            return self._reject_post("forbidden", "来源或本机令牌不匹配，请刷新页面", 403)
        if self.headers.get_content_type() != "application/json":
            return self._reject_post("invalidFormat", "仅接受 JSON", 415)
        lengths = self.headers.get_all("Content-Length", [])
        if ("Transfer-Encoding" in self.headers or len(lengths) != 1
                or len(lengths[0]) > 10 or not lengths[0].isascii() or not lengths[0].isdigit()):
            return self._error("invalidLength", "请求长度无效", 400)
        size = int(lengths[0])
        if size > MAX_BODY:
            return self._error("tooLarge", "文件大小超过 8 MiB", 413)
        try:
            raw = self.rfile.read(size)
            data = json.loads(raw.decode("utf-8"), parse_constant=reject_constant)
            if len(raw) != size or not isinstance(data, dict):
                raise ValueError()
        except (ValueError, RecursionError):
            return self._error("invalidJson", "请求内容无效", 400)
        try:
            self._json({"ok": True, "result": self.server.table.call(data)})
        except EngineError as err:
            self._error(err.code, err.message)
        except ProtocolError:
            self._error("offline", "模拟器连接已断开，请重新启动本地服务", 503)
        except (ValueError, RecursionError):
            self._error("invalidRequest", "请求数据无效", 400)


def existing_url() -> str | None:
    """Check a workspace-local marker against a live local server without launching a table."""
    try:
        marker = json.loads(INSTANCE.read_text("utf-8"))
        port = marker["port"]
        if type(port) is not int or not 1 <= port <= 65535:
            return None
        channel = http.client.HTTPConnection("127.0.0.1", port, timeout=1)
        try:
            channel.request("GET", "/_cardlab")
            response = channel.getresponse()
            if response.status == 200 and json.loads(response.read(512)) == {
                    "app": "CardLab", "instance": marker["instance"], "web": WEB_VERSION}:
                return f"http://127.0.0.1:{port}/"
        finally:
            channel.close()
    except (OSError, ValueError, TypeError, KeyError, http.client.HTTPException):
        pass
    return None


def show_url(url: str, no_browser: bool):
    print(url, flush=True)
    if not no_browser:
        print("若未自动打开，请复制上方地址到浏览器。", flush=True)
        with suppress(webbrowser.Error, OSError):
            webbrowser.open(url)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=0)
    parser.add_argument("--no-browser", action="store_true")
    parser.add_argument("--desktop", action="store_true", help="复用此目录已启动的本机对战窗口")
    args = parser.parse_args()
    if not 0 <= args.port <= 65535:
        parser.error("Expected 0 <= port <= 65535")
    if args.desktop and (url := existing_url()):
        print("已找到运行中的 CardLab，继续当前对局。")
        show_url(url, args.no_browser)
        return
    table = Table(DesktopClient())
    try:
        try:
            server = LocalServer(table, port=args.port)
        except OSError:
            if not args.desktop or not args.port:
                raise
            if url := existing_url():
                print("已找到运行中的 CardLab，继续当前对局。")
                show_url(url, args.no_browser)
                return
            print(f"本机端口 {args.port} 不可用，改用空闲端口。")
            server = LocalServer(table)
        with server:
            if args.desktop:
                marker = json.dumps({"port": server.server_port, "instance": server.instance})
                INSTANCE.write_text(marker, encoding="utf-8")
            try:
                show_url(server.origin + "/", args.no_browser)
                server.serve_forever()
            except KeyboardInterrupt:
                pass
            finally:
                if args.desktop:
                    with suppress(OSError):
                        if INSTANCE.read_text("utf-8") == marker:
                            INSTANCE.unlink()
    finally:
        table.client.close()


if __name__ == "__main__":
    main()
