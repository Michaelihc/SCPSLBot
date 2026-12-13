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
    private sealed partial class Actor
    {
        internal readonly Pool Pool;
        internal readonly int Index;
        internal readonly ReferenceHub Hub;
        internal float SpawnAt = Now + 0.5f;
        internal float ReactUntil, StrikeAt, LastMove;
        internal Vector3 Goal;
        internal float TurnAt;
        internal bool Fleeing, Sprint;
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
        StopEncounter(actor);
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
                StopEncounter(actor);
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
        actor.SpawnAt = actor.ReactUntil = actor.StrikeAt = actor.TurnAt = 0;
        actor.Goal = point;
        actor.LastMove = Now;
        if (hub.roleManager.CurrentRole is Scp953Role fox)
        {
            var player = Player.Get(hub);
            actor.Guards = actor.Pool.Members.Count;
            player.Health = FoxHealth(actor.Guards);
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
            if (room.Guard ? !InFight(member) : !ScaresScientists(member)) continue;
            float d = Vector3.Distance(position, member.Player.Position);
            // Prefer a guard who hasn't fallen yet. At equal priority, take the closest.
            if (nearest != null && (member.LastDown > nearest.LastDown ||
                (member.LastDown == nearest.LastDown && d >= distance))) continue;
            nearest = member;
            distance = d;
        }
        Vector3 destination = room.Target(actor.Index);
        Vector3 look = room.Start(actor.Index);
        float speed = 2.6f;
        if (hub.roleManager.CurrentRole is Scp953Role fox)
        {
            var player = Player.Get(hub);
            if (actor.Guards != pool.Members.Count)
            {
                // Late arrivals share the current fight, including damage already dealt.
                player.Health = Mathf.Max(1, player.Health * FoxHealth(pool.Members.Count) / FoxHealth(actor.Guards));
                actor.Guards = pool.Members.Count;
            }
            // The first human form grants its native inventory on Update.
            // Reclaim it before a reveal or death can leave items on the floor.
            if (hub.inventory.UserInventory.Items.Count > 0) player.ClearInventory();
            if (player.HumeShield > 0) player.HumeShield = 0;
            var essence = hub.playerStats.GetModule<EssenceStat>();
            if (essence.CurValue < essence.MaxValue) essence.CurValue = essence.MaxValue;
            (destination, look, speed) = HuntGuard(actor, fox, position, nearest, distance);
        }
        else
        {
            RunScientist(actor, position, nearest, distance);
            destination = look = actor.Goal;
            speed = actor.Sprint ? 4.4f : 2.5f;
        }

        Vector3 heading = look - position;
        if (heading.sqrMagnitude > 0.01f)
            Player.Get(hub).LookRotation = new Vector2(0, Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg);
        var next = Vector3.MoveTowards(position, room.OnFloor(destination), dt * speed);
        fpc.CurrentMovementState = actor.Sprint ? PlayerMovementState.Sprinting : PlayerMovementState.Walking;
        fpc.Motor.ReceivedPosition = new RelativePosition(next);
    }

    private static bool ScaresScientists(Visitor member) =>
        member.Step == Lesson.Sandbox && member.Valid && member.Player.RoleBase is Scp953Role fox
        && !(fox.FullyDisguised && fox.TargetDisguiseSafe is Scp953RoleDisguise { FpcRole: HumanRole });

    // Pick a leg of the run, not a new direction every tick. A human disguise lets
    // players approach a moving group without scattering it before Bewitch.
    private static void RunScientist(Actor actor, Vector3 position, Visitor? threat, float distance)
    {
        bool alarm = distance < 6 || HexedTarget(actor.Hub) || Now < actor.ReactUntil;
        if (Now < actor.TurnAt && (!alarm || actor.Fleeing)) return;
        actor.Fleeing = alarm;
        actor.Sprint = alarm || UnityEngine.Random.value < 0.35f;
        Vector3 away = threat == null ? Vector3.zero : (position - threat.Player.Position).normalized;
        float phase = UnityEngine.Random.Range(0, 2 * Mathf.PI);
        float best = float.NegativeInfinity;
        var room = actor.Pool.Room;
        for (int i = 0; i < 8; i++)
        {
            float angle = phase + i * Mathf.PI / 4;
            var point = room.RunnerPoint(position.x + 7 * Mathf.Cos(angle), position.z + 7 * Mathf.Sin(angle));
            var leg = point - position;
            // Take a side exit when cornered and spread runners across different
            // destinations. Between chases their paths cross near the middle.
            float score = leg.magnitude + (alarm ? Vector3.Dot(leg, away) : -0.65f * Vector3.Distance(point, room.Target(0)))
                + UnityEngine.Random.Range(0f, 2f);
            foreach (var other in actor.Pool.Actors)
                if (other != actor && other.SpawnAt == 0 && (other.Goal - point).sqrMagnitude < 4) score -= 5;
            if (score <= best) continue;
            actor.Goal = point;
            best = score;
        }
        actor.TurnAt = Now + (actor.Sprint ? UnityEngine.Random.Range(1.1f, 1.8f) : UnityEngine.Random.Range(2f, 3.1f));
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
