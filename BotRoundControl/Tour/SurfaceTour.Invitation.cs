#nullable enable
using System;
using System.Collections.Generic;
using DisplayKit.Elements;
using HarmonyLib;
using LabApi.Features.Wrappers;
using Mirror;
using PlayerRoles.PlayableScps.Scp953;
using SCPSLBot.Infrastructure;
using UnityEngine;
using UnityEngine.UIElements;
using static SCPSLBot.Warmup.TourDisplay;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private const float InviteAfter = 12;
    private bool CanTransfer => betaPort != 0 && betaPort != Server.Port;

    private bool CanInvite(Visitor v)
    {
        if (!CanTransfer || v.ExploreRequested || v.Joining || !v.Valid || !v.Player.IsAlive || Now >= v.Deadline
            || v.Down || v.HeldBy != null || v.Retry || v.ReturnRequested || v.FinishRequested
            || !v.Player.Connection.isReady || Scp953GrapplePhysicsSimulator.TryGetDraggedInstance(v.Hub, out _))
            return false;

        // Leave the supply shelf behind the player and the side panels entirely free.
        var forward = v.Player.Camera.forward;
        if (forward.z < 0.8f || Mathf.Abs(forward.y) > 0.55f) return false;
        if (v.Step == Lesson.Finish) return Vector3.Distance(v.Player.Position, v.Route.Start) < 2;
        return InPool(v) && Now - v.Since >= InviteAfter && v.Pool!.Room.AtRest(v.Player.Position, forward);
    }

    private void UpdateInvitation(Visitor v)
    {
        if (!CanInvite(v)) { v.Invitation.Clear(); return; }
        if (!v.Invitation.InPlace(v.Player)) v.Invitation.Update(v.Player, p => JoinMatch(v, p));
    }

    private void JoinMatch(Visitor v, Player player)
    {
        if (!ReferenceEquals(player, v.Player) || !group.TryGetValue(v.Hub, out var current)
            || !ReferenceEquals(v, current) || !Active || !CanInvite(v) || !v.Invitation.InPlace(player)) return;
        v.Joining = true;
        v.ConnectAt = Now + 0.45f;
        v.Deadline = Now + 5;
        if (!v.PracticeOnly && InPool(v)) Remember(v);
        player.CurrentItem = null;
        hints.Remove(player, Tag);
    }

    // Close the private interaction outside its search callback. Let the client
    // retire the canvas and first-person viewmodel before unloading the scene.
    private void Connect(Visitor v)
    {
        v.Invitation.Clear();
        if (Now >= v.Deadline) { Release(v, true); return; }
        if (v.ConnectAt == 0 || Now < v.ConnectAt) return;
        if (v.Transferring == null)
        {
            var connection = v.Hub.connectionToClient;
            if (connection == null || !connection.isReady) return;
            // Flush the scene transition separately, so any earlier world updates
            // can reach the client before the redirect removes its receive handler.
            v.Transferring = connection;
            NetworkServer.SetClientNotReady(connection);
            transfers.Add(connection, v);
            v.ConnectAt = Now + 0.2f;
            return;
        }
        if (!ReferenceEquals(v.Transferring, v.Hub.connectionToClient)) return;
        v.ConnectAt = 0;
        v.Flushed = false;
        v.Player.RedirectToServer(betaPort);
        Logger.Info($"[SurfaceTour] Player {v.Player.PlayerId} requested SR1 via UDP {betaPort}.");
    }

    private readonly Dictionary<NetworkConnectionToClient, Visitor> transfers =
        new(ManagedReferenceComparer<NetworkConnectionToClient>.Instance);

    // A redirect stops the client's transport from inside its receive queue.
    // Allow one flush per step, then hold newer gameplay batches briefly.
    // The transport still handles reliable delivery, even during a pause.
    [HarmonyPatch(typeof(NetworkConnectionToClient), "Update")]
    private static class RedirectFlush
    {
        private static bool Prepare() => BotRoundControl.BotRoundControlPlugin.Instance?.Config is
            { EnableSurfaceTour: true, TourBetaReconnectPort: > 0 };

        private static bool Prefix(NetworkConnectionToClient __instance)
        {
            var tour = BotRoundControl.BotRoundControlPlugin.Tour;
            if (tour == null || tour.transfers.Count == 0 || !tour.transfers.TryGetValue(__instance, out var v)) return true;
            if (v.Flushed) return Now >= v.ResumeAt;
            v.ResumeAt = Now + 1;
            v.Flushed = true;
            return true;
        }
    }

    private sealed class MatchInvitation : TourScenery
    {
        private DisplayCanvas? canvas;
        private bool constructed, armed, failed;
        private float readyAt;
        internal bool Visible => constructed;
        internal bool InPlace(Player player) => armed && Vector3.Distance(player.Position, Origin) < 0.4f;

        internal void Update(Player player, Action<Player> join)
        {
            if (failed) return;
            if (readyAt == 0 || Vector3.Distance(player.Position, Origin) >= 0.4f)
            {
                Clear();
                Origin = player.Position;
                readyAt = Now + 0.9f;
                return;
            }
            if (Now < readyAt) return;
            try
            {
                if (canvas == null)
                {
                    canvas = DisplayCanvas.Create();
                    Draw(canvas);
                    canvas.OnPlayerCanvasConstructed += Constructed;
                    canvas.Spawn(player.ReferenceHub);
                }
                // DisplayKit is visual only. Arm a private native hold in the open
                // space ahead only after this client has constructed the prompt.
                if (!constructed) return;
                Button(new(0, 0.5f, 1.1f), new(3.4f, 3.2f, 0.14f), 1.3f, join,
                    player.ReferenceHub.connectionToClient);
                armed = true;
            }
            catch (Exception ex)
            {
                failed = true;
                Clear();
                Logger.Warn("[SurfaceTour] SR1 invitation unavailable: " + ex.Message);
            }
        }

        private void Constructed(NetworkConnectionToClient connection) => constructed = true;

        public override void Clear()
        {
            if (readyAt == 0) return;
            readyAt = 0;
            armed = constructed = false;
            base.Clear();
            if (canvas == null) return;
            canvas.OnPlayerCanvasConstructed -= Constructed;
            canvas.Hide();
            canvas.Destroy();
            canvas = null;
        }

        private static void Draw(DisplayCanvas root)
        {
            root.Flex.Grow = 1;
            root.SortOrder = 110;
            Color ink = new Color32(8, 23, 32, 246), mint = new Color32(93, 247, 211, 255);
            var card = Box(root, 0, 0, 460, 194, ink, 14);
            card.Position.Left = Length.Percent(50);
            card.Position.Top = Length.Percent(71);
            card.Transform.Translate = new Translate(Length.Percent(-50), Length.Percent(-50));
            Box(card, 27, 24, 70, 70, new Color32(20, 65, 66, 255), 12);
            foreach (int x in new[] { 47, 64 })
            {
                Line(card, new(x, 45), new(x + 13, 59), 5, mint);
                Line(card, new(x + 13, 59), new(x, 73), 5, mint);
            }
            Label(card, 121, 35, 310, "SR1   /   真人对局", 24, mint);
            Label(card, 119, 76, 326, "准备好实战了吗？", 36, Color.white);
            Box(card, 26, 113, 408, 2, new Color32(61, 91, 99, 255));
            Label(card, 26, 153, 62, "按住", 27, Color.white);
            var key = Box(card, 93, 130, 50, 46, mint, 8);
            Label(key, 0, 23, 50, "E", 30, ink).Text.Align = TextAnchor.MiddleCenter;
            Label(card, 157, 153, 121, "直接加入", 27, Color.white);
            Label(card, 310, 153, 124, "松开取消", 24, new Color32(177, 202, 211, 255))
                .Text.Align = TextAnchor.MiddleRight;
        }
    }
}
