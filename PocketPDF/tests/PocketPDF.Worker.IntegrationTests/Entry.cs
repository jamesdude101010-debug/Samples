using PocketPDF.Tests;

namespace PocketPDF.Worker.IntegrationTests;

/// <summary>
/// These tests need a real PDFium library, which is not in the repository (see docs/PDFIUM_PROVENANCE.md).
/// Without POCKETPDF_PDFIUM_PATH the run reports BLOCKED and exits with 3. It never reports a pass it did not earn.
/// </summary>
public static class Entry
{
    public static Task<int> Main(string[] args)
    {
        if (OperatingSystem.IsWindows() && args.Length == 2 && args[0] == KillOnCloseHarness.Argument) return Task.FromResult(KillOnCloseHarness.Run(args[1]));
        var path = Environment.GetEnvironmentVariable(NativeTests.EnvVar);
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            Console.WriteLine($"BLOCKED: set {NativeTests.EnvVar} to the absolute path of the pinned PDFium library. No native test was run.");
            return Task.FromResult(3);
        }
        if (!OperatingSystem.IsWindows() && args.Length == 0)
        {
            // Not silently skipped: the count is printed and the verdict for these tests stays NOT RUN.
            var windowsOnly = typeof(WindowsOnlyTests).GetMethods().Count(m => m.GetCustomAttributes(typeof(TestAttribute), false).Length > 0);
            Console.WriteLine($"NOT RUN: {windowsOnly} Windows-only tests (class WindowsOnlyTests). They are excluded from the totals below.");
            args = ["NativeTests"];
        }
        return Runner.Main(args);
    }
}
