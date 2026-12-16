#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using DuelArena;
using Mirror;
using LabApi.Features.Wrappers;
using UnityEngine;

namespace SCPSLBot.Warmup;

// A set of native toys with one lifetime and a common origin.
internal class TourScenery
{
    // ForceHidden keeps the toy out of initial and late-join spawns. Mirror's
    // internal observer method sends the spawn, updates and destroy to one viewer.
    private static readonly MethodInfo? AddObserver = typeof(NetworkIdentity).GetMethod("AddObserver",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
        new[] { typeof(NetworkConnectionToClient) }, null);

    internal static void SpawnPrivate(AdminToy toy, NetworkConnectionToClient connection)
    {
        if (AddObserver == null) throw new MissingMethodException("Mirror AddObserver");
        var identity = toy.Base.netIdentity;
        identity.visible = Visibility.ForceHidden;
        toy.Spawn();
        AddObserver.Invoke(identity, new object[] { connection });
    }

    protected static readonly Color Slate = new Color32(54, 72, 93, 255);
    protected static readonly Color Steel = new Color32(28, 40, 56, 255);
    protected static readonly Color Teal = new Color32(63, 232, 214, 255);
    protected static readonly Color Red = new Color32(255, 78, 71, 255);
    protected static readonly Color Gold = new Color32(255, 172, 54, 255);
    protected Vector3 Origin;
    private readonly List<AdminToy> toys = new();
    private readonly List<(InteractableToy toy, Action<Player> use)> controls = new();

    protected void Waypoint(Vector3 size)
    {
        var waypoint = WaypointToy.Get(ToyFactory.Create<AdminToys.WaypointToy>(Origin, Quaternion.identity, Vector3.one));
        toys.Add(waypoint);
        waypoint.BoundsSize = size;
        waypoint.PriorityBias = 50;
        waypoint.VisualizeBounds = false;
        waypoint.Spawn();
    }

    protected void Block(Vector3 local, Vector3 size, Color color, bool solid = true, float roll = 0,
        AdminToys.PrimitiveToyType shape = AdminToys.PrimitiveToyType.Cube, float pitch = 0)
    {
        var toy = PrimitiveObjectToy.Get(ToyFactory.Create<AdminToys.PrimitiveObjectToy>(
            Origin + local, Quaternion.Euler(pitch, 0, roll), size));
        toys.Add(toy);
        toy.Type = shape;
        toy.Flags = AdminToys.PrimitiveFlags.Visible | (solid ? AdminToys.PrimitiveFlags.Collidable : 0);
        toy.Color = color;
        toy.IsStatic = true;
        toy.Spawn();
    }

    protected void Light(Vector3 local, float intensity, float range, Color? color = null)
    {
        var light = LightSourceToy.Get(ToyFactory.Create<AdminToys.LightSourceToy>(Origin + local, Quaternion.identity, Vector3.one));
        toys.Add(light);
        light.Type = LightType.Point;
        light.Intensity = intensity;
        light.Color = color ?? Color.white;
        light.Range = range;
        light.IsStatic = true;
        light.Spawn();
    }

    protected void SurfaceExit(Vector3 exit, Action<Player, Vector3> select)
    {
        Color blue = new Color32(65, 158, 255, 255);
        Light(exit + new Vector3(0, 0.5f, -1.65f), 18, 2.8f);
        Block(exit, new(0.94f, 2.06f, 0.6f), Slate);
        Block(exit + new Vector3(0, 0, -0.31f), new(0.88f, 1.94f, 0.04f), blue, false);
        Block(exit + new Vector3(0, 0.35f, -0.35f), new(0.09f, 0.62f, 0.04f), Color.white, false);
        foreach (int side in new[] { -1, 1 })
            Block(exit + new Vector3(0.14f * side, 0.56f, -0.35f), new(0.09f, 0.45f, 0.04f),
                Color.white, false, side * 45);
        Sign(exit + new Vector3(0, -0.15f, -0.37f), 0.16f, "返回地表");
        Sign(exit + new Vector3(0, -0.42f, -0.37f), 0.13f, "按住 E");
        Vector3 control = exit + Vector3.back * 0.41f;
        Button(control, new(0.96f, 1.98f, 0.12f), 0.75f, player => select(player, Origin + control));
    }

    protected void Sign(Vector3 local, float scale, string text, float yaw = 0)
    {
        var label = TextToy.Get(ToyFactory.Create<AdminToys.TextToy>(Origin + local, Quaternion.Euler(0, yaw, 0), Vector3.one * scale));
        toys.Add(label);
        label.DisplaySize = new Vector2(160, 36);
        label.TextFormat = $"<align=center><size=10><b>{text}</b></size></align>";
        label.IsStatic = true;
        label.Spawn();
    }

    protected InteractableToy Button(Vector3 local, Vector3 size, float seconds, Action<Player> use,
        NetworkConnectionToClient? viewer = null)
    {
        var toy = InteractableToy.Get(ToyFactory.Create<AdminToys.InvisibleInteractableToy>(
            Origin + local, Quaternion.identity, size));
        toys.Add(toy);
        toy.Shape = AdminToys.InvisibleInteractableToy.ColliderShape.Box;
        toy.InteractionDuration = seconds;
        toy.IsStatic = true;
        controls.Add((toy, use));
        toy.OnSearched += use;
        if (viewer == null) toy.Spawn();
        else SpawnPrivate(toy, viewer);
        return toy;
    }

    public virtual void Clear()
    {
        foreach (var (toy, use) in controls)
            if (!toy.IsDestroyed) toy.OnSearched -= use;
        controls.Clear();
        foreach (var toy in toys)
            if (!toy.IsDestroyed) toy.Destroy();
        toys.Clear();
    }
}
