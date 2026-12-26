"""Desktop controls for independent CardLab deck experiments."""

from __future__ import annotations

from collections import Counter
from copy import deepcopy
import queue
import threading
import tkinter as tk
from tkinter import ttk
import traceback
import unicodedata

BG, PANEL, FIELD, LINE = "#0b131b", "#121f29", "#1b2c39", "#324653"
INK, DIM, MINT, GOLD = "#e7eff5", "#a6bdce", "#69e8bc", "#ffc383"
FONT = "Microsoft YaHei UI"

# Lookup keys are parts of catalog names, not particular printings.
_ALIASES = """
ace 艾斯
newgate 白胡子 纽盖特
sabo 萨波
luffy 路飞 鲁夫
arlong 阿龙 恶龙
belobetty 贝蒂
boahancock 汉库克 女帝
brook 布鲁克
buggy 巴基
caesar 凯撒
carrot 加洛特
katakuri 卡塔库栗
linlin 玲玲 大妈
pudding 布琳 布丁
crocodile 克洛克达尔 沙鳄鱼 老沙
doflamingo 多弗朗明哥 明哥
rosinante 罗西南迪 柯拉松
mihawk 米霍克 鹰眼
ivankov 伊万科夫 人妖王
enel 艾尼路
kid 基德
foxy 福克西
franky 弗兰奇
moria 莫利亚
roger 罗杰
hannyabal 汉尼拔
hody 霍迪
iceburg 冰山
imu 伊姆
issho 藤虎 一笑
bonney 波妮 邦妮
jinbe 甚平
kaido 凯多
kalgara 卡尔加拉
karoo 跑得快 卡鲁
kinemon 锦卫门
king 烬
koala 克尔拉
koby 克比
oden 御田
krieg 克里克
kuro 克洛
kuzan 库赞 青雉
kyros 居鲁士
lim 莉姆
lucy 路西
magellan 麦哲伦
marco 马尔科
teach 黑胡子 蒂奇
dragon 龙 多拉格
garp 卡普
allsunday 周日小姐 罗宾
nami 娜美
vivi 薇薇
robin 罗宾
perona 佩罗娜
queen 奎因
rebecca 蕾贝卡
lucci 路奇
xebec 洛克斯
zoro 索隆 佐罗
sanji 山治
gunko 军子圣 军子
sakazuki 赤犬 萨卡斯基
sengoku 战国
shanks 香克斯 红发
shirahoshi 白星
rayleigh 雷利
smoker 斯摩格 烟鬼
spandam 斯潘达姆
sugar 砂糖
chopper 乔巴
trafalgarlaw 罗 罗殿
usopp 乌索普
uta 乌塔
vegapunk 贝加庞克
reiju 蕾玖
yamato 大和
zephyr 泽法
"""
ALIASES = [line.split() for line in _ALIASES.strip().splitlines()]
COLORS = dict(Red="红", Green="绿", Blue="蓝", Purple="紫", Black="黑", Yellow="黄")


def compact(text):
    return "".join(c for c in unicodedata.normalize("NFKC", text).casefold() if c.isalnum())


def leader_entry(row):
    name, colors = row["name"], row["colors"]
    for key, cn in COLORS.items():
        colors = colors.replace(key, cn)
    colors = compact(colors)
    cn, _, english = name.rpartition(" · ")
    normalized = compact(english)
    aliases = [a for _, a in sorted((normalized.index(key), a)
                                    for key, *a in ALIASES if key in normalized)]
    title = "＆".join(a[0] for a in aliases) or name
    label = cn or colors + " " + title
    search = compact(" ".join([label, name, row["id"], row["colors"]] + [s for a in aliases for s in a]))
    return label, search


def work(task, leader, rounds, workers, stop, messages):
    """Only the main thread owns Tk. Snapshot mutable progress before queuing."""
    try:
        from build_job import export_deck, leaders, load, run, setup

        def report(state):
            messages.put(("progress", deepcopy(state)))

        if task == "leaders":
            result = leaders()
        elif task == "load":
            result = load(leader)
        elif task == "setup":
            result = setup(leader)
        elif task == "export":
            result = export_deck(leader)
        else:
            result = setup(leader)
            report(result)
            if not stop.is_set():
                result = run(leader, rounds, workers, report, stop)
        messages.put(("done", result))
    except Exception as exc:
        traceback.print_exc()
        messages.put(("error", str(exc) or type(exc).__name__))


def label(parent, text="", size=10, color=INK, bold=False, **kw):
    return tk.Label(parent, text=text, bg=parent["bg"], fg=color, anchor="w", justify="left",
                    font=(FONT, size, "bold" if bold else "normal"), **kw)


def table(parent, columns):
    area = tk.Frame(parent, bg=PANEL)
    area.pack(fill="both", expand=True, pady=(8, 0))
    tree = ttk.Treeview(area, columns=[c[0] for c in columns], show="headings", selectmode="browse", height=4)
    for name, width, stretch in columns:
        tree.heading(name, text=name, anchor="w" if stretch else "center")
        tree.column(name, width=width, minwidth=40, stretch=stretch, anchor="w" if stretch else "center")
    scroll = ttk.Scrollbar(area, command=tree.yview)
    tree.configure(yscrollcommand=scroll.set)
    scroll.pack(side="right", fill="y")
    tree.pack(fill="both", expand=True)
    tree.tag_configure("up", foreground=MINT)
    tree.tag_configure("down", foreground=GOLD)
    return tree


class Builder:
    def __init__(self, root):
        self.root = root
        root.title("CardLab · AI 构筑")
        root.configure(bg=BG)
        root.geometry(f"{min(1440, root.winfo_screenwidth()-55)}x{min(880, root.winfo_screenheight()-90)}")
        root.minsize(1100, 650)
        root.protocol("WM_DELETE_WINDOW", self.close)
        style = ttk.Style(root)
        style.theme_use("clam")
        style.configure(".", font=(FONT, 10), background=FIELD, foreground=INK,
                        bordercolor=LINE, lightcolor=FIELD, darkcolor=FIELD, arrowcolor=INK,
                        fieldbackground=FIELD, insertcolor=INK, troughcolor=PANEL)
        style.configure("Treeview", background=PANEL, fieldbackground=PANEL, rowheight=30, borderwidth=0)
        style.map("Treeview", background=[("selected", "#215248")], foreground=[("selected", "#fff")])
        style.configure("Treeview.Heading", padding=5, foreground=DIM)
        style.configure("TButton", padding=(9, 7))
        style.configure("Start.TButton", foreground=BG, background=MINT)
        for typ in ("TButton", "Start.TButton"):
            style.map(typ, background=[("disabled", FIELD), ("active", "#376375")],
                      foreground=[("disabled", "#81919b"), ("active", "#ffffff")])
        style.map("TCombobox", fieldbackground=[("readonly", FIELD)], foreground=[("readonly", INK)])
        root.option_add("*TCombobox*Listbox.background", FIELD)
        root.option_add("*TCombobox*Listbox.foreground", INK)

        self.task, self.leader, self.state = "", "", None
        self.stop, self.messages = threading.Event(), queue.SimpleQueue()
        self.closing = False
        self.catalog, self.rows = {}, {}
        self.rounds, self.workers = tk.StringVar(value="3"), tk.StringVar(value="1")
        self.query = tk.StringVar()
        outer = tk.Frame(root, bg=BG, padx=18, pady=14)
        outer.pack(fill="both", expand=True)
        head = tk.Frame(outer, bg=BG)
        head.pack(fill="x", pady=(0, 12))
        label(head, "CardLab", 16, MINT, True).pack(side="left")
        label(head, "AI 构筑", 16, INK, True).pack(side="left", padx=14)
        label(head, "与普通训练分开保存　·　固定 AI，同条件对局比较　·　每轮多方案筛选，含同卡 0–4 张试验",
              color=DIM).pack(side="left")
        self.status = label(outer, color=MINT, wraplength=1010)
        self.status.pack(side="bottom", fill="x", pady=(10, 0))
        left = tk.Frame(outer, bg=PANEL, padx=12, pady=12, width=260)
        left.pack(side="left", fill="y", padx=(0, 12))
        left.pack_propagate(False)
        self.leader_count = label(left, "领袖", 12, INK, True)
        self.leader_count.pack(fill="x")
        label(left, "输入中文名、英文名或卡号", 9, DIM).pack(fill="x", pady=4)
        self.search = ttk.Entry(left, textvariable=self.query, width=18)
        self.search.pack(fill="x", ipady=4)
        self.leaders = table(left, [("领袖", 130, True), ("卡号", 84, False)])
        self.leaders.bind("<<TreeviewSelect>>", self.choose)
        self.query.trace_add("write", self.filter)
        self.search.bind("<Return>", self.first)

        main = tk.Frame(outer, bg=BG)
        main.pack(fill="both", expand=True)
        self.title = label(main, "选择领袖后准备基础构筑", 14, INK, True)
        self.title.pack(fill="x")
        self.model = label(main, color=DIM, wraplength=760)
        self.model.pack(fill="x", pady=(2, 8))
        actions = tk.Frame(main, bg=BG)
        actions.pack(fill="x")
        self.setup = ttk.Button(actions, text="准备基础构筑", command=lambda: self.start("setup"))
        self.setup.pack(side="left", padx=(0, 10))
        label(actions, "追加轮数").pack(side="left")
        self.amount = ttk.Spinbox(actions, from_=0, to=99999, width=5, textvariable=self.rounds)
        self.amount.pack(side="left", padx=5, ipady=3)
        label(actions, "并行").pack(side="left")
        self.parallel = ttk.Combobox(actions, width=2, values=(1, 2, 3, 4), textvariable=self.workers)
        self.parallel.pack(side="left", padx=5, ipady=3)
        self.go = ttk.Button(actions, text="开始测试", style="Start.TButton", command=lambda: self.start("run"))
        self.go.pack(side="left", padx=(6, 4))
        self.pause = ttk.Button(actions, text="请求暂停", command=self.request_stop)
        self.pause.pack(side="left")
        self.export = ttk.Button(actions, text="导出到游戏构筑", command=lambda: self.start("export"))
        self.export.pack(side="right")
        label(main, "填 0 可持续测试。暂停在当前小批保存后生效，按领袖自动续接。导出会新建一套牌。", 9, DIM).pack(fill="x", pady=6)
        self.score = label(main, "累计 0 局　·　0 轮　·　采用 0 个方案", 12, MINT, True)
        self.score.pack(fill="x")
        self.progress = label(main, color=DIM, wraplength=760)
        self.progress.pack(fill="x", pady=(2, 10))
        panels = tk.Frame(main, bg=BG)
        panels.pack(fill="both", expand=True)
        panels.columnconfigure((0, 1), weight=1, uniform="half")
        panels.rowconfigure(0, weight=1)
        deck = tk.Frame(panels, bg=PANEL, padx=10, pady=10)
        deck.grid(row=0, column=0, sticky="nsew", padx=(0, 5))
        card_heading = tk.Frame(deck, bg=PANEL)
        card_heading.pack(fill="x", pady=(0, 4))
        self.deck_title = label(card_heading, "基础与当前构筑", 11, INK, True)
        self.deck_title.pack(side="left")
        self.preview = ttk.Button(card_heading, text="查看卡图", command=self.preview_cards)
        self.preview.pack(side="right")
        self.cards = table(deck, [("卡号", 89, False), ("卡名", 130, True),
                                  ("基础", 46, False), ("当前", 46, False), ("变化", 48, False)])
        self.card_name = label(deck, "点选查看完整卡名", 9, DIM, wraplength=340)
        self.card_name.pack(fill="x", pady=(8, 0))
        self.cards.bind("<<TreeviewSelect>>", self.show_card)
        review = tk.Frame(panels, bg=PANEL, padx=10, pady=10)
        review.grid(row=0, column=1, sticky="nsew", padx=(5, 0))
        plan_heading = tk.Frame(review, bg=PANEL)
        plan_heading.pack(fill="x", pady=(0, 4))
        label(plan_heading, "方案记录　·　点选查看理由", 11, INK, True).pack(side="left")
        self.compare = ttk.Button(plan_heading, text="对照方案卡图", command=lambda: self.preview_cards(True))
        self.compare.pack(side="right")
        self.history = table(review, [("轮次 / 加入", 110, True), ("原版胜", 62, False), ("试验胜", 62, False),
                                     ("组数", 54, False), ("结论", 68, False)])
        self.history.bind("<<TreeviewSelect>>", self.show_plan)
        notes = tk.Frame(review, bg=FIELD)
        notes.pack(fill="both", expand=True, pady=(8, 0))
        self.notes = tk.Text(notes, bg=FIELD, fg=INK, relief="flat", font=(FONT, 10), wrap="char",
                             padx=10, pady=8, spacing3=4, height=9, width=20, state="disabled")
        scroll = ttk.Scrollbar(notes, command=self.notes.yview)
        self.notes.configure(yscrollcommand=scroll.set)
        scroll.pack(side="right", fill="y")
        self.notes.pack(fill="both", expand=True)
        self.controls()
        self.start("leaders")
        self.poll()

    def filter(self, *_):
        query = compact(self.query.get())
        self.leaders.delete(*self.leaders.get_children())
        for key, (_, title, index) in self.catalog.items():
            if query in index:
                self.leaders.insert("", "end", iid=key, values=(title, key))
        count = len(self.leaders.get_children())
        self.leader_count.configure(text=f"领袖　{count}")
        if self.leader and self.leaders.exists(self.leader):
            self.leaders.selection_set(self.leader)
        elif self.leader:
            self.leader = ""
            self.title.configure(text="请选择领袖")
            self.render(None)
            self.controls()
        self.status.configure(text="选择领袖，或按回车选中第一项。" if count else "没有匹配的领袖。", fg=DIM)

    def first(self, *_):
        choices = self.leaders.get_children()
        if choices and not self.task:
            self.leaders.selection_set(choices[0])
            self.leaders.see(choices[0])

    def choose(self, *_):
        chosen = self.leaders.selection()
        if not chosen or chosen[0] == self.leader:
            return
        if self.task:
            if self.leader:
                self.leaders.selection_set(self.leader)
            return
        self.leader = chosen[0]
        name, title, _ = self.catalog[self.leader]
        self.title.configure(text=f"{title}　{self.leader}　{name.rpartition(' · ')[2]}")
        self.render(None)
        self.start("load")

    def controls(self):
        idle = not self.task
        ready = idle and self.leader and self.state
        self.preview.configure(state="normal" if self.state else "disabled")
        self.compare.configure(state="normal" if self.state and self.rows else "disabled")
        for widget, on in [(self.search, idle), (self.amount, idle),
                           (self.setup, idle and self.leader and not self.state),
                           (self.go, ready), (self.export, ready),
                           (self.pause, self.task == "run" and not self.stop.is_set())]:
            widget.configure(state="normal" if on else "disabled")
        self.leaders.state(["!disabled" if idle else "disabled"])
        self.parallel.configure(state="readonly" if idle else "disabled")
        self.go.configure(text="继续测试" if self.state and (self.state.get("games") or self.state.get("active"))
                          else "开始测试")

    def start(self, task):
        if self.task or self.closing or (task != "leaders" and not self.leader):
            return
        rounds, workers = 3, 1
        if task == "run":
            try:
                rounds, workers = int(self.rounds.get()), int(self.workers.get())
                if rounds < 0 or workers not in range(1, 5):
                    raise ValueError
            except ValueError:
                self.status.configure(text="追加轮数请填非负整数，并行数选 1 到 4。", fg=GOLD)
                return
        self.task = task
        self.stop = threading.Event()
        tip = {"leaders": "正在读取领袖列表…", "load": "正在读取已保存的构筑…",
               "setup": "正在准备基础构筑…", "run": "正在对战测试，新批次完成后自动更新。",
               "export": "正在创建游戏套牌…"}
        self.status.configure(text=tip[task], fg=MINT)
        self.controls()
        threading.Thread(target=work, args=(task, self.leader, rounds, workers, self.stop, self.messages)).start()

    def request_stop(self):
        if self.task == "run":
            self.stop.set()
            self.status.configure(text="已请求暂停。等待当前小批保存，请保留窗口。", fg=GOLD)
            self.controls()

    def close(self):
        if self.task:
            self.closing = True
            self.request_stop()
            self.status.configure(text="正在等待当前操作结束，完成后会自动关闭。", fg=GOLD)
        else:
            self.root.destroy()

    def poll(self):
        while not self.messages.empty():
            event, value = self.messages.get()
            if event == "progress":
                self.render(value)
                continue
            task, self.task = self.task, ""
            if event == "error":
                self.closing = False
                self.status.configure(text=f"操作未完成。{value}", fg=GOLD)
            elif self.closing:
                self.root.destroy()
                return
            elif task == "leaders":
                self.catalog = {r["id"]: (r["name"], *leader_entry(r)) for r in value}
                self.filter()
                self.search.focus_set()
            elif task == "export":
                self.status.configure(text=f"已新建套牌「{value}」。在对战与复盘的构筑列表中查看。", fg=MINT)
            else:
                self.render(value)
                if task == "run":
                    text = "已暂停。继续测试会从保存处接着进行。" if self.stop.is_set() else "本次测试已结束。"
                else:
                    text = "已读取构筑，可按需测试或导出。" if value else "请先准备基础构筑，这一步不打对战。"
                self.status.configure(text=text, fg=MINT)
            self.controls()
        self.root.after(130, self.poll)

    def render(self, state):
        self.state = state
        s = state or {}
        self.model.configure(text=f"固定模型　{s.get('model', '')}　 ·　{s.get('method', '')}" if state else "")
        self.score.configure(text=f"累计 {s.get('games', 0):,} 局　·　{s.get('rounds', 0)} 轮　·　采用 {s.get('accepted', 0)} 个方案")
        self.progress.configure(text=s.get("progress", "每轮先少量对战，再用新牌序复验入围方案。"))
        base, now = Counter(s.get("base", [])), Counter(s.get("cards", []))
        self.deck_title.configure(text=f"基础 {base.total()} 张　·　当前 {now.total()} 张")
        if (base, now) != getattr(self, "_last_deck", None):
            self._last_deck = base, now
            self.cards.delete(*self.cards.get_children())
            self.card_name.configure(text="点选查看完整卡名")
            for code in sorted(base.keys() | now.keys()):
                delta = now[code] - base[code]
                tag = "up" if delta > 0 else "down" if delta < 0 else ""
                self.cards.insert("", "end", iid=code, tags=(tag,),
                                  values=(code, s.get("names", {}).get(code, ""), base[code], now[code],
                                          f"{delta:+d}" if delta else "—"))
        selected = self.history.selection()
        follow = not selected or selected[0] == next(iter(self.rows), None)
        self.history.delete(*self.history.get_children())
        self.rows = {}
        history = s.get("history", [])
        if s.get("active"):
            self.rows["active"] = s["active"]
        # History can be trimmed from the front. Number backwards from each
        # completed round so a saved selection still references the same plan.
        counts = Counter()
        for row in reversed(history):
            number = row.get("round", s.get("rounds", 0))
            counts[number] += 1
            self.rows[f"{number}-{counts[number]}"] = row
        for key, row in self.rows.items():
            active = key == "active"
            result = "已采用" if row.get("adopted") else "未采用"
            if active:
                result = "测试中" if self.task == "run" else "待续测"
            number = row.get("round", s.get("rounds", 0) + int(active))
            caption = f"{number} · {(row.get('add') or '').split('、')[0]}"
            self.history.insert("", "end", iid=key, tags=("up" if row.get("adopted") else "",),
                                values=(caption, row.get("base_wins", 0),
                                        row.get("trial_wins", 0), row.get("pairs", 0), result))
        if self.rows:
            key = next(iter(self.rows)) if follow or selected[0] not in self.rows else selected[0]
            self.history.selection_set(key)
            self.history.see(key)
        self.show_plan()

    def preview_cards(self, trial=False):
        if not self.state:
            return
        from build_job import _folder
        from build_preview import render
        from learner.storage import write
        import webbrowser
        row = None
        if trial:
            selected = self.history.selection()
            row = self.rows.get(selected[0]) if selected else None
            if not row:
                self.status.configure(text="请先选择要查看的试验方案。", fg=GOLD)
                return
        try:
            folder = _folder(self.state["leader"])
            path = folder / ("试验卡图.html" if trial else "构筑卡图.html")
            write(path, render(folder, self.state, row))
            if not webbrowser.open(path.as_uri()):
                self.status.configure(text=f"可在本机打开 {path}", fg=GOLD)
        except Exception as exc:
            self.status.configure(text=f"卡图暂时无法打开。{exc}", fg=GOLD)

    def show_card(self, *_):
        chosen = self.cards.selection()
        if chosen:
            key = chosen[0]
            self.card_name.configure(text=key+"　"+(self.state or {}).get("names", {}).get(key, ""))

    def show_plan(self, *_):
        self.compare.configure(state="normal" if self.state and self.rows else "disabled")
        chosen = self.history.selection()
        row = self.rows.get(chosen[0]) if chosen else None
        if row:
            lines = [row.get("changes"), row.get("reason"), row.get("summary")]
            for title, field in (("加入", "add"), ("取出", "cut")):
                values = Counter(x.strip() for x in (row.get(field) or "").split("、") if x.strip())
                names = (self.state or {}).get("names", {})
                lines.extend(f"{title} {n} 张　{key} {names.get(key, '')}" for key, n in values.items())
            text = "\n".join(line for line in lines if line)
        else:
            text = "测试后可查看每种方案的换卡理由、原版与试验版胜场，以及最终是否采用。"
        self.notes.configure(state="normal")
        self.notes.delete("1.0", "end")
        self.notes.insert("end", text)
        self.notes.configure(state="disabled")


if __name__ == "__main__":
    window = tk.Tk()
    Builder(window)
    window.mainloop()
