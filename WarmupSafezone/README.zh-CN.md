# WarmupSafezone

[English](README.md) | 简体中文

`WarmupSafezone` 1.0.0 为 SCPSLBot 热身服务器提供三套互相独立的安全区规则：

- 已配置的地表逃生安全区使用 `surface_escape_safezone_axis`、其阈值以及 `surface_escape_safezone_min_x`，恢复原来的大范围地表安全区和边界墙。当前 LabAPI 的 `Map.EscapeZones` 仍作为额外的回退保护。
- SCP-914 安全区使用 SCP-914 原生计算的房间边界，并再次通过原生房间解析进行验证。
- D 级人员牢房安全区是整个 `LczClassDSpawn` 房间，使用原生 `RoomUtils.TryGetRoom`（先按网格坐标，再对房间自身的地板/天花板做射线检测）判定，因为牢房超出了该房间主 15 米网格单元。在任意牢房重生的玩家都不会被蹲守。每条含出口门的主网格边上都会绘制一面半透明、无碰撞的青色边界，内外各一面，因此从门的任一侧都能在出口门前看到。在每扇出口门上方、边界两侧，各有一块不透明的名牌，显示与 SCP-914 大门相同的已配置面板文字。

插件不会开启原生无敌，也不会写入进程级的 `SpawnProtected` 设置。保护状态在 LabAPI 的伤害/操作事件中同步判定。玩家离开任一安全区后，插件使用私有的、基于单调时钟的玩家到期时间，暂时同时阻止其受到和造成伤害。

Tutorial 不参与安全区管理。它不获得安全区保护、不承受堵门者扣血，也不受操作限制；保留原生游戏行为。

## 保护与操作规则

| 情况 | 结果 |
|---|---|
| 区外攻击者 → 区外目标 | 允许 |
| 受保护攻击者 → 任意目标 | 阻止 |
| 任意攻击者/环境 → 受保护目标 | 阻止 |
| 受保护期间自伤 | 阻止 |
| 插件自身的地表扣血/堵门者伤害 | 允许穿过保护层 |

“受保护”指当前位于任一安全区内，或处于离区保护期内。每次伤害或操作事件都会即时判定当前位置；另有一个 100 毫秒的恢复检查，用于处理没有发生任何操作时的普通移动切换。
尝试切换角色不会清除已有的离区保护；因此取消请求或后续的角色替换都无法制造伤害空窗。

明确的操作矩阵如下：

- 枪械射击与空仓击发：受保护时禁止。
- 扔出普通物品（钥匙卡、医疗包、武器）：允许。
- `safezone_blocked_projectiles` 中列出的抛射物（默认 SCP-018、SCP-2176、闪光弹和破片手雷）：投掷被取消，物品保留在背包中。
- `safezone_blocked_drops` 中列出的物品（默认 SCP-018 和 SCP-2176）：丢弃或按 T 抛出均被取消，物品保留在背包中。
- 雪球等其他投掷物：允许，但投掷者受保护期间，其造成的伤害会被上述伤害规则阻止。
- SCP-244 的使用在原生使用开始时和完成时都会被禁止；250 毫秒的危险物品恢复检查还会停止跨越安全区边界后仍在使用中的 SCP-244。
- Micro H.I.D. 和 Jailbird 的蓄力/发射：禁止，并停止当前蓄力。
- SCP-049 攻击、SCP-096 目标/冲锋、SCP-106 传送玩家、SCP-173 扭颈/污秽、SCP-3114 勒杀以及 SCP-939 攻击/扑击/迷雾：行为方或明确目标受保护时禁止。
- 其他 SCP 伤害和间接危害：最终伤害事件仍会检查双方。没有伤害用途的功能/移动能力允许使用。
- 安全区内会清除闪光、致盲、耳聋和脑震荡效果，SCP-096 会被安抚。

## 仅地表生效的规则

地表生命流失只针对已配置/原生的地表安全区并集进行判定；SCP-914 内的玩家不会进入该规则。可选的防堵区域是恢复后的阈值外侧紧邻的已配置带状区域。其惩罚进度：

- 只在位于堵门壳层内的活动时间内累计；
- 玩家离开壳层时暂停；
- 重新进入时继续，直到玩家连续待在区外达到配置的重置时长；
- 宽限期后的第一个可惩罚秒，严格施加 `surface_escape_blocker_initial_drain_hp_per_second`，之后才开始倍增。

已配置的地表流失是生命值流失，而不是可再生护盾的流失。它仍会进入原生的伤害/事件流程，但被 AHP 或 Hume Shield 吸收的部分会补扣生命值，使 SCP 的 Hume 回复无法无限期地堵门。

透明的地表边界墙遵循已配置的轴/阈值/最小 X 几何。原生逃生边界只额外扩展玩法保护作为回退，不会替换或缩放这面墙。所有边界和标牌玩具均无碰撞，缺失的玩具会由稳健的生命周期循环重新创建。

## 玩家文字与语言

玩家提示使用带稳定标签的 `HsmAdapter` 作用域，并通过 HintServiceMeow 渲染。每个端口安装一份匹配的 `HsmAdapter.dll`；从其他检出构建时使用 `-p:HsmAdapterProject=<path to HsmAdapter.csproj>`。若 HintServiceMeow 不可用，提示会停用，但玩法保护继续运行。WarmupSafezone 中没有直接发送提示的调用。

`language` 取值：

- `"en"`：强制英文。
- `"cn"`：强制中文。
- `""`：在服务端 API 可用时匹配客户端；LabAPI 1.1.6/1.1.7 没有提供同步的客户端语言属性，因此当前回退为中文。

SCP-914 门板是一个共享的网络对象，因此对所有人都使用已配置/回退的服务器语言。门板的两面各在文字正后方放有一块薄的、不透明、无碰撞的底板（1.7 米 × 0.6 米），所以大门周围仍然可见，底板还会遮住另一面的镜像文字；底板不会改变 SCP-914 原生安全区边界。

## 配置

关键设置（已有的配置名保持可加载兼容）：

```yaml
language: ""
enabled: true
scp914_safezone_enabled: true
scp914_safezone_panel_text_english: "SAFE ZONE\nDAMAGE BLOCKED"
scp914_safezone_panel_text_chinese: "安全区\n禁止造成或受到伤害"
class_d_cells_safezone_enabled: true
safezone_blocked_projectiles: [SCP018, SCP2176, GrenadeFlash, GrenadeHE]
safezone_blocked_drops: [SCP018, SCP2176]
safezone_visuals_enabled: true

surface_escape_safezone_health_drain_enabled: false
surface_escape_safezone_health_drain_percent_per_second: 0.5
surface_escape_blocker_enabled: true
surface_escape_blocker_depth: 9
surface_escape_blocker_grace_seconds: 3
surface_escape_blocker_reset_seconds: 60
surface_escape_blocker_initial_drain_hp_per_second: 1
surface_escape_blocker_drain_multiplier_per_second: 2
surface_escape_blocker_max_drain_percent_per_second: 35

safezone_exit_spawn_protection_enabled: true
safezone_exit_spawn_protection_duration_ms: 10000

hint_display:
  group_name: "warmupsafezone.hints"
  tag_prefix: "warmupsafezone."
  default_x: -800
  notice_y: 150
  action_prompt_y: 150
  blocker_prompt_y: 235
  surface_drain_prompt_y: 325
  ghost_tail_columns: 49
  prompt_text_size: 22
  line_height: 12
```

轴/阈值/最小 X 字段控制恢复后的地表玩法区域和可见边界。原生 `Map.EscapeZones` 仍作为额外的回退保护。`surface_escape_blocker_depth` 控制已配置阈值外侧的接近带宽度。

默认提示布局保持 HSM 的居中对齐和中部锚点，同时使用明确的 X/Y 值，并在每一行末尾加入 49 列透明占位。这样可把可见文字放入紧凑的左上区域，同时不改变 HSM 居中的文本区模型。本地化夹具、十张经碰撞检查的 1920x1080 渲染图以及精确测量的边界位于 `tests/ui`。

本插件没有玩家命令。只读的 RA/服务器控制台命令 `safezone status [playerId]` 会报告插件版本、已启用的安全区、被禁止的抛射物和丢弃物列表、当前可视玩具数量、SCP-914 大门位置以及 D 级人员牢房房间；指定玩家 ID 时，还会报告该玩家的位置及当前所属的安全区。

## 构建与测试

```powershell
dotnet build WarmupSafezone\WarmupSafezone.csproj -c Release -p:Platform=x64 -p:SL_REFERENCES="C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server\SCPSL_Data\Managed"
dotnet run --project WarmupSafezone\tests\WarmupSafezone.LogicTests.csproj -c Release
dotnet build WarmupSafezone\tests\WarmupSafezone.Playtests.csproj -c Release
node ..\.tests\lint-scenarios.js
```

HSM 夹具检查使用 `../.tests/UI/render-image.js`，参数为 `--viewport 1920x1080 --fail-on-collision`。完整的英文/中文矩阵和输出文件名见 `tests/ui/20260830-results.md`。

在隔离服务器上加载 `PlaytestHarness.dll`、`WarmupSafezone.Playtests.dll` 和生产版插件后：

```text
ptest reload
ptest run warmup-safezone-914 standard
ptest run warmup-safezone-actions standard
```

这些 playtest 检查：SCP-914 的四向伤害规则、在原生角色请求被取消后仍有效的立即离区保护、原生出生保护静态值未改变、外部持有的无敌未被改动、与文字大小匹配的无碰撞门板底板、与原生地表边界对齐、每个逃生区中心的向下地面射线、SCP 角色穿过 Hume Shield 的堵门者流血、真实的 SCP-173 功能型能力，以及原生 SCP-244 开始使用被取消且原物品保留。标牌的可读性和输入手感仍需真实客户端验证。

## 已知冲突

- 修改 `Map.EscapeZones` 的插件会改变本插件地表规则中额外的原生回退部分，但不会改变已配置的边界墙。
- 若地图替换没有提供有效的 SCP-914 原生房间边界/大门，对应的房间判定/门板会停用，直到这些对象可用。
- 玩具清理插件可能删除标牌或边界；生命周期服务会重新创建确切缺失的那一部分。
- HintServiceMeow API 不兼容会停用玩家提示，但玩法保护继续运行。

## 源码依据

- LabAPI 逃生区封装：`../../.references/LabAPI/LabApi/Features/Wrappers/Facility/Map.cs`（`DefaultEscapeZone`、`EscapeZones`）。
- 原生逃生判定：`../../.references/Decompiled/DedicatedServer/Assembly-CSharp/Escape.cs`（`Escape.CanEscape`）。
- 原生房间边界：`../../.references/Decompiled/DedicatedServer/Assembly-CSharp/MapGeneration/RoomIdentifier.cs`（`WorldspaceBounds`）。
- 原生房间解析：`../../.references/Decompiled/DedicatedServer/Assembly-CSharp/MapGeneration/RoomUtils.cs`。
- LabAPI 伤害取消：`../../.references/LabAPI/LabApi/Events/Arguments/PlayerEvents/PlayerHurtingEventArgs.cs`。
