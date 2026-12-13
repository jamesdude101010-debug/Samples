using System.Runtime.InteropServices;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Worker;

/// <summary>
/// Windows only. Asks the operating system which job object this process is in and what it limits. The host assigns the worker
/// to the job after the process exists, so the worker proves the limits are really in place before it will touch any document.
/// </summary>
internal static partial class JobVerifier
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryInformationJobObject(nint job, int infoClass, void* info, int length, out int returned);

    public readonly record struct Snapshot(bool InJob, long ProcessMemoryLimit, long PeakProcessMemory, uint LimitFlags, int ActiveProcessLimit, int ActiveProcesses);

    /// <summary>A null job handle means "the job this process belongs to". Fails if the process is in no job.</summary>
    public static unsafe Snapshot Query()
    {
        if (!OperatingSystem.IsWindows()) return default;
        var ext = new JobObjectLayout.Extended();
        if (!QueryInformationJobObject(0, JobObjectLayout.ExtendedLimitInformation, &ext, sizeof(JobObjectLayout.Extended), out _)) return default;
        var acct = new JobObjectLayout.Accounting();
        var active = QueryInformationJobObject(0, JobObjectLayout.BasicAccountingInformation, &acct, sizeof(JobObjectLayout.Accounting), out _) ? (int)acct.ActiveProcesses : -1;
        return new Snapshot(true, (long)ext.ProcessMemory, (long)ext.PeakProcess, ext.Basic.LimitFlags, (int)ext.Basic.ActiveProcessLimit, active);
    }

    /// <summary>True only when the process is in a job whose limits are exactly what the host promised.</summary>
    public static bool Verify(long requiredMemoryBytes)
    {
        var s = Query();
        return s.InJob
            && (s.LimitFlags & JobObjectLayout.RequiredFlags) == JobObjectLayout.RequiredFlags
            && s.ProcessMemoryLimit == requiredMemoryBytes
            && s.ActiveProcessLimit == 1;
    }
}
