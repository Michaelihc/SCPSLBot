#nullable enable
using UnityEngine;
using Shape = AdminToys.PrimitiveToyType;

namespace SCPSLBot.Warmup;

internal sealed class SurfacePad : TourScenery
{
    // Surveyed flat section of road outside the garage. The circle is visual
    // only, so it cannot change collisions for warmup players on the same map.
    internal static readonly Vector3 Point = new(-10.985f, 301.985f, -8.244f);
    internal const float Seconds = 3;
    private const float Radius = 1.85f;

    internal static bool Contains(Vector3 position)
    {
        Vector3 d = position - Point;
        return Mathf.Abs(d.y) < 0.65f && d.x * d.x + d.z * d.z <= Radius * Radius;
    }

    internal static bool InBounds(Vector3 p) =>
        p.x is >= -48 and <= 66 && p.z is >= -68 and <= 65 && p.y is >= 294 and <= 327;

    internal void Open()
    {
        Origin = Point - Vector3.up * 0.94f;
        float diameter = Radius * 2;
        Block(default, new(diameter, 0.02f, diameter), Gold, false, 0, Shape.Cylinder);
        Block(new(0, 0.025f, 0), new(diameter - 0.32f, 0.014f, diameter - 0.32f), Steel, false, 0, Shape.Cylinder);
        Block(new(0, 0.05f, 0), new(0.72f, 0.015f, 0.72f), Gold, false, 0, Shape.Cylinder);
        for (int i = 0; i < 4; i++)
        {
            Vector3 corner = Quaternion.Euler(0, i * 90, 0) * Vector3.forward * Radius;
            Block(corner + Vector3.up * 0.17f, new(0.12f, 0.33f, 0.12f), Gold, false);
        }
        Light(Vector3.up * 1.15f, 65, 5, Gold);
    }
}
