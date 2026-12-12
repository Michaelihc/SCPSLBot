#nullable enable
using System;
using System.Collections.Generic;
using DuelArena;
using LabApi.Features.Wrappers;
using MapGeneration;
using PlayerRoles.FirstPersonControl;
using SCPSLBot.Warmup.Controls.Panel;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal sealed class TourRoute
{
    private readonly List<AdminToy> toys = new();
    private readonly List<AdminToy> rail = new();
    private InteractableToy? transfer;
    private Action<Player>? onTransfer;
    public bool HasTransfer => transfer is { IsDestroyed: false };
    private readonly NativeDoorTeleportService doors = new();
    public Vector3 Entrance { get; private set; }
    public Vector3 Cassie { get; private set; }
    public Vector3 GateB { get; private set; }
    public SurfacePath Path { get; private set; } = null!;

    // Bewitch ignores walls. Spacing keeps even the closest two lanes out of range.
    private Vector3 court;
    public Vector3 Start => court + new Vector3(0, 1, -10);
    public bool Inside(Vector3 point)
    {
        Vector3 local = point - court;
        return Mathf.Abs(local.x) < 6 && Mathf.Abs(local.z) < 15 && local.y is > 0 and < 12;
    }

    public void Prepare(int lane)
    {
        court = new Vector3(90 + 40 * lane, 480, 0);
        var gateA = Resolve("SZ_GATE_A");
        Cassie = Resolve("SZ_CASSIE_ROLLER");
        GateB = Resolve("SZ_GATE_B");
        Path = new SurfacePath(Cassie, gateA, GateB);

        // Surveyed standing positions on the approach. Keep the native door
        // position as a fallback if the road is obstructed on this server.
        Entrance = lane switch
        {
            1 => new Vector3(-17.339f, 302.153f, -2.705f),
            2 => new Vector3(-15.305f, 301.985f, -2.705f),
            3 => new Vector3(-13.594f, 301.985f, -3.83f),
            _ => gateA
        };
        if (!Supported(Entrance)) Entrance = gateA;

        var waypoint = WaypointToy.Get(ToyFactory.Create<AdminToys.WaypointToy>(court, Quaternion.identity, Vector3.one));
        toys.Add(waypoint);
        waypoint.BoundsSize = new Vector3(20, 30, 40);
        waypoint.PriorityBias = 50;
        waypoint.VisualizeBounds = false;
        waypoint.Spawn();

        Color slate = new Color32(77, 94, 113, 255);
        Color teal = new Color32(64, 223, 208, 255);
        Color amber = new Color32(255, 160, 60, 255);
        Block(new(0, -0.25f, 0), new(12, 0.5f, 30), slate);
        foreach (int side in new[] { -1, 1 })
        {
            Block(new(6 * side, 3, 0), new(0.5f, 6, 30), slate);
            Block(new(0, 3, 15 * side), new(12, 6, 0.5f), slate);
            Block(new(5.72f * side, 1, 0), new(0.1f, 0.12f, 30), teal, false);
            Light(new(0, 6, 7 * side), 260, 22);
        }
        // The player approaches from -Z. The two stripes mark the ambush and the extraction.
        Block(new(0, 0.01f, -4), new(11.5f, 0.02f, 0.24f), teal, false);
        Block(new(0, 0.01f, 1), new(11.5f, 0.02f, 0.42f), amber, false);
        foreach (int side in new[] { -1, 1 })
            Block(new(5.72f * side, 2, 1), new(0.1f, 4, 0.42f), amber, false);
        Block(new(0, 2, 14.65f), new(2, 2, 0.1f), amber, false, 45);
        Block(new(0, 2, 14.56f), new(1.6f, 1.6f, 0.1f), slate, false, 45);
        Block(new(0, 2, 14.48f), new(0.6f, 0.6f, 0.1f), amber, false, 45);

        // Keep the observer's camera clear of the fox during the close-up reveal.
        rail.Add(Block(new(0, 1.05f, -5.7f), new(11.5f, 0.10f, 0.12f), teal));
        rail.Add(Block(new(0, 0.5f, -5.7f), new(11.5f, 0.08f, 0.10f), slate));
        foreach (int x in new[] { -5, -2, 2, 5 })
            rail.Add(Block(new(x, 0.52f, -5.7f), new(0.12f, 1.04f, 0.12f), slate));
    }

    public void RemoveRail()
    {
        foreach (var toy in rail)
        {
            toys.Remove(toy);
            toy.Destroy();
        }
        rail.Clear();
    }

    private PrimitiveObjectToy Block(Vector3 local, Vector3 size, Color color, bool solid = true, float angle = 0)
    {
        var toy = PrimitiveObjectToy.Get(ToyFactory.Create<AdminToys.PrimitiveObjectToy>(
            court + local, Quaternion.Euler(0, 0, angle), size));
        toys.Add(toy);
        toy.Type = AdminToys.PrimitiveToyType.Cube;
        toy.Flags = AdminToys.PrimitiveFlags.Visible | (solid ? AdminToys.PrimitiveFlags.Collidable : 0);
        toy.Color = color;
        toy.IsStatic = true;
        toy.Spawn();
        return toy;
    }

    private void Light(Vector3 local, float intensity, float range)
    {
        var light = LightSourceToy.Get(ToyFactory.Create<AdminToys.LightSourceToy>(
            court + local, Quaternion.identity, Vector3.one));
        toys.Add(light);
        light.Type = LightType.Point;
        light.Intensity = intensity;
        light.Color = Color.white;
        light.Range = range;
        light.IsStatic = true;
        light.Spawn();
    }

    public void OfferTransfer(Action<Player> join)
    {
        var center = new Vector3(0, 1.76f, -8.6f);
        Light(center + new Vector3(0, 0.55f, -1.65f), 10, 3.5f);
        Block(center, new(0.95f, 0.52f, 0.10f), new Color32(26, 55, 62, 255), false);
        Block(center - Vector3.forward * 0.08f, new(0.76f, 0.36f, 0.07f), new Color32(40, 208, 132, 255), false);
        foreach (int side in new[] { -1, 1 })
            Block(center + new Vector3(0, 0.05f * side, -0.13f), new(0.17f, 0.04f, 0.02f), Color.white, false, -40 * side);
        transfer = InteractableToy.Get(ToyFactory.Create<AdminToys.InvisibleInteractableToy>(
            court + center - Vector3.forward * 0.15f, Quaternion.identity, new Vector3(0.95f, 0.65f, 0.12f)));
        toys.Add(transfer);
        transfer.Shape = AdminToys.InvisibleInteractableToy.ColliderShape.Box;
        transfer.InteractionDuration = 1.2f;
        transfer.IsStatic = true;
        onTransfer = join;
        transfer.OnSearched += join;
        transfer.Spawn();
    }

    public void Clear()
    {
        if (HasTransfer) transfer!.OnSearched -= onTransfer;
        onTransfer = null;
        transfer = null;
        foreach (AdminToy toy in toys) toy.Destroy();
        toys.Clear();
        rail.Clear();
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

    public void FaceEntrance(Player player)
    {
        var stairs = Path.Points[SurfacePath.Stairs];
        var target = Vector3.Distance(Entrance, stairs) < 2.6f
            ? Entrance + Quaternion.Euler(0, 12, 0) * Vector3.forward
            : stairs;
        Face(player, Entrance, target);
    }

    public static void Face(Player player, Vector3 point, Vector3 target)
    {
        if (!player.ReferenceHub.TryOverridePosition(point))
            throw new InvalidOperationException("Native tour placement rejected.");
        var delta = target - point;
        player.LookRotation = new Vector2(0, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg);
    }

    public static string Directions(Player player, Vector3 target)
    {
        Vector3 delta = Vector3.ProjectOnPlane(target - player.Position, Vector3.up);
        if (delta.magnitude < 2) return "就在附近";
        float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(player.Camera.forward, Vector3.up), delta, Vector3.up);
        return Mathf.Abs(angle) > 140 ? "在你身后" : angle > 15 ? "向右转" : angle < -15 ? "向左转" : "向前走";
    }
}
