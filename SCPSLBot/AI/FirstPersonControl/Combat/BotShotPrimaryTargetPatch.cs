using HarmonyLib;
using InventorySystem.Items.Firearms;
using InventorySystem.Items.Firearms.Modules.Misc;
using PlayerRoles.FirstPersonControl;

namespace SCPSLBot.AI.FirstPersonControl.Combat
{
    /// <summary>
    /// A bot's shot names its primary target the way a client does: by what its camera ray meets first. A client
    /// has its own hitboxes switched off locally, but a bot's shot is built on the server, where its camera starts
    /// inside its own head hitbox, so the ray met the bot itself. Native hitreg only lets a non-enemy hitbox take a
    /// hit when it is the primary target, so a bot's shots never hurt a non-enemy even where friendly fire allows it
    /// (friendly-fire servers, plugins that let teammates hurt each other). The bot's own hitboxes are off while the
    /// primary target is picked, as they are for the client.
    /// </summary>
    [HarmonyPatch(typeof(ShotBacktrackData), "TryGetPrimaryTarget")]
    internal static class BotShotPrimaryTargetPatch
    {
        [HarmonyPrefix]
        private static void Prefix(Firearm firearm, out FpcStandardRoleBase __state)
        {
            __state = null;
            var owner = firearm != null ? firearm.Owner : null;
            if (owner == null || !owner.IsDummy || !BotManager.Instance.BotPlayers.ContainsKey(owner)
                || owner.roleManager.CurrentRole is not FpcStandardRoleBase role)
            {
                return;
            }

            SetHitboxes(role, false);
            __state = role;
        }

        [HarmonyFinalizer]
        private static void Finalizer(FpcStandardRoleBase __state)
        {
            if (__state != null)
            {
                SetHitboxes(__state, true);
            }
        }

        private static void SetHitboxes(FpcStandardRoleBase role, bool state)
        {
            var model = role.FpcModule?.CharacterModelInstance;
            if (model == null)
            {
                return;
            }

            foreach (var hitbox in model.Hitboxes)
            {
                hitbox.SetColliders(state);
            }
        }
    }
}
