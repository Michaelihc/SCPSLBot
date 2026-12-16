#nullable enable
using System;
using System.Linq;
using InventorySystem.Items;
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
    private static readonly (ItemType type, string name, float scale)[] Stock =
    {
        (ItemType.Medkit, "急救包", 1.25f),
        (ItemType.Adrenaline, "肾上腺素", 2.2f),
        (ItemType.GrenadeHE, "高爆手榴弹", 1.85f),
        (ItemType.GunLogicer, "Logicer", 0.82f)
    };

    // Surveyed on the A1 side of the 15.0 reinforcement road.
    private static readonly Vector3[] Entry =
    {
        new(-18.09f, 295.11f, -57.99f), new(-18.20f, 294.86f, -59.40f),
        new(-17.98f, 295.35f, -56.59f), new(-18.14f, 294.98f, -58.70f),
        new(-18.04f, 295.23f, -57.29f), new(-17.93f, 295.48f, -55.89f)
    };

    private const float Depth = 2.6f;
    private const float HalfWidth = 2.4f;
    private const float Grade = 0.175f;
    protected override float DisplayYaw => 0;

    internal bool Contains(ReferenceHub hub)
    {
        if (!open || hub == null) return false;
        var local = hub.transform.position - Origin;
        return local.x >= -Depth && local.x <= 0 && Mathf.Abs(local.z) <= HalfWidth
            && Mathf.Abs(local.y - Grade * local.z - 1) < 1.8f;
    }

    // Keep the shelf safe in both directions without putting solid cover across A1.
    internal void OnHurting(PlayerHurtingEventArgs ev)
    {
        if (open && ev.IsAllowed && ev.Attacker is { } attacker && WarmupManager.Instance.IsStandardWarmup
            && (Contains(ev.Player.ReferenceHub) || Contains(attacker.ReferenceHub))
            && WarmupParticipation.IsManagedRole(ev.Player.Role) && WarmupParticipation.IsManagedRole(attacker.Role))
            ev.IsAllowed = false;
    }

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
        // Face the A1 wall (+X). The uphill end is on the left (+Z).
        Origin = new Vector3(-15.95f, 294.18f, -57.85f);
        Block(new(0, 1.10f, 0), new(0.20f, 3.15f, 4.6f), Steel);
        Block(new(-0.12f, 2.64f, 0), new(0.04f, 0.045f, 4.56f), Teal, false);
        Sign(new(-0.13f, 2.32f, 0), 0.33f, "<color=#69F9DB>补给站</color>   /   按住 E 领取", 90);
        Sign(new(-0.13f, 2.32f, 1.64f), 0.23f, "<color=#FFCF74>← 人机战区</color>", 90);
        Sign(new(-0.13f, 2.32f, -1.64f), 0.23f, "<color=#83D4FF>A1 安全区</color>", 90);
        Sign(new(-0.13f, 2.94f, 0), 0.29f, "<color=#89CFFF>↑ 地表飞行  ·  输入 .tour explore</color>", 90);
        Block(new(-Depth, 0.04f, 0), new(0.06f, 0.035f, 2 * HalfWidth * Mathf.Sqrt(1 + Grade * Grade)),
            Teal, false, pitch: -Mathf.Atan(Grade) * Mathf.Rad2Deg);
        foreach (float z in new[] { -HalfWidth, HalfWidth })
            Block(new(-Depth / 2, 0.04f + z * Grade, z), new(Depth, 0.035f, 0.06f), Teal, false);
        Light(new(-1.2f, 2.80f, 0), 12, 4);

        for (int i = 0; i < Stock.Length; i++)
        {
            var (type, name, scale) = Stock[i];
            var entry = items.Entries.Values.FirstOrDefault(item => !item.IsSpecialWeapon
                && string.Equals(item.NativeItemId, type.ToString(), StringComparison.OrdinalIgnoreCase));
            if (entry == null) continue;
            // Individual steps follow the grade of the kerb.
            float z = (1.5f - i) * 1.10f;
            float height = 1.09f + z * Grade;
            var local = new Vector3(-0.37f, height, z);
            var point = Origin + local;
            Block(new(-0.33f, height - 0.73f, z), new(0.49f, 1.24f, 1.06f), Slate);
            Block(new(-0.36f, height - 0.08f, z), new(0.56f, 0.07f, 1.06f), Steel, false);
            Block(new(-0.65f, height - 0.08f, z), new(0.02f, 0.04f, 1.06f), Teal, false);
            Sign(new(-0.14f, height + 0.49f, z), 0.25f, name, 90);
            Display(point, type, scale);
            Button(local + Vector3.up * 0.13f, new(0.66f, 0.84f, 1.03f), 0.32f, player =>
            {
                if (!open || !WarmupManager.Instance.IsStandardWarmup || !WarmupParticipation.IsParticipant(player)
                    || !player.IsAlive || player.Zone != FacilityZone.Surface || WarmupParticipation.InExternalArena(player.ReferenceHub)
                    || player.Position.x >= Origin.x || Vector3.Distance(point, player.Position) > 3) return;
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
