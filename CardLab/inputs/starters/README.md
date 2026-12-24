# ST01 至 ST09 原配起始牌组

每份 `.deck` 第一行是 1 张领袖，其余各行按 `张数x卡号` 记录 50 张主牌。计入领袖后，ST01 至 ST07 每副有 17 种卡号，ST08 和 ST09 各有 15 种。同盒的 10 张咚单独使用，不计入主牌。下表的张数不含领袖。

| 文件 | 领袖 | 人物 | 事件 | 舞台 | 官方卡表 | 单卡张数 |
| --- | --- | ---: | ---: | ---: | --- | --- |
| `st01.deck` | 红路飞 | 42 | 6 | 2 | [草帽一伙](https://en.onepiece-cardgame.com/cardlist/?series=569001) | [ST01 配比](https://pokemondeal.com/one-piece-card-game/straw-hat-crew-starter-deck-one-piece-card-game-st-01/) |
| `st02.deck` | 绿基德 | 42 | 8 | 0 | [最恶的世代](https://en.onepiece-cardgame.com/cardlist/?series=569002) | [ST02 配比](https://pokemondeal.com/one-piece-card-game/worst-generation-starter-deck-one-piece-card-game-st-02/) |
| `st03.deck` | 蓝克洛克达尔 | 40 | 10 | 0 | [王下七武海](https://en.onepiece-cardgame.com/cardlist/?series=569003) | [ST03 配比](https://pokemondeal.com/one-piece-card-game/the-seven-warlords-of-the-sea-starter-deck-one-piece-card-game-st-03/) |
| `st04.deck` | 紫凯多 | 38 | 8 | 4 | [百兽海贼团](https://en.onepiece-cardgame.com/cardlist/?series=569004) | [ST04 配比](https://pokemondeal.com/one-piece-card-game/animal-kingdom-pirates-starter-deck-one-piece-card-game-st-04/) |
| `st05.deck` | 紫香克斯 | 44 | 6 | 0 | [剧场版 FILM](https://en.onepiece-cardgame.com/cardlist/?series=569005) | [ST05 配比](https://pokemondeal.com/one-piece-card-game/one-piece-film-edition-deck-one-piece-card-game-st-05/) |
| `st06.deck` | 黑萨卡斯基 | 40 | 8 | 2 | [海军](https://en.onepiece-cardgame.com/cardlist/?series=569006) | [ST06 配比](https://pokemondeal.com/one-piece-card-game/absolute-justice-starter-deck-one-piece-card-game-st-06/) |
| `st07.deck` | 黄夏洛特·玲玲 | 42 | 6 | 2 | [大妈海贼团](https://en.onepiece-cardgame.com/cardlist/?series=569007) | [ST07 配比](https://pokemondeal.com/one-piece-card-game/big-mom-pirates-starter-deck-one-piece-card-game-st-07/) |
| `st08.deck` | 黑路飞 | 44 | 6 | 0 | [路飞](https://en.onepiece-cardgame.com/cardlist/?series=569008) | [ST08 配比](https://pokemondeal.com/one-piece-card-game/monkey-d-luffy-starter-deck-one-piece-card-game-st-08/) |
| `st09.deck` | 黄大和 | 44 | 6 | 0 | [大和](https://en.onepiece-cardgame.com/cardlist/?series=569009) | [ST09 配比](https://tier-one-onepiece.jp/blog/st09-cardlists/) |

## 配比核对

官方产品页列出每盒总张数和各稀有度的种类数。可查阅 [ST01 至 ST04](https://en.onepiece-cardgame.com/products/decks/st01-04.php)、[ST05](https://en.onepiece-cardgame.com/products/decks/st05.php)、[ST06](https://en.onepiece-cardgame.com/products/decks/st06.php)、[ST07](https://en.onepiece-cardgame.com/products/decks/st07.php)、[ST08](https://en.onepiece-cardgame.com/products/decks/st08.php) 和 [ST09](https://en.onepiece-cardgame.com/products/decks/st09.php)。

每个卡号的张数来自上表最后一列。ST01 至 ST05 和 ST09 与[日文原配清单](https://subculchan.com/%E3%83%AF%E3%83%B3%E3%83%94%E3%83%BC%E3%82%B9%E3%82%AB%E3%83%BC%E3%83%89/onepiece-cardgame/)按卡名逐项核对。ST06 至 ST08 分别与 Tier One 的 [ST06](https://tier-one-onepiece.jp/blog/st06-cardlists/)、[ST07](https://tier-one-onepiece.jp/blog/st07-cardlists/)、[ST08](https://tier-one-onepiece.jp/blog/st08-cardlists/) 清单核对。卡号、卡种和颜色另与本地 `inputs/review.tsv` 及 `inputs/features.tsv` 对照。

复查时请注意以下几处容易混淆的记录。

- ST01 的 5 费路飞 `ST01-012` 和 3 费索隆 `ST01-013` 各 2 张。领袖路飞另计。
- ST02 的日文清单把两个事件的卡号写反了。按官方卡表，`ST02-015` 是 Scalpel，放 2 张，`ST02-016` 是 Repel，放 4 张。英文配比页把 `ST02-014` X.Drake 误列为事件，统计时按人物计入。
- ST04 的日文清单末两行重复了领袖卡号。热息是 `ST04-016`，鬼岛是 `ST04-017`，各 4 张。
- ST05 的英文配比页把 `ST05-010` 简写为 Z，官方英文卡名是 Zephyr，放 2 张。
- ST06 的海军本部 `ST06-017` 放 2 张。ST07 的斯纳格 `ST07-004` 放 4 张，布蕾 `ST07-007` 放 2 张。英文清单与 Tier One 的张数一致。
- ST08 的 Tier One 清单把两个事件的卡号写反了。按官方卡表，`ST08-014` 是 Gum-Gum Bell，放 4 张，`ST08-015` 是 Gum-Gum Pistol，放 2 张。
- ST09 有两种同名的大和人物，`ST09-012` 和 `ST09-013` 各 4 张。领袖大和另计。

这九份文件保留单盒原配。对局前仍需由模拟器检查所选规则和卡效支持情况。
