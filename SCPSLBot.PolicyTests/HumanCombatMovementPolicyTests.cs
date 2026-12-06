using SCPSLBot.AI.FirstPersonControl.Combat;

namespace SCPSLBot.PolicyTests;

public sealed class HumanCombatMovementPolicyTests
{
    [Fact]
    public void SustainedMidRangeFightProducesJumpsAdsAndCrouchesWithoutSpam()
    {
        var policy = new HumanCombatMovementPolicy(seed: 17);
        var jumps = 0;
        var adsTicks = 0;
        var crouchTicks = 0;
        var grounded = true;
        var airUntil = -1f;
        var lastJump = -10f;

        for (var i = 0; i < 600; i++)
        {
            var now = i / 60f;
            if (!grounded && now >= airUntil)
            {
                grounded = true;
            }

            var input = new HumanCombatMovementInput(
                now,
                targetDistance: 9.0f,
                retreatDistance: 4.5f,
                chaseDistance: 11f,
                hasLineOfSight: true,
                isGrounded: grounded,
                isReloading: false,
                isHoldingItem: false,
                canAds: true,
                allowJumping: true,
                allowCrouching: true,
                allowAds: true,
                wallRightBlocked: false,
                wallLeftBlocked: false);

            var d = policy.Tick(in input, minStrafeRun: 0.35f, maxStrafeRun: 0.8f);
            if (d.ShouldJump)
            {
                Assert.True(grounded, "Bot must only initiate jump while grounded");
                Assert.True(now - lastJump >= 0.94f, $"Jump spam detected: dt={now - lastJump:F2}s");
                Assert.False(d.WantsAds, "Bot must drop ADS when jumping");
                Assert.False(d.WantsCrouch, "Bot must stand when jumping");
                jumps++;
                lastJump = now;
                grounded = false;
                airUntil = now + 0.6f;
            }

            if (d.WantsAds)
            {
                Assert.False(d.WantsSprint, "Bot must not sprint while ADSing");
                adsTicks++;
            }

            if (d.WantsCrouch)
            {
                Assert.False(d.WantsSprint, "Bot must not sprint while crouching");
                crouchTicks++;
            }
        }

        Assert.InRange(jumps, 3, 9);
        Assert.True(adsTicks > 40, $"Expected meaningful ADS time in 10s mid-range fight, got {adsTicks} ticks");
        Assert.True(crouchTicks > 10, $"Expected at least one tactical crouch burst, got {crouchTicks} ticks");
    }

    [Fact]
    public void BlockedSideWallImmediatelyFlipsStrafeDirection()
    {
        var policy = new HumanCombatMovementPolicy(seed: 5);
        var initial = policy.Tick(
            new HumanCombatMovementInput(0f, 8f, 4.5f, 11f, true, true, false, false, true, false, false, false, false, false),
            0.5f, 1.0f);
        var dir = initial.StrafeDirection;

        var againstWall = policy.Tick(
            new HumanCombatMovementInput(
                0.05f, 8f, 4.5f, 11f, true, true, false, false, true, false, false, false,
                wallRightBlocked: dir > 0,
                wallLeftBlocked: dir < 0),
            0.5f, 1.0f);

        Assert.Equal(-dir, againstWall.StrafeDirection);
    }

    [Fact]
    public void AirborneBotDoesNotFlipStrafeDirectionMidAir()
    {
        var policy = new HumanCombatMovementPolicy(seed: 31);
        var groundedDecision = policy.Tick(
            new HumanCombatMovementInput(0f, 8f, 4.5f, 11f, true, true, false, false, true, false, false, false, false, false),
            0.05f, 0.05f);
        var dir = groundedDecision.StrafeDirection;

        for (var i = 1; i <= 30; i++)
        {
            var airborne = policy.Tick(
                new HumanCombatMovementInput(i * 0.02f, 8f, 4.5f, 11f, true, false, false, false, true, true, true, true, true, false),
                0.05f, 0.05f);
            Assert.Equal(dir, airborne.StrafeDirection);
            Assert.False(airborne.ShouldJump);
            Assert.False(airborne.WantsAds);
        }
    }

    [Fact]
    public void HoldingItemOrReloadingDropsAds()
    {
        var policy = new HumanCombatMovementPolicy(seed: 12);
        for (var i = 0; i < 200; i++)
        {
            var d = policy.Tick(
                new HumanCombatMovementInput(i * 0.05f, 9f, 4.5f, 11f, true, true, isReloading: false, isHoldingItem: true, true, true, true, true, false, false),
                0.35f, 0.8f);
            Assert.False(d.WantsAds);
            Assert.False(d.WantsCrouch);
        }
    }
}
