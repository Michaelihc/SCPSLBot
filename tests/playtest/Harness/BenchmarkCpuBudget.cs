using Microsoft.Win32.SafeHandles;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SCPSLBot.PlaytestScenarios.Harness;

// Only the isolated dedicated server joins this job. A later scenario can reuse
// the same job, since Windows keeps a process associated until it exits.
internal sealed class BenchmarkCpuBudget : IDisposable
{
    private const int CpuRateControlInformation = 15;
    private const uint EnabledHardCap = 0x1 | 0x4;
    private static readonly string JobName = $"SCPSLBot-Playtest-{Guid.NewGuid():N}";
    private readonly SafeFileHandle job;
    private readonly int rate;

    private BenchmarkCpuBudget(SafeFileHandle job, int rate)
    {
        this.job = job;
        this.rate = rate;
    }

    public static BenchmarkCpuBudget? Apply(Process server, int rate)
    {
        if (rate == 0)
            return null;
        if (rate < 1 || rate > 10000)
            throw new ArgumentOutOfRangeException(nameof(rate));
        var job = CreateJobObjectW(IntPtr.Zero, JobName);
        try
        {
            if (job.IsInvalid || !IsProcessInJob(server.Handle, job, out bool assigned)
                || (!assigned && !AssignProcessToJobObject(job, server.Handle)))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot assign the benchmark server to its private CPU job");
            SetRate(job, EnabledHardCap, rate);
            return new BenchmarkCpuBudget(job, rate);
        }
        catch
        {
            job.Dispose();
            throw;
        }
    }

    public bool IsEnforced(Process server) =>
        IsProcessInJob(server.Handle, job, out bool assigned) && assigned
        && QueryInformationJobObject(job, CpuRateControlInformation, out var policy, Marshal.SizeOf<CpuPolicy>(), IntPtr.Zero)
        && policy.Flags == EnabledHardCap && policy.Rate == rate;

    public void Dispose()
    {
        try { SetRate(job, 0, 0); }
        finally { job.Dispose(); }
    }

    private static void SetRate(SafeFileHandle job, uint flags, int rate)
    {
        var policy = new CpuPolicy { Flags = flags, Rate = rate };
        if (!SetInformationJobObject(job, CpuRateControlInformation, ref policy, Marshal.SizeOf<CpuPolicy>()))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot set the benchmark job CPU policy");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CpuPolicy
    {
        public uint Flags;
        public int Rate;
    }

    [DllImport("kernel32", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, string name);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool IsProcessInJob(IntPtr process, SafeFileHandle job, out bool assigned);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int infoClass, ref CpuPolicy policy, int length);
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool QueryInformationJobObject(SafeFileHandle job, int infoClass, out CpuPolicy policy, int length, IntPtr returnedLength);
}
