# 接口、日志和版本约定

## 卡表与开局配置

以下命令在 `CardLab` 目录执行。命令行的 `sample` 和 `decks` 在标准输出返回完整 `setup` JSON，不会直接开始对局。

```powershell
dotnet bin/Release/net8.0/CardLab.dll coverage 卡效进度.tsv
dotnet bin/Release/net8.0/CardLab.dll sample yamato
dotnet bin/Release/net8.0/CardLab.dll decks inputs/decks/ace.deck inputs/decks/shanks.deck
```

- 卡面要求二选一时，动作 `mode` 先选择效果分支，`amount` 从 1 开始。分支确定后再计算目标。随机弃牌由裁判使用局内随机状态抽取，不给任一座位选择手牌位置。弃置结果进入公开日志。
- `audit-pool` 运行跨系列混合测试。只用于检测结算冲突和重放完整性，领袖颜色为测试临时扩展。不会输出训练样本。
- `coverage [FILE.tsv]` 返回本地全卡表汇总和各原构筑的检查结果。指定文件名时还会写入或覆盖逐卡表。`plain` 计入 `ready`。每副构筑的 `total`、`implemented` 按不同卡号计，`missing` 列出未通过核对的编号。即使没有缺卡，仍需查看 `reason` 中的张数等问题。旧命令 `scan` 仅检查本地原始字段的可解析情况。
- `sample NAME` 可选 `ace`、`shanks`、`newgate`、`baji`、`mihawk`、`luffy`、`yamato`、`rbace`、`sabo` 及预组 `st01` 至 `st09`。保留 `demo`、`blue`、`duel`、`reverse`。详见[对阵表](README.md#可选构筑)。`sabo` 临时补 2 张 OP04-016，直接读取原文件仍按 48 张主牌判定不足。
- `decks LEFT RIGHT [--experimental]` 按座位顺序读取两份 UTF-8 套牌文件。首个非空行写领袖，例如 `1xOP16-079`。其后每行按 `4xOP16-091` 格式写主牌，合计 50 张。标志仅额外放行自动转换待核对的候选。未实现卡、未知编号、缺少定义或构筑违规仍会拒绝。自定义 `setup` 只验证规则结构，训练端还应记录构筑及卡表来源、是否试用候选，并分开保存实验数据。

在 `CardLab` 目录用 Python 组合两副原构筑并开局，可以直接读取命令输出。

```python
import json
import subprocess
from python.cardlab import Client

setup = json.loads(subprocess.check_output([
    "dotnet", "bin/Release/net8.0/CardLab.dll", "decks",
    "inputs/decks/yamato.deck", "inputs/decks/luffy.deck",
]))
with Client() as host:
    host.validate(setup)
    state = host.new("table", seed=817, first=0, setup=setup)
    view = host.observe("table", state["actor"])
    print(view["actions"])
```

## 接入

在 CardLab 下启动 `dotnet bin/Release/net8.0/CardLab.dll serve`。使用 UTF-8 标准输入输出，一行一个 JSON 请求，按调用顺序返回一行结果。成功返回 ok 和 result，失败返回 ok=false 及 error.code、error.message。调用方为可信裁判进程。不要把这个控制通道放到公网或交给玩家脚本。网页服务使用单独的本机接口，地址以启动窗口为准。

```json
{"op":"info"}
{"op":"new","game":"g","sample":"duel","seed":817,"first":0}
{"op":"observe","game":"g","seat":0}
{"op":"fork","game":"g","to":"other"}
{"op":"step","game":"g","seat":0,"revision":0,"key":"keep:-1:-1:-1:0","analysis":{"policy":"example-v1","sampleProbability":0.5}}
{"op":"replay","game":"g"}
{"op":"journal","game":"g","audience":"public"}
{"op":"undo","game":"g","count":1}
{"op":"drop","game":"other"}
{"op":"drop","game":"g"}
```

| 操作 | 约定 |
|---|---|
| new、validate | new 选 sample 或自定义 setup，省略两者时使用 demo。first 单独指定先手座位。validate 只校验 setup |
| observe | seat 0/1 取得该方观察，-1 为旁观者。me、other 给出各区、人物、生命数量、咚与横置。cards 仅含该帧可见定义，events 是刚完成的一步产生的可见事件。观察方未获决策权时 actions 为空 |
| status、step | actor 为决策方，turnOwner 为回合方。胜者 winner 默认为 -1，结束时 actor=-1。revision 从 0 开始，表示已走步数。step 只接受当前决策者、当前序号和合法 key。不要手工拼装 key 或复用另一个分支的动作 |
| fork、undo | 分支共用不可变的前缀，改变其中一条不会改变另一条。退回 n 步后重新观察。两条分支序号相同不代表同一局面。撤销、换局或换分支时丢弃未完成的策略请求 |
| batch | requests 最多 512 项，结果也是逐项成功或失败的数组。顺序执行、无跨项事务。每个服务最多 128 个活跃句柄。CPU 并行应使用独立进程，完成及时 drop |
| estimate | 在指定 seat 和 revision 对全部或 keys 子集做配对续局。samples 是每项样本数，seed 必须独立于对局。双方构筑明示需显式传 assumeDecks=open，未知构筑需传独立的 hypothesis。只允许二者之一 |
| replay、load | replay 仅导出裁判复算输入。load 在新句柄重放完整档，并检查起点、每步合法性和校验值。恢复某一步用 load 后 undo 总步数减目标步数，再 fork |
| journal | audience 为 public、p0、p1、judge。完整视角会扩大文件体积。网页对局进行中只有公开和玩家自己两种导出选项 |

## 分步选择和隐藏信息

`observe.pending` 列出正在处理和等待结算的效果，含卡号、来源、座位、当前步骤 `step`（从 1 开始）、总步数 `total` 和说明。一次检索可能包含多个决策。提交后必须重新观察，同一效果能否继续由当时状态决定。调用方只提交本步合法的 `key` 和可选咚编号。

| 动作或字段 | 含义 |
|---|---|
| `select` | 选择场上目标时，`targets` 包含整组单位 uid，`target` 是首个或 -1。重置咚时按动作中的 `don` 选择 |
| `reveal`、`discard`、`discardCost`、`saveDiscard` | 手牌从 0 开始编号。单张弃牌通常使用 `hand`，展示、成组弃牌和替代离场的弃牌用 `targets` 表示手牌下标。攻击需要弃牌时先进入 `attackCost` |
| `pickDiscard`、`commitDiscard` | 可逐张私下选择任意数量的合格手牌，提交时一起弃置。提交前不改变手牌顺序，也不向对方显示已选下标 |
| `revealEnemy` | 从对方手牌背面选牌，`targets` 是从 1 开始的临时位置。选定所有目标后一起公开。对手的实际手牌下标和未选卡片身份均不可见 |
| `blindDiscard` | 盲选对方 1 张手牌弃置，`amount` 从 1 开始。位置与对方手牌实际顺序无关 |
| `chooseDiscard`、`loseLife` | 由承担效果的玩家决定弃手牌或弃生命。弃手牌时若数量不足则尽量执行 |
| `savePower`、`saveLife`、`protect` | 在离场前处理替代选项，未被替代的对象仍继续原效果。战斗击倒、效果击倒与直接弃置分别判定 |
| `orderFieldBottom` | 同时回到牌底的两张人物由持有者选择哪一张先抽到。对手和公开日志只看到两张牌离场 |
| `recycle`、`orderTrash` | 逐张选废弃区的牌。前者用 `target` 从 0 开始，后者用 `amount` 从 1 开始。回底时按将来抽取的先后顺序选择。提交前对手看不到选择，提交后公开离开废弃区的牌，不公开其牌库顺序 |
| `orderHand` | 用 `hand` 逐张私选整手牌的回底顺序。未选完时可取消，选完才一起回底并抽牌 |
| `saveTrash` | `source` 为提供保护的单位，`targets` 为被保护者，`amount` 是废弃区从 1 开始的位置。提交前不移动卡，提交后不公开牌底顺序 |
| `acceptDamage`、`avoidDamage` | 受伤者在判负和翻生命前选择是否用 `source` 替代整次伤害。双重攻击只询问一次 |
| `acceptRest`、`redirectRest` | 由将被横置的人物的持有者决定是否改为横置另一名己方人物。替代目标为 `target` |
| `returnActive`、`restAtMain`、`saveByDon` | 分别表示仅归还活动咚、主阶段开始时横置咚、横置咚替代离场。按当前动作的 `don.eligible` 选择编号 |
| `revealAttach` | 同时选定需展示的手牌和要附着的咚。手牌下标只供当前行动方使用 |
| `bottomCharacter`、`trashEvent` | 前者由受影响方选择回底的人物，后者选择废弃区事件的主要效果。事件留在废弃区 |
| `transferDon` | `target` 是接收方人物，`amount` 是张数。从返回的可选列表中指定已经附着在其他卡上的己方咚，转移时保留咚编号 |
| `giveRivalDon`、`freezeDon` | `amount` 是对手咚的编号。前者用 `target` 指定对手场上的人物。两种操作均不消耗己方咚 |
| `lostLife`、`blockersLocked` | 该玩家本回合有牌离开过生命区、该玩家本回合不能发动阻挡。均为公开状态 |
| `effectShield`、`rivalEffectShield` | 已赋予该人物的临时效果击倒保护。前者防双方效果，后者只防对方效果。战斗击倒另行判定 |
| `lifeToTop`、`orderLife` | 按 `amount` 指明从生命顶开始的第几张，首张为 1。按效果由有查看权的一方私下选择，重排不改变正反面。查看对方生命区不会向观众或另一方透露新顺序 |
| `bottomCost` | 将 `amount - 1` 指向的废弃区卡片放到牌库底支付费用 |
| `noBlock`、`noOwnLifeToHand`、`onPlaySuppressed` | 依次表示该人物不能发动阻挡、该方不能因自身效果取生命、该方的登场时效果无效 |
| `search`、`bottom` | 本人当前查看的牌为 `me.search`，从牌顶往下列出。`amount` 从 1 开始，检索时 0 为不取。排底时按将来抽取的先后逐张选择，最后一张自动处理。弃置余牌的效果没有排底步骤 |
| `playSeen` | 从当前查看的牌顶中登场。按从上到下的顺序，`amount` 为 1 起始的位置，0 表示跳过。满场时 `target` 指定替换的人物。剩余牌用 `bottom` 排底 |
| `deckTake`、`deckPlay` | 搜索整个牌库。本人看到按卡号排序的 `search`，相同卡号的合法动作只列一次。每次由当前动作列表选取，0 表示放弃。结算后洗牌，清空已知牌顶和牌底 |
| `fromTrash`、`recover` | `amount` 是当时 `me.trash` 的下标加 1，0 为跳过。前者从废弃区登场，后者加入手牌。跳过某个可选目标仍可能继续下一步 |
| `deploy`、`playLife`、`trigger` | 从手牌登场用 `hand`。效果让生命顶牌登场时用 `playLife`。生命卡自身触发登场直接选择 `trigger`。满场时登场动作的 `target` 指明被替换人物，舞台使用独立区域 |
| `showLife`、`lifeTopCost`、`takeLife` | 按效果展示或翻开生命、将人物正面放到生命顶，或取生命。`takeLife.target` 为 1 时取最上方，为 0 时取最下方 |
| `cards[id].cost`、`board[].cost`、`handCosts` | 分别为卡面费用、场上实时费用、己方手牌当前费用。`handCounters` 按相同手牌顺序给出当前反击值 |

`hand`、`handCosts`、`handCounters`、`search`、`knownTop` 和自己排好的 `knownBottom` 属于私有信息。`inspectedLife` 是查看生命牌的步骤中只对查看者和裁判开放的信息，包含被查看的座位和牌号。对方指定同时弃多张手牌时，由弃牌方逐一选择，已选下标不再出现在候选动作中。最后一张选定前不公开任何牌，选齐后一次移动本组。`publicTop` 单独记录双方都能看到的当前牌顶。进入手牌后仍为公开信息，移去后不会公开下一张。`shownHand` 是仍在手中的已公开卡，不提供其在手牌中的下标。`knownLife` 列出双方已知的生命卡，`position` 从最上方 1 开始，`faceUp` 表示是否正面朝上，`isPublic` 表示是否为公开信息。等待决定触发时，`viewed` 仅对持有方可见，已公开的生命另有 `viewedPublic=true`。未出现的可选字段不可用其他座位的数据补齐。

## 编号咚

新局采用 `lab-rules-4`。双方和旁观者均可看到 `me.don`、`other.don`，每席通常 10 张，OP15-058 为 6 张，请按实际列表读取。编号 `uid` 局内固定，座位 0 用 1–10，座位 1 用 11–20，与场上单位编号分开。每张记录 `seat`、`zone`（deck、active、rested、attached）、`target`（所贴单位的 uid，其余为 -1）和 `position`（同区同目标内从 0 排序）。`frozen=true` 表示跳过下次刷新重置。`freezeDon` 的 `amount` 是被选中的对方咚编号。`status` 不提供编号。

需选咚时，动作附带 `don`。例如 `{"zone":"active","count":2,"eligible":[1,2,3],"destination":"rested"}` 表示从 3 张可用咚中横置 2 张。付款、贴咚和重置分别移至 rested、attached、active。将附着咚放回费用区的 `detachDon` 使用 `zone=attached` 和 `destination=rested`。放回咚卡组的 `returnDon` 使用 `zone=field` 和 `destination=deck`，候选可含活动、横置和附着在不同目标上的咚。归还后按编号保留移动记录。提交 `step` 时保留原 `key`，可另传 `"donIds":[1,3]`。编号须互异、均在 eligible 中且恰好 count 张。省略时按候选顺序取前 count 张。无 don 的动作省略 donIds。估值按 key 比较，使用默认选咚。

`returnDon` 的请求使用 `zone="field"`，表示可从自己所有在场的咚中选择，含已附着的咚，目的地为 `deck`。单张咚的实际 `zone` 仍按所在区域记录。`restDon` 在 `amount` 中给出对方可用咚的编号，0 表示跳过，不再额外提交 `donIds`。

## 记录的时序

文件格式仍为 v1，重放按 `rules` 区分。支持 `lab-rules-1` 的基础效果和 `lab-rules-2` 的组合效果，两版均只有咚计数，读取时保留原规则，不补编号。v3 与 v4 的选咚步骤即使由裁判代选，`replay.steps[i].donIds` 也必须保存实际编号。可见决策同步记录 `decision.donIds`。所有咚移动（含自动刷新）通过公开 `donMove` 事件记录 `donIds`、`from`、`to` 和关联单位。

v4 在每步校验中加入本回合附咚次数、与人物战斗的经历、人物被击倒和使用事件的最高费用，并记录可以嵌套的伤害处理。重放 v1 至 v3 时按原版结构校验，仍然检查每一步，校验不符时报告具体步骤。

**cardlab.replay.v1** 保存规则版本、对局来源、当时完整卡片和构筑定义、洗牌种子、先手、起点校验和每步 seat、revision、key、check、analysis。按原规则重放可重建牌库、生命、随机流、待处理效果、合法动作和实际事件。序列化检查值用于发现重放偏差，不能证明文件来自谁，也不覆盖分析附注。规则语义或检查值编码变更需保留旧版读取路径或提升 rules 版本。词条与字段改变要更新回归测试。

**cardlab.journal.v1** 的第 0 帧是开局。第 i 帧的 view 表示走完 i 步时的状态，其 decision 来自第 i-1 帧。复盘界面在第 i 帧展示的是第 i+1 帧记录的实际选择。状态含 turn、turnOwner、actor、phase。事件包含类型、座位、来源、目标、卡号、数值、回合、可见范围和中文描述，数值含义按事件类型解读。动作按局面提供 key、kind、source、hand、target、amount、cost 和 label。场上 uid 在局内唯一，手牌下标仅对当前观察有效。裁判内部 draw、life 数组末尾为顶。动作的贴咚数是 amount，cost 只指支付的费用。

| 日志 | 可见范围 |
|---|---|
| public | 公开动作与区域、手牌和生命数量、规则公开过的卡，不含未公开牌、合法选项、私有下标和分析附注 |
| p0 / p1 | 额外含对应座位的手牌、可见生命、抽牌与当时可选动作，不包含对方观察 |
| judge | 完整真值、每个座位以及公开投影、双方合法动作历史、重建输入与分析附注 |

公开档和座位档可独立播放但不能验证隐藏信息，不能用于恢复全知局面。裁判档的可见性切换仅改变本地显示。若想分享请专门导出公开档。不要把模拟器初始种子、牌库顺序、对手真实套牌或训练标签用作策略特征。

**cardlab.transition.v1** 为经复算的单步训练记录。obs、nextObs 始终是同一决策者的前后观察，nextActor 可能与 seat 相同。只有 obs 可进入当前决策网络。selected 是 legal 中实际操作的位置，donIds 单列选中的咚。episode 区分相同动作选择不同咚的轨迹，group 将同规则、同种子、同先后手与同构筑的分支放入相同 split。outcome 仅表示本步行动方最终的输赢。镜像换边与同一来源的真人比赛仍应由评测程序按比赛分组。整份样本含双方分时私有信息，只允许在可信训练端保存。

## 估值边界

估值器从已知构筑或独立假设中扣除公开区、观察方手牌、对方已展示的手牌和已知生命，保留本人当前查看的牌顶、已排好的牌底及已知生命的位置。查看整个牌库时，估值器保留已知的牌库组成，只对未知顺序重新抽样，以免将可检索的卡随机放进生命区。其他情况下，未知手牌、牌库和生命重新抽样，每个候选共享同一批假设和续局种子。当前没有按历史出牌习惯推断隐藏牌。续局采用均匀随机行动，输出样本胜率及 Wilson 95% 区间，不能当作实战牌力、真人对手模型或策略概率。扩展检索或公开方式时，要同步维护抽样约束。

策略回调接收本方观察，可返回 `key`、`(key, analysis)` 或 `(key, analysis, don_ids)`。训练导出开关 --keep-policy 只保留经过类型检查的 policy 和 sampleProbability，默认完全去除注释。记录真实玩家操作时没有采样概率，不补造。

```powershell
python -B -X utf8 python/estimate.py 蓝色示例复盘.json --step 60 --open-decks --samples 32 --seed 5812 --out logs/private/probe.json
python -B -X utf8 python/training.py 蓝色示例复盘.json --out logs/private/steps.jsonl --keep-policy
python -B -X utf8 python/example.py --sample duel --games 4 --workers 2
```

已有内容的训练样本文件不会被覆盖。批处理器应将失败、未终局、达到内核 5000 步上限仍未结束的局隔离，不计为平局或训练胜负。
