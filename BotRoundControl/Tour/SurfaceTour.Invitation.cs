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
        if (!CanTransfer || v.Redirected || !v.Valid || !v.Player.IsAlive || Now >= v.Deadline
            || v.Down || v.HeldBy != null || v.Retry || v.ReturnRequested || v.FinishRequested
            || !v.Player.Connection.isReady || Scp953GrapplePhysicsSimulator.TryGetDraggedInstance(v.Hub, out _))
            return false;

        // Leave the supply shelf behind the player and the side panels entirely free.
        var forward = v.Player.Camera.forward;
        if (forward.z < 0.8f || Mathf.Abs(forward.y) > 0.55f) return false;
        if (v.Step == Lesson.Finish) return Vector3.Distance(v.Player.Position, v.Route.Start) < 2;
        return InPool(v) && Now - v.Since >= InviteAfter && v.Pool!.Room.AtRest(v.Player.Position);
    }

    private void UpdateInvitation(Visitor v)
    {
        if (!CanInvite(v)) { v.Invitation.Clear(); return; }
        v.Invitation.Update(v.Player, p => JoinMatch(v, p));
    }

    private void JoinMatch(Visitor v, Player player)
    {
        if (!ReferenceEquals(player, v.Player) || !group.TryGetValue(v.Hub, out var current)
            || !ReferenceEquals(v, current) || !Active || !CanInvite(v) || !v.Invitation.InPlace(player)) return;
        v.Redirected = true;
        v.Deadline = Now + 5;
        if (!v.PracticeOnly && InPool(v)) Remember(v);
        player.RedirectToServer(betaPort);
        Logger.Info($"[SurfaceTour] Player {player.PlayerId} requested SR1 via UDP {betaPort}.");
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
            if (Now < readyAt || armed) return;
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
            var card = Box(root, 18, 32, 230, 108, ink, 8);
            Box(card, 14, 14, 33, 33, new Color32(20, 65, 66, 255), 7);
            foreach (int x in new[] { 23, 31 })
            {
                Line(card, new(x, 24), new(x + 6, 30), 2.5f, mint);
                Line(card, new(x + 6, 30), new(x, 36), 2.5f, mint);
            }
            Label(card, 58, 19, 154, "SR1   /   真人对局", 12, mint);
            Label(card, 57, 39, 165, "准备好实战了吗？", 17, Color.white);
            Box(card, 14, 59, 202, 1, new Color32(53, 79, 87, 255));
            Label(card, 14, 82, 32, "按住", 13, Color.white);
            var key = Box(card, 46, 70, 25, 24, mint, 4);
            Label(key, 0, 12, 25, "E", 16, ink).Text.Align = TextAnchor.MiddleCenter;
            Label(card, 78, 82, 34, "加入", 13, Color.white);
            Label(card, 120, 82, 98, "松开即可取消", 12, new Color32(167, 194, 202, 255));
        }
    }
}
