using HarmonyLib;
using LabApi.Events.Handlers;
using Mirror;
using NetworkManagerUtils.Dummies;
using PlayerRoles;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace SCPSLBot.AI
{
    [HarmonyPatch(typeof(FpcServerPositionDistributor), nameof(FpcServerPositionDistributor.WriteAll))]
    internal static class DummyPositionMessagePatch
    {
        private static readonly FieldInfo VisibilityListeners = AccessTools.Field(typeof(PlayerEvents), "ValidatedVisibility");
        // LabAPI 1.2 (15.0): the field holds a LabEvent that is never null; its handlers sit in priority lists.
        private static readonly MethodInfo SortedHandlers = VisibilityListeners == null
            ? null : AccessTools.PropertyGetter(VisibilityListeners.FieldType, "SortedHandlers");
        private static readonly FieldInfo RoleSyncListeners = AccessTools.Field(typeof(FpcServerPositionDistributor), "_roleSyncEvent");

        // Every bot's message is written in the same frame; read the handler lists once for all of them.
        private static int _listenersFrame = -1;
        private static bool _hasVisibilityListeners;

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
                || HasVisibilityListeners() || RoleSyncListeners.GetValue(null) != null)
                return true;

            writer.WriteUShort(0);
            return false;
        }

        private static bool HasVisibilityListeners()
        {
            if (_listenersFrame != Time.frameCount)
            {
                _listenersFrame = Time.frameCount;
                _hasVisibilityListeners = ReadVisibilityListeners();
            }

            return _hasVisibilityListeners;
        }

        private static bool ReadVisibilityListeners()
        {
            var listeners = VisibilityListeners.GetValue(null);
            if (listeners == null)
                return false;
            if (SortedHandlers?.Invoke(listeners, null) is not IDictionary priorities)
                return true;

            foreach (ICollection handlers in priorities.Values)
            {
                if (handlers.Count > 0)
                    return true;
            }

            return false;
        }
    }
}
