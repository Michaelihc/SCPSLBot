using SCPSLBot.AI.FirstPersonControl.Rotation;

namespace SCPSLBot.PolicyTests;

public sealed class HumanAimPolicyTests
{
    private static readonly HumanAimSettings DefaultSettings = new(
        maxTurnDegreesPerSecond: 900f,
        swayScale: 1.0f,
        recoilScale: 1.0f,
        simulatedRecoil: true);

    [Fact]
    public void FlatCombatTrackingProducesOrganicVerticalPitchMotion()
    {
        var aim = new HumanAimController(seed: 42);
        var yaw = 0f;
        var pitch = 0f;
        var minPitch = float.PositiveInfinity;
        var maxPitch = float.NegativeInfinity;

        for (var i = 0; i < 240; i++)
        {
            var now = i / 60f;
            var (dy, dp) = aim.Step(
                now,
                dt: 1f / 60f,
                currentYaw: yaw,
                currentPitch: pitch,
                targetYaw: 0f,
                targetPitch: 0f,
                context: AimContext.Combat,
                isAds: false,
                isGrounded: true,
                isSprinting: true,
                horizontalSpeed: 5.2f,
                in DefaultSettings);
            yaw = HumanAimController.NormalizeAngle360(yaw + dy);
            pitch += dp;
            minPitch = Math.Min(minPitch, pitch);
            maxPitch = Math.Max(maxPitch, pitch);
        }

        // Even on flat ground with target at 0 deg pitch, organic hand sway + stride bob moves vertically.
        Assert.True(maxPitch - minPitch > 1.5f, $"Expected natural pitch span > 1.5 deg, got {maxPitch - minPitch:F2}");
        Assert.InRange(maxPitch, -10f, 10f);
        Assert.InRange(minPitch, -10f, 10f);
    }

    [Fact]
    public void SimulatedRecoilKicksUpAndPullsBackDown()
    {
        var aim = new HumanAimController(seed: 123);
        var yaw = 10f;
        var pitch = 0f;
        var peakPitch = 0f;

        // Fire a 6-round burst at ~10 Hz
        for (var i = 0; i < 60; i++)
        {
            var now = i / 60f;
            if (i % 6 == 0 && i < 36)
            {
                aim.NotifyShotFired(now, upKickDegrees: 1.8f, sideKickDegrees: 0.7f, isAds: false, recoilScale: 1.0f);
            }

            var (dy, dp) = aim.Step(
                now,
                dt: 1f / 60f,
                currentYaw: yaw,
                currentPitch: pitch,
                targetYaw: 10f,
                targetPitch: 0f,
                context: AimContext.Combat,
                isAds: false,
                isGrounded: true,
                isSprinting: false,
                horizontalSpeed: 0f,
                in DefaultSettings);
            yaw = HumanAimController.NormalizeAngle360(yaw + dy);
            pitch += dp;
            peakPitch = Math.Max(peakPitch, pitch);
        }

        Assert.True(peakPitch > 2.5f, $"Expected clear upward recoil climb > 2.5 deg, got {peakPitch:F2}");

        // Let spray control pull back down over 0.6 s after stopping fire.
        for (var i = 60; i < 96; i++)
        {
            var now = i / 60f;
            var (dy, dp) = aim.Step(
                now,
                dt: 1f / 60f,
                currentYaw: yaw,
                currentPitch: pitch,
                targetYaw: 10f,
                targetPitch: 0f,
                context: AimContext.Combat,
                isAds: false,
                isGrounded: true,
                isSprinting: false,
                horizontalSpeed: 0f,
                in DefaultSettings);
            yaw = HumanAimController.NormalizeAngle360(yaw + dy);
            pitch += dp;
        }

        Assert.True(pitch < peakPitch - 1.5f, $"Expected recoil pull-down after burst; peak={peakPitch:F2}, final={pitch:F2}");
    }

    [Fact]
    public void LargeHorizontalFlickExhibitsSaccadicOvershootAndVerticalWristArc()
    {
        var aim = new HumanAimController(seed: 7);
        var noSway = new HumanAimSettings(900f, swayScale: 1.0f, recoilScale: 0f, simulatedRecoil: false);
        var yaw = 0f;
        var pitch = 0f;
        var maxYaw = 0f;
        var maxAbsPitch = 0f;

        for (var i = 0; i < 90; i++)
        {
            var now = i / 60f;
            var (dy, dp) = aim.Step(
                now,
                dt: 1f / 60f,
                currentYaw: yaw,
                currentPitch: pitch,
                targetYaw: 60f,
                targetPitch: 0f,
                context: AimContext.Combat,
                isAds: true,
                isGrounded: true,
                isSprinting: false,
                horizontalSpeed: 0f,
                in noSway);
            yaw += dy;
            pitch += dp;
            maxYaw = Math.Max(maxYaw, yaw);
            maxAbsPitch = Math.Max(maxAbsPitch, Math.Abs(pitch));
        }

        // Underdamped flick overshoots slightly past 60 deg, arcs vertically mid-swipe, then settles near 60 deg.
        Assert.True(maxYaw > 60.5f, $"Expected slight saccadic overshoot past 60 deg, peak={maxYaw:F2}");
        Assert.True(maxAbsPitch > 0.6f, $"Expected subtle vertical wrist arc on 60 deg flick, got {maxAbsPitch:F2}");
        Assert.InRange(yaw, 57f, 63f);
    }

    [Fact]
    public void JumpLandingImpulseDipsPitchDownAndRecovers()
    {
        var aim = new HumanAimController(seed: 99);
        var quiet = new HumanAimSettings(900f, swayScale: 0f, recoilScale: 0f, simulatedRecoil: false);
        var pitch = 0f;
        var minPitch = 0f;

        aim.NotifyJumpLanding();
        for (var i = 0; i < 40; i++)
        {
            var (_, dp) = aim.Step(
                i / 60f,
                dt: 1f / 60f,
                currentYaw: 0f,
                currentPitch: pitch,
                targetYaw: 0f,
                targetPitch: 0f,
                context: AimContext.Combat,
                isAds: false,
                isGrounded: true,
                isSprinting: false,
                horizontalSpeed: 0f,
                in quiet);
            pitch += dp;
            minPitch = Math.Min(minPitch, pitch);
        }

        Assert.True(minPitch < -1.5f, $"Expected downward pitch dip on landing, got {minPitch:F2}");
        Assert.InRange(pitch, -0.8f, 0.8f);
    }

    [Fact]
    public void ReloadContextDipsMuzzleAndVariesAimHeightOverTime()
    {
        var aim = new HumanAimController(seed: 19);
        var pitch = 0f;
        for (var i = 0; i < 45; i++)
        {
            var (_, dp) = aim.Step(
                i / 60f,
                dt: 1f / 60f,
                currentYaw: 0f,
                currentPitch: pitch,
                targetYaw: 0f,
                targetPitch: 0f,
                context: AimContext.Reloading,
                isAds: false,
                isGrounded: true,
                isSprinting: false,
                horizontalSpeed: 3f,
                in DefaultSettings);
            pitch += dp;
        }

        Assert.True(pitch < -2.5f, $"Expected downward reload dip, got {pitch:F2}");

        var minRatio = 1f;
        var maxRatio = 0f;
        for (var i = 0; i < 300; i++)
        {
            var r = aim.SampleAimHeightRatio(i / 60f, 1f / 60f, isAds: false);
            minRatio = Math.Min(minRatio, r);
            maxRatio = Math.Max(maxRatio, r);
        }

        Assert.True(maxRatio - minRatio > 0.12f, $"Expected dynamic aim height shift over time, span={maxRatio - minRatio:F2}");
    }
}
