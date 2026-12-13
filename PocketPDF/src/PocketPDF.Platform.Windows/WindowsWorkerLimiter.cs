using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Platform.Windows;

/// <summary>
/// Windows Job Object: per-process memory limit, kill-on-close (the worker dies with the host), at most one active process
/// (the worker cannot start child processes), and no crash dialog. This is a resource limit and crash-containment aid. It is NOT
/// an operating-system security sandbox: it does not restrict files, registry, network, handles or tokens.
///
/// Exposure window: <see cref="Process"/> cannot start a process suspended, so the worker's runtime starts before this class
/// assigns it to the job. That window is closed in a different way: the worker verifies its own job membership and limits with
/// the operating system before it will load PDFium or read any document (see PocketPDF.Worker.JobVerifier), and the host kills
/// the worker if that check fails. The window therefore exists, but no untrusted input reaches it.
/// Not executed on Windows yet (see docs/PHASE2B_STAGE1_VALIDATION_MATRIX.md).
/// </summary>
public sealed partial class WindowsWorkerLimiter : IWorkerProcessLimiter
{
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial nint CreateJobObjectW(nint attributes, nint name);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static unsafe partial int SetInformationJobObject(nint job, int infoClass, void* info, int length);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial int AssignProcessToJobObject(nint job, nint process);
    [LibraryImport("kernel32.dll")] private static partial int CloseHandle(nint handle);

    /// <summary>Job handles currently open. Tests use it to prove that a stopped worker releases its job.</summary>
    public static int OpenJobHandles => Volatile.Read(ref _openJobs);
    private static int _openJobs;

    /// <summary>Which step to make fail, for tests of the fail-closed paths. Internal: production code never sets it.</summary>
    internal enum Fault { None, Create, Configure, Assign }
    internal Fault FaultForTests { get; init; }

    private sealed class JobHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public JobHandle(nint h) : base(true) { SetHandle(h); if (h != 0) Interlocked.Increment(ref _openJobs); }
        protected override bool ReleaseHandle() { Interlocked.Decrement(ref _openJobs); return CloseHandle(handle) != 0; }
    }

    public unsafe IDisposable Apply(Process process, WorkerLimits limits)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Job objects exist only on Windows.");
        if (limits.MaxProcessMemoryBytes <= 0) throw new ArgumentException("A positive memory limit is required.");
        var job = new JobHandle(FaultForTests == Fault.Create ? 0 : CreateJobObjectW(0, 0));
        if (job.IsInvalid) { job.Dispose(); throw new Win32Exception(FaultForTests == Fault.Create ? 5 : Marshal.GetLastWin32Error(), "The job object could not be created."); }
        try
        {
            var info = new JobObjectLayout.Extended
            {
                Basic = new JobObjectLayout.Basic { LimitFlags = JobObjectLayout.RequiredFlags, ActiveProcessLimit = 1 },
                ProcessMemory = (nuint)limits.MaxProcessMemoryBytes,
            };
            if (FaultForTests == Fault.Configure || SetInformationJobObject(job.DangerousGetHandle(), JobObjectLayout.ExtendedLimitInformation, &info, sizeof(JobObjectLayout.Extended)) == 0)
                throw new Win32Exception(FaultForTests == Fault.Configure ? 5 : Marshal.GetLastWin32Error(), "The job object limits could not be set.");
            if (FaultForTests == Fault.Assign || AssignProcessToJobObject(job.DangerousGetHandle(), process.Handle) == 0)
                throw new Win32Exception(FaultForTests == Fault.Assign ? 5 : Marshal.GetLastWin32Error(), "The worker could not be assigned to the job object.");
        }
        catch { job.Dispose(); throw; }
        return job;
    }
}
