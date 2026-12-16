#nullable enable
using System;
using InventorySystem.Items;
using LabApi.Features.Wrappers;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal sealed partial class PracticeRoom : SupplyShelf
{
    private static readonly float[] FoxColumns = new float[TourPlace.Foxes] { 0, -2.5f, 2.5f, -5, 5 };
    private static readonly float[] GuardColumns = new float[TourPlace.Guards] { -1, 1, -3, 3, -5, 5 };
    private float[] Columns => Guard ? GuardColumns : FoxColumns;
    internal int Capacity => Columns.Length;
    internal bool Guard { get; }
    internal float Line => Origin.z - 6;
    internal bool AtRest(Vector3 point, Vector3 forward) =>
        point.z < Line - 0.5f && Inside(point) && Mathf.Abs(point.x - Origin.x) < 5.6f
        && Mathf.Abs(point.x - Origin.x + forward.x * 2.5f) < 6;
    internal Vector3 Start(int station) => Origin + new Vector3(Columns[station], 1, -9);
    internal Vector3 Target(int station) => Origin + (Guard ? new Vector3(0, 1, 5)
        : new Vector3(Columns[station], 1, station % 3 * 2 - 1));

    // Keep the scientists on the open side of the stripe, clear of the return panels.
    internal Vector3 RunnerPoint(float x, float z) => Origin + new Vector3(
        Mathf.Clamp(x - Origin.x, -7, 7), 1, Mathf.Clamp(z - Origin.z, -4.5f, 10));
    internal bool Inside(Vector3 point)
    {
        Vector3 p = point - Origin;
        return Mathf.Abs(p.x) < 9 && Mathf.Abs(p.z) < 13 && p.y is > 0 and < 7;
    }

    // The flat, unobstructed play floor leaves a clear apron at both ends.
    internal Vector3 OnFloor(Vector3 point) => Origin + new Vector3(
        Mathf.Clamp(point.x - Origin.x, -7.8f, 7.8f), 1,
        Mathf.Clamp(point.z - Origin.z, Guard ? -5.5f : -10, 11));

    internal PracticeRoom(Activity mode, int index)
    {
        Guard = mode == Activity.Guard;
        // Leave more than a full Fox Hunt radius between the closest walls.
        int cell = index + (Guard ? (TourPlace.Visitors + TourPlace.Foxes - 1) / TourPlace.Foxes : 0);
        Origin = new Vector3(90 + 46 * (cell % 3), 480, 60 + 50 * (cell / 3));
    }

    internal enum Exit { Surface, Gallery, Combat }

    internal void Open(int number, Action<Player, Vector3, Exit> leave, Action<Player, Vector3, ItemType, string> take)
    {
        var accent = Guard ? Red : Gold;
        Waypoint(new(20, 16, 28));
        Block(new(0, -0.25f, 0), new(18, 0.5f, 26), Slate);
        Block(new(0, 7, 0), new(18, 0.25f, 26), Steel);
        foreach (int side in new[] { -1, 1 })
        {
            Block(new(9 * side, 3.5f, 0), new(0.3f, 7, 26), Steel);
            Block(new(0, 3.5f, 13 * side), new(18, 7, 0.3f), Steel);
            Block(new(8.8f * side, 1.1f, 0), new(0.06f, 0.11f, 26), accent, false);
            Block(new(8.8f * side, 2.9f, -6), new(0.12f, 5.8f, 0.32f), accent, false);
            Block(new(6 * side, 6.8f, 0), new(0.16f, 0.08f, 23), Color.white, false);
            Light(new(side * 5.7f, 4.3f, side * 4.7f), 225, 20);
            for (int i = 0; i < 3; i++)
                Block(new(side * (4.7f + i), 3, 12.77f), new(0.18f, 4.5f - i, 0.08f), accent, false);
            Vector3 panel = new(7.35f * side, 1.25f, -7.7f);
            Light(panel + new Vector3(0, 0.7f, -1.65f), 32, 3.4f);
            Block(panel, new(2.1f, 2.5f, 0.36f), Steel);
            ExitButton(panel + Vector3.up * 0.76f, ExitGreen, "返回地表", Exit.Surface);
            ExitButton(panel, Teal, "返回展厅", Exit.Gallery);
            ExitButton(panel - Vector3.up * 0.76f, Color.white, "人机战斗", Exit.Combat);
        }
        Block(new(0, 0.015f, -6), new(17.7f, 0.02f, 0.32f), accent, false);
        for (int i = 0; i < Columns.Length; i++)
            Block(new(Columns[i], 0.01f, -9), new(1.55f, 0.02f, 0.1f), Teal, false);
        string label = Guard ? "<color=#FF8F86>对抗 953  /  训练假人" : "<color=#FFCF74>扮演 953  /  科学家假人";
        Sign(new(0, 4.7f, 12.7f), 0.91f, label + $"</color>  ·  0{number}");
        OpenSupplies(take);

        void ExitButton(Vector3 center, Color color, string label, Exit exit)
        {
            Block(center, new(1.95f, 0.66f, 0.4f), color, false);
            var face = center + Vector3.back * 0.23f;
            if (exit == Exit.Surface)
            {
                Icon(face + Vector3.left * 0.47f, Activity.Visit, Color.white);
                Sign(face + Vector3.right * 0.44f, 0.28f, label);
            }
            else Sign(face, 0.24f, $"<color=#162936>{label}</color>");
            Button(center + Vector3.back * 0.25f, new(1.95f, 0.66f, 0.13f), 0.65f,
                p => leave(p, Origin + center, exit));
        }
    }
}
