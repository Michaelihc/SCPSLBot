#nullable enable
using System;
using System.Linq;
using LabApi.Features.Wrappers;
using Mirror;
using NetworkManagerUtils.Dummies;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp953;
using PlayerRoles.PlayableScps.Scp953.Disguises;
using RelativePositioning;
using SCPSLBot.AI.FirstPersonControl.Combat.ScpAbilities;
using Logger = LabApi.Features.Console.Logger;
using UnityEngine;
using Utils.Networking;
using Grapple = PlayerRoles.PlayableScps.Scp953.Scp953GrapplePhysicsSimulator;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private sealed class Actor
    {
        internal readonly Pool Pool;
        internal readonly int Index;
        internal readonly ReferenceHub Hub;
        internal float SpawnAt = Now + 0.5f;
        internal float ReactUntil, StrikeAt, LastMove;
        internal Actor(Pool pool, int index)
        {
            Pool = pool;
            Index = index;
            Hub = DummyUtils.SpawnDummy(pool.Room.Guard ? "训练假人 · 953" : $"科学家假人 {index + 1:00}");
            if (Hub == null) throw new InvalidOperationException("Training dummy unavailable.");
        }
    }

    private void RemoveActor(Actor actor)
    {
        poolActors.Remove(actor.Hub);
        if (actor.Hub == null) return;
        RetireBody(actor.Hub);
        NetworkServer.Destroy(actor.Hub.gameObject);
    }

    // A new hub's Start broadcasts every current disguise before Update commits
    // a newly assigned fox's first form. Add hubs only after ALL role changes
    // this tick, including retries, other rooms and the gallery performer.
    private void AddDummies()
    {
        if ((!galleryOpen || performer != null) && !pools.Values.Any(p => p.NeedsActor) &&
            !group.Values.Any(v => v.PendingRole.HasValue && v.Targets.Count == 0)) return;
        foreach (var hub in ReferenceHub.AllHubs)
            if (hub != null && hub.roleManager.CurrentRole is Scp953Role fox
                && fox.SubroutineModule.TryGetSubroutine<Scp953DisguiseController>(out var forms)
                && forms.CurrentDisguise == null) return;

        if (galleryOpen && performer == null)
        {
            performer = DummyUtils.SpawnDummy("演示假人 · 953");
            changeAt = Now + 0.5f;
        }
        foreach (var v in group.Values.ToArray())
        {
            if (!v.PendingRole.HasValue || v.Targets.Count > 0) continue;
            try { AddTargets(v); }
            catch (Exception ex)
            {
                Logger.Error("[SurfaceTour] Training target unavailable: " + ex);
                Release(v, true);
            }
        }
        // One new hub per room per tick. Subsequent lives reuse the connection.
        foreach (var pool in pools.Values.ToArray())
        {
            var actors = pool.Actors;
            if (!pool.NeedsActor) continue;
            try
            {
                int index = Enumerable.Range(0, pool.ActorLimit).First(i => actors.All(a => a.Index != i));
                var actor = new Actor(pool, index);
                actors.Add(actor);
                poolActors.Add(actor.Hub, actor);
            }
            catch (Exception ex) { ClosePool(pool, ex); }
        }
    }

    private void UpdateActors(Pool pool)
    {
        var actors = pool.Actors;
        for (int i = actors.Count - 1; i >= 0; i--)
        {
            if (actors[i].Hub != null) continue;
            RemoveActor(actors[i]);
            actors.RemoveAt(i);
        }
        foreach (var actor in actors)
        {
            var hub = actor.Hub;
            if (Grapple.ActivelyDraggedInstances.Any(g => g != null && g.VictimAliveNetId == hub.netId)) continue;
            if (actor.SpawnAt > 0)
            {
                if (Now >= actor.SpawnAt) SpawnPoolActor(actor);
                continue;
            }
            if (!hub.IsAlive() || !pool.Room.Inside(hub.GetPosition()))
            {
                actor.SpawnAt = Now + 3;
                continue;
            }
            MoveActor(actor);
        }
    }

    private static void SpawnPoolActor(Actor actor)
    {
        var room = actor.Pool.Room;
        var hub = actor.Hub;
        Vector3 point = room.Target(actor.Index);
        if (!TourRoute.Supported(point)) throw new InvalidOperationException("Training floor unavailable.");
        RetireBody(hub);
        SpawnActor(hub, room.Guard ? RoleTypeId.Scp953 : RoleTypeId.Scientist, point, room.Start(actor.Index));
        actor.SpawnAt = actor.ReactUntil = actor.StrikeAt = 0;
        actor.LastMove = Now;
        if (hub.roleManager.CurrentRole is Scp953Role fox)
        {
            var player = Player.Get(hub);
            player.Health = 180 + 70 * (actor.Pool.Members.Count - 1);
            if (fox.SubroutineModule.TryGetSubroutine<Scp953PolymorphicAbility>(out var forms)
                && Scp953DisguiseRegistry.TryGetDisguise(RoleTypeId.Scientist, out var scientist))
                forms.ServerRequestDisguise(scientist, useEssence: false, ClientDisguiseRequestType.DisguiseMenuSelf);
        }
    }

    private static void MoveActor(Actor actor)
    {
        var pool = actor.Pool;
        var room = pool.Room;
        var hub = actor.Hub;
        var fpc = ((IFpcRole)hub.roleManager.CurrentRole).FpcModule;
        var position = fpc.Position;
        float dt = Mathf.Clamp(Now - actor.LastMove, 0, 0.2f);
        actor.LastMove = Now;
        Visitor? nearest = null;
        float distance = float.MaxValue;
        foreach (var member in pool.Members)
        {
            if (room.Guard ? !InFight(member) : member.Step != Lesson.Sandbox || !member.Valid) continue;
            float d = Vector3.Distance(position, member.Player.Position);
            if (d >= distance) continue;
            nearest = member;
            distance = d;
        }
        Vector3 destination = room.Target(actor.Index);
        Vector3 look = room.Start(actor.Index);
        float speed = 2.6f;
        if (hub.roleManager.CurrentRole is Scp953Role fox)
        {
            var player = Player.Get(hub);
            // The first human form grants its native inventory on Update.
            // Reclaim it before a reveal or death can leave items on the floor.
            if (hub.inventory.UserInventory.Items.Count > 0) player.ClearInventory();
            if (player.HumeShield > 0) player.HumeShield = 0;
            var essence = hub.playerStats.GetModule<EssenceStat>();
            if (essence.CurValue < essence.MaxValue) essence.CurValue = essence.MaxValue;
            if (nearest != null)
            {
                look = nearest.Player.Position;
                destination = distance > 1.25f ? look : position;
                speed = fox.FullyRevealed ? 3.6f : 2.8f;
                if (distance < 3.2f && fox.SubroutineModule.TryGetSubroutine<Scp953BewitchAbility>(out var spell) && spell.CanActivate)
                    spell.ServerActivateAbility();
            }
            if (fox.FullyRevealed && fox.SubroutineModule.TryGetSubroutine<Scp953SlashAbility>(out var slash))
                Swing(actor, slash, distance);
        }
        else if (nearest != null)
        {
            look = nearest.Player.Position;
            if (Now < actor.ReactUntil && distance < 6 && Vector3.Distance(position, destination) < 1.4f)
            {
                destination = position + (position - look).normalized * 3;
                look = destination;
            }
            else if (Now < actor.ReactUntil) destination = position;
        }

        Vector3 heading = look - position;
        if (heading.sqrMagnitude > 0.01f)
            Player.Get(hub).LookRotation = new Vector2(0, Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg);
        var next = Vector3.MoveTowards(position, room.OnFloor(destination), dt * speed);
        fpc.CurrentMovementState = PlayerMovementState.Walking;
        fpc.Motor.ReceivedPosition = new RelativePosition(next);
    }

    // Wind up and resolve separately so a guard can dodge the real native hit.
    private static void Swing(Actor actor, Scp953SlashAbility slash, float distance)
    {
        if (actor.StrikeAt == 0)
        {
            if (distance > 1.65f || !slash.Cooldown.IsReady) return;
            var windup = ScpAbilityCommands.BeginPayload();
            windup.WriteRelativePosition(default);
            ScpAbilityCommands.Send(slash, windup);
            actor.StrikeAt = Now + slash.AttackDelay;
            return;
        }
        if (Now < actor.StrikeAt) return;
        actor.StrikeAt = 0;
        var hit = ScpAbilityCommands.BeginPayload();
        hit.WriteRelativePosition(new RelativePosition(actor.Hub.GetPosition()));
        hit.WriteLowPrecisionQuaternion(new LowPrecisionQuaternion(actor.Hub.PlayerCameraReference.rotation));
        ScpAbilityCommands.Send(slash, hit);
    }
}
