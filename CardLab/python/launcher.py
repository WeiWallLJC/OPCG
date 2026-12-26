"""CardLab desktop home. No server, model or training job starts on import."""
from __future__ import annotations

import importlib
import os
from pathlib import Path
import subprocess
import tkinter as tk
from tkinter import messagebox
import webbrowser

from cardlab import ROOT
from launcher_status import snapshot

# The command files remain usable from shortcuts and from the command line.
HOME = (1, 8, 4, 7)
TOOLS = (5, 6, 2, 3)
ACTIONS = {
    1: ("01 对战和复盘.cmd", "对战与复盘", "手动组牌、人机对战、导入日志", "#69e6c1"),
    8: ("08 AI构筑.cmd", "AI 构筑", "选择领袖，比较换牌和投入张数", "#9dbfff"),
    4: ("04 AI训练.cmd", "自对弈训练", "输入局数，或接着上次的进度练", "#ffc57c"),
    7: ("07 环境分析.cmd", "环境分析", "查看胜率、对阵表和单卡表现", "#c4a4ff"),
    5: ("05 斩杀和防守.cmd", "斩杀与防守", "专项训练 · 练习单个攻防局面", "#69e6c1"),
    6: ("06 回合进攻和防守.cmd", "回合攻防", "专项训练 · 练习整回合的决策", "#9dbfff"),
    2: ("02 无界面验证.cmd", "模拟器自检", "开发工具 · 检查规则、复盘和接口", "#ffc57c"),
    3: ("03 生成对局样本.cmd", "生成对局样本", "开发工具 · 导出随机对局日志", "#c4a4ff"),
}
BG, PANEL, EDGE, HOVER = "#0b141e", "#142330", "#273d4e", "#1a3040"
INK, MUTED, MINT = "#edf5fa", "#adc0d1", "#69e6c1"
FONT = "Microsoft YaHei UI"


def launch(key: int, root: Path = ROOT):
    """Use fixed action names. The project path never becomes shell syntax."""
    script = root / ACTIONS[key][0]
    if not script.is_file():
        raise FileNotFoundError(f"未找到 {script.name}，请检查 CardLab 目录。")
    if key == 8:
        # With a ready installation the builder needs no second console.
        py = root / ".venv" / "Scripts" / "pythonw.exe"
        if py.is_file() and (root/"bin/Release/net8.0/CardLab.dll").is_file() and (root/"python/build_ui.py").is_file():
            env = dict(os.environ, OMP_NUM_THREADS="1", MKL_NUM_THREADS="1")
            return subprocess.Popen([str(py), "-B", "-u", "-X", "utf8", "python/build_ui.py"],
                                    cwd=root, env=env)
    # Interactive prompts and the server have their own lifetime. Closing
    # this window must not kill a training run or an open match.
    return subprocess.Popen([os.environ.get("ComSpec", "cmd.exe"), "/d", "/c", "call", script.name],
                            cwd=root, creationflags=subprocess.CREATE_NEW_CONSOLE)


def _reserve_table(host):
    """Coordinate separate launchers until a new server has a verified URL."""
    host.RUNTIME.mkdir(exist_ok=True)
    handle = (host.RUNTIME / f"launch-web-{host.WEB_VERSION}.lock").open("a+b")
    try:
        if os.name == "nt":
            import msvcrt
            handle.seek(0)
            msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
        else:
            import fcntl
            fcntl.flock(handle.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError as error:
        handle.close()
        if isinstance(error, (BlockingIOError, PermissionError)):
            return None
        raise
    return handle


def _stamp(root):
    """Avoid rereading policy files or metrics while a launcher is idle."""
    runs = root / "runs"
    if not runs.is_dir():
        return ()
    return tuple(sorted((str(p), p.stat().st_mtime_ns) for folder in runs.iterdir()
                        if folder.name.startswith(("learn-", "basics-")) or folder.name == "first"
                        for p in (folder/"complete.json", folder/"policy.pt", folder/"metrics.json",
                                  folder/"job.json", folder/"训练总结.md") if p.is_file()))


def _icon(canvas, action, color):
    def line(*xy):
        canvas.create_line(*xy, fill=color, width=2, capstyle="round", joinstyle="round")

    if action in (1, 5):
        line(6, 6, 11, 7, 27, 23)
        line(8, 11, 23, 26, 29, 32)
        line(21, 29, 29, 21)
        line(5, 32, 14, 23)
        line(6, 21, 15, 30)
        line(22, 14, 29, 7, 33, 6, 32, 11, 25, 18)
    elif action in (8, 3):
        line(10, 29, 5, 29, 5, 6, 23, 6, 23, 9)
        canvas.create_rectangle(11, 11, 30, 33, width=2, outline=color)
        line(16, 22, 25, 22)
        line(20, 17, 20, 27)
    elif action in (4, 6):
        canvas.create_arc(5, 5, 33, 33, start=8, extent=143, style="arc", width=2, outline=color)
        canvas.create_arc(5, 5, 33, 33, start=188, extent=143, style="arc", width=2, outline=color)
        line(6, 6, 6, 13, 13, 13)
        line(25, 25, 32, 25, 32, 32)
        canvas.create_polygon(16, 13, 16, 25, 25, 19, fill=color)
    elif action == 7:
        for x, y in ((6, 23), (16, 16), (26, 8)):
            canvas.create_rectangle(x, y, x+5, 32, fill=color, outline="")
    else:
        canvas.create_oval(4, 4, 34, 34, width=2, outline=color)
        line(11, 19, 17, 25, 27, 13)


class Home:
    _web_stamp = None
    _table_version = None
    _table_lock = None

    def __init__(self, window):
        self.window = window
        window.title("CardLab · 主界面")
        window.configure(bg=BG)
        window.minsize(790, 515)
        width, height = 884, 572
        window.geometry(f"{width}x{height}+{max(0, (window.winfo_screenwidth()-width)//2)}"
                        f"+{max(0, (window.winfo_screenheight()-height)//2-25)}")
        self.tools = False
        self.jobs = {}
        self.stamp = None
        self.summary = None
        body = tk.Frame(window, bg=BG)
        body.pack(fill="both", expand=True, padx=30, pady=22)
        header = tk.Frame(body, bg=BG)
        header.pack(fill="x")
        logo = tk.Canvas(header, bg=BG, width=39, height=40, highlightthickness=0)
        logo.pack(side="left")
        logo.create_polygon(2, 9, 21, 4, 25, 31, 8, 35, fill="#337965")
        logo.create_rectangle(12, 8, 34, 36, fill=MINT, outline=BG, width=2)
        logo.create_polygon(23, 15, 28, 22, 23, 29, 18, 22, fill=BG)
        self.text(header, "CardLab", 28, bold=True).pack(side="left", padx=9)
        self.toggle = self.link(header, "更多工具  ›", self.switch)
        self.toggle.pack(side="right")
        self.caption = self.text(body, "", 15, MUTED)
        self.caption.pack(anchor="w", pady=(15, 9))
        self.board = tk.Frame(body, bg=BG)
        self.board.pack(fill="both", expand=True)
        self.board.columnconfigure((0, 1), weight=1, uniform="columns")
        self.board.rowconfigure((0, 1), weight=1, uniform="rows")
        self.stats = tk.Frame(body, bg=PANEL, highlightbackground=EDGE, highlightthickness=1)
        self.stats.pack(fill="x", pady=(18, 0))
        self.labels = []
        for title in ("实战模型", "最近训练", "换边验证"):
            col = tk.Frame(self.stats, bg=PANEL)
            col.pack(side="left", anchor="w", padx=(18, 0), pady=13, expand=True)
            self.text(col, title, 13, MUTED).pack(anchor="w")
            field = self.text(col, "读取中…", 15, bold=True)
            field.pack(anchor="w", pady=(5, 0))
            self.labels.append(field)
        self.open_summary = self.link(self.stats, "训练总结", self.read_summary)
        self.open_summary.configure(state="disabled")
        self.open_summary.pack(side="right", padx=14)
        self.note = self.text(body, "关闭主界面不会中断已打开的任务。", 13, MUTED)
        self.note.pack(anchor="w", pady=(15, 0))
        window.bind("<Escape>", lambda _: self.switch() if self.tools else None)
        self.draw()
        self.poll()

    @staticmethod
    def text(parent, value, size, color=INK, bold=False):
        return tk.Label(parent, text=value, bg=parent["bg"], fg=color, bd=0, padx=0, pady=0,
                        anchor="w", font=(FONT, -size, "bold" if bold else "normal"))

    @staticmethod
    def link(parent, title, command):
        return tk.Button(parent, text=title, command=command, fg=MINT, bg="#183834",
                         activeforeground=INK, activebackground="#235349", disabledforeground=MUTED,
                         relief="flat", bd=0, padx=14, pady=8, cursor="hand2", font=(FONT, -14, "bold"))

    def switch(self):
        self.tools = not self.tools
        self.draw()

    def draw(self):
        for child in self.board.winfo_children():
            child.destroy()
        self.toggle.configure(text="‹  返回主页" if self.tools else "更多工具  ›")
        self.caption.configure(text="专项训练与开发工具" if self.tools else "常用功能")
        self.tiles = {}
        for i, key in enumerate(TOOLS if self.tools else HOME):
            tile = self.tile(key)
            tile.grid(row=i//2, column=i%2, sticky="nsew",
                      padx=(0, 7) if i%2 == 0 else (7, 0), pady=(0, 7) if i < 2 else (7, 0))
            self.tiles[key] = tile

    def tile(self, key):
        _, title, subtitle, accent = ACTIONS[key]
        box = tk.Frame(self.board, bg=PANEL, takefocus=True, highlightthickness=1,
                       highlightbackground=EDGE, highlightcolor=accent)
        icon = tk.Canvas(box, bg=PANEL, highlightthickness=0, width=38, height=38)
        icon.place(x=18, rely=.5, anchor="w")
        self.text(box, title, 21, bold=True).place(x=73, rely=.5, y=-29)
        self.text(box, subtitle, 14, MUTED).place(x=73, rely=.5, y=8)
        self.text(box, "›", 29, accent).place(relx=1, rely=.5, x=-20, anchor="e")
        _icon(icon, key, accent)

        def hover(active):
            for widget in (box, *box.winfo_children()):
                widget.configure(bg=HOVER if active else PANEL)
            box.configure(highlightbackground=accent if active else EDGE)

        for widget in (box, *box.winfo_children()):
            widget.configure(cursor="hand2")
            widget.bind("<Button-1>", lambda _: self.open(key))
        box.bind("<Enter>", lambda _: hover(True))
        box.bind("<Leave>", lambda _: hover(False))
        for event in ("<Return>", "<space>"):
            box.bind(event, lambda _: self.open(key))
        return box

    def read_summary(self):
        if self.summary:
            try:
                subprocess.Popen(["notepad.exe", str(self.summary)])
            except OSError as error:
                messagebox.showerror("无法打开训练总结", str(error), parent=self.window)

    def _table_host(self):
        # A home window may stay open through an upgrade. Refresh only the
        # launcher's local identity check, never the process hosting a match.
        import web
        stamp = Path(web.__file__).stat().st_mtime_ns
        if self._web_stamp is not None and self._web_stamp != stamp:
            importlib.reload(web)
        self._web_stamp = stamp
        return web

    def open(self, key):
        title = ACTIONS[key][1]
        running = key in self.jobs and self.jobs[key].poll() is None
        try:
            if key == 1:
                host = self._table_host()
                if url := host.existing_url():
                    try:
                        opened = webbrowser.open(url)
                    except (webbrowser.Error, OSError):
                        opened = False
                    self.note.configure(text="已重新打开当前牌桌。" if opened else f"请在浏览器中打开 {url}")
                    return
                if running and self._table_version == host.WEB_VERSION:
                    self.note.configure(text="牌桌服务正在启动或暂时未响应，请稍后再试。")
                    return
                # A previous version owns its own console. The new desktop
                # server picks a free port if that console still has a game.
                self._release_table()
                self._table_lock = _reserve_table(host)
                if self._table_lock is None:
                    self.note.configure(text="另一主窗口正在启动牌桌服务，请稍后再试。")
                    return
            elif running:
                self.note.configure(text=f"「{title}」窗口已打开，请切换到原窗口继续。")
                return
            self.jobs[key] = launch(key)
            if key == 1:
                self._table_version = host.WEB_VERSION
            tip = {1: "对战期间请保留牌桌服务窗口。", 4: "请在训练窗口内查看提示与进度。",
                   7: "正在刷新本地报告，完成后会在浏览器中打开。"}.get(key, "请在新窗口中操作。")
            self.note.configure(text=f"已启动「{title}」。{tip}")
        except OSError as error:
            if key == 1:
                self._release_table()
            messagebox.showerror(f"无法启动{title}", str(error), parent=self.window)

    def _release_table(self):
        if self._table_lock is not None:
            self._table_lock.close()
            self._table_lock = None

    def poll(self):
        for key, process in list(self.jobs.items()):
            result = process.poll()
            if result is not None:
                del self.jobs[key]
                if key == 1:
                    self._release_table()
                self.stamp = None
                if key == 7 and not result:
                    self.note.configure(text="环境报告已在默认浏览器中打开。")
                    continue
                suffix = "已退出。" if not result else "已退出，请检查该功能的启动提示。"
                self.note.configure(text=f"「{ACTIONS[key][1]}」{suffix}")
        try:
            stamp = _stamp(ROOT)
            if stamp != self.stamp:
                data = snapshot(ROOT)
                self.stamp = stamp
                self.summary = data["summary"]
                self.open_summary.configure(state="normal" if self.summary else "disabled")
                for key, field in zip(("model", "progress", "result"), self.labels):
                    field.configure(text=data[key])
        except (OSError, ValueError, RuntimeError):
            self.note.configure(text="暂时无法读取训练进度，稍后自动重试。")
        self.window.after(2500, self.poll)


if __name__ == "__main__":
    try:
        Home(tk.Tk()).window.mainloop()
    except Exception as exc:
        messagebox.showerror("CardLab 启动失败", str(exc))
        raise
