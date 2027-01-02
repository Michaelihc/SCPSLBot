# Changelog

## Unreleased

- Fix StatsBots seasonal standings on Linux dedicated servers where Mono cannot load
  the data contract serializer configuration. Existing season files remain readable.

- Defer warmup round auto-start until `WaitingForPlayers` so native `ServerLogs.StartLogging()`
  runs before the first `Round has been started.` log entry, preventing `ServerLogs` from staying
  silently disabled for the session.
- Keep wandering bots out of zones behind locked elevators. In warmup the Gate elevators are locked,
  and SCPs kept walking to them to reach Surface; they now roam the zones they can still reach.

## v2026.11.07

- Add `max_bot_count` to SCPSLBot's configuration for manual and normal-round bot spawning.
  It defaults to 10, accepts higher values, and disables these spawns at 0.

## v2026.11.02.2

- Allow `navigation.reconcile_interval_seconds` up to 600. The first three passes after a map load stay
  at most 5 seconds apart, and blocked crossings expire on time at any interval.

## v2026.11.02.1

- Add warmup special weapons, the Graviton Disruptor and the Guided Rocket Launcher, granted by
  administrators through RA `special_weapon`. `special_weapons.allow_player_requests` adds them to the
  item menu.
- Let Tutorial attackers hit with special weapons during warmup, and seat the launcher on the shoulder
  so it no longer floats in front of the player.
- Add the AK-12 special weapon: a locked AK fit that fires faster for less damage per hit.
- Keep SCP-106 from stranding itself with Hunter's Atlas. It aimed at the target's exact position,
  and the native landing cast could end on top of level geometry, so it now aims just inside a door,
  and uses Atlas again to reach a room when it is left off the navigation surface.
- Search for keycards room by room. Reaching a doorway counted as searching the next room, so Class-D
  and Scientists walked between a room's doors instead of moving on.
- Give up on SCP-914's output chamber when no route reaches it, instead of circling the room for minutes.
- Let SCP-106 leave its cell. Bots judged checkpoint doors by the outer door instead of the sub-doors
  SCP-106 phases through, so it stood at the exit for the whole round.
- Stop SCP-939 ambushing from its own cell at round start, which kept it inside for up to 50 seconds.
- Stop bots sitting in rooms at round start. Doors opened in the first seconds were reported as jammed
  and closed to every bot for 45 seconds, which held Class-D in their cells.
- Stop bots freezing for the rest of the round when no path exists from where they stand. The no-path
  timeout could never fire, so a bot off the navigation surface never reached its recovery walk.
- Board elevators along the door axis. Bots starting from the side of the doorway pinned on its frame.
- Send every human into adjacent zones while exploring, so Facility Guards leave Entrance when their
  keycards allow.
- Run for a teleporter in SCP-106's pocket dimension instead of standing still until dead.
- Pace the room when every exit is a door the role cannot open, instead of retrying it every few seconds.

## v2026.11.02

- Stop bots stalling in SCP-939's cell on runtime navigation. The bake treated the cell's fixed blast
  door as a door bots open and planned through a wider gap than its leaves leave, so bots ground
  against a leaf, carved out the only exit and walked back into the cryo pod. Fixed doors now keep
  their leaves in the navmesh, and a slit the bake seals is bridged along its centre line.
- Link every elevator on `navigation.backend: Authored`, so bots leave Surface through the Gate
  elevators and leave SCP-049's lower level. Landings come from the live doors, and rooms that no
  longer match the embedded navmesh (Gate A, Gate B, SCP-049) are rebuilt from the live floor at load.
- Call and ride elevators from their landings on `navigation.backend: Authored`. Links used to end
  inside the cabin, which a bot could not reach while the doors were closed.
- Keep bots moving on `navigation.backend: Authored` when they stand in a small gap in the navmesh,
  where they used to retry the same recovery walk forever.
- Let bots reach a nearby target the navigator cannot deliver them to: SCPs now jump onto low
  platforms such as the LCZ Greenhouse planters and walk floor the authored navmesh does not cover,
  over a route checked against live collision for the role's capsule.
- Keep a bot passive when `BotOrders.MoveToRoom` is rejected. It used to stay on its normal AI and
  attack, with nothing recorded; it now holds position with `FailedNoPath` and a `FailureReason`.
- Resolve `MoveToRoom` when the bot spawns, so an order issued right after `SpawnBot` walks on
  runtime navigation instead of failing with `FailedNoPath`.

- Close a recently crossed door when a human observes an SCP pursuing its retreat, while clearing
  the doorway and avoiding nearby humans, door toggling and doors SCP-106 can phase through.
- Use SCP-106 Stalk and Hunter's Atlas at medium chase distances while retaining native vigor costs.

- Drive every non-combat bot through a utility brain (explore, objective, loot, heal, flee and SCP
  corpse abilities) and route all movement through one locomotion layer. Every role and every
  movement source now opens doors with a matching keycard and rides elevators, so bots cross zones
  (Surface to Entrance through the Gate elevators, LCZ and HCZ through the checkpoint elevators).
- Replace zone roaming with facility-wide exploration toward room interiors with visited-room memory.
  Bots no longer turn back at doorways in corridors; SCPs roam the whole facility.
- Stop treating walkable slopes and stair risers as walls in obstacle avoidance.
- Use native SCP abilities: SCP-049 Doctor's Call, native attack reach and corpse revival; SCP-049-2
  corpse consumption; SCP-096 charge and gate prying; SCP-106 stalk and Hunter's Atlas; SCP-939
  focus, lunge and amnestic cloud; SCP-3114 disguise, reveal and strangle.
- Swing SCP attacks at the native reach read from the role prefabs instead of fixed ranges, so
  SCP-106, SCP-939, SCP-3114, SCP-049-2 and SCP-096 strike as soon as a hit can land.
- Let SCP-106 walk through doors in a chase instead of stopping to open them.
- Make SCP-939 lunge only from door ambushes: on entering a room it sometimes waits, focused, behind
  a closed door and lunges at whoever opens it. In a chase it claws instead of focusing.
- Restrict SCP-939 amnestic clouds to a 25% preparation chance before a door ambush; combat contact
  interrupts preparation instead of starting or holding a cloud during a chase.
- Prioritize civilian escape from SCPs even while armed, request native sprinting while fleeing, and
  keep moving between bounded route retries instead of waiting at escape waypoints.
- Human bots pick up useful items with the native search time, heal with medical items when safe,
  flee when unarmed, and equip keycards for keycard lockers. Only Standard warmup issues a COM-15 to
  unarmed humans.
- Make the GOAP escape objective recover from failed actions and rejected pickups, target the nearest
  untried position, replan periodically and route straight to the exit once every border is passable.
- Add `bot_debug` and `bot_trace`, the `round_trace` setting and the `tools/round-map` renderer for
  top-down round maps.

- Replace the duel arena with the supplied updated model, including its wall text, additional
  lighting and viewing platform. Align viewing entry and opponent controls with the authored floor.

- Pause the native Halloween moon during Standard warmup to prevent its ending sequence from
  repeatedly exploding respawned players and bots; restore it when warmup ends.
- Enforce warmup warhead suppression for administrator and server-triggered starts and detonations.
  Block DMS activation and cancel already-running countdowns, including their final ten seconds.
- Queue accepted duel pairs in arrival order while unpaired viewers continue inviting.
  Show individual selection, invitation and queue status on the HUD. Both fighters return to
  viewing by default; `duel.keep_winner_in_arena` enables king-of-the-hill with individual
  FIFO challengers and automatic winner retention.
- Accept an arena invitation with the inviter's ID as well as without an ID. Distinguish
  invitation rejection reasons in player responses and server logs. Pending viewer challenges
  no longer block accepting an invitation to the current arena without an ID.
- Keep duel fighters on the protected viewing deck after a match, alongside other viewers.
  Allow viewing between matches and invitations/rematches from the deck while keeping combat 1v1.
- Add viewer-to-fighter challenge requests alongside the arena player's existing invitations.
  Incoming challenges wait for the active 1v1 to finish and require the recipient's acceptance.
- Load the duel model with the game's shipped JSON reader so Linux Mono configuration does not
  prevent the arena and fourth zone option from becoming available.
- Split bot-server management into `BotRoundControl.dll`; SCPSLBot owns AI and navigation.
  Management configuration and commands live with BotRoundControl.
- Add the fourth Duel / 1v1 warmup zone using the supplied enclosed arena above Surface.
  World-space names support shooting or interaction, multiple/all invitations and first acceptance.
  Add `.accept` / `.yes`, protected `.spectate` / `.view` / `.watch`, and lifecycle cleanup that
  returns players to Surface and releases the single match slot.
- Add `normal_round_bot_count`: independent spectator bots enter native normal-round role allocation
  and reinforcement waves without warmup population management.
- Restrict Surface idle to Standard warmup so normal-round escape planning continues on Surface.

- Arena placement skips a position write when the spawned role's movement module is not ready yet
  (another role change in the same event); the scheduled placement retries instead of throwing.

## v2026.10.02-dce1c17

- Add the `bots_only` master switch, default `true`: plain AI bots with the warmup layer, overflow
  cleanup, the warmup SSS menu, WarmupSafezone and StatsBots off. Existing warmup servers must set
  `bots_only: false` to keep their behaviour. `bot_status` reports it and `bot_warmup` refuses mode
  changes while it is on.
- WarmupSafezone enables at `Low` load priority so it always follows SCPSLBot.
- The warmup SSS controls register only while Standard warmup runs, so ServerKeybinds leaves the native
  menu alone otherwise; `bot_warmup` switches them on and off.
- Under `bots_only`: the native `players` header is no longer rewritten, and the runtime navmesh skips
  its periodic re-scan while no bot exists.
- Bots no longer target dummies that SCPSLBot did not create.
- Restoring LCZ decontamination only undoes SCPSLBot's own override, never one set by the round,
  an admin, the warhead or another plugin.
- Commands renamed to avoid collisions: `teleport` is `bot_tp`, `raycast` is `bot_raycast` (now
  requires `GameplayData`), `plugin_test` is `bot_test`, `position_local` is `bot_position_local`;
  the `warmup` alias of `bot_warmup` is removed.
- README rewritten in English only: it now describes what the bots do, lists the optional warmup
  features with their switches, gives a bots-only configuration, and adds gameplay media.

## v2026.10.01-012cae8 (2026-10-01, production)

- Correct the native server-console player-count header to exclude dummies and the dedicated host, keeping LocalAdmin's human-count restart gates consistent with the roster.
- Detect and recover destroyed identities stranded in Mirror's spawned, observing and ownership registries; retain object/component provenance and expose recovery counters through `bot_health`.
