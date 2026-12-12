#nullable enable
using System;
using System.Linq;
using CustomPlayerEffects;
using LabApi.Features.Wrappers;
using Mirror;
using NetworkManagerUtils.Dummies;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.PlayableScps.Scp953;
using UnityEngine;
using PlayerRoles.PlayableScps.Scp953.Disguises;
using Logger = LabApi.Features.Console.Logger;
using Grapple = PlayerRoles.PlayableScps.Scp953.Scp953GrapplePhysicsSimulator;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private sealed partial class Visitor
    {
        internal ReferenceHub? Target;
        internal Grapple? Hold;
        internal float CaughtAt, CaughtZ;
        internal float Line => Route.Start.z + 11;
        internal bool Jumped;
        internal float TargetReady;
        internal bool PendingSpawn;
        internal bool Slashed;
        internal float ResolvedAt;
    }

    private static bool Hunting(Scp953Role fox) =>
        fox.SubroutineModule.TryGetSubroutine<Scp953FoxHuntAbility>(out var hunt) && hunt.IsHunting.FullyTrue;

    private static bool HexedTarget(Visitor v) =>
        v.Target != null && v.Target.playerEffectsController.GetEffect<Hexed>().IsEnabled;

    private static bool AllowsHit(Visitor v, Scp953DamageHandler hit) =>
        hit.DamageType == Scp953DamageType.Grappled ||
        (v.Step == Lesson.Slash && hit.DamageType == Scp953DamageType.Slash && HexedTarget(v));

    private static void FaceStart(Visitor v) =>
        TourRoute.Face(v.Player, v.Route.Start, v.Route.Start + Vector3.forward);

    private static void PlaceTarget(Visitor v, bool scientist)
    {
        ClearTarget(v);
        FaceStart(v);
        Vector3 point = v.Route.Start + Vector3.forward * (scientist ? 1.65f : 6);
        if (!TourRoute.Supported(point)) throw new InvalidOperationException("Target position unavailable.");
        v.Target = DummyUtils.SpawnDummy(scientist ? "林博士" : v.LastTrial ? "警卫 02" : "警卫 01");
        if (v.Target == null) throw new InvalidOperationException("Dummy unavailable.");
        // Let Mirror finish advertising the new hub and its stats before changing role.
        v.PendingSpawn = true;
        v.TargetReady = Now + 0.5f;
        v.Jumped = false;
        v.Slashed = false;
        v.ResolvedAt = 0;
    }

    private static void SpawnTarget(Visitor v)
    {
        bool scientist = v.Step == Lesson.Bewitch;
        var hub = v.Target!;
        var point = v.Route.Start + Vector3.forward * (scientist ? 1.65f : 6);
        hub.roleManager.ServerSetRole(scientist ? RoleTypeId.Scientist : RoleTypeId.FacilityGuard,
            RoleChangeReason.RemoteAdmin, RoleSpawnFlags.None,
            role => ((FpcStandardRoleBase)role).FpcModule.Position = point);
        Player player = Player.Get(hub);
        player.ClearInventory();
        player.DisableEffect<SpawnProtected>();
        TourRoute.Face(player, point, v.Route.Start);
        v.PendingSpawn = false;
    }

    private static void ClearTarget(Visitor v)
    {
        var hub = v.Target;
        var hold = v.Hold;
        v.Target = null;
        v.PendingSpawn = false;
        v.Hold = null;
        if (ReferenceEquals(hub, null)) return;
        // A skip can arrive between native contact and our next observation.
        if (hold == null && v.Hub != null && hub != null && Grapple.TryGetDraggedInstance(v.Hub, out var pending)
            && pending.VictimAliveNetId == hub.netId) hold = pending;
        if (hold != null)
        {
            // The server keeps the simulator for late joiners. We remove its
            // practice ragdoll, so retire this exact simulator before its bones
            // disappear. Unity's OnDestroy runs only at the end of the frame.
            if (hold.IsDragged) hold.VictimsFate = Grapple.Fate.Abandoned;
            Grapple.Instances.Remove(hold);
            UnityEngine.Object.Destroy(hold.gameObject);
        }
        foreach (var body in Ragdoll.List.Where(r => !r.IsDestroyed && ReferenceEquals(r.Base.Info.OwnerHub, hub)).ToArray())
            body.Destroy();
        if (hub != null) NetworkServer.Destroy(hub.gameObject);
    }

    private static void ResetTrial(Visitor v, string reason, string clip)
    {
        v.Feedback = reason;
        v.FeedbackUntil = Now + 3;
        if (v.Step is Lesson.Mask or Lesson.Conceal) { FaceStart(v); Enter(v, v.Step, clip); return; }
        bool first = v.Step is Lesson.Bewitch or Lesson.Slash;
        PlaceTarget(v, first);
        Enter(v, first ? Lesson.Bewitch : v.LastTrial ? Lesson.Final :
            v.Player.RoleBase is Scp953Role { FullyRevealed: true } ? Lesson.Hunt : Lesson.Reveal, clip);
    }

    private static void Practice(Visitor v, Scp953Role fox)
    {
        if (!v.Route.Inside(v.Player.Position)) { FaceStart(v); return; }
        if (fox.FullyDisguised && v.Player.Items.Any()) v.Player.ClearInventory();
        if (v.Hub.playerStats.TryGetModule<EssenceStat>(out var essence) && (fox.FullyDisguised || essence.CurValue < 50))
            essence.CurValue = essence.MaxValue;

        if (v.PendingSpawn && v.Target != null)
        {
            if (Now >= v.TargetReady) SpawnTarget(v);
            return;
        }
        if (v.Step == Lesson.Mask)
        {
            // Before the starting form is assigned, TargetDisguiseSafe returns the
            // reveal fallback. Only count a second, different completed form.
            if (!fox.FullyDisguised || fox.CurDisguiseProcess.Target is not { } form) return;
            v.InitialMask ??= form;
            if (ReferenceEquals(v.InitialMask, form)) return;
            PlaceTarget(v, true);
            Enter(v, Lesson.Bewitch);
            return;
        }
        if (v.Step is Lesson.Drag or Lesson.Steal) { ObserveDrag(v, fox); return; }
        if (v.Step == Lesson.Conceal)
        {
            if (!fox.FullyDisguised) return;
            PlaceTarget(v, false);
            Enter(v, Lesson.Reveal);
            return;
        }
        if (v.Target == null) { ResetTrial(v, "目标已重置", ""); return; }
        bool hexed = HexedTarget(v);
        bool hunting = Hunting(fox);
        if (v.Step == Lesson.Bewitch)
        {
            // Fox Hunt also inflicts Hexed. Require a real Bewitch activation here.
            if (hexed && fox.SubroutineModule.TryGetSubroutine<Scp953BewitchAbility>(out var spell)
                && !spell.Cooldown.IsReady && v.Target.playerEffectsController.GetEffect<Concussed>().IsEnabled)
                Enter(v, Lesson.Slash);
            return;
        }
        if (v.Step == Lesson.Slash)
        {
            if (v.Slashed)
            {
                ClearTarget(v);
                Enter(v, Lesson.Conceal);
            }
            else if (!hexed) ResetTrial(v, "诅咒已消失  ·  重新伪装后再魅惑", "expired");
            return;
        }
        if (v.Step == Lesson.Reveal && fox.FullyRevealed) Enter(v, Lesson.Hunt);
        if (v.Step is Lesson.Hunt or Lesson.Final && hunting && hexed)
            Enter(v, Lesson.Pounce, v.LastTrial ? "" : "pounce");
        if (!fox.SubroutineModule.TryGetSubroutine<Scp953PounceAbility>(out var leap)) return;
        if (leap.State == Scp953PounceState.LandGrapple && Grapple.TryGetDraggedInstance(v.Hub, out var hold)
            && hold.VictimAliveNetId == v.Target.netId)
        {
            v.Hold = hold;
            v.CaughtAt = Now;
            v.CaughtZ = v.Player.Position.z;
            Enter(v, Lesson.Drag);
            return;
        }
        if (leap.State == Scp953PounceState.Triggered) { v.Jumped = true; return; }
        if (v.Jumped || leap.State is Scp953PounceState.LandMiss or Scp953PounceState.LandHitRegular)
            ResetTrial(v, "扑袭未命中  ·  对准警卫的上身", "miss");
        else if (v.Step == Lesson.Pounce && (!hexed || !hunting))
            ResetTrial(v, "重新进入狐狩，诅咒警卫", "expired");
    }

    private static void ObserveDrag(Visitor v, Scp953Role fox)
    {
        // While the victim is held, the server simulator keeps the victim's FPC
        // at the attacker's position. Require both to cross the stripe alive.
        if (v.Hold != null && v.Hold.VictimsFate == Grapple.Fate.DraggedAlive && v.Target != null)
        {
            if (v.Step == Lesson.Drag && v.Player.Position.z >= v.Line && v.Target.GetPosition().z >= v.Line
                && v.Player.Position.z - v.CaughtZ >= 2 && Now - v.CaughtAt < 6)
                Enter(v, Lesson.Steal, v.LastTrial ? "" : "steal");
            return;
        }
        // The native identity transition can outlive the two-second decision
        // animation. Record the actual resolution time before waiting for it.
        if (v.ResolvedAt == 0) v.ResolvedAt = Now;
        if (!v.LastTrial && Now - v.ResolvedAt < 2.5f && !fox.FullyDisguised) return;
        float elapsed = v.ResolvedAt - v.CaughtAt;
        bool stolen = fox.FullyDisguised && fox.TargetDisguiseSafe is Scp953RoleDisguise { TargetRole: RoleTypeId.FacilityGuard }
            && fox.SubroutineModule.TryGetSubroutine<Scp953DisguiseController>(out var mask) && mask.HasStolenNickname;
        Logger.Info($"[SurfaceTour] resolved lane={v.Lane} dragged={v.Step == Lesson.Steal} stolen={stolen} elapsed={elapsed:F1}");
        if (v.Step == Lesson.Drag || v.ResolvedAt - v.Since < (stolen ? 1.8f : 1.3f)) { ResetTrial(v, "先拖过橙线，再选择", "early"); return; }
        if (v.LastTrial)
        {
            // The game also chooses Kill on timeout. A deliberate Kill resolves
            // after a 1.5 s animation, before that automatic choice can finish.
            if (!fox.FullyRevealed || elapsed >= 7.4f || v.Target == null || v.Target.IsAlive())
            { ResetTrial(v, "拖过橙线后，及时按左键击杀", ""); return; }
            ClearTarget(v);
            Enter(v, Lesson.Finish);
            return;
        }
        if (!stolen) { ResetTrial(v, "拖过橙线后，按右键夺取身份", "wrong"); return; }
        v.LastTrial = true;
        PlaceTarget(v, false);
        Enter(v, Lesson.Final);
    }
}
