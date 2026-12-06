namespace SCPSLBot.Api;

/// <summary>
/// Optional server-wide overrides of how bots move and aim in a fight, on top of <c>bot_difficulty</c>.
/// This fork enables organic human-like combat (vertical jumping, crouching, ADS bursts, weapon recoil,
/// and natural aim dynamics) by default; callers can tune or disable individual behaviours for A/B checks.
/// </summary>
public static class BotCombatTuning
{
    /// <summary>
    /// How fast a bot's view closes on where it wants to look, per second (exponential, legacy look mode).
    /// The default is 4.7: about 63% of an aim error is closed in 0.21 s. Higher values snap faster.
    /// </summary>
    public static float? TurnResponsiveness { get; set; }

    /// <summary>The fastest a bot's view turns, in degrees per second. The default is 640 (900 in human-like mode).</summary>
    public static float? MaxTurnDegreesPerSecond { get; set; }

    /// <summary>
    /// Armed humans sprint while they fight (strafing, closing in, backing off) instead of walking, as long as
    /// their stamina lasts.
    /// </summary>
    public static bool SprintInCombat { get; set; } = true;

    /// <summary>
    /// The shortest and longest strafe run in seconds before a bot picks a side again. Unset, the difficulty's
    /// own timing applies. Both must be set for the override to apply.
    /// </summary>
    public static float? MinStrafeRunSeconds { get; set; }

    /// <inheritdoc cref="MinStrafeRunSeconds"/>
    public static float? MaxStrafeRunSeconds { get; set; }

    /// <summary>
    /// Master switch for organic human-like combat: spring-damper aim with saccadic overshoot and wrist arcs,
    /// vertical jumping, tactical crouching, mid-range ADS bursts, simulated weapon recoil, and alive scanning.
    /// Set to false to compare against the flat legacy aim/movement behaviour.
    /// </summary>
    public static bool HumanlikeCombat { get; set; } = true;

    /// <summary>Armed humans take athletic evasive jumps during combat, reloads, and under fire.</summary>
    public static bool CombatJumping { get; set; } = true;

    /// <summary>Armed humans occasionally dip into brief tactical crouch bursts while fighting.</summary>
    public static bool CombatCrouching { get; set; } = true;

    /// <summary>Armed humans aim down sights (ADS) during medium-range bursts and drop ADS to sprint/jump.</summary>
    public static bool CombatAds { get; set; } = true;

    /// <summary>Applies realistic per-shot vertical/horizontal recoil kick and human spray-control pull-down.</summary>
    public static bool SimulatedRecoil { get; set; } = true;

    /// <summary>Multiplier on simulated weapon recoil kick (1.0 = weapon's native pattern).</summary>
    public static float RecoilScale { get; set; } = 1.0f;

    /// <summary>Multiplier on organic hand sway, stride bob, and wrist flick arc (1.0 = natural human).</summary>
    public static float AimSwayScale { get; set; } = 1.0f;

    /// <summary>Restores the fork's human-like defaults.</summary>
    public static void Reset()
    {
        TurnResponsiveness = null;
        MaxTurnDegreesPerSecond = null;
        SprintInCombat = true;
        MinStrafeRunSeconds = null;
        MaxStrafeRunSeconds = null;
        HumanlikeCombat = true;
        CombatJumping = true;
        CombatCrouching = true;
        CombatAds = true;
        SimulatedRecoil = true;
        RecoilScale = 1.0f;
        AimSwayScale = 1.0f;
    }

    /// <summary>Disables every human-like combat behaviour so callers can record legacy baseline comparisons.</summary>
    public static void SetLegacyFlatMode()
    {
        TurnResponsiveness = null;
        MaxTurnDegreesPerSecond = null;
        SprintInCombat = false;
        MinStrafeRunSeconds = null;
        MaxStrafeRunSeconds = null;
        HumanlikeCombat = false;
        CombatJumping = false;
        CombatCrouching = false;
        CombatAds = false;
        SimulatedRecoil = false;
        RecoilScale = 0f;
        AimSwayScale = 0f;
    }
}
