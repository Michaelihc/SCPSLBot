#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CustomPlayerEffects;
using InventorySystem.Items;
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
        internal readonly List<ReferenceHub> Targets = new(3);
        internal ReferenceHub? Target => Targets.Count == 0 ? null : Targets[0];
        internal bool OwnsTarget(ReferenceHub hub) => Targets.Any(t => ReferenceEquals(t, hub));
        internal ushort KitSerial;
        internal bool Mimicked;
        internal Grapple? Hold;
        internal float CaughtAt, CaughtZ;
        internal float Line => Route.Start.z + 11;
        internal bool Jumped;
        internal float TargetReady;
        internal RoleTypeId? PendingRole;
        internal bool Slashed;
        internal float ResolvedAt;
    }

    private static bool Hunting(Scp953Role fox) =>
        fox.SubroutineModule.TryGetSubroutine<Scp953FoxHuntAbility>(out var hunt) && hunt.IsHunting.FullyTrue;

    private static bool HexedTarget(ReferenceHub target) =>
        target != null && target.playerEffectsController.GetEffect<Hexed>().IsEnabled;

    private static bool AllowsHit(Visitor v, ReferenceHub target, Scp953DamageHandler hit) =>
        (v.Step is Lesson.Pounce or Lesson.Drag or Lesson.Steal && hit.DamageType == Scp953DamageType.Grappled) ||
        (v.Step == Lesson.Slash && hit.DamageType == Scp953DamageType.Slash && HexedTarget(target));

    private static void FaceStart(Visitor v) =>
        TourRoute.Face(v.Player, v.Route.Start, v.Route.Start + Vector3.forward);

    private static bool AsScientist(Scp953Role fox) =>
        fox.TargetDisguiseSafe is Scp953RoleDisguise { TargetRole: RoleTypeId.Scientist };

    private static bool NearColleague(Visitor v) => !v.PendingRole.HasValue && v.Target != null
        && Vector3.Distance(v.Player.Position, v.Target.GetPosition()) <= 3;

    private static void StartRevealed(Scp953Role fox)
    {
        // Replace the random disguise queued by the spawnpoint handler before its first Update.
        if (!fox.SubroutineModule.TryGetSubroutine<Scp953PolymorphicAbility>(out var forms))
            throw new InvalidOperationException("Missing SCP-953 form controller.");
        if (!fox.TryGetOwner(out var hub)) throw new InvalidOperationException("Missing SCP-953 owner.");
        var essence = hub.playerStats.GetModule<EssenceStat>();
        essence.CurValue = essence.MaxValue;
        forms.ServerRequestReveal(useEssence: false);
    }

    private static void BeginObservation(Visitor v)
    {
        PlaceTarget(v, RoleTypeId.Scp953);
        Enter(v, Lesson.Watch);
    }

    private void ObserveDisguise(Visitor v)
    {
        if (!v.Route.Inside(v.Player.Position)) { BeginObservation(v); return; }
        if (v.Target == null) throw new InvalidOperationException("Missing practice SCP-953.");
        if (v.PendingRole.HasValue)
        {
            if (Now >= v.TargetReady) SpawnTarget(v);
            return;
        }
        if (v.Target.roleManager.CurrentRole is not Scp953Role fox ||
            !fox.SubroutineModule.TryGetSubroutine<Scp953PolymorphicAbility>(out var forms))
            throw new InvalidOperationException("Practice SCP-953 unavailable.");
        var essence = v.Target.playerStats.GetModule<EssenceStat>();
        essence.CurValue = essence.MaxValue;
        Vector3 delta = v.Target.GetPosition() - v.Player.Position;
        bool watching = Vector3.Dot(v.Player.Camera.forward, delta.normalized) > 0.85f;
        if (v.Step == Lesson.Watch)
        {
            if (fox.FullyDisguised && AsScientist(fox)) Enter(v, Lesson.Approach);
            else if (fox.FullyRevealed && watching && Now >= v.VoiceEnds)
            {
                if (!Scp953DisguiseRegistry.TryGetDisguise(RoleTypeId.Scientist, out var scientist))
                    throw new InvalidOperationException("Missing scientist disguise.");
                // The observer may be the only scientist. Keep the dummy's own
                // name instead of copying the observer's name onto the disguise.
                forms.ServerRequestDisguise(scientist, useEssence: false, ClientDisguiseRequestType.DisguiseMenuSelf);
            }
        }
        else if (v.Step == Lesson.Approach)
        {
            if (!watching || !NearColleague(v) || Now - v.Since < 1) return;
            forms.ServerRequestReveal(useEssence: false);
            Enter(v, Lesson.Retreat);
        }
        else if (fox.FullyRevealed && delta.magnitude >= 5 && Now >= v.VoiceEnds)
        {
            ClearTarget(v);
            v.Route.RemoveRail();
            Assign(v, RoleTypeId.Scp953);
            FaceStart(v);
            Enter(v, Lesson.Mask);
        }
    }

    private static void PlaceTarget(Visitor v, RoleTypeId role)
    {
        ClearTarget(v);
        FaceStart(v);
        int count = role == RoleTypeId.Scientist ? 3 : 1;
        for (int i = 0; i < count; i++)
        {
            if (!TourRoute.Supported(TargetPoint(v, i))) throw new InvalidOperationException("Target position unavailable.");
            string name = role == RoleTypeId.FacilityGuard ? (v.LastTrial ? "警卫 02" : "警卫 01")
                : i switch { 1 => "陈博士", 2 => "何博士", _ => "林博士" };
            var dummy = DummyUtils.SpawnDummy(name);
            if (dummy == null) throw new InvalidOperationException("Dummy unavailable.");
            v.Targets.Add(dummy);
        }
        // Let Mirror finish advertising the new hub and its stats before changing role.
        v.PendingRole = role;
        v.TargetReady = Now + 0.5f;
        v.Jumped = false;
        v.Slashed = false;
        v.ResolvedAt = 0;
    }

    private static Vector3 TargetPoint(Visitor v, int index) => v.Route.Start +
        new Vector3(index switch { 1 => -1.55f, 2 => 1.55f, _ => 0 }, 0, 6);

    private static void SpawnTarget(Visitor v)
    {
        for (int i = 0; i < v.Targets.Count; i++)
            SpawnActor(v.Targets[i], v.PendingRole!.Value, TargetPoint(v, i), v.Route.Start);
        v.PendingRole = null;
    }

    private static void SpawnActor(ReferenceHub hub, RoleTypeId targetRole, Vector3 point, Vector3 facing)
    {
        hub.roleManager.ServerSetRole(targetRole,
            RoleChangeReason.RemoteAdmin, RoleSpawnFlags.None,
            role => ((FpcStandardRoleBase)role).FpcModule.Position = point);
        Player player = Player.Get(hub);
        if (player.RoleBase is Scp953Role fox) StartRevealed(fox);
        player.ClearInventory();
        player.DisableEffect<SpawnProtected>();
        TourRoute.Face(player, point, facing);
    }

    private static void ClearTarget(Visitor v)
    {
        var hub = v.Target;
        var hold = v.Hold;
        v.PendingRole = null;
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
        foreach (var body in Ragdoll.List.Where(r => !r.IsDestroyed && v.OwnsTarget(r.Base.Info.OwnerHub)).ToArray())
            body.Destroy();
        foreach (var target in v.Targets)
            if (target != null) NetworkServer.Destroy(target.gameObject);
        v.Targets.Clear();
    }

    private static void ResetTrial(Visitor v, string reason, string clip)
    {
        v.Feedback = reason;
        v.FeedbackUntil = Now + 3;
        if (v.Step == Lesson.Mimic)
        {
            ClearKit(v);
            FaceStart(v);
            Enter(v, Lesson.Mask, clip);
            return;
        }
        if (v.Step is Lesson.Mask or Lesson.Conceal) { FaceStart(v); Enter(v, v.Step, clip); return; }
        bool first = v.Step is Lesson.Bewitch or Lesson.Slash;
        PlaceTarget(v, first ? RoleTypeId.Scientist : RoleTypeId.FacilityGuard);
        Enter(v, first ? Lesson.Bewitch : v.LastTrial ? Lesson.Final :
            v.Player.RoleBase is Scp953Role { FullyRevealed: true } ? Lesson.Hunt : Lesson.Reveal, clip);
    }

    private static void Practice(Visitor v, Scp953Role fox)
    {
        if (!v.Route.Inside(v.Player.Position)) { FaceStart(v); return; }
        if (fox.FullyDisguised && v.KitSerial == 0 && v.Player.Items.Any()) v.Player.ClearInventory();
        if (v.Hub.playerStats.TryGetModule<EssenceStat>(out var essence) && (fox.FullyDisguised || essence.CurValue < 50))
            essence.CurValue = essence.MaxValue;

        if (v.Targets.Any(t => t == null)) { ResetTrial(v, "目标已重置", ""); return; }
        if (v.PendingRole.HasValue)
        {
            if (Now >= v.TargetReady) SpawnTarget(v);
            return;
        }
        if (v.Step == Lesson.Mask)
        {
            if (!fox.FullyDisguised) return;
            if (!AsScientist(fox))
            {
                if (!v.StatueWarning && fox.TargetDisguiseSafe is Scp953RoleDisguise { TargetRole: RoleTypeId.Scp173 })
                {
                    v.StatueWarning = true;
                    v.Voice.Play("statue", v.Player, 0);
                }
                return;
            }
            if (!v.Mimicked)
            {
                var kit = v.Player.AddItem(ItemType.Medkit) ?? throw new InvalidOperationException("Practice medkit unavailable.");
                v.KitSerial = kit.Serial;
                v.Player.CurrentItem = kit;
                Enter(v, Lesson.Mimic);
                return;
            }
            PlaceTarget(v, RoleTypeId.Scientist);
            Enter(v, Lesson.Bewitch);
            return;
        }
        if (v.Step == Lesson.Mimic)
        {
            if (!fox.FullyDisguised || !AsScientist(fox) || !v.Hub.inventory.UserInventory.Items.ContainsKey(v.KitSerial))
            {
                ClearKit(v);
                Enter(v, Lesson.Mask, "");
                return;
            }
            if (!v.Mimicked) return;
            ClearKit(v);
            v.Feedback = "模仿完成  ·  不会回血，也不消耗物品";
            v.FeedbackUntil = Now + 3;
            PlaceTarget(v, RoleTypeId.Scientist);
            Enter(v, Lesson.Bewitch);
            return;
        }
        if (v.Step is Lesson.Drag or Lesson.Steal) { ObserveDrag(v, fox); return; }
        if (v.Step == Lesson.Conceal)
        {
            if (!fox.FullyDisguised) return;
            PlaceTarget(v, RoleTypeId.FacilityGuard);
            Enter(v, Lesson.Reveal);
            return;
        }
        if (v.Target == null) { ResetTrial(v, "目标已重置", ""); return; }
        bool hexed = HexedTarget(v.Target);
        bool hunting = Hunting(fox);
        if (v.Step == Lesson.Bewitch)
        {
            // Fox Hunt also inflicts Hexed. Require a real Bewitch activation here.
            if (fox.FullyDisguised && !AsScientist(fox))
            {
                ClearTarget(v);
                Enter(v, Lesson.Mask);
                return;
            }
            if (fox.CurDisguiseProcess.Previous is Scp953RoleDisguise { TargetRole: RoleTypeId.Scientist }
                && fox.SubroutineModule.TryGetSubroutine<Scp953BewitchAbility>(out var spell)
                && !spell.Cooldown.IsReady && v.Targets.Any(t => t.playerEffectsController.GetEffect<Concussed>().IsEnabled))
            {
                int hits = v.Targets.Count(t => HexedTarget(t) && t.playerEffectsController.GetEffect<Concussed>().IsEnabled);
                if (hits != 3 || !NearColleague(v))
                    ResetTrial(v, $"命中 {hits}/3  ·  先靠近中间的科学家再魅惑", "");
                else Enter(v, Lesson.Slash);
            }
            return;
        }
        if (v.Step == Lesson.Slash)
        {
            if (v.Slashed)
            {
                ClearTarget(v);
                Enter(v, Lesson.Conceal);
            }
            else if (!v.Targets.Any(HexedTarget)) ResetTrial(v, "诅咒已消失  ·  重新伪装后再魅惑", "expired");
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
        PlaceTarget(v, RoleTypeId.FacilityGuard);
        Enter(v, Lesson.Final);
    }
}
