#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using DisplayKit.Elements;
using DuelArena;
using LabApi.Features.Wrappers;
using Mirror;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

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
    private readonly List<(Vector3 point, TextToy toy)> markers = new();

    internal void Update(Player player)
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
                    map = new SurfaceMap(canvas);
                    map.Update(position, yaw, player.IsNoclipEnabled);
                    canvas.OnPlayerCanvasConstructed += OnConstructed;
                    canvas.Spawn(hub);
                }
                // Changes before the construction acknowledgement are dropped by DisplayKit.
                else if (constructed) map!.Update(position, yaw, player.IsNoclipEnabled);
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
            if (markers.Count == 0)
            {
                Add(connection, SurfacePad.Point + Vector3.up * 1.25f, "SCP-953  ·  3 秒", true);
                Add(connection, new(-17.1f, 305, 8.4f), "广播室");
                Add(connection, new(-19, 304.4f, 0.8f), "A 门  ·  客梯");
                Add(connection, new(30.8f, 303.3f, -5), "B 门  ·  货梯");
                Add(connection, new(29, 304, -17.6f), "仓库");
                Add(connection, new(-8, 304, -16), "车库");
                Add(connection, new(-11, 306.4f, 40.4f), "核弹启动台");
                Add(connection, new(-1.2f, 304.8f, 13.6f), "应急发电机");
                Add(connection, new(-22, 297.5f, -60), "增援区");
            }
            foreach (var (point, toy) in markers)
            {
                Vector3 delta = point - position;
                var scale = Vector3.one * (0.052f * Mathf.Clamp(Mathf.RoundToInt(delta.magnitude), 3, 25));
                float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                Quaternion facing = Quaternion.Euler(0, 5 * Mathf.Round(yaw / 5), 0);
                if (toy.Scale != scale) toy.Scale = scale;
                if (toy.Rotation != facing) toy.Rotation = facing;
            }
        }
        catch (Exception ex)
        {
            markerFailed = true;
            ClearMarkers();
            Logger.Warn("[SurfaceTour] Waypoint unavailable: " + ex.Message);
        }
    }

    private void OnConstructed(NetworkConnectionToClient connection) => constructed = true;

    private void Add(NetworkConnectionToClient viewer, Vector3 point, string name, bool pad = false)
    {
        if (AddObserver == null) throw new MissingMethodException("Mirror AddObserver");
        var toy = TextToy.Get(ToyFactory.Create<AdminToys.TextToy>(point, Quaternion.identity, Vector3.one));
        markers.Add((point, toy));
        toy.DisplaySize = new Vector2(160, 48);
        string color = pad ? "#FFCA62" : "#8EF4ED";
        toy.TextFormat = $"<align=center><color={color}><b><size=10>{name}</size>\n<size=13>▼</size></b></color></align>";
        toy.MovementSmoothing = 0;
        var identity = toy.Base.netIdentity;
        identity.visible = Visibility.ForceHidden;
        toy.Spawn();
        AddObserver.Invoke(identity, new object[] { viewer });
    }

    private void ClearMarkers()
    {
        foreach (var (_, toy) in markers)
            if (!toy.IsDestroyed) toy.Destroy();
        markers.Clear();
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
        ClearMarkers();
        CloseMap();
    }
}
