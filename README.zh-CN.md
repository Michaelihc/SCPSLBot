# SCPSLBot：SCP: Secret Laboratory 的 AI 玩家

[English](README.md) | 简体中文

[![Latest release](https://img.shields.io/github/v/release/Michaelihc/SCPSLBot?label=release)](https://github.com/Michaelihc/SCPSLBot/releases/latest)
![LabAPI](https://img.shields.io/badge/LabAPI-net48-blue)

SCPSLBot 为 SCP: Secret Laboratory 专用服务器填充由 AI 控制的玩家。每个机器人都是原生 dummy，插件通过与真实玩家相同的系统驱动它：在设施中行走、开门、乘坐电梯、瞄准、射击、换弹，以及使用 SCP 技能。机器人可以扮演任何人类角色，以及除 SCP-079 以外的所有 SCP。

SCPSLBot 是 Antons Repins（[@repkins](https://github.com/repkins)）的 [repkins/scpsl-bot-plugin](https://github.com/repkins/scpsl-bot-plugin) 的分支，他创建了本项目所基于的机器人框架。见[致谢](#致谢)。

![混沌分裂者与九尾狐机器人在地表交火](docs/media/surface-firefight.webp)

**[下载最新版本](https://github.com/Michaelihc/SCPSLBot/releases/latest)**。

## 机器人能做什么

### SCP

<table>
<tr>
<td width="50%"><img src="docs/media/scp173.webp" alt="SCP-173 机器人攻击警卫和科学家"><br>
<b>SCP-173</b>：只在没人注视时向目标闪烁并扭断脖子。近距离会放下污秽（Tantrum），长距离追击时使用 Breakneck Speeds。</td>
<td width="50%"><img src="docs/media/scp096.webp" alt="SCP-096 机器人暴怒，第一人称视角"><br>
<b>SCP-096</b>：看到第一个敌人即进入暴怒，沿直线走廊冲锋，撬开大门并撕碎目标。</td>
</tr>
<tr>
<td><img src="docs/media/scp049.webp" alt="SCP-049 机器人对警卫使用 Sense"><br>
<b>SCP-049</b>：对目标使用 Sense 和 Doctor's Call，靠近击杀，并将新鲜尸体复活为 SCP-049-2。</td>
<td><img src="docs/media/scp049-2.webp" alt="SCP-049-2 机器人攻击士兵"><br>
<b>SCP-049-2</b>：追猎并抓击人类，吞食尸体回血。</td>
</tr>
<tr>
<td><img src="docs/media/scp106.webp" alt="SCP-106 机器人逼近猎物"><br>
<b>SCP-106</b>：穿门而过，潜入地下以拉近距离，用 Hunter's Atlas 抵达远处的猎物，并把被腐蚀的受害者拖进口袋维度。</td>
<td><img src="docs/media/scp939.webp" alt="SCP-939 机器人撕咬科学家"><br>
<b>SCP-939</b>：埋伏在门后，扑向任何穿门而来的人；有时会在埋伏前先准备失忆云雾，追击时一路抓击。</td>
</tr>
<tr>
<td><img src="docs/media/scp3114.webp" alt="SCP-3114 机器人攻击科学家"><br>
<b>SCP-3114</b>：从新鲜尸体上窃取伪装，伪装着走近人类，然后现形进行勒杀和掌击。</td>
<td>不支持 <b>SCP-079</b>：它没有可供机器人驱动的身体。</td>
</tr>
</table>

<sub>以上为发布版本在真实客户端中录制的片段，使用运行时导航和最高难度。为了让每段录像完整播放，SCP 机器人设置为无敌。</sub>

### 人类

- **武装人员战斗，平民优先求生。** 机器人按阵营选择目标：基金会与混沌分裂者和 D 级人员为敌，SCP 与所有人为敌，所有人都与 Tutorial 为敌。机器人使用手中的枪械射击，弹匣打空时换弹，中距离横向走位，被近身时后撤。只有 Standard 热身模式会给手无寸铁的机器人发放 COM-15。在普通回合中，D 级人员和科学家即使持有武器，也会逃离已发现的 SCP；没有武器的人类会逃离 SCP 和持枪敌人。
- **人类会拾取并使用物品。** 他们会拾取枪械、自己枪械的弹药、更好的护甲、医疗物品、手雷，以及能增加权限的钥匙卡，拾取时遵循原生搜索时间和背包上限。脱离危险后会使用医疗包、SCP-500、止痛药或肾上腺素回血，并装备相应钥匙卡来打开钥匙卡门和储物柜。
- **D 级人员和科学家会尝试逃离。** 他们会在地面、储物柜和房间里搜寻钥匙卡，在 SCP-914 中升级钥匙卡，并穿过钥匙卡门和电梯向出口推进。
- **其他人会探索。** 钥匙卡权限允许时，人类会探索自己所在的区域及相邻区域；SCP 则在整个设施内游荡，优先前往最近没有去过的房间。
- **口袋维度。** 被 SCP-106 抓住的人类会冲向传送点，并且和玩家一样，无法分辨哪个是出口、哪个是死路。
- **四档难度。** `bot_difficulty easy|normal|hard|hardest` 调整射速、瞄准、横向走位、机器人追击丢失目标的时长，以及 SCP-096 的暴怒。

![地表上的九尾狐机器人小队](docs/media/ntf-squad.jpg)

### 导航

- 每个地图种子都会在服务器上根据真实碰撞几何烘焙导航网格（navmesh）。门、管理员 toy 和其他几何体的变化会增量重建。
- 寻路会考虑钥匙卡：D 级人员绝不会规划穿过其背包打不开的门，而持有正确钥匙卡的科学家则会。
- 所有移动（探索、目标、追击、命令）都会跨区域规划并执行穿越：机器人用正确的钥匙卡开门、乘坐电梯（位于地表、要进入设施的机器人会先走到 Gate 电梯）、爬楼梯，并在无门连接处跳过杂物。
- 卡住时按逐级升级的步骤恢复：轻推、跳跃、后退、重新规划，然后在 45 秒内避开该穿越点。
- 由静态管理员 toy 搭建的自定义地图可以加入导航网格（`nav rebuild <center> <size>`）。

工作原理、资源补丁和预制（Authored）后备方案：[docs/navigation.zh-CN.md](docs/navigation.zh-CN.md)。

![机器人在地表交战](docs/media/surface-skirmish.jpg)

## 可选功能

独立的 [BotRoundControl](BotRoundControl/README.zh-CN.md) 插件负责热身服务器管理、玩家 SSS 菜单和决斗。仅安装 SCPSLBot 时，只会在普通回合中运行普通 AI 机器人。安装 `BotRoundControl.dll` 并配置 `LabAPI/configs/<port>/BotRoundControl/config.yml` 即可开启以下功能，每项功能再由各自的设置控制。

| 功能 | 内容 | 对应设置（需 `bots_only: false`） |
|---|---|---|
| **Standard 热身** | 回合永不结束，所有人都会重生。玩家有三个竞技场，各有独立的机器人数量：地表 PvE、HCZ/EZ PvPvE 和 LCZ SCP。玩家菜单可选择以任意角色重生、申请物品、传送到房间以及切换竞技场。核弹、净化、缴械、SCP-207 掉血和原生增援波次均被禁用。 | `warmup_mode: Standard`（默认）或 `None`；RA `bot_warmup standard\|none` |
| **决斗 / 1v1** | 在一个高台竞技场中提供受保护的观战、独立邀请、配对先进先出队列以及可配置的胜者留场。 | BotRoundControl 中的 `duel.enabled: true`；`.duel`、`.accept`、`.spectate` |
| **WarmupSafezone** | 在地表出口、SCP-914 和 D 级人员牢房设置无伤害安全区。安全区内任何人都不会造成或受到伤害，不能投掷手雷和 SCP 物品，并显示场景内的边界和标牌。地表还有防蹲点机制。 | 安装 `WarmupSafezone.dll`；用 `enabled` 开关 |
| **StatsBots** | 记录玩家击杀机器人的数据、带衰减的战斗技术评分、可解锁的称号和个人资料 HUD。需要 [StatsSystem](https://github.com/MedveMarci/StatsSystem) 2.2。 | 安装 `StatsBots.dll` |
| **溢出清理** | 散落物品堆积过多时，运行原生物品/尸体/贴花清理并修复门。 | `enable_overflow_cleanup`（默认 `true`） |
| **无限弹药** | 换弹时补充备弹，交火永远不会断弹。第三方插件：[LabAPI_InfiniteAmmo](https://github.com/TASA-Ed/LabAPI_InfiniteAmmo)；不受 `bots_only` 控制。 | 安装该 DLL |

<table>
<tr>
<td width="50%"><img src="docs/media/safezone-cells.jpg" alt="D 级人员牢房安全区边界和标牌"><br>
WarmupSafezone：D 级人员牢房的边界和标牌。</td>
<td width="50%"><img src="docs/media/safezone-914-blocked.webp" alt="在 SCP-914 安全区内开枪被拦截"><br>
在 SCP-914 安全区内开枪会被拦截。</td>
</tr>
</table>

### `bots_only` 总开关

```yaml
# LabAPI/configs/<port>/BotRoundControl/config.yml
bots_only: false  # 启用管理功能；true 会关闭本插件的服务器功能
```

开启该开关时，SCPSLBot 只运行机器人：上述功能全部不生效，原生 `players` 输出和其他插件的 Server-Specific Settings 菜单保持不变，机器人也会忽略不是由它创建的 dummy。用 `bot_add` 添加机器人，并用原生 RA force-class 将其设为任意角色（包括 SCP）。修改管理设置后需重启服务器。详情见 [BotRoundControl](BotRoundControl/README.zh-CN.md)。

## 安装

1. 从[最新版本](https://github.com/Michaelihc/SCPSLBot/releases/latest)下载 `SCPSLBot-<version>.zip`。
2. 将压缩包内的文件夹复制到对应服务器端口的 LabAPI 目录中：

   | 压缩包内 | 复制到 |
   |---|---|
   | `plugins/`（`SCPSLBot.dll`、`SCPSLBot.Components.dll`、`HsmAdapter.dll`） | `LabAPI/plugins/<port>/` |
   | `dependencies/`（`0Harmony.dll`） | `LabAPI/dependencies/<port>/` |
   | `optional/plugins/`（`BotRoundControl.dll`、`ServerKeybinds.dll`、`WarmupSafezone.dll`、`StatsBots.dll`） | `LabAPI/plugins/<port>/`，仅在需要服务器管理功能时安装 |

3. 安装 [HintServiceMeow](https://github.com/MeowServer/HintServiceMeow) 以显示屏幕文字。StatsBots 还需要 [StatsSystem](https://github.com/MedveMarci/StatsSystem) 2.2。
4. 选择导航后端：要么每次游戏更新后对服务器资源打一次补丁以使用默认的 `Runtime` 后端，要么设置 `navigation.backend: Authored`。见 [docs/navigation.zh-CN.md](docs/navigation.zh-CN.md)。
5. 启动服务器，用 `bot_status` 查看是否就绪。

每个端口只能安装一个 `ServerKeybinds.dll`，且不要放在 `dependencies/global` 下。它会保留其他插件的 Server-Specific Settings，只在热身控制或 StatsBots 启用时修改菜单。`HsmAdapter` 和 `ServerKeybinds` 已开源，见 [sl-plugins-cement/HsmAdapter](https://github.com/sl-plugins-cement/HsmAdapter) 和 [sl-plugins-cement/serverkeybinds](https://github.com/sl-plugins-cement/serverkeybinds)。

## 快速上手

| 目标 | 命令（Remote Admin） |
|---|---|
| 生成一个 AI 机器人 | `bot_add` |
| 在普通回合中自动添加机器人 | 关闭热身，设置 `normal_round_bot_count: 3`，然后重启 |
| 将其设为 SCP 或其他任意角色 | 对机器人使用原生 force-class |
| 调整机器人水平 | `bot_difficulty easy\|normal\|hard\|hardest` |
| 开启热身功能 | 在配置中设置 `bots_only: false` 并重启 |
| 切换热身模式（需 `bots_only: false`） | `bot_warmup none\|standard` |
| 检查运行状况和导航 | `bot_status`、`bot_health`、`nav status` |

## 文档

- [热身功能](docs/warmup.zh-CN.md)：`bots_only` 开关、竞技场、重生和玩家菜单
- [导航](docs/navigation.zh-CN.md)：后端、资源补丁工具、自定义地图和诊断
- [Remote Admin 命令](docs/commands.zh-CN.md)
- [配置](docs/configuration.zh-CN.md)
- [插件 API](docs/plugin-api.zh-CN.md)：供其他插件生成和指挥机器人
- [构建与验证](docs/development.zh-CN.md)
- [更新日志](CHANGELOG.md)（英文）

## 已知限制

- SCP-079 没有机器人 AI。
- SCP-939 不会使用模仿（mimicry）。
- 机器人不会投掷手雷，也不会铐人。
- 使用 `navigation.backend: Authored` 时，在某些地图种子上，机器人可能会在内置导航网格经过的杂物或楼梯转角处卡住一分钟甚至更久。
- 在 Standard 热身期间，地表上的机器人会原地驻守，直到发现目标。
- 不要与本套件一起安装旧版 `WarmupPlayerPanel` 或 `ScpslPluginStarter.dll`。

## 致谢

SCPSLBot 是 **Antons Repins（[@repkins](https://github.com/repkins)）** 的 **[repkins/scpsl-bot-plugin](https://github.com/repkins/scpsl-bot-plugin)** 的分支，他于 2023 年创建了该项目，并编写了本项目所依赖的全部基础：

- 由 dummy 驱动的机器人运行时；
- 目标导向的 AI 思维（信念、目标和行动）以及机器人感知；
- 移动和最初的导航网格寻路，以及配套的游戏内导航网格编辑器；
- 最早的战斗、开门、电梯和物品行为。

本仓库历史中的大部分提交都出自他手。

本分支在此基础上增加了热身层、运行时导航、SCP 战斗策略、WarmupSafezone、StatsBots，以及后续的 AI 和稳定性改进。

SCPSLBot 使用或配合以下项目：

- Andreas Pardeike 的 [Harmony](https://github.com/pardeike/Harmony)（MIT），用于运行时补丁。`0Harmony.dll` 随发布包一同分发并附带其许可证。
- nesrak1 的 [AssetsTools.NET](https://github.com/nesrak1/AssetsTools.NET)（MIT），由 NavMeshAssetPatcher 工具使用。
- MeowServer 的 [HintServiceMeow](https://github.com/MeowServer/HintServiceMeow)（MIT），用于屏幕文字。
- MedveMarci 的 [StatsSystem](https://github.com/MedveMarci/StatsSystem)，StatsBots 使用的玩家统计数据存储。
- TASA-Ed Studio 的 [LabAPI_InfiniteAmmo](https://github.com/TASA-Ed/LabAPI_InfiniteAmmo)（Apache-2.0），推荐用于热身弹药。
- Northwood Studios 的 [LabAPI](https://github.com/northwood-studios/LabAPI) 和 SCP: Secret Laboratory。
