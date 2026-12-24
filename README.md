# OPCG

自研卡牌模拟器和 AI 研究代码位于 [CardLab](CardLab/README.md)。对战、复盘和无界面采样共用同一套规则。运行项目需要 .NET 8 SDK 和 Python 3.11，无需安装 OPTCGSim。

## Windows 快速开始

| 用途 | 入口 |
| --- | --- |
| 开局、导入日志、逐步复盘 | [01 对战和复盘](CardLab/01%20对战和复盘.cmd) |
| 检查规则、复盘一致性和训练数据 | [02 无界面验证](CardLab/02%20无界面验证.cmd) |
| 在本机生成对局样本 | [03 生成对局样本](CardLab/03%20生成对局样本.cmd) |
| 按卡号查询进度 | [卡效进度表](CardLab/卡效进度.tsv) |

首次启动会自动构建。更新代码后，先运行 [build.cmd](CardLab/build.cmd)，再运行无界面验证。

## 开发

- [规则引擎](CardLab/Engine)负责判定合法操作和执行卡效。[自动化测试](CardLab/Tests)覆盖规则场景和跨系列混合对局。
- [Python 接口](CardLab/python/README.md)提供策略接入、样本导出和逐步估值。[协议](CardLab/PROTOCOL.md)说明观察视角、日志和隐藏信息。当前网页对手使用随机策略。
- [规则数据](CardLab/inputs)仅包含运行和核对规则所需的表格、预设构筑及说明。游戏安装文件、原始卡图、私人对局日志、训练样本和模型权重不纳入版本管理。
