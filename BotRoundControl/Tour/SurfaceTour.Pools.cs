#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CustomPlayerEffects;
using InventorySystem.Items;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp953;
using PlayerStatsSystem;
using SCPSLBot.Infrastructure;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;
using Grapple = PlayerRoles.PlayableScps.Scp953.Scp953GrapplePhysicsSimulator;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private sealed partial class Visitor
    {
        internal Pool? Pool;
        internal bool ReturnRequested, FinishRequested, Down;
        internal int Kills;
    }

    private sealed class Pool
    {
        internal readonly PracticeRoom Room;
        internal readonly List<Visitor> Members = new();
        internal readonly List<Actor> Actors = new();
        internal int ActorLimit => Room.Guard ? 1 : Room.Capacity;
        internal bool NeedsActor => Actors.Count < ActorLimit;
        internal readonly int Number;
        internal Pool(TourPlace place)
        {
            Number = place.Room + 1;
            Room = new PracticeRoom(place.Activity, place.Room);
        }
    }

    private readonly Dictionary<(Activity, int), Pool> pools = new();
    private readonly Dictionary<ReferenceHub, Actor> poolActors = new(ManagedReferenceComparer<ReferenceHub>.Instance);

    private static bool InPool(Visitor v) => v.Step is Lesson.Sandbox or Lesson.Defend;

    private void JoinPool(Visitor v)
    {
        var key = (v.Place.Activity, v.Place.Room);
        bool create = !pools.TryGetValue(key, out var pool);
        if (create) pools.Add(key, pool = new Pool(v.Place));
        v.Pool = pool!;
        v.LastDown = 0;
        pool!.Members.Add(v);
        v.Route.SetStart(pool.Room.Start(v.Place.Station));
        if (!create) return;
        pool.Room.Open(pool.Number, (player, point, exit) =>
        {
            if (ParticipantAt(player, point) is not { } visitor) return;
            if (exit == PracticeRoom.Exit.Surface) visitor.ExploreRequested = true;
            else if (exit == PracticeRoom.Exit.Combat) visitor.FinishRequested = true;
            else visitor.ReturnRequested = true;
        }, (player, point, type, name) =>
        {
            if (ParticipantAt(player, point) is { } visitor) TakeSupply(visitor, type, name);
        });

        Visitor? ParticipantAt(Player player, Vector3 point) =>
            Active && group.TryGetValue(player.ReferenceHub, out var visitor) && visitor.Valid
            && ReferenceEquals(player, visitor.Player) && ReferenceEquals(visitor.Pool, pool)
            && InPool(visitor) && !visitor.Joining && Vector3.Distance(player.Position, point) <= 3 ? visitor : null;
    }

    private static void TakeSupply(Visitor v, ItemType type, string name)
    {
        if (v.Down || v.HeldBy != null || v.ReturnRequested || v.FinishRequested || Now >= v.Deadline) return;
        var player = v.Player;
        if (v.Step == Lesson.Defend && player.Role != RoleTypeId.FacilityGuard) return;
        if (v.Step == Lesson.Sandbox && (player.RoleBase is not Scp953Role { FullyDisguised: true } fox
            || !fox.TargetDisguiseSafe.InventoryEnabled || !Scp953Utils.ValidateItemTypeForPickup(type)))
        {
            v.Feedback = "按 Z 选择人类伪装，即可取用道具";
            v.FeedbackUntil = Now + 3;
            return;
        }
        if (player.CurrentItem?.Base is InventorySystem.Items.Usables.UsableItem { IsUsing: true }) return;
        var item = player.Items.FirstOrDefault(existing => existing.Type == type) ?? player.AddItem(type);
        if (item != null) player.CurrentItem = item;
        v.Feedback = item == null ? "背包已满" : v.Step == Lesson.Sandbox
            ? $"{name}  ·  伪装道具，可反复使用" : $"{name}  ·  可重复领取";
        v.FeedbackUntil = Now + 2;
    }

    // Revealing drops a disguise's inventory without the manual drop event.
    // This callback runs before native pickup creation, while the fox still owns the kit.
    private void ReclaimSupplies(ReferenceHub hub)
    {
        if (group.TryGetValue(hub, out var v) && v.Pool != null && !v.Player.IsDestroyed)
            v.Player.ClearInventory();
    }

    private void LeavePool(Visitor v)
    {
        if (v.Pool is not { } pool) return;
        foreach (var actor in pool.Actors)
            if (actor.Prey == v) StopEncounter(actor);
        v.Pool = null;
        if (v.Hub != null && !v.Player.IsDestroyed && v.Player.Role == RoleTypeId.FacilityGuard)
        {
            v.Player.DisableEffect<Hexed>();
            v.Player.DisableEffect<Concussed>();
            v.Player.DisableEffect<Flashed>();
        }
        pool.Members.Remove(v);
        if (pool.Members.Count == 0)
        {
            pools.Remove((v.Place.Activity, v.Place.Room));
            foreach (var actor in pool.Actors) RemoveActor(actor);
            pool.Room.Clear();
        }
        else if (v.Hub != null)
        {
            foreach (var actor in pool.Actors)
                if (actor.Hub != null && Grapple.Instances.Any(g => g != null && g.IsDragged
                    && g.AttackerNetId == v.Hub.netId && g.VictimAliveNetId == actor.Hub.netId))
                    RetireBody(actor.Hub);
        }
        v.Place.LeavePractice();
    }

    private void UpdatePools()
    {
        foreach (var pool in pools.Values.ToArray())
        {
            try
            {
                pool.Room.MaintainDisplays();
                UpdateActors(pool);
            }
            catch (Exception ex) { ClosePool(pool, ex); }
        }
    }

    private void ClosePool(Pool pool, Exception ex)
    {
        Logger.Error("[SurfaceTour] Practice room unavailable: " + ex);
        foreach (var member in pool.Members.ToArray()) Release(member, true);
    }

    private static bool InFight(Visitor v) => v.Step == Lesson.Defend && !v.Down && v.Valid
        && v.Player.Role == RoleTypeId.FacilityGuard && v.Pool is { } pool
        && pool.Room.Inside(v.Player.Position) && v.Player.Position.z >= pool.Room.Line;

    // Native area effects can reach through the line, even when damage is disabled.
    private void GuardEffect(PlayerEffectUpdatingEventArgs ev)
    {
        if (ev.Intensity > 0 && ev.Effect is Hexed or Flashed or Concussed
            && group.TryGetValue(ev.Player.ReferenceHub, out var v)
            && (v.Step == Lesson.Pair || (v.Step == Lesson.Defend && !InFight(v))))
            ev.IsAllowed = false;
    }

    private bool AllowPoolHit(ReferenceHub attacker, ReferenceHub target, DamageHandlerBase damage)
    {
        if (group.TryGetValue(attacker, out var v) && poolActors.TryGetValue(target, out var actor)
            && ReferenceEquals(v.Pool, actor.Pool))
            return (v.Step == Lesson.Sandbox && damage is Scp953DamageHandler)
                || (InFight(v) && damage is FirearmDamageHandler);
        return poolActors.TryGetValue(attacker, out actor) && group.TryGetValue(target, out v)
            && ReferenceEquals(v.Pool, actor.Pool) && InFight(v) && damage is Scp953DamageHandler;
    }

    private void Dying(PlayerDyingEventArgs ev)
    {
        if (ev.Attacker == null) return;
        if (poolActors.TryGetValue(ev.Attacker.ReferenceHub, out var fox)
            && group.TryGetValue(ev.Player.ReferenceHub, out var guard)
            && guard.Step == Lesson.Defend && ReferenceEquals(guard.Pool, fox.Pool))
        {
            // A training knockout never hands the visitor to the warmup respawner.
            ev.IsAllowed = false;
            guard.Player.Health = 100;
            guard.Down = true;
        }
        else if (ev.IsAllowed && poolActors.TryGetValue(ev.Player.ReferenceHub, out var actor)
            && group.TryGetValue(ev.Attacker.ReferenceHub, out var v) && ReferenceEquals(v.Pool, actor.Pool))
            v.Kills++;
    }

    private void ResetParticipant(Visitor v)
    {
        v.Invitation.Clear();
        v.Down = false;
        var p = v.Player;
        if (v.Place.Activity == Activity.Guard)
        {
            Assign(v, RoleTypeId.FacilityGuard);
            p.Health = 100;
            p.DisableEffect<SpawnProtected>();
            p.CurrentItem = p.AddItem(ItemType.GunE11SR) ?? throw new InvalidOperationException("Practice kit unavailable.");
            p.SetAmmo(ItemType.Ammo556x45, 180);
        }
        else Assign(v, RoleTypeId.Scp953);
        FaceStart(v);
    }

    private static string FoxPrompt(Visitor v, Pool pool)
    {
        if (v.Player.RoleBase is not Scp953Role fox) return "";
        if (Grapple.TryGetDraggedInstance(v.Hub, out var hold) && hold.VictimsFate == Grapple.Fate.DraggedAlive)
            return "移动拖走假人  ·  左键击杀  ·  右键夺取身份";
        if (fox.FullyDisguised && fox.SubroutineModule.TryGetSubroutine<Scp953BewitchAbility>(out var spell))
        {
            float range = spell.AbilityRange * spell.AbilityRange;
            int nearby = pool.Actors.Count(a => a.SpawnAt == 0 && a.Hub != null && a.Hub.IsAlive()
                && fox.SqrDistanceTo(a.Hub) < range);
            string key = spell.Cooldown.IsReady ? "按住 F 魅惑" : $"魅惑冷却 {Mathf.CeilToInt(spell.Cooldown.Remaining)} 秒";
            return $"魅惑范围内 {nearby} 人  ·  {key}  ·  R 显形";
        }
        // Hexed belongs to the victim. Another visitor may have applied it.
        int hexed = pool.Actors.Count(a => a.SpawnAt == 0 && a.Hub != null && a.Hub.IsAlive() && HexedTarget(a.Hub));
        return Hunting(fox)
            ? $"场内已诅咒 {hexed} 人  ·  按住右键蓄力，左键扑袭  ·  C 退出"
            : $"场内已诅咒 {hexed} 人  ·  Z 伪装  ·  R 切换形态  ·  C 狐狩  ·  左键爪击";
    }

    private void ObservePool(Visitor v, bool refresh)
    {
        var pool = v.Pool!;
        var p = v.Player;
        bool guard = pool.Room.Guard;
        if (v.HeldBy == null && (v.Down || !pool.Room.Inside(p.Position)))
        {
            if (guard && v.Down) v.LastDown = Now;
            ResetParticipant(v);
            if (!guard || pool.Actors.Count == 0 || pool.Actors[0].Attack != Attack.Inspect || pool.Actors[0].Prey != v)
            {
                v.Feedback = guard ? "你已重生  ·  跨过红线重新加入对抗" : "已回到起点";
                v.FeedbackUntil = Now + 2;
            }
        }
        if (v.ReturnRequested || v.FinishRequested)
        {
            v.Invitation.Clear();
            if (v.HeldBy != null || Grapple.TryGetDraggedInstance(v.Hub, out _))
            {
                Show(v, "训练场", "擒抱结束后即可离开");
                return;
            }
            if (v.FinishRequested)
            {
                if (!v.PracticeOnly) Remember(v);
                Release(v, true);
                p.SendBroadcast("训练完成  ·  已返回人机战斗", 5);
                return;
            }
            v.ReturnRequested = false;
            v.Kills = 0;
            v.FeedbackUntil = 0;
            LeavePool(v);
            EnterGallery(v);
            return;
        }
        if (!guard && p.RoleBase is Scp953Role fox) Refill(v, fox);
        UpdateInvitation(v);
        if (!refresh) return;
        string title = guard ? "警卫  /  对抗 1 名 953 假人" : "扮演 953  /  科学家是假人";
        string info = guard
            ? GuardPrompt(v, pool)
            : FoxPrompt(v, pool);
        if (Now < v.FeedbackUntil) info = v.Feedback;
        string footer = (guard ? "起点后方补给台" : "起点后方道具台") +
            "  ·  两侧绿色出口返回地表  ·  .tour retry 重置";
        if (CanTransfer && !v.Invitation.Visible && Now - v.Since >= InviteAfter) footer += "  ·  回到起点面向场内可加入 SR1";
        if (v.Deadline - Now < 45) footer = $"剩余 {Mathf.CeilToInt(v.Deadline - Now)} 秒  ·  " + footer;
        Show(v, $"{title}  ·  玩家 {pool.Members.Count}/{pool.Room.Capacity}  ·  击杀 {v.Kills}", info, footer);
    }
}
