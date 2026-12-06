using System;

namespace SCPSLBot.AI.FirstPersonControl.Combat
{
    internal enum CombatFootworkMode
    {
        SprintStrafe,
        AdsBurst,
        DiagonalPush,
        DiagonalRetreat,
        CounterStrafePause,
    }

    internal readonly struct HumanCombatMovementInput
    {
        public HumanCombatMovementInput(
            float now,
            float targetDistance,
            float retreatDistance,
            float chaseDistance,
            bool hasLineOfSight,
            bool isGrounded,
            bool isReloading,
            bool isHoldingItem,
            bool canAds,
            bool allowJumping,
            bool allowCrouching,
            bool allowAds,
            bool wallRightBlocked,
            bool wallLeftBlocked)
        {
            Now = now;
            TargetDistance = targetDistance;
            RetreatDistance = retreatDistance;
            ChaseDistance = chaseDistance;
            HasLineOfSight = hasLineOfSight;
            IsGrounded = isGrounded;
            IsReloading = isReloading;
            IsHoldingItem = isHoldingItem;
            CanAds = canAds;
            AllowJumping = allowJumping;
            AllowCrouching = allowCrouching;
            AllowAds = allowAds;
            WallRightBlocked = wallRightBlocked;
            WallLeftBlocked = wallLeftBlocked;
        }

        public float Now { get; }
        public float TargetDistance { get; }
        public float RetreatDistance { get; }
        public float ChaseDistance { get; }
        public bool HasLineOfSight { get; }
        public bool IsGrounded { get; }
        public bool IsReloading { get; }
        public bool IsHoldingItem { get; }
        public bool CanAds { get; }
        public bool AllowJumping { get; }
        public bool AllowCrouching { get; }
        public bool AllowAds { get; }
        public bool WallRightBlocked { get; }
        public bool WallLeftBlocked { get; }
    }

    internal readonly struct HumanCombatMovementDecision
    {
        public HumanCombatMovementDecision(
            CombatFootworkMode mode,
            int strafeDirection,
            float forwardWeight,
            float rightWeight,
            bool wantsSprint,
            bool wantsCrouch,
            bool wantsAds,
            bool shouldJump,
            bool burstAllowsFire)
        {
            Mode = mode;
            StrafeDirection = strafeDirection;
            ForwardWeight = forwardWeight;
            RightWeight = rightWeight;
            WantsSprint = wantsSprint;
            WantsCrouch = wantsCrouch;
            WantsAds = wantsAds;
            ShouldJump = shouldJump;
            BurstAllowsFire = burstAllowsFire;
        }

        public CombatFootworkMode Mode { get; }
        public int StrafeDirection { get; }
        public float ForwardWeight { get; }
        public float RightWeight { get; }
        public bool WantsSprint { get; }
        public bool WantsCrouch { get; }
        public bool WantsAds { get; }
        public bool ShouldJump { get; }
        public bool BurstAllowsFire { get; }
    }

    /// <summary>
    /// Frame-rate-independent organic human combat locomotion and rhythm controller:
    /// - Alternates sprint-strafing, diagonal pushes/retreats, brief counter-strafe hesitations,
    ///   and mid-range ADS bursts (occasionally paired with brief tactical crouch-sprays)
    /// - Schedules athletic evasive combat jumps (on damage, reload, strafe reversals, and cadence)
    ///   while locking air-strafe direction so bots never snap 180 degrees mid-air
    /// - Flips away from side walls so bots do not grind against corridor boundaries
    /// </summary>
    internal sealed class HumanCombatMovementPolicy
    {
        private const float MinAdsDistance = 5.5f;
        private const float DropAdsDistance = 4.2f;
        private const float MinJumpCooldownSeconds = 1.35f;
        private const float MinCrouchCooldownSeconds = 2.0f;

        private readonly Random rng;

        private CombatFootworkMode mode = CombatFootworkMode.SprintStrafe;
        private float modeEndsAt;
        private int strafeDirection = 1;
        private float strafeRunStart;
        private float nextStrafeFlipAt;

        private float lastJumpAt = -10f;
        private float nextScheduledJumpAt = -1f;
        private float nextReloadJumpAt = -1f;
        private bool pendingDamageJump;
        private float pendingDamageJumpUntil = -1f;

        private float crouchUntil = -1f;
        private float nextCrouchAllowedAt = -1f;
        private float nextScheduledCrouchAt = -1f;
        private float pendingDamageCrouchUntil = -1f;

        private bool inBurstFire = true;
        private float nextBurstSwitchAt = -1f;
        private bool wasReloading;

        public HumanCombatMovementPolicy(int seed)
        {
            rng = new Random(seed);
            strafeDirection = rng.Next(0, 2) == 0 ? -1 : 1;
        }

        public CombatFootworkMode CurrentMode => mode;
        public int StrafeDirection => strafeDirection;

        public void Reset()
        {
            mode = CombatFootworkMode.SprintStrafe;
            modeEndsAt = 0f;
            strafeRunStart = 0f;
            nextStrafeFlipAt = 0f;
            lastJumpAt = -10f;
            nextScheduledJumpAt = -1f;
            nextReloadJumpAt = -1f;
            pendingDamageJump = false;
            pendingDamageJumpUntil = -1f;
            crouchUntil = -1f;
            nextCrouchAllowedAt = -1f;
            nextScheduledCrouchAt = -1f;
            pendingDamageCrouchUntil = -1f;
            inBurstFire = true;
            nextBurstSwitchAt = -1f;
            wasReloading = false;
        }

        public void NotifyDamaged(float now)
        {
            // React to incoming fire with a high-probability evasive hop (or brief crouch dip).
            if (rng.NextDouble() < 0.65)
            {
                pendingDamageJump = true;
                pendingDamageJumpUntil = now + 0.40f;
            }
            else if (rng.NextDouble() < 0.45)
            {
                pendingDamageCrouchUntil = now + 0.35f;
            }

            if (now >= strafeRunStart + 0.30f)
            {
                nextStrafeFlipAt = Math.Min(nextStrafeFlipAt, now + 0.08f);
            }
        }

        public HumanCombatMovementDecision Tick(in HumanCombatMovementInput input, float minStrafeRun, float maxStrafeRun)
        {
            var now = input.Now;
            if (nextScheduledJumpAt < 0f)
            {
                nextScheduledJumpAt = now + NextRange(0.45f, 1.35f);
            }

            if (nextScheduledCrouchAt < 0f)
            {
                nextScheduledCrouchAt = now + NextRange(1.4f, 3.2f);
            }

            if (nextBurstSwitchAt < 0f)
            {
                inBurstFire = true;
                nextBurstSwitchAt = now + NextRange(0.65f, 1.35f);
            }

            if (input.IsReloading && !wasReloading)
            {
                nextReloadJumpAt = now + NextRange(0.15f, 0.55f);
            }

            wasReloading = input.IsReloading;
            UpdateBurstCadence(now, input.IsReloading, input.IsHoldingItem);

            // Never abruptly flip strafe mid-air; preserve natural jump-strafe arcs.
            var flippedSide = false;
            if (input.IsGrounded)
            {
                if (strafeDirection > 0 && input.WallRightBlocked && !input.WallLeftBlocked)
                {
                    strafeDirection = -1;
                    strafeRunStart = now;
                    nextStrafeFlipAt = now + NextRange(minStrafeRun, maxStrafeRun);
                    flippedSide = true;
                }
                else if (strafeDirection < 0 && input.WallLeftBlocked && !input.WallRightBlocked)
                {
                    strafeDirection = 1;
                    strafeRunStart = now;
                    nextStrafeFlipAt = now + NextRange(minStrafeRun, maxStrafeRun);
                    flippedSide = true;
                }
                else if (now >= nextStrafeFlipAt)
                {
                    var nextDir = rng.Next(0, 2) == 0 ? -1 : 1;
                    flippedSide = nextDir != strafeDirection;
                    strafeDirection = nextDir;
                    strafeRunStart = now;
                    nextStrafeFlipAt = now + NextRange(minStrafeRun, maxStrafeRun);
                }
            }

            var enteredAds = UpdateFootworkMode(in input, flippedSide);

            var wantsAds = input.AllowAds
                           && input.CanAds
                           && mode == CombatFootworkMode.AdsBurst
                           && input.HasLineOfSight
                           && input.IsGrounded
                           && !input.IsReloading
                           && !input.IsHoldingItem
                           && input.TargetDistance >= DropAdsDistance;

            var wantsCrouch = false;
            if (input.AllowCrouching && input.IsGrounded && !input.IsReloading && !input.IsHoldingItem)
            {
                if (now < crouchUntil)
                {
                    wantsCrouch = true;
                }
                else if (now >= nextCrouchAllowedAt
                         && ((enteredAds && rng.NextDouble() < 0.50)
                             || (now <= pendingDamageCrouchUntil && !pendingDamageJump)
                             || (input.HasLineOfSight && now >= nextScheduledCrouchAt)))
                {
                    crouchUntil = now + NextRange(0.48f, 0.90f);
                    nextCrouchAllowedAt = crouchUntil + NextRange(MinCrouchCooldownSeconds, 3.4f);
                    nextScheduledCrouchAt = crouchUntil + NextRange(2.4f, 4.6f);
                    pendingDamageCrouchUntil = -1f;
                    wantsCrouch = true;
                }
            }
            else
            {
                crouchUntil = -1f;
            }

            var shouldJump = EvaluateJump(in input, flippedSide, wantsAds);
            if (shouldJump)
            {
                lastJumpAt = now;
                pendingDamageJump = false;
                pendingDamageJumpUntil = -1f;
                crouchUntil = -1f;
                wantsCrouch = false;
                wantsAds = false;
                if (mode == CombatFootworkMode.AdsBurst || mode == CombatFootworkMode.CounterStrafePause)
                {
                    mode = CombatFootworkMode.SprintStrafe;
                    modeEndsAt = now + NextRange(0.55f, 1.05f);
                }

                nextScheduledJumpAt = now + NextRange(1.65f, 2.75f);
                if (input.IsReloading)
                {
                    nextReloadJumpAt = now + NextRange(1.30f, 1.90f);
                }
            }

            ComputeMoveWeights(in input, out var forwardWeight, out var rightWeight);

            var wantsSprint = !wantsAds
                              && !wantsCrouch
                              && mode != CombatFootworkMode.CounterStrafePause;

            return new HumanCombatMovementDecision(
                mode,
                strafeDirection,
                forwardWeight,
                rightWeight,
                wantsSprint,
                wantsCrouch,
                wantsAds,
                shouldJump,
                inBurstFire || input.TargetDistance < 6.5f);
        }

        private void UpdateBurstCadence(float now, bool isReloading, bool isHoldingItem)
        {
            if (isReloading || isHoldingItem)
            {
                inBurstFire = true;
                nextBurstSwitchAt = now + NextRange(0.6f, 1.2f);
                return;
            }

            if (now < nextBurstSwitchAt)
            {
                return;
            }

            inBurstFire = !inBurstFire;
            nextBurstSwitchAt = now + (inBurstFire ? NextRange(0.65f, 1.45f) : NextRange(0.12f, 0.28f));
        }

        private bool UpdateFootworkMode(in HumanCombatMovementInput input, bool flippedSide)
        {
            var now = input.Now;

            if (input.IsReloading)
            {
                mode = CombatFootworkMode.DiagonalRetreat;
                modeEndsAt = now + 0.35f;
                return false;
            }

            if (input.IsHoldingItem)
            {
                if (mode == CombatFootworkMode.AdsBurst || now >= modeEndsAt)
                {
                    mode = input.TargetDistance < input.RetreatDistance + 1.5f
                        ? CombatFootworkMode.DiagonalRetreat
                        : CombatFootworkMode.SprintStrafe;
                    modeEndsAt = now + NextRange(0.45f, 0.95f);
                }
                return false;
            }

            if (mode == CombatFootworkMode.AdsBurst
                && (!input.AllowAds || !input.CanAds || !input.HasLineOfSight || input.TargetDistance < DropAdsDistance || !input.IsGrounded))
            {
                mode = CombatFootworkMode.SprintStrafe;
                modeEndsAt = now + NextRange(0.50f, 1.05f);
                return false;
            }

            if (flippedSide && input.IsGrounded && mode == CombatFootworkMode.SprintStrafe && rng.NextDouble() < 0.22)
            {
                mode = CombatFootworkMode.CounterStrafePause;
                modeEndsAt = now + NextRange(0.10f, 0.20f);
                return false;
            }

            if (now < modeEndsAt)
            {
                return false;
            }

            var canStartAds = input.AllowAds
                              && input.CanAds
                              && input.HasLineOfSight
                              && input.IsGrounded
                              && input.TargetDistance >= MinAdsDistance;

            var roll = rng.NextDouble();
            if (canStartAds && roll < 0.45)
            {
                mode = CombatFootworkMode.AdsBurst;
                modeEndsAt = now + NextRange(0.85f, 1.75f);
                return true;
            }

            if (input.TargetDistance < input.RetreatDistance + 0.8f && roll < 0.72)
            {
                mode = CombatFootworkMode.DiagonalRetreat;
                modeEndsAt = now + NextRange(0.50f, 1.00f);
            }
            else if (input.TargetDistance > input.ChaseDistance * 0.65f && roll < 0.78)
            {
                mode = CombatFootworkMode.DiagonalPush;
                modeEndsAt = now + NextRange(0.55f, 1.15f);
            }
            else
            {
                mode = CombatFootworkMode.SprintStrafe;
                modeEndsAt = now + NextRange(0.55f, 1.25f);
            }

            return false;
        }

        private bool EvaluateJump(in HumanCombatMovementInput input, bool flippedSide, bool wantsAds)
        {
            if (!input.AllowJumping || !input.IsGrounded)
            {
                return false;
            }

            var now = input.Now;
            var sinceLastJump = now - lastJumpAt;
            if (sinceLastJump < MinJumpCooldownSeconds)
            {
                return false;
            }

            if (pendingDamageJump && now > pendingDamageJumpUntil)
            {
                pendingDamageJump = false;
            }

            // Reloading under threat: athletic jump-jink to avoid headshots.
            if (input.IsReloading && nextReloadJumpAt >= 0f && now >= nextReloadJumpAt)
            {
                return true;
            }

            // Taking sudden fire: reactive evasive hop.
            if (pendingDamageJump && sinceLastJump >= 1.45f)
            {
                return true;
            }

            if (wantsAds)
            {
                // Stay steady while ADSing unless we've gone a long time without moving vertically.
                return now >= nextScheduledJumpAt + 1.0f;
            }

            // Classic SCP:SL jump-strafe on direction reversal.
            if (flippedSide && sinceLastJump >= 1.55f && rng.NextDouble() < 0.48)
            {
                return true;
            }

            // Regular athletic combat jump cadence.
            return now >= nextScheduledJumpAt;
        }

        private void ComputeMoveWeights(in HumanCombatMovementInput input, out float forwardWeight, out float rightWeight)
        {
            rightWeight = strafeDirection;
            forwardWeight = 0f;

            switch (mode)
            {
                case CombatFootworkMode.CounterStrafePause:
                    rightWeight = strafeDirection * 0.25f;
                    forwardWeight = 0f;
                    break;
                case CombatFootworkMode.AdsBurst:
                    rightWeight = strafeDirection * 0.72f;
                    if (input.TargetDistance < input.RetreatDistance)
                    {
                        forwardWeight = -0.55f;
                    }
                    else if (input.TargetDistance > input.ChaseDistance * 0.85f)
                    {
                        forwardWeight = 0.30f;
                    }
                    break;
                case CombatFootworkMode.DiagonalPush:
                    forwardWeight = 0.65f;
                    rightWeight = strafeDirection * 0.85f;
                    break;
                case CombatFootworkMode.DiagonalRetreat:
                    forwardWeight = -0.78f;
                    rightWeight = strafeDirection * 0.72f;
                    break;
                default:
                    if (input.TargetDistance < input.RetreatDistance)
                    {
                        forwardWeight = -0.85f;
                    }
                    else if (input.TargetDistance > input.ChaseDistance * 0.75f)
                    {
                        forwardWeight = 0.45f;
                    }
                    break;
            }
        }

        private float NextRange(float min, float max) => min + (float)rng.NextDouble() * (max - min);
    }
}
