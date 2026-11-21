using CommandSystem;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using System;
using System.Collections.Generic;
using LabLogger = LabApi.Features.Console.Logger;

namespace SCPSLBot.AI.Commands
{
    [CommandHandler(typeof(RemoteAdminCommandHandler))]
    internal class BotAddCommand : ICommand
    {
        public string Command => "bot_add";

        public string[] Aliases => new string[] { };

        public string Description => "Spawn independent SCPSLBot dummies whose RA role is not reconciled: bot_add [count] [role].";

        public bool Execute(ArraySegment<string> arguments, ICommandSender sender, out string response)
        {
            if (!sender.CheckPermission(PlayerPermissions.PlayersManagement, out response))
            {
                return false;
            }

            if (!BotCommandParsing.TryParseAdd(arguments, out var count, out var roleToken, out response))
            {
                return false;
            }

            if (count == 0)
            {
                return TryAddSingle(out response);
            }

            var role = RoleTypeId.ChaosRifleman;
            if (roleToken != null && !TryParseBotRole(roleToken, out role))
            {
                response = $"Role '{roleToken}' is not a bot-compatible first-person role. {BotCommandParsing.AddUsage}";
                return false;
            }

            return TryAddBulk(count, role, out response);
        }

        private static bool TryAddSingle(out string response)
        {
            int maxBotCount = LabApiPlugin.Instance.Config.MaxBotCount;
            if (BotManager.Instance.BotPlayers.Count >= maxBotCount)
            {
                response = $"Independent bot cap reached ({maxBotCount}).";
                return false;
            }
            var hub = BotManager.Instance.AddUnassignedBotPlayer("SCPSL Manual Bot");
            if (hub == null) { response = "Bot creation failed."; return false; }
            hub.roleManager.ServerSetRole(RoleTypeId.ChaosRifleman, RoleChangeReason.RemoteAdmin, RoleIntro.Flags(RoleSpawnFlags.All, IntroIntent.Hidden));
            response = $"Spawned independent bot player_id={hub.PlayerId}.";
            return true;
        }

        /// <summary>
        /// Explicit bulk spawn for load tests: bypasses the single-add cap (the parser bounds
        /// <paramref name="count"/>) and requests <paramref name="role"/> through <see cref="BotOrders.SpawnBot"/>.
        /// </summary>
        private static bool TryAddBulk(int count, RoleTypeId role, out string response)
        {
            int before = BotManager.Instance.BotPlayers.Count;
            var spawned = new List<int>(count);
            string failure = null;
            for (int index = 0; index < count; index++)
            {
                try
                {
                    ReferenceHub hub = BotOrders.SpawnBot($"SCPSL Manual Bot {before + index + 1}", role);
                    if (hub == null)
                    {
                        failure = "spawn returned no dummy (network server not ready?)";
                        break;
                    }

                    spawned.Add(hub.PlayerId);
                }
                catch (Exception exception)
                {
                    failure = $"{exception.GetType().Name}: {exception.Message}";
                    break;
                }
            }

            LabLogger.Info($"[BotOrders] BULK_ADD requested={count} spawned={spawned.Count} role={role} bots_before={before} total_bots={BotManager.Instance.BotPlayers.Count} failure={failure ?? "none"}");
            response = $"Spawned {spawned.Count}/{count} independent bots requesting role {role}: player_ids={string.Join(",", spawned)}."
                       + (failure == null ? string.Empty : $" Stopped: {failure}");
            return spawned.Count > 0;
        }

        private static bool TryParseBotRole(string token, out RoleTypeId role)
        {
            return Enum.TryParse(token, true, out role)
                   && Enum.IsDefined(typeof(RoleTypeId), role)
                   && role.TryGetRoleTemplate<FpcStandardRoleBase>(out _);
        }
    }
}
