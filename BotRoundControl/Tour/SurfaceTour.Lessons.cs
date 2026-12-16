#nullable enable
using System;
using InventorySystem.Items;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp953;
using SCPSLBot.Presentation;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private enum Lesson
    {
        Surface, Arriving, Gallery, Preparing, Sandbox, Defend, Pair, Mask, Mimic, Bewitch, Slash, Conceal, Reveal, Hunt, Pounce, Drag, Steal, Final, Finish
    }

    private sealed partial class Visitor
    {
        internal Lesson Step;
        internal float Since, Deadline, VoiceEnds;
        internal bool Retry, LastTrial, PracticeOnly, ExploreRequested;
        internal float? OnPadSince;
        internal (Activity activity, Vector3 point)? Selection;
        internal readonly SurfaceNavigation Navigation = new();
        internal bool StatueWarning;
        internal bool Joining;
        internal float ConnectAt, ResumeAt;
        internal Mirror.NetworkConnectionToClient? Transferring;
        internal bool Flushed;
        internal readonly MatchInvitation Invitation = new();
        internal string Feedback = "";
        internal float FeedbackUntil;
    }

    private static void Enter(Visitor v, Lesson step, string? clip = null)
    {
        v.Step = step;
        v.Since = Now;
        Logger.Info($"[SurfaceTour] {step} lane={v.Lane} final={v.LastTrial}");
        float delay = step switch { Lesson.Surface => 2.5f, Lesson.Gallery => 1.2f, Lesson.Mask => 1f, _ => 0.05f };
        string name = clip ?? step.ToString().ToLowerInvariant();
        if (name.Length > 0) v.VoiceEnds = Now + v.Voice.Play(name, v.Player, delay);
        else if (step == Lesson.Pair) v.Voice.Stop();
    }

    private void Begin(Visitor v)
    {
        if (v.Deadline == 0) v.Deadline = Now + 420;
        if (v.PracticeOnly) { EnterGallery(v); return; }
        if (!padOpen)
        {
            padOpen = true;
            pad.Open();
        }
        v.PreviousGodMode = v.Player.IsGodModeEnabled;
        Assign(v, RoleTypeId.Tutorial);
        v.Player.IsGodModeEnabled = true;
        v.Player.CurrentItem = v.Player.AddItem(ItemType.Flashlight);
        v.Route.FaceEntrance(v.Player);
        Enter(v, Lesson.Surface);
    }

    private void Assign(Visitor v, RoleTypeId role)
    {
        v.Assigning = role;
        try
        {
            v.Player.SetRole(role, RoleChangeReason.RemoteAdmin, RoleIntro.Flags(RoleSpawnFlags.UseSpawnpoint, IntroIntent.Hidden));
            if (v.Player.Role != role || !Owns(v.Hub)) throw new InvalidOperationException("Tour role rejected.");
            if (v.Player.RoleBase is Scp953Role fox) StartRevealed(fox);
            v.Player.ClearInventory();
        }
        finally { v.Assigning = null; }
    }

    private static bool CanRetry(Visitor v) => v.Step is not (Lesson.Arriving or Lesson.Preparing or Lesson.Pair or Lesson.Drag or Lesson.Steal or Lesson.Finish)
        && v.HeldBy == null && Now - v.Since > 2 && !Scp953GrapplePhysicsSimulator.TryGetDraggedInstance(v.Hub, out _);

    private void Observe(Visitor v, bool refresh)
    {
        var player = v.Player;
        if (v.Joining) { Connect(v); return; }
        if (v.Step != Lesson.Finish && Now >= v.Deadline)
        {
            Release(v, true);
            player.SendBroadcast("练习时间已到。输入 .tour 重新参加。", 5);
            return;
        }
        if (v.ExploreRequested)
        {
            if (v.Step == Lesson.Surface)
            {
                v.ExploreRequested = v.PracticeOnly = false;
                ReturnToSurface(v);
            }
            else if (v.HeldBy == null && !Scp953GrapplePhysicsSimulator.TryGetDraggedInstance(v.Hub, out _))
            {
                // Reuse the seat, but retire all trial state and shared room membership.
                Release(v, false);
                v.Place.LeavePractice();
                // Finishing replaces the visit timer with a short transfer countdown.
                StartVisit(new Visitor(player) { Place = v.Place, Deadline = v.Step == Lesson.Finish ? 0 : v.Deadline }, admission: false);
                return;
            }
        }
        if (v.Retry)
        {
            v.Retry = false;
            if (v.Step == Lesson.Surface) ReturnToSurface(v);
            else if (v.Step == Lesson.Gallery) Seat(v);
            else if (InPool(v) && CanRetry(v)) ResetParticipant(v);
            else if (CanRetry(v)) ResetTrial(v, "已返回起点", "");
        }
        switch (v.Step)
        {
            case Lesson.Surface:
                Explore(v, refresh);
                return;
            case Lesson.Arriving:
                Seat(v);
                break;
            case Lesson.Gallery:
                ObserveGallery(v);
                break;
            case Lesson.Pair:
                ObservePair(v, refresh);
                return;
            case Lesson.Preparing:
                StartPractice(v);
                return;
            case Lesson.Sandbox:
            case Lesson.Defend:
                ObservePool(v, refresh);
                return;
            case Lesson.Finish:
                UpdateInvitation(v);
                if (Now < v.Deadline) break;
                Release(v, true);
                player.SendBroadcast(v.PracticeOnly ? "SCP-953 练习完成  ·  已返回人机战斗" : "15.0 导览完成  ·  已返回人机战斗  ·  输入 .tour 重温", 5);
                return;
            default:
                if (player.RoleBase is not Scp953Role fox) { Release(v, false); return; }
                Practice(v, fox);
                break;
        }
        // A pedestal can be selected on a HUD refresh tick. Preparing only
        // lasts until the new floor has had a physics step.
        if (refresh && v.Step != Lesson.Preparing && Owns(v.Hub)) Guide(v);
    }

    private void Guide(Visitor v)
    {
        Player p = v.Player;
        if (v.Step == Lesson.Finish)
        {
            Show(v, "操作练习完成", "<color=#89CFFF>↑ 起点左侧蓝色箭头  ·  .tour explore 返回地表飞行</color>",
                $"{Mathf.CeilToInt(v.Deadline - Now)} 秒后自动返回本服人机战斗");
            return;
        }
        var fox = p.RoleBase as Scp953Role;
        bool revealed = fox?.FullyRevealed == true;
        bool hunting = fox != null && Hunting(fox);
        string title = v.LastTrial ? "最后一名警卫" : "SCP-953";
        string control = hunting ? "按 C 退出狐狩" : "按住 R 重新伪装";
        string huntKey = fox != null && fox.SubroutineModule.TryGetSubroutine<Scp953FoxHuntAbility>(out var hunt)
            && !hunt.Cooldown.IsReady ? $"狐狩将在 {Mathf.CeilToInt(hunt.Cooldown.Remaining)} 秒后可用" : "面向警卫，按 C 进入狐狩";
        string charge = "按住右键蓄力，准星对准警卫，按左键扑袭";
        var (heading, prompt) = v.Step switch
        {
            Lesson.Gallery => ("SCP-953 展厅  /  台上是演示假人", "<color=#FFCA62>金色 扮演 953</color>　<color=#FF8983>红色 对抗 953</color>　<color=#82F8EF>青色 单人教学</color>"),
            Lesson.Mask => ("多形态  /  人类伪装", hunting ? "按 C 退出狐狩" : "按 Z 打开伪装菜单，在人类伪装中选择科学家"),
            Lesson.Mimic => ("模仿使用物品  /  不会回血", p.CurrentItem?.Serial != v.KitSerial ? "按 Tab 选择急救包" :
                p.CurrentItem.Base is InventorySystem.Items.Usables.UsableItem { IsUsing: true }
                    ? "等包扎动作结束  ·  右键可取消" : "按左键模仿包扎，等动作结束"),
            Lesson.Bewitch => ("群体魅惑  /  至少需要 75% 妖力", revealed ? (hunting ? control : "按 Z 重新选择科学家") :
                fox != null && fox.SubroutineModule.TryGetSubroutine<Scp953BewitchAbility>(out var spell) && !spell.Cooldown.IsReady
                    ? $"魅惑将在 {Mathf.CeilToInt(spell.Cooldown.Remaining)} 秒后可用" :
                NearColleague(v)
                    ? "按住 F，一次诅咒三名科学家" : "走到中间的科学家面前  ·  距离缩短到 3 米以内"),
            Lesson.Slash => ("已诅咒 3/3  /  爪击伤害提高", hunting ? "按 C 退出狐狩" : "靠近任意一名带轮廓的科学家，按左键爪击"),
            Lesson.Conceal => ("重新伪装", control),
            Lesson.Reveal => ("显形  /  至少需要 50% 妖力", "按住 R 显形，保持与警卫的距离"),
            Lesson.Hunt => ("狐狩  /  诅咒视线内的人类", !revealed ? "按住 R 显形" : hunting ? "按 C 退出狐狩，面向警卫再试" : huntKey),
            Lesson.Pounce => (title + "  /  扑袭", charge),
            Lesson.Drag => ("擒抱  /  拖过橙线再选择", $"按住 W 拖走警卫  ·  前进 {Mathf.Max(0, Mathf.CeilToInt(v.Line - p.Position.z))} 米  ·  {Seconds(v)} 秒"),
            Lesson.Steal => ("擒抱  /  " + Seconds(v) + " 秒", v.LastTrial ? "按左键击杀，恢复妖力和休谟护盾" : "按右键伪装成这名警卫"),
            Lesson.Final => (title + "  /  擒抱后选择击杀", !revealed ? "按住 R 显形" : !hunting ? huntKey : "按 C 退出狐狩，面向警卫再试"),
            _ => throw new InvalidOperationException("Unknown tour lesson.")
        };
        if (Now < v.FeedbackUntil) heading = v.Feedback;
        string footer = $"15.0  ·  {(v.LastTrial ? "实战" : v.Step <= Lesson.Conceal ? "潜伏" : "追猎")}  ·  .tour retry 重试  ·  .tour skip 跳过";
        if (v.Step == Lesson.Gallery) footer = v.PairUntil > Now
            ? $"等待真人搭档 {Mathf.CeilToInt(v.PairUntil - Now)} 秒  ·  .tour pair 取消  ·  也可直接选择台座"
            : "按住 E 选择台座  ·  .tour pair 双人试音  ·  .tour skip 人机战斗";
        else footer = "目标均为训练假人  ·  " + footer;
        if (v.Step is Lesson.Mask or Lesson.Mimic or Lesson.Bewitch)
            footer = "练习中自动补充妖力  ·  对局中伪装后靠近人类可加快恢复\n" + footer;
        if (v.Deadline - Now < 45) footer = $"剩余 {Mathf.CeilToInt(v.Deadline - Now)} 秒  ·  " + footer;
        Show(v, heading, prompt, footer);
    }

    private static int Seconds(Visitor v) => Mathf.Max(0, Mathf.CeilToInt(v.CaughtAt + 6 - Now));

    private void Show(Visitor visitor, string title, string prompt, string footer = ".tour skip 跳过")
    {
        if (visitor.Step is not (Lesson.Finish or Lesson.Surface) && Owns(visitor.Hub))
            footer += visitor.ExploreRequested ? "\n擒抱结束后返回地表" :
                visitor.Step == Lesson.Gallery
                    ? "\n<color=#89CFFF>↑ 返回地表飞行  ·  对准中央蓝色箭头按住 E  或输入 .tour explore</color>"
                    : "\n<color=#89CFFF>↑ .tour explore 返回地表飞行</color>";
        string text = $"<color=#87F3E0><b>{title}</b></color>\n{prompt}\n<size=18><color=#D8E1EC>{footer}</color></size>";
        int y = visitor.Step <= Lesson.Gallery || InPool(visitor) || visitor.Step is Lesson.Pair or Lesson.Finish ? 140 : 315;
        hints.Show(visitor.Player, new HintRequest(Tag, text, 1.5f, 0, y, 26));
    }
}
