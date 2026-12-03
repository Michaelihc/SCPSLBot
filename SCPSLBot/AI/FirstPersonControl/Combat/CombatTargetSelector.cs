using MapGeneration;
using PlayerRoles;
using UnityEngine;
using SCPSLBot.Api;

namespace SCPSLBot.AI.FirstPersonControl.Combat
{
    internal sealed class CombatTarget
    {
        public CombatTarget(ReferenceHub hub, float distance, Vector3 aimPoint, bool hasLineOfSight)
        {
            Hub = hub;
            Distance = distance;
            AimPoint = aimPoint;
            HasLineOfSight = hasLineOfSight;
        }

        public ReferenceHub Hub { get; }
        public float Distance { get; }
        public Vector3 AimPoint { get; }
        public bool HasLineOfSight { get; }
    }

    /// <summary>
    /// Owns hostile classification, line-of-sight probing, and sticky target memory.
    /// </summary>
    internal sealed class CombatTargetSelector
    {
        private const float MaxTargetDistance = 36f;
        private const float SurfaceTargetDistance = 1000f;
        private const float TargetSwitchLockSeconds = 2f;
        private const float TargetSwitchDistanceRatio = 0.65f;

        private static readonly int CombatVisionMask =
            LayerMask.GetMask("Default", "Door", "InteractableNoPlayerCollision", "Glass");

        private readonly FpcBotPlayer botPlayer;
        private float currentTargetChaseUntil;
        private float currentTargetSelectedTime;

        public CombatTargetSelector(FpcBotPlayer botPlayer)
        {
            this.botPlayer = botPlayer;
        }

        public ReferenceHub CurrentTarget { get; private set; }

        public bool NotifyDamagedBy(ReferenceHub attacker, float chaseSeconds)
        {
            var botHub = botPlayer.BotHub.PlayerHub;
            if (botHub.roleManager.CurrentRole.Team != Team.SCPs || !AreHostile(botHub, attacker))
            {
                return false;
            }

            CurrentTarget = attacker;
            currentTargetSelectedTime = Time.time;
            currentTargetChaseUntil = Time.time + chaseSeconds;
            return true;
        }

        public void SetCurrentTarget(ReferenceHub target)
        {
            CurrentTarget = target;
            currentTargetSelectedTime = Time.time;
        }

        public void ExtendChase(float chaseSeconds)
        {
            currentTargetChaseUntil = Time.time + chaseSeconds;
        }

        public void ExpireChase()
        {
            currentTargetChaseUntil = 0f;
        }

        public void Clear()
        {
            CurrentTarget = null;
            currentTargetSelectedTime = 0f;
        }

        public bool TrySelectVisibleTarget(out CombatTarget target)
        {
            target = null;
            var botHub = botPlayer.BotHub.PlayerHub;
            var botPosition = botPlayer.PlayerPosition;

            var candidates = CombatWorldSnapshot.Get(Time.time);
            CombatTarget currentVisible = null;
            if (CurrentTarget != null)
            {
                foreach (var entry in candidates)
                {
                    if (entry.Hub != CurrentTarget)
                        continue;
                    var squared = (botPosition - entry.Position).sqrMagnitude;
                    if (squared <= MaxTargetDistance * MaxTargetDistance && AreHostile(botHub, entry.Hub))
                        currentVisible = BuildTarget(entry.Hub, Mathf.Sqrt(squared));
                    break;
                }
            }

            if (currentVisible != null && Time.time - currentTargetSelectedTime < TargetSwitchLockSeconds)
            {
                target = currentVisible;
                return true;
            }

            // A visible incumbent can only lose to a sufficiently closer challenger.
            // Keep snapshot order when choosing between equally distant visible hubs.
            float switchDistance = currentVisible?.Distance * TargetSwitchDistanceRatio ?? MaxTargetDistance;
            float bestSquared = float.PositiveInfinity;
            foreach (var entry in candidates)
            {
                var squared = (botPosition - entry.Position).sqrMagnitude;
                if (squared > MaxTargetDistance * MaxTargetDistance || squared >= bestSquared)
                    continue;

                var selection = currentVisible;
                if (entry.Hub != CurrentTarget)
                {
                    float distance = Mathf.Sqrt(squared);
                    if (distance > switchDistance || !AreHostile(botHub, entry.Hub))
                        continue;
                    selection = BuildTarget(entry.Hub, distance);
                }

                if (selection != null && (target == null || selection.Distance < target.Distance))
                {
                    target = selection;
                    bestSquared = squared;
                }
            }

            return target != null;
        }

        public bool TrySelectSurfaceTarget(out CombatTarget target)
        {
            target = null;
            var botHub = botPlayer.BotHub.PlayerHub;
            if (!IsOnSurface(botPlayer.PlayerPosition))
            {
                return false;
            }

            ReferenceHub closest = null;
            float closestSquared = float.PositiveInfinity;
            foreach (var candidate in CombatWorldSnapshot.Get(Time.time))
            {
                var distanceSquared = (botPlayer.PlayerPosition - candidate.Position).sqrMagnitude;
                if (candidate.IsOnSurface && distanceSquared <= SurfaceTargetDistance * SurfaceTargetDistance
                    && distanceSquared < closestSquared && AreHostile(botHub, candidate.Hub))
                {
                    closest = candidate.Hub;
                    closestSquared = distanceSquared;
                }
            }

            if (closest != null)
                target = BuildTarget(closest, Mathf.Sqrt(closestSquared), false);
            return target != null;
        }

        public bool TrySelectRememberedTarget(out CombatTarget target)
        {
            target = null;
            if (CurrentTarget == null || Time.time > currentTargetChaseUntil)
            {
                return false;
            }

            if (!AreHostile(botPlayer.BotHub.PlayerHub, CurrentTarget))
            {
                return false;
            }

            var distance = Vector3.Distance(botPlayer.PlayerPosition, CurrentTarget.transform.position);
            if (distance > MaxTargetDistance * 1.5f)
            {
                return false;
            }

            target = BuildTarget(CurrentTarget, distance, false);
            return true;
        }

        public CombatTarget BuildTarget(ReferenceHub hub, float distance, bool requireLineOfSight = true)
        {
            var bodyBase = hub.transform.position;
            var camera = hub.PlayerCameraReference;
            var headAimPoint = camera != null ? camera.position : bodyBase + Vector3.up * 1.65f;
            var torsoAimPoint = Vector3.Lerp(bodyBase, headAimPoint, 0.55f);

            if (!requireLineOfSight)
            {
                return new CombatTarget(hub, distance, torsoAimPoint, false);
            }

            if (HasLineOfSight(botPlayer.CameraPosition, headAimPoint))
            {
                return new CombatTarget(hub, distance, headAimPoint, true);
            }

            if (HasLineOfSight(botPlayer.CameraPosition, torsoAimPoint))
            {
                return new CombatTarget(hub, distance, torsoAimPoint, true);
            }

            return null;
        }

        public static bool AreHostile(ReferenceHub bot, ReferenceHub candidate)
        {
            if (candidate == null || candidate == bot || !IsCombatTarget(candidate) || !IsCombatTarget(bot))
            {
                return false;
            }

            if (!BotServerPolicy.AllowsCombat(bot, candidate))
            {
                return false;
            }

            var botTeam = bot.roleManager.CurrentRole.Team;
            var candidateTeam = candidate.roleManager.CurrentRole.Team;
            if (botTeam == Team.SCPs)
            {
                return candidateTeam != Team.SCPs;
            }

            if (candidateTeam == Team.SCPs)
            {
                return true;
            }

            var botRole = bot.roleManager.CurrentRole.RoleTypeId;
            var candidateRole = candidate.roleManager.CurrentRole.RoleTypeId;
            if (IsFoundationHumanRole(botRole) && IsFoundationHumanRole(candidateRole))
            {
                return false;
            }

            if (IsChaosHumanRole(botRole) && IsChaosHumanRole(candidateRole))
            {
                return false;
            }

            return candidateTeam != botTeam;
        }

        public static bool IsOnSurface(Vector3 position)
        {
            return RoomUtils.TryGetRoom(position, out var room) && room.Zone == FacilityZone.Surface;
        }

        private static bool IsCombatTarget(ReferenceHub hub)
        {
            if (hub == null)
            {
                return false;
            }

            var role = hub.roleManager.CurrentRole;
            return role.RoleTypeId != RoleTypeId.None
                   && role.RoleTypeId != RoleTypeId.Spectator
                   && role.Team != Team.Dead
                   && hub.IsAlive();
        }

        private static bool IsFoundationHumanRole(RoleTypeId role)
        {
            return role is RoleTypeId.NtfCaptain
                or RoleTypeId.NtfPrivate
                or RoleTypeId.NtfSergeant
                or RoleTypeId.NtfSpecialist
                or RoleTypeId.FacilityGuard
                or RoleTypeId.Scientist;
        }

        private static bool IsChaosHumanRole(RoleTypeId role)
        {
            return role is RoleTypeId.ChaosConscript
                or RoleTypeId.ChaosMarauder
                or RoleTypeId.ChaosRepressor
                or RoleTypeId.ChaosRifleman
                or RoleTypeId.ClassD;
        }

        private static bool HasLineOfSight(Vector3 origin, Vector3 aimPoint)
        {
            var direction = aimPoint - origin;
            if (direction.sqrMagnitude < 0.0001f)
            {
                return true;
            }

            // Environment-only linecast retains the allocation-free hot path from the original combat loop.
            return !Physics.Linecast(origin, aimPoint, CombatVisionMask, QueryTriggerInteraction.Ignore);
        }
    }
}
