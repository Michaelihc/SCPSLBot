#nullable enable
using System;
using Footprinting;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp953;
using PlayerRoles.PlayableScps.Scp953.Disguises;
using UnityEngine;
using VoiceChat;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private sealed partial class Visitor
    {
        internal float PairUntil;
        internal Booth? Booth;
    }

    // An opt-in listening check, independent of the guard fight. The first
    // volunteer's existing seat reserves the booth until either visitor leaves.
    private sealed class Booth : TourScenery
    {
        internal Visitor Fox, Listener;
        internal bool Swapped, Copied;
        internal float SwitchAt;
        internal Vector3 Front => Origin + new Vector3(0, 1, -1.55f);
        internal Vector3 Back => Origin + new Vector3(0, 1, 1.55f);

        internal Booth(Visitor fox, Visitor listener)
        {
            Fox = fox;
            Listener = listener;
            Origin = new Vector3(90 + 46 * (fox.Lane % 5), 480, -120 - 46 * (fox.Lane / 5));
        }

        internal void Open()
        {
            Waypoint(new(12, 12, 12));
            Block(new(0, -0.25f, 0), new(10, 0.5f, 10), Slate);
            Block(new(0, 5, 0), new(10, 0.2f, 10), Steel);
            foreach (int side in new[] { -1, 1 })
            {
                Block(new(5 * side, 2.5f, 0), new(0.3f, 5, 10), Steel);
                Block(new(0, 2.5f, 5 * side), new(10, 5, 0.3f), Steel);
                Block(new(4.8f * side, 1, 0), new(0.08f, 0.12f, 10), Teal, false);
                Block(new(0, 0.01f, 1.55f * side), new(1.6f, 0.02f, 0.1f), side > 0 ? Teal : Gold, false);
                Light(new(3 * side, 3.8f, 0), 115, 12);
            }
            Block(new(0, 0.02f, 0), new(10, 0.04f, 0.1f), Teal, false);
        }

        internal bool Inside(Vector3 pos)
        {
            var offset = pos - Origin;
            return Mathf.Abs(offset.x) < 5 && Mathf.Abs(offset.z) < 5 && offset.y is > 0 and < 5;
        }
    }

    private void MatchPair()
    {
        Visitor? first = null;
        foreach (var v in group.Values)
        {
            if (v.Step != Lesson.Gallery || v.PairUntil <= Now || v.Selection.HasValue || !v.Valid
                || v.Player.Role != RoleTypeId.Scientist || !gallery.Inside(v.Player.Position)) continue;
            if (first == null) { first = v; continue; }
            var booth = new Booth(first, v);
            first.PairUntil = v.PairUntil = 0;
            first.Booth = v.Booth = booth;
            Enter(first, Lesson.Pair, "");
            Enter(v, Lesson.Pair, "");
            try { booth.Open(); }
            catch (Exception ex)
            {
                LabApi.Features.Console.Logger.Warn("[SurfaceTour] Listener booth unavailable: " + ex.Message);
                ClosePair(first);
            }
            first = null;
        }
    }

    private static void ClosePair(Visitor v)
    {
        if (v.Booth is not { } booth) return;
        booth.Fox.Booth = booth.Listener.Booth = null;
        booth.Clear();
    }

    private void StartTurn(Booth booth)
    {
        if (!TourRoute.Supported(booth.Front) || !TourRoute.Supported(booth.Back))
            throw new InvalidOperationException("Listener booth floor unavailable.");
        var human = booth.Listener;
        var fox = booth.Fox;
        human.Route.SetStart(booth.Back);
        fox.Route.SetStart(booth.Front);
        Assign(human, RoleTypeId.FacilityGuard);
        Assign(fox, RoleTypeId.Scp953);
        TourRoute.Face(human.Player, booth.Back, booth.Front);
        TourRoute.Face(fox.Player, booth.Front, booth.Back);
        booth.Copied = false;
        booth.SwitchAt = Now + 25;
    }

    private void ObservePair(Visitor v, bool refresh)
    {
        if (v.Booth is not { } booth) { EnterGallery(v); return; }
        if (v != booth.Fox) return;
        if (!booth.Listener.Valid || !ReferenceEquals(booth.Listener.Booth, booth))
        {
            ClosePair(v);
            return;
        }
        if (booth.SwitchAt == 0) { StartTurn(booth); return; }
        if (Now >= booth.SwitchAt)
        {
            if (booth.Swapped) { ClosePair(v); return; }
            (booth.Fox, booth.Listener) = (booth.Listener, booth.Fox);
            booth.Swapped = true;
            StartTurn(booth);
            return;
        }

        var listener = booth.Listener;
        if (!booth.Inside(v.Player.Position)) TourRoute.Face(v.Player, booth.Front, booth.Back);
        if (!booth.Inside(listener.Player.Position)) TourRoute.Face(listener.Player, booth.Back, booth.Front);
        if (v.Player.RoleBase is not Scp953Role fox || listener.Player.Role != RoleTypeId.FacilityGuard ||
            !fox.SubroutineModule.TryGetSubroutine<Scp953DisguiseController>(out var mask))
        { ClosePair(v); return; }
        Refill(v, fox);
        // Wait for the initial role to settle. The native mask replicates the
        // consenting listener's guard model and nickname to the other client.
        if (!booth.Copied && fox.FullyRevealed && mask.CurrentDisguise != null)
        {
            mask.ApplyDisguise(new Footprint(listener.Hub));
            booth.Copied = true;
        }
        if (!refresh) return;
        string footer = $"{Mathf.CeilToInt(booth.SwitchAt - Now)} 秒后{(booth.Swapped ? "返回展厅" : "互换角色")}  ·  无需开麦  ·  .tour 953 提前结束";
        string channel = v.Player.VoiceModule is { ServerIsSending: true } voice
            ? voice.CurrentChannel switch
            {
                VoiceChatChannel.Proximity => "正在使用附近语音",
                VoiceChatChannel.ScpChat => "正在使用 SCP 频道",
                _ => "双人试音"
            } : "双人试音";
        Show(v, $"953  /  {channel}", fox.FullyDisguised
            ? "按住 V 对附近的人说话  ·  Q 是全队 SCP 频道"
            : "伪装成人类后，按住 V 使用附近语音", footer);
        Show(listener, "警卫  /  对面是玩家扮演的 953", WearingGuardIdentity(fox)
            ? "对准它查看自己的名字  ·  按住 Q 回应附近语音"
            : "留意它的外貌和名字  ·  按住 Q 回应附近语音", footer);
    }
}
