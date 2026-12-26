"""Read-only comparison of two 50-card lists using the same local art as the table."""
from __future__ import annotations

import base64
from collections import Counter
from html import escape
import json

from card_art import read_art


def comparison(folder, state, proposal):
    if not proposal:
        return "基础版", "当前版", state["base"], state["cards"]
    n = proposal.get("round")
    if n is not None:
        report = json.loads((folder / f"round-{int(n):05d}.json").read_text("utf-8"))
        trial = next(x for x in report["trials"] if x["changes"] == proposal["changes"])
        return f"第 {n} 轮原版", "试验版", report["original"], trial["cards"]
    current = state["cards"]
    other = current.copy()
    for k in proposal["cut"].split("、"):
        other.remove(k)
    other.extend(proposal["add"].split("、"))
    return "本轮原版", "测试中", current, other


def render(folder, state, proposal=None):
    left, right, before, after = comparison(folder, state, proposal)
    if len(before) != 50 or len(after) != 50:
        raise ValueError("对照牌表不完整。")
    old, new = Counter(before), Counter(after)
    leader = state["leader"]
    title = f"{leader}　{left} → {right}"
    entries = []
    for key in [leader] + sorted(old.keys() | new.keys(), key=lambda k: (old[k] == new[k], k)):
        card = read_art("/cards/" + key + ".png")
        caption = escape(state["names"].get(key, key))
        image = '<span class="empty">无本地卡图</span>'
        if card:
            raw, mime = card
            src = base64.b64encode(raw).decode("ascii")
            image = f'<img alt="{caption}" src="data:{mime};base64,{src}">'
        count = ("领袖" if key == leader else f"{old[key]} → {new[key]}"
                 if old[key] != new[key] else f"× {new[key]}")
        cls = "inc" if new[key] > old[key] else "dec" if old[key] > new[key] else ""
        entries.append(f'<button class="{cls}">{image}<b>{escape(key)}<strong>{count}</strong></b>'
                       f'<small title="{caption}">{caption}</small></button>')
    summary = (proposal or {}).get("summary", "")
    return _PAGE.replace("@title@", escape(title)).replace("@model@", escape(state["model"])).replace(
        "@summary@", escape(summary)).replace("@cards@", "".join(entries))


_PAGE = """<!doctype html>
<html lang="zh-CN"><meta charset="utf-8"><title>卡图对照 · @title@</title>
<style>
*{box-sizing:border-box}body{margin:32px auto;background:#0c151c;color:#e8f3f8;font:15px 'Microsoft YaHei UI',sans-serif;width:min(94%,1460px)}
h1{font-size:26px;letter-spacing:.02em}p{color:#a4bbc7}main{display:grid;grid-template-columns:repeat(auto-fill,minmax(164px,1fr));gap:14px}
button{background:#142330;color:inherit;border:1px solid #304553;padding:9px;cursor:zoom-in;text-align:left;border-radius:9px;min-width:0}
button:hover{border-color:white}img,.empty{width:100%;aspect-ratio:.715;object-fit:contain;display:grid;place-items:center;border-radius:5px}
b,small{display:block;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;margin-top:8px}small{color:#b8ccd8;font-size:13px}
strong{float:right;font-size:15px}.inc,.inc strong{border-color:#67e7b9;color:#67e7b9}.dec,.dec strong{border-color:#ffbf76;color:#ffbf76}
dialog{border:0;background:#142330;color:white;cursor:zoom-out;max-width:90vw}dialog::backdrop{background:#020810df}
dialog img{width:auto;height:74vh;max-width:84vw}
</style>
<h1>@title@</h1><p>@model@　主牌 50 张　·　绿色增加，橙色减少　·　点击放大，按 Esc 关闭</p>
<p>@summary@</p><main>@cards@</main><dialog></dialog>
<script>
const modal=document.querySelector('dialog');
document.querySelector('main').onclick=e=>{
 const card=e.target.closest('button');
 if(card){modal.replaceChildren(...Array.from(card.children,x=>x.cloneNode(true)));modal.showModal()}
};
modal.onclick=()=>modal.close();
</script></html>"""
