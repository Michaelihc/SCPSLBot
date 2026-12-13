#nullable enable
using CustomPlayerEffects;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp953;
using PlayerRoles.PlayableScps.Scp953.Disguises;
using SCPSLBot.AI.FirstPersonControl.Combat.ScpAbilities;
using UnityEngine;
using Grapple = PlayerRoles.PlayableScps.Scp953.Scp953GrapplePhysicsSimulator;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private enum Attack { Approach, Charge, Rush, Drag, Copy, Inspect, Claws }

    private sealed partial class Visitor
    {
        internal Actor? HeldBy;
        internal float LastDown, PracticeStarted;
    }

    private sealed partial class Actor
    {
        internal Attack Attack;
        internal int Guards;
        internal Visitor? Prey;
        internal float Until;
        internal Grapple? Carry;
    }

    private const float SoloPreview = 8, SharedPreview = 3;
    private static float FoxHealth(int guards) => 180 + 360 * (guards - 1);

    private static string GuardPrompt(Visitor v, Pool pool)
    {
        var actor = pool.Actors.Count == 0 ? null : pool.Actors[0];
        if (actor != null && actor.Prey == v)
        {
            if (actor.Attack == Attack.Inspect && CopiedGuard(actor)) return "看向红线前的警卫  ·  953 夺走了你的外貌和名字";
            if (actor.Attack is Attack.Drag or Attack.Copy) return "你被擒住了  ·  注意看它接下来会变成谁";
            if (InFight(v) && actor.Attack is Attack.Charge or Attack.Rush)
                return "你已被诅咒  ·  953 正在蓄力，向侧面躲开";
        }
        if (!InFight(v))
        {
            if (v.PracticeStarted > 0 && Now - v.PracticeStarted >= 45)
                return "跨过红线继续对抗  ·  准备好离开时输入 .tour done";
            return v.LastDown > 0 ? "你已重生  ·  跨过红线重新加入对抗" : "跨过红线开始对抗  ·  退回线后可休整";
        }
        if (actor?.Attack == Attack.Inspect && CopiedGuard(actor)) return "那名警卫是 953  ·  它刚夺走了队友的身份";
        if (HexedTarget(v.Hub)) return "你已被诅咒  ·  视听受扰，扑袭能擒住你";
        return "留意向你靠近的人  ·  倒下后回到起点";
    }

    private static bool CopiedGuard(Actor actor) =>
        actor.Hub != null && actor.Hub.roleManager.CurrentRole is Scp953Role fox && WearingGuardIdentity(fox);

    private static bool WearingGuardIdentity(Scp953Role fox) => fox.FullyDisguised &&
        fox.SubroutineModule.TryGetSubroutine<Scp953DisguiseController>(out var mask) && mask.HasStolenNickname &&
        mask.CurrentDisguise is Scp953RoleDisguise { TargetRole: RoleTypeId.FacilityGuard };

    private static void ReleaseGuard(Actor actor)
    {
        var carry = actor.Carry;
        actor.Carry = null;
        if (carry != null)
        {
            if (carry.IsDragged) carry.VictimsFate = Grapple.Fate.Abandoned;
            UnityEngine.Object.Destroy(carry.gameObject);
        }
        if (actor.Prey is not { } guard || guard.HeldBy != actor) return;
        guard.HeldBy = null;
        if (guard.Hub == null || guard.Player.IsDestroyed || guard.Player.Role != RoleTypeId.FacilityGuard) return;
        guard.Player.DisableEffect<Grappled>();
        guard.Down = true;
    }

    private static void StopEncounter(Actor actor)
    {
        if (!actor.Pool.Room.Guard) return;
        ReleaseGuard(actor);
        if (actor.Hub != null && actor.Hub.roleManager.CurrentRole is Scp953Role fox)
        {
            if (fox.SubroutineModule.TryGetSubroutine<Scp953PounceAbility>(out var leap))
            {
                leap.DummyEmulator.RemoveEntry(ActionName.Zoom);
                leap.State = Scp953PounceState.None;
            }
            if (fox.SubroutineModule.TryGetSubroutine<Scp953FoxHuntAbility>(out var hunt))
                hunt.IsHunting.TargetState = false;
        }
        actor.Prey = null;
        actor.Attack = Attack.Approach;
        actor.Sprint = false;
        actor.StrikeAt = 0;
    }

    private static (Vector3 destination, Vector3 look, float speed) HuntGuard(
        Actor actor, Scp953Role fox, Vector3 pos, Visitor? nearest, float distance)
    {
        var room = actor.Pool.Room;
        var home = room.Target(0);
        var modules = fox.SubroutineModule;
        if (!modules.TryGetSubroutine<Scp953PounceAbility>(out var leap)
            || !modules.TryGetSubroutine<Scp953FoxHuntAbility>(out var hunt)
            || !modules.TryGetSubroutine<Scp953GrappleHandler>(out var grab))
            throw new System.InvalidOperationException("Missing SCP-953 hunt abilities.");
        actor.Sprint = false;

        if (actor.Attack == Attack.Inspect)
        {
            var observer = room.Start(actor.Prey!.Place.Station);
            // Keep the full inspection window when nobody else is fighting.
            if (Now < actor.Until && (nearest == null || actor.Until - Now > SoloPreview - SharedPreview))
                return (room.OnFloor(observer + Vector3.forward * 3.8f), observer, 3.8f);
            actor.Prey = null;
            actor.Attack = Attack.Approach;
        }

        if (actor.Attack is Attack.Drag or Attack.Copy)
        {
            var guard = actor.Prey!;
            if (actor.Carry == null || !actor.Carry.IsDragged || !guard.Valid || Now >= actor.Until + 4)
            {
                bool copied = actor.Carry != null && actor.Carry.VictimsFate == Grapple.Fate.Disguised && guard.Valid;
                ReleaseGuard(actor);
                if (copied)
                {
                    actor.Attack = Attack.Inspect;
                    actor.Until = Now + SoloPreview;
                }
                else StopEncounter(actor);
                return (pos, room.Start(guard.Place.Station), 0);
            }
            if (actor.Attack == Attack.Drag && Now >= actor.Until)
            {
                // The dummy uses the same secondary action as a player choosing Disguise.
                grab.DummyEmulator.AddEntry(ActionName.Zoom, true);
                actor.Attack = Attack.Copy;
            }
            return (actor.Goal, actor.Goal, actor.Attack == Attack.Drag ? 2.8f : 0);
        }

        if (actor.Attack is Attack.Charge or Attack.Rush)
        {
            var guard = actor.Prey!;
            if (Now >= actor.Until || !InFight(guard) || !HexedTarget(guard.Hub))
            {
                StopEncounter(actor);
                actor.Attack = Attack.Claws;
            }
            else if (actor.Attack == Attack.Charge)
            {
                if (hunt.IsHunting.FullyTrue && !leap.IsKeyHeld)
                    leap.DummyEmulator.AddEntry(ActionName.Zoom, false);
                if (leap.IsTriggerReady)
                {
                    // Commit to the direction before moving. Sidestepping must work.
                    actor.Goal = room.OnFloor(pos + (guard.Player.Position - pos).normalized * 6);
                    actor.Attack = Attack.Rush;
                    actor.Until = Now + 1.25f;
                }
                return (pos, guard.Player.Position, 0);
            }
            else
            {
                if (Vector3.Distance(pos, guard.Player.Position) < 1.35f && leap.IsTriggerReady)
                {
                    // Native grapple drops the entire inventory. Reclaim the temporary
                    // practice kit first, then restore it when the guard returns.
                    guard.HeldBy = actor;
                    guard.Player.ClearInventory();
                    leap.DummyEmulator.RemoveEntry(ActionName.Zoom);
                    grab.ServerInitializeGrapple(guard.Hub);
                    Grapple.TryGetDraggedInstance(actor.Hub, out actor.Carry);
                    actor.Attack = Attack.Drag;
                    actor.Until = Now + 1.8f;
                    actor.Goal = Vector3.Distance(home, pos) > 3 ? home : room.OnFloor(pos + Vector3.back * 5);
                }
                actor.Sprint = true;
                return (actor.Goal, actor.Goal, 6);
            }
        }

        // A busy room may never empty. Resume disguise cycles once both skills recover.
        if (nearest == null || (actor.Attack == Attack.Claws && actor.StrikeAt == 0 &&
            fox.FullyRevealed && hunt.Cooldown.IsReady &&
            modules.TryGetSubroutine<Scp953BewitchAbility>(out var bewitch) && bewitch.Cooldown.IsReady))
        {
            actor.StrikeAt = 0;
            if ((fox.FullyRevealed || WearingGuardIdentity(fox))
                && modules.TryGetSubroutine<Scp953PolymorphicAbility>(out var forms)
                && Scp953DisguiseRegistry.TryGetDisguise(RoleTypeId.Scientist, out var scientist))
            {
                forms.ServerRequestDisguise(scientist, useEssence: false, ClientDisguiseRequestType.DisguiseMenuSelf);
                actor.Attack = Attack.Approach;
            }
            return (home, room.Start(0), 2.6f);
        }

        Vector3 target = nearest.Player.Position;
        if (distance < 3.2f && fox.FullyDisguised && modules.TryGetSubroutine<Scp953BewitchAbility>(out var spell))
        {
            if (spell.CanActivate) spell.ServerActivateAbility();
            else if (modules.TryGetSubroutine<Scp953PolymorphicAbility>(out var reveal))
            {
                reveal.ServerRequestReveal(useEssence: false);
                actor.Attack = Attack.Claws;
            }
        }
        if (fox.FullyRevealed && actor.Attack == Attack.Approach)
        {
            if (HexedTarget(nearest.Hub) && hunt.Cooldown.IsReady && ScpAbilityCommands.Send(hunt))
            {
                actor.Prey = nearest;
                actor.Attack = Attack.Charge;
                actor.Until = Now + leap.ChargeUpDuration + 3;
                return (pos, target, 0);
            }
            actor.Attack = Attack.Claws;
        }
        if (fox.FullyRevealed && modules.TryGetSubroutine<Scp953SlashAbility>(out var slash))
            Swing(actor, slash, distance);
        return (distance > (fox.FullyRevealed ? 1.25f : 2.8f) ? target : pos, target, fox.FullyRevealed ? 3.6f : 2.8f);
    }
}
