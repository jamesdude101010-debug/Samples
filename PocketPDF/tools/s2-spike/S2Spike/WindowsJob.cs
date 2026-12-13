using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace S2Spike;

/// <summary>Resource limit only. A job object is not a security sandbox.</summary>
internal static partial class WindowsJob
{
    [StructLayout(LayoutKind.Sequential)] private struct Basic { public long PerProcessUserTime, PerJobUserTime; public uint LimitFlags; public nuint MinSet, MaxSet; public uint ActiveProcesses; public nuint Affinity; public uint Priority, Scheduling; }
    [StructLayout(LayoutKind.Sequential)] private struct IoCounters { public ulong A, B, C, D, E, F; }
    [StructLayout(LayoutKind.Sequential)] private struct Extended { public Basic Basic; public IoCounters Io; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob; }

    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial nint CreateJobObjectW(nint attributes, nint name);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial int SetInformationJobObject(nint job, int infoClass, in Extended info, int length);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial int AssignProcessToJobObject(nint job, nint process);
    [LibraryImport("kernel32.dll")] private static partial int CloseHandle(nint handle);

    private sealed class JobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public JobHandle(nint h) : base(true) => SetHandle(h);
        protected override bool ReleaseHandle() => CloseHandle(handle) != 0;
    }

    public static IDisposable Limit(Process process, long bytes)
    {
        var job = new JobHandle(CreateJobObjectW(0, 0));
        if (job.IsInvalid) throw new Win32Exception();
        // 0x100 = process memory limit, 0x2000 = kill on job close
        var info = new Extended { Basic = new Basic { LimitFlags = 0x100 | 0x2000 }, ProcessMemory = (nuint)bytes };
        if (SetInformationJobObject(job.DangerousGetHandle(), 9, in info, Marshal.SizeOf<Extended>()) == 0 || AssignProcessToJobObject(job.DangerousGetHandle(), process.Handle) == 0)
        { var error = new Win32Exception(); job.Dispose(); throw error; }
        return job;
    }
}
