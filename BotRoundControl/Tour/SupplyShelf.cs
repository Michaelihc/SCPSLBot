#nullable enable
using System;
using System.Collections.Generic;
using InventorySystem.Items;
using LabApi.Features.Wrappers;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal abstract class SupplyShelf : TourScenery
{
    protected static readonly (ItemType type, string name, float scale)[] Supplies =
    {
        (ItemType.Medkit, "急救包", 1.35f),
        (ItemType.Adrenaline, "肾上腺素", 2.2f),
        (ItemType.Painkillers, "止痛药", 2f),
        (ItemType.Flashlight, "手电筒", 1.6f),
        (ItemType.KeycardScientist, "科学家权限卡", 2.3f),
        (ItemType.GunCOM15, "COM-15", 1.65f)
    };

    protected virtual float DisplayYaw => 90;

    private readonly List<(Vector3 point, ItemType type, float scale, Pickup? model)> displays = new();

    protected void Display(Vector3 point, ItemType type, float scale) => displays.Add((point, type, scale, null));

    // Spawn after the waypoint is registered. Restore only missing models after
    // a server-wide item cleanup, without rebuilding the controls or room.
    internal void MaintainDisplays()
    {
        for (int i = 0; i < displays.Count; i++)
        {
            var (point, type, scale, model) = displays[i];
            if (model is { IsDestroyed: false }) continue;
            model = Pickup.Create(type, point, Quaternion.Euler(0, DisplayYaw, 0), Vector3.one * scale, networkSpawn: false)
                ?? throw new InvalidOperationException("Missing display item " + type);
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
