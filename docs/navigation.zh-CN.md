# 导航

[English](navigation.md) | 简体中文

## 选择后端

默认的 `navigation.backend: Runtime` 会根据服务器真实的碰撞几何烘焙导航网格。
原版专用服务器自带的碰撞体网格不可读（且为流式加载），因此 Unity 的导航网格构建器
会悄悄丢掉设施的大部分区域。每次游戏更新后，用仅限工具使用的补丁程序给服务器资源打一次补丁，
并在每次启动前验证：

```powershell
dotnet build tools\NavMeshAssetPatcher\NavMeshAssetPatcher.csproj -c Release
dotnet tools\NavMeshAssetPatcher\bin\Release\net8.0\NavMeshAssetPatcher.dll patch  --server "C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server"
dotnet tools\NavMeshAssetPatcher\bin\Release\net8.0\NavMeshAssetPatcher.dll verify --server "C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server"
```

补丁程序的作用：

- 它会改写 `SCPSL_Data/*.assets`，使每个 `Mesh` 都可读，并内联其顶点数据。
  `.bak` 原始文件保留在旁边。
- 它会写入 `SCPSL_Data/navmesh-asset-patch.json`，`restore` 会恢复原始文件。
- 当游戏更新或 Steam 文件校验恢复了原版文件时，`verify` 会以退出码 2 退出。
  `tools\Start-BotTestServer8888.ps1`、隔离的 8891 驱动程序和生产部署脚本
  都会拒绝启动未打补丁的服务器。
- 不会改动客户端文件。

要跳过打补丁，请设置 `navigation.backend: Authored`。此时机器人使用嵌入在
`SCPSLBot.dll` 中的手工制作的导航网格，我们的生产服务器就在使用它。每部电梯都已连接，
包括 Gate 电梯和 SCP-049 电梯。

## 运行时后端的工作原理

运行时后端分阶段工作：

1. **收集。** 地图生成两帧后，收集人类胶囊体会与之碰撞的实时碰撞体。
   玩家、机器人可打开的门的门板和玻璃、拾取物、布娃娃、电梯轿厢、不可见的门洞阻挡体、
   地表直升机、水豚和不可碰撞的管理员 toy 都会被排除。每个第一人称角色都使用这个胶囊体。
   不可交互的固定门（例如 SCP-939 牢房的防爆门）会保留其门板。
2. **构建。** 使用人类胶囊体异步构建：半径 0.36 m（按整个体素侵蚀，不超出胶囊体，
   因此一米高的楼梯仍可行走）、高度 1.8 m、台阶 0.3 m、坡度 45°、体素 9 cm。
3. **补全空缺。** 网格仍无法读取的房间会退回到探测得到的地面（`NAV_ROOM_PROBED`）。
4. **连接。** 每组电梯会在其两端的平台之间建立双向连接。烘焙后仍被封死的无门杂物连接处
   和固定门，会用胶囊体探测，并用跳跃连接桥接；固定门的连接沿其两扇门板之间缝隙的中线延伸。
   在所有层级都无法通过的通道会记录 `NAV_CONNECTOR_SEALED` 并被绕开。
5. **钥匙卡区域。** 钥匙卡门会按每个权限类别提供一个导航网格区域
   （`navigation.keycard_area_routing`）。机器人与上锁和断电的门交互时，仍会处理这些情况。

保持导航网格最新：

- 导航网格每隔 `navigation.reconcile_interval_seconds`（5 秒，最长 600 秒）与实时几何体对账一次，
  管理员 toy、房间连接处或可破坏的门发生变化后也会立即对账。地图加载后的前三次对账，
  间隔最多 5 秒。每次对账都是对所有来源的主线程扫描，因此间隔越长，对不触发任何事件的几何体变化的发现越慢，
  但卡顿越少。变化的图块会分小批异步重建，同时覆盖移动几何体的旧位置和新位置。
  在替换的网格分帧采样期间，机器人使用上一次完整的房间索引。没有机器人时会跳过定期重新扫描；
  机器人出现后的下一次对账会补上。
- 机器人上报穿越点被阻挡时，该位置会被挖除 `navigation.blocked_crossing_seconds`（45 秒）。
- 某张地图上连续两次烘焙失败，就会对该地图退回到 Authored 后端
  （`NAV_BAKE_FALLBACK`）。
- 加载和烘焙失败后，会在 1、2、4、8 秒后重试，之后每 15 秒重试一次，直到成功或地图更换。
  导航就绪后，受管理的机器人生成会恢复。

机器人如何移动与脱困：

- 所有机器人移动都经过同一个运动层，因此探索、目标、战斗追击和命令共享相同的穿越逻辑。
- 机器人沿拉直后的拐角前进，并在每次转弯处略作修正，同时绕开正前方的任何碰撞体。
  可行走的斜坡和楼梯踢面不会被当作墙。
- 当同一房间内 6 米以内有一个站立目标，而导航器无法把机器人送过去时（因为它位于预制单元之外，
  或位于烘焙后未连通的低矮支撑面上），机器人会沿直线接近它，该直线会针对该角色胶囊体
  用实时碰撞验证。直线上的台阶，只要不超过该角色的跳跃顶点加台阶偏移，就会用原生跳跃跨过
  （`[BotNav] LOCAL_HOP`）。
- 路径上的关闭的门，在角色或携带的钥匙卡满足原生门策略时会被打开；机器人会短暂装备该钥匙卡，
  然后恢复之前的物品。打不开的门，或停在半开状态的门，会被上报为被阻挡的穿越点，
  并重新规划路线（`[BotNav] DOOR_BLOCKED`）。
- 当下一个路点是电梯平台时，机器人会呼叫电梯、登上、将其送往另一层、乘坐并走出
  （`[BotNav] ELEVATOR` 会记录每个阶段）。被锁住的电梯，或始终不到的轿厢，会被上报为受阻
  （`ELEVATOR_BLOCKED`）。
- 无法继续前进时会逐级升级：0.7 秒后与门交互并侧向轻推，1.5 秒后原生跳跃，短暂后退，
  2.5 秒后重新规划，最后挖除该穿越点。
- 探索选择的是目的地房间，而不是门口：优先选择机器人最近没去过的房间，走到房间内一个可到达的点，
  且只有进入该房间才算到达。不可到达的房间会被跳过 30 秒。起点不在导航网格上的机器人，
  会先走到最近的导航网格点。

## Authored 后端

`navigation.backend: Authored` 使用嵌入的 `Assets/navmesh.slnmf`，它会在全新配置中安装。
它会隔离无效的实时导航数据并从备份恢复，用实时地面探测补全没有预制单元的房间，
并保留 `nav` 单元编辑器。

电梯连接在加载时根据实时的门推导：每组电梯会连接其两端平台的单元（`NAV_LINK`，
或带原因的 `NAV_LINK_SKIPPED`）。如果某个房间的平台在其真实高度上没有单元，
它就与游戏不再匹配，因此会根据对实时地面的行走重建其形态（`NAV_ROOM_REBUILT`）。
重建的形态不会被 `nav save` 写入，对其所做的编辑只持续到下次地图加载。

## 自定义地图

- `nav rebuild <centerX> <centerY> <centerZ> <sizeX> <sizeY> <sizeZ>` 会重新烘焙运行时导航，
  并包含一个自定义区域。
- 先加载几何体，然后等待 `nav status` 报告 `ready=True`、`built=True` 和
  `active_backend=runtime`。
- 尺寸在 X/Z 上为 1–1024 m，在 Y 上为 1–256 m，每个轴都在 ±20,000 m 范围内。
- 只会烘焙静止的 toy 层级：请将平台及其父对象标记为 `IsStatic=true`，
  非静态的父对象会排除其子对象。
- 区域会持续到回合重启、生成新地图、插件卸载或 `nav rebuild clear`。
- 在运行时导航下，`BotOrders.MoveTo` 接受地面点或角色的原生站立根位置
  （[插件 API](plugin-api.zh-CN.md)）。

## 日志与状态字段

- 服务器日志会记录 `NAV_BAKE_START`、`NAV_BAKED`、`NAV_RECONCILE_START`、`NAV_RECONCILED`、
  `NAV_UNREADABLE_MESH`、`NAV_LINK`、`NAV_BAKE_FAILED`、`NAV_LOAD_RETRY` 和 `NAV_LOAD_RECOVERED`。
- 机器人移动日志会记录 `[BotNav] STUCK`、`CROSSING_PENALIZED`、`PLAN_FAILED`、`PLAN_PARTIAL`、
  `LOCAL_HOP` 和 `REPLAN_STORM`。
- `bot_status` 会给出 `nav_ready`、`nav_error`、`nav_backend` 以及烘焙、连接和对账计数器。
  `nav status`、`nav probe` 和 `nav path` 提供详细信息。

## 限制

- 运行时后端需要已打补丁的专用服务器资源，而游戏更新或 Steam 文件校验会恢复原版文件。
- 机器人会在 Intercom 门口停下，因为其内部地面无法体素化。
- 钥匙卡区域是静态的：没有钥匙卡的机器人不会规划穿过钥匙卡门，即使有其他东西正把门保持打开。
- `force_standard_door_connectors: true` 会改写地图连接处，可能与地图布局插件冲突。
  默认关闭。
