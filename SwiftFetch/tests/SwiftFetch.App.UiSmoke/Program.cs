using System.IO;
using System.Runtime.InteropServices;
using SwiftFetch.App.UiSmoke;

namespace SwiftFetch.App.UiSmoke;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "ui-smoke-results", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(outDir);
        Console.WriteLine($"SwiftFetch UI smoke test — results in {outDir}");
        var report = new Report();
        var scenario = new Scenario(report, outDir);

        App.TestStartup = app => scenario.RunAsync(app);
        var application = new App();
        application.InitializeComponent();          // loads App.xaml (theme resources)
        int rc = application.Run();

        report.Write(outDir, $"{RuntimeInformation.OSDescription}; {RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"\n{report.Total - report.Failures}/{report.Total} checks passed. Report: {Path.Combine(outDir, "report.md")}");
        return report.Failures == 0 && rc == 0 ? 0 : 1;
    }
}
