using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Platform.Windows;

/// <summary>
/// Reads Windows job-object accounting from the host side, and creates a limit-free "monitor" job for tests.
/// Meaning of each value (JOBOBJECT_BASIC_ACCOUNTING_INFORMATION and JOBOBJECT_BASIC_PROCESS_ID_LIST):
///  - TotalProcesses: every process that was ever assigned to the job or created inside it, including ones that have since exited.
///    It only grows, so it also reveals a child that lived for a few milliseconds. A process refused by ActiveProcessLimit is not counted.
///  - ActiveProcesses: processes in the job right now.
///  - TerminatedProcesses: processes ended by the job (limit violation or TerminateJobObject), not ones that exited by themselves.
///  - ProcessIds: the identities of the active members, from JobObjectBasicProcessIdList.
/// Windows creates the console host (conhost.exe) for a console-subsystem process; if one is a member it appears here by id and name.
/// </summary>
public static partial class JobProbe
{
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial nint CreateJobObjectW(nint attributes, nint name);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial int AssignProcessToJobObject(nint job, nint process);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static unsafe partial int QueryInformationJobObject(nint job, int infoClass, void* info, int length, out int returned);
    [LibraryImport("kernel32.dll")] private static partial int CloseHandle(nint handle);

    private const int ProcessIdListClass = 3;

    public sealed class MonitorJob : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal MonitorJob(nint h) : base(true) => SetHandle(h);
        protected override bool ReleaseHandle() => CloseHandle(handle) != 0;
    }

    public readonly record struct Snapshot(int TotalProcesses, int ActiveProcesses, int TerminatedProcesses, int[] ProcessIds)
    {
        public override string ToString() => $"total={TotalProcesses} active={ActiveProcesses} terminated={TerminatedProcesses} members=[{string.Join(", ", ProcessIds.Select(Describe))}]";
    }

    /// <summary>A job with no limits at all: it only counts. Nothing in it is ever killed or refused.</summary>
    public static MonitorJob CreateMonitor()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var h = CreateJobObjectW(0, 0);
        if (h == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        return new MonitorJob(h);
    }

    public static void Assign(SafeHandle job, Process process)
    {
        if (AssignProcessToJobObject(job.DangerousGetHandle(), process.Handle) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public static unsafe Snapshot Query(SafeHandle job)
    {
        var h = job.DangerousGetHandle();
        var acct = new JobObjectLayout.Accounting();
        if (QueryInformationJobObject(h, JobObjectLayout.BasicAccountingInformation, &acct, sizeof(JobObjectLayout.Accounting), out _) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        const int capacity = 64;
        var buffer = stackalloc nuint[2 + capacity];   // two uints then the id array; sized for a pointer-wide array
        var bytes = sizeof(nuint) * (2 + capacity);
        if (QueryInformationJobObject(h, ProcessIdListClass, buffer, bytes, out _) == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        var listed = *(uint*)((byte*)buffer + 4);
        var ids = new int[Math.Min((int)listed, capacity)];
        var array = (nuint*)((byte*)buffer + 8);
        for (var i = 0; i < ids.Length; i++) ids[i] = (int)array[i];
        return new Snapshot((int)acct.TotalProcesses, (int)acct.ActiveProcesses, (int)acct.TotalTerminatedProcesses, ids);
    }

    private static string Describe(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return $"{pid}:{p.ProcessName}"; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return $"{pid}:(exited)"; }
    }
}
