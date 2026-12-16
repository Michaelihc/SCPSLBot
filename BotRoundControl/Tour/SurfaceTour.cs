#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DuelArena;
using InventorySystem.Items;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using LabApi.Loader;
using MEC;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp953;
using SCPSLBot.Infrastructure;
using SCPSLBot.Presentation;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private const string Tag = "tour.15";
    private readonly List<Visitor> waiting = new();
    private readonly Dictionary<ReferenceHub, Visitor> group = new(ManagedReferenceComparer<ReferenceHub>.Instance);
    private readonly Dictionary<string, float> replayAfter = new();
    private readonly IHintDisplayProvider hints;
    private readonly ushort betaPort;
    private readonly string history;
    private readonly HashSet<string> seen = new();
    private CoroutineHandle pump;
    private float nextUpdate;
    private bool blocked;
    private bool historyUnavailable;
    private static float Now => Time.realtimeSinceStartup;
    private static bool Active => WarmupManager.Instance.IsStandardWarmup && Round.IsRoundInProgress;

    private sealed partial class Visitor
    {
        internal readonly Player Player;
        internal readonly ReferenceHub Hub;
        internal readonly string UserId;
        internal readonly string Key;
        internal readonly float ReadyAt = Now + 3;
        internal TourPlace Place { get; init; } = new();
        internal int Lane => Place.Seat;
        internal RoleTypeId? Assigning;
        internal bool? PreviousGodMode;
        internal readonly TourRoute Route = new();
        internal readonly TourVoice Voice = new();
        internal Visitor(Player player)
        {
            Player = player;
            Hub = player.ReferenceHub;
            UserId = player.UserId;
            using var sha = SHA256.Create();
            Key = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(UserId)));
        }
        internal bool Valid => Hub != null && ReferenceEquals(Player.ReferenceHub, Hub)
            && Eligible(Player, PreviousGodMode.HasValue) && Player.UserId == UserId;
    }

    internal SurfaceTour(BotRoundControl.BotRoundControlPlugin plugin, IHintDisplayProvider display)
    {
        hints = display;
        betaPort = plugin.Config.TourBetaReconnectPort;
        history = Path.Combine(plugin.GetConfigDirectory().FullName, "tour-15.seen");
        try
        {
            if (File.Exists(history)) seen.UnionWith(File.ReadLines(history));
        }
        catch (IOException ex) { DisableHistory(ex); }
        catch (UnauthorizedAccessException ex) { DisableHistory(ex); }
    }

    private void DisableHistory(Exception error)
    {
        historyUnavailable = true;
        Logger.Warn("[SurfaceTour] Cannot read tour history: " + error.Message);
    }

    internal bool Owns(ReferenceHub hub) => !ReferenceEquals(hub, null) && group.ContainsKey(hub);

    internal bool AwaitingEntry(Player player) => Active && waiting.Any(v => ReferenceEquals(v.Player, player));

    // Only the tour's own Tutorial assignment may continue a visit. An admin's
    // Tutorial role is never an admission ticket or a warmup participant.
    private static bool Eligible(Player player, bool exploring = false) => WarmupParticipation.IsRealPlayer(player)
        && (exploring || WarmupParticipation.IsManagedRole(player.Role))
        && (player.Role == RoleTypeId.Spectator || player.RoleBase is IFpcRole)
        && !DuelIntegration.Owns(player.ReferenceHub);

    internal void Enable()
    {
        hints.Enable();
        PlayerEvents.TogglingNoclip += ToggleFlight;
        PlayerEvents.Joined += Joined;
        PlayerEvents.Left += Left;
        PlayerEvents.ChangedRole += Changed;
        PlayerEvents.Spawning += Spawning;
        PlayerEvents.Hurting += Hurting;
        PlayerEvents.Hurt += Hurt;
        PlayerEvents.UpdatingEffect += GuardEffect;
        PlayerEvents.Dying += Dying;
        PlayerEvents.UsedItem += UsedItem;
        PlayerEvents.DroppingItem += DroppingItem;
        InventorySystem.InventoryExtensions.OnInventoryDropped += ReclaimSupplies;
        PlayerEvents.PickingUpItem += PickingUp;
        PlayerEvents.PickingUpArmor += PickingUpArmor;
        PlayerEvents.Escaping += Escaping;
        ServerEvents.CassieQueuingScpTermination += Announcing;
        ServerEvents.RoundRestarted += Restart;
        WarmupManager.Instance.ModeChanged += ModeChanged;
        pump = Timing.RunCoroutine(Pump());
    }

    internal void Disable()
    {
        Timing.KillCoroutines(pump);
        PlayerEvents.TogglingNoclip -= ToggleFlight;
        PlayerEvents.Joined -= Joined;
        PlayerEvents.Left -= Left;
        PlayerEvents.ChangedRole -= Changed;
        PlayerEvents.Spawning -= Spawning;
        PlayerEvents.Hurting -= Hurting;
        PlayerEvents.Hurt -= Hurt;
        PlayerEvents.UpdatingEffect -= GuardEffect;
        PlayerEvents.Dying -= Dying;
        PlayerEvents.UsedItem -= UsedItem;
        PlayerEvents.DroppingItem -= DroppingItem;
        InventorySystem.InventoryExtensions.OnInventoryDropped -= ReclaimSupplies;
        PlayerEvents.PickingUpItem -= PickingUp;
        PlayerEvents.PickingUpArmor -= PickingUpArmor;
        PlayerEvents.Escaping -= Escaping;
        ServerEvents.CassieQueuingScpTermination -= Announcing;
        ServerEvents.RoundRestarted -= Restart;
        WarmupManager.Instance.ModeChanged -= ModeChanged;
        Reset(true);
        hints.Disable();
    }

    private void Joined(PlayerJoinedEventArgs ev)
    {
        if (!WarmupManager.Instance.IsStandardWarmup || blocked || !WarmupParticipation.IsRealPlayer(ev.Player)
            || ev.Player.Role is RoleTypeId.Tutorial or RoleTypeId.Overwatch) return;
        var visitor = new Visitor(ev.Player);
        if (!historyUnavailable && !seen.Contains(visitor.Key) && HsmAdapter.Hints.IsReady) Enqueue(visitor);
    }

    private bool Enqueue(Visitor visitor)
    {
        if (waiting.Any(v => v.UserId == visitor.UserId) || group.Values.Any(v => v.UserId == visitor.UserId))
            return false;
        waiting.Add(visitor);
        return true;
    }

    internal bool Command(Player player, string action, out string response)
    {
        response = "地表导览仅在标准热身期间开放。";
        if (blocked || !Active || (action != "skip" && !HsmAdapter.Hints.IsReady)) return false;
        if (!Eligible(player) && !(group.TryGetValue(player.ReferenceHub, out var explorer)
            && ReferenceEquals(explorer.Player, player) && explorer.Valid)) return false;
        var current = waiting.FirstOrDefault(v => ReferenceEquals(v.Player, player));
        if (action == "explore")
        {
            if (current != null)
            {
                current.PracticeOnly = false;
                response = "已选择地表自由探索。";
                return true;
            }
            if (group.TryGetValue(player.ReferenceHub, out var visitor))
            {
                response = "正在转服，请稍候。";
                if (!ReferenceEquals(visitor.Player, player) || !visitor.Valid || visitor.Joining) return false;
                visitor.ExploreRequested = true;
                response = "即将返回地表 A 门。按左 Alt 飞行。";
                return true;
            }
        }
        if (action == "pair")
        {
            response = "请先用 .tour 953 进入展厅。";
            if (!group.TryGetValue(player.ReferenceHub, out var active) || active.Step != Lesson.Gallery
                || active.Selection.HasValue || !active.Valid) return false;
            active.PairUntil = active.PairUntil > Now ? 0 : Now + 30;
            response = active.PairUntil == 0 ? "已取消配对。" : "等待另一位玩家。再次输入 .tour pair 或选择任意台座即可取消。";
            return true;
        }
        if (action == "done")
        {
            response = "请先进入金色或红色训练场。";
            if (!group.TryGetValue(player.ReferenceHub, out var active) || !InPool(active)) return false;
            active.FinishRequested = true;
            response = "本次训练即将结束。";
            return true;
        }
        if (action == "953")
        {
            response = "已在进行 SCP-953 练习。";
            if (group.TryGetValue(player.ReferenceHub, out var active))
            {
                if (active.Step == Lesson.Pair)
                {
                    ClosePair(active);
                    response = "双人体验结束，即将返回展厅。";
                    return true;
                }
                if (InPool(active))
                {
                    active.ReturnRequested = true;
                    response = "即将返回展厅。";
                    return true;
                }
                if (active.Step != Lesson.Surface) return false;
                active.PracticeOnly = true;
                response = "即将进入 SCP-953 展厅。";
                return true;
            }
            if (current != null)
            {
                current.PracticeOnly = true;
                response = "已选择 SCP-953 练习。";
                return true;
            }
        }
        if (action == "retry")
        {
            response = "您尚未开始练习。";
            if (!group.TryGetValue(player.ReferenceHub, out var active)) return false;
            response = "当前动作结束后即可重试。";
            if (!CanRetry(active)) return false;
            active.Retry = true;
            response = "返回本段起点。";
            return true;
        }
        if (action == "skip")
        {
            if (current == null && !group.TryGetValue(player.ReferenceHub, out current))
            {
                response = "你没有参加导览。输入 .tour 报名。";
                return false;
            }
            if (!current.PracticeOnly) Remember(current);
            Release(current, true);
            response = "已返回人机战斗。输入 .tour 可再次参加导览。";
            return true;
        }
        response = "你已报名。输入 .tour skip 退出。";
        if (current != null || Owns(player.ReferenceHub)) return false;
        if (replayAfter.TryGetValue(player.UserId, out float after) && Now < after)
        {
            response = $"请在 {Mathf.CeilToInt(after - Now)} 秒后再报名。";
            return false;
        }
        return Enqueue(new Visitor(player) { PracticeOnly = action == "953" });
    }

    private void Remember(Visitor visitor)
    {
        if (!seen.Add(visitor.Key) || historyUnavailable) return;
        try { File.AppendAllText(history, visitor.Key + Environment.NewLine); }
        catch (Exception ex) { Logger.Warn("[SurfaceTour] Could not persist completion: " + ex.Message); }
    }

    private void Left(PlayerLeftEventArgs ev)
    {
        waiting.RemoveAll(v => ReferenceEquals(v.Player, ev.Player));
        if (group.TryGetValue(ev.Player.ReferenceHub, out var visitor)) Release(visitor, false);
    }

    private void Changed(PlayerChangedRoleEventArgs ev)
    {
        if (group.TryGetValue(ev.Player.ReferenceHub, out var visitor)
            && visitor.Assigning != ev.NewRole.RoleTypeId) Release(visitor, false);
    }

    private void Spawning(PlayerSpawningEventArgs ev)
    {
        if (!group.TryGetValue(ev.Player.ReferenceHub, out var visitor) || visitor.Assigning != ev.Role.RoleTypeId) return;
        if (visitor.Assigning == RoleTypeId.Scientist) ev.SetSpawnpoint(gallery.Seat(visitor.Lane));
        else if (visitor.Assigning is RoleTypeId.Scp953 or RoleTypeId.FacilityGuard) ev.SetSpawnpoint(visitor.Route.Start);
        else ev.SetSpawnpoint(visitor.Route.Entrance);
    }

    private void Announcing(CassieQueuingScpTerminationEventArgs ev)
    {
        if (poolActors.ContainsKey(ev.Player.ReferenceHub)) ev.IsAllowed = false;
    }

    private void Hurting(PlayerHurtingEventArgs ev)
    {
        var target = ev.Player.ReferenceHub;
        var attacker = ev.Attacker?.ReferenceHub;
        if (attacker != null && AllowPoolHit(attacker, target, ev.DamageHandler)) return;
        if (attacker != null && group.TryGetValue(attacker, out var visitor)
            && visitor.OwnsTarget(target)
            && ev.DamageHandler is Scp953DamageHandler damage
            && AllowsHit(visitor, target, damage)) return;
        if (ReferenceEquals(performer, target) || poolActors.ContainsKey(target) || (attacker != null && poolActors.ContainsKey(attacker))
            || Owns(target) || (attacker != null && Owns(attacker)) || group.Values.Any(v => v.OwnsTarget(target)))
            ev.IsAllowed = false;
    }
    private void Hurt(PlayerHurtEventArgs ev)
    {
        if (poolActors.TryGetValue(ev.Player.ReferenceHub, out var actor)) actor.ReactUntil = Now + 1.75f;
        if (ev.Attacker != null && group.TryGetValue(ev.Attacker.ReferenceHub, out var v)
            && v.Step == Lesson.Slash && v.OwnsTarget(ev.Player.ReferenceHub)
            && ev.DamageHandler is Scp953DamageHandler { DamageType: Scp953DamageType.Slash })
            v.Slashed = true;
    }

    private void UsedItem(PlayerUsedItemEventArgs ev)
    {
        if (group.TryGetValue(ev.Player.ReferenceHub, out var v) && v.Step == Lesson.Mimic
            && v.KitSerial != 0 && ev.UsableItem.Serial == v.KitSerial && ev.UsableItem.Type == ItemType.Medkit
            && ev.Player.RoleBase is Scp953Role { FullyDisguised: true } fox && AsScientist(fox)
            && v.Hub.inventory.UserInventory.Items.ContainsKey(v.KitSerial))
            v.Mimicked = true;
    }

    private void DroppingItem(PlayerDroppingItemEventArgs ev)
    {
        if (group.TryGetValue(ev.Player.ReferenceHub, out var v) && (v.PreviousGodMode.HasValue || v.Pool != null || (v.KitSerial != 0 && ev.Item.Serial == v.KitSerial)))
            ev.IsAllowed = false;
    }

    private static void ClearKit(Visitor v)
    {
        ushort serial = v.KitSerial;
        if (serial == 0) return;
        v.KitSerial = 0;
        if (v.Hub != null && !v.Player.IsDestroyed && v.Hub.inventory.UserInventory.Items.TryGetValue(serial, out var kit))
            v.Player.RemoveItem(kit);
        // Revealing mid-exercise can cause a native inventory drop.
        else Pickup.Get(serial)?.Destroy();
    }

    private void PickingUp(PlayerPickingUpItemEventArgs ev) { if (Owns(ev.Player.ReferenceHub)) ev.IsAllowed = false; }
    private void PickingUpArmor(PlayerPickingUpArmorEventArgs ev) { if (Owns(ev.Player.ReferenceHub)) ev.IsAllowed = false; }
    private void Escaping(PlayerEscapingEventArgs ev) { if (Owns(ev.Player.ReferenceHub)) ev.IsAllowed = false; }
    private void Restart() { Reset(false); blocked = false; replayAfter.Clear(); }
    private void ModeChanged(WarmupMode mode) { if (!WarmupManager.Instance.IsStandardWarmup) Reset(true); }

    private void Release(Visitor visitor, bool restore)
    {
        waiting.Remove(visitor);
        bool participating = group.Remove(visitor.Hub);
        bool returnToPlay = participating && restore && visitor.Valid;
        if (participating)
        {
            EndExploration(visitor);
            visitor.Invitation.Clear();
            if (visitor.Transferring is { } connection)
            {
                transfers.Remove(connection);
                if (!connection.isReady && visitor.Hub != null && ReferenceEquals(visitor.Hub.connectionToClient, connection)
                    && Mirror.NetworkServer.connections.TryGetValue(connection.connectionId, out var live)
                    && ReferenceEquals(live, connection))
                    Mirror.NetworkServer.SetClientReady(connection);
            }
            visitor.Voice.Close();
            ClearKit(visitor);
            ClosePair(visitor);
            LeavePool(visitor);
            ClearTarget(visitor);
            visitor.Route.Clear();
            ClearUnusedScenery();
        }
        Player player = visitor.Player;
        if (visitor.Hub == null || player.IsDestroyed) return;
        hints.Remove(player, Tag);
        if (!returnToPlay) return;
        try
        {
            player.SetRole(RoleTypeId.Spectator, RoleChangeReason.RemoteAdmin, RoleIntro.Flags(RoleSpawnFlags.All, IntroIntent.Hidden));
            if (player.Role == RoleTypeId.Spectator && Active)
                WarmupManager.Instance.ReturnFromExternalArena(player);
        }
        catch (Exception ex) { Logger.Warn("[SurfaceTour] Return failed: " + ex.Message); }
    }

    private void Reset(bool restore)
    {
        foreach (var visitor in waiting.Concat(group.Values).ToArray()) Release(visitor, restore);
    }

    private IEnumerator<float> Pump()
    {
        while (true)
        {
            yield return Timing.WaitForSeconds(0.1f);
            try { Tick(); }
            catch (Exception ex)
            {
                Logger.Error("[SurfaceTour] Tour unavailable for this map: " + ex);
                blocked = true;
                Reset(true);
            }
        }
    }

    private void Tick()
    {
        if (!Active)
        {
            if (group.Count > 0) Reset(false);
            return;
        }
        if (group.Count == 0 && waiting.Count == 0) return;
        Perform();
        UpdatePools();
        bool refresh = Now >= nextUpdate;
        if (refresh) nextUpdate = Now + 0.25f;
        foreach (var visitor in group.Values.ToArray())
        {
            if (!visitor.Valid) { Release(visitor, false); continue; }
            try { Observe(visitor, refresh); }
            catch (Exception ex)
            {
                Logger.Error("[SurfaceTour] Practice failed: " + ex);
                Release(visitor, true);
            }
        }
        if (refresh) MatchPair();
        ClearUnusedScenery();
        if (refresh) Admit();
        AddDummies();
    }

    private void Admit()
    {
        // Spread simultaneous first joins over several HUD and spawn updates.
        int place = 0, admitted = 0;
        foreach (var visitor in waiting.ToArray())
        {
            if (!visitor.Valid)
            {
                if (Now >= visitor.ReadyAt) Release(visitor, false);
                continue;
            }
            if (Now < visitor.ReadyAt || admitted >= 4 || !visitor.Place.Reserve(group.Values.Select(v => v.Place), Activity.Visit))
            {
                Show(visitor, "地表导览与 SCP-953 体验", $"排队中  ·  第 {++place} 位");
                continue;
            }
            waiting.Remove(visitor);
            admitted++;
            StartVisit(visitor, admission: true);
        }
    }

    private void StartVisit(Visitor visitor, bool admission)
    {
        group.Add(visitor.Hub, visitor);
        try
        {
            visitor.Route.Prepare(visitor.Lane);
            visitor.Voice.Open();
            Begin(visitor);
            if (admission) replayAfter[visitor.UserId] = Now + 90;
        }
        catch (Exception ex)
        {
            Logger.Error("[SurfaceTour] Admission failed: " + ex);
            Release(visitor, true);
        }
    }
}
