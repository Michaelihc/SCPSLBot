#nullable enable
using System;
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
        GateA, Cassie, GateB, Watch, Approach, Retreat, Mask, Bewitch, Slash, Conceal, Reveal, Hunt, Pounce, Drag, Steal, Final, Finish
    }

    private sealed partial class Visitor
    {
        internal Lesson Step;
        internal float Since, Deadline, VoiceEnds;
        internal bool Retry, LastTrial, PracticeOnly;
        internal bool StatueWarning;
        internal string Feedback = "";
        internal float FeedbackUntil;
    }

    private static void Enter(Visitor v, Lesson step, string? clip = null)
    {
        v.Step = step;
        v.Since = Now;
        Logger.Info($"[SurfaceTour] {step} lane={v.Lane} final={v.LastTrial}");
        float delay = step switch { Lesson.GateA => 2.5f, Lesson.Watch => 1.2f, Lesson.Mask => 1f, _ => 0.05f };
        string name = clip ?? (step == Lesson.GateA ? "gateA" : step == Lesson.GateB ? "gateB" : step.ToString().ToLowerInvariant());
        if (name.Length > 0) v.VoiceEnds = Now + v.Voice.Play(name, v.Player, delay);
    }

    private void Begin(Visitor v)
    {
        v.Deadline = Now + 420;
        Assign(v, RoleTypeId.NtfPrivate);
        TourRoute.Face(v.Player, v.Route.GateA, v.Route.GateA + Quaternion.Euler(0, 12, 0) * Vector3.forward);
        Enter(v, Lesson.GateA);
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

    private static bool CanRetry(Visitor v) => v.Step is not (Lesson.Drag or Lesson.Steal or Lesson.Finish)
        && Now - v.Since > 2 && !Scp953GrapplePhysicsSimulator.TryGetDraggedInstance(v.Hub, out _);

    private void Observe(Visitor v, bool refresh)
    {
        var player = v.Player;
        var route = v.Route;
        if (Now >= v.Deadline)
        {
            Release(v, true);
            player.SendBroadcast("练习时间已到。输入 .tour 重新参加。", 5);
            return;
        }
        if (v.PracticeOnly && v.Step < Lesson.Watch)
        {
            v.Step = Lesson.GateB;
            v.Retry = false;
        }
        if (v.Retry)
        {
            v.Retry = false;
            if (v.Step <= Lesson.GateB)
            {
                bool first = v.Step == Lesson.GateA;
                Vector3 point = first ? route.GateA : route.Cassie;
                TourRoute.Face(player, point, first ? point + Quaternion.Euler(0, 12, 0) * Vector3.forward : route.GateB);
                Enter(v, first ? Lesson.GateA : Lesson.Cassie);
            }
            else if (v.Step < Lesson.Mask) BeginObservation(v);
            else if (CanRetry(v)) ResetTrial(v, "已返回起点", "");
        }
        switch (v.Step)
        {
            case Lesson.GateA:
                if (Vector3.Distance(player.Position, route.Cassie) < 3.5f && Now >= v.VoiceEnds)
                    Enter(v, Lesson.Cassie);
                break;
            case Lesson.Cassie:
                if (Vector3.Distance(player.Position, route.GateB) < 5 && Now >= v.VoiceEnds)
                    Enter(v, Lesson.GateB);
                break;
            case Lesson.GateB:
                if (!v.PracticeOnly && Now < v.VoiceEnds) break;
                if (!TourRoute.Supported(route.Start)) throw new InvalidOperationException("Practice floor unavailable.");
                Assign(v, RoleTypeId.Scientist);
                BeginObservation(v);
                break;
            case Lesson.Watch:
            case Lesson.Approach:
            case Lesson.Retreat:
                ObserveDisguise(v);
                break;
            case Lesson.Finish:
                if (Now < v.VoiceEnds + 1) break;
                if (!v.PracticeOnly) Remember(v);
                Release(v, true);
                player.SendBroadcast(v.PracticeOnly ? "SCP-953 练习完成  ·  已返回热身" : "15.0 导览完成  ·  已返回热身  ·  输入 .tour 重温", 5);
                return;
            default:
                if (player.RoleBase is not Scp953Role fox) { Release(v, false); return; }
                Practice(v, fox);
                break;
        }
        if (refresh && Owns(v.Hub)) Guide(v);
    }

    private void Guide(Visitor v)
    {
        Player p = v.Player;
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
            Lesson.GateA => ("A 门  /  客梯", "从木箱左侧上台阶，靠近卷帘门  ·  " + TourRoute.Directions(p, v.Route.Cassie)),
            Lesson.Cassie => ("广播室  /  核弹启动台在桥上", v.Route.WarehouseDirections(p)),
            Lesson.GateB => ("B 门  /  斜行货梯", "已找到两座电梯的入口  ·  下一站  SCP-953"),
            Lesson.Watch => ("科学家视角  /  多形态", "看着青线上的 SCP-953，留意它的外形"),
            Lesson.Approach => ("科学家视角  /  伪装", "看着白大褂，走到护栏前"),
            Lesson.Retreat => ("科学家视角  /  显形", "退后！与 SCP-953 拉开至少 5 米的距离"),
            Lesson.Mask => ("多形态  /  混入研究团队", hunting ? "按 C 退出狐狩" : "按 Z 打开伪装菜单，在人类伪装中选择科学家"),
            Lesson.Bewitch => ("魅惑  /  妖力高于 75%", revealed ? (hunting ? control : "按 Z 重新选择科学家") :
                fox != null && fox.SubroutineModule.TryGetSubroutine<Scp953BewitchAbility>(out var spell) && !spell.Cooldown.IsReady
                    ? $"魅惑将在 {Mathf.CeilToInt(spell.Cooldown.Remaining)} 秒后可用" :
                NearColleague(v)
                    ? "按住 F 魅惑科学家" : "穿着白大褂走到科学家身边  ·  距离缩短到 3 米以内"),
            Lesson.Slash => ("诅咒  /  爪击伤害提高", hunting ? "按 C 退出狐狩" : "靠近带轮廓的科学家，按左键爪击"),
            Lesson.Conceal => ("重新伪装", control),
            Lesson.Reveal => ("显形  /  至少需要 50% 妖力", "按住 R 显形，保持与警卫的距离"),
            Lesson.Hunt => ("狐狩  /  诅咒视线内的人类", !revealed ? "按住 R 显形" : hunting ? "按 C 退出狐狩，面向警卫再试" : huntKey),
            Lesson.Pounce => (title + "  /  扑袭", charge),
            Lesson.Drag => ("擒抱  /  拖过橙线再选择", $"按住 W 拖走警卫  ·  前进 {Mathf.Max(0, Mathf.CeilToInt(v.Line - p.Position.z))} 米  ·  {Seconds(v)} 秒"),
            Lesson.Steal => ("擒抱  /  " + Seconds(v) + " 秒", v.LastTrial ? "按左键击杀，恢复妖力和休谟护盾" : "按右键伪装成这名警卫"),
            Lesson.Final => (title + "  /  擒抱后选择击杀", Now - v.Since < 6 ? "独自完成显形、狐狩和扑袭" :
                !revealed ? "按住 R 显形" : !hunting ? huntKey : "按 C 退出狐狩，面向警卫再试"),
            _ => ("练习完成", "您已掌握魅惑、爪击、擒抱和两种处决方式")
        };
        if (Now < v.FeedbackUntil) heading = v.Feedback;
        string footer = $"15.0  ·  {(v.Step <= Lesson.GateB ? "地表" : v.LastTrial ? "实战" : v.Step <= Lesson.Conceal ? "潜伏" : "追猎")}  ·  .tour retry 重试  ·  .tour skip 跳过";
        if (v.Deadline - Now < 45) footer = $"剩余 {Mathf.CeilToInt(v.Deadline - Now)} 秒  ·  " + footer;
        Show(v, heading, prompt, footer);
    }

    private static int Seconds(Visitor v) => Mathf.Max(0, Mathf.CeilToInt(v.CaughtAt + 6 - Now));

    private void Show(Visitor visitor, string title, string prompt, string footer = ".tour skip 跳过")
    {
        string text = $"<color=#87F3E0><b>{title}</b></color>\n{prompt}\n<size=18><color=#D8E1EC>{footer}</color></size>";
        hints.Show(visitor.Player, new HintRequest(Tag, text, 1.5f, 0, 315, 26));
    }
}
