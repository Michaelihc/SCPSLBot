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
    private readonly NativeDoorTeleportService doors = new();
    public Vector3 GateA { get; private set; }
    public Vector3 Cassie { get; private set; }
    public Vector3 GateB { get; private set; }

    // A separate four-lane court keeps native Bewitch and Fox Hunt clear of
    // humans on Surface and the duel deck, even at its maximum configured height.
    private static readonly Vector3 Court = new(90, 480, 0);
    public static Vector3 Lane(int index) => Court + new Vector3(index * 5 - 7.5f, 1, -10);
    public static bool Inside(Vector3 point)
    {
        Vector3 local = point - Court;
        return Mathf.Abs(local.x) < 11 && Mathf.Abs(local.z) < 15 && local.y is > 0 and < 12;
    }

    public void Prepare()
    {
        GateA = Resolve("SZ_GATE_A");
        Cassie = Resolve("SZ_CASSIE_ROLLER");
        GateB = Resolve("SZ_GATE_B");

        var waypoint = WaypointToy.Get(ToyFactory.Create<AdminToys.WaypointToy>(Court, Quaternion.identity, Vector3.one));
        toys.Add(waypoint);
        waypoint.BoundsSize = new Vector3(32, 30, 40);
        waypoint.PriorityBias = 50;
        waypoint.VisualizeBounds = false;
        waypoint.Spawn();

        Color slate = new Color32(77, 94, 113, 255);
        Color teal = new Color32(64, 223, 208, 255);
        Color amber = new Color32(255, 160, 60, 255);
        Block(new(0, -0.25f, 0), new(22, 0.5f, 30), slate);
        foreach (int side in new[] { -1, 1 })
        {
            Block(new(11 * side, 3, 0), new(0.5f, 6, 30), slate);
            Block(new(0, 3, 15 * side), new(22, 6, 0.5f), slate);
            Block(new(10.72f * side, 1, 0), new(0.1f, 0.12f, 30), teal, false);
            var light = LightSourceToy.Get(ToyFactory.Create<AdminToys.LightSourceToy>(
                Court + new Vector3(0, 6, 7 * side), Quaternion.identity, Vector3.one));
            toys.Add(light);
            light.Type = LightType.Point;
            light.Intensity = 260;
            light.Color = Color.white;
            light.Range = 22;
            light.IsStatic = true;
            light.Spawn();
        }
        for (int i = -2; i <= 2; i++)
            Block(new(5 * i, 0.01f, 0), new(0.09f, 0.02f, 29), teal, false);
        for (int i = 0; i < 4; i++)
        {
            float x = Lane(i).x - Court.x;
            Block(new(x, 0.01f, -8), new(4, 0.02f, 0.24f), amber, false);
            Block(new(x, 0.01f, 6), new(4, 0.02f, 0.24f), amber, false);
            Block(new(x, 2, 14.65f), new(2, 2, 0.1f), amber, false, 45);
            Block(new(x, 2, 14.56f), new(1.6f, 1.6f, 0.1f), slate, false, 45);
            Block(new(x, 2, 14.48f), new(0.6f, 0.6f, 0.1f), amber, false, 45);
        }
    }

    private void Block(Vector3 local, Vector3 size, Color color, bool solid = true, float angle = 0)
    {
        var toy = PrimitiveObjectToy.Get(ToyFactory.Create<AdminToys.PrimitiveObjectToy>(
            Court + local, Quaternion.Euler(0, 0, angle), size));
        toys.Add(toy);
        toy.Type = AdminToys.PrimitiveToyType.Cube;
        toy.Flags = AdminToys.PrimitiveFlags.Visible | (solid ? AdminToys.PrimitiveFlags.Collidable : 0);
        toy.Color = color;
        toy.IsStatic = true;
        toy.Spawn();
    }

    public void Clear()
    {
        foreach (AdminToy toy in toys) toy.Destroy();
        toys.Clear();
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
        if (delta.magnitude < 4) return "已抵达 · 等待队友";
        float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(player.Camera.forward, Vector3.up), delta, Vector3.up);
        string turn = Mathf.Abs(angle) > 140 ? "回头" : angle > 15 ? "向右" : angle < -15 ? "向左" : "直行";
        return $"{turn}  {Mathf.CeilToInt(delta.magnitude)} 米";
    }
}
