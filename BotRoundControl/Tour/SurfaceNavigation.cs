#nullable enable
using System;
using System.Reflection;
using DisplayKit.Elements;
using DuelArena;
using LabApi.Features.Wrappers;
using Mirror;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;
using Mode = SCPSLBot.Warmup.SurfacePath.Mode;

namespace SCPSLBot.Warmup;

internal sealed class SurfaceNavigation
{
    // ForceHidden keeps the toy out of initial and late-join spawns. Mirror's
    // internal observer method sends the spawn, updates and destroy to one viewer.
    private static readonly MethodInfo? AddObserver = typeof(NetworkIdentity).GetMethod("AddObserver",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
        new[] { typeof(NetworkConnectionToClient) }, null);

    private DisplayCanvas? canvas;
    private SurfaceMap? map;
    private bool constructed, mapFailed, markerFailed;
    private TextToy? marker;
    private int marked = -1;

    internal void Update(Player player, SurfacePath path, Mode mode, int index)
    {
        var hub = player.ReferenceHub;
        if (hub == null || hub.connectionToClient is not { isReady: true } connection) return;
        var position = player.Position;
        if (!mapFailed)
        {
            try
            {
                float yaw = player.Camera.eulerAngles.y;
                if (canvas == null)
                {
                    canvas = DisplayCanvas.Create();
                    map = new SurfaceMap(canvas, path);
                    map.Update(position, yaw, index, mode);
                    canvas.OnPlayerCanvasConstructed += OnConstructed;
                    canvas.Spawn(hub);
                }
                // Changes before the construction acknowledgement are dropped by DisplayKit.
                else if (constructed) map!.Update(position, yaw, index, mode);
            }
            catch (Exception ex)
            {
                mapFailed = true;
                CloseMap();
                Logger.Warn("[SurfaceTour] Map unavailable: " + ex.Message);
            }
        }

        if (markerFailed) return;
        try
        {
            if (mode is not (Mode.Broadcast or Mode.Warehouse)) { ClearMarker(); return; }
            Vector3 destination = path.Points[index];
            Vector3 delta = destination - position;
            // Keep the text legible across the road without filling the view
            // on approach. Quantize changes to avoid streaming every step.
            int meters = Mathf.Clamp(Mathf.RoundToInt(delta.magnitude), 3, 21);
            var scale = Vector3.one * (0.062f * meters);
            float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            Quaternion facing = Quaternion.Euler(0, 5 * Mathf.Round(yaw / 5), 0);
            if (marker == null || marked != index)
            {
                ClearMarker();
                if (AddObserver == null) throw new MissingMethodException("Mirror AddObserver");
                marker = TextToy.Get(ToyFactory.Create<AdminToys.TextToy>(
                    destination + Vector3.up, facing, scale));
                marker.DisplaySize = new Vector2(130, 48);
                marker.TextFormat = $"<align=center><color=#FFCA62><b><size=10>{SurfacePath.Stop(index)}</size>\n<size=15>▼</size></b></color></align>";
                marker.MovementSmoothing = 0;
                var identity = marker.Base.netIdentity;
                identity.visible = Visibility.ForceHidden;
                marker.Spawn();
                AddObserver.Invoke(identity, new object[] { connection });
                marked = index;
            }
            else
            {
                if (marker.Scale != scale) marker.Scale = scale;
                if (marker.Rotation != facing) marker.Rotation = facing;
            }
        }
        catch (Exception ex)
        {
            markerFailed = true;
            ClearMarker();
            Logger.Warn("[SurfaceTour] Waypoint unavailable: " + ex.Message);
        }
    }

    private void OnConstructed(NetworkConnectionToClient connection) => constructed = true;

    private void ClearMarker()
    {
        marker?.Destroy();
        marker = null;
        marked = -1;
    }

    private void CloseMap()
    {
        if (canvas == null) return;
        canvas.OnPlayerCanvasConstructed -= OnConstructed;
        canvas.Hide();
        canvas.Destroy();
        canvas = null;
        map = null;
        constructed = false;
    }

    internal void Close()
    {
        ClearMarker();
        CloseMap();
    }
}
