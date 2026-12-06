using HarmonyLib;
using PlayerRoles.FirstPersonControl;
using UnityEngine;

namespace SCPSLBot.AI.FirstPersonControl.Rotation
{
    [HarmonyPatch(typeof(FpcMouseLook))]
    internal static class FpcMouseLookPatches
    {
        [HarmonyPatch(nameof(FpcMouseLook.UpdateRotation))]
        [HarmonyPrefix()]
        public static bool UpdateBotRotation(FpcMouseLook __instance)
        {
            if (BotManager.Instance.BotPlayers.Count == 0)
            {
                return true;
            }

            var hub = HubFieldRef(__instance);

            if (hub != null && BotManager.Instance.BotPlayers.TryGetValue(hub, out var botHub)
                && botHub.CurrentBotPlayer is FpcBotPlayer fpcPlayer)
            {
                if (fpcPlayer.Look.UseDirectDelta)
                {
                    __instance.CurrentHorizontal += fpcPlayer.Look.DesiredYawDelta;
                    __instance.CurrentVertical += fpcPlayer.Look.DesiredPitchDelta;

                    fpcPlayer.Look.UseDirectDelta = false;
                    fpcPlayer.Look.DesiredYawDelta = 0f;
                    fpcPlayer.Look.DesiredPitchDelta = 0f;
                }
                else
                {
                    var hRotation = fpcPlayer.Look.DesiredHorizontalRotation;
                    var vRotation = fpcPlayer.Look.DesiredVerticalRotation;

                    __instance.CurrentHorizontal += hRotation.eulerAngles.y;
                    __instance.CurrentVertical += -Mathf.DeltaAngle(0f, vRotation.eulerAngles.x);
                }

                Quaternion rotation = Quaternion.Euler(Vector3.up * __instance.CurrentHorizontal);
                Quaternion cameraRotation = Quaternion.Euler(Vector3.left * __instance.CurrentVertical);

                hub.transform.rotation = rotation;
                hub.PlayerCameraReference.localRotation = cameraRotation;

                fpcPlayer.Look.DesiredHorizontalRotation = Quaternion.identity;
                fpcPlayer.Look.DesiredVerticalRotation = Quaternion.identity;
                fpcPlayer.Look.TargetHorizontalRotation = Quaternion.identity;

                return false;
            }

            return true;
        }

        private static readonly AccessTools.FieldRef<FpcMouseLook, ReferenceHub> HubFieldRef =
            AccessTools.FieldRefAccess<FpcMouseLook, ReferenceHub>("_hub");
    }
}
