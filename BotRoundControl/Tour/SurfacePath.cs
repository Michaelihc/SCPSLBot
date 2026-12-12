#nullable enable
using UnityEngine;

namespace SCPSLBot.Warmup;

// Ordered from the broadcast room to Gate B. The intermediate points are bearings
// on the walked Surface road, never teleport destinations or required checkpoints.
internal sealed class SurfacePath
{
    internal enum Mode { Explore, Broadcast, AtBroadcast, Warehouse, Arrived }

    internal readonly Vector3[] Points;
    internal const int Stairs = 1, Crossing = 2, Bend = 3, Curb = 4, Warehouse = 5;
    internal int Last => Points.Length - 1;

    internal SurfacePath(Vector3 cassie, Vector3 gateA, Vector3 gateB)
    {
        // Aim at the walkable side of each door. The door centres can be
        // occluded by their shutters, and the west stair wall juts out at A.
        Points = new[]
        {
            new Vector3(gateA.x + 1.1f, cassie.y, cassie.z - 1.8f),
            gateA + Vector3.right * 1.25f,
            new Vector3(-10.6f, 302, -9), new Vector3(8.75f, 302, -10.25f),
            new Vector3(13.25f, 300.85f, -19.25f), new Vector3(29, 301.4f, -17.6f),
            gateB + Vector3.back * 2
        };
    }

    private static Vector2 Plan(Vector3 p) => new(p.x, p.z);

    // Rejoin at the closest stretch of road, in either direction. Look through
    // a turn once the player is close to its vertex so the arrow doesn't spin.
    internal int Next(Vector3 position, Mode mode)
    {
        if (mode == Mode.Explore) return -1;
        if (mode == Mode.AtBroadcast) return 0;
        if (mode == Mode.Arrived) return Last;
        Vector2 p = Plan(position);
        bool forward = mode == Mode.Warehouse;
        int next = 0;
        float best = float.PositiveInfinity;
        for (int i = 0; i < Last; i++)
        {
            Vector2 a = Plan(Points[i]);
            Vector2 edge = Plan(Points[i + 1]) - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, edge) / edge.sqrMagnitude);
            float distance = (p - (a + edge * t)).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            next = forward ? i + 1 : i;
        }
        if ((p - Plan(Points[next])).sqrMagnitude < 2.6f * 2.6f)
            next = Mathf.Clamp(next + (forward ? 1 : -1), 0, Last);
        return next;
    }

    internal static string Stop(int index) => index switch
    {
        0 => "广播室", Stairs => "A 门台阶", Crossing => "路口", Bend => "公路转弯处",
        Curb => "围栏", Warehouse => "仓库入口", _ => "B 门"
    };

    internal static string Instruction(int index, Mode mode) => index switch
    {
        0 => "从木箱左侧上台阶，靠近卷帘门",
        Stairs => mode == Mode.Broadcast ? "走到 A 门外的台阶前" : "从原来的台阶下去",
        Crossing => "沿公路走到路口",
        Bend => "沿公路绕过货箱",
        Curb => "沿弯道走到围栏边",
        Warehouse => mode == Mode.Broadcast ? "走出仓库" : "从蓝色货箱右边跳过路沿",
        _ => "穿过仓库，靠近 B 门"
    };
}
