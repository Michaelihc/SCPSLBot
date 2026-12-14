# 热身功能

[English](warmup.md) | 简体中文

BotRoundControl 的热身层、其配套插件，以及控制它们的 `bots_only` 总开关。
AI/导航设置仍在 SCPSLBot 中。管理设置位于 `LabAPI/configs/<port>/BotRoundControl/config.yml`；见[配置](configuration.zh-CN.md)。

## `bots_only` 总开关

```yaml
bots_only: false  # 启用管理功能；true 会关闭管理功能
```

这些服务器策略需要安装 `BotRoundControl.dll`。当其 `bots_only: true` 时，以下功能保持关闭：

- 热身层，因此实际模式为 `None`：没有回合锁定、重生、竞技场、受管机器人人数，也没有危险事件和增援波次的覆盖；
- 溢出清理，因此尸体（SCP-049 复活、SCP-3114 伪装）和损坏的门会保留；
- 热身 Server-Specific Settings 菜单；
- WarmupSafezone 和 StatsBots，即使已安装也保持休眠；
- 仅统计人类的原生 `players` 标题改写，因此原生输出保持不变。

不会注册任何 Server-Specific Settings，因此 ServerKeybinds 保持空闲，其他插件的菜单不受影响。
机器人绝不会以 SCPSLBot 未创建的 dummy 为目标，并且在没有机器人时，运行时导航网格会停止重新扫描地图。

已保存的 `warmup_mode` 会保留，因此将 `bots_only` 切回 `false` 即可恢复。开关开启期间，
`bot_warmup` 会报告该状态并拒绝更改模式。`bot_server_status` 显示 `bots_only=`。
更改该开关后需重启服务器。

在仅机器人模式下，由你自己添加机器人：

- 设置 `normal_round_bot_count`（0 到 `max_bot_count`，默认 0），在每个普通回合开始前创建独立的旁观者机器人。
  它们的起始角色由原生角色分配决定；热身人数控制保持关闭。

- `bot_add` 生成 AI 机器人，最多 `max_bot_count` 个（默认 10）。在 SCPSLBot 的配置中设置上限，
  然后重启服务器。使用原生 RA force-class 可将其设为任意角色（包括 SCP），AI 会在新角色上接管。
- 机器人会在回合重启时被移除。
- 死亡的机器人是原生旁观者，因此原生 NTF/混沌分裂者增援波次可以让它们回来。
- 其他插件可以通过[插件 API](plugin-api.zh-CN.md)生成并指挥机器人。

## Standard 热身

需要 `bots_only: false`。

**竞技场与人数。** 竞技场内的人数决定受管机器人的数量：

- LCZ 内有人时，至少保留一个 SCP 机器人。
- HCZ/EZ 内有人时，至少保留两个人类机器人：在任何更高的配置数量之前，先各有一个基金会和一个混沌分裂者。
- 地表保持经典的按玩家系数计算的人数。
- 服务器没有玩家时，保持配置的基线人数。

由人数控制创建的机器人会持续与其角色和竞技场保持一致。`bot_add` 则创建独立的 AI 机器人：
RA 更改角色会保留，因为只有管理员运行 `bot_manage` 时，人数控制器才会接管它。

**竞技场进入与地表规则。**

- 地表和 LCZ 的放置使用游戏原生的 NTF Private 与 D 级人员出生点。
- 进入 HCZ/EZ 时会在不同的已生成房间之间轮换。它使用原生具名门注册表，以及与 RA `doortp` 相同的
  防碰撞解析器；如果没有可用的门目标，则回退到 SCP-939 的原生出生点。
- 地表 PvE 的受管混沌分裂者机器人使用其确切的原生混沌分裂者增援出生点。
- 真实玩家可以以设施警卫或任意 NTF 军衔留在地表。其他人类角色会被疏散到 HCZ/EZ，SCP 则被疏散到 LCZ，
  并向每位玩家发送本地化广播。
- 只有原生的 Gate A/Gate B 地表电梯门会被插件锁定。关闭热身后该锁定会被移除。

**重生。** 由回合持有的服务每隔 `respawn_scan_interval_seconds` 扫描一次参与且就绪的玩家：

- 只有精确的原生 `Spectator` 角色才有资格。
- 首次观察到的旁观者在 `spectator_respawn_delay_ms` 后重生。
- 从可游玩角色死亡的玩家在 `human_respawn_delay_ms` 后重生，并恢复之前的角色。
- 旁观者按其服务器持有的竞技场归属分配，而不是按旁观摄像机位置。
- 失败的原生分配会保持在计划中并重试，同时输出明确的日志。

真实玩家的原生出生保护只保留在确认死亡后的第一次可游玩重生上。SCPSLBot 会清除其驱动的每个机器人的原生出生保护。

**原生增援波次。** 原生增援波次（NTF/混沌分裂者主波次、小波次和强制波次）在 Standard 热身期间默认被禁用
（`disable_native_respawn_waves_in_warmup: true`）。单个玩家和机器人的重生照常进行。将该选项设为 `false`、
关闭热身或卸载 SCPSLBot 都会解除这一限制，且不会覆盖原生计时器或令牌数量。

**Tutorial。** 由管理员指派的 Tutorial 不在任何热身管理范围内。它保留原生出生和效果，不计入竞技场人数，
没有热身控制项，也不受安全区保护。

## 玩家控制项

Standard 热身启用期间，Server-Specific Settings（SSS）提供个性化控制项。该菜单只在 Standard 热身期间注册，
并跟随 `bot_warmup`。

- **`Respawn as` + `Apply`。** 下拉框列出所有已注册的原生游戏角色，但不包括 `None`、`Spectator`、`Destroyed`、
  `Overwatch`、`Filmmaker`、`CustomRole` 和 `Tutorial`。`Apply` 会执行经过重新验证的精确角色更改。
  在设施内更改角色时，玩家会保持原位。
- **`Request item` + `Grant`。** 下拉框列出完整的安全原生物品列表；当 `special_weapons.allow_player_requests`
  开启时，还包括[特殊武器](special-weapons.zh-CN.md)。`Grant` 会重新检查完整 UserId 的冷却，以及每条命/每回合的限制，
  然后才发放一次。
- **`Teleport room` + `Apply`。**
  - 下拉框从原生 RA 具名门注册表中暂存一个已生成的房间。
  - Apply 会用与 RA `doortp` 相同的防碰撞计算重新解析门标签。
  - 对所有角色都隐藏地表目的地。Apply 会重新检查解析出的区域，因此过期或伪造的选择无法绕过这一限制。
- **`Arena preset` + `Apply`。** 仅将该玩家移动到地表 PvE、HCZ/EZ PvPvE 或 LCZ SCP，并应用该竞技场的默认角色。
  对存活玩家选择当前所在竞技场不执行任何操作，对旁观者则会使其重生。只有在验证过确切角色和目的地之后，
  真正的切换才会提交，否则会回滚。

暂存与刷新的行为：

- 打开或刷新 SSS 不会执行任何操作。下拉框只暂存服务器端的选择；由明确的按钮来执行。
- 保留的选择在执行后仍保持暂存，因此再次按下按钮会重新验证并重复执行。
- 暂存的选择使用绑定到 PlayerId、完整 UserId 和操作类型的稳定 ID。每种操作类型都有自己的单调递增的每用户冷却，
  因此一种操作绝不会延迟另一种。
- 个性化刷新会生成指纹、定向发送，以 500 ms 防抖，间隔至少 2 秒，且每位玩家每分钟最多六次。

调试、机器人诊断和导航编辑工具绝不会发送到玩家 SSS；它们只保留在 Remote Admin 中。StatsBots 增加了显示开关和
仅限已解锁称号的选择器，并以 `warmuptitle [list|none|<titleId>]` 作为玩家控制台的后备命令。

## 溢出清理

`enable_overflow_cleanup`（需 `bots_only: false`）按配置的间隔检查散落的拾取物。当数量比回合基线增加超过
`cleanup_item_threshold` 时，它会执行以下操作，然后记录新的基线：

- 运行游戏原生的物品、尸体、血迹和弹孔清理；
- 对所有可修复的门运行 `repair **`。

## 配套插件

- [WarmupSafezone](../WarmupSafezone/README.zh-CN.md)：地表、SCP-914 和 D 级人员牢房安全区。
- [StatsBots](../StatsBots/README.zh-CN.md)：击杀机器人统计、技术评分、称号和 HUD。

热身服务器推荐的原生设置：

```yaml
auto_warhead_start_minutes: 0
dms_enabled: false
stamina_balance_use: 0
spawn_protect_enabled: true
```
