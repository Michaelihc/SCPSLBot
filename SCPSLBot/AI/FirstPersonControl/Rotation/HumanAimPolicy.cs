using System;

namespace SCPSLBot.AI.FirstPersonControl.Rotation
{
    /// <summary>
    /// Tuning snapshot for <see cref="HumanAimController"/>. Pure value struct so the kinematics
    /// stay allocation-free and testable outside Unity.
    /// </summary>
    internal readonly struct HumanAimSettings
    {
        public HumanAimSettings(
            float maxTurnDegreesPerSecond,
            float swayScale,
            float recoilScale,
            bool simulatedRecoil)
        {
            MaxTurnDegreesPerSecond = maxTurnDegreesPerSecond;
            SwayScale = swayScale;
            RecoilScale = recoilScale;
            SimulatedRecoil = simulatedRecoil;
        }

        public float MaxTurnDegreesPerSecond { get; }
        public float SwayScale { get; }
        public float RecoilScale { get; }
        public bool SimulatedRecoil { get; }
    }

    internal enum AimContext
    {
        Combat,
        Reloading,
        Directed,
        Navigation,
        Idle,
    }

    /// <summary>
    /// Per-bot human-like view kinematics in (yaw, pitch) degrees:
    /// - Second-order spring-damper tracking with slight saccadic overshoot on larger flicks
    /// - Coupled vertical wrist arc during fast horizontal flicks
    /// - Weapon recoil kick (up + side) with active human pull-down spray control
    /// - Multi-harmonic 2D hand sway, movement stride bob, jump takeoff/landing pitch dip, hit flinch
    /// - Dynamic target vertical weave (chest-neck-head) and gentle idle/watch scanning
    /// </summary>
    internal sealed class HumanAimController
    {
        private const float MaxSubStepSeconds = 0.016f;
        private const float MaxPitchDegrees = 86f;
        private const float MaxRecoilPitchDegrees = 4.6f;
        private const float MaxRecoilPitchAdsDegrees = 2.8f;
        private const float MaxRecoilYawDegrees = 3.0f;
        private const float HitFlinchCooldownSeconds = 0.25f;

        private readonly Random rng;
        private readonly float phaseSeed;

        private float yawVelocity;
        private float pitchVelocity;

        private float recoilPitch;
        private float recoilYaw;
        private float recoilPitchVelocity;
        private float recoilYawVelocity;

        private float impulsePitch;
        private float impulseYaw;
        private float impulsePitchVelocity;
        private float impulseYawVelocity;

        private float aimHeightRatio = 0.78f;
        private float desiredAimHeightRatio = 0.78f;
        private float nextAimHeightShiftAt;

        private float scanYaw;
        private float scanPitch;
        private float desiredScanYaw;
        private float desiredScanPitch;
        private float nextScanShiftAt;

        private float flickArcSign = 1f;
        private float lastFlickArcSwitchAt = -10f;
        private float lastFlinchAt = -10f;
        private float lastShotAt = -10f;
        private int consecutiveShots;

        private float reloadLookSide = 1f;
        private bool wasReloading;

        public HumanAimController(int seed)
        {
            rng = new Random(seed);
            phaseSeed = (float)(rng.NextDouble() * Math.PI * 2.0);
        }

        public float RecoilPitch => recoilPitch;
        public float RecoilYaw => recoilYaw;
        public float ImpulsePitch => impulsePitch;
        public float CurrentAimHeightRatio => aimHeightRatio;
        public int ConsecutiveShots => consecutiveShots;

        public void Reset()
        {
            yawVelocity = 0f;
            pitchVelocity = 0f;
            recoilPitch = 0f;
            recoilYaw = 0f;
            recoilPitchVelocity = 0f;
            recoilYawVelocity = 0f;
            impulsePitch = 0f;
            impulseYaw = 0f;
            impulsePitchVelocity = 0f;
            impulseYawVelocity = 0f;
            scanYaw = 0f;
            scanPitch = 0f;
            desiredScanYaw = 0f;
            desiredScanPitch = 0f;
            consecutiveShots = 0;
            lastShotAt = -10f;
            lastFlinchAt = -10f;
            wasReloading = false;
        }

        /// <summary>
        /// Smoothly varying normalized vertical target height in [0.48, 0.96] (0 = feet/base, 1 = head).
        /// Breaks the dead-flat eye-level horizon lock even on flat terrain.
        /// </summary>
        public float SampleAimHeightRatio(float now, float dt, bool isAds)
        {
            if (now >= nextAimHeightShiftAt)
            {
                nextAimHeightShiftAt = now + NextRange(0.95f, 2.1f);
                desiredAimHeightRatio = isAds
                    ? NextRange(0.70f, 0.96f)
                    : NextRange(0.50f, 0.90f);
            }

            var alpha = 1f - (float)Math.Exp(-3.2 * Math.Max(dt, 0f));
            aimHeightRatio += (desiredAimHeightRatio - aimHeightRatio) * alpha;
            return aimHeightRatio;
        }

        public void NotifyShotFired(float now, float upKickDegrees, float sideKickDegrees, bool isAds, float recoilScale)
        {
            if (now - lastShotAt > 0.35f)
            {
                consecutiveShots = 0;
            }

            consecutiveShots++;
            lastShotAt = now;

            var scale = Math.Max(0f, recoilScale) * (isAds ? 0.50f : 0.78f);
            if (scale <= 0f)
            {
                return;
            }

            var climb = 1f + Math.Min(consecutiveShots - 1, 6) * 0.04f;
            var jitterUp = NextRange(0.82f, 1.20f);
            var sideSign = rng.Next(0, 2) == 0 ? -1f : 1f;
            var upKick = Clamp(Math.Abs(upKickDegrees), 0.35f, 4.5f) * climb * jitterUp * scale;
            var sideKick = Clamp(Math.Abs(sideKickDegrees), 0.15f, 2.2f) * NextRange(0.5f, 1.20f) * sideSign * scale;

            var maxPitch = isAds ? MaxRecoilPitchAdsDegrees : MaxRecoilPitchDegrees;
            recoilPitch = Clamp(recoilPitch + upKick, -1.5f, maxPitch);
            recoilYaw = Clamp(recoilYaw + sideKick, -MaxRecoilYawDegrees, MaxRecoilYawDegrees);
            recoilPitchVelocity += upKick * 6.5f;
            recoilYawVelocity += sideKick * 5.0f;
        }

        public void NotifyJumpTakeoff()
        {
            impulsePitch = Clamp(impulsePitch + NextRange(1.2f, 2.1f), -8f, 8f);
            impulsePitchVelocity += NextRange(10f, 18f);
        }

        public void NotifyJumpLanding()
        {
            impulsePitch = Clamp(impulsePitch - NextRange(2.2f, 3.6f), -9f, 8f);
            impulsePitchVelocity -= NextRange(22f, 34f);
            impulseYaw += NextRange(-0.8f, 0.8f);
        }

        public void NotifyHitFlinch(float now)
        {
            if (now - lastFlinchAt < HitFlinchCooldownSeconds)
            {
                return;
            }

            lastFlinchAt = now;
            var pitchSign = rng.Next(0, 4) == 0 ? -1f : 1f;
            var yawSign = rng.Next(0, 2) == 0 ? -1f : 1f;
            impulsePitch = Clamp(impulsePitch + pitchSign * NextRange(1.0f, 2.2f), -9f, 9f);
            impulseYaw = Clamp(impulseYaw + yawSign * NextRange(0.7f, 1.9f), -8f, 8f);
            impulsePitchVelocity += pitchSign * NextRange(14f, 24f);
            impulseYawVelocity += yawSign * NextRange(10f, 20f);
        }

        /// <summary>
        /// Advances the human aim controller for one frame and returns the (deltaYaw, deltaPitch)
        /// in degrees to apply to FpcMouseLook.CurrentHorizontal and CurrentVertical.
        /// </summary>
        public (float DeltaYaw, float DeltaPitch) Step(
            float now,
            float dt,
            float currentYaw,
            float currentPitch,
            float targetYaw,
            float targetPitch,
            AimContext context,
            bool isAds,
            bool isGrounded,
            bool isSprinting,
            float horizontalSpeed,
            in HumanAimSettings settings)
        {
            if (dt <= 1e-5f)
            {
                return (0f, 0f);
            }

            var clampedDt = Math.Min(dt, 0.1f);
            UpdateReloadState(context);
            UpdateScanOffset(now, clampedDt, context);

            var simYaw = currentYaw;
            var simPitch = currentPitch;
            var remaining = clampedDt;
            var firingRecently = (now - lastShotAt) < 0.22f;

            while (remaining > 1e-5f)
            {
                var step = Math.Min(remaining, MaxSubStepSeconds);
                remaining -= step;

                StepSecondarySprings(step, firingRecently);

                ComputeDesiredOffsets(
                    now,
                    context,
                    isAds,
                    isGrounded,
                    isSprinting,
                    horizontalSpeed,
                    settings,
                    out var offsetYaw,
                    out var offsetPitch);

                var goalYaw = NormalizeAngle360(targetYaw + offsetYaw);
                var goalPitch = Clamp(targetPitch + offsetPitch, -MaxPitchDegrees, MaxPitchDegrees);

                var errYaw = DeltaAngle(simYaw, goalYaw);
                var errPitch = goalPitch - simPitch;
                var errMag = (float)Math.Sqrt(errYaw * errYaw + errPitch * errPitch);

                // Pick a fresh wrist arc direction at the start of a noticeable horizontal flick.
                if (Math.Abs(errYaw) > 22f && now - lastFlickArcSwitchAt > 0.35f)
                {
                    lastFlickArcSwitchAt = now;
                    flickArcSign = rng.Next(0, 2) == 0 ? -1f : 1f;
                }

                SelectSpringParameters(context, isAds, errMag, Math.Abs(yawVelocity), out var omega, out var zeta);

                var accYaw = omega * omega * errYaw - 2f * zeta * omega * yawVelocity;
                var accPitch = omega * omega * errPitch - 2f * zeta * omega * pitchVelocity;

                // Coupled vertical wrist arc on fast horizontal mouse swipes (real wrists arc ~1.5-3 deg mid-flick).
                if (context is AimContext.Combat or AimContext.Directed or AimContext.Reloading)
                {
                    var absYawVel = Math.Abs(yawVelocity);
                    if (absYawVel > 90f)
                    {
                        var arcStrength = Math.Min((absYawVel - 90f) / 320f, 1f);
                        accPitch += flickArcSign * arcStrength * 2.4f * omega * omega * settings.SwayScale;
                    }
                }

                yawVelocity += accYaw * step;
                pitchVelocity += accPitch * step;

                var maxSpeed = Math.Max(120f, settings.MaxTurnDegreesPerSecond);
                var speedMag = (float)Math.Sqrt(yawVelocity * yawVelocity + pitchVelocity * pitchVelocity);
                if (speedMag > maxSpeed)
                {
                    var ratio = maxSpeed / speedMag;
                    yawVelocity *= ratio;
                    pitchVelocity *= ratio;
                }

                simYaw = NormalizeAngle360(simYaw + yawVelocity * step);
                simPitch = Clamp(simPitch + pitchVelocity * step, -MaxPitchDegrees, MaxPitchDegrees);
            }

            var deltaYaw = DeltaAngle(currentYaw, simYaw);
            var deltaPitch = simPitch - currentPitch;
            return (deltaYaw, deltaPitch);
        }

        private void UpdateReloadState(AimContext context)
        {
            var isReloading = context == AimContext.Reloading;
            if (isReloading && !wasReloading)
            {
                reloadLookSide = rng.Next(0, 2) == 0 ? -1f : 1f;
            }

            wasReloading = isReloading;
        }

        private void UpdateScanOffset(float now, float dt, AimContext context)
        {
            if (context is AimContext.Idle or AimContext.Directed)
            {
                if (now >= nextScanShiftAt)
                {
                    nextScanShiftAt = now + (context == AimContext.Idle
                        ? NextRange(1.1f, 2.4f)
                        : NextRange(0.75f, 1.5f));
                    var maxYaw = context == AimContext.Idle ? 5.5f : 1.8f;
                    var maxPitch = context == AimContext.Idle ? 2.6f : 1.1f;
                    desiredScanYaw = NextRange(-maxYaw, maxYaw);
                    desiredScanPitch = NextRange(-maxPitch, maxPitch);
                }
            }
            else
            {
                desiredScanYaw = 0f;
                desiredScanPitch = 0f;
            }

            var alpha = 1f - (float)Math.Exp(-2.6 * dt);
            scanYaw += (desiredScanYaw - scanYaw) * alpha;
            scanPitch += (desiredScanPitch - scanPitch) * alpha;
        }

        private void StepSecondarySprings(float dt, bool firingRecently)
        {
            // Active human spray control: crisp visible kick on each shot, promptly pulled back down onto target.
            var recoilOmega = firingRecently ? 15.0f : 20.0f;
            const float recoilZeta = 0.86f;
            recoilPitchVelocity += (-recoilOmega * recoilOmega * recoilPitch - 2f * recoilZeta * recoilOmega * recoilPitchVelocity) * dt;
            recoilYawVelocity += (-recoilOmega * recoilOmega * recoilYaw - 2f * recoilZeta * recoilOmega * recoilYawVelocity) * dt;
            recoilPitch = Clamp(recoilPitch + recoilPitchVelocity * dt, -2.0f, MaxRecoilPitchDegrees);
            recoilYaw = Clamp(recoilYaw + recoilYawVelocity * dt, -MaxRecoilYawDegrees, MaxRecoilYawDegrees);

            // Jump takeoff/landing dip and hit-flinch impulses spring smoothly back to zero.
            const float impOmega = 14f;
            const float impZeta = 0.78f;
            impulsePitchVelocity += (-impOmega * impOmega * impulsePitch - 2f * impZeta * impOmega * impulsePitchVelocity) * dt;
            impulseYawVelocity += (-impOmega * impOmega * impulseYaw - 2f * impZeta * impOmega * impulseYawVelocity) * dt;
            impulsePitch = Clamp(impulsePitch + impulsePitchVelocity * dt, -10f, 10f);
            impulseYaw = Clamp(impulseYaw + impulseYawVelocity * dt, -9f, 9f);
        }

        private void ComputeDesiredOffsets(
            float now,
            AimContext context,
            bool isAds,
            bool isGrounded,
            bool isSprinting,
            float horizontalSpeed,
            in HumanAimSettings settings,
            out float offsetYaw,
            out float offsetPitch)
        {
            var swayScale = Math.Max(0f, settings.SwayScale);

            // Multi-harmonic organic hand motion (smooth, never periodic-looking).
            var wYaw = 0.55f * (float)Math.Sin(now * 2.15 + phaseSeed)
                     + 0.30f * (float)Math.Sin(now * 4.65 + phaseSeed * 1.7)
                     + 0.15f * (float)Math.Sin(now * 8.20 + phaseSeed * 0.6);
            var wPitch = 0.55f * (float)Math.Sin(now * 1.85 + phaseSeed * 2.3)
                       + 0.30f * (float)Math.Sin(now * 3.95 + phaseSeed * 0.9)
                       + 0.15f * (float)Math.Sin(now * 7.15 + phaseSeed * 1.4);

            float ampYaw;
            float ampPitch;
            switch (context)
            {
                case AimContext.Combat:
                    if (isAds)
                    {
                        ampYaw = 0.38f;
                        ampPitch = 0.30f;
                    }
                    else if (!isGrounded)
                    {
                        ampYaw = 1.45f;
                        ampPitch = 1.20f;
                    }
                    else
                    {
                        ampYaw = 1.15f;
                        ampPitch = 0.88f;
                    }
                    break;
                case AimContext.Reloading:
                    ampYaw = 1.35f;
                    ampPitch = 0.95f;
                    break;
                case AimContext.Directed:
                    ampYaw = 0.55f;
                    ampPitch = 0.45f;
                    break;
                case AimContext.Navigation:
                    // Keep small so door interaction raycasts stay accurate while walking.
                    ampYaw = 0.50f;
                    ampPitch = 0.45f;
                    break;
                default:
                    ampYaw = 0.65f;
                    ampPitch = 0.48f;
                    break;
            }

            offsetYaw = wYaw * ampYaw * swayScale;
            offsetPitch = wPitch * ampPitch * swayScale;

            // Subtle stride head-bob when moving on foot (not while ADSing).
            if (isGrounded && !isAds && horizontalSpeed > 1.2f)
            {
                var speedFactor = Math.Min(horizontalSpeed / 5.2f, 1.1f);
                var strideFreq = isSprinting ? 2.65 : 1.95;
                var strideAmp = (isSprinting ? 0.95f : 0.45f) * speedFactor * swayScale;
                offsetPitch += (float)Math.Sin(now * strideFreq * 6.2831853 + phaseSeed) * strideAmp;
                offsetYaw += (float)Math.Cos(now * strideFreq * 3.1415926 + phaseSeed) * strideAmp * 0.35f;
            }

            // Reloading: players naturally dip the barrel and glance slightly toward movement/cover.
            if (context == AimContext.Reloading)
            {
                offsetPitch -= 5.2f * Math.Min(swayScale, 1.2f);
                offsetYaw += reloadLookSide * 10.5f * Math.Min(swayScale, 1.2f);
            }

            if (context is AimContext.Idle or AimContext.Directed)
            {
                offsetYaw += scanYaw * swayScale;
                offsetPitch += scanPitch * swayScale;
            }

            if (settings.SimulatedRecoil)
            {
                offsetPitch += recoilPitch;
                offsetYaw += recoilYaw;
            }

            offsetPitch += impulsePitch;
            offsetYaw += impulseYaw;
        }

        private static void SelectSpringParameters(AimContext context, bool isAds, float errMag, float absYawVel, out float omega, out float zeta)
        {
            switch (context)
            {
                case AimContext.Combat:
                    if (errMag > 16f || absYawVel > 150f)
                    {
                        // Saccadic flick: stays lightly underdamped through the swing so a fast turn
                        // genuinely overshoots by ~3-6% and micro-corrects onto the target.
                        omega = isAds ? 20f : 22f;
                        zeta = 0.64f;
                    }
                    else if (errMag > 5f)
                    {
                        omega = isAds ? 17.5f : 16f;
                        zeta = 0.80f;
                    }
                    else
                    {
                        omega = isAds ? 16f : 13.5f;
                        zeta = 0.92f;
                    }
                    break;
                case AimContext.Directed:
                    omega = (errMag > 18f || absYawVel > 140f) ? 16.5f : 12.5f;
                    zeta = (errMag > 18f || absYawVel > 140f) ? 0.72f : 0.92f;
                    break;
                case AimContext.Reloading:
                    omega = 10.5f;
                    zeta = 0.90f;
                    break;
                case AimContext.Navigation:
                    omega = 12f;
                    zeta = 0.94f;
                    break;
                default:
                    omega = 7.5f;
                    zeta = 0.95f;
                    break;
            }
        }

        private float NextRange(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        private static float Clamp(float value, float min, float max)
            => value < min ? min : (value > max ? max : value);

        public static float NormalizeAngle360(float angle)
        {
            angle %= 360f;
            if (angle < 0f)
            {
                angle += 360f;
            }

            return angle;
        }

        public static float DeltaAngle(float current, float target)
        {
            var delta = (target - current) % 360f;
            if (delta > 180f)
            {
                delta -= 360f;
            }
            else if (delta < -180f)
            {
                delta += 360f;
            }

            return delta;
        }
    }
}
