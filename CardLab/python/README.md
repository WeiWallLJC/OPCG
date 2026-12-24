# CardLab 本地客户端

使用系统 Python 3.11 标准库和 .NET 8。下列命令在 `CardLab` 目录执行。无需 Python 包、旧模型或 Unity。

```powershell
dotnet build -c Release
python -B -X utf8 python/selftest.py
python -B -X utf8 python/test_training.py -v
python -B -X utf8 python/test_web.py -v
python -B -X utf8 python/example.py --sample duel --games 4 --workers 2
python -B -X utf8 python/web.py
```

`duel` 为座位 0 红艾斯对座位 1 绿香克斯，`reverse` 交换卡组。两套研究构筑各有 1 张领袖和 50 张主牌。另可选 `demo` 机制练习或 `blue` 蓝色研究卡组。

## 浏览器对战

`web.py` 会打开本机浏览器，按 Ctrl+C 结束服务。指定 `--no-browser` 可只输出地址。地址和端口以启动窗口为准。同一服务下的标签页共用一桌牌，新开一局会替换上一局。

对手在所有合法操作里等概率抽取。每一步单独采样，洗牌种子不会固定对手的动作。复现对局请用裁判档。对局中只能导出公开视角和自己的视角，结束后开放另一席及裁判档。导入裁判档会单独校验和重放，当前桌面不变。单次请求最多 8 MiB。

**对战正常分出胜负时会自动在本机保存一份私密裁判档。** 文件位于 `CardLab/logs/private/web-<UTC时间>-<对局标识>.json`，可在界面直接导入。紧凑档包含构筑来源 source、洗牌种子 seed、先手座位 first 和逐手操作。座位 0 的浏览器输入标记为 `web-input-v1`，座位 1 的随机对手标记为 `uniform-random-v1`。手动导入、未完成对局和中途换局不会自动存档。若写盘失败，页面会提示在下一局前手动导出。浏览器服务不提供存档目录下载。

桌面服务只适用于可信的本机环境。启动令牌只用于阻止其他网站跨源请求，无法抵挡同一台机器的其他进程。裁判档含牌序或可重建牌序的输入，座位档含该座位可见信息。对外分享请使用公开档。

## 连接策略

在 `CardLab/python` 目录运行以下示例。真正训练时可用自己的回调替换 `random_policy`，每个座位分别持有状态，不共享对手私有数据。回调只接收该席当前的观察，返回一个合法的 `key`。事件对应最近的一步。如策略需要完整可见历史，可在 rollout 指定 `observers=(agent0.observe, agent1.observe)`。每次决策前和终局时，两边分别收到自己的可见记录，包含同一人连续行动的中间步骤。

```python
from cardlab import Client, rollout
from example import random_policy

with Client() as host:
    status = host.new("train", seed=42, sample="duel", first=0)
    end, actions = rollout(host, "train", status, (random_policy(10), random_policy(20)))
    replay = host.replay("train")
    assert host.load("check", replay) == end
    print(end["winner"], len(actions))
```

每个 Client 启动一个本地模拟器进程。并行示例为每个独立进程创建一条管道，完成一局后释放句柄。只有可信宿主可以调用 Client。Python 回调是合作式接口，运行不受信任的外部策略时要另行隔离，禁止传递裁判句柄、完整回放或其他座位的观察。

- `host.fork("train", "alternative")` 从同一裁判状态分叉。`host.undo("alternative", 2)` 回退两步。撤销或换分支后，应清除未提交的旧请求并重新观察。即使 revision 相同，也可能处于不同分支。
- `host.batch([{"op":"observe","game":"train","seat":0}, ...])` 顺序处理多项操作。如果抛出 BatchError，检查其 results 和 failures，各项独立生效，不能整批盲目重试。消息超时后会关闭管道，避免重放非幂等操作。
- `example.py --out ./logs` 可显式保存私有 JSON。以 match 和 revision 索引该局操作前的决策，trajectory 存动作，replay 存裁判输入。要恢复，读取 JSON 后调用 `host.load("game", record["replay"])`。需要逐帧数据时调用 `host.request("journal", game="game", audience="p0")`。同一次开局的分支应共用数据划分组，每条另存的轨迹都要有独立标识。

## 组合效果与选咚

每步读取 `view["pending"]` 和 `view["actions"]`。例如先横置再击倒，第一步新横置的人物可能成为第二步的合法目标。多目标操作的 `targets` 已列出整组目标，直接使用该项的 `key`。

v3 与 v4 的 `view["me"]["don"]` 和 `view["other"]["don"]` 按实际数量列出每张咚。通常为 10 张，OP15-058 为 6 张。请读取列表中的编号。回调可返回 `key`、`(key, analysis)` 或 `(key, analysis, don_ids)`。默认由裁判按候选顺序选咚。需要自己选时，可在选定动作后按需枚举，避免给可用咚组合更多的动作额外采样权重。

```python
from cardlab import don_combinations

def policy(view):
    move = view["actions"][0]  # 示例只演示接口
    ids = next(don_combinations(move))
    return move["key"], None, ids
```

`don_combinations(move)` 按组合生成互异编号列表。3 选 2 只产生 3 种。无需选咚时只产生一个 `None`。也可直接调用 `host.step(game, seat, revision, key, don_ids=ids)`。

轨迹、裁判档和训练样本在选咚步骤记录实际 `donIds`，包括裁判代选的编号。旧版 v1、v2 无编号，仍可载入。查看[日志格式与训练字段](../PROTOCOL.md)。

随机对战只验证流程。一盘的输赢不能直接作为各动作的胜率，也不能把借助实际隐藏牌序的分叉结果当作玩家当时的判断。
