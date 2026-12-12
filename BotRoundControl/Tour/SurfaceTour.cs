#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DuelArena;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using LabApi.Loader;
using MEC;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using SCPSLBot.Infrastructure;
using SCPSLBot.Presentation;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private const string Tag = "tour.15";
    private const int BatchSize = 4;
    private readonly List<Visitor> waiting = new();
    private readonly Dictionary<ReferenceHub, Visitor> group = new(ManagedReferenceComparer<ReferenceHub>.Instance);
    private readonly Dictionary<string, float> replayAfter = new();
    private readonly TourRoute route = new();
    private readonly TourVoice voice = new();
    private readonly IHintDisplayProvider hints;
    private readonly string history;
    private readonly HashSet<string> seen = new();
    private CoroutineHandle pump;
    private float nextUpdate;
    private float ends;
    private int step = -1;
    private bool blocked;
    private bool historyUnavailable;
    private static float Now => Time.realtimeSinceStartup;
    private static bool Active => WarmupManager.Instance.IsStandardWarmup && Round.IsRoundInProgress;

    private sealed class Visitor
    {
        internal readonly Player Player;
        internal readonly ReferenceHub Hub;
        internal readonly string UserId;
        internal readonly string Key;
        internal readonly float ReadyAt = Now + 3;
        internal int Lane;
        internal RoleTypeId? Assigning;
        internal bool Pounced, LoadoutCleared;
        internal Visitor(Player player)
        {
            Player = player;
            Hub = player.ReferenceHub;
            UserId = player.UserId;
            using var sha = SHA256.Create();
            Key = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(UserId)));
        }
        internal bool Valid => Hub != null && ReferenceEquals(Player.ReferenceHub, Hub)
            && Eligible(Player) && Player.UserId == UserId;
    }

    internal SurfaceTour(BotRoundControl.BotRoundControlPlugin plugin, IHintDisplayProvider display)
    {
        hints = display;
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

    private static bool Eligible(Player player) => WarmupParticipation.IsParticipant(player)
        && (player.Role == RoleTypeId.Spectator || player.RoleBase is IFpcRole)
        && !DuelIntegration.Owns(player.ReferenceHub);

    internal void Enable()
    {
        hints.Enable();
        PlayerEvents.Joined += Joined;
        PlayerEvents.Left += Left;
        PlayerEvents.ChangedRole += Changed;
        PlayerEvents.Spawning += Spawning;
        PlayerEvents.Hurting += Hurting;
        PlayerEvents.PickingUpItem += PickingUp;
        PlayerEvents.PickingUpArmor += PickingUpArmor;
        PlayerEvents.Escaping += Escaping;
        ServerEvents.RoundRestarted += Restart;
        WarmupManager.Instance.ModeChanged += ModeChanged;
        pump = Timing.RunCoroutine(Pump());
    }

    internal void Disable()
    {
        Timing.KillCoroutines(pump);
        PlayerEvents.Joined -= Joined;
        PlayerEvents.Left -= Left;
        PlayerEvents.ChangedRole -= Changed;
        PlayerEvents.Spawning -= Spawning;
        PlayerEvents.Hurting -= Hurting;
        PlayerEvents.PickingUpItem -= PickingUp;
        PlayerEvents.PickingUpArmor -= PickingUpArmor;
        PlayerEvents.Escaping -= Escaping;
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

    internal bool Command(Player player, bool skip, out string response)
    {
        response = "地表导览仅在标准热身期间开放。";
        if (blocked || !Eligible(player) || !Active || (!skip && !HsmAdapter.Hints.IsReady)) return false;
        var current = waiting.FirstOrDefault(v => ReferenceEquals(v.Player, player));
        if (skip)
        {
            if (current == null && !group.TryGetValue(player.ReferenceHub, out current))
            {
                response = "你没有参加导览。输入 .tour 报名。";
                return false;
            }
            Remember(current);
            Release(current, true);
            response = "已退出导览。输入 .tour 可再次参加。";
            return true;
        }
        response = "你已报名。输入 .tour skip 退出。";
        if (current != null || Owns(player.ReferenceHub)) return false;
        if (replayAfter.TryGetValue(player.UserId, out float after) && Now < after)
        {
            response = $"请在 {Mathf.CeilToInt(after - Now)} 秒后再报名。";
            return false;
        }
        return Enqueue(new Visitor(player));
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
        if (visitor.Assigning == RoleTypeId.Scp953) ev.SetSpawnpoint(TourRoute.Lane(visitor.Lane));
        else ev.SetSpawnpoint(route.GateA);
    }

    private void Hurting(PlayerHurtingEventArgs ev)
    {
        if (Owns(ev.Player.ReferenceHub) || (ev.Attacker != null && Owns(ev.Attacker.ReferenceHub)))
            ev.IsAllowed = false;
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
        Player player = visitor.Player;
        if (visitor.Hub == null || player.IsDestroyed) return;
        hints.Remove(player, Tag);
        if (!participating || !restore || !visitor.Valid) return;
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
        voice.Close();
        route.Clear();
        step = -1;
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
            if (step >= 0) Reset(false);
            return;
        }
        if (step >= 0 && group.Count == 0)
        {
            voice.Close();
            route.Clear();
            step = -1;
        }
        if (waiting.Count == 0 && step < 0) return;
        foreach (var visitor in group.Values.ToArray())
        {
            if (!visitor.Valid) Release(visitor, false);
            else if (step >= 3) ObserveFox(visitor);
        }
        if (Now < nextUpdate) return;
        nextUpdate = Now + 0.5f;
        int place = 0;
        foreach (var visitor in waiting.ToArray())
        {
            if (!visitor.Valid)
            {
                if (Now >= visitor.ReadyAt) Release(visitor, false);
                continue;
            }
            Show(visitor, "地表导览与 SCP-953 体验", $"第 {place++ / BatchSize + 1} 组候场  ·  轮到你时将自动集合");
        }
        if (step < 0 && waiting.Count > 0 && Now >= waiting[0].ReadyAt)
        {
            route.Prepare();
            voice.Open();
            foreach (var visitor in waiting.Where(v => v.Valid).Take(BatchSize).ToArray())
            {
                waiting.Remove(visitor);
                visitor.Lane = group.Count;
                group.Add(visitor.Hub, visitor);
                replayAfter[visitor.UserId] = Now + 90;
            }
            Advance();
        }
        else if (step >= 0 && Now >= ends) Advance();
        foreach (var visitor in group.Values) Guide(visitor);
    }
}
