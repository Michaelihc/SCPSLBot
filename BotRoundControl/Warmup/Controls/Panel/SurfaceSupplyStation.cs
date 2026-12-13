#nullable enable
using System;
using System.Linq;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Features.Wrappers;
using MapGeneration;
using MEC;
using PlayerRoles;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup.Controls.Panel;

internal sealed class SurfaceSupplyStation : SupplyShelf
{
    // Surveyed on the A1 side of the 15.0 reinforcement road. Keep the other
    // lane open and leave native AI spawns at the opposite end of the road.
    private static readonly Vector3[] Entry =
    {
        new(-18.70f, 294.72f, -60.19f), new(-19.80f, 294.75f, -60.06f),
        new(-17.93f, 294.71f, -60.27f), new(-18.54f, 294.96f, -58.85f),
        new(-19.64f, 294.98f, -58.73f), new(-17.04f, 294.93f, -59.03f)
    };

    private readonly LabApiItemGrantService items;
    private readonly Action<Player, string> request;
    private bool open, unavailable;
    private int next;
    private int generation;

    internal SurfaceSupplyStation(LabApiItemGrantService items, Action<Player, string> request)
    {
        this.items = items;
        this.request = request;
    }

    internal void OnSpawning(PlayerSpawningEventArgs ev)
    {
        if (unavailable || !ev.IsAllowed || !WarmupManager.Instance.IsStandardWarmup
            || ev.Role.RoleTypeId != RoleTypeId.NtfPrivate || !WarmupParticipation.IsParticipant(ev.Player, ev.Role.RoleTypeId)
            || WarmupParticipation.InExternalArena(ev.Player.ReferenceHub)
            || WarmupManager.Instance.GetPlayerArenaId(ev.Player.PlayerId) != "surface"
            || Vector3.Distance(ev.SpawnLocation, Entry[0]) > 12) return;

        try
        {
            for (int i = 0; i < Entry.Length; i++)
            {
                Vector3 point = Entry[next];
                next = (next + 1) % Entry.Length;
                if (!TourRoute.Supported(point)) continue;
                if (!open) Open();
                MaintainDisplays();
                ev.SetSpawnpoint(point, 0f);
                // The local client can retain the tour camera through the role swap.
                // Send the facing once the new movement module is active.
                var visitor = ev.Player;
                int current = generation;
                Timing.CallDelayed(0.05f, () =>
                {
                    if (open && generation == current && WarmupParticipation.IsParticipant(visitor)
                        && visitor.Role == RoleTypeId.NtfPrivate && !WarmupParticipation.InExternalArena(visitor.ReferenceHub)
                        && Vector3.Distance(point, visitor.Position) < 0.6f)
                        visitor.LookRotation = new Vector2(0, Mathf.Atan2(Origin.x - point.x, Origin.z - point.z) * Mathf.Rad2Deg);
                });
                return;
            }
        }
        catch (Exception ex)
        {
            Clear();
            unavailable = true;
            Logger.Warn("[SCPSLBot] A1 supplies unavailable. Keeping native spawn. " + ex.Message);
        }
    }

    private void Open()
    {
        Origin = new Vector3(-19.05f, 294.30f, -56.60f);
        // The solid back shields arriving players while they read the shelf.
        Block(new(0, 1.10f, 0), new(5.2f, 2.95f, 0.34f), Steel);
        Block(new(0, 0.34f, -0.51f), new(5.1f, 1.25f, 0.8f), Slate);
        Block(new(0, 0.88f, -0.93f), new(5.1f, 0.042f, 0.035f), Teal, false);
        Block(new(0, 0.48f, -0.93f), new(4.94f, 0.62f, 0.04f), Steel, false);
        Block(new(0, 2.47f, -0.20f), new(5.12f, 0.04f, 0.06f), Teal, false);
        Sign(new(0, 2.15f, -0.20f), 0.37f, "<color=#69F9DB>补给站</color>   /   按住 E 领取");
        Sign(new(-1.83f, 2.16f, -0.21f), 0.25f, "<color=#FFCF74>← 人机战区</color>");
        Sign(new(1.83f, 2.16f, -0.21f), 0.25f, "<color=#83D4FF>NTF   /   A1</color>");
        foreach (int side in new[] { -1, 1 })
            Light(new(side * 1.35f, 2.74f, -1.28f), 15, 3.6f);

        for (int i = 0; i < 4; i++)
        {
            var (type, name, scale) = Supplies[i];
            var entry = items.Entries.Values.FirstOrDefault(item => !item.IsSpecialWeapon
                && string.Equals(item.NativeItemId, type.ToString(), StringComparison.OrdinalIgnoreCase));
            if (entry == null) continue;
            float x = (i - 1.5f) * 1.24f;
            var local = new Vector3(x, 1.10f, -0.60f);
            var point = Origin + local;
            Block(new(x, 1f, -0.56f), new(1.1f, 0.08f, 0.69f), Steel, false);
            Block(new(x, 1.025f, -0.91f), new(1.08f, 0.025f, 0.02f), Teal, false);
            Sign(new(x, 1.62f, -0.20f), 0.25f, name);
            Display(point, type, scale);
            Button(local + Vector3.up * 0.13f, new(1.13f, 0.84f, 0.78f), 0.32f, player =>
            {
                if (!open || !WarmupManager.Instance.IsStandardWarmup || !WarmupParticipation.IsParticipant(player)
                    || !player.IsAlive || player.Zone != FacilityZone.Surface || WarmupParticipation.InExternalArena(player.ReferenceHub)
                    || player.Position.z >= Origin.z || Vector3.Distance(point, player.Position) > 3) return;
                request(player, entry.StableId);
            });
        }
        open = true;
    }

    public override void Clear()
    {
        generation++;
        open = unavailable = false;
        next = 0;
        base.Clear();
    }
}
