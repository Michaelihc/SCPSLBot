#nullable enable
using System;
using LabApi.Features.Wrappers;
using UnityEngine;
using Shape = AdminToys.PrimitiveToyType;

namespace SCPSLBot.Warmup;

internal sealed class Showcase : TourScenery
{
    private static readonly float[] Stations = { -1.25f, 1.25f, -3.75f, 3.75f };
    internal Showcase() => Origin = new Vector3(90, 480, -62);
    internal Vector3 Seat(int lane) => Origin + new Vector3(Stations[lane], 1, -6.03f);
    internal Vector3 Stage => Origin + new Vector3(0, 1.93f, 1.25f);
    internal bool Inside(Vector3 point)
    {
        Vector3 p = point - Origin;
        return Mathf.Abs(p.x) < 7 && p.y is > 0 and < 5 && p.z is > -8 and < -1.5f;
    }

    internal void Open(Action<Player, bool, Vector3> select)
    {
        Waypoint(new(18, 16, 20));
        Block(new(0, -0.25f, -1), new(14, 0.5f, 14), Slate);
        Block(new(0, 6, -1), new(14, 0.25f, 14), Steel);
        Block(new(0, 3, 6), new(14, 6, 0.3f), Steel);
        Block(new(0, 3, -8), new(14, 6, 0.3f), Steel);
        Block(new(0, 0.49f, -1.8f), new(14, 0.98f, 0.18f), Steel);
        Block(new(0, 1, -1.8f), new(14, 0.05f, 0.2f), Teal, false);
        // The invisible upper panel keeps visitors off the display turntable.
        Block(new(0, 3, -1.8f), new(14, 4, 0.1f), Color.clear);
        for (int side = -1; side <= 1; side += 2)
        {
            Block(new(7 * side, 3, -1), new(0.3f, 6, 14), Steel);
            Block(new(6.78f * side, 1, -1), new(0.1f, 0.08f, 14), Teal, false);
            Block(new(3.5f * side, 5.8f, -1), new(0.24f, 0.08f, 13), Color.white, false);
            for (int i = -6; i < 6; i += 3)
                Block(new(6.8f * side, 3, i), new(0.32f, 6, 0.32f), Slate);
            for (int i = 0; i < 3; i++)
                Block(new((3.5f + i) * side, 2.6f, 5.79f), new(0.13f, 4.3f - i, 0.12f), Teal, false);
            Light(new(4.2f * side, 3.2f, -4.5f), 68, 7);
            Light(new(3.2f * side, 2.25f, 3.6f), 55, 7, Teal);
        }
        Light(new(0, 3.8f, -0.8f), 112, 7);
        // A lit plinth and segmented halo frame one live, shared performer.
        Block(new(0, 0.4f, 1.25f), new(4.6f, 0.4f, 4.6f), Steel, true, 0, Shape.Cylinder);
        Block(new(0, 0.815f, 1.25f), new(4.58f, 0.035f, 4.58f), Teal, false, 0, Shape.Cylinder);
        Block(new(0, 0.88f, 1.25f), new(4.4f, 0.05f, 4.4f), Slate, true, 0, Shape.Cylinder);
        for (int i = 0; i < 24; i++)
        {
            float angle = i * 15;
            Vector3 offset = Quaternion.Euler(0, 0, angle) * Vector3.up * 1.92f;
            Block(new Vector3(0, 2.5f, 3) + offset, new(0.44f, 0.08f, 0.08f),
                i % 6 == 0 ? Gold : Teal, false, angle);
        }
        Sign(new(0, 4.99f, 3), 0.62f, "<color=#D7FFFC>SCP-953</color>");
        foreach (float x in Stations)
        {
            bool open = Mathf.Abs(x) < 2;
            var accent = open ? Gold : Teal;
            Vector3 p = new(x, 0, -3.5f);
            Block(p + Vector3.up * 0.09f, new(1.25f, 0.18f, 0.95f), Steel);
            Block(p + Vector3.up * 0.38f, new(0.82f, 0.52f, 0.55f), Slate);
            Block(p + Vector3.up * 0.61f, new(1.32f, 0.12f, 0.72f), accent, false);
            Block(p + Vector3.up * 0.87f, new(1.37f, 0.46f, 0.69f), Steel);
            Block(p + Vector3.up * 1.14f, new(1.35f, 0.08f, 0.69f), accent, false);
            Block(p + new Vector3(0, 0.012f, -2.1f), new(0.09f, 0.02f, 3.6f), accent, false);
            Vector3 face = p + new Vector3(0, 0.89f, -0.39f);
            Sign(face, 0.18f, open ? "<color=#FFCA62>自由试用</color>" : "<color=#82F8EF>操作教学</color>");
            Button(face - Vector3.forward * 0.04f, new(1.42f, 0.9f, 0.14f), 0.75f,
                player => select(player, open, Origin + face));
        }
    }
}
