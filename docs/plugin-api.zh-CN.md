# 插件 API

[English](plugin-api.md) | 简体中文

其他插件可以直接驱动机器人：

```csharp
using MapGeneration;
using PlayerRoles;
using SCPSLBot.AI;
using SCPSLBot.Api;

ReferenceHub bot = BotOrders.SpawnBot("Guard Bot", RoleTypeId.FacilityGuard);
bool accepted = BotOrders.MoveToRoom(bot, RoomName.HczArmory);   // 或 MoveTo(bot, worldPosition)
BotOrders.TryGetStatus(bot, out BotOrderStatus status);          // CurrentOrder, IsActive, FailureReason
BotOrders.Stop(bot);
BotOrders.DespawnBot(bot);

bool isBot = ManagedBotIdentity.IsManaged(player); // SCPSLBot 当前驱动的 dummy 为 true
bool botsOnly = BotsOnlyMode.IsEnabled;            // 已配置的 bots_only 开关
```

## 指令

- 带有指令的机器人只行走不战斗：指令结束前，它会忽略敌人和伤害。
- 每个指令结束后机器人都处于被动状态。在 `Completed`、`Stopped` 或失败之后，机器人原地待命，
  不会战斗，也不会回到正常 AI；下达新指令后它才会再次移动。
- 在收到第一个指令之前，机器人运行正常 AI 并攻击敌人。要让机器人从一开始就保持被动，
  请在与 `SpawnBot` 相同的 tick 内对其下达指令，或调用 `Stop`。
- 被拒绝的指令返回 `false`，使机器人保持被动，并记录 `FailureReason`。
- 对尚未生成的机器人调用 `MoveToRoom` 会返回 `true`，并在其生成时解析。
  从那时起的失败请通过 `TryGetStatus` 检查。
- `MoveToRoom` 会前往该房间内机器人可到达的最近点，这可能是它打不开的门的近侧。
  机器人只会规划穿过其角色或所携带钥匙卡能打开的门。
- `MoveTo` 到机器人无法到达的点，会在开始移动后不久以 `FailedNoPath` 失败。
- `MoveToRoom` 需要房间具备导航。在默认的 `Runtime` 后端上，这需要
  [已打补丁的服务器资源](navigation.zh-CN.md#选择后端)；否则请使用 `Authored`。
- 在运行时导航下，`MoveTo` 接受地面点或角色的原生站立根位置。
