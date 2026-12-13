#nullable enable
using System;
using LabApi.Features.Wrappers;
using MapGeneration;
using PlayerRoles.FirstPersonControl;
using SCPSLBot.Warmup.Controls.Panel;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal sealed class TourRoute : TourScenery
{
    private InteractableToy? transfer;
    public bool HasTransfer => transfer is { IsDestroyed: false };
    private readonly NativeDoorTeleportService doors = new();
    public Vector3 Entrance { get; private set; }

    // Bewitch ignores walls. Spacing keeps even the closest two lanes out of range.
    public Vector3 Start => Origin + new Vector3(0, 1, -10);
    public bool Inside(Vector3 point)
    {
        Vector3 local = point - Origin;
        return Mathf.Abs(local.x) < 6 && Mathf.Abs(local.z) < 15 && local.y is > 0 and < 12;
    }

    public void Prepare(int lane)
    {

        var gateA = Resolve("SZ_GATE_A");

        // Surveyed standing positions on the approach. Keep the native door
        // position as a fallback if the road is obstructed on this server.
        Entrance = (lane % 4) switch
        {
            1 => new Vector3(-17.339f, 302.153f, -2.705f),
            2 => new Vector3(-15.305f, 301.985f, -2.705f),
            3 => new Vector3(-13.594f, 301.985f, -3.83f),
            _ => gateA
        };
        if (!Supported(Entrance)) Entrance = gateA;
    }

    public void SetStart(Vector3 start) => Origin = start - new Vector3(0, 1, -10);

    public void OpenLane(int lane)
    {
        Origin = new Vector3(90 + 40 * lane, 480, 0);
        Waypoint(new Vector3(20, 30, 40));
        Block(new(0, -0.25f, 0), new(12, 0.5f, 30), Slate);
        foreach (int side in new[] { -1, 1 })
        {
            Block(new(6 * side, 3, 0), new(0.5f, 6, 30), Slate);
            Block(new(0, 3, 15 * side), new(12, 6, 0.5f), Slate);
            Block(new(5.72f * side, 1, 0), new(0.1f, 0.12f, 30), Teal, false);
            Light(new(0, 6, 7 * side), 260, 22);
        }
        // The player approaches from -Z. The two stripes mark the ambush and the extraction.
        Block(new(0, 0.01f, -4), new(11.5f, 0.02f, 0.24f), Teal, false);
        Block(new(0, 0.01f, 1), new(11.5f, 0.02f, 0.42f), Gold, false);
        foreach (int side in new[] { -1, 1 })
            Block(new(5.72f * side, 2, 1), new(0.1f, 4, 0.42f), Gold, false);
        Block(new(0, 2, 14.65f), new(2, 2, 0.1f), Gold, false, 45);
        Block(new(0, 2, 14.56f), new(1.6f, 1.6f, 0.1f), Slate, false, 45);
        Block(new(0, 2, 14.48f), new(0.6f, 0.6f, 0.1f), Gold, false, 45);

        Sign(new(0, 4.1f, 14.52f), 0.55f, $"<color=#80F5E5>953    /    0{lane + 1}</color>");
    }

    public void OfferTransfer(Action<Player, bool> choose)
    {
        // Keep the local choice at eye level. A transfer requires looking
        // down and holding interact on the separate green control.
        var center = new Vector3(0, 1.42f, -8.45f);
        Light(center + new Vector3(0, 0.55f, -1.65f), 10, 3.5f);
        Block(center, new(1.55f, 1.36f, 0.10f), Steel, false);
        Choice(center + Vector3.up * 0.32f, Color.white, "本服  ·  人机战斗", false);
        transfer = Choice(center - Vector3.up * 0.32f, new Color32(40, 208, 132, 255), "SR1  ·  加入实战", true);

        InteractableToy Choice(Vector3 point, Color color, string label, bool join)
        {
            Block(point + Vector3.back * 0.08f, new(1.4f, 0.52f, 0.07f), color, false);
            Sign(point + Vector3.back * 0.13f, 0.23f, $"<color=#12242E>{label}</color>");
            return Button(point + Vector3.back * 0.16f, new(1.4f, 0.52f, 0.1f), 1.2f, p => choose(p, join));
        }
    }

    private Vector3 Resolve(string tag)
    {
        if (!doors.TryResolve(tag, out var position, out _, out var zone) || zone != FacilityZone.Surface
            || !Supported(position))
            throw new InvalidOperationException("No safe Surface destination for " + tag + " at " + position + " in " + zone);
        return position;
    }

    public static bool Supported(Vector3 point) =>
        Physics.Raycast(point, Vector3.down, 1.6f, FpcStateProcessor.Mask, QueryTriggerInteraction.Ignore)
        && !Physics.CheckCapsule(point - Vector3.up * 0.55f, point + Vector3.up * 0.55f,
            0.31f, FpcStateProcessor.Mask, QueryTriggerInteraction.Ignore);

    public void FaceEntrance(Player player) => Face(player, Entrance, SurfacePad.Point);

    public static void Face(Player player, Vector3 point, Vector3 target)
    {
        if (!player.ReferenceHub.TryOverridePosition(point))
            throw new InvalidOperationException("Native tour placement rejected.");
        var delta = target - point;
        player.LookRotation = new Vector2(0, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg);
    }
}
