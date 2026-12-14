# Navigation

English | [简体中文](navigation.zh-CN.md)

## Choosing a backend

The default `navigation.backend: Runtime` bakes the navmesh from the server's real collision geometry.
A stock dedicated server ships its collider meshes unreadable (and streamed), so Unity's navmesh builder
silently drops most of the facility. Patch the server assets once per game update with the tools-only
patcher, then verify before every start:

```powershell
dotnet build tools\NavMeshAssetPatcher\NavMeshAssetPatcher.csproj -c Release
dotnet tools\NavMeshAssetPatcher\bin\Release\net8.0\NavMeshAssetPatcher.dll patch  --server "C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server"
dotnet tools\NavMeshAssetPatcher\bin\Release\net8.0\NavMeshAssetPatcher.dll verify --server "C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server"
```

What the patcher does:

- It rewrites `SCPSL_Data/*.assets` so every `Mesh` becomes readable with its vertex data inlined.
  The `.bak` originals stay beside them.
- It writes `SCPSL_Data/navmesh-asset-patch.json`, and `restore` puts the originals back.
- `verify` exits 2 when a game update or Steam file validation has restored the stock files.
  `tools\Start-BotTestServer8888.ps1`, the isolated 8891 drivers and the production deploy script
  refuse to start an unpatched server.
- Client files are never touched.

To skip patching, set `navigation.backend: Authored`. Bots then use the hand-authored navmesh embedded
in `SCPSLBot.dll`, which is what our production server runs. Every elevator is linked, including the
Gate and SCP-049 elevators.

## How the runtime backend works

The runtime backend works in stages:

1. **Collect.** Two frames after map generation, it collects the live colliders the human capsule
   collides with. Players, the leaves and glass of doors bots can open, pickups, ragdolls, elevator
   chambers, invisible doorway blockers, the Surface helicopter, the capybara and non-collidable
   admin toys are excluded. Every first-person role uses this capsule. Non-interactable fixed doors, such
   as the blast door of SCP-939's cell, keep their leaves.
2. **Build.** It builds asynchronously with the human capsule: radius 0.36 m (eroded by whole
   voxels, not beyond the capsule, so one-meter stair flights stay walkable), height 1.8 m, 0.3 m
   step, 45° slope, 9 cm voxels.
3. **Fill gaps.** Rooms whose meshes still cannot be read fall back to a probed floor
   (`NAV_ROOM_PROBED`).
4. **Link.** Each elevator group gets a bidirectional link between its landings. Door-less clutter
   connectors and fixed doors that the bake leaves sealed are probed with the capsule and bridged
   with a jump link; a fixed door's link runs along the centre of the gap between its leaves.
   Passages impassable at every tier log `NAV_CONNECTOR_SEALED` and are routed around.
5. **Keycard areas.** Keycard doors contribute one navmesh area per permission class
   (`navigation.keycard_area_routing`). Locked and unpowered doors are still handled when a bot
   interacts with them.

Keeping the navmesh current:

- The navmesh is reconciled with live geometry every `navigation.reconcile_interval_seconds` (5 s,
  up to 600 s) and immediately after admin toys, room connectors or breakable doors change. The
  first three passes after a map load run at most 5 s apart. Each pass is a main-thread scan of every
  source, so a longer interval trades slower pickup of geometry changes that fire no event for fewer
  hitches. Changed tiles rebuild asynchronously in small groups, covering both the old and new locations of moved geometry. Bots use the last complete room index while the replacement is sampled across frames. While no bot exists the periodic re-scan is skipped;
  the next pass after a bot appears catches up.
- When a bot reports a blocked crossing, that spot is carved out for
  `navigation.blocked_crossing_seconds` (45 s).
- A bake that fails twice on a map falls back to the authored backend for that map
  (`NAV_BAKE_FALLBACK`).
- Failed loads and bakes retry after 1, 2, 4 and 8 s, then every 15 s, until they succeed or the map
  changes. Managed bot spawning resumes once navigation is ready.

How bots move and recover:

- All bot movement goes through one locomotion layer, so exploring, objectives, combat chases and
  orders share the same crossing logic.
- Bots follow string-pulled corners nudged into each turn and slide around whatever collider is
  directly ahead. Walkable slopes and stair risers are not treated as walls.
- A standing goal within 6 m in the same room that the navigator cannot deliver the bot to, because
  it lies off the authored cells or on a low support the bake leaves unconnected, is approached in
  a straight line validated against live collision for the role's capsule. A step on that line, up
  to the role's jump apex plus its step offset, is taken with the native jump (`[BotNav] LOCAL_HOP`).
- Closed doors on the path are opened when the role or a carried keycard satisfies the native door
  policy; the bot briefly equips the card and then restores its previous item. A door it cannot
  open, or one that stops opening short of open, is reported as a blocked crossing and the route is
  re-planned (`[BotNav] DOOR_BLOCKED`).
- When the next waypoint is an elevator landing, the bot calls the elevator, boards, sends it to
  the other floor, rides and walks out (`[BotNav] ELEVATOR` logs each stage). A locked elevator or
  a cabin that never arrives is reported blocked (`ELEVATOR_BLOCKED`).
- When they stop making progress they escalate: door interaction and sideways nudges after 0.7 s,
  a native jump after 1.5 s, a short back-off, a re-plan after 2.5 s, then the crossing is carved out.
- Exploration picks a destination room, not a doorway: it prefers rooms the bot has not visited
  recently, walks to a reachable point inside the room and counts it reached only inside that room.
  Unreachable rooms are skipped for 30 s. A bot that starts off the navmesh walks to the nearest
  navmesh point first.

## Authored backend

`navigation.backend: Authored` uses the embedded `Assets/navmesh.slnmf`, installed on a fresh
configuration. It quarantines invalid live nav data with backup recovery, fills rooms that have no
authored cells from live floor probes, and keeps the `nav` cell editor.

Elevator links are derived at load from the live doors: each group links the cells at its two landings
(`NAV_LINK`, or `NAV_LINK_SKIPPED` with a reason). A room with a landing that has no cell at its real
height no longer matches the game, so its form is rebuilt from a walk over the live floor
(`NAV_ROOM_REBUILT`). Rebuilt forms are not written by `nav save`, and edits to them last until the next
map load.

## Custom maps

- `nav rebuild <centerX> <centerY> <centerZ> <sizeX> <sizeY> <sizeZ>` re-bakes runtime navigation
  including one custom region.
- Load the geometry first, then wait for `nav status` to report `ready=True`, `built=True` and
  `active_backend=runtime`.
- Sizes are 1–1024 m on X/Z and 1–256 m on Y, within ±20,000 m on each axis.
- Only stationary toy hierarchies are baked: mark platforms and their parents `IsStatic=true`, and
  non-static parents exclude their children.
- A region lasts until round restart, new map generation, plugin unload or `nav rebuild clear`.
- On runtime navigation, `BotOrders.MoveTo` accepts either a floor point or the actor's native
  standing-root position ([plugin API](plugin-api.md)).

## Logs and status fields

- Server logs record `NAV_BAKE_START`, `NAV_BAKED`, `NAV_RECONCILE_START`, `NAV_RECONCILED`,
  `NAV_UNREADABLE_MESH`, `NAV_LINK`, `NAV_BAKE_FAILED`, `NAV_LOAD_RETRY` and `NAV_LOAD_RECOVERED`.
- Bot movement logs record `[BotNav] STUCK`, `CROSSING_PENALIZED`, `PLAN_FAILED`, `PLAN_PARTIAL`,
  `LOCAL_HOP` and `REPLAN_STORM`.
- `bot_status` exposes `nav_ready`, `nav_error`, `nav_backend` and the bake, link and reconcile counters.
  `nav status`, `nav probe` and `nav path` give the details.

## Limits

- The runtime backend needs the patched dedicated-server assets, and a game update or Steam file
  validation restores the stock files.
- Bots stop at the Intercom doorway because its interior floor does not voxelize.
- Keycard areas are static: a bot without the card does not plan through a keycard door even while
  something else holds it open.
- `force_standard_door_connectors: true` rewrites map connectors and can conflict with map-layout
  plugins. It is off by default.
