#nullable enable
using System;
using System.Collections.Generic;
using InventorySystem.Items;
using LabApi.Features.Wrappers;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal sealed partial class PracticeRoom
{
    private static readonly (ItemType type, string name, float scale)[] Supplies =
    {
        (ItemType.Medkit, "急救包", 1.35f),
        (ItemType.Adrenaline, "肾上腺素", 2.2f),
        (ItemType.Painkillers, "止痛药", 2f),
        (ItemType.Flashlight, "手电筒", 1.6f),
        (ItemType.KeycardScientist, "科学家权限卡", 2.3f),
        (ItemType.GunCOM15, "COM-15", 1.65f)
    };

    private readonly List<(Vector3 point, ItemType type, float scale, Pickup? model)> displays = new();

    private void OpenSupplies(Action<Player, Vector3, ItemType, string> take)
    {
        // The rear wall faces the starting line. The two extra props are for human disguises.
        int count = Guard ? 4 : Supplies.Length;
        float width = count * 1.8f;
        var accent = Guard ? Teal : Gold;
        Block(new(0, 0.45f, -11.85f), new(width, 0.9f, 1.2f), Steel);
        Block(new(0, 0.91f, -11.85f), new(width + 0.1f, 0.08f, 1.3f), Slate);
        Block(new(0, 0.8f, -11.23f), new(width, 0.05f, 0.04f), accent, false);
        string key = Guard ? "<color=#87F3E0>按住 E</color>" : "<color=#FFCF74>按住 E</color>";
        foreach (int side in new[] { -1, 1 })
            Light(new(side * width * 0.26f, 2.65f, -10.9f), 58, 4);

        for (int i = 0; i < count; i++)
        {
            var (type, name, scale) = Supplies[i];
            float x = (count - 1 - 2 * i) * 0.9f;
            var local = new Vector3(x, 1.18f, -11.67f);
            Block(new(x, 0.97f, -11.72f), new(1.47f, 0.04f, 0.84f), Steel, false);
            Block(new(x, 1.69f, -12.49f), new(1.65f, 0.42f, 0.08f), Slate, false);
            Sign(new(x, 1.69f, -12.42f), 0.25f, $"{key}   {name}", 180);
            // A shared pickup's native search locks it for one person. Give each
            // plinth its own multi-user interaction and keep the display locked.
            displays.Add((Origin + local, type, scale, null));
            Button(local, new(1.48f, 0.72f, 0.88f), 0.32f, p => take(p, Origin + local, type, name));
        }
    }

    // Spawn after the waypoint is registered. Restore only missing models after
    // a server-wide item cleanup, without rebuilding the controls or room.
    internal void MaintainDisplays()
    {
        for (int i = 0; i < displays.Count; i++)
        {
            var (point, type, scale, model) = displays[i];
            if (model is { IsDestroyed: false }) continue;
            model = Pickup.Create(type, point, Quaternion.Euler(0, 90, 0), Vector3.one * scale, networkSpawn: false)
                ?? throw new InvalidOperationException("Missing practice item " + type);
            displays[i] = (point, type, scale, model);
            model.IsLocked = true;
            if (model.Rigidbody is { } body) body.isKinematic = true;
            model.Spawn();
        }
    }

    public override void Clear()
    {
        foreach (var entry in displays)
            if (entry.model is { IsDestroyed: false } model) model.Destroy();
        displays.Clear();
        base.Clear();
    }
}
