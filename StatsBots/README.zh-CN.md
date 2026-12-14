# StatsBots

[English](README.md) | 简体中文

StatsBots 是 SCPSLBot 热身模式面向玩家的配套插件。它把托管机器人的击杀/死亡记录到现有的 StatsSystem `player_stats` 存储中，渲染本地化的三段式 HSM 状态卡，通过 ServerKeybinds 提供“仅含已解锁称号”的选择器，并安排简短的原生新手引导/社区广播，且不会清除其他人的队列。

## 安装

以 `Release|x64` 构建 `StatsBots.csproj`，并将 `StatsBots.dll` 安装为 LabAPI 插件。HsmAdapter 项目是源码构建引用（从其他检出构建时使用 `-p:HsmAdapterProject=<path>`）；其他集成均为延迟绑定。预期的服务器包包含：

- `SCPSLBot.dll`，提供 `SCPSLBot.Api.ManagedBotIdentity`；
- 兼容 2.2 的 `StatsSystem.dll`，使用其默认的 `player_stats` 存储；
- 用于 HUD 的 `HintServiceMeow.dll`（缺少 HSM 时静默失效，绝不回退到共享的原生提示通道）；
- 一份匹配的 `HsmAdapter.dll`，用于提示的归属与过期；
- 由 metarepo 的 `ServerKeybinds` 项目构建的主线 `ServerKeybinds.dll`（提供 `AddDropdownForPlayer`）；每个端口恰好一份。

StatsSystem 必须正常配置其 lane/state 环境。StatsBots 绝不会打开或复制 StatsSystem 的文件。

## 计分与身份

- 真实的已认证玩家 → 托管 SCPSLBot：`Warmup.BotKills +1`，`Warmup.Score + score_per_bot_kill`（默认 10），当前连杀 +1；适当时更新最佳连杀。
- 托管 SCPSLBot → 真实的已认证玩家：`Warmup.BotDeaths +1`，当前连杀归零。
- 机器人 → 机器人、真人 → 真人、世界、自杀以及同阵营/同队伍击杀：不记录热身积分。

只有完整的已认证 UserId（`account@provider`）可以持久化。`ID_Dummy` 始终被拒绝。只有当 SCPSLBot 公开的身份契约表明 SCPSLBot 当前拥有某个 dummy 时，它才算机器人；仅凭 `Player.IsDummy` 绝不构成归属。共享同一原生伤害处理器标识的重复回调，会在配置的 1.5 秒窗口内被抑制。

默认存储中保留的键为：

`Warmup.BotKills`、`Warmup.BotDeaths`、`Warmup.Score`、`Warmup.CurrentStreak`、`Warmup.BestStreak`、`Warmup.TagUnlocked.<id>` 和 `Warmup.SelectedTagCode`。

## 技术评分

除了积分段位，StatsBots 还维护一项战斗技术评分，只对与托管机器人的交战进行采样：

- 输入为枪械命中率（命中射击 / 射击）、击杀占比（击杀 /（击杀 + 死亡））和每交战分钟的枪械击杀数，由 `skill_rating` 配置加权。粒子干扰器、MicroHID、手雷及其他非枪械击杀不算评分击杀。
- 交战时间只在相隔不超过 `combat_window_seconds` 的机器人交互（枪械命中机器人、被机器人伤害、击杀或死亡）之间累计。未命中的射击只有在该窗口内发生机器人交互时才计入，因此挂机、待在安全区和乱射都不会拉低评分。任何玩家之间的伤害都会暂停采样一个窗口；SCP 角色不采样。
- 总量以 `Warmup.Skill.*` 计数器保存，并按可配置的半衰期（默认 7 天）衰减。评分 = 1000 × 技术 × 置信度，其中置信度随衰减后的击杀加死亡数增长，因此回归玩家能很快重建评分，长期不活跃的玩家会逐渐变为未定级。
- `statsbots status` 会报告长期技术评分的各项构成、配置的定级要求以及未保存的射击数。

## 热身赛季天梯

HUD 和玩家控制台 `.warmuprank` 会先显示赛季定级进度，然后是段位和显示的评分。`.warmuptop` 列出十位名次最高的已定级玩家（包括离线玩家），并列者共享名次。管理员可使用 `statsbots rank <fullUserId>` 和 `statsbots top`。

每个赛季从空样本开始。定级需要 100 次加权射击以及 15 次加权的击杀加死亡。样本的半衰期为七天。赛季使用 35% 命中率、35% 击杀占比、30% 击杀速率，以及 40 次事件的置信度刻度。Bronze 从 0 开始，Silver 从 800，Gold 从 1,100，Platinum 从 1,400，Diamond 从 1,750，Master 从 2,050。榜单在技术评分刷新时（默认 30 秒）以及玩家离开时更新。HUD 包含尚未结算的战斗。

提高 `skill_rating.season_number` 并重载插件即可结束当前赛季。StatsBots 会把最终排名保存到对应端口的 `StatsBots/seasons/season-<number>.json`，并开始新的定级。更新或重启服务器时请保留相邻的 `current.json`。

## HUD、称号与设置

HSM 档案只拥有以下稳定条目。每个条目仍使用 HSM 的 `Center` 对齐，但通过 X `-800` 加上透明尾部，把可见文字放入左侧安全区，而不使用被禁用的 HSM 左对齐模式：

- `statsbots.warmup.flash`：约 Y 735，字号 26；
- `statsbots.warmup.hero`：约 Y 780，字号 23，最多两行缩写；
- `statsbots.warmup.footer`：约 Y 850，字号 22。

提供方加载中或失败时显示为 `LOADING`/`UNAVAILABLE`；StatsBots 绝不会用未经验证的零值代替。配置的称号/段位标签会经过富文本转义。StatsBots 不会更改显示名称、原生徽章、权限组、PlayerBadge 或 AdditionalNameTags。

Server-Specific Settings 的 `Display` 区块使用基准 ID `1131000`。其中包含一个个性化的常规/不可滚动的已解锁称号下拉菜单，以及用于热身 HUD、热身称号、战斗提示、新手提示和 QQ 社区提示行的原生双按钮设置。ServerKeybinds 会抑制获取回调，校验确切发送的模型/代数，并对每名玩家的刷新进行限速。StatsBots 在执行时会再次检查解锁状态。若缺少 ServerKeybinds，请在玩家控制台使用 `warmuptitle list` 和 `warmuptitle <id|none>`。

玩家控制台的称号回复按玩家本地化。RA 命令名和回复则有意保持稳定的英文，以便脚本和管理员手册使用。

## 原生广播

- 社区：在加入时、回合开始时以及每 300 秒显示 12 秒。
- 新手设置：每个会话一次，在加入后 20 秒到期，且仅在已验证的 `TotalPlayTime + 当前会话 < 3600 秒` 时发送。
- 新手提示：在仍低于已验证界限期间，每 120 秒发送一条 8 秒的本地化提示；轮换不会立即重复。

每次发送均使用 `shouldClearPrevious: false`。每名玩家只有一个有界的状态机，仅保存到期标记/时间戳，把较低优先级的工作移到下一个空闲时段，并在玩家离开/停用时清理自身状态。未知的游玩时间绝不会触发新手消息。确切的默认英文设置文本以及 QQ 号码/复制文案是审计值；对应的中文文案和提示目录可配置/本地化。

## 管理命令

RA 命令默认需要 `statsbots.manage`，并接受确切的完整 UserId，包括离线的已缓存/可水合记录：

```text
statsbots status <fullUserId>
statsbots grant <fullUserId> <titleId>
statsbots revoke <fullUserId> <titleId>
```

Grant 存储 `1`；revoke 存储 `-1`，因此即使积分本可解锁该称号，revoke 依然有效，且具有幂等性。缺失的键（`0`）使用配置的最低积分规则。已被移除的已选代码会报告为 `removed-code:<n>`，不会被悄悄映射到其他称号。

未缓存的离线 MySQL 记录会在工作线程上水合，因此 RA 查询不会阻塞 Unity 游戏线程。第一次命令会回复 `loading`；水合完成后重试即可。读取等待期间不会创建空白记录。

## 重要的默认值与限制

审计规定了行为，但没有规定分数、段位阈值或称号目录。因此默认值是明确的配置，而不是隐藏的常量：每次击杀机器人 10 分；段位阈值为 0/100/500/1500/5000/15000/40000；称号阈值为 0/100/500/1500/5000/15000/40000。可在生成的 StatsBots 配置中编辑。

LabAPI 目前没有提供经过认证的客户端语言值。`language: ""` 时，StatsBots 会尝试使用未来公开的 `ClientLanguage`/`Language` 封装属性，否则回退为中文；`cn` 和 `en` 强制使用其中一种语言。静态的双按钮 SSS 说明文字同样基于此原因使用强制语言或中文回退。

缩写后的左侧布局通过了已登记的物品轮盘、公告/状态条、观察者、等待玩家和出生闪屏的碰撞检查（英文/中文）。静态渲染结果记录于 `tests/ui/20260830-results.md`；上线后仍需确认 TextMeshPro 的实际渲染。

StatsSystem 没有公开的水合完成/健康回执，写入调用也返回 `void`。StatsBots 把早期的计分事件放入每用户最多 64 条、全局最多 512 条的有界队列。默认 5 秒宽限后，它会先在工作线程上完成水合检查，再初始化确实缺失的记录，但无法把上游契约变成逐次写入的持久化保证。提供方的错误保持可见；请部署数据库/文件快照并监控 StatsSystem 日志。
