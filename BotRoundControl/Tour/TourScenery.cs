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

    protected static readonly Color ExitGreen = new Color32(0, 176, 83, 255);

    protected void Pedestal(Vector3 p, Activity activity, Action<Player, Vector3> select)
    {
        var (accent, label) = activity switch
        {
            Activity.Controls => (Teal, "<color=#82F8EF>操作教学</color>"),
            Activity.Fox => (Gold, "<color=#FFCA62>扮演 953</color>"),
            Activity.Guard => (Red, "<color=#FF8983>对抗 953</color>"),
            Activity.Visit => (ExitGreen, "返回地表"),
            _ => throw new ArgumentOutOfRangeException(nameof(activity))
        };
        Block(p + Vector3.up * 0.09f, new(1.25f, 0.18f, 0.95f), Steel);
        Block(p + Vector3.up * 0.34f, new(0.82f, 0.36f, 0.55f), Slate);
        Block(p + Vector3.up * 0.5f, new(1.35f, 0.055f, 0.72f), accent, false);
        Block(p + Vector3.up * 0.95f, new(1.37f, 0.86f, 0.69f), Steel);
        Block(p + Vector3.up * 1.4f, new(1.37f, 0.065f, 0.71f), accent, false);
        Light(p + new Vector3(0, 1.45f, -1.65f), 14, 2.7f);
        Vector3 face = p + new Vector3(0, 0.95f, -0.39f);
        if (activity == Activity.Visit)
        {
            Block(face + Vector3.forward * 0.028f, new(1.36f, 0.85f, 0.02f), ExitGreen, false);
            foreach (int side in new[] { -1, 1 })
            {
                Block(face + Vector3.right * (side * 0.63f), new(0.022f, 0.77f, 0.012f), Color.white, false);
                Block(face + Vector3.up * (side * 0.375f), new(1.28f, 0.022f, 0.012f), Color.white, false);
            }
        }
        Sign(face + Vector3.down * 0.24f, activity == Activity.Visit ? 0.25f : 0.22f, label);
        Icon(face + Vector3.up * 0.13f, activity, accent);
        Button(face + Vector3.back * 0.055f, new(1.39f, 0.94f, 0.14f), 0.75f,
            player => select(player, Origin + face));
    }

    protected void Icon(Vector3 center, Activity activity, Color color)
    {
        if (activity == Activity.Visit) color = Color.white;
        void Stroke(float x, float y, float endX, float endY)
        {
            float dx = endX - x, dy = endY - y;
            Block(center + new Vector3((x + endX) / 2, (y + endY) / 2, 0),
                new(Mathf.Sqrt(dx * dx + dy * dy) + 0.014f, 0.035f, 0.018f),
                color, false, Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
        }
        if (activity == Activity.Visit)
        {
            // Doorway, running figure and direction arrow.
            Stroke(-0.39f, -0.2f, -0.39f, 0.19f);
            Stroke(-0.39f, 0.19f, -0.2f, 0.19f);
            Stroke(-0.2f, 0.19f, -0.2f, 0.1f);
            Block(center + new Vector3(0.025f, 0.155f, 0), new(0.09f, 0.09f, 0.035f),
                Color.white, false, 0, AdminToys.PrimitiveToyType.Sphere);
            Stroke(-0.095f, -0.045f, -0.035f, 0.08f);
            Stroke(-0.065f, -0.045f, -0.005f, 0.08f);
            Stroke(-0.03f, 0.08f, -0.15f, 0.08f);
            Stroke(-0.15f, 0.08f, -0.21f, 0.01f);
            Stroke(-0.005f, 0.075f, 0.055f, 0.005f);
            Stroke(0.055f, 0.005f, 0.12f, 0.005f);
            Stroke(-0.08f, -0.04f, -0.17f, -0.15f);
            Stroke(-0.17f, -0.15f, -0.29f, -0.15f);
            Stroke(-0.08f, -0.04f, 0.045f, -0.09f);
            Stroke(0.045f, -0.09f, 0.065f, -0.2f);
            Stroke(0.19f, 0, 0.43f, 0);
            Stroke(0.43f, 0, 0.315f, 0.115f);
            Stroke(0.43f, 0, 0.315f, -0.115f);
            return;
        }
        if (activity == Activity.Controls) Stroke(0, -0.17f, 0, 0.12f);
        foreach (int side in new[] { -1, 1 })
        {
            void Line(float x, float y, float u, float v) => Stroke(side * x, y, side * u, v);
            switch (activity)
            {
                case Activity.Fox:
                    Line(0, 0.08f, 0.1f, 0.08f);
                    Line(0.1f, 0.08f, 0.22f, 0.21f);
                    Line(0.22f, 0.21f, 0.19f, -0.045f);
                    Line(0.19f, -0.045f, 0, -0.2f);
                    Line(0.12f, 0, 0.055f, -0.045f);
                    break;
                case Activity.Guard:
                    Line(0, 0.21f, 0.18f, 0.14f);
                    Line(0.18f, 0.14f, 0.15f, -0.07f);
                    Line(0.15f, -0.07f, 0, -0.21f);
                    Line(0, -0.03f, 0.09f, 0.04f);
                    break;
                case Activity.Controls:
                    Line(0, 0.12f, 0.22f, 0.17f);
                    Line(0.22f, 0.17f, 0.22f, -0.12f);
                    Line(0.22f, -0.12f, 0, -0.17f);
                    break;
            }
        }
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
