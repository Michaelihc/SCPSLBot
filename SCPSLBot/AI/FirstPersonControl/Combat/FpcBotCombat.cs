using Interactables;
using Interactables.Interobjects;
using Interactables.Interobjects.DoorUtils;
using NetworkManagerUtils.Dummies;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using SCPSLBot.Api;
using SCPSLBot.AI.FirstPersonControl.Combat.ScpAbilities;
using SCPSLBot.AI.FirstPersonControl.Movement;
using SCPSLBot.AI.FirstPersonControl.Brain.Human;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SCPSLBot.AI.FirstPersonControl.Combat
{
    /// <summary>
    /// Coordinates target acquisition, movement, and the role-specific combat strategies.
    /// Per-role state lives in the strategy components so this type only owns shared execution state.
    /// </summary>
    internal sealed class FpcBotCombat
    {
        private static readonly int DoorMask = LayerMask.GetMask("Door");
        private static readonly int DoorAndGlassMask = LayerMask.GetMask("Door", "Glass");
        private static readonly int StrafeWallExcludedLayers = LayerMask.GetMask("Player", "Hitbox");
        private const float DoorInteractDistance = 2f;
        private const float SideWallProbeMeters = 1.85f;

        private readonly FpcBotPlayer botPlayer;
        private readonly CombatTargetSelector targetSelector;
        private readonly HumanWeaponCombatStrategy humanStrategy;
        private readonly ScpCombatStrategy scpStrategy;
        private readonly HumanCombatMovementPolicy humanMovement;
        private readonly Dictionary<(string Category, string Name), DummyAction> resolvedDummyActions = new();
        private readonly System.Random random = new();

        private List<DummyAction> dummyActions = new();
        private float nextStrafeFlipTime;
        private float nextShotTime;
        private float nextSurfaceDoorDebugLogTime;
        private int strafeDirection = 1;
        private FleeBehavior civilianFlee;
        private bool humanMovementActive;
        private bool humanWantsSprint;
        private bool humanWantsCrouch;
        private bool combatOwnedMovementState;

        public static BotCombatDifficulty Difficulty { get; set; } = BotCombatDifficulty.Hardest;

        public bool DiagnosticHasTarget => targetSelector.CurrentTarget != null;
        public bool DiagnosticHasLineOfSight { get; private set; }
        public string DiagnosticTarget => targetSelector.CurrentTarget?.nicknameSync?.MyNick ?? "none";
        public RoleTypeId DiagnosticTargetRole => targetSelector.CurrentTarget?.roleManager?.CurrentRole?.RoleTypeId ?? RoleTypeId.None;
        public string DiagnosticState { get; private set; } = "idle";

        internal FpcBotPlayer BotPlayer => botPlayer;
        internal ScpAbilitySet Abilities { get; }
        internal Scp939CombatAbilities Scp939 => scpStrategy.Scp939;
        internal Scp106CombatAbilities Scp106 => scpStrategy.Scp106;
        internal ReferenceHub CurrentTarget => targetSelector.CurrentTarget;
        internal int StrafeDirection => strafeDirection;
        internal float NextShotTime
        {
            get => nextShotTime;
            set => nextShotTime = value;
        }

        internal static BotCombatDifficultySettings CurrentSettings => BotCombatDifficultySettings.For(Difficulty);

        public FpcBotCombat(FpcBotPlayer botPlayer)
        {
            this.botPlayer = botPlayer;
            Abilities = new ScpAbilitySet(botPlayer);
            targetSelector = new CombatTargetSelector(botPlayer);
            humanStrategy = new HumanWeaponCombatStrategy(this);
            scpStrategy = new ScpCombatStrategy(this, targetSelector);
            var seed = unchecked(botPlayer.BotHub.PlayerHub.PlayerId * 4999 ^ Environment.TickCount);
            humanMovement = new HumanCombatMovementPolicy(seed);
        }

        public void Reset()
        {
            humanMovement.Reset();
            humanStrategy.OnCombatEnded();
            humanMovementActive = false;
            humanWantsSprint = false;
            humanWantsCrouch = false;
            combatOwnedMovementState = false;
            combatSprint = false;
        }

        public void NotifyShotFired(InventorySystem.Items.Firearms.Firearm firearm)
        {
            humanStrategy.NotifyShotFired(firearm);
        }

        public void NotifyDamagedBy(ReferenceHub attacker)
        {
            if (BotCombatTuning.HumanlikeCombat)
            {
                botPlayer.Look.NotifyHitFlinch();
                humanMovement.NotifyDamaged(Time.time);
            }

            if (!targetSelector.NotifyDamagedBy(attacker, CurrentSettings.ChaseAfterLostLosSeconds))
            {
                return;
            }

            scpStrategy.NotifyDamaged();
            // A hit makes the bot change sides, but not before its current strafe run is a minimum run
            // long: under sustained fire a re-pick on every hit was a random walk in place.
            nextStrafeFlipTime = Mathf.Min(nextStrafeFlipTime, strafeRunStart + MinStrafeRun());
        }

        private bool combatSprint;

        public bool Tick()
        {
            humanMovementActive = false;
            var fighting = TickCombat();
            var isScp = botPlayer.BotHub.PlayerHub.roleManager.CurrentRole.Team == Team.SCPs;

            if (!fighting)
            {
                humanStrategy.OnCombatEnded();
                if (combatOwnedMovementState || combatSprint)
                {
                    combatOwnedMovementState = false;
                    combatSprint = false;
                    botPlayer.FpcRole.FpcModule.CurrentMovementState = PlayerMovementState.Walking;
                }

                return false;
            }

            if (!isScp && BotCombatTuning.HumanlikeCombat && humanMovementActive)
            {
                combatOwnedMovementState = true;
                var targetState = humanWantsCrouch
                    ? PlayerMovementState.Crouching
                    : (humanWantsSprint && BotCombatTuning.SprintInCombat
                        ? PlayerMovementState.Sprinting
                        : PlayerMovementState.Walking);
                combatSprint = targetState == PlayerMovementState.Sprinting;
                botPlayer.FpcRole.FpcModule.CurrentMovementState = targetState;
                return true;
            }

            var sprint = BotCombatTuning.SprintInCombat && !isScp;
            if (sprint != combatSprint)
            {
                // Only the state combat set is undone: a behavior's own sprint (fleeing) is left alone.
                combatSprint = sprint;
                combatOwnedMovementState = sprint;
                botPlayer.FpcRole.FpcModule.CurrentMovementState = sprint ? PlayerMovementState.Sprinting : PlayerMovementState.Walking;
            }
            else if (sprint)
            {
                combatOwnedMovementState = true;
                botPlayer.FpcRole.FpcModule.CurrentMovementState = PlayerMovementState.Sprinting;
            }

            return true;
        }

        private bool TickCombat()
        {
            var settings = CurrentSettings;
            var botHub = botPlayer.BotHub.PlayerHub;
            var role = botHub.roleManager.CurrentRole.RoleTypeId;
            var civilianEvading = false;
            if (HumanInventory.IsCivilian(role))
            {
                civilianFlee ??= botPlayer.Brain.Get<FleeBehavior>();
                civilianEvading = civilianFlee?.ShouldPreemptCombat == true;
            }

            if (botHub.roleManager.CurrentRole.Team != Team.SCPs && (!humanStrategy.CanEngage() || civilianEvading))
            {
                // Nothing to fight with (normal round, no usable firearm): the brain's survival
                // behaviors keep this human away from threats instead.
                targetSelector.Clear();
                DiagnosticHasLineOfSight = false;
                DiagnosticState = civilianEvading ? "evading" : "unarmed";
                return false;
            }

            scpStrategy.PrepareForTick(role);

            CombatTarget target;
            if (scpStrategy.TrySelectPriorityTarget(role, out target))
            {
                SetCurrentTarget(target.Hub, targetSelector.CurrentTarget != target.Hub);
                targetSelector.ExtendChase(settings.ChaseAfterLostLosSeconds);
            }
            else if (targetSelector.TrySelectVisibleTarget(out target))
            {
                if (targetSelector.CurrentTarget != target.Hub)
                {
                    SetCurrentTarget(target.Hub, true);
                }

                targetSelector.ExtendChase(settings.ChaseAfterLostLosSeconds);
            }
            else if (!targetSelector.TrySelectRememberedTarget(out target)
                     && !targetSelector.TrySelectSurfaceTarget(out target))
            {
                targetSelector.Clear();
                DiagnosticHasLineOfSight = false;
                DiagnosticState = "idle";
                scpStrategy.ClearPriorityTarget();
                scpStrategy.OnCombatEnded();
                return false;
            }
            else if (target != null && targetSelector.CurrentTarget != target.Hub)
            {
                SetCurrentTarget(target.Hub, true);
                targetSelector.ExtendChase(settings.ChaseAfterLostLosSeconds);
            }

            UpdateStrafeDirection();
            scpStrategy.ReleaseHeldInputsIfNeeded();

            if (target == null)
            {
                DiagnosticHasLineOfSight = false;
                DiagnosticState = "idle";
                return false;
            }

            var isScp = botHub.roleManager.CurrentRole.Team == Team.SCPs;
            DiagnosticHasLineOfSight = target.HasLineOfSight;
            DiagnosticState = isScp ? "scp_combat" : "human_combat";

            if (isScp)
            {
                scpStrategy.Run(target, role);
            }
            else
            {
                humanStrategy.Run(target);
            }

            return true;
        }

        private void SetCurrentTarget(ReferenceHub target, bool resetCombatTiming)
        {
            targetSelector.SetCurrentTarget(target);
            if (!resetCombatTiming)
            {
                return;
            }

            nextStrafeFlipTime = 0f;
            nextShotTime = 0f;
        }

        internal void MoveToCombatPosition(Vector3 targetPosition)
        {
            // An engaged bot chases only to the edge of its leash, toward the target.
            if (BotCombatDirectives.TryGetEngagement(botPlayer.BotHub.PlayerHub, out var engagement))
            {
                var fromPost = Vector3.ProjectOnPlane(targetPosition - engagement.Post, Vector3.up);
                if (fromPost.magnitude > engagement.Leash)
                {
                    targetPosition = engagement.Post + fromPost.normalized * engagement.Leash;
                }
            }

            botPlayer.MoveToPosition(targetPosition);
            OpenBlockingDoorOnCombatPath();
        }

        private void OpenBlockingDoorOnCombatPath()
        {
            // Without a plan the segments are the previous route, whose doors have nothing to do
            // with this chase: acting on one would take the body away from the movement above.
            var navigator = botPlayer.Navigator;
            if (!navigator.HasPath && !navigator.HasPartialPath)
            {
                return;
            }

            foreach (var (point, nextPoint) in navigator.PathSegments)
            {
                if (!Physics.Linecast(point, nextPoint, out var hit, DoorMask))
                {
                    continue;
                }

                var door = hit.collider.GetComponentInParent<DoorVariant>();
                if (!CanOpenCombatDoor(door))
                {
                    continue;
                }

                if (scpStrategy.TryPryGate(door, hit.point))
                {
                    return;
                }

                var doorPlane = new Plane(door.transform.forward, door.transform.position);
                var distance = Mathf.Abs(doorPlane.GetDistanceToPoint(botPlayer.PlayerPosition));

                if (distance <= DoorInteractDistance)
                {
                    if (!botPlayer.OpenDoor(door, DoorInteractDistance))
                    {
                        botPlayer.LookToPosition(door.transform.position + Vector3.up);
                    }
                }
                else
                {
                    botPlayer.MoveToPosition(hit.point);
                }

                return;
            }
        }

        // Never interact with a door that is already opening (TargetState): locomotion may have
        // just opened it, and a second interaction once the animation cooldown ends closes it.
        // SCP-106 keeps walking at a door it phases through instead of stopping to open it.
        private bool CanOpenCombatDoor(DoorVariant door)
        {
            return door
                   && !DoorAccess.IsPhasedThrough(botPlayer.BotHub.PlayerHub, door)
                   && !door.TargetState
                   && !door.IsConsideredOpen()
                   && door is not DummyDoor
                   && door is not ElevatorDoor
                   && door is not BasicNonInteractableDoor;
        }

        internal bool OpenSurfaceDoorTowardTarget(ReferenceHub target)
        {
            if (target == null
                || !CombatTargetSelector.IsOnSurface(botPlayer.PlayerPosition)
                || !CombatTargetSelector.IsOnSurface(target.transform.position))
            {
                return false;
            }

            var origin = botPlayer.PlayerPosition + Vector3.up * 0.8f;
            var destination = target.transform.position + Vector3.up * 0.8f;
            var direction = destination - origin;
            var distanceToTarget = direction.magnitude;
            if (distanceToTarget < 0.1f)
            {
                return false;
            }

            var hits = Physics.RaycastAll(
                origin,
                direction / distanceToTarget,
                distanceToTarget,
                DoorAndGlassMask,
                QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (left, right) => left.distance.CompareTo(right.distance));

            foreach (var hit in hits)
            {
                var door = hit.collider.GetComponentInParent<DoorVariant>();
                if (!CanOpenCombatDoor(door))
                {
                    continue;
                }

                var distanceToDoor = Vector3.Distance(botPlayer.PlayerPosition, hit.point);
                LogSurfaceDoorDebug($"blocked by {door.name} at {distanceToDoor:F1}m.");

                if (distanceToDoor <= DoorInteractDistance + 0.75f)
                {
                    botPlayer.LookToPosition(door.transform.position + Vector3.up);
                    if (!botPlayer.OpenDoor(door, DoorInteractDistance + 0.75f)
                        && !botPlayer.InteractDoorDirectly(door, DoorInteractDistance + 0.75f))
                    {
                        LogSurfaceDoorDebug($"interaction failed for {door.name}.");
                    }
                }
                else
                {
                    botPlayer.MoveToPosition(hit.point);
                }

                return true;
            }

            return false;
        }

        private void LogSurfaceDoorDebug(string message)
        {
            if (Time.time < nextSurfaceDoorDebugLogTime)
            {
                return;
            }

            nextSurfaceDoorDebugLogTime = Time.time + 1f;
            if (BotLog.Verbose)
            {
                Debug.Log($"[SCPSLBot] Surface door: {message}");
            }
        }

        internal void StrafeAroundTarget(Vector3 targetPosition, float distance, float retreatDistance, float chaseDistance)
        {
            var settings = CurrentSettings;
            var toTarget = Vector3.ProjectOnPlane(targetPosition - botPlayer.PlayerPosition, Vector3.up);
            if (toTarget.sqrMagnitude < 0.01f)
            {
                botPlayer.Move.DesiredLocalDirection = Vector3.zero;
                return;
            }

            var forward = toTarget.normalized;
            var right = Vector3.Cross(Vector3.up, forward).normalized * strafeDirection;
            var distanceBias = Vector3.zero;

            if (distance < retreatDistance)
            {
                distanceBias = -forward;
            }
            else if (distance > chaseDistance * 0.75f)
            {
                distanceBias = forward * 0.45f;
            }

            if (BotCombatDirectives.TryLeashPull(botPlayer, out var towardPost, out var pull) && pull > 0f)
            {
                // Strafing drifts; toward the leash's edge it bends back to the post, and backing off fades out.
                if (distance < retreatDistance)
                {
                    distanceBias *= 1f - pull;
                }

                distanceBias += towardPost * (1.2f * pull);
            }

            var worldMove = Vector3.Normalize(right + distanceBias) * settings.StrafeSpeed;
            botPlayer.Move.DesiredLocalDirection = botPlayer.FpcRole.FpcModule.transform.InverseTransformDirection(worldMove);
        }

        internal HumanCombatMovementDecision StepHumanMovement(
            Vector3 targetPosition,
            float targetDistance,
            float retreatDistance,
            float chaseDistance,
            bool hasLineOfSight,
            bool isReloading,
            bool isHoldingItem,
            bool canAds)
        {
            var module = botPlayer.FpcRole.FpcModule;
            ProbeSideWalls(targetPosition, out var wallRightBlocked, out var wallLeftBlocked);

            var minRun = MinStrafeRun();
            var maxRun = Mathf.Max(minRun + 0.15f, BotCombatTuning.MinStrafeRunSeconds.HasValue && BotCombatTuning.MaxStrafeRunSeconds is float tunedMax
                ? tunedMax
                : Mathf.Max(CurrentSettings.MaxStrafeFlipSeconds, 0.75f));

            var input = new HumanCombatMovementInput(
                Time.time,
                targetDistance,
                retreatDistance,
                chaseDistance,
                hasLineOfSight,
                module.IsGrounded,
                isReloading,
                isHoldingItem,
                canAds,
                BotCombatTuning.CombatJumping,
                BotCombatTuning.CombatCrouching,
                BotCombatTuning.CombatAds,
                wallRightBlocked,
                wallLeftBlocked);

            var decision = humanMovement.Tick(in input, minRun, maxRun);
            strafeDirection = decision.StrafeDirection;
            humanMovementActive = true;
            humanWantsSprint = decision.WantsSprint;
            humanWantsCrouch = decision.WantsCrouch;
            return decision;
        }

        internal void ApplyHumanStrafe(Vector3 targetPosition, float distance, float retreatDistance, in HumanCombatMovementDecision decision)
        {
            var toTarget = Vector3.ProjectOnPlane(targetPosition - botPlayer.PlayerPosition, Vector3.up);
            if (toTarget.sqrMagnitude < 0.01f)
            {
                botPlayer.Move.DesiredLocalDirection = Vector3.zero;
                return;
            }

            var forward = toTarget.normalized;
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var move = forward * decision.ForwardWeight + right * decision.RightWeight;

            if (BotCombatDirectives.TryLeashPull(botPlayer, out var towardPost, out var pull) && pull > 0f)
            {
                if (distance < retreatDistance && decision.ForwardWeight < 0f)
                {
                    move -= forward * (decision.ForwardWeight * pull);
                }

                move += towardPost * (1.25f * pull);
            }

            if (move.sqrMagnitude < 0.0025f)
            {
                botPlayer.Move.DesiredLocalDirection = Vector3.zero;
                return;
            }

            var worldMove = move.normalized * CurrentSettings.StrafeSpeed;
            botPlayer.Move.DesiredLocalDirection = botPlayer.FpcRole.FpcModule.transform.InverseTransformDirection(worldMove);
        }

        internal bool TriggerCombatJump()
        {
            var module = botPlayer.FpcRole?.FpcModule;
            if (module == null || !module.IsGrounded || module.JumpSpeed <= 0f)
            {
                return false;
            }

            if (!HasSafeJumpLanding())
            {
                return false;
            }

            module.Motor.JumpController.ForceJump(module.JumpSpeed);
            botPlayer.Look.NotifyJumpTakeoff();
            return true;
        }

        private bool HasSafeJumpLanding()
        {
            // Prevent jumping over waist-high catwalk railings (e.g., HCZ armory / test room pits).
            // Probe above railing height (~1.7 m above floor): if not blocked by a full wall,
            // verify solid landing ground exists within 1.3 m below floor level.
            var headOrigin = botPlayer.PlayerPosition + Vector3.up * 0.7f;
            var mask = FpcStateProcessor.Mask & ~StrafeWallExcludedLayers;

            var localMove = botPlayer.Move.DesiredLocalDirection;
            var worldMove = botPlayer.FpcRole.FpcModule.transform.TransformDirection(localMove);
            worldMove.y = 0f;
            if (worldMove.sqrMagnitude > 0.01f)
            {
                var moveDir = worldMove.normalized;
                if (!HasFloorOrWallInDirection(headOrigin, moveDir, 1.35f, mask)
                    || !HasFloorOrWallInDirection(headOrigin, moveDir, 2.25f, mask))
                {
                    return false;
                }
            }

            return HasFloorOrWallInDirection(headOrigin, Vector3.forward, 1.4f, mask)
                && HasFloorOrWallInDirection(headOrigin, Vector3.back, 1.4f, mask)
                && HasFloorOrWallInDirection(headOrigin, Vector3.right, 1.4f, mask)
                && HasFloorOrWallInDirection(headOrigin, Vector3.left, 1.4f, mask);
        }

        private static bool HasFloorOrWallInDirection(Vector3 headOrigin, Vector3 dir, float distance, int mask)
        {
            if (Physics.Raycast(headOrigin, dir, distance, mask, QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            return Physics.Raycast(headOrigin + dir * distance, Vector3.down, 3.0f, mask, QueryTriggerInteraction.Ignore);
        }

        private void ProbeSideWalls(Vector3 targetPosition, out bool rightBlocked, out bool leftBlocked)
        {
            rightBlocked = false;
            leftBlocked = false;
            var toTarget = Vector3.ProjectOnPlane(targetPosition - botPlayer.PlayerPosition, Vector3.up);
            if (toTarget.sqrMagnitude < 0.01f)
            {
                return;
            }

            var right = Vector3.Cross(Vector3.up, toTarget.normalized).normalized;
            var origin = botPlayer.PlayerPosition + Vector3.up * 0.5f;
            var mask = FpcStateProcessor.Mask & ~StrafeWallExcludedLayers;
            rightBlocked = Physics.Raycast(origin, right, SideWallProbeMeters, mask, QueryTriggerInteraction.Ignore);
            leftBlocked = Physics.Raycast(origin, -right, SideWallProbeMeters, mask, QueryTriggerInteraction.Ignore);
        }

        internal bool TryClickExactDummyAction(string actionName)
        {
            if (string.IsNullOrWhiteSpace(actionName))
            {
                return false;
            }

            EnsureDummyActions();
            for (var i = 0; i < dummyActions.Count; i++)
            {
                var action = dummyActions[i];
                if (action.Action != null && string.Equals(action.Name, actionName, StringComparison.OrdinalIgnoreCase))
                {
                    action.Action.Invoke();
                    return true;
                }
            }

            return false;
        }

        internal bool TryClickFirstDummyAction(IEnumerable<string> actionNames)
        {
            foreach (var actionName in actionNames)
            {
                if (TryClickCategorizedOrFlatDummyAction(actionName))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryClickCategorizedOrFlatDummyAction(string actionName)
        {
            var separatorIndex = actionName.IndexOf(':');
            return separatorIndex > 0 && separatorIndex < actionName.Length - 1
                ? TryClickGroupedDummyAction(actionName[..separatorIndex], actionName[(separatorIndex + 1)..])
                : TryClickDummyAction(actionName);
        }

        // The native collector already caches the role and inventory actions of a dummy and rebuilds
        // them only when a provider reports a change, so the list is read directly instead of being
        // copied (and the inventory re-enumerated) on every click. Resolved actions are cached by name
        // and dropped whenever the native list is rebuilt; the delegates stay valid between rebuilds.
        private void EnsureDummyActions()
        {
            var hub = botPlayer.BotHub.PlayerHub;
            if (DummyActionCollector.IsDirty(hub))
            {
                resolvedDummyActions.Clear();
            }

            dummyActions = DummyActionCollector.ServerGetActions(hub);
        }

        internal bool TryClickDummyAction(string actionName)
        {
            if (string.IsNullOrWhiteSpace(actionName))
            {
                return false;
            }

            EnsureDummyActions();
            var key = (string.Empty, actionName);
            if (!resolvedDummyActions.TryGetValue(key, out var dummyAction))
            {
                dummyAction = FindDummyAction(actionName);
                resolvedDummyActions[key] = dummyAction;
            }

            if (dummyAction.Action == null)
            {
                return false;
            }

            dummyAction.Action.Invoke();
            return true;
        }

        internal bool TryClickGroupedDummyAction(string categoryName, string actionName)
        {
            if (string.IsNullOrWhiteSpace(categoryName) || string.IsNullOrWhiteSpace(actionName))
            {
                return false;
            }

            EnsureDummyActions();
            var key = (categoryName, actionName);
            if (!resolvedDummyActions.TryGetValue(key, out var dummyAction))
            {
                dummyAction = FindDummyAction(categoryName, actionName);
                resolvedDummyActions[key] = dummyAction;
            }

            if (dummyAction.Action == null)
            {
                return false;
            }

            dummyAction.Action.Invoke();
            return true;
        }

        private DummyAction FindDummyAction(string actionName)
        {
            foreach (var variant in GetActionNameVariants(actionName))
            {
                var exactMatch = dummyActions.FirstOrDefault(a => string.Equals(a.Name, variant, StringComparison.OrdinalIgnoreCase));
                if (exactMatch.Action != null)
                {
                    return exactMatch;
                }
            }

            var moduleName = GetDummyActionModuleName(actionName);
            if (string.IsNullOrWhiteSpace(moduleName))
            {
                return default;
            }

            return dummyActions
                .Where(a => !string.IsNullOrWhiteSpace(a.Name)
                            && a.Action != null
                            && a.Name.IndexOf(moduleName, StringComparison.OrdinalIgnoreCase) >= 0
                            && a.Name.IndexOf("Destroy", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderBy(a => GetDummyActionScore(a.Name))
                .FirstOrDefault();
        }

        private DummyAction FindDummyAction(string categoryName, string actionName)
        {
            var categoryIndex = dummyActions.FindIndex(a => a.Action == null
                                                           && string.Equals(a.Name, categoryName, StringComparison.OrdinalIgnoreCase));
            if (categoryIndex < 0)
            {
                categoryIndex = dummyActions.FindIndex(a => a.Action == null
                                                           && a.Name.IndexOf(categoryName, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            if (categoryIndex < 0)
            {
                return default;
            }

            foreach (var variant in GetActionNameVariants(actionName))
            {
                for (var i = categoryIndex + 1; i < dummyActions.Count; i++)
                {
                    var action = dummyActions[i];
                    if (action.Action == null)
                    {
                        break;
                    }

                    if (string.Equals(action.Name, variant, StringComparison.OrdinalIgnoreCase))
                    {
                        return action;
                    }
                }
            }

            return default;
        }

        private static IEnumerable<string> GetActionNameVariants(string actionName)
        {
            var trimmed = actionName.Trim();
            yield return trimmed;

            if (trimmed.IndexOf("->", StringComparison.Ordinal) >= 0)
            {
                yield return trimmed.Replace("->", ".");
            }

            if (trimmed.IndexOf(".", StringComparison.Ordinal) >= 0)
            {
                yield return trimmed.Replace(".", "->");
            }
        }

        private static string GetDummyActionModuleName(string actionName)
        {
            var trimmed = actionName.Trim();
            var arrowIndex = trimmed.IndexOf("->", StringComparison.Ordinal);
            var dotIndex = trimmed.IndexOf(".", StringComparison.Ordinal);
            var splitIndex = arrowIndex >= 0 && dotIndex >= 0
                ? Math.Min(arrowIndex, dotIndex)
                : Math.Max(arrowIndex, dotIndex);

            return splitIndex >= 0 ? trimmed[..splitIndex] : trimmed;
        }

        private static int GetDummyActionScore(string actionName)
        {
            if (actionName.IndexOf("Selected", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 0;
            }

            if (actionName.IndexOf("Click", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 1;
            }

            if (actionName.IndexOf("New", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 2;
            }

            if (actionName.IndexOf("Hold", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 3;
            }

            return 4;
        }

        private void UpdateStrafeDirection()
        {
            var settings = CurrentSettings;
            if (Time.time < nextStrafeFlipTime)
            {
                return;
            }

            strafeDirection = random.Next(0, 2) == 0 ? -1 : 1;
            strafeRunStart = Time.time;
            var min = MinStrafeRun();
            var max = Mathf.Max(min, BotCombatTuning.MinStrafeRunSeconds.HasValue && BotCombatTuning.MaxStrafeRunSeconds is float tunedMax
                ? tunedMax : settings.MaxStrafeFlipSeconds);

            nextStrafeFlipTime = Time.time + min + (float)random.NextDouble() * (max - min);
        }

        private float strafeRunStart;

        private static float MinStrafeRun()
        {
            return BotCombatTuning.MinStrafeRunSeconds.HasValue && BotCombatTuning.MaxStrafeRunSeconds.HasValue
                ? Mathf.Max(0.02f, BotCombatTuning.MinStrafeRunSeconds.Value)
                : CurrentSettings.MinStrafeFlipSeconds;
        }

        internal bool IsAimedAt(Vector3 aimPoint, float maxAngle)
        {
            var direction = aimPoint - botPlayer.CameraPosition;
            return direction.sqrMagnitude < 0.01f
                   || Vector3.Angle(botPlayer.CameraForward, direction) <= maxAngle;
        }
    }
}
