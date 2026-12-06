# Plugin API

Other plugins can drive bots directly:

```csharp
using MapGeneration;
using PlayerRoles;
using SCPSLBot.AI;
using SCPSLBot.Api;

ReferenceHub bot = BotOrders.SpawnBot("Guard Bot", RoleTypeId.FacilityGuard);
bool accepted = BotOrders.MoveToRoom(bot, RoomName.HczArmory);   // or MoveTo(bot, worldPosition)
BotOrders.TryGetStatus(bot, out BotOrderStatus status);          // CurrentOrder, IsActive, FailureReason
BotOrders.Stop(bot);
BotOrders.DespawnBot(bot);

bool isBot = ManagedBotIdentity.IsManaged(player); // true for dummies SCPSLBot currently drives
bool botsOnly = BotsOnlyMode.IsEnabled;            // the configured bots_only switch
```

## Orders

- A bot with an order walks without fighting: it ignores enemies and damage until the order ends.
- Every order ends passive. After `Completed`, `Stopped` or a failure the bot holds position and
  does not fight or return to its normal AI; a new order moves it again.
- Until its first order a bot runs its normal AI and attacks enemies. To keep a bot passive from
  the start, order it, or call `Stop`, in the same tick as `SpawnBot`.
- A rejected order returns `false`, leaves the bot passive and records `FailureReason`.
- `MoveToRoom` on a bot that has not spawned yet returns `true` and is resolved when it spawns.
  Check `TryGetStatus` for a failure from that point on.
- `MoveToRoom` goes to the nearest point of the room the bot can reach, which can be the near side
  of a door it cannot open. Bots only plan through doors their role or carried keycards open.
- `MoveTo` to a point the bot cannot reach fails with `FailedNoPath` shortly after it starts moving.
- A room needs navigation for `MoveToRoom`. On the default `Runtime` backend that takes the
  [patched server assets](navigation.md#choosing-a-backend); otherwise use `Authored`.
- On runtime navigation, `MoveTo` accepts either a floor point or the actor's native standing-root
  position.

## Directing combat

These shape a bot's own combat AI instead of replacing it. The bot still picks targets, aims,
strafes, reloads and chases by itself, so it keeps fighting like a player.

```csharp
BotOrders.Engage(bot, post, leash: 6f, facing: lookPoint); // fight from a post
BotOrders.SetPreferredTarget(bot, enemy);                   // fight this enemy first; null clears
BotOrders.UseItem(bot, itemSerial, seconds: 1.5f);          // take an item out mid-fight
BotOrders.AimAt(bot, point, seconds: 0.8f);                  // or AimAt(bot, otherHub, seconds)
BotOrders.EndItemUse(bot);                                   // hands back to the firearm
BotOrders.TryGetCombatTarget(bot, out var fighting);         // whom it is fighting now (read-only)
BotOrders.Disengage(bot);
```

- `Engage` ends any order and is not passive. In combat the bot moves as usual but chases only to
  the edge of a `leash`-metre circle around `post`, and strafing that drifts past it bends back.
  With no target it walks to the post and looks toward `facing`. A new order, `Disengage`, a role
  change or despawn ends it.
- `SetPreferredTarget` makes the bot fight that player whenever they are hostile, within combat
  range and in sight, ahead of nearer enemies. Otherwise targeting is unchanged. It clears when
  the target dies. Hostility (`BotServerPolicy.CanFight`) still applies.
- `UseItem` selects a carried item and holds the hands for up to `seconds`. During that time the
  bot keeps moving and tracking its target but does not fire or re-equip its firearm. Using the
  item (a native action, another plugin's ability) is the caller's job. It returns false if the
  item is not carried or the hands are busy (a keycard at a door).
- `AimAt` turns the view toward a point, or a player's body as it moves, for `seconds` at the bot's
  normal turn rate. It wins over combat and navigation looks, not over movement.
- `TryGetCombatTarget` reports the player the bot's combat AI is fighting or chasing now. It only
  reads.
- `TryGetThinkCount` reports how many AI updates the bot has run (one per pass of the bot runner).
  Read it twice to get the bot's think rate.
- Directions are cleared when the bot changes role or leaves.
- `BotServerPolicy.Hostility` overrides team hostility for a (bot, candidate) pair: return true to
  make a bot fight a teammate (a curse), false to spare an enemy, or null for the team rules.
  `BotServerPolicy.CanFight` still applies.

## Combat tuning

`bot_difficulty easy|normal|hard|hardest` sets fire rate, aim tolerance and strafe timing for every
bot. `SCPSLBot.Api.BotCombatTuning` adjusts how bots move and aim on top of it, server-wide. Every
value is unset by default, which keeps the built-in behaviour.

```csharp
BotCombatTuning.TurnResponsiveness = 14f;       // default 4.7 per second (legacy look mode)
BotCombatTuning.MaxTurnDegreesPerSecond = 900f; // default 640 (900 in human-like mode)
BotCombatTuning.SprintInCombat = true;          // armed humans sprint while fighting, stamina permitting
BotCombatTuning.MinStrafeRunSeconds = 0.35f;    // both set: strafe runs of 0.35-0.8 s replace the
BotCombatTuning.MaxStrafeRunSeconds = 0.8f;     // difficulty's own timing
BotCombatTuning.HumanlikeCombat = true;         // spring-damper aim, wrist arcs, sway, stride bob, reload dip
BotCombatTuning.CombatJumping = true;           // athletic combat jump-strafes and reload/damage hops
BotCombatTuning.CombatCrouching = true;         // brief tactical crouch bursts
BotCombatTuning.CombatAds = true;               // mid-range ADS bursts via native Zoom input
BotCombatTuning.SimulatedRecoil = true;         // per-shot weapon recoil kick + human spray-control pull-down
BotCombatTuning.RecoilScale = 1.0f;             // multiplier on simulated weapon recoil
BotCombatTuning.AimSwayScale = 1.0f;            // multiplier on organic 2D sway, stride bob and wrist arc
BotCombatTuning.Reset();                        // back to the human-like defaults
BotCombatTuning.SetLegacyFlatMode();            // flat legacy behaviour for A/B comparisons
```
