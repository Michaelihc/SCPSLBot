#nullable enable
using LabApi.Events.Arguments.PlayerEvents;
using PlayerRoles;
using UnityEngine;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    // Allow one native toggle at a time. Never put a visitor on the server's
    // noclip permission list. The movement flag belongs only to this role.
    private void ToggleFlight(PlayerTogglingNoclipEventArgs ev)
    {
        if (!group.TryGetValue(ev.Player.ReferenceHub, out var v) || !ReferenceEquals(ev.Player, v.Player)) return;
        ev.IsAllowed = Active && v.Valid && v.Step == Lesson.Surface && !v.PracticeOnly
            && ev.Player.Role == RoleTypeId.Tutorial && SurfacePad.InBounds(ev.Player.Position);
        if (!ev.IsAllowed || ev.NewNoclipState || TourRoute.Supported(ev.Player.Position)) return;
        ev.IsAllowed = false;
        v.Feedback = "先飞到空旷的地面附近，再关闭飞行";
        v.FeedbackUntil = Now + 3;
    }

    private static void ReturnToSurface(Visitor v)
    {
        v.Player.IsNoclipEnabled = false;
        v.OnPadSince = null;
        v.Route.FaceEntrance(v.Player);
    }

    private static void EndExploration(Visitor v)
    {
        if (v.PreviousGodMode is bool previous && v.Hub != null && !v.Player.IsDestroyed)
        {
            v.Player.IsGodModeEnabled = previous;
            if (v.Player.Role == RoleTypeId.Tutorial)
                v.Player.IsNoclipEnabled = false;
        }
        v.PreviousGodMode = null;
        v.Navigation.Close();
    }

    private void Explore(Visitor v, bool refresh)
    {
        if (v.PracticeOnly) { EnterGallery(v); return; }
        var player = v.Player;
        if (!SurfacePad.InBounds(player.Position))
        {
            ReturnToSurface(v);
            v.Feedback = "已离开地表范围  ·  返回 A 门";
            v.FeedbackUntil = Now + 3;
        }
        if (SurfacePad.Contains(player.Position))
        {
            v.OnPadSince ??= Now;
            if (Now - v.OnPadSince.Value >= SurfacePad.Seconds)
            {
                EnterGallery(v);
                return;
            }
        }
        else v.OnPadSince = null;

        v.Navigation.Update(player);
        if (!refresh) return;
        string footer = ".tour skip 加入九尾狐对战人机  ·  .tour 953 进入展厅  ·  .tour retry 返回 A 门";
        if (v.Deadline - Now < 45) footer = $"剩余 {Mathf.CeilToInt(v.Deadline - Now)} 秒  ·  " + footer;
        if (v.OnPadSince is float since)
        {
            Show(v, "SCP-953  /  前往展厅", $"<color=#FFCA62>还需停留 {SurfacePad.Seconds - (Now - since):0.0} 秒</color>  ·  走出光圈取消", footer);
            return;
        }
        string flight = player.IsNoclipEnabled ? "左 Alt 降落" : "左 Alt 飞行";
        string title = Now < v.FeedbackUntil ? v.Feedback : $"地表  /  自由探索  ·  无敌  ·  {flight}";
        Show(v, title, "准备好后，在<color=#FFCA62>金色光圈</color>停留 3 秒进入展厅", footer);
    }
}
