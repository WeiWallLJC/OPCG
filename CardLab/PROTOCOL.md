# 接口、日志和版本约定

## 卡表与开局配置

以下命令在 `CardLab` 目录执行。命令行的 `sample` 和 `decks` 在标准输出返回完整 `setup` JSON，不会直接开始对局。

```powershell
dotnet bin/Release/net8.0/CardLab.dll coverage 卡效进度.tsv
dotnet bin/Release/net8.0/CardLab.dll sample yamato
dotnet bin/Release/net8.0/CardLab.dll decks inputs/market/meta-op17-039.deck inputs/market/meta-op09-042.deck
```

- 卡面要求二选一时，动作 `mode` 先选择效果分支，`amount` 从 1 开始。分支确定后再计算目标。随机弃牌由裁判使用局内随机状态抽取，不给任一座位选择手牌位置。弃置结果进入公开日志。
- `audit-pool` 运行跨系列混合测试。只用于检测结算冲突和重放完整性，领袖颜色为测试临时扩展。不会输出训练样本。
- `coverage [FILE.tsv]` 返回本地全卡表汇总和inputs/market 中各套构筑的检查结果。指定文件名时还会写入或覆盖逐卡表。`plain` 计入 `ready`。每副构筑的 `total`、`implemented` 按不同卡号计，`missing` 列出未通过核对的编号。即使没有缺卡，仍需查看 `reason` 中的张数等问题。旧命令 `scan` 仅检查本地原始字段的可解析情况。
- `sample NAME` 仅用于规则测试和历史兼容。网页和训练的 [可选构筑](README.md#可选构筑) 从 `inputs/market` 和 `user-decks` 读取。可使用 `python -B -X utf8 python/example.py --list-decks` 列出可用 ID。
- `decks LEFT RIGHT [--experimental]` 按座位顺序读取两份 UTF-8 套牌文件。首个非空行写领袖，例如 `1xOP16-079`。其后每行按 `4xOP16-091` 格式写主牌，合计 50 张。标志仅额外放行自动转换待核对的候选。未实现卡、未知编号、缺少定义或构筑违规仍会拒绝。自定义 `setup` 只验证规则结构，训练端还应记录构筑及卡表来源、是否试用候选，并分开保存实验数据。

在 `CardLab` 目录用 Python 组合两副热门构筑并开局，可以直接读取命令输出。

```python
import json
import subprocess
from python.cardlab import Client

setup = json.loads(subprocess.check_output([
    "dotnet", "bin/Release/net8.0/CardLab.dll", "decks",
    "inputs/market/meta-op17-039.deck", "inputs/market/meta-op09-042.deck",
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

### 玩家能看到的初始构筑

玩家观察中的 `me.startingDeck` 是开局主牌的卡号与张数字典，按卡号排序，常规对局合计 50 张。领袖单列，咚卡另计。游戏进行中的抽牌、检索、弃牌和洗牌不会改变这份字典。它不记录实际牌序，也不表示牌库剩余张数。完整玩家视角的 `cards` 包含这些卡的定义，精简模式仍传张数，可以按卡号查询规则。

对侧 `other` 及公共视角均不传该字段。单方日志包含该玩家的起始构筑，分享前请确认可见范围。训练端按当前行动方取用信息，切换行动方也必须切换构筑。推演使用假设构筑时，分支玩家按假设的开局清单观察。历史缺少此字段的单方日志仍可查看。裁判档按原有协议保留完整开局配置。

### 卡表和构筑检查

以下请求不需要 `game`，也不创建对局。`deck`、`left` 和 `right` 都只传 `leader` 及 `cards`。领袖单列，主牌逐张写卡号，同卡有几张就重复几次。卡片定义由服务端从常规卡池读取。

| 操作 | 约定 |
|---|---|
| `cardCatalog` | 无需其他参数。返回按卡号索引的 `cards` 和排除卡号数组 `excluded`。卡表含卡名、种类、颜色、特征、数值、构筑限制和效果说明 `description`。完整结算定义由 `deckSetup` 提供 |
| `cardRules` | 传 `ids`，每批 1 到 128 个公开卡号。按输入顺序返回完整结算定义数组 `cards`。非法或排除卡号使整批失败。只查常规卡库，不提供任何对局的构筑与牌序 |
| `deckCheck` | 传单副 `deck`。返回 `valid` 和中文问题数组 `issues`。可检查未完成的草稿，检查领袖、主牌张数、同卡上限、颜色和领袖构筑限制等。请求成功仍须检查 `valid` |
| `deckSetup` | `left` 为座位 0，`right` 为座位 1。校验两副牌后直接返回含 `cards`、`decks`、`format` 的完整 `setup`，可传给 `new`。构筑非法、卡号被排除或不受支持时请求失败 |

下面的草稿只有两张主牌，返回 `ok=true`、`result.valid=false` 和张数提示。

```json
{"op":"deckCheck","deck":{"leader":"OP16-001","cards":["OP13-016","OP13-016"]}}
```

### 玩家在操作前能读取的效果

行动玩家和裁判的视图可带 `ruleFacts`，按 `actions[].key` 查找。旁观者和未行动的座位看不到这些信息。只为带相应能力的 `play`、`replace`、`activate`、`deploy`、`deployPermanent`、`counterEvent` 和 `trigger` 生成。模拟器在可见信息的副本中计入已明确的支付、替换和入场，再调用结算所用的条件与筛选函数。不会推进对局、抽取未知牌或选择后续分支。

| 字段 | 含义和限制 |
|---|---|
| `gate` | 能力入口与可判定的首步条件。后续费用和条件仍需逐步检查 |
| `matchingBoard`、`requiredBoard`、`missingBoard`、`selfBottom` | 登场后符合条件的人物数、要求数、缺口和自身回底条件。场满时先扣除被替换的人物 |
| `payDon`、`returnDon`、`draw`、`discard` | 当前路径涉及的费用或数量，后续可选步骤未必会执行 |
| `deployable`、`eligibleHand` | 在现有手牌中能通过筛选的候选数和动作前从 0 开始的手牌下标。未预言新抽到的卡，也未替玩家决定弃牌 |
| `lockHandDeploy`、`deployLocked` | 前者指效果将限制后续登场，后者指到达该窗口时限制已经生效 |
| `targets`、`eligibleTargets` | 首组可判断的场面对象数和当前可见的 UID。计数可能包含尚无 UID 的新登场单位。被选中后还可能有免疫或替代 |
| `removeLife`、`lethal` | 已覆盖的非伤害移除生命效果及其能否直接取胜。例如把最后一张生命移走后对方仍存活 |
| `optional`、`uncertain` | 路径中有可选操作，或存在未知信息和暂未覆盖的步骤。两者可以分别成立 |

字段缺失代表没有给出判断，与数值 0 和布尔值 false 分开编码。效果数量受选项、累计费用、前次选中的对象、未知抽牌或对方响应影响时，只使用可以确定的部分。合法性仍以 `actions` 和实际结算为准。

### 训练决策与采样分支

**只在可信训练端调用。** `decision` 和 `act` 自动返回当前行动方的私有观察。行动权切换后，返回的可能是对手的手牌和选项。固定玩家视角请用 `observe`。导出同一玩家的 `nextObs` 时应按原座位重新观察。

| 操作或选项 | 约定 |
|---|---|
| `decision` | 只传 `game` 即可。局中返回与 `observe` 指定当前 `actor` 相同的观察，含 `actions` 和 `cards`。不推进对局 |
| `act` | 与 `step` 相同，传 `game`、`seat`、`revision`、`key`，可选 `donIds`、`analysis`。成功后推进一步，直接返回新局面的 `decision`。下一步仍可能由同一座位行动 |
| `compact` | 仅为 `decision` 和 `act` 的布尔选项，默认 `false`。设为 `true` 时只省略 `cards`，其他字段和合法动作保持不变。可按当前视角发现的卡号在缓存中查表，不能据此补入未公开的对方构筑或暗牌 |
| `sampledFork` | 传 `game`、新句柄 `to`、当前 `seat`、`revision` 和独立的采样 `seed`。按下述构筑条件生成独立分支，返回分支的 `status`，沿用原局序号。抽样范围见[估值边界](#估值边界) |
| `playout` | 传采样分支的 `game` 和行动选择用的 `seed`。从分支副本按合法 `key` 均匀随机走到终局，默认选咚。只返回胜者座位 `winner` 和本次追加步数 `steps`，不推进分支。已终局时步数为 0，达到全局步数上限仍未结束时报 `limit`。真实对局和它的普通 `fork` 调用时报 `sampledOnly` |

终局时 `decision` 和 `act` 都只返回 `actor=-1`、`revision`、`winner`、`turn`、`phase` 和 `reason`。`playout` 的一次随机胜负不能代表实战胜率。

`sampledFork` 与 `estimate` 共用抽样规则。双方构筑已公开时传 `"assumeDecks":"open"`。对手构筑未知时可传 `hypothesis`，其值为按座位排列的完整 `setup`，可用己方构筑和独立推测的对方构筑经 `deckSetup` 生成。假设须保留己方构筑、双方领袖和可见卡片的定义及数量约束。

仅 `sampledFork` 还支持 `rivalDeck`，值为行动者根据可见信息推测的对方 50 张主牌卡号数组，重复卡按实际张数重复。三种构筑来源必须且只能选一项。引擎按行动方的原构筑、双方领袖和标准卡库检验该假设，保留可见牌的位置，重新分配其余未知牌。假设与已知牌冲突、存在不支持的私密选牌或缺少标准卡定义时返回 `knowledge`。实战推演应放弃本次比较，禁止切换为真实构筑或完整状态分支。

普通 `fork` 复制当前全部信息，包括暗牌。搜索真实对局时先用 `sampledFork`，随后可在采样分支内 `step`、`act`、`fork` 和 `undo`。采样分支及其后续分支均不能撤销到采样点之前（`range`），也不能导出 `replay` 或任一视角的 `journal`（`sampled`）。所有请求均可放入 `batch`，用完及时 `drop`。

下面仅在采样分支选择保留起手，再随机走完一局。示例中的 `key` 来自首帧的 `actions`。最后读取原局，`revision` 仍为 0。

```json
{"op":"new","game":"live","sample":"ace","first":0,"seed":817}
{"op":"decision","game":"live","compact":true}
{"op":"sampledFork","game":"live","to":"probe","seat":0,"revision":0,"seed":5931,"assumeDecks":"open"}
{"op":"act","game":"probe","seat":0,"revision":0,"key":"keep:-1:-1:-1:0","compact":true}
{"op":"playout","game":"probe","seed":123}
{"op":"drop","game":"probe"}
{"op":"status","game":"live"}
{"op":"drop","game":"live"}
```

### 专项训练局面和复盘

以下接口仅供本地训练主机使用，不向浏览器直接开放。先用 `new` 创建合法对阵，`game` 只提供牌表、卡片定义和规则版本。采集不修改它，也不从它的实际暗牌、当前序号或过往操作继续。不能指定采样分支作为来源。

```json
{"op":"new","game":"pool","sample":"st01","first":0,"seed":875}
{"op":"drillWindows","game":"pool","seed":1001,"first":1,"count":3,"salt":997,"samples":3}
```

`drillWindows` 按 `seed+i` 发牌，第 0 局由 `first` 先手，之后轮换。一次采集 `count` 局（1 到 32），每局按合法动作键均匀随机操作至终局，咚按默认编号支付。采样、推演与实际出牌分别使用独立随机流。改变评分用的 `salt` 和 `samples` 不会改变实际发生的对局。达到对局步数上限仍未结束会报错。训练与评测应按对局分开种子范围，同局各决策不能跨组。

返回 `games` 和 `rows`。每局仅保留实际出现且至少两个合法操作的局面。按当前可见打点、生命和窗口分层随机抽取，允许缺题。

| `task` | 筛选条件 | 每局上限 |
| --- | --- | --- |
| `lethal` | 主要阶段，对方领袖剩余 0 或 1 张生命，存在攻击领袖的合法选项。兼顾当前打点足够和仍需准备的场面，不保证能斩杀 | 4 |
| `defense` | 防守方领袖受攻击，当前处在阻挡或反击窗口。优先抽取 0 或 1 张生命的局面，不够再从其他生命值中补充。包含已经守住和单张反击不足等局面 | 6 |

单行的 `view` 是当前行动者的 `decision(compact=true)`，`history` 最多含此前 16 条已交付且该行动者可见的事件。当前步的事件已在 `view.events` 里。策略仅接收这两部分及可见卡号的静态定义。定位字段 `seed`、`first`、`revision`，专项名称，推演用的 `scoreSeed` 和整个 `score` 均不送入网络。

每个局面在公开构筑假设下独立采样 `samples`（1 到 16）组未知牌。各候选在同一批假设局面中分别推演，`score` 数组按 `view.actions` 原始顺序对齐。斩杀检查能否在本回合获胜，防守检查能否避免这一击的伤害，防守同档结果还比较资源消耗。搜索深度和每个候选的节点预算分别见 `depth` 与 `budget`。`wins` 是已证成功的世界数，`unknown` 是未判定的世界数，`success` 是 `wins/samples`。`values` 和 `upper` 为各世界评分上下界的平均值。预算内未能确认成功不能视为操作已被证明错误。上述字段是有界推演的训练信号，不能当作真实玩家胜率。

对抗搜索把同一个采样世界固定到分支结束。每个根动作最多继续推演 24 步，含根动作。每个世界每个根动作的推进预算为斩杀 48 次、防守 80 次。两个任务都按动作键执行，咚按引擎默认顺序支付。不同世界中取胜的后续走法可能不同，因此已证成功只对指定的假设世界成立。

防守以领袖是否避免本次伤害为目标，计入阻挡和伤害代替。资源只用于比较同档结果。每个成功世界计 `samples+1` 分，每个世界另计 `1/(1+消耗)` 分，合计除以 `samples*(samples+2)`。单步消耗按支付的反击牌数与手牌净减少量中较大者，加上动作费用的五分之一和反击动作所标数值的四千分之一，逐步累加。多一个成功世界的收益始终超过全部资源差异。这个目标没有评估后续回合是否更适合接血。

另有一项独立的斩杀对照。每个世界在所有首步上使用相同的两组续局随机数，首步之后双方都均匀随机选合法动作，直到分出胜负或本回合结束。额外回合也算新回合。此随机流不会影响暗牌采样和对抗搜索的顺序。

| `score` 字段 | 含义 |
| --- | --- |
| `rolloutTrials` | 每个根动作的总尝试数，斩杀为 `2*samples`，防守为 0 |
| `rolloutWins[i]` | 动作 i 的续局中，本回合取胜的次数 |
| `rolloutCuts[i]` | 达到 `rolloutLimit` 仍未完成的次数。上限为 128 步（含根动作）与本局剩余预算中的较小者 |

续局完成数为 `rolloutTrials-rolloutCuts[i]`。只能用完成数作为比率的分母，若为 0 则无结果。截断不能计为败局。此对照描述随机应对下的表现，不能据此断言对手无法防住。

复现某一行时，使用原对阵和该行的 `seed`、`first`、`revision`。下面以开局时的第 0 步为例。

```json
{"op":"drillReplay","game":"pool","seed":1001,"first":1,"revision":0}
{"op":"drillReplay","game":"pool","seed":1001,"first":1,"revision":0,"to":"exercise"}
{"op":"drop","game":"exercise"}
{"op":"drop","game":"pool"}
```

省略 `to` 会直接返回截至该步的裁判复算记录，含私密信息，可导入复盘。指定 `to` 时创建此位置的独立句柄，返回 `view` 和按座位排列的 `histories`，后者含两人的私有历史。每个行动者只能读取自己的那一项。指定的序号超过实际终局时报 `range`。

## 回合规划训练

`turnWindows` 沿用 `drillWindows` 的发牌、先手、抽取轨迹、可见历史和复盘方式。两个接口的 `score` 参数都默认为 `true`。设成 `false` 时跳过评分，返回完全相同的原始局面，省去 `score` 和 `scoreSeed`。盲测可用此选项，每次仍需传入 `salt` 和 `samples`。

```json
{"op":"new","game":"turns","sample":"st01","first":0,"seed":875}
{"op":"turnWindows","game":"turns","seed":4001,"first":0,"count":4,"salt":113,"samples":4}
{"op":"turnWindows","game":"turns","seed":5001,"first":0,"count":4,"salt":117,"samples":1,"score":false}
{"op":"drop","game":"turns"}
```

每项每局最多抽 3 个至少有两种选项的决策，按被攻击方生命为 1、2、3 张及以上分别抽取。缺少某档时从其他档补充，优先保留多个攻击者与较低生命的局面。按公开信息挑选，后续效果或攻击费用仍可能改变可攻击次数。

| `task` | 抽取条件 |
| --- | --- |
| `offense` | 主要阶段，对方有生命，至少有一个合法攻击领袖的选项，同时至少有两个可攻击领袖的单位或还有可用咚 |
| `guard` | 阻挡或反击阶段，己方领袖有生命，正在受攻击，攻击力不低于当前防御力，且对方另有未横置、无禁止横置或攻击标记、本回合登场时带速攻关键词的潜在攻击者 |

评分时假定构筑公开，按行动者视角重新抽取 `samples` 组暗牌。同组内各首步使用相同的暗牌和续局随机数。首步之后双方均匀随机选择合法动作，咚采用默认编号，打到终局或达到步数上限。每条分支最多 256 步，含首步，且不能超过本局剩余步数。无接血、反击、消耗或结束回合的额外奖惩。

`score.trials` 为每项选择的尝试次数。数组 `score.wins` 和 `score.cuts` 按 `view.actions` 对齐，分别记录首步决策方最终获胜的次数和未能完成的次数。截断分支无法判断胜负。随机续局估计可能有较大波动，不能代替换边实战结果。选项的分数和原始对局定位信息不属于策略输入。

## 基础决策训练

`basicsWindows` 使用与 `turnWindows` 相同的采样参数、暗牌重采样及 `drillReplay` 定位方式。可设 `score:false` 只收集未评分局面。每题至少有两个合法动作，不限制生命数量。分层后打乱抽取，同场同类可缺题。

```json
{"op":"new","game":"practice","sample":"ace","first":0,"seed":100}
{"op":"basicsWindows","game":"practice","seed":405,"first":0,"count":2,"salt":4,"samples":1}
{"op":"drop","game":"practice"}
```

| `task` | 抽取条件 | 每局上限 |
| --- | --- | --- |
| `main` | 主要阶段，优先分别抽到无法攻击、能攻击但无活动咚、能攻击且有活动咚的局面 | 3 |
| `counter` | 领袖受攻击且可交普通反击，按已守住、普通反击总量仍不足、普通反击总量足够分层。可能另有事件或效果 | 3 |
| `search` | 牌顶检索中可选择不拿或拿牌入手的普通检索 | 2 |
| `ready` | 可选择不同重置咚张数 | 2 |
| `target` | 横置或冻结时有至少两个不同单位可选 | 2 |

`counter` 始终省略 `score` 和 `scoreSeed`。其余任务开启评分时按各首步的终局胜负给出 `score.trials`、`score.wins` 和 `score.cuts`，只供训练或事后分析。

### 可见操作信息

当前行动者和裁判的观察可含 `choiceFacts`，以合法动作的 `key` 为索引。不向另一座位或公开观察传输，不写入回放校验。同一动作可同时带有多项事实，例如拿走最后一张牌时同时返回入手张数和胜负。字段缺失表示没有提供判定，不能据此断言这步安全。

| 字段 | 含义 |
| --- | --- |
| `emptyTargets:true` | 付费发动单步场上效果后，该效果的所有可选目标集合都为空。仅覆盖单一横置、冻结、横置并冻结、击倒，且没有模式选择或额外待结算反应 |
| `handGain` | 普通牌顶检索当前选择直接加入手牌的张数，跳过为 0。不适用于改放生命、弃置、没拿牌后抽牌等分支 |
| `donGain` | 当前重置咚选择的张数 |
| `operation` | 当前目标选择为 `rest`（横置）或 `freeze`（下次刷新不重置） |
| `terminalOutcome`、`terminalReason` | 提交本步后立即终局。结果相对当前行动者，赢为 1，输为 -1。包含零生命受伤（`damage`）、特殊阻挡（`blockWin`）、牌库耗尽（`deckOut`）及耗尽获胜（`deckOutWin`）。伤害尚可替代、牌库耗尽延后判负、回合交接还有未结算的效果时，均按裁判实际停下的位置处理。 |
| `forcedOutcome`、`forcedReason` | 后续步骤已有确定结果，符号同上。用于放过阻挡或反击后所有可验证分支都会受致命伤害，以及打出卡牌后只剩强制抽牌或弃牌顶导致终局等情形。此时仍需正常提交后续动作。 |
| `guardNow` | 零生命领袖即将被命中、没有伤害替代且反击费用已付时，给这个目标加本次战斗力量是否会使防御力严格超过攻击力。只看当前力量，后续单独抽牌的内容不参与计算。 |

玩家和裁判仍可操作或复现所有合法选择。AI 在抽样、比较或选择前优先保留确定获胜的操作，否则在有其他走法时排除确定判负的操作。所有动作都输时保留原集合。防守证明只沿本方已知的支付、选目标、反击和结算继续，遇到暗抽、对手选择、无法证明的咚组合或计算预算耗尽就停止证明。每个起手选择最多检查 128 个后继动作，实际对局没有这个步数限制。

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
