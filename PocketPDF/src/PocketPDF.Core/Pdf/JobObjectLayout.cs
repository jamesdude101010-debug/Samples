using System.Runtime.InteropServices;

namespace PocketPDF.Core.Pdf;

/// <summary>Windows job-object structure layouts and flag values, shared by the limiter (host side) and the verifier (worker side).</summary>
public static class JobObjectLayout
{
    public const uint ActiveProcessLimitFlag = 0x8, ProcessMemoryLimitFlag = 0x100, DieOnUnhandledExceptionFlag = 0x400, KillOnJobCloseFlag = 0x2000;
    public const uint RequiredFlags = ActiveProcessLimitFlag | ProcessMemoryLimitFlag | DieOnUnhandledExceptionFlag | KillOnJobCloseFlag;
    public const int BasicAccountingInformation = 1, ExtendedLimitInformation = 9;

    [StructLayout(LayoutKind.Sequential)]
    public struct Basic { public long PerProcessUserTime, PerJobUserTime; public uint LimitFlags; public nuint MinSet, MaxSet; public uint ActiveProcessLimit; public nuint Affinity; public uint Priority, Scheduling; }

    [StructLayout(LayoutKind.Sequential)]
    public struct IoCounters { public ulong A, B, C, D, E, F; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Extended { public Basic Basic; public IoCounters Io; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Accounting { public long TotalUserTime, TotalKernelTime, ThisPeriodUserTime, ThisPeriodKernelTime; public uint TotalPageFaults, TotalProcesses, ActiveProcesses, TotalTerminatedProcesses; }
}
