using LabApi.Features.Wrappers;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using Mirror;
using PlayerRoles;
using PlayerRoles.FirstPersonControl;
using PlayerRoles.FirstPersonControl.NetworkMessages;
using PlaytestHarness.Core;
using SCPSLBot.PlaytestScenarios.Harness;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace SCPSLBot.PlaytestScenarios.Scenarios;

public class TickBudgetScenario : Scenario
{
    // Query the effective Windows mask throughout the run, including external affinity changes.
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetProcessAffinityMask(IntPtr process, out IntPtr processMask, out IntPtr systemMask);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetProcessAffinityMask(IntPtr process, IntPtr mask);

    public override string Name => "scpslbot-tick-budget";
    public override string Description => "Sustain 30 server ticks per second with the configured bot population on four cores.";
    public override FidelityRange Supported => FidelityRange.Only(Fidelity.Standard);
    public override bool IncludeInRunAll => false;
    public override float TimeoutSeconds => 150f;

    public override IEnumerator<float> Run(ScenarioContext ctx)
    {
        using Process server = Process.GetCurrentProcess();
        ctx.Require(GetProcessAffinityMask(server.Handle, out var originalAffinity, out _), "read Windows process affinity");
        long mask = ScpslBotPlaytestScenariosPlugin.BenchmarkAffinity;
        ctx.Require(mask > 0 && Convert.ToString(mask, 2).Count(bit => bit == '1') == 4
            && (originalAffinity.ToInt64() & mask) == mask, $"fixture mask 0x{mask:X} selects four available processors (0x{originalAffinity.ToInt64():X})");
        int expected = ScpslBotPlaytestScenariosPlugin.BenchmarkBots;
        ctx.Require(expected >= 2, "at least two round bots configured");
        yield return ctx.WaitUntil(() => NormalRoundWorld.Bots().Length == expected, 30f, $"{expected} native round bots exist");
        yield return ctx.EnsureRoundStarted();
        Player[] bots = NormalRoundWorld.Bots();
        yield return ctx.WaitUntil(() => bots.All(bot => bot.IsAlive), 10f, "all round bots spawned");
        ArrangeRoles(ctx, bots);
        ctx.Require(bots.Length == expected && bots.All(bot => bot.ReferenceHub.roleManager.CurrentRole is FpcStandardRoleBase),
            $"{expected} bots have native first-person roles");
        bool[] originalGodMode = bots.Select(bot => bot.IsGodModeEnabled).ToArray();
        int originalWorkers = JobsUtility.JobWorkerCount;
        try
        {
            using var cpuBudget = BenchmarkCpuBudget.Apply(server, mask, ScpslBotPlaytestScenariosPlugin.BenchmarkCpuRate);
            ctx.Require(SetProcessAffinityMask(server.Handle, new IntPtr(mask))
                && GetProcessAffinityMask(server.Handle, out var actual, out _) && actual.ToInt64() == mask,
                $"dedicated server affinity is 0x{mask:X}");
            JobsUtility.JobWorkerCount = Math.Min(originalWorkers, 3);
            ctx.Arrange("keep all autonomous opponents alive throughout the measurement", () =>
            {
                foreach (var bot in bots)
                    bot.IsGodModeEnabled = true;
            });
            ctx.Info($"BENCH_SETUP cap={Application.targetFrameRate} workers={JobsUtility.JobWorkerCount} mask=0x{mask:X} cpu_rate={ScpslBotPlaytestScenariosPlugin.BenchmarkCpuRate} roles={string.Join(",", bots.Select(bot => bot.Role))}");
            yield return ctx.Wait(8f);
            var previous = bots.Select(bot => bot.Position).ToArray();
            var moved = new bool[bots.Length];
            double lowestTps = double.MaxValue;
            var intervals = new List<long>(4096);
            DateTime startUtc = DateTime.UtcNow;
            var clock = Stopwatch.StartNew();
            long lastSample = 0;
            int firstFrame = Time.frameCount;
            for (int window = 0; window < 12; window++)
            {
                long start = lastSample;
                int frame = Time.frameCount;
                var cpu = server.TotalProcessorTime;
                // Unity clamps simulation delta time during a hitch. End the sample on
                // the first measured frame beyond the wall-clock deadline.
                do
                {
                    yield return ctx.WaitOneFrame();
                    long sample = clock.ElapsedTicks;
                    intervals.Add(sample - lastSample);
                    lastSample = sample;
                } while (lastSample - start < 5L * Stopwatch.Frequency);
                int ticks = Time.frameCount - frame;
                double seconds = (double)(lastSample - start) / Stopwatch.Frequency;
                double cpuMs = (server.TotalProcessorTime - cpu).TotalMilliseconds;
                double tps = ticks / seconds;
                lowestTps = Math.Min(lowestTps, tps);
                bool validMask = GetProcessAffinityMask(server.Handle, out actual, out _) && actual.ToInt64() == mask;
                bool validBudget = cpuBudget.IsEnforced(server);
                int alive = bots.Count(bot => bot.IsAlive);
                ctx.Require(validMask && validBudget && alive == expected,
                    $"window {window + 1} affinity=0x{actual.ToInt64():X}/0x{mask:X} job_enforced={validBudget} alive={alive}/{expected}");
                for (int i = 0; i < bots.Length; i++)
                {
                    var position = bots[i].Position;
                    moved[i] |= Vector3.Distance(position, previous[i]) >= 1f;
                    previous[i] = position;
                }
                ctx.Info($"BENCH_WINDOW n={window + 1} ticks={ticks} seconds={seconds:F3} tps={tps:F2} cpu_ms={cpuMs:F1} native={NativeCommandAdapter.RemoteAdmin("tps").Response}");
            }
            int measuredFrames = Time.frameCount - firstFrame;
            ctx.Require(intervals.Count == measuredFrames, $"captured one interval for each of {measuredFrames} server ticks");
            double overall = measuredFrames * (double)Stopwatch.Frequency / lastSample;
            ReportTickTimes(ctx, intervals, startUtc);
            int moving = moved.Count(value => value);
            ctx.Info($"BENCH_RESULT tps={overall:F2} lowest_window={lowestTps:F2} moved={moving}/{expected}");
            ctx.Require(moving >= Math.Ceiling(expected * 0.75), "at least three quarters of the bots travelled during the sample");
            ctx.Require(lowestTps >= 30, "every five-second window sustained 30 TPS");
            VerifyObserverCallbacks(ctx, bots);
        }
        finally
        {
            JobsUtility.JobWorkerCount = originalWorkers;
            bool restored = SetProcessAffinityMask(server.Handle, originalAffinity);
            for (int i = 0; i < bots.Length; i++)
                if (!bots[i].IsDestroyed)
                    bots[i].IsGodModeEnabled = originalGodMode[i];
            if (!restored)
                throw new InvalidOperationException("Could not restore dedicated server affinity");
        }
    }

    private static void ReportTickTimes(ScenarioContext ctx, List<long> intervals, DateTime startUtc)
    {
        // Write only after timing ends. Chronological deltas let readers recompute percentiles
        // or match an isolated stall to the server log without per-frame logging overhead.
        ctx.Info($"BENCH_CLOCK start_utc={startUtc:O} frequency={Stopwatch.Frequency}");
        const int chunkSize = 128;
        for (int offset = 0; offset < intervals.Count; offset += chunkSize)
        {
            var chunk = intervals.GetRange(offset, Math.Min(chunkSize, intervals.Count - offset));
            ctx.Info($"BENCH_INTERVALS offset={offset} deltas={string.Join(",", chunk)}");
        }

        intervals.Sort();
        int count = intervals.Count;
        int tailCount = (int)Math.Ceiling(count * 0.01);
        double msPerUnit = 1000.0 / Stopwatch.Frequency;
        double p99 = intervals[(int)Math.Ceiling(count * 0.99) - 1] * msPerUnit;
        double slowestMean = intervals.Skip(count - tailCount).Average() * msPerUnit;
        int hitches = intervals.Count(delta => delta * msPerUnit >= 100);
        ctx.Info($"BENCH_TAIL ticks={count} p99_ms={p99:F2} low_1pct_tps={1000.0 / slowestMean:F2} max_ms={intervals[count - 1] * msPerUnit:F2} at_least_100ms={hitches}");
    }

    protected virtual void ArrangeRoles(ScenarioContext ctx, Player[] bots)
    {
        // Keep SCP gameplay and visibility costs comparable between builds.
        var scps = bots.Where(bot => bot.Team == Team.SCPs).OrderBy(bot => bot.PlayerId).ToArray();
        for (int i = 0; i < scps.Length; i++)
        {
            var role = i % 2 == 0 ? RoleTypeId.Scp939 : RoleTypeId.Scp106;
            Issue2World.Command(ctx, $"forcerole {scps[i].PlayerId} {role}");
        }
    }

    // Attach each supported observer in turn, after timing ends. The native distributor
    // must immediately resume notifying it about the human bot's view of the other bots.
    private static void VerifyObserverCallbacks(ScenarioContext ctx, Player[] bots)
    {
        var receiver = (bots.FirstOrDefault(bot => bot.ReferenceHub.roleManager.CurrentRole is HumanRole) ?? bots[0]).ReferenceHub;
        var others = bots.Select(bot => bot.ReferenceHub).Where(hub => hub != receiver).ToArray();
        HashSet<ReferenceHub> seen = new();
        void OnVisibility(PlayerValidatedVisibilityEventArgs ev)
        {
            if (ev.Player.ReferenceHub == receiver)
                seen.Add(ev.Target.ReferenceHub);
        }
        RoleTypeId OnRole(ReferenceHub target, ReferenceHub observer, RoleTypeId role, NetworkWriter writer)
        {
            if (observer == receiver)
                seen.Add(target);
            return role;
        }

        var message = new FpcPositionMessage(receiver);
        using var writer = NetworkWriterPool.Get();
        message.Write(writer);
        ctx.Info($"BENCH_RECEIVER bytes={writer.Position}");
        PlayerEvents.ValidatedVisibility += OnVisibility;
        try
        {
            writer.Reset();
            message.Write(writer);
            ctx.Require(others.All(seen.Contains), "native visibility listener received all other bots");
        }
        finally { PlayerEvents.ValidatedVisibility -= OnVisibility; }

        seen.Clear();
        FpcServerPositionDistributor.RoleSyncEvent += OnRole;
        try
        {
            writer.Reset();
            message.Write(writer);
            ctx.Require(others.All(seen.Contains), "native role-sync listener received all other bots");
        }
        finally { FpcServerPositionDistributor.RoleSyncEvent -= OnRole; }
    }
}

public sealed class FirefightTickBudgetScenario : TickBudgetScenario
{
    public override string Name => "scpslbot-firefight-tick-budget";
    public override string Description => "Four-core tick budget during an autonomous NTF versus Chaos Surface firefight.";

    protected override void ArrangeRoles(ScenarioContext ctx, Player[] bots)
    {
        for (int i = 0; i < bots.Length; i++)
        {
            var role = i % 2 == 0 ? RoleTypeId.NtfPrivate : RoleTypeId.ChaosRifleman;
            Issue2World.Command(ctx, $"forcerole {bots[i].PlayerId} {role}");
        }
    }

    public override IEnumerator<float> Run(ScenarioContext ctx)
    {
        var shooters = new HashSet<int>();
        var reloaded = new HashSet<int>();
        var firedAfterReload = new HashSet<int>();
        int shots = 0;
        void OnShot(PlayerShotWeaponEventArgs ev)
        {
            if (!ev.Player.IsDummy)
                return;
            int id = ev.Player.PlayerId;
            shots++;
            shooters.Add(id);
            if (reloaded.Contains(id))
                firedAfterReload.Add(id);
        }
        void OnReload(PlayerReloadedWeaponEventArgs ev)
        {
            if (shooters.Contains(ev.Player.PlayerId))
                reloaded.Add(ev.Player.PlayerId);
        }
        PlayerEvents.ShotWeapon += OnShot;
        PlayerEvents.ReloadedWeapon += OnReload;
        try
        {
            using var workload = base.Run(ctx);
            while (workload.MoveNext())
                yield return workload.Current;
        }
        finally
        {
            PlayerEvents.ShotWeapon -= OnShot;
            PlayerEvents.ReloadedWeapon -= OnReload;
            ctx.Info($"BENCH_FIREFIGHT shots={shots} shooters={shooters.Count} resumed_after_reload={firedAfterReload.Count}");
        }
        ctx.Require(shooters.Count >= Math.Ceiling(ScpslBotPlaytestScenariosPlugin.BenchmarkBots * 0.5)
            && firedAfterReload.Count > 0, "at least half the bots fired and a shooter fired again after reloading");
    }
}
