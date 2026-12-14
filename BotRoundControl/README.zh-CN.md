# BotRoundControl

[English](README.md) | 简体中文

机器人服务器的管理插件。将 `BotRoundControl.dll` 与 `SCPSLBot.dll`、
`SCPSLBot.Components.dll` 和主线版 `ServerKeybinds.dll` 一同安装到该端口的插件文件夹中。
SCPSLBot 负责 AI 和导航。BotRoundControl 负责回合策略、玩家重生、
热身竞技场与人数、SSS 控制、溢出清理和决斗。

管理设置位于 `LabAPI/configs/<port>/BotRoundControl/config.yml`。
该文件中的 `bots_only` 设置为 true 时会禁用管理功能；默认为 false。
AI/导航设置仍保留在 SCPSLBot 的配置中。见[热身](../docs/warmup.zh-CN.md)。

Standard 热身会暂停原生的万圣节月亮控制器。当
`disable_warhead_in_warmup: true`（默认）时，玩家、管理员和自动触发都无法启动核弹和 DMS。
进入热身会取消已有的倒计时，包括其最后十秒。离开热身后，原生的月亮、核弹和 DMS 行为恢复。

管理员用 RA `special_weapon` 发放[特殊武器](../docs/special-weapons.zh-CN.md)。
`special_weapons.allow_player_requests` 还会把它们列入物品菜单；默认为 `false`。

在 Standard 热身期间，区域菜单列出地表、HCZ/EZ、LCZ 和 **Duel / 1v1**。
选择一个区域并点击应用。`.duel` / `.1v1` 也会进入受保护的观战台。
内置竞技场使用所提供模型中的原生 toy，位于地表上方 180 米；
`duel.surface_height_offset` 控制该偏移（100–400 米）。

每个未配对的观战者都可以在名字上按 E 选择对手，需要的话也可以选择所有人，
然后选择 **Send invitations**。选择归每个观战者各自所有；HUD 会显示已选的 ID。
分页覆盖所有符合条件的玩家列表。`.duel <player IDs>` 直接发送邀请。
邀请以广播形式发送。第一个输入 `.accept`、`.yes`、`.y` 或 `.duelaccept` 的受邀玩家会形成配对；
之后对该邀请的接受会被拒绝。
可选的发送者 ID 用来明确指定邀请：`.accept <inviter ID>`。
未指定 ID 时，最早的普通邀请优先于收到的观战者请求。
Tutorial、Overwatch、SCP-079、NPC 和未认证的客户端不在其内。

已接受的配对进入先到先得的队列。每次只有一对战斗；比赛结束后，下一对自动进入。
等待的玩家留在观战台上，他们的 HUD 会显示其对手、排在前面的组数、当前比赛和接下来的配对。
未配对的玩家可以在比赛期间继续发出邀请。接受一份邀请会取消双方玩家的其他邀请和请求。
离开、断线、死亡或外部角色变更会取消已排队的配对，并让其剩下的玩家可以重新邀请。

玩家以 NTF 和混沌分裂者的身份、使用相同的 E11 步枪、100 生命值和 180 发备弹战斗。
倒计时三秒后开始造成伤害。决斗和观战期间，角色和物品栏变更被锁定；进入时会重置玩家的装备。
死亡、离开、离开竞技场或超时都会结束决斗。默认情况下，双方战斗者都会回到受保护的观战台；
失败者在那里重生。他们可以再次邀请，加入新的配对。
`.leave` 会以其普通装备返回地表，并放弃正在进行的决斗。

设置 `duel.keep_winner_in_arena: true` 即为山丘之王模式。观战者用 `.challenge` 加入
个人的先进先出队列；前两名参与者开启一个空竞技场。胜者留场，
并自动与下一位挑战者战斗，败者回到观战台。落败的胜者
由存活的挑战者取代。双方战斗者每场比赛都会获得全新的生命值和装备。
没有幸存者时（例如超时），队列中接下来的两名玩家开启下一场比赛。
已接受的邀请会按该顺序分别让邀请者和第一个接受者入队；留场的
胜者保留其位置。离开只会取消该玩家自己的队列条目。默认为 `false`，
即保持约定好的配对不变，并在每场比赛后让双方玩家都返回。

`.spectate`、`.view` 和 `.watch` 切换受保护的观战台，比赛间隙也可使用。
多名玩家可以一起观战，无论竞技场有人还是空闲。
观察者不能射击，也无法影响比赛。重复任一观战别名即可返回地表。
在配对模式下，观战者还可以向竞技场上的存活玩家发送 `.challenge [arena player ID]`。
竞技场上只有一名玩家时，ID 为可选；战斗期间则选择任一战斗者的 ID。
接收者使用 `.accept [viewer ID]` 接受请求（未指定 ID 时接受最早的请求）。
战斗期间发出的请求会等待其结束，之后在 `duel.invitation_seconds` 后过期。
死亡、断线或离开会取消该玩家的请求。通过任一邀请途径接受后，
都会在同一队列中形成配对，并清除相互竞争的邀请和请求。
`duel.invitation_seconds` 限定邀请的时限，`duel.lobby_seconds` 限定未发出的对手选择的时限，
`duel.match_seconds` 限定战斗的时限。
RA `duel_status` 会报告就绪状态、活跃玩家、留场胜者以及配对或个人队列；
`bot_server_status` 会报告受管理的人数。
SCPSLBot 的 `bot_status` 会报告 AI/导航，无需管理功能。

用 `dotnet build BotRoundControl.csproj -c Release -p:DeployToLocalServer=false` 在本地构建。
任务工作树可以传入 `ServerKeybindsProject`、`HsmAdapterProject`、`CustomItemsSource` 和
`SL_REFERENCES`。
已提交的离线演练位于 [tests](tests/)（英文）；请使用维护中的离线主机运行器。
