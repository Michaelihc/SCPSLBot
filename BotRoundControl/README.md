# BotRoundControl

The bot server's management plugin. Install `BotRoundControl.dll` beside `SCPSLBot.dll`,
`SCPSLBot.Components.dll` and the mainline `ServerKeybinds.dll` in the port's plugin folder.
SCPSLBot owns AI and navigation. BotRoundControl owns round policy, player respawns,
warmup arenas and populations, SSS controls, overflow cleanup and duels.

Management settings live in `LabAPI/configs/<port>/BotRoundControl/config.yml`.
The `bots_only` setting in this file disables management when true; its default is false.
AI/navigation settings remain in SCPSLBot's config. See [warmup](../docs/warmup.md).

Standard warmup pauses the native Halloween moon controller. With
`disable_warhead_in_warmup: true` (the default), warhead and DMS activation are blocked for
players, administrators and automatic triggers. Entering warmup cancels an existing countdown,
including its final ten seconds. Leaving warmup restores native moon, warhead and DMS behavior.

Administrators grant [special weapons](../docs/special-weapons.md) with RA `special_weapon`.
`special_weapons.allow_player_requests` also lists them in the item menu; the default is `false`.

## 15.0 first-join tour

During Standard warmup, `enable_surface_tour: true` automatically queues new players for a
Mandarin tour. Install the matching 15.0 builds of HsmAdapter and HintServiceMeow as **plugins**
for the on-screen directions and control prompts. The narration ships inside BotRoundControl.
Use the default game bindings shown in the prompts or your rebound equivalents.

- Explore Surface as Tutorial with god mode and a flashlight. Bots ignore explorers.
  The cyan dot on the north-up map shows your position
  and heading. Cyan labels mark landmarks. Use Left Alt to fly within the Surface
  boundary and toggle it again near clear ground to land. Leaving the boundary
  returns you to Gate A. Protection ends as you enter the gallery as a Scientist
  or leave the tour. Enter `.tour skip` to join regular combat as an NTF Private.
  At the A1 supply station, hold E on an item to take a copy, then follow
  the road uphill to the Chaos bots. Both lanes stay open.
- The gold diamond and arrow point to the transfer circle. Stay inside for three
  continuous seconds to enter the shared SCP-953 gallery. Stepping out cancels the
  countdown. Each visitor can come and go at their own pace.
- A demonstration dummy disguises itself as a scientist and reveals itself on stage.
  Watch for as long as you like, then aim at a pedestal and hold E.
- **Gold** lets up to five players practise as SCP-953 together. The five scientists
  are shared training dummies. They roam together, scatter from nearby SCPs and
  return three seconds after defeat. Human disguises let you approach. The HUD
  shows how many are within your Bewitch range while disguised, then how many
  are Hexed in the room. In a human disguise, you can also pick up medical supplies,
  a flashlight, a scientist keycard and a COM-15. Mimicking item use spends no
  supplies or ammunition and deals no damage. Revealing clears your props.
- **Red** puts up to six guards in a room together. Cross the red line to face one SCP-953
  training dummy. It approaches in disguise, uses Bewitch and charges at a Hexed
  guard. Sidestep to dodge or let it catch you to experience the drag. After it
  copies you, look back across the line to see your uniform and name. A missed
  charge leads to claw attacks. A knockout returns you behind the line with a
  fresh kit while the others keep playing. Cross again to rejoin or stay behind
  the line to watch. After some practice, the HUD reminds you how to finish.
  The dummy's health scales with the group. It respawns after defeat. Guards can
  take working medkits, adrenaline, painkillers and flashlights behind the line.
- In either group, face the shelf behind spawn and hold E on an item to equip it.
  Everyone can use the same display at once. Selecting an item you already have
  equips it again. Guards can replace spent supplies. All items are optional.
- There is no kill quota. At either side of spawn, hold E on the teal button to
  return to the gallery or the white button to finish. The commands are `.tour 953`
  and `.tour done` respectively. Use `.tour retry` to reset just yourself.
- **Optional voice check.** In the gallery, enter `.tour pair` to wait up to 30 seconds
  for another volunteer. Repeat the command or choose a pedestal to cancel. Each
  player gets 25 seconds as SCP-953 wearing the other player's guard identity.
  With the default bindings, V speaks to nearby players while disguised and Q uses
  team-wide SCP chat. The guard can respond with Q. The HUD identifies the active
  channel. Voice is optional and normal chat routing still applies. Both players
  return to the gallery after the second turn or when either uses `.tour 953`.
- **Teal** starts the individual control exercises. Choose Scientist in the human
  disguise menu. Complete the simulated
  medkit use. The practice kit is reclaimed after the animation. Get within three
  metres of the middle scientist, Bewitch all three at once and land a Slash on
  any Hexed scientist. Disguise yourself again, reveal, and use Fox Hunt to Hex a guard.
  Charge a Pounce, drag the guard across the orange stripe and steal the guard's identity.
  Repeat the grapple with a second guard and choose Kill before time runs out.
- The demonstration and targets use native dummies. Practice replenishes Essence. Only you hear your
  guide. A missed attack or expired curse gives you another attempt.
- Hold E on the green exit sign on the rightmost pedestal to return to Gate A.
  Look for the same sign on the left at the start of the solo lane or on either practice room panel.
  From any lesson, enter `.tour explore` to resume Surface exploration and use Left Alt to fly.
- Use `.tour retry` to return to the current checkpoint, `.tour skip` to opt out,
  `.tour` to replay, or `.tour 953` to go straight to the gallery. The gallery shortcut
  leaves first-join completion unchanged. Joining replaces your loadout and exiting
  returns you to ordinary Surface warmup.

**Optional SR1 transfer.** Leave `tour_beta_reconnect_port: 0` until SR1 accepts
15.0 clients and its route is verified. To offer direct entry from practice, set
the UDP routing port for SR1. As with ServerTransfer, the client reconnects on
the **original join address**. Every advertised entry address must route that port to
the intended live server. Verify the route and available capacity before enabling it.
Use a distinct port from the bot server's own game port. The tour does not reserve
a slot or check the remote population.

After 12 seconds in a group room, pause near spawn behind the stripe facing the
practice floor. A personal DisplayKit invitation also appears at the end of the
guided lane. Hold E for 1.3 seconds while the invitation is visible to join SR1
directly. Release early to cancel. Ignoring the invitation leaves group practice
running. The white panel or `.tour done` returns you to local bot combat.

Up to 30 visitors share Surface and the gallery. Gold opens rooms of five and Red
opens rooms of six, so all 30 can choose the same side. The four individual teaching
lanes are optional. When they are occupied, both group activities remain available.
Visitors beyond 30 can continue warmup while waiting.
A seven-minute limit releases the space without credit for an unfinished visit.
The per-port `tour-15.seen` file beside the config stores one hashed account identifier per
completion or explicit skip. Disconnecting mid-tour leaves it available on the next join.
Set `enable_surface_tour: false` and restart to disable both automatic tours and replays.

## Duels

During Standard warmup, the zone menu lists Surface, HCZ/EZ, LCZ and **Duel / 1v1**.
Select a zone and press Apply. `.duel` / `.1v1` also enter the protected viewing deck.
The bundled arena uses native toys from the supplied model and sits 180 meters above Surface;
`duel.surface_height_offset` controls the offset (100–400 meters).

Every unpaired viewer can press E on names to select opponents, choose everyone if desired,
then select **Send invitations**. Selections belong to each viewer; the HUD shows selected IDs.
Pages cover the eligible player list. `.duel <player IDs>` sends invitations directly.
Invitations are sent as broadcasts. The first invited player to type `.accept`, `.yes`,
`.y` or `.duelaccept` forms a pair; later accepts of that offer are rejected.
An optional sender ID selects the invitation explicitly: `.accept <inviter ID>`.
Without an ID, the oldest ordinary invitation takes priority over an incoming viewer request.
Tutorial, Overwatch, SCP-079, NPCs and unauthenticated clients are excluded.

Accepted pairs enter a first-come-first-served queue. One pair fights at a time; the next
pair enters automatically when that match ends. Waiting players remain on the deck, where
their HUD shows their opponent, groups ahead, the current match and upcoming pairs.
Unpaired players can continue inviting during a match. Accepting an offer cancels both
players' other invitations and requests. Leaving, disconnecting, death or an external role
change cancels a queued pair and frees its remaining player to invite again.

Players fight as NTF and Chaos with matching E11 rifles, 100 health and 180 reserve rounds.
Damage starts after a three-second countdown. Role and inventory changes are locked during
duels and viewing; entering resets the player's loadout. Death, departure, leaving the arena
or timeout ends the duel. By default, both fighters return to the protected viewing deck;
the loser respawns there. They can invite again to join a new pair.
`.leave` exits to Surface with its normal loadout and forfeits an active duel.

Set `duel.keep_winner_in_arena: true` for king-of-the-hill. Viewers use `.challenge` to join
an individual FIFO queue; the first two entrants open an empty arena. The winner stays and
automatically fights the next challenger, while the loser returns to viewing. A defeated winner
is replaced by the surviving challenger. Both fighters receive fresh health and loadouts each match.
With no survivor (such as a timeout), the next two queued players open another match.
Accepted invitations enroll the inviter and first acceptor individually in that order; a resident
winner keeps their place. Leaving cancels only that player's queue entry. The default is `false`,
which keeps agreed pairs intact and returns both players after each match.

`.spectate`, `.view` and `.watch` toggle the protected viewing deck, including between matches.
Multiple players can view together, whether the arena is occupied or idle.
Observers cannot shoot or affect the match. Repeat any viewing alias to return to Surface.
In paired mode, viewers can also send `.challenge [arena player ID]` to a living player on the arena.
With one player on the arena the ID is optional; during a fight choose either fighter's ID.
The recipient uses `.accept [viewer ID]` to accept a request (without an ID, the oldest request).
Requests made during a fight wait until it ends and then expire after `duel.invitation_seconds`.
Death, disconnect or leaving cancels that player's requests. Accepting either invitation path
forms a pair in the same queue and clears competing invitations and requests.
`duel.invitation_seconds` bounds offers, `duel.lobby_seconds` bounds unsent opponent
selections, and `duel.match_seconds` bounds combat.
RA `duel_status` reports readiness, active players, resident winner and the paired or individual queue;
`bot_server_status` reports managed population.
SCPSLBot's `bot_status` reports AI/navigation without requiring management.

Build locally with `dotnet build BotRoundControl.csproj -c Release -p:DeployToLocalServer=false`.
Task worktrees can pass `ServerKeybindsProject`, `HsmAdapterProject`, `CustomItemsSource` and
`SL_REFERENCES`.
Committed offline walkthroughs live in [tests](tests/); use the maintained offline host runner.
