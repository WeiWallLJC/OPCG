# 人物卡与基础数值核对

## 核对范围

- `features.tsv` 共 3045 个卡号。其中旧格式、人物、缺少 `@action` 的 304 个卡号全部有独立的无效果依据，已收入 [plain.tsv](plain.tsv)。其中 8 张有特征偏差，OP18-102 还需修正费用。
- [review.tsv](review.tsv) 按卡号记录 3043 张卡的基础事实，含 155 张领袖、2389 张人物、445 张事件及 54 张舞台。仅用于识别卡片和校验数值。有卡号和数值不代表其效果已实现。P-998、P-999 单独说明如下。
- [trait-fixes.tsv](trait-fixes.tsv) 共 31 行，保留本地惯用的特征标识。新列表完整替换对应卡号的旧特征。三份 TSV 均为 UTF-8、LF、无标题。

## 核对方法

1. 用卡号关联本地卡表和发行方的公开系列页。按同一条卡片记录提取英文名、卡种、费用或生命、力量、反击、颜色、属性及是否有规则文字。优先使用原卡号，宣传卡和再版按同卡号比对。没有下载外部卡图，也没有保存卡面效果正文。
2. 白板候选须另查卡种为人物、官方效果栏为 `-` 且没有触发栏。核对卡号、费用、力量、反击及颜色。检索时缺少动作只用来缩小范围，空字段和解析失败均不算无效果。303 张由官方卡表确认。P-161 由下方独立资料交叉确认。卡号、英文名和来源码以制表符写入 `plain.tsv`。
3. 复核数值时，以卡面及原文区分生命和费用。缺少反击、零力量和不适用的数值记 0。核对多色不计排列顺序。对照日文官网复查了 3036 个卡号的卡种、数值、颜色、属性及有无效果。英文资料冲突时结合用户已有 SIM 卡图和日文资料确认。英文名按官方拼写，日文限定卡对照本地英文卡图或同名英文卡。
4. 另比较特征。忽略顺序、标点、大小写及可确认的翻译差异，例如 `NineRedScabbards` 对应 Akazaya Nine、`SevenWarlords` 对应 The Seven Warlords of the Sea。只写入有具体差异依据的修正。其他特征、卡名别称和特殊规则仍可能需要逐卡核对。

## 数据列

`review.tsv` 每行依次为 `id`、`name`、`kind`、`cost`、`power`、`counter`、`life`、`colors`、`attribute`、`plain`、`mismatch`、`source`。多个颜色、属性或差异名用英文逗号分隔，空列须保留。属性 `?` 代表印刷的问号，舞台与事件该列为空。领袖的费用记 0，其他卡的生命记 0。只有确认无效果的卡取 `plain=1`。差异列只比较原表能提供的字段，原表缺失的姓名、属性和生命不逐行记差异。

`trait-fixes.tsv` 两列为卡号和完整特征列表，多个特征用英文逗号分隔。原表没有对应标识时采用 `CP6`、`CP8`、`PeachbeardPirates`、`BlackbeardPiratesSubordinates`。按“特征包含”判定时须把本团与旗下团分别处理。

## 差异与排除项

- 原表 34 行有差异。EB04-060 费用从 0 修正为 2，OP18-102 费用从 0 修正为 4。OP04-020、ST12-001 领袖原费用分别填了 4、2，均改为费用 0、生命 4。31 行有特征差异，其中 OP18-102 同时有费用差异。原始 `features.tsv` 保持不变。
- P-095 按 4 费、4000 力量、2000 反击确认。P-159 按 4 费确认。两张均采用[日文宣传卡表](https://www.onepiece-cardgame.com/cardlist/?series=550901)和本地同号卡图一致的数据，保留本地数值。亚洲英文页面分别列成 7000 力量与 1000 反击、1 费。P-038 保留 Dressrosa，ST11-002 仅保留 FILM，均与日文卡表及本机图一致。
- OP06-004、OP06-032、OP06-105 的英文页属性与[日文 OP06](https://www.onepiece-cardgame.com/cardlist/?series=550106)、本机图不一致，采用射击 `Ranged`。ST11-002 对照[日文 ST11](https://www.onepiece-cardgame.com/cardlist/?series=550011)。OP13-079 的 `NONE` 与印刷问号对应，ST11-005 的 `Song` 与音楽对应，均未作为特征错误。
- P-998 的 SIM 图是彩蛋咚，原表按无色事件导出。P-999 是限定活动领袖，涉及全卡名、全特征与全属性的特殊处理。两张均排除在通用数值表之外。核对时参考了本机 SIM 安装目录下的 `OPTCGSim_Data/StreamingAssets/Cards/<系列>/<卡号>`。卡图保留在外部，构建、运行与测试都不依赖该路径。

## 卡效差异和结算依据

- P-136 的本机英文图与[英文资料](https://oplaytcg.com/en/cards/P-136)写的是和之国。本版按 SIM 动作和[日文卡文](https://www.cardrush-op.jp/phone/product/15318)处理，横置自身后给草帽一伙的领袖或人物附着 1 张横置咚。[P-162](https://onepiece.gg/cards/P-162-mrprince/) 也按山治判定。
- OP10-081 的 SIM 动作写了 1 张，按本机图及[官方卡表](https://en.onepiece-cardgame.com/cardlist/?series=569110)处理 2 张。OP11-035 的 SIM 动作多出弃一手的步骤，按卡图仅横置 1 张咚。
- [OP11 问答](https://en.onepiece-cardgame.com/pdf/qa_op11.pdf?20250523=)用于核对生命触发与凯米、艾尼路的顺序。[OP17 问答](https://en.onepiece-cardgame.com/pdf/qa_op17.pdf?20261120=)用于核对索隆同时保护多名人物的回底费用。
- OP18-099 等 CP 触发的回底范围按[官方卡表](https://en.onepiece-cardgame.com/cardlist/?series=569118)允许选择任一方的人物。OP18-105 展示一般触发卡后保留在手中，展示 OP17-071 时按其登场效果移到场上。此交互有测试，[OP18 问答](https://en.onepiece-cardgame.com/pdf/qa_op18.pdf?20261120=)未单独列出这一组合。
- 本机缺图的 EB06 预览牌结合 SIM 动作和 [EB06-001](https://unboxtcg.com/pages/one-piece-eb06-001-monkey-d-luffy)、[EB06-007](https://optcg.app/cards/eb06-007-yasopp/)、[EB06-024](https://optcgwiki.com/index.php?title=Buggy_%28EB06-024%29) 交叉核对。预览资料将随正式卡文复核。

- 4 张 EB06 预览卡与 P-161、P-163 未在本次官方系列索引中取得完整对应项。先按下方资料登记，正式系列页可用后应再核实。P-160 由亚洲英文宣传卡页确认。

## 效果核对举例

- OP14-083 的本地图片与 SIM 导出的减攻数值冲突。按本地 SIM 导出的 3000 处理，另与[英文卡片记录](https://onepiece.card-explorer.com/cards/EN/OP14-083-v1)比对。图片显示的 2000 未采用。
- OP12-040 检查手牌被弃置的来源。按[官方 OP12 问答第 5 页](https://en.onepiece-cardgame.com/pdf/qa_op12.pdf?20260206=#page=5)纳入因符合条件的海军卡替代效果而弃置的手牌。
- 核对多步骤结算时，除本地数据和卡面外，另参照官方问答 [OP02](https://en.onepiece-cardgame.com/pdf/qa_op02.pdf)、[OP03](https://en.onepiece-cardgame.com/pdf/qa_op03.pdf?20230623=)、[OP04](https://en.onepiece-cardgame.com/pdf/qa_op04.pdf?20230915=#page=9)、[OP06](https://en.onepiece-cardgame.com/pdf/qa_op06.pdf?20240419=#page=10)、[OP07](https://en.onepiece-cardgame.com/pdf/qa_op07.pdf?20250228=) 与 [OP08](https://en.onepiece-cardgame.com/pdf/qa_op08.pdf?20240830=)。

- OP01 的本地导出采用旧格式，卡面上的条件可能只导出一部分。例如 OP01-099 的原表只含击倒保护和黑炭家特征。依据本地卡图，保护只适用于战斗击倒，并排除同名人物。OP01-098 的检索还需按名称限制为人造恶魔果实 SMILE。
- OP01-038、OP01-051 的盲选与攻击限制见[官方 OP01 问答第 4 至 7 页](https://en.onepiece-cardgame.com/pdf/qa_op01.pdf?20240405=#page=4)。OP01-062 在己方事件结算后检查能否抽牌，OP01-063 对手空手时仍可横置自身，见[蓝色卡问答](https://en.onepiece-cardgame.com/pdf/qa_op01.pdf?20240405=#page=9)。
- OP01-096 只有一个合适目标也可发动。OP01-105 盲选两张时一起选定后再同时公开。对方可以调整手牌顺序，模拟器为这次选择生成独立的背面顺序，不暴露原始手牌位置。见[官方 OP01 问答第 14 至 15 页](https://en.onepiece-cardgame.com/pdf/qa_op01.pdf?20240405=#page=14)。

- ST13-003 按[官方 ST13 问答](https://en.onepiece-cardgame.com/pdf/qa_st-13.pdf)实现正面生命牌转入牌底。不能发动该张的触发，也不能视为已支付将生命加入手牌的费用。生命重排保留每张卡原本的正反面。
- ST15-005 的速攻检查领袖特征，替代离场的能力单独判定。ST19-003 直接弃置人物，不产生被击倒事件。ST20-005 的对手在没有生命时仍能选择弃置生命，见[官方 ST15–20 问答](https://en.onepiece-cardgame.com/pdf/qa_st-15-20.pdf#page=3)。
- ST33-003 同时送回两张人物时，持有者决定排底顺序。对手看到两张牌离场，无法确认顺序。见[综合规则 3-1-7、3-1-8](https://en.onepiece-cardgame.com/pdf/rule_comprehensive.pdf#page=7)。
- ST37、ST38 的分歧参照[官方 ST37 问答](https://www.onepiece-cardgame.com/rules/qa.php?series=スタートデッキ+砂漠の王女と海賊たち【ST-37】&tab=cardqa&type=1)和[官方 ST38 问答](https://www.onepiece-cardgame.com/rules/qa.php?series=スタートデッキ+バロックワークス【ST-38】&tab=cardqa&type=1)。阿拉巴斯坦限定检查要求己方至少有一名人物。ST37-017 的触发选至多一个目标。
- 还需用实局复核的边界包括 ST25-003 对同时离场的数名同特征人物按一批保护，ST33-004 将发动效果时弃手视作本回合已因效果弃手，ST36-005 允许符合条件的原攻击目标被选中。当前按这些解释执行。

- 本机 OP02-001、OP02-074、OP18-005 的动作导出没有具体执行字段。根据 SIM 卡图补入回合结束取生命、指定名称获得阻挡和按同名人物数量增加力量。定义见 [LifeAndNames](../Engine/LifeAndNames.cs)。
- ST38-013 的原始动作数据缺少对方人物数量条件。按[英文 ST38](https://en.onepiece-cardgame.com/cardlist/?series=569038)核对，先检查对方至少两名原本费用不低于 4 的人物，再根据当前费用筛选可击倒的目标。ST37 系列另见[英文 ST37](https://en.onepiece-cardgame.com/cardlist/?series=569037)。
- OP02-071 参照[英文 OP02](https://en.onepiece-cardgame.com/cardlist/?series=569102)检查己方咚回到己方咚卡组。ST14-014 按本机图和[英文 ST14](https://en.onepiece-cardgame.com/cardlist/?series=569014)检查己方人物费用。
- EB03-053 的拿生命和 OP08-091 的击倒允许放弃，参照[英文 EB03](https://en.onepiece-cardgame.com/cardlist/?series=569203)与[英文 OP08](https://en.onepiece-cardgame.com/cardlist/?series=569108)。OP16-081 关于检查哪方人物的地区差异见[规则范围](../README.md#规则范围与待办)。
- EB06-017 尚属预览资料，另对照 [OPlayTCG 的卡片条目](https://oplaytcg.com/en/cards/EB06-017)。这些来源仅供复核规则，项目没有加入外站卡面图片。

## 来源索引

来源码的字母指明站点，数字为该站 `series` 参数。英文系列页用于英文名和基础信息。遇到异常时来源列指向最终采用的地区。多个产品包含同号复刻时可用原编号在相应系列页查找。

- 英文扩展包 [OP01](https://en.onepiece-cardgame.com/cardlist/?series=569101)、[OP02](https://en.onepiece-cardgame.com/cardlist/?series=569102)、[OP03](https://en.onepiece-cardgame.com/cardlist/?series=569103)、[OP04](https://en.onepiece-cardgame.com/cardlist/?series=569104)、[OP05](https://en.onepiece-cardgame.com/cardlist/?series=569105)、[OP06](https://en.onepiece-cardgame.com/cardlist/?series=569106)、[OP07](https://en.onepiece-cardgame.com/cardlist/?series=569107)、[OP08](https://en.onepiece-cardgame.com/cardlist/?series=569108)、[OP09](https://en.onepiece-cardgame.com/cardlist/?series=569109)。
- 英文扩展包 [OP10](https://en.onepiece-cardgame.com/cardlist/?series=569110)、[OP11](https://en.onepiece-cardgame.com/cardlist/?series=569111)、[OP12](https://en.onepiece-cardgame.com/cardlist/?series=569112)、[OP13](https://en.onepiece-cardgame.com/cardlist/?series=569113)、[OP14](https://en.onepiece-cardgame.com/cardlist/?series=569114)、[OP15](https://en.onepiece-cardgame.com/cardlist/?series=569115)、[OP16](https://en.onepiece-cardgame.com/cardlist/?series=569116)、[OP17](https://en.onepiece-cardgame.com/cardlist/?series=569117)、[OP18](https://en.onepiece-cardgame.com/cardlist/?series=569118)。英文 EB04 分收在 OP14、OP15，另见[日文 EB04](https://www.onepiece-cardgame.com/cardlist/?series=550204)。
- 其他英文补充包 [EB01](https://en.onepiece-cardgame.com/cardlist/?series=569201)、[EB02](https://en.onepiece-cardgame.com/cardlist/?series=569202)、[EB03](https://en.onepiece-cardgame.com/cardlist/?series=569203)、[EB05](https://en.onepiece-cardgame.com/cardlist/?series=569205)、[PRB01](https://en.onepiece-cardgame.com/cardlist/?series=569301)、[PRB02](https://en.onepiece-cardgame.com/cardlist/?series=569302)。
- 英文起始套牌 [ST01](https://en.onepiece-cardgame.com/cardlist/?series=569001)、[ST02](https://en.onepiece-cardgame.com/cardlist/?series=569002)、[ST03](https://en.onepiece-cardgame.com/cardlist/?series=569003)、[ST04](https://en.onepiece-cardgame.com/cardlist/?series=569004)、[ST05](https://en.onepiece-cardgame.com/cardlist/?series=569005)、[ST06](https://en.onepiece-cardgame.com/cardlist/?series=569006)、[ST07](https://en.onepiece-cardgame.com/cardlist/?series=569007)、[ST08](https://en.onepiece-cardgame.com/cardlist/?series=569008)、[ST09](https://en.onepiece-cardgame.com/cardlist/?series=569009)、[ST10](https://en.onepiece-cardgame.com/cardlist/?series=569010)。
- 英文起始套牌 [ST11](https://en.onepiece-cardgame.com/cardlist/?series=569011)、[ST12](https://en.onepiece-cardgame.com/cardlist/?series=569012)、[ST13](https://en.onepiece-cardgame.com/cardlist/?series=569013)、[ST14](https://en.onepiece-cardgame.com/cardlist/?series=569014)、[ST15](https://en.onepiece-cardgame.com/cardlist/?series=569015)、[ST16](https://en.onepiece-cardgame.com/cardlist/?series=569016)、[ST17](https://en.onepiece-cardgame.com/cardlist/?series=569017)、[ST18](https://en.onepiece-cardgame.com/cardlist/?series=569018)、[ST19](https://en.onepiece-cardgame.com/cardlist/?series=569019)、[ST20](https://en.onepiece-cardgame.com/cardlist/?series=569020)。
- 英文起始套牌 [ST21](https://en.onepiece-cardgame.com/cardlist/?series=569021)、[ST22](https://en.onepiece-cardgame.com/cardlist/?series=569022)、[ST23](https://en.onepiece-cardgame.com/cardlist/?series=569023)、[ST24](https://en.onepiece-cardgame.com/cardlist/?series=569024)、[ST25](https://en.onepiece-cardgame.com/cardlist/?series=569025)、[ST26](https://en.onepiece-cardgame.com/cardlist/?series=569026)、[ST27](https://en.onepiece-cardgame.com/cardlist/?series=569027)、[ST28](https://en.onepiece-cardgame.com/cardlist/?series=569028)、[ST29](https://en.onepiece-cardgame.com/cardlist/?series=569029)、[ST30](https://en.onepiece-cardgame.com/cardlist/?series=569030)。
- 英文起始套牌 [ST31](https://en.onepiece-cardgame.com/cardlist/?series=569031)、[ST32](https://en.onepiece-cardgame.com/cardlist/?series=569032)、[ST33](https://en.onepiece-cardgame.com/cardlist/?series=569033)、[ST34](https://en.onepiece-cardgame.com/cardlist/?series=569034)、[ST35](https://en.onepiece-cardgame.com/cardlist/?series=569035)、[ST36](https://en.onepiece-cardgame.com/cardlist/?series=569036)、[ST37](https://en.onepiece-cardgame.com/cardlist/?series=569037)、[ST38](https://en.onepiece-cardgame.com/cardlist/?series=569038)。
- `en569901` [英文宣传卡](https://en.onepiece-cardgame.com/cardlist/?series=569901)，`en569801` [其他产品](https://en.onepiece-cardgame.com/cardlist/?series=569801)。`asia556901` [亚洲英文宣传卡](https://asia-en.onepiece-cardgame.com/cardlist/?series=556901)，`asia556801` [限定产品](https://asia-en.onepiece-cardgame.com/cardlist/?series=556801)。
- `jp550901` [日文宣传卡](https://www.onepiece-cardgame.com/cardlist/?series=550901)。P-123、124、125、127、131 的无效果结论也与本机 SIM 图一致。日文 OP 和 ST 对照系列号分别为 550101–550118 与 550001–550038，另查了日文 EB 和 PRB。
- `op161` [TCG Portal](https://tcg-portal.jp/onepiece/cards/P-161)、[Card Rush](https://www.cardrush-op.jp/phone/product/16462)、[OP.TCG 英文名](https://optcg.app/jp/cards/p-161-monkey-d-luffy/)。P-161 为黄路飞，7 费、9000 力量、1000 反击、打击，前两处明确没有效果。
- `preview` [EB06-001](https://optcg.app/jp/cards/eb06-001-monkey-d-luffy/)、[EB06-007 与 EB06-017](https://www.thornberrymedia.com/post/one-piece-eb-06-east-blue-reveals)、[EB06-024](https://optcg.app/cards/eb06-024-buggy/)。`sim` 为 P-163 本机英文卡图，另对照 [OP.TCG](https://optcg.app/jp/cards/p-163-dracule-mihawk/)。

## 特征复核表

| 卡号 | 原导出 | 修正为 |
|---|---|---|
| EB04-005 | HeartPirates,Supernovas | SevenWarlords,Supernovas,HeartPirates |
| EB04-014 | LandOfWano,NineRedScabbards | LandOfWano,KouzukiFamily |
| EB04-042 | CP7 | CP8 |
| EB05-003 | ShandoraWarrior | SabaodyArchipelago |
| OP02-020 | Giants,WhitebeardPirates | Giants,WhitebeardPiratesSubordinates |
| OP03-039 | KriegPirates,EastBlue | EastBlue,BlackCatPirates |
| OP03-051 | EastBlue | EastBlue,FormerNavy |
| OP03-084 | CP9 | CP6 |
| OP04-079 | Dressrosa | Dressrosa,YontaMariaFleet |
| OP05-066 | StrawHatCrew | FishMan,StrawHatCrew |
| OP05-108 | SkyIsland | Animal,SkyIsland |
| OP06-034 | Merfolk | FishMan |
| OP06-078 | GermaKingdom,Germa66 | VinsmokeFamily,Germa66 |
| OP08-088 | RosyLifeRiders | FlyingFishRiders |
| OP09-039 | ODYSSEY,StrawHatCrew | ODYSSEY,Supernovas,StrawHatCrew |
| OP09-040 | ODYSSEY,StrawHatCrew | ODYSSEY,Supernovas,StrawHatCrew |
| OP09-068 | StrawHatCrew | Animal,StrawHatCrew |
| OP09-094 | BlackbeardPirates,BrownbeardPirates | PeachbeardPirates,BlackbeardPiratesSubordinates |
| OP10-078 | DonquixotePirates | SevenWarlords,DonquixotePirates |
| OP11-073 | BigMomPirates | FourEmperors,BigMomPirates |
| OP13-039 | StrawHatCrew,Supernovas,FishMan | FishmanIsland,Supernovas,StrawHatCrew |
| OP14-009 | Supernovas,HeartPirates | SevenWarlords,Supernovas,HeartPirates |
| OP14-106 | Animal,KujaPirates | Animal,AmazonLily |
| OP16-016 | WhitebeardPirates | WhitebeardPiratesSubordinates |
| OP17-037 | RedHairedPirates | FourEmperors,RedHairedPirates |
| OP17-069 | AnimalKingdomPirates | FishMan,AnimalKingdomPirates |
| OP17-088 | GiantPirates,Giants,Elbaph | Giants,Elbaph,NewGiantWarriorPirates |
| OP18-102 | CP9 | CP6 |
| ST08-009 | EastBlue | WindmillVillage |
| ST20-005 | BigMomPirates | FourEmperors,BigMomPirates |
| ST25-004 | CrossGuild | FourEmperors,CrossGuild |
