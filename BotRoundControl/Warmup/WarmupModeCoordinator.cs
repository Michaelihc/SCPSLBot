using GameCore;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.Handlers;
using MEC;
using System;
using LabRound = LabApi.Features.Wrappers.Round;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup
{
    internal sealed class WarmupModeCoordinator
    {
        internal const string BotsOnlyRefusal =
            "bots_only is enabled, so warmup stays off. Set bots_only: false in the SCPSLBot config and restart to use warmup modes.";

        private BotPluginConfig config;
        private BotPopulationController botPopulation;
        private WarmupRoundRespawnService respawns;
        private WarmupHazardService hazards;
        private Action persistConfig;
        private bool initialized;
        private bool waitingForPlayersReached;
        private int generation;

        // bots_only overrides the persisted mode without rewriting it, so turning the switch off
        // restores the operator's previous warmup selection.
        public WarmupMode Mode => config == null || config.BotsOnly ? WarmupMode.None : config.WarmupMode;
        public bool IsStandardWarmup => Mode == WarmupMode.Standard;
        public int Generation => generation;

        public void Init(
            BotPluginConfig pluginConfig,
            BotPopulationController populationController,
            WarmupRoundRespawnService respawnService,
            WarmupHazardService hazardService,
            Action persist)
        {
            if (initialized)
            {
                return;
            }

            config = pluginConfig ?? throw new ArgumentNullException(nameof(pluginConfig));
            botPopulation = populationController ?? throw new ArgumentNullException(nameof(populationController));
            respawns = respawnService ?? throw new ArgumentNullException(nameof(respawnService));
            hazards = hazardService ?? throw new ArgumentNullException(nameof(hazardService));
            persistConfig = persist ?? throw new ArgumentNullException(nameof(persist));
            NormalizeConfiguredMode();
            generation++;
            waitingForPlayersReached = IsServerLobbyReady();
            initialized = true;

            ServerEvents.RoundStarted += OnRoundStarted;
            ServerEvents.RoundRestarted += OnRoundRestarted;
            ServerEvents.WaitingForPlayers += OnWaitingForPlayers;
            ServerEvents.RoundEndingConditionsCheck += OnRoundEndingConditionsCheck;

            if (IsStandardWarmup)
            {
                ActivateStandardWarmup("startup");
            }
            else
            {
                hazards.OnWarmupDisabled();
            }
        }

        public void Terminate()
        {
            if (!initialized)
            {
                return;
            }

            initialized = false;
            waitingForPlayersReached = false;
            generation++;
            ServerEvents.RoundEndingConditionsCheck -= OnRoundEndingConditionsCheck;
            ServerEvents.WaitingForPlayers -= OnWaitingForPlayers;
            ServerEvents.RoundRestarted -= OnRoundRestarted;
            ServerEvents.RoundStarted -= OnRoundStarted;
            respawns?.OnGenerationChanged();
            hazards?.OnWarmupDisabled();
            persistConfig = null;
            hazards = null;
            respawns = null;
            botPopulation = null;
            config = null;
        }

        public bool TrySetMode(string modeName, out string response)
        {
            if (!Enum.TryParse(modeName, true, out WarmupMode mode)
                || !Enum.IsDefined(typeof(WarmupMode), mode))
            {
                response = "Unknown warmup mode. Use: none, standard.";
                return false;
            }

            if (config?.BotsOnly == true)
            {
                response = BotsOnlyRefusal;
                return false;
            }

            SetMode(mode);
            response = $"Warmup mode set to {mode}.";
            return true;
        }

        public void SetMode(WarmupMode mode)
        {
            if (config == null || config.BotsOnly || !Enum.IsDefined(typeof(WarmupMode), mode))
            {
                return;
            }

            config.WarmupMode = mode;
            generation++;
            respawns.OnGenerationChanged();
            persistConfig();

            if (mode == WarmupMode.Standard)
            {
                ActivateStandardWarmup("mode switch");
            }
            else
            {
                hazards.OnWarmupDisabled();
                Logger.Info("[SCPSLBot] Warmup disabled.");
            }

            botPopulation.Wake();
        }

        private void NormalizeConfiguredMode()
        {
            if (Enum.IsDefined(typeof(WarmupMode), config.WarmupMode))
            {
                return;
            }

            // The persisted runtime selection wins. DefaultWarmupMode is only recovery for an
            // invalid enum value left by a newer or manually edited configuration.
            config.WarmupMode = Enum.IsDefined(typeof(WarmupMode), config.DefaultWarmupMode)
                ? config.DefaultWarmupMode
                : WarmupMode.None;
        }

        private void ActivateStandardWarmup(string reason)
        {
            Logger.Info($"[SCPSLBot] Standard warmup enabled ({reason}): rounds locked and deaths will respawn.");
            if (!waitingForPlayersReached)
            {
                // Defer round start until WaitingForPlayers so native CharacterClassManager.Start()
                // calls ServerLogs.StartLogging() before the first ServerLogs.AddLog().
                return;
            }

            var scheduleGeneration = generation;
            ApplyStandardWarmup();
            Timing.CallDelayed(0.5f, () => RetryStandardWarmupActivation(scheduleGeneration));
            Timing.CallDelayed(1.5f, () => RetryStandardWarmupActivation(scheduleGeneration));
            Timing.CallDelayed(3f, () => RetryStandardWarmupActivation(scheduleGeneration));
            Timing.CallDelayed(5f, () => RetryStandardWarmupActivation(scheduleGeneration));
        }

        private void RetryStandardWarmupActivation(int scheduleGeneration)
        {
            if (!initialized || scheduleGeneration != generation || !IsStandardWarmup)
            {
                return;
            }

            ApplyStandardWarmup();
        }

        private void ApplyStandardWarmup()
        {
            StartRoundIfNeeded();
            hazards.ApplyWarmupPolicies();
            respawns.ScanNow();
            botPopulation.Wake();
        }

        private void OnRoundStarted()
        {
            waitingForPlayersReached = true;
            if (IsStandardWarmup)
            {
                ApplyStandardWarmup();
            }
        }

        private void OnRoundRestarted()
        {
            generation++;
            waitingForPlayersReached = false;
            respawns.OnGenerationChanged();
            botPopulation.OnRoundRestarted();
        }

        private void OnWaitingForPlayers()
        {
            waitingForPlayersReached = true;
            botPopulation.Wake();
            if (IsStandardWarmup)
            {
                var waitingGeneration = generation;
                Timing.CallDelayed(1f, () => RetryStandardWarmupActivation(waitingGeneration));
                Timing.CallDelayed(3f, () => RetryStandardWarmupActivation(waitingGeneration));
            }
        }

        private void OnRoundEndingConditionsCheck(RoundEndingConditionsCheckEventArgs ev)
        {
            if (IsStandardWarmup)
            {
                ev.CanEnd = false;
            }
        }

        private void StartRoundIfNeeded()
        {
            if (!IsStandardWarmup
                || !waitingForPlayersReached
                || LabRound.IsRoundStarted
                || RoundStart.singleton == null)
            {
                return;
            }

            try
            {
                LabRound.Start();
            }
            catch (NullReferenceException ex)
            {
                Logger.Warn($"[SCPSLBot] Standard warmup round start was not ready yet: {ex.Message}");
            }
        }

        private static bool IsServerLobbyReady()
        {
            return LabRound.IsRoundStarted
                || (RoundStart.singleton != null && ReferenceHub.TryGetHostHub(out _));
        }
    }
}
