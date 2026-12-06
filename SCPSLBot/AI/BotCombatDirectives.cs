using System.Collections.Generic;
using PlayerRoles;
using SCPSLBot.AI.FirstPersonControl;
using SCPSLBot.Infrastructure;
using UnityEngine;

namespace SCPSLBot.AI
{
    /// <summary>
    /// Per-bot directions that shape a bot's own combat AI instead of replacing it: a post to fight
    /// from, a preferred target, and a short claim on its hands for a plugin-driven item use. Unlike
    /// orders they never make the bot passive; the bot still picks targets, aims, strafes, reloads
    /// and chases by itself. Cleared when the bot changes role or leaves.
    /// </summary>
    internal static class BotCombatDirectives
    {
        /// <summary>Within this distance of its post an engaged bot without a target stops walking.</summary>
        internal const float PostArrivalDistance = 0.8f;

        private static readonly Dictionary<ReferenceHub, State> States = new(ManagedReferenceComparer<ReferenceHub>.Instance);

        internal sealed class State
        {
            public bool Engaged;
            public Vector3 Post;
            public float Leash;
            public Vector3? Facing;
            public ReferenceHub PreferredTarget;
            public Vector3? Aim;
            public ReferenceHub AimTarget;
            public float AimUntil;
            /// <summary>The hands lease owner for a plugin item use (one per bot, so a new use replaces it).</summary>
            public readonly object ItemUse = new();
        }

        internal static bool TryGet(ReferenceHub hub, out State state)
        {
            state = null;
            return hub != null && States.TryGetValue(hub, out state);
        }

        internal static State GetOrCreate(ReferenceHub hub)
        {
            if (!States.TryGetValue(hub, out var state))
            {
                state = new State();
                States[hub] = state;
            }

            return state;
        }

        internal static void Forget(ReferenceHub hub)
        {
            if (hub != null)
            {
                States.Remove(hub);
            }
        }

        internal static void Clear() => States.Clear();

        internal static bool TryGetEngagement(ReferenceHub hub, out State state)
            => TryGet(hub, out state) && state.Engaged;

        internal static ReferenceHub GetPreferredTarget(ReferenceHub hub)
        {
            if (!TryGet(hub, out var state) || state.PreferredTarget == null)
            {
                return null;
            }

            // A target that died, left or changed sides is dropped rather than chased forever.
            if (state.PreferredTarget.gameObject == null || !state.PreferredTarget.IsAlive())
            {
                state.PreferredTarget = null;
            }

            return state.PreferredTarget;
        }

        /// <summary>The point a plugin asked the bot to look at for the moment, if any.</summary>
        internal static bool TryGetAim(ReferenceHub hub, out Vector3 point)
        {
            point = default;
            if (!TryGet(hub, out var state) || Time.time >= state.AimUntil)
            {
                return false;
            }

            if (state.AimTarget != null)
            {
                if (state.AimTarget.gameObject == null || !state.AimTarget.IsAlive())
                {
                    state.AimUntil = 0f;
                    return false;
                }

                var camera = state.AimTarget.PlayerCameraReference;
                var body = state.AimTarget.transform.position;
                point = camera != null ? Vector3.Lerp(body, camera.position, 0.55f) : body + Vector3.up * 0.9f;
                return true;
            }

            if (state.Aim is { } aim)
            {
                point = aim;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Where combat movement should keep the bot: <paramref name="move"/> is pulled back toward
        /// the post when the bot is past its leash. Returns false when the bot is not engaged.
        /// </summary>
        /// <summary>
        /// How hard an engaged bot's strafing bends back toward its post: 0 well inside the leash, rising to 1 at
        /// 1.2 leashes. A smooth pull, not an inside/outside switch: a switch flipped every frame at the edge and
        /// made the bot jitter in place.
        /// </summary>
        internal static bool TryLeashPull(FpcBotPlayer bot, out Vector3 towardPost, out float pull)
        {
            towardPost = default;
            pull = 0f;
            if (!TryGetEngagement(bot.BotHub.PlayerHub, out var state))
            {
                return false;
            }

            var offset = Vector3.ProjectOnPlane(state.Post - bot.PlayerPosition, Vector3.up);
            var distance = offset.magnitude;
            towardPost = distance > 0.01f ? offset / distance : Vector3.zero;
            var leash = Mathf.Max(0.5f, state.Leash);
            pull = Mathf.Clamp01((distance - 0.6f * leash) / (0.6f * leash));
            return true;
        }
    }
}
