namespace SCPSLBot.Api;

/// <summary>
/// Optional server-wide overrides of how bots move and aim in a fight, on top of <c>bot_difficulty</c>.
/// Every value is unset by default, which keeps the built-in behaviour; <see cref="Reset"/> unsets them all.
/// </summary>
public static class BotCombatTuning
{
    /// <summary>
    /// How fast a bot's view closes on where it wants to look, per second (exponential). The default is 4.7:
    /// about 63% of an aim error is closed in 0.21 s. Higher values snap faster.
    /// </summary>
    public static float? TurnResponsiveness { get; set; }

    /// <summary>The fastest a bot's view turns, in degrees per second. The default is 640.</summary>
    public static float? MaxTurnDegreesPerSecond { get; set; }

    /// <summary>
    /// Armed humans sprint while they fight (strafing, closing in, backing off) instead of walking, as long as
    /// their stamina lasts. Off by default.
    /// </summary>
    public static bool SprintInCombat { get; set; }

    /// <summary>
    /// The shortest and longest strafe run in seconds before a bot picks a side again. Unset, the difficulty's
    /// own timing applies. Both must be set for the override to apply.
    /// </summary>
    public static float? MinStrafeRunSeconds { get; set; }

    /// <inheritdoc cref="MinStrafeRunSeconds"/>
    public static float? MaxStrafeRunSeconds { get; set; }

    /// <summary>Unsets every override.</summary>
    public static void Reset()
    {
        TurnResponsiveness = null;
        MaxTurnDegreesPerSecond = null;
        SprintInCombat = false;
        MinStrafeRunSeconds = null;
        MaxStrafeRunSeconds = null;
    }
}
