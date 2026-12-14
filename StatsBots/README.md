# StatsBots

English | [简体中文](README.zh-CN.md)

StatsBots is the player-facing companion for SCPSLBot warmup. It records managed-bot kills/deaths in the existing StatsSystem `player_stats` store, renders a localized three-band HSM card, supplies an unlocked-title selector through ServerKeybinds, and schedules short native onboarding/community broadcasts without clearing anyone else's queue.

## Install

Build `StatsBots.csproj` for `Release|x64` and install `StatsBots.dll` as a LabAPI plugin. The HsmAdapter project is a source build reference (`-p:HsmAdapterProject=<path>` from another checkout); the other integrations are late-bound. The intended server package contains:

- `SCPSLBot.dll` exposing `SCPSLBot.Api.ManagedBotIdentity`;
- `StatsSystem.dll` 2.2-compatible, using its default `player_stats` store;
- `HintServiceMeow.dll` for the HUD (missing HSM fails quiet and never falls back to the shared native hint channel);
- one matching `HsmAdapter.dll` for hint ownership and expiry;
- the mainline `ServerKeybinds.dll` built from the metarepo `ServerKeybinds` project (provides `AddDropdownForPlayer`); exactly one copy per port.

StatsSystem must have its lane/state environment configured normally. StatsBots never opens or copies StatsSystem's files.

## Scoring and identity

- Real authenticated player → managed SCPSLBot: `Warmup.BotKills +1`, `Warmup.Score + score_per_bot_kill` (default 10), and current streak +1; best streak advances when appropriate.
- Managed SCPSLBot → real authenticated player: `Warmup.BotDeaths +1` and current streak resets.
- Bot → bot, real → real, world, self, and same-faction/team kills: no warmup score.

Only a full authenticated UserId (`account@provider`) can be persisted. `ID_Dummy` is always rejected. A dummy counts as a bot only when the public SCPSLBot identity contract says SCPSLBot currently owns it; `Player.IsDummy` alone is never attribution. Duplicate callbacks sharing the same native damage-handler identity are suppressed for the configured 1.5-second window.

Reserved default-store keys are:

`Warmup.BotKills`, `Warmup.BotDeaths`, `Warmup.Score`, `Warmup.CurrentStreak`, `Warmup.BestStreak`, `Warmup.TagUnlocked.<id>`, and `Warmup.SelectedTagCode`.

## Skill rating

Alongside the score tier, StatsBots keeps a combat skill rating that only samples engagements with managed bots:

- Inputs are firearm accuracy (hitting shots / shots), kill share (kills / (kills + deaths)) and firearm kills per combat minute, weighted by `skill_rating` config. Particle Disruptor, MicroHID, grenades and other non-firearm kills are not rating kills.
- Combat time accrues only between bot interactions (a firearm hit on a bot, being hurt by a bot, a kill or a death) at most `combat_window_seconds` apart. A missed shot counts only when a bot interaction happens within that window, so idle time, safe-zone time and stray shots never lower the rating. Any player-versus-player damage suspends sampling for one window; SCP roles are not sampled.
- Totals are stored as `Warmup.Skill.*` counters that decay with a configurable half-life (default 7 days). Rating = 1000 × skill × confidence, where confidence grows with the decayed number of kills plus deaths, so returning players rebuild quickly and long-inactive players fade to unranked.
- `statsbots status` reports the long-term skill components, configured placement and unsaved shots.

## Warmup season ladder

The HUD and player-console `.warmuprank` show season placement, then the tier and displayed rating. `.warmuptop` lists the ten highest placed players, including offline players, with shared places for ties. Admins can use `statsbots rank <fullUserId>` and `statsbots top`.

Each season starts with empty samples. Placement takes 100 weighted shots and 15 weighted kills plus deaths. Samples have a seven-day half-life. The season uses 35% accuracy, 35% kill share, 30% kill rate and a 40-event confidence scale. Bronze starts at 0, Silver at 800, Gold at 1,100, Platinum at 1,400, Diamond at 1,750 and Master at 2,050. The board updates at the skill flush (default 30 seconds) and on leave. The HUD includes pending combat.

Increase `skill_rating.season_number` and reload the plugin to close the current season. StatsBots saves the final standings in the port-specific `StatsBots/seasons/season-<number>.json` and starts fresh placement. Keep the adjacent `current.json` when updating or restarting the server.

## HUD, titles, and settings

The HSM profile owns only these stable entries. Every entry still uses HSM `Center` alignment, but X `-800` plus a transparent tail places visible ink in the left safe lane without the banned HSM left-alignment mode:

- `statsbots.warmup.flash`: about Y 735, size 26;
- `statsbots.warmup.hero`: about Y 780, size 23, at most two abbreviated lines;
- `statsbots.warmup.footer`: about Y 850, size 22.

Provider loading or failure is rendered as `LOADING`/`UNAVAILABLE`; StatsBots never substitutes an unverified zero. Configured title/tier labels are rich-text escaped. StatsBots does not change display names, native badges, groups, PlayerBadge, or AdditionalNameTags.

The Server-Specific Settings `Display` block uses base `1131000`. It contains one personalized regular/non-scrollable unlocked-title dropdown and native two-button settings for Warmup HUD, Warmup title, combat notices, beginner tips, and the QQ community line. ServerKeybinds suppresses acquisition callbacks, validates the exact sent model/generation, and rate-limits per-player refresh. StatsBots rechecks unlock state on execution. If ServerKeybinds is absent, use `warmuptitle list` and `warmuptitle <id|none>` in Player Console.

Player Console title responses are localized per player. RA command names and responses intentionally remain stable English for scripts and staff runbooks.

## Native broadcasts

- Community: 12 seconds on join, round start, and every 300 seconds.
- Beginner setup: once per session, due 20 seconds after join, only while verified `TotalPlayTime + current session < 3600 seconds`.
- Beginner tips: one 8-second localized tip every 120 seconds while still below the verified boundary; rotation has no immediate repeat.

Every send uses `shouldClearPrevious: false`. One bounded per-player state machine holds only due flags/timestamps, moves lower-priority work to the next free slot, and clears its own state on leave/disable. Unknown playtime never triggers beginner messaging. The exact default English setup text and QQ number/copy are the audit values; matching Chinese copy and the tip catalog are configurable/localized.

## Admin commands

RA commands require `statsbots.manage` by default and accept exact full UserIds, including offline cached/hydratable records:

```text
statsbots status <fullUserId>
statsbots grant <fullUserId> <titleId>
statsbots revoke <fullUserId> <titleId>
```

Grant stores `1`; revoke stores `-1`, so revoke remains effective even if score otherwise unlocks the title and is idempotent. A missing key (`0`) uses the configured minimum-score rule. Removed selected codes are reported as `removed-code:<n>` and are not silently mapped to another title.

An uncached offline MySQL record is hydrated on a worker thread so an RA lookup cannot stall the Unity game thread. The first command reports `loading`; retry it after hydration completes. No blank record is created while that read is pending.

## Important defaults and limitations

The audit specified behavior but not score amount, tier thresholds, or title catalog. Defaults are therefore explicit config, not hidden constants: 10 points per bot kill; tiers at 0/100/500/1500/5000/15000/40000; titles at 0/100/500/1500/5000/15000/40000. Edit them in the generated StatsBots config.

LabAPI currently exposes no authenticated client-language value. With `language: ""`, StatsBots attempts a future public `ClientLanguage`/`Language` wrapper property and otherwise falls back to Chinese; `cn` and `en` force one language. The static two-button SSS captions use the forced language or Chinese fallback for the same reason.

The abbreviated left-lane profile passes the registered EN/CN inventory, announcements/stat-bar, spectator, waiting, and spawn-flash collision checks. Static renders are recorded in `tests/ui/20260830-results.md`; live deployment still needs to confirm TextMeshPro rendering.

StatsSystem exposes no public hydration-complete/health receipt and mutation calls return `void`. StatsBots keeps early scoring events in a queue bounded at 64 per user and 512 globally. After the five-second grace it completes a worker-thread hydrate check before initializing a genuinely missing record, but cannot turn the upstream contract into a per-write durability guarantee. Provider errors remain visible; deploy database/file snapshots and monitor StatsSystem logs.
