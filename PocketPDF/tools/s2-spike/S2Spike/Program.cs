
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using S2Spike;

// Usage: S2Spike run <pdfium library> <repo fixtures dir> <spike fixtures dir> <output dir>
// "run" is the host; it starts child processes and never loads PDFium itself.
if (args is ["serve", var servedLibrary, var pipe]) { Native.Load(servedLibrary); WorkerProcess.Serve(pipe); return 0; }
if (args is ["probe" or "js" or "jsmatrix", var lib, var a1, var a2, var a3])
{
    Native.Load(lib);
    try
    {
        if (args[0] == "probe") Probe.Run(a1, a2, a3);
        else if (args[0] == "js") JavaScriptProbe.Run(Path.Combine(a2, "javascript.pdf"));
        else JavaScriptMatrix.Run(Path.Combine(a2, "javascript-triggers.pdf"));
    }
    catch (Exception e) { Report.Check("unhandled", false, e.ToString()); }
    Native.FPDF_DestroyLibrary();
    Report.Line($"\n{args[0]}: passed {Report.Passed}, failed {Report.Failed}, skipped {Report.Skipped}");
    Report.Save(Path.Combine(a3, args[0] + ".txt"));
    return Report.Failed == 0 ? 0 : 1;
}
if (args is not ["run", var library, var existing, var extra, var output]) { Console.Error.WriteLine("usage: run <pdfium> <fixtures> <spikeFixtures> <outDir>"); return 2; }

library = Path.GetFullPath(library);
Directory.CreateDirectory(output);
Report.Section("Environment");
Report.Line($"UTC {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
Report.Line($"OS {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}");
Report.Line($"logical CPUs {Environment.ProcessorCount}, memory available to runtime {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024.0 * 1024 * 1024):0.0} GiB");
Report.Line($"native library {Path.GetFileName(library)}, {new FileInfo(library).Length} bytes, SHA-256 {Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(library)))}");

const int failures = 0;
foreach (var mode in new[] { "probe", "js", "jsmatrix" })
{
    var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
    foreach (var arg in new[] { mode, library, existing, extra, output }) start.ArgumentList.Add(arg);
    using var child = System.Diagnostics.Process.Start(start)!;
    child.WaitForExit();
    Report.Check($"{mode} process finished without failures", child.ExitCode == 0, $"exit code {child.ExitCode}");
}
try { await WorkerTests.Run(library, existing, extra, output); }
catch (Exception e) { Report.Check("worker tests unhandled", false, e.ToString()); }
Report.Line($"\nhost + worker checks: passed {Report.Passed}, failed {Report.Failed}, skipped {Report.Skipped}");
Report.Save(Path.Combine(output, "worker.txt"));
return Report.Failed + failures == 0 ? 0 : 1;
