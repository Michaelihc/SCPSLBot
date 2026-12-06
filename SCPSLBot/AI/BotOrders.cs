using MapGeneration;
using PlayerRoles;
using System;
using UnityEngine;

namespace SCPSLBot.AI
{
    public enum BotOrderKind
    {
        None,
        MoveTo,
        MoveToRoom,
        Completed,
        Stopped,
        FailedOffMesh,
        FailedNoPath,
    }

    public sealed class BotOrderStatus
    {
        public ReferenceHub Bot { get; internal set; }
        public BotOrderKind CurrentOrder { get; internal set; }
        public string Description { get; internal set; }
        public Vector3 Goal { get; internal set; }
        public bool IsActive { get; internal set; }
        public bool HasPath { get; internal set; }
        public float DistanceRemaining { get; internal set; }
        public DateTime LastProgressUtc { get; internal set; }
        public float SecondsSinceProgress { get; internal set; }
        public float ElapsedSeconds { get; internal set; }
        public int StallCount { get; internal set; }
        public int DoorsTraversed { get; internal set; }
        public float MaxTickDistance { get; internal set; }
        public bool TeleportDetected { get; internal set; }
        public int GroundProbeMisses { get; internal set; }
        public float MaxGroundDistance { get; internal set; }
        public string FailureReason { get; internal set; }
        public string Room { get; internal set; }
        public string LastBlocker { get; internal set; }
    }

    /// <summary>
    /// Public per-bot movement facade. Orders only supply native FPC input; they never set position.
    /// </summary>
    public static class BotOrders
    {
        public static ReferenceHub SpawnBot(string nickname, RoleTypeId role)
            => BotManager.Instance.AddBotPlayer(nickname, role);

        /// <summary>Walks to a world position; runtime navigation accepts floor or native standing-root coordinates.</summary>
        public static bool MoveTo(ReferenceHub hub, Vector3 worldPosition)
            => BotManager.Instance.IssueMoveOrder(hub, worldPosition, BotOrderKind.MoveTo, $"world:{Format(worldPosition)}");

        /// <summary>Moves to a world position with optional sprinting and evasive jumps (e.g. fleeing under fire).</summary>
        public static bool MoveTo(ReferenceHub hub, Vector3 worldPosition, bool sprint, bool evasiveJumps = false)
            => BotManager.Instance.IssueMoveOrder(hub, worldPosition, BotOrderKind.MoveTo, $"world:{Format(worldPosition)}", sprint, evasiveJumps);

        /// <summary>Triggers a single native jump on a grounded bot.</summary>
        public static bool ForceJump(ReferenceHub hub)
            => BotManager.Instance.ForceJump(hub);

        /// <summary>
        /// Walks to the nearest reachable point of a room. Before the bot has spawned this returns
        /// true and resolves on spawn, so a later failure appears only in <see cref="TryGetStatus"/>.
        /// </summary>
        public static bool MoveToRoom(ReferenceHub hub, RoomName roomName)
            => BotManager.Instance.IssueMoveToRoomOrder(hub, roomName);

        public static bool Stop(ReferenceHub hub)
            => BotManager.Instance.StopOrder(hub, "requested");

        public static bool TryGetStatus(ReferenceHub hub, out BotOrderStatus status)
            => BotManager.Instance.TryGetOrderStatus(hub, out status);

        public static bool DespawnBot(ReferenceHub hub)
            => BotManager.Instance.DespawnBot(hub);

        /// <summary>
        /// Fights from a post with the bot's own combat AI: it picks targets, aims, strafes, reloads
        /// and chases as usual, but combat movement stays within <paramref name="leash"/> metres of
        /// <paramref name="post"/>, and with no target it walks back to the post and looks toward
        /// <paramref name="facing"/>. Ends any order (an engaged bot is not passive) and lasts until
        /// <see cref="Disengage"/>, a new order, a role change or despawn.
        /// </summary>
        public static bool Engage(ReferenceHub hub, Vector3 post, float leash = 6f, Vector3? facing = null)
            => BotManager.Instance.Engage(hub, post, leash, facing);

        /// <summary>Drops the post; the bot returns to its normal AI.</summary>
        public static bool Disengage(ReferenceHub hub)
            => BotManager.Instance.Disengage(hub);

        /// <summary>
        /// Makes the bot fight <paramref name="target"/> whenever it is hostile, in range and in
        /// sight, ahead of nearer enemies; otherwise it fights as usual. Null clears it. Cleared
        /// automatically when the target dies.
        /// </summary>
        public static bool SetPreferredTarget(ReferenceHub hub, ReferenceHub target)
            => BotManager.Instance.SetPreferredTarget(hub, target);

        /// <summary>
        /// The player the bot's own combat AI is fighting right now (or last chased), if any: lets a
        /// directing plugin react to the fight it shaped. Read-only; it never changes the bot.
        /// </summary>
        public static bool TryGetCombatTarget(ReferenceHub hub, out ReferenceHub target)
            => BotManager.Instance.TryGetCombatTarget(hub, out target);

        /// <summary>
        /// How many AI updates the bot has run so far (one per pass of the bot runner). Sample it twice
        /// to measure the bot's think rate. Read-only.
        /// </summary>
        public static bool TryGetThinkCount(ReferenceHub hub, out long count)
            => BotManager.Instance.TryGetThinkCount(hub, out count);

        /// <summary>
        /// Takes out a carried item for up to <paramref name="seconds"/> without stopping combat: the
        /// bot keeps moving and tracking its target but holds fire and does not switch back to its
        /// firearm until <see cref="EndItemUse"/> or the time runs out. Using the item (a native
        /// action, a plugin ability) is the caller's job. False if the item is not carried or the
        /// hands are busy (a keycard at a door).
        /// </summary>
        public static bool UseItem(ReferenceHub hub, ushort itemSerial, float seconds)
            => BotManager.Instance.UseItem(hub, itemSerial, seconds);

        /// <summary>Gives the hands back to combat (it re-equips its firearm) and ends any <see cref="AimAt(ReferenceHub, Vector3, float)"/>.</summary>
        public static bool EndItemUse(ReferenceHub hub)
            => BotManager.Instance.EndItemUse(hub);

        /// <summary>Turns the bot's view toward a point for <paramref name="seconds"/> at its normal turn rate; movement is unchanged.</summary>
        public static bool AimAt(ReferenceHub hub, Vector3 point, float seconds)
            => BotManager.Instance.AimAt(hub, point, null, seconds);

        /// <summary>Turns the bot's view toward a player's body (followed as it moves) for <paramref name="seconds"/>.</summary>
        public static bool AimAt(ReferenceHub hub, ReferenceHub target, float seconds)
            => BotManager.Instance.AimAt(hub, default, target, seconds);

        private static string Format(Vector3 value)
            => $"({value.x:F2},{value.y:F2},{value.z:F2})";
    }

    internal sealed class BotOrderState
    {
        public BotOrderKind Kind;
        public string Description;
        public Vector3 Goal;
        public bool Active;
        /// <summary>Set while a room order waits for its bot to spawn; the goal is resolved then.</summary>
        public RoomName? PendingRoom;
        public bool HasPath;
        public float DistanceRemaining;
        public float IssuedAt;
        public float LastProgressAt;
        public DateTime LastProgressUtc;
        public Vector3 LastPosition;
        public Vector3 LastWaypoint;
        public float LastWaypointDistance;
        public float NextBreadcrumbAt;
        public int StallCount;
        public int DoorsTraversed;
        public float MaxTickDistance;
        public bool TeleportDetected;
        public int GroundProbeMisses;
        public float MaxGroundDistance;
        public string FailureReason;
        public RoomIdentifier LastRoom;
        public bool SampledPosition;
        public string LastBlocker;
        public int LastProgressStamp = int.MinValue;
        public Vector3 LastProgressPosition;
        public float BestRemaining = float.PositiveInfinity;
        public bool Sprint;
        public bool EvasiveJumps;
    }
}
