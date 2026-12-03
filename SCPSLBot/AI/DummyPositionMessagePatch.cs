using HarmonyLib;
using LabApi.Events.Handlers;
using Mirror;
using NetworkManagerUtils.Dummies;
using PlayerRoles;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using System.Reflection;

namespace SCPSLBot.AI
{
    [HarmonyPatch(typeof(FpcServerPositionDistributor), nameof(FpcServerPositionDistributor.WriteAll))]
    internal static class DummyPositionMessagePatch
    {
        private static readonly FieldInfo VisibilityListeners = AccessTools.Field(typeof(PlayerEvents), "ValidatedVisibility");
        private static readonly FieldInfo RoleSyncListeners = AccessTools.Field(typeof(FpcServerPositionDistributor), "_roleSyncEvent");

        [HarmonyPrefix]
        private static bool Prefix(ReferenceHub receiver, NetworkWriter writer)
        {
            // Mirror packs the message before DummyNetworkConnection discards the bytes.
            // Only skip that receiver's copy. Other receivers still see this bot normally.
            if (receiver.connectionToClient is not DummyNetworkConnection
                || receiver.roleManager.CurrentRole is not HumanRole
                || !BotManager.Instance.BotPlayers.ContainsKey(receiver))
                return true;

            // Native SCP visibility controllers can update gameplay memory. Human receivers
            // still need the native per-pair callbacks whenever another plugin observes them.
            // An unfamiliar game build also takes the native path.
            if (VisibilityListeners == null || RoleSyncListeners == null
                || VisibilityListeners.GetValue(null) != null || RoleSyncListeners.GetValue(null) != null)
                return true;

            writer.WriteUShort(0);
            return false;
        }
    }
}
