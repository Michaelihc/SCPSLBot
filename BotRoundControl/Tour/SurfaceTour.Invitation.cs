#nullable enable
using System;
using DisplayKit.Elements;
using LabApi.Features.Wrappers;
using Mirror;
using PlayerRoles.PlayableScps.Scp953;
using UnityEngine;
using static SCPSLBot.Warmup.TourDisplay;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private const float InviteAfter = 12;
    private bool CanTransfer => betaPort != 0 && betaPort != Server.Port;

    private bool CanInvite(Visitor v)
    {
        if (!CanTransfer || v.Joining || !v.Valid || !v.Player.IsAlive || Now >= v.Deadline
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
        if (v.ConnectAt == 0 || Now < v.ConnectAt || !v.Player.Connection.isReady) return;
        v.ConnectAt = 0;
        v.Player.RedirectToServer(betaPort);
        Logger.Info($"[SurfaceTour] Player {v.Player.PlayerId} requested SR1 via UDP {betaPort}.");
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
            var card = Box(root, 24, 42, 356, 158, ink, 12);
            Box(card, 20, 20, 54, 54, new Color32(20, 65, 66, 255), 10);
            foreach (int x in new[] { 35, 48 })
            {
                Line(card, new(x, 36), new(x + 10, 47), 4, mint);
                Line(card, new(x + 10, 47), new(x, 58), 4, mint);
            }
            Label(card, 92, 30, 240, "SR1   /   真人对局", 19, mint);
            Label(card, 90, 62, 255, "准备好实战了吗？", 28, Color.white);
            Box(card, 20, 91, 316, 1.5f, new Color32(61, 91, 99, 255));
            Label(card, 20, 124, 50, "按住", 21, Color.white);
            var key = Box(card, 72, 106, 40, 36, mint, 6);
            Label(key, 0, 18, 40, "E", 24, ink).Text.Align = TextAnchor.MiddleCenter;
            Label(card, 122, 124, 94, "直接加入", 21, Color.white);
            Label(card, 240, 124, 96, "松开取消", 19, new Color32(177, 202, 211, 255))
                .Text.Align = TextAnchor.MiddleRight;
        }
    }
}
