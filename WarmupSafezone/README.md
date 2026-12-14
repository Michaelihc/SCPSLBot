# WarmupSafezone

English | [简体中文](README.zh-CN.md)

`WarmupSafezone` 1.0.0 provides three independent safezone policies for the SCPSLBot warmup server:

- The configured Surface escape safezone uses `surface_escape_safezone_axis`, its threshold, and `surface_escape_safezone_min_x`, restoring the original large Surface zone and boundary wall. Current LabAPI `Map.EscapeZones` remain protected as an additional fallback.
- The SCP-914 safezone uses SCP-914's native calculated room bounds, verified again through native room resolution.
- The Class-D cells safezone is the whole `LczClassDSpawn` room, resolved with the native `RoomUtils.TryGetRoom` (grid coordinates, then the room's own floor/ceiling raycast), because the cells extend past the room's main 15 m grid cell. Players respawning in any cell cannot be camped. A translucent non-collidable cyan boundary is drawn across each main-cell edge that holds an exit door, with one face just inside and one just outside, so it shows in front of the exit door from either side. Above each exit door, on both sides of the boundary, an opaque name plate shows the same configured panel text as the SCP-914 gate.

The plugin never enables native godmode and never writes the process-wide `SpawnProtected` settings. Protection is decided synchronously in LabAPI damage/action events. After a player leaves any safezone, a private monotonic per-player expiry temporarily blocks both incoming and outgoing damage.

Tutorial is outside safezone participation. It receives no safezone protection, blocker drain, or action restrictions; native game behavior is preserved.

## Protection and action policy

| Case | Result |
|---|---|
| Outside attacker → outside victim | Allowed |
| Protected attacker → any victim | Blocked |
| Any attacker/environment → protected victim | Blocked |
| Self-damage while protected | Blocked |
| Plugin-owned surface drain/blocker damage | Allowed through the protection layer |

`Protected` means currently inside either safezone or covered by exit protection. The current position is resolved inside each damage or action event; a 100 ms recovery tick catches ordinary movement transitions when no action occurs.
An attempted role change does not erase an existing exit-protection lease; cancellation or later role substitution therefore cannot open a damage window.

The explicit action matrix is:

- Firearms and dry-fire: denied while protected.
- Tossing ordinary items (keycards, medkits, weapons): allowed.
- Projectiles listed in `safezone_blocked_projectiles` (default SCP-018, SCP-2176, flashbangs and frag grenades): the throw is cancelled and the item stays in the inventory.
- Items listed in `safezone_blocked_drops` (default SCP-018 and SCP-2176): dropping or tossing them with T is cancelled and the item stays in the inventory.
- Other throwables such as snowballs: allowed, but their damage is blocked by the damage policy above while the thrower is protected.
- SCP-244 use is denied both at native use start and again at the completion boundary; the 250 ms dangerous-item recovery pass also stops an active use carried across a safezone boundary.
- Micro H.I.D. and Jailbird charge/fire: denied and an active charge is stopped.
- SCP-049 attacks, SCP-096 target/charge, SCP-106 player teleport, SCP-173 snap/tantrum, SCP-3114 strangle, and SCP-939 attack/lunge/cloud: denied when the actor or explicit target is protected.
- Other SCP damage and indirect hazards: the final damage event still enforces both endpoints. Utility/movement abilities without a harmful action are allowed.
- Flash, blindness, deafness, and concussion effects are suppressed inside a safezone. SCP-096 is calmed inside a safezone.

## Surface-only policies

Surface health drain is evaluated only against the configured/native Surface safezone union; SCP-914 occupants never enter that policy. The optional anti-blocker volume is the configured band immediately outside the restored threshold. Its progression:

- accumulates only during active time in the blocker shell;
- pauses when the player leaves the shell;
- resumes on re-entry until the player stays outside continuously for the configured reset period;
- applies exactly `surface_escape_blocker_initial_drain_hp_per_second` for the first punishable second after grace, then starts multiplying.

Configured Surface drain is a health drain, not a renewable-shield drain. It still enters the native damage/event pipeline, but any portion absorbed by AHP or Hume Shield is made up against health so SCP Hume regeneration cannot hold the blocker indefinitely.

The transparent Surface boundary wall follows the configured axis/threshold/minimum-X geometry. Native escape bounds extend gameplay protection as a fallback but do not replace or resize that wall. All boundary and sign toys are non-collidable, and missing toys are recreated by the resilient lifecycle loop.

## Player text and language

Player notices use `HsmAdapter` scopes with stable tags and HintServiceMeow rendering. Install one matching `HsmAdapter.dll` per port; build from another checkout with `-p:HsmAdapterProject=<path to HsmAdapter.csproj>`. If HintServiceMeow is unavailable, notices are disabled while gameplay protection continues. WarmupSafezone contains no direct hint calls.

`language` values:

- `"en"`: force English.
- `"cn"`: force Chinese.
- `""`: match the client when a supported server API becomes available; LabAPI 1.1.6/1.1.7 exposes no synchronized client-language property, so the current fallback is Chinese.

The SCP-914 door panel is one shared network object and therefore uses the configured/fallback server language for everyone. Each of its two faces has a thin, opaque, non-collidable plate just behind the text (1.7 m × 0.6 m), so the gate stays visible around it and the plate hides the mirrored text of the opposite face; the plate does not alter the native SCP-914 safezone bounds.

## Configuration

Key settings (existing configuration names remain load-compatible):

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

The axis/threshold/minimum-X fields control the restored Surface gameplay volume and visible boundary. Native `Map.EscapeZones` remain an additional protected fallback. `surface_escape_blocker_depth` controls the approach band outside the configured threshold.

The default hint layout keeps HSM's centre alignment and middle anchor while using explicit X/Y values and a transparent 49-column tail on every row. This places visible text in a compact top-left lane without changing HSM's centred text-area model. The localized fixtures, ten 1920x1080 collision-gated renders, and exact measured bounds are under `tests/ui`.

There are no player commands. The read-only RA/server-console command `safezone status [playerId]` reports the plugin version, which safezones are enabled, the blocked projectile and drop lists, the live visual toy count, the SCP-914 gate position and the Class-D cells room; with a player ID it also reports that player's position and current safezone membership.

## Build and test

```powershell
dotnet build WarmupSafezone\WarmupSafezone.csproj -c Release -p:Platform=x64 -p:SL_REFERENCES="C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server\SCPSL_Data\Managed"
dotnet run --project WarmupSafezone\tests\WarmupSafezone.LogicTests.csproj -c Release
dotnet build WarmupSafezone\tests\WarmupSafezone.Playtests.csproj -c Release
node ..\.tests\lint-scenarios.js
```

The HSM fixture gate uses `../.tests/UI/render-image.js` with `--viewport 1920x1080 --fail-on-collision`. See `tests/ui/20260830-results.md` for the complete EN/CN matrix and output names.

With `PlaytestHarness.dll`, `WarmupSafezone.Playtests.dll`, and the production plugin loaded on an isolated server:

```text
ptest reload
ptest run warmup-safezone-914 standard
ptest run warmup-safezone-actions standard
```

The playtests check the four-way SCP-914 damage policy, immediate-egress protection that survives a cancelled native role request, unchanged native spawn-protection statics, untouched externally owned godmode, non-collidable text-sized panel plates, native surface-bound alignment, a downward ground raycast at every escape-zone centre, SCP-class blocker drain through Hume Shield, a real SCP-173 utility ability, and native SCP-244 start cancellation with the exact item retained. A real client is still required to verify sign readability and input feel.

## Known conflicts

- Plugins that mutate `Map.EscapeZones` change the additional native fallback portion of this plugin's Surface policy. They do not change the configured boundary wall.
- Map replacements that do not provide a valid SCP-914 native room bound/gate disable the relevant room membership/panel until those objects exist.
- Toy cleanup plugins may delete signs or boundaries; the lifecycle service recreates the exact missing set.
- HintServiceMeow API incompatibility disables player notices; gameplay protection continues.

## Source evidence

- LabAPI escape-zone wrapper: `../../.references/LabAPI/LabApi/Features/Wrappers/Facility/Map.cs` (`DefaultEscapeZone`, `EscapeZones`).
- Native escape membership: `../../.references/Decompiled/DedicatedServer/Assembly-CSharp/Escape.cs` (`Escape.CanEscape`).
- Native room bounds: `../../.references/Decompiled/DedicatedServer/Assembly-CSharp/MapGeneration/RoomIdentifier.cs` (`WorldspaceBounds`).
- Native room resolution: `../../.references/Decompiled/DedicatedServer/Assembly-CSharp/MapGeneration/RoomUtils.cs`.
- LabAPI damage cancellation: `../../.references/LabAPI/LabApi/Events/Arguments/PlayerEvents/PlayerHurtingEventArgs.cs`.
