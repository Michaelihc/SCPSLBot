# Remote Admin 命令

[English](commands.md) | 简体中文

| 命令 | 用途 | 权限 |
|---|---|---|
| `bot_status` | 就绪状态、`bots_only`、期望/已跟踪/自有/独立/存活的机器人、导航代数、故障、运行器心跳、资源 | `FacilityManagement` |
| `bot_health` | 网络注册表恢复计数、最近一次修复（含对象/组件来源）、最近一次扫描故障；也可在服务器控制台使用 | `FacilityManagement` |
| `bot_add` | 生成独立的 AI 机器人，最多 `max_bot_count` 个；RA 更改角色会保留 | `PlayersManagement` |
| `bot_manage <player ID>` | 将独立机器人接管为受维护的人数名额（Standard 热身）；人数已满时会替换一个受管机器人 | `PlayersManagement` |
| `bot_unmanage <player ID>` | 释放受维护的机器人但不移除它；控制器会创建替代者 | `PlayersManagement` |
| `bot_warmup [none\|standard]` | 查询或更改持久化的热身模式；`bots_only` 开启时拒绝更改 | 查询：无；更改：`PlayersManagement` |
| `special_weapon list\|status\|grant <weapon> [player ID]\|fire [player ID]` | 在 Standard 热身期间列出、查看、发放或试射[特殊武器](special-weapons.zh-CN.md)（别名 `sw`） | `GivingItems` |
| `bot_difficulty [easy\|normal\|hard\|hardest]` | 查询或更改战斗难度（默认 `hardest`，不持久化） | 查询：无；更改：`PlayersManagement` |
| `bot_debug` | 每个机器人一行：角色、房间、当前行为及其细节（运行中的 GOAP 动作、探索房间、SCP-939 埋伏）、战斗目标及是否在视线内、门/电梯穿越、路径、当前路点和卡住时间 | `FacilityManagement` |
| `bot_trace start\|stop\|status` | 将当前（或下一个）回合记录为 JSONL 位置轨迹；见[回合轨迹](../tools/round-map/README.md)（英文） | `FacilityManagement` |
| `bot_path`、`botspike ...` | 寻路和原生移动诊断；`botspike start autonomous [role]` 保持正常 AI 直到收到第一个指令，`botspike start ordered <role> <RoomName>` 在生成的同一 tick 内下达指令 | 修改：`PlayersManagement`；spike 状态：`GameplayData` |
| `botspike survey <clutter\|doors\|all\|keycard> [both\|forward]`、`botspike survey_status`、`botspike survey_stop` | 让 spike 机器人以原生方式走过每个无门连接处（或普通门），并记录每个用例的 `[BotSurvey]` 结论；`keycard` 仅通过路径查询来断言钥匙卡感知的路由 | 勘测：`PlayersManagement`；状态：`GameplayData` |
| `nav status` | 当前/已配置的后端、就绪状态、烘焙和协调诊断 | `GameplayData` |
| `nav rebuild` | 为当前地图重新烘焙（运行时）或重新加载（预制）导航 | `ServerConfigs` |
| `nav rebuild <center xyz> <size xyz>` / `nav rebuild clear` | 添加或移除一个自定义地图区域 | `ServerConfigs` |
| `nav probe [x y z\|RoomName]` | 某个点是否在导航表面上、最近的表面点、导航网格区域/门类别 | `GameplayData` |
| `nav path <from> <to> [perms <hex>\|all]` | 在点或房间锚点之间，用权限掩码进行运行时路径查询 | `GameplayData` |
| `nav edit\|load\|save\|vertex ...` | 预制后端的单元格编辑器 | 读取：`GameplayData`；修改：`ServerConfigs` |
| `statsbots status\|grant\|revoke <fullUserId> ...` | 查看或管理热身称号 | 可配置的 `statsbots.manage` |

开发者工具：`bot_tp`、`bot_position_local`、`bot_test`（RA）和 `bot_raycast`（客户端控制台，
`GameplayData`）。

说明：

- StatsBots 管理命令需要精确的完整已认证 UserId。
- 在 `bots_only: false` 下，原生服务器控制台的 `players` 响应只统计人类，包括仍在认证中的玩家。
  它不包含专用主机和机器人，因此 LocalAdmin 的“无人时重启”策略会把只有机器人的服务器视为空服务器。
- 网络注册表监控会在网络更新之前以及连接到达时检查已销毁的标识。
  - 当 `enable_network_registry_recovery: true`（默认）时，它只会从 Mirror 的 spawned、observing 和 ownership
    注册表中移除已销毁的条目。
  - 修复会记录 `[BotHealth] DESTROYED_REGISTRY_ENTRY`。
  - 设为 `false` 时保留诊断，但不修改注册表。
