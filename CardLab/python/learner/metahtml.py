"""Offline, read-only viewer for aggregated self-play reports."""
from __future__ import annotations

import json


def render(payload: dict) -> str:
    # A script's end tag is recognized even when its MIME type is application/json.
    data = json.dumps(payload, ensure_ascii=False, allow_nan=False, separators=(",", ":"))
    return _PAGE.replace("__DATA__", data.replace("<", r"\u003c").replace(">", r"\u003e").replace("&", r"\u0026"))


_PAGE = r"""<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
<title>CardLab · 环境分析</title>
<style>
:root{color-scheme:dark;--mint:#65ecbc;--sky:#88d9f9;--amber:#ffbd7b;--dim:#a3b4c3;--line:#2b3b49;--panel:#111c26}
*{box-sizing:border-box}
body{margin:0;background:#0a1118;color:#e7edf2;font:14px/1.55 "Segoe UI","Microsoft YaHei",sans-serif;font-variant-numeric:tabular-nums}
main{min-width:1060px;max-width:1640px;margin:auto;padding:0 2.5vw 32px}
header,.row,nav{display:flex;align-items:center;gap:12px}
.end{margin-left:auto}
header{height:56px;border-bottom:1px solid var(--line);font-size:13px}
header strong{font-size:20px;letter-spacing:-.6px}
header span,small,.muted{color:var(--dim)}
small{font-size:12px}
em{color:var(--mint);font-style:normal}
h1,h2,h3,p,ul{margin:0}
h1{font-size:26px}h2{font-size:19px}h3{font-size:14px}
.hero{margin:20px 0 12px}
button,select,input{font:inherit;color:inherit;border:1px solid var(--line);border-radius:6px;background:#16242f;padding:6px 11px;min-width:0}
button,select{cursor:pointer}
button:hover,select:hover{border-color:#7795a7}
:focus-visible{outline:2px solid var(--sky);outline-offset:-2px}
button[aria-pressed=true]{color:var(--mint);border-color:#419a86;background:#143530}
button b{font-weight:500;margin-left:9px}
nav{gap:6px;flex-wrap:wrap}
section,aside,article{background:var(--panel);border:1px solid var(--line);border-radius:10px;min-width:0;overflow:hidden}
section{margin-bottom:16px}
.numbers,.stats{display:grid;grid-template-columns:repeat(5,1fr)}
.numbers div{padding:13px 20px;border-right:1px solid var(--line)}
.numbers div:last-child{border:0}
.numbers strong{display:block;font-size:24px;font-weight:600}
.reading{padding:12px 20px;border-top:1px solid var(--line);color:var(--dim);font-size:13px;overflow-wrap:anywhere}
ul{padding-left:1.2em;margin-top:6px;color:#dce6ed}
li+li{margin-top:5px}li::marker{color:var(--mint)}
.grid{display:grid;grid-template-columns:minmax(0,1fr) clamp(340px,31%,440px);gap:16px;align-items:start}
.tools{padding:14px;justify-content:space-between;gap:6px;flex-wrap:wrap}
.tools .row{gap:6px;flex-wrap:wrap}
input{width:170px}
#hint{display:block;padding:0 14px 12px}
#viewport{overflow:auto;max-height:max(435px,62vh);scrollbar-color:#405568 #12202a}
table{border-collapse:separate;border-spacing:0;text-align:right;width:100%;font-size:13px;white-space:nowrap}
th,td{padding:10px 9px;border-bottom:1px solid var(--line)}
th{font-weight:500;color:var(--dim);position:sticky;top:0;background:#1a2a37;z-index:2}
th:first-child,td:first-child{text-align:left;position:sticky;left:0;padding-left:14px}
th:first-child{z-index:3}
td:first-child{background:var(--panel);z-index:1}
tr:hover td,tr:hover td:first-child{background:#182b39}
tr.chosen td,tr.chosen td:first-child{background:#163334}
.chosen td:first-child{box-shadow:inset 3px 0 var(--mint)}
td button{background:none;border:none;padding:0;text-align:left}
td:first-child button{max-width:215px;overflow:hidden;text-overflow:ellipsis;display:block;font-weight:600}
td button small{display:block;font-weight:400}
td b{font-size:15px}
.strong{color:var(--mint)}.weak{color:var(--amber)}.neutral{color:var(--sky)}
.matrix td,.matrix th{text-align:center;padding:2px;border:0}
.matrix td:first-child,.matrix th:first-child{text-align:left;padding:4px 12px 4px 14px}
.matrix th:not(:first-child){vertical-align:bottom}
.matrix th span{display:inline-block;writing-mode:vertical-lr;max-height:9em;overflow:hidden;text-overflow:ellipsis;padding:6px 0}
.matrix td:not(:first-child) button{display:block;min-width:54px;width:100%;padding:5px;text-align:center;border:1px solid transparent;border-radius:4px;background:#1d2f3c}
.matrix button small{font-size:11px}
.matrix button.strong{background:#124136!important}
.matrix button.weak{background:#432f26!important}
.matrix button.none{background:#17242e!important;color:#788b9c}
.matrix td:not(:first-child) button:hover,.matrix td button[aria-pressed=true]{outline:2px solid var(--sky);outline-offset:-2px}
aside{padding:18px;overflow-wrap:anywhere}
aside h2{margin-bottom:2px}
aside h3{margin:16px 0 7px}
aside select{width:100%;margin-top:6px}
aside p{margin-top:7px}
.divider{border-top:1px solid var(--line);margin-top:15px}
.stats{grid-template-columns:repeat(3,minmax(0,1fr));gap:6px;margin-top:10px}
.stats div{background:#192834;border-radius:5px;padding:8px 10px}
.stats b{display:block;font-size:18px}
aside ul,aside p{font-size:13px}
.cards{margin:14px 0 8px;background:#14252f;border:1px solid var(--line);border-radius:6px}
.cards summary{padding:9px 10px;cursor:pointer;color:var(--mint);font-weight:600}
.cards p{margin:0 10px 10px;font-size:12px;color:var(--dim)}
.cards input{display:block;width:calc(100% - 20px);margin:8px 10px;font-size:13px}
.cardlist{overflow:auto;max-height:54vh;scrollbar-color:#405568 #12202a}
.cardlist table{table-layout:fixed;white-space:normal}
.cardlist th,.cardlist td{padding:7px 6px;border:none}
.cardlist th:first-child{width:40%}
.cardlist td{vertical-align:top}
.cardlist td:first-child{position:static;background:transparent;padding-left:10px}
.cardlist td small{display:block}
.cardlist td span{display:block;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-size:12px}
.cardlist tbody:nth-child(even){background:var(--panel)}
.cardlist td[colspan]{padding-top:0;color:var(--dim);font-size:12px}
.cardlist td div{margin-top:3px;color:#dce6ed}
.choices{max-height:54vh;overflow:auto;scrollbar-color:#405568 #12202a}
.choices section{margin:0 8px 8px;border-radius:6px}
.choices h3{font-size:13px;margin:9px}
.choices strong{color:var(--sky);font-weight:500}
.choices summary{padding-top:0;font-size:13px}
.choices details p{white-space:pre-line}
.empty{padding:42px 16px;text-align:center;color:var(--dim)}
footer{padding:16px 0;font-size:13px}
footer p+p{margin-top:5px}
[hidden]{display:none}
</style>
</head>
<body>
<main>
<header><strong>Card<em>Lab</em></strong><span>自我对弈</span><b id="run"></b><span class="end" id="time"></span></header>
<div class="row hero">
<h1>环境分析</h1>
<select id="scope" aria-label="数据范围"></select>
<nav id="lanes" class="end" aria-label="对局来源"></nav>
</div>
<noscript>请启用 JavaScript 查看离线报告。</noscript>
<section id="summary"></section>
<div class="grid" id="workspace" hidden>
<article>
<div class="row tools">
<nav aria-label="展示方式"><button id="board">套牌表现</button><button id="matrix">对阵矩阵</button></nav>
<div class="row">
<select id="group" aria-label="选择分区"></select>
<input id="search" type="search" placeholder="搜索领袖、卡号或套牌" aria-label="搜索套牌">
</div>
</div>
<small id="hint"></small>
<div id="viewport"></div>
</article>
<aside id="detail" aria-live="polite"></aside>
</div>
<footer class="muted">
<p><em>读分提示</em>　强度分综合对手和先后手，范围 0–100，50 为分区平均水平。区间越宽越难判断。只在同一来源、同一分区内比较。胜率按实战胜场计算。</p>
<p>换边验证由候选模型与基准模型使用同一牌序交换套牌，每组两局计一个样本。验证对局不参与训练。</p>
<p>双方可能使用不同版本的模型。训练排局会影响遇到的对手和频次，不能据此推断真人环境的出场率或强度。打法观察仅供提出假说，模型晋级另行验证。</p>
</footer>
</main>
<script type="application/json" id="data">__DATA__</script>
<script>
'use strict';
const data = JSON.parse(document.getElementById('data').textContent);
const $ = id => document.getElementById(id);
const esc = value => String(value ?? '').replace(/[&<>"']/g, c =>
  ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[c]);
const list = notes => notes?.length ? '<ul>' + notes.map(note => '<li>'+esc(note)+'</li>').join('') + '</ul>' : '';
const count = n => Number(n || 0).toLocaleString('zh-CN');
const decimal = n => Number.isFinite(n) ? n.toFixed(1) : '—';
const rate = (wins, games) => games > 0 ? decimal(100*wins/games)+'%' : '—';
const group = d => d.group == null ? '未分区' : '分区 '+esc(d.group);
const grade = d => {
  const cls = d.grade === '偏强' ? 'strong' : d.grade === '偏弱' ? 'weak' : d.grade === '接近平均' ? 'neutral' : 'muted';
  return `<span class="${cls}">${esc(d.grade || '待积累')}</span>`;
};
const interval = d => Number.isFinite(d.low) && Number.isFinite(d.high)
  ? decimal(d.low)+' – '+decimal(d.high) : '—';
const scopes = data.scopes || [];
let decks = [], visible = [], selected = -1, opponent = -1, matrix = false;
const scope = () => scopes[$('scope').selectedIndex];
const match = (d, other) => other && Object.hasOwn(d.vs || {}, other.id) ? d.vs[other.id] : null;
const option = (value, name, active) => `<option value="${value}" ${active ? 'selected' : ''}>${esc(name)}</option>`;

function openScope() {
  const n = scope()?.lanes.findIndex(lane => lane.games > 0) ?? -1;
  openLane(Math.max(n, 0));
}

function openLane(index) {
  const lanes = scope()?.lanes || [], lane = lanes[index];
  $('lanes').innerHTML = lanes.map((l,i) =>
    `<button data-lane="${i}" aria-pressed="${i === index}">${esc(l.label)}<b>${count(l.games)}</b></button>`).join('');
  $('workspace').hidden = !lane?.decks.length;
  if (!lane) {
    $('summary').innerHTML = '<div class="empty">暂无自我对弈记录。完成首批对局后再查看报告。</div>';
    return;
  }
  const previous = decks[selected]?.id, previousOpponent = decks[opponent]?.id;
  decks = [...lane.decks].sort((a,b) => (a.group ?? Infinity)-(b.group ?? Infinity) ||
    (b.rating ?? -1)-(a.rating ?? -1) || b.games-a.games);
  const numbers = [
    ['实际对局', count(lane.games)], ['有效牌序', count(lane.samples)],
    ['对阵覆盖', count(lane.coverage)+' <small>/ '+count(lane.possible)+'</small>'],
    ['已出场套牌', decks.filter(d=>d.games).length+' <small>/ '+decks.length+'</small>'],
    ['独立分区', count(lane.groups)]
  ];
  $('summary').innerHTML = '<div class="numbers">'+numbers.map(([k,v]) =>
    `<div><small>${k}</small><strong>${v}</strong></div>`).join('')+'</div>'+
    `<div class="reading">${esc(scope().note)}　${esc(lane.note)}
    ${lane.games ? list(lane.insights) : '<p class="weak">此来源还没有对局，暂不判断强弱。</p>'}</div>`;
  const groups = [...new Set(decks.map(group))];
  $('group').innerHTML = '<option value="">全部分区</option>'+groups.map(g=>`<option>${g}</option>`).join('');
  $('search').value = '';
  selected = decks.findIndex(d => d.id === previous);
  opponent = decks.findIndex(d => d.id === previousOpponent);
  filterDecks();
}

function filterDecks() {
  const q = $('search').value.trim().toLowerCase();
  visible = decks.map((d,i)=>i).filter(i => {
    const d = decks[i];
    return (!$('group').value || $('group').value === group(d)) &&
      [d.name,d.leader,d.id].some(x=>String(x).toLowerCase().includes(q));
  });
  if (!visible.includes(selected)) {
    selected = visible[0] ?? -1;
    opponent = -1;
  }
  showTable();
}

function matrixCell(d, i, j) {
  if (i === j) return '<td class="muted">／</td>';
  const other = decks[j], m = match(d, other);
  const title = esc(d.name)+' 对 '+esc(other.name)+' · '+
    (m?.games ? count(m.wins)+' 胜 / '+count(m.games)+' 局，'+count(m.samples)+' 组牌序' : '未交手');
  const cls = !m?.games ? 'none' : m.wins*2 === m.games ? '' : m.wins*2 > m.games ? 'strong' : 'weak';
  const label = m?.games ? rate(m.wins,m.games)+'<small>'+count(m.wins)+'/'+count(m.games)+'</small>' : '—';
  return `<td><button data-vs="${j}" class="${cls}" title="${title}" aria-label="${title}">${label}</button></td>`;
}

function tableRow(i) {
  const d = decks[i];
  const name = `<td><button title="${esc(d.name)}">${esc(d.name)}<small>${esc(d.leader)} · ${group(d)}</small></button></td>`;
  const cells = matrix ? decks.map((_,j) => matrixCell(d,i,j)).join('') :
    `<td>${grade(d)}</td><td><b>${decimal(d.rating)}</b><small>　${interval(d)}</small></td>
    <td>${rate(d.wins,d.games)}<small>　${count(d.wins)}/${count(d.games)}</small></td>
    <td>${decimal(d.effective)}</td><td>${count(d.opponents)}</td>`;
  return `<tr data-row="${i}">${name}${cells}</tr>`;
}

function showTable() {
  $('board').setAttribute('aria-pressed',String(!matrix));
  $('matrix').setAttribute('aria-pressed',String(matrix));
  $('hint').textContent = matrix
    ? '按行看胜率，下方为胜场/对局。绿色过半，橙色不足半数。— 未交手，／ 同套牌。筛选仅作用于行。'
    : '共 '+visible.length+' 套。强度分以各区平均值 50 为基准，仅限区内比较。点套牌查看先后手和打法。';
  const columns = matrix
    ? '<th>我方 ↓　对手 →</th>'+decks.map(d=>`<th title="${esc(d.name)} · ${esc(d.leader)}"><span>${esc(d.name)}</span></th>`).join('')
    : '<th>套牌 / 分区</th><th>判断</th><th>强度分　估计区间</th><th>胜率　胜/局</th><th>有效样本</th><th>对手数</th>';
  $('viewport').innerHTML = visible.length ?
    `<table class="${matrix ? 'matrix' : ''}"><thead><tr>${columns}</tr></thead><tbody>${visible.map(tableRow).join('')}</tbody></table>` :
    '<div class="empty">没有匹配的套牌，请更改搜索词或分区。</div>';
  $('viewport').scrollTop = $('viewport').scrollLeft = 0;
  showDetail();
}

function record(d) {
  const rows = [['全场',d.wins,d.games], ['先手',d.first_wins,d.first_games],
    ['后手',d.wins-d.first_wins,d.games-d.first_games]];
  return '<div class="stats">'+rows.map(([name,w,g]) =>
    `<div><small>${name}</small><b>${rate(w,g)}</b><small>${g ? count(w)+' 胜 / '+count(g)+' 局' : '暂无对局'}</small></div>`).join('')+'</div>';
}

function experience(d) {
  const s = d.stats || {};
  if (!s.traced) return '<p class="muted">暂无打法记录。</p>';
  const stats = [['攻击',s.attacks],['打领袖',s.face],['打人物',s.board],
    ['登场',s.deploy],['贴咚',s.attach],['阻挡',s.blocks],
    ['普通反击',s.counters],['反击事件',s.counter_events],['被击倒',s.ko_lost]];
  const guard = s.guard_turns > 0 ?
    `<p>对方回合开始时，平均留有 ${decimal((s.guard_don || 0)/s.guard_turns)} 张可用咚和 ${decimal((s.guard_hand || 0)/s.guard_turns)} 张手牌。</p>
    <small>从第 2 回合起，共记录 ${count(s.guard_turns)} 次。</small>` : '';
  const damage = `<p>场均对方受伤 ${decimal((s.damage || 0)/s.traced)} 点。</p>
    <small>含战斗、效果及自伤，不含生命支付、零血终结。</small>`;
  return '<h3>场均操作 · 有记录的 '+count(s.traced)+' 局</h3><div class="stats">'+stats.map(([label,n]) =>
    `<div><small>${label}</small><b>${decimal((n || 0)/s.traced)}</b></div>`).join('')+'</div>'+guard+damage;
}

function cardStats(d, other) {
  if (!d.cards?.length) return '';
  const id = other ? 'matchCards' : 'cards';
  const title = other ? '对阵 '+esc(other.name)+' 的单卡表现' : '全部对手 · 单卡表现';
  const results = (wins, games) =>
    `<td>${rate(wins,games)}<small>${count(wins)} / ${count(games)}</small></td>`;
  const usage = c => Number.isFinite(c.usage)
    ? `<em>使用分 ${decimal(c.usage)}</em>　参考区间 ${interval(c)}`
    : '使用分待积累';
  const rows = d.cards.map(c => `<tbody>
    <tr><td>${esc(c.id)} · ${count(c.copies)} 张
      ${c.name ? '<span title="'+esc(c.name)+'">'+esc(c.name)+'</span>' : ''}</td>
      ${results(c.seen_wins,c.seen)}${results(c.opening_wins,c.opening)}</tr>
    <tr><td colspan="3">${usage(c)}<br>
      记录 ${count(c.games)} 局　可用 ${count(c.available)} 局　使用 ${count(c.used)} 局<br>
      打出 ${count(c.played)} 次　反击 ${count(c.countered)} 次
      ${c.counter_events ? '（含反击事件 '+count(c.counter_events)+' 次）' : ''}
      ${c.activated ? '<br>场上主动发动 '+count(c.activated)+' 次' : ''}
      ${c.note ? '<div>'+esc(c.note)+'</div>' : ''}</td></tr></tbody>`).join('');
  return `<details id="${id}" class="cards" ${$(id)?.open ? 'open' : ''}>
    <summary>${title} · ${count(d.cards.length)} 种</summary>
    ${other ? '<p>仅看我方 '+esc(decks[selected].name)+' 对阵 '+esc(other.name)+' 的用牌记录。</p>' : ''}
    <p>仅统计有单卡记录的对局，胜率下方为胜场 / 对局。起手以换牌结束时为准。可用指有合法打出或反击机会。</p>
    <p>可用满 20 局才显示使用分。分数为 AI 实际使用局数占可用局数的百分比，区间按各局独立估算。反击事件可同时记为打出和反击，使用局数只计一次。</p>
    <p>换牌选择、对手和对局长度都会影响数据。无法据此判断单卡强弱或带来的胜率变化，也不自动建议换卡。</p>
    <input type="search" class="cardSearch" placeholder="搜索卡名或卡号" aria-label="${title} · 搜索单卡">
    <div class="cardlist"><table aria-label="${title}"><thead><tr>
      <th>卡牌 / 投入</th><th>上手胜率</th><th>起手胜率</th>
    </tr></thead>${rows}</table><p hidden>没有匹配的卡牌。</p></div>
  </details>`;
}

function alternatives(d, other, actual) {
  const cards = d.alternatives || [];
  if (!cards.length && !d.environment_note) return '';
  const id = other ? 'matchAlternatives' : 'alternatives';
  const title = other ? '仅对阵 '+esc(other.name)+' 的备选单卡' : '可试的备选单卡';
  const field = (name,text) => text ? `<p><strong>${name}</strong>　${esc(text)}</p>` : '';
  const incumbent = item => {
    const c = actual?.cards?.find(x=>x.id===item.cut);
    return c ? field('原卡使用记录', `${c.id} 在这 ${count(c.games)} 局中上手 ${count(c.seen)} 局，有机会 ${count(c.available)} 局，实际使用 ${count(c.used)} 局，反击 ${count(c.countered)} 次。`) : '';
  };
  const rows = cards.map(c => `<section>
    <h3>${esc(c.id)}　${esc(c.name)}</h3>
    ${field('推荐依据',c.reason)}${field('对局依据',c.against)}${field('暂缓换入',c.hold)}
    ${incumbent(c)}
    ${c.description ? '<details><summary>查看卡效</summary><p>'+esc(c.description)+'</p></details>' : ''}
    ${c.original ? '<details><summary>对照原卡 '+esc(c.cut)+' 的效果</summary><p>'+esc(c.original)+'</p></details>' : ''}
  </section>`).join('');
  return `<details class="cards" id="${id}" ${$(id)?.open ? 'open' : ''}>
    <summary>${title} · ${count(cards.length)} 种</summary>
    <p>仅供挑选测试对象，不会自动换卡。能否提高胜率仍需实战验证。</p>
    ${field('环境权重',d.environment_note)}
    <div class="choices">${rows || '<p>当前没有备选单卡。</p>'}</div>
  </details>`;
}

function showDetail() {
  const d = decks[selected];
  $('detail').hidden = !d;
  if (!d) return;
  const old = $('viewport').querySelector('.chosen');
  if (old) old.classList.remove('chosen');
  const row = $('viewport').querySelector(`[data-row="${selected}"]`);
  row.classList.add('chosen');
  $('viewport').querySelector('[aria-pressed=true]')?.removeAttribute('aria-pressed');
  const others = decks.map((_,j) => j).filter(j => j !== selected);
  const games = j => match(d,decks[j])?.games || 0;
  others.sort((a,b) => games(b)-games(a));
  if (!others.includes(opponent)) opponent = others[0] ?? -1;
  row.querySelector(`[data-vs="${opponent}"]`)?.setAttribute('aria-pressed','true');
  const m = match(d,decks[opponent]);
  const build = data.builds?.[d.id] || d;
  const alternativesForOpponent = opponent < 0 ? '' :
    alternatives({alternatives:build.opponents?.[decks[opponent].id] || m?.alternatives},decks[opponent],m);
  const options = others.map(j=>option(j,decks[j].name+' · '+decks[j].leader+'　'+
    (games(j) ? count(games(j))+' 局' : '未交手'), j === opponent)).join('');
  const head = `<small>${esc(d.leader)} · ${group(d)}</small><h2>${esc(d.name)}</h2>`;
  const total = `<div class="row"><h3>套牌整体</h3><span class="end">${grade(d)}</span></div>
    <p class="muted">强度 ${decimal(d.rating)}　估计区间 ${interval(d)}　有效样本 ${decimal(d.effective)}</p>
    ${record(d)}${cardStats(d)}${alternatives(build,null,d)}${list(d.notes)}${experience(d)}`;
  const versus = !others.length ? '' :
    `<h3>指定对手</h3><select id="against" aria-label="指定对手">${options}</select>`+
    (m?.games ? `${record(m)}${cardStats(m,decks[opponent])}${alternativesForOpponent}
      <p class="muted">共 ${count(m.samples)} 组牌序。少量对局容易受抽牌顺序影响。</p>${list(m.notes)}` :
      '<p class="muted">未交手，无法判断这个对局的优劣。</p>' + alternativesForOpponent);
  $('detail').innerHTML = head + (matrix ? versus : total) + (versus ? '<div class="divider"></div>' : '') + (matrix ? total : versus);
}

$('scope').onchange = openScope;
$('lanes').onclick = e => {
  const b = e.target.closest('[data-lane]');
  if (b) openLane(Number(b.dataset.lane));
};
$('viewport').onclick = e => {
  const row = e.target.closest('[data-row]');
  if (!row) return;
  const cell = e.target.closest('[data-vs]');
  selected = Number(row.dataset.row);
  opponent = cell ? Number(cell.dataset.vs) : -1;
  showDetail();
};
$('detail').onchange = e => {
  if (e.target.id === 'against') {
    opponent = Number(e.target.value);
    showDetail();
    $('against').focus({preventScroll:true});
  }
};
$('detail').oninput = e => {
  if (!e.target.classList.contains('cardSearch')) return;
  const q = e.target.value.trim().toLowerCase();
  const cards = e.target.closest('details');
  const rows = cards.querySelectorAll('tbody');
  rows.forEach(row => {
    row.hidden = !row.rows[0].cells[0].textContent.toLowerCase().includes(q);
  });
  cards.querySelector('.cardlist p').hidden = [...rows].some(row => !row.hidden);
};
$('search').oninput = filterDecks;
$('group').onchange = filterDecks;
$('board').onclick = () => { matrix = false; showTable(); };
$('matrix').onclick = () => { matrix = true; showTable(); };
$('run').textContent = data.run || '';
$('time').textContent = '本轮 '+count(data.games)+' / '+count(data.target)+' 局　'+
  (data.start == null ? '' : '从第 '+count(data.start)+' 局起记录　')+'快照 '+(data.updated || '');
const initial = Math.max(0,scopes.findIndex(s=>s.lanes.some(l=>l.games > 0)));
$('scope').innerHTML = scopes.map((s,i)=>option(i,s.label,i===initial)).join('');
$('scope').hidden = !scopes.length;
openScope();
</script>
</body>
</html>
"""
