using CommandSystem;
using CommandSystem.Commands.RemoteAdmin.Cleanup;
using CommandSystem.Commands.RemoteAdmin.Doors;
using InventorySystem.Items.Pickups;
using LabApi.Events.Handlers;
using MEC;
using PlayerRoles.PlayableScps.Scp3114;
using PlayerRoles.Ragdolls;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;
using Ragdoll = LabApi.Features.Wrappers.Ragdoll;

namespace SCPSLBot.Cleanup
{
    internal sealed class OverflowCleanupManager
    {
        public static OverflowCleanupManager Instance { get; } = new OverflowCleanupManager();

        private readonly ICommandSender commandSender = new ServerConsoleSender();
        private BotPluginConfig config;
        private int generation;
        private int? baselineItemCount;
        private bool initialized;

        public void Init(BotPluginConfig pluginConfig)
        {
            if (initialized)
            {
                return;
            }

            config = pluginConfig ?? throw new ArgumentNullException(nameof(pluginConfig));
            initialized = true;
            generation++;
            baselineItemCount = null;
            ServerEvents.RoundStarted += OnRoundStarted;
            ServerEvents.RoundRestarted += OnRoundRestarted;
            ScheduleNext();
        }

        public void Terminate()
        {
            if (!initialized)
            {
                return;
            }

            initialized = false;
            generation++;
            ServerEvents.RoundRestarted -= OnRoundRestarted;
            ServerEvents.RoundStarted -= OnRoundStarted;
            baselineItemCount = null;
            config = null;
        }

        private void OnRoundStarted()
        {
            baselineItemCount = null;
        }

        private void OnRoundRestarted()
        {
            baselineItemCount = null;
        }

        private void ScheduleNext()
        {
            int scheduleGeneration = generation;
            float interval = Mathf.Max(1f, config?.CleanupCheckIntervalSeconds ?? 10f);
            Timing.CallDelayed(interval, () => Tick(scheduleGeneration));
        }

        private void Tick(int scheduleGeneration)
        {
            if (!initialized || scheduleGeneration != generation || config == null)
            {
                return;
            }

            try
            {
                if (config.EnableOverflowCleanup && !config.BotsOnly)
                {
                    CleanupIfNeeded();
                }
            }
            catch (Exception ex)
            {
                Logger.Warn($"[SCPSLBot] Overflow cleanup failed: {ex}");
            }
            finally
            {
                if (initialized && scheduleGeneration == generation && config != null)
                {
                    ScheduleNext();
                }
            }
        }

        private void CleanupIfNeeded()
        {
            int threshold = Mathf.Max(1, config.CleanupItemThreshold);
            int itemCount = UnityEngine.Object.FindObjectsByType<ItemPickupBase>(FindObjectsSortMode.None).Length;
            if (!baselineItemCount.HasValue || itemCount < baselineItemCount.Value)
            {
                baselineItemCount = itemCount;
                Logger.Info($"[SCPSLBot] Overflow cleanup baseline captured at {itemCount} items.");
                return;
            }

            int excessItemCount = itemCount - baselineItemCount.Value;
            if (excessItemCount <= threshold)
            {
                return;
            }

            RunNativeCleanup(itemCount, baselineItemCount.Value, excessItemCount, threshold);
            baselineItemCount = null;
        }

        private void RunNativeCleanup(int itemCount, int baselineCount, int excessItemCount, int threshold)
        {
            ExecuteNativeCommand(new ItemsCommand(), "items");
            CleanupCorpses();
            ExecuteNativeCommand(new BloodCommand(), "blood");
            ExecuteNativeCommand(new BulletHolesCommand(), "bullet holes");
            ExecuteNativeCommand(new RepairDoorCommand(), "repair doors", "**");
            Logger.Info($"[SCPSLBot] Native overflow cleanup ran at {itemCount} items ({excessItemCount} above baseline {baselineCount}, threshold {threshold}).");
        }

        private void CleanupCorpses()
        {
            // The native command deletes every body. During equip the game still reads
            // a bone on the body every frame, and removing it later ends the disguise.
            var protectedBodies = new HashSet<BasicRagdoll>();
            foreach (var hub in ReferenceHub.AllHubs)
            {
                if (hub == null || hub.roleManager == null ||
                    hub.roleManager.CurrentRole is not Scp3114Role role || role == null)
                    continue;

                bool equipping = role.SubroutineModule.TryGetSubroutine<Scp3114Disguise>(out var ability)
                    && ability.IsInProgress;
                if (!equipping && role.SkeletonIdle)
                    continue;

                var body = role.CurIdentity.Ragdoll;
                if (body == null)
                {
                    // The identity RPC may still be pending. Leave this sweep for the next overflow.
                    Logger.Info("[SCPSLBot] Skipped corpse cleanup while a disguise target was unavailable.");
                    return;
                }
                protectedBodies.Add(body);
            }

            if (protectedBodies.Count == 0)
            {
                ExecuteNativeCommand(new CorpsesCommand(), "corpses");
                return;
            }

            int removed = 0;
            foreach (var body in Ragdoll.List.ToArray())
            {
                if (body.IsDestroyed || protectedBodies.Contains(body.Base))
                    continue;
                body.Destroy();
                removed++;
            }
            Logger.Info($"[SCPSLBot] Removed {removed} corpses and kept {protectedBodies.Count} for SCP-3114.");
        }

        private void ExecuteNativeCommand(ICommand command, string label, params string[] arguments)
        {
            bool success = command.Execute(
                new ArraySegment<string>(arguments),
                commandSender,
                out string response);
            if (!success)
            {
                Logger.Warn($"[SCPSLBot] Native cleanup command '{label}' failed: {response}");
            }
        }

        private OverflowCleanupManager()
        {
        }
    }
}
