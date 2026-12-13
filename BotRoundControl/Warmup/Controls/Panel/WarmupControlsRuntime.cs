#nullable enable

using System;
using System.Linq;
using LabApi.Events.Handlers;
using LabApi.Features.Console;
using SCPSLBot.Presentation;
using SCPSLBot.Warmup.SpecialWeapons;

namespace SCPSLBot.Warmup.Controls.Panel;

/// <summary>
/// Owns the live policy facades and personalized SSS blocks as one reload-safe lifecycle unit.
/// Gameplay decisions remain in the policy services; this class only composes and wakes them.
/// </summary>
internal sealed class WarmupControlsRuntime
{
    private WarmupSssController? controller;
    private LabApiItemGrantService? items;
    private SurfaceSupplyStation? supplies;
    private string roundId = string.Empty;
    private int roundGeneration;
    private bool initialized;

    public SpecialWeaponsRuntime? SpecialWeapons { get; private set; }

    internal bool AtSupplyStation(ReferenceHub hub) => supplies?.Contains(hub) == true;

    public void Init(BotPluginConfig pluginConfig, BotPresentationService presentation)
    {
        if (initialized)
        {
            return;
        }

        if (pluginConfig == null)
        {
            throw new ArgumentNullException(nameof(pluginConfig));
        }

        if (presentation == null)
        {
            throw new ArgumentNullException(nameof(presentation));
        }

        if (pluginConfig.BotsOnly || !pluginConfig.Panel.Enabled)
        {
            initialized = true;
            Logger.Info(pluginConfig.BotsOnly
                ? "[SCPSLBot] Warmup SSS controls are off because bots_only is enabled."
                : "[SCPSLBot] Warmup SSS controls are disabled by config.");
            return;
        }

        AdvanceRound();
        ServerKeybinds.KeybindRegistry.Language = pluginConfig.Language ?? string.Empty;
        var guard = new PerUserRequestGuard();
        var actions = new LabApiWarmupPanelActions(
            pluginConfig.Controls,
            pluginConfig.Panel,
            presentation,
            guard,
            currentRoundId: () => roundId);
        var roles = new LabApiRoleControlService(pluginConfig.Controls.Roles, actions, guard);
        var weapons = new SpecialWeaponsRuntime(pluginConfig.SpecialWeapons, pluginConfig.HintDisplay, pluginConfig.Language);
        SpecialWeapons = weapons;

        // A weapon players may not request leaves the panel entirely rather than failing at every Grant.
        bool allowPlayerRequests = pluginConfig.SpecialWeapons.AllowPlayerRequests;
        if (!LabApiItemGrantService.TryCreate(
                pluginConfig.Controls.Items.Where(item => SpecialWeaponCatalogDefaults.IsRequestable(
                    item?.ItemId,
                    allowPlayerRequests,
                    weapons.IsAvailable)),
                actions,
                out items,
                out var errors,
                sharedRequestGuard: guard,
                grantSpecialWeapon: weapons.TryGrant))
        {
            foreach (string error in errors)
            {
                Logger.Error($"[SCPSLBot] Warmup item catalog disabled: {error}");
            }

            items = null;
        }

        items?.BeginRound(roundId);
        controller = new WarmupSssController(
            pluginConfig.Controls,
            pluginConfig.Panel,
            roles,
            items,
            actions);

        try
        {
            if (pluginConfig.EnableSurfaceTour && items != null)
            {
                supplies = new SurfaceSupplyStation(items, controller.RequestItem);
                PlayerEvents.Spawning += supplies.OnSpawning;
                PlayerEvents.Hurting += supplies.OnHurting;
            }
            // The menu exists only while Standard warmup runs, so ServerKeybinds leaves native SSS
            // untouched otherwise.
            if (WarmupManager.Instance.IsStandardWarmup)
            {
                weapons.Enable();
                controller.Enable();
            }
            else
            {
                Logger.Info("[SCPSLBot] Warmup SSS controls wait for Standard warmup.");
            }

            WarmupManager.Instance.ModeChanged += OnModeChanged;
            ServerEvents.RoundRestarted += OnRoundRestarted;
            initialized = true;
        }
        catch
        {
            RemoveStation();
            controller.Disable();
            controller = null;
            weapons.Disable();
            SpecialWeapons = null;
            items = null;
            throw;
        }
    }

    public void Terminate()
    {
        if (!initialized)
        {
            return;
        }

        initialized = false;
        ServerEvents.RoundRestarted -= OnRoundRestarted;
        WarmupManager.Instance.ModeChanged -= OnModeChanged;
        RemoveStation();
        controller?.Disable();
        controller = null;
        SpecialWeapons?.Disable();
        SpecialWeapons = null;
        items = null;
        roundId = string.Empty;
    }

    private void RemoveStation()
    {
        if (supplies == null) return;
        PlayerEvents.Spawning -= supplies.OnSpawning;
        PlayerEvents.Hurting -= supplies.OnHurting;
        supplies.Clear();
        supplies = null;
    }

    private void OnModeChanged(WarmupMode mode)
    {
        try
        {
            if (mode == WarmupMode.Standard)
            {
                SpecialWeapons?.Enable();
                controller?.Enable();
                controller?.NotifyArenaPresetChanged("warmup-mode-changed");
            }
            else
            {
                supplies?.Clear();
                controller?.Disable();
                SpecialWeapons?.Disable();
            }
        }
        catch (Exception exception)
        {
            Logger.Warn($"[SCPSLBot] Warmup SSS mode refresh failed: {exception.GetBaseException().Message}");
        }
    }

    private void OnRoundRestarted()
    {
        supplies?.Clear();
        AdvanceRound();
        items?.BeginRound(roundId);
        try
        {
            controller?.NotifyArenaPresetChanged("round-restarted");
        }
        catch (Exception exception)
        {
            Logger.Warn($"[SCPSLBot] Warmup SSS round refresh failed: {exception.GetBaseException().Message}");
        }
    }

    private void AdvanceRound()
    {
        roundGeneration++;
        string nativeRound;
        try
        {
            nativeRound = RoundRestarting.RoundRestart.UptimeRounds.ToString();
        }
        catch
        {
            nativeRound = "unknown";
        }

        roundId = $"{nativeRound}:{roundGeneration}";
    }
}
