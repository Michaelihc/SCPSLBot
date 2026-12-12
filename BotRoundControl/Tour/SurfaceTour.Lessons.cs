#nullable enable
using System;
using System.Linq;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.PlayableScps.Scp953;
using SCPSLBot.Presentation;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace SCPSLBot.Warmup;

internal sealed partial class SurfaceTour
{
    private static readonly (string Clip, int Seconds)[] Lessons =
    {
        ("gateA", 15), ("cassie", 21), ("gateB", 12),
        ("fox", 15), ("essence", 14), ("reveal", 16),
        ("hunt", 16), ("pounce", 18), ("exit", 14)
    };

    private void Advance()
    {
        if (++step == Lessons.Length)
        {
            foreach (var visitor in group.Values.ToArray())
            {
                if (!visitor.Valid) { Release(visitor, false); continue; }
                Remember(visitor);
                Release(visitor, true);
                visitor.Player.SendBroadcast("15.0 导览结束 · 已返回热身 · 输入 .tour 重温", 5);
            }
            return;
        }
        var lesson = Lessons[step];
        Logger.Info($"[SurfaceTour] {lesson.Clip} · {group.Count} visitors");
        foreach (var visitor in group.Values.ToArray())
        {
            try
            {
                switch (step)
                {
                    case 0:
                        Assign(visitor, RoleTypeId.NtfPrivate);
                        TourRoute.Face(visitor.Player, route.GateA, route.GateA + Quaternion.Euler(0, 33, 0) * Vector3.forward);
                        break;
                    case 1:
                        TourRoute.Face(visitor.Player, route.Cassie, route.GateB);
                        break;
                    case 2:
                        TourRoute.Face(visitor.Player, route.GateB, route.GateB + Vector3.forward);
                        break;
                    case 3:
                        Vector3 lane = TourRoute.Lane(visitor.Lane);
                        if (!TourRoute.Supported(lane)) throw new InvalidOperationException("Practice lane unavailable.");
                        Assign(visitor, RoleTypeId.Scp953);
                        TourRoute.Face(visitor.Player, lane, lane + Vector3.forward);
                        break;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn("[SurfaceTour] " + ex.Message);
                Release(visitor, true);
            }
        }
        // Let the joining client settle and the native SCP-953 spawn line finish.
        float delay = step switch { 0 => 2.5f, 3 => 4f, _ => 0.35f };
        float duration = voice.Play(lesson.Clip, group.Values.Select(v => v.Player), delay);
        ends = Now + Mathf.Max(lesson.Seconds, duration + 1);
    }

    private void Assign(Visitor visitor, RoleTypeId role)
    {
        visitor.Assigning = role;
        try
        {
            var player = visitor.Player;
            player.SetRole(role, RoleChangeReason.RemoteAdmin, RoleIntro.Flags(RoleSpawnFlags.UseSpawnpoint, IntroIntent.Hidden));
            if (player.Role != role || !Owns(visitor.Hub)) throw new InvalidOperationException("Tour role rejected.");
            player.ClearInventory();
        }
        finally { visitor.Assigning = null; }
    }

    private void ObserveFox(Visitor visitor)
    {
        Player player = visitor.Player;
        if (player.RoleBase is not Scp953Role fox) { Release(visitor, false); return; }
        // The native starting disguise grants a loadout after the role change.
        // Remove it before revealing can scatter pickups across the practice court.
        if (!visitor.LoadoutCleared && fox.FullyDisguised)
        {
            player.ClearInventory();
            visitor.LoadoutCleared = true;
        }
        if (!TourRoute.Inside(player.Position))
        {
            Vector3 lane = TourRoute.Lane(visitor.Lane);
            TourRoute.Face(player, lane, lane + Vector3.forward);
        }
        if (visitor.Hub.playerStats.TryGetModule<EssenceStat>(out var essence)
            && (step <= 5 || essence.CurValue < 60)) essence.CurValue = essence.MaxValue;
        visitor.Pounced |= fox.SubroutineModule.TryGetSubroutine<Scp953PounceAbility>(out var leap)
            && leap.State is Scp953PounceState.Triggered or Scp953PounceState.LandMiss or Scp953PounceState.LandHitRegular;
    }

    private void Guide(Visitor visitor)
    {
        Player player = visitor.Player;
        var fox = player.RoleBase as Scp953Role;
        bool revealed = fox?.FullyRevealed == true;
        bool hunting = fox != null && fox.SubroutineModule.TryGetSubroutine<Scp953FoxHuntAbility>(out var hunt)
            && hunt.IsHunting.FullyTrue;
        var (title, prompt) = step switch
        {
            0 => ("A 门  /  客梯", "上台阶，前往广播室卷帘门  ·  " + TourRoute.Directions(player, route.Cassie)),
            1 => ("广播室  /  桥上是核弹启动台，桥下是深坑", "沿雪地绕到 B 门  ·  " + TourRoute.Directions(player, route.GateB)),
            2 => ("B 门  /  仓库与斜行货梯", "集合时说清门名  ·  下一站进入独立练习场"),
            3 when ends - Now > 11 => ("SCP-953  /  寻找同伴", "留意 SCP 队友的轮廓  ·  队友也能认出伪装中的你"),
            3 => ("SCP-953  /  混入人群", "按 Z 选择伪装  ·  人形可模仿使用物品  ·  伪装时按 V 就近说话"),
            4 => ("妖力  /  练习时已补满", "开局等待后，伪装恢复至 50%  ·  靠近人类或受伤可积攒更多"),
            5 => ("显形  /  50% 妖力起", revealed ? "已显形  ·  左键爪击  ·  对受诅咒的目标伤害更高" :
                "长按 R 显形  ·  妖力超过 75% 时长按 F 魅惑并诅咒附近人类"),
            6 => ("狐狩  /  移速更快，妖力消耗更大", !revealed ? "先长按 R 显形" :
                hunting ? "已进入狐狩  ·  视野内的近处人类会被诅咒，此时无法爪击" : "按一下 C 进入狐狩"),
            7 => ("扑袭  /  瞄准橙色标线", visitor.Pounced ? "扑袭成功  ·  擒住受诅咒的目标后可夺取身份或恢复妖力与护盾" :
                !revealed ? "先长按 R 显形" : !hunting ? "按一下 C 进入狐狩" : "按住右键蓄力，再按左键扑出"),
            _ => ("重新伪装  /  妖力耗尽时自动伪装", hunting ? "按一下 C 退出狐狩" :
                revealed ? "长按 R 恢复上次伪装，或按 Z 选择新身份" : "已伪装  ·  与队友约定暗号，别只凭外观认人")
        };
        Show(visitor, title, prompt, $"{Mathf.CeilToInt(ends - Now)} 秒");
    }

    private void Show(Visitor visitor, string title, string prompt, string time = "")
    {
        string progress = time.Length == 0 ? "" : $"  ·  {step + 1}/{Lessons.Length}  ·  {time}";
        string text = $"<color=#87F3E0><b>{title}</b></color>\n{prompt}\n<size=18><color=#D8E1EC>15.0{progress}  ·  .tour skip 跳过</color></size>";
        hints.Show(visitor.Player, new HintRequest(Tag, text, 1.5f, 0, 315, 26));
    }
}
