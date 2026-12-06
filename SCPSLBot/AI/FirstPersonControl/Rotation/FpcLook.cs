using MEC;
using PlayerRoles.FirstPersonControl;
using SCPSLBot.AI.FirstPersonControl.Rotation;
using SCPSLBot.Api;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SCPSLBot.AI.FirstPersonControl.Looking
{
    internal class FpcLook
    {
        public Quaternion DesiredHorizontalRotation { get; set; } = Quaternion.identity;
        public Quaternion DesiredVerticalRotation { get; set; } = Quaternion.identity;
        public Quaternion TargetHorizontalRotation { get; set; } = Quaternion.identity;

        public bool UseDirectDelta { get; set; }
        public float DesiredYawDelta { get; set; }
        public float DesiredPitchDelta { get; set; }

        private const float MaxSteeringForceDegrees = 640f;
        private const float DefaultHumanMaxTurnDegrees = 900f;

        // Exponential smoothing rate. At 60 FPS this reproduces the original fixed 0.075 alpha
        // (1 - exp(-4.7/60) ~= 0.075) but stays consistent at any frame rate / tick interval.
        private const float TurnResponsiveness = 4.7f;

        private readonly FpcBotPlayer botPlayer;
        private readonly HumanAimController humanAim;

        private bool hasPendingTarget;
        private Vector3 pendingTargetPosition;
        private AimContext pendingContext;
        private bool pendingAds;

        private bool hasIdleAnchor;
        private float idleAnchorYaw;
        private float idleAnchorPitch;

        public FpcLook(FpcBotPlayer botPlayer)
        {
            this.botPlayer = botPlayer;
            var seed = unchecked(botPlayer.BotHub.PlayerHub.PlayerId * 7919 ^ Environment.TickCount);
            humanAim = new HumanAimController(seed);
        }

        public float RecoilPitch => humanAim.RecoilPitch;
        public int ConsecutiveShots => humanAim.ConsecutiveShots;

        public void Reset()
        {
            humanAim.Reset();
            hasPendingTarget = false;
            hasIdleAnchor = false;
            UseDirectDelta = false;
            DesiredYawDelta = 0f;
            DesiredPitchDelta = 0f;
            DesiredHorizontalRotation = Quaternion.identity;
            DesiredVerticalRotation = Quaternion.identity;
            TargetHorizontalRotation = Quaternion.identity;
        }

        public void BeginFrame()
        {
            hasPendingTarget = false;
        }

        public float SampleAimHeightRatio(bool isAds)
        {
            if (!BotCombatTuning.HumanlikeCombat)
            {
                return 0.95f;
            }

            return humanAim.SampleAimHeightRatio(Time.time, Time.deltaTime, isAds);
        }

        public void NotifyShotFired(float upKickDegrees, float sideKickDegrees, bool isAds)
        {
            if (!BotCombatTuning.HumanlikeCombat || !BotCombatTuning.SimulatedRecoil)
            {
                return;
            }

            humanAim.NotifyShotFired(Time.time, upKickDegrees, sideKickDegrees, isAds, BotCombatTuning.RecoilScale);
        }

        public void NotifyJumpTakeoff()
        {
            if (BotCombatTuning.HumanlikeCombat)
            {
                humanAim.NotifyJumpTakeoff();
            }
        }

        public void NotifyJumpLanding()
        {
            if (BotCombatTuning.HumanlikeCombat)
            {
                humanAim.NotifyJumpLanding();
            }
        }

        public void NotifyHitFlinch()
        {
            if (BotCombatTuning.HumanlikeCombat)
            {
                humanAim.NotifyHitFlinch(Time.time);
            }
        }

        public void ToPosition(Vector3 targetPosition)
            => ToPosition(targetPosition, AimContext.Navigation, isAds: false);

        public void ToPosition(Vector3 targetPosition, AimContext context, bool isAds = false)
        {
            if (!BotCombatTuning.HumanlikeCombat)
            {
                ApplyLegacyLook(targetPosition);
                return;
            }

            // Record the latest look intent for this tick; CommitFrame steps the spring once so
            // overlapping calls (e.g. Combat followed by Directed AimAt) never double-step.
            hasPendingTarget = true;
            pendingTargetPosition = targetPosition;
            pendingContext = context;
            pendingAds = isAds;
        }

        /// <summary>
        /// Runs once per bot update after combat/brain/directed-look have selected the winning look target.
        /// Steps the human aim spring even when idle so recoil recovery, landing dips, hit flinch, and
        /// gentle breathing/scanning keep the camera alive.
        /// </summary>
        public void CommitFrame()
        {
            if (!BotCombatTuning.HumanlikeCombat)
            {
                return;
            }

            var module = botPlayer.FpcRole?.FpcModule;
            var mouseLook = module?.MouseLook;
            if (module == null || mouseLook == null)
            {
                return;
            }

            var currentYaw = mouseLook.CurrentHorizontal;
            var currentPitch = mouseLook.CurrentVertical;

            float targetYaw;
            float targetPitch;
            AimContext context;
            bool isAds;

            if (hasPendingTarget)
            {
                var cameraTransform = botPlayer.BotHub.PlayerHub.PlayerCameraReference;
                var rel = pendingTargetPosition - cameraTransform.position;
                var horizSq = rel.x * rel.x + rel.z * rel.z;
                if (horizSq + rel.y * rel.y < 1e-6f)
                {
                    targetYaw = currentYaw;
                    targetPitch = currentPitch;
                }
                else
                {
                    targetYaw = HumanAimController.NormalizeAngle360(Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg);
                    targetPitch = Mathf.Atan2(rel.y, Mathf.Sqrt(horizSq)) * Mathf.Rad2Deg;
                }

                context = pendingContext;
                isAds = pendingAds;
                idleAnchorYaw = targetYaw;
                idleAnchorPitch = Mathf.Clamp(targetPitch, -45f, 45f);
                hasIdleAnchor = true;
            }
            else
            {
                if (!hasIdleAnchor)
                {
                    idleAnchorYaw = currentYaw;
                    idleAnchorPitch = Mathf.Clamp(currentPitch, -25f, 25f);
                    hasIdleAnchor = true;
                }

                targetYaw = idleAnchorYaw;
                targetPitch = idleAnchorPitch;
                context = AimContext.Idle;
                isAds = false;
            }

            var yawError = HumanAimController.DeltaAngle(currentYaw, targetYaw);
            TargetHorizontalRotation = Quaternion.Euler(0f, yawError, 0f);

            var velocity = module.Motor != null ? module.Motor.Velocity : Vector3.zero;
            var horizontalSpeed = Mathf.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
            var isSprinting = module.CurrentMovementState == PlayerMovementState.Sprinting;
            var settings = new HumanAimSettings(
                BotCombatTuning.MaxTurnDegreesPerSecond ?? DefaultHumanMaxTurnDegrees,
                BotCombatTuning.AimSwayScale,
                BotCombatTuning.RecoilScale,
                BotCombatTuning.SimulatedRecoil);

            var (deltaYaw, deltaPitch) = humanAim.Step(
                Time.time,
                Time.deltaTime,
                currentYaw,
                currentPitch,
                targetYaw,
                targetPitch,
                context,
                isAds,
                module.IsGrounded,
                isSprinting,
                horizontalSpeed,
                in settings);

            UseDirectDelta = true;
            DesiredYawDelta = deltaYaw;
            DesiredPitchDelta = deltaPitch;
        }

        private void ApplyLegacyLook(Vector3 targetPosition)
        {
            var playerTransform = botPlayer.FpcRole.FpcModule.transform;
            var cameraTransform = botPlayer.BotHub.PlayerHub.PlayerCameraReference;

            var relativePos = targetPosition - cameraTransform.position;

            var hDirectionToTarget = Vector3.ProjectOnPlane(relativePos, Vector3.up).normalized;
            var hForward = playerTransform.forward;

            var hRotation = Quaternion.FromToRotation(hForward, hDirectionToTarget);

            var hReverseRotation = Quaternion.Inverse(hRotation);

            var vDirectionToTarget = Vector3.Normalize(hReverseRotation * relativePos);
            var vForward = cameraTransform.forward;
            var vLocalForward = playerTransform.InverseTransformDirection(vForward);
            var vLocalDirToTarget = playerTransform.InverseTransformDirection(vDirectionToTarget);

            var vRotation = Quaternion.FromToRotation(vLocalForward, vLocalDirToTarget);

            TargetHorizontalRotation = hRotation;

            var turnAlpha = 1f - Mathf.Exp(-(BotCombatTuning.TurnResponsiveness ?? TurnResponsiveness) * Time.deltaTime);
            var maxTurn = BotCombatTuning.MaxTurnDegreesPerSecond ?? MaxSteeringForceDegrees;
            hRotation = Quaternion.Slerp(Quaternion.identity, hRotation, turnAlpha);
            vRotation = Quaternion.Slerp(Quaternion.identity, vRotation, turnAlpha);

            hRotation = Quaternion.RotateTowards(Quaternion.identity, hRotation, Time.deltaTime * maxTurn);
            vRotation = Quaternion.RotateTowards(Quaternion.identity, vRotation, Time.deltaTime * maxTurn);

            UseDirectDelta = false;
            DesiredHorizontalRotation = hRotation;
            DesiredVerticalRotation = vRotation;
        }

        public IEnumerator<float> ByFpcAsync(Vector3 degreesStep, Vector3 targetDegrees)
        {
            var currentMagnitude = 0f;

            var degreesStepMagnitude = degreesStep.magnitude;
            var targetDegreesMagnitude = targetDegrees.magnitude;

            do
            {
                currentMagnitude += degreesStepMagnitude * Time.deltaTime;
                yield return Timing.WaitForOneFrame;
            }
            while (currentMagnitude < targetDegreesMagnitude);
        }
    }
}
