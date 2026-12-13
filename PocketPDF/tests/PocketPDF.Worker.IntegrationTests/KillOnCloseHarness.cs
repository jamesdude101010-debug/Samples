using System.Diagnostics;
using PocketPDF.Core.Pdf;
using PocketPDF.Platform.Windows;

namespace PocketPDF.Worker.IntegrationTests;

/// <summary>
/// A separate process for the kill-on-close tests, so that killing "the host" does not kill the test runner. It starts a worker that
/// only waits (it never connects, so a broken pipe cannot end it), optionally puts it in the production job, prints the worker's pid,
/// and then waits to be killed. Run only by WindowsOnlyTests.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal static class KillOnCloseHarness
{
    public const string Argument = "--harness-kill-on-close";

    public static int Run(string mode)
    {
        var worker = Path.Combine(AppContext.BaseDirectory, "PocketPDF.Worker.exe");
        var info = new ProcessStartInfo(worker) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "--pipe", "pocketpdf-harness-" + Guid.NewGuid().ToString("N"), "--test-hooks", "--test-startup-hang" }) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("worker did not start");
        using var job = mode == "job" ? new WindowsWorkerLimiter().Apply(process, new WorkerLimits()) : null;   // the handle stays open until this process dies
        Console.WriteLine("WORKER " + process.Id);
        Console.Out.Flush();
        Thread.Sleep(Timeout.Infinite);
        return 0;
    }
}
