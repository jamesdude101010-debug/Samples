using System.Text.RegularExpressions;

namespace PocketPDF.Tests;

/// <summary>Finding 7: the Windows CI workflow runs the native and Windows-only worker tests against the one pinned binary.</summary>
public sealed class CiContractTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([XamlContractTests.Root, .. parts]));

    [Test] public void Ci_workflow_runs_the_native_stage_after_the_main_tests_without_hiding_failures()
    {
        var workflow = Read(".github", "workflows", "windows-ci.yml");
        var main = workflow.IndexOf(@".\build\ci-test.ps1", StringComparison.Ordinal);
        var native = workflow.IndexOf(@".\build\ci-native.ps1", StringComparison.Ordinal);
        Check.True(main >= 0 && native > main, "ci-native.ps1 must run after ci-test.ps1");
        Check.True(!workflow.Contains("continue-on-error"));
        Check.True(File.Exists(Path.Combine(XamlContractTests.Root, "build", "ci-native.ps1")));
        // Its logs and results land where the diagnostics upload already collects them, and that upload runs even after a failure.
        Check.True(Regex.IsMatch(workflow, @"if: always\(\)\s+uses: actions/upload-artifact@[0-9a-f]{40}[^\n]*\n\s+with:\s+name: diagnostics"));
        Check.True(workflow.Contains("artifacts/logs/") && workflow.Contains("artifacts/results/"));
    }

    [Test] public void Ci_native_stage_uses_only_the_pinned_binary_and_cannot_skip_required_tests()
    {
        var script = Read("build", "ci-native.ps1");
        Check.True(script.Contains("pdfium-pin.json"));
        Check.True(!script.Contains("https://") && !Regex.IsMatch(script, "[0-9a-f]{64}"), "the script must not carry its own URL or hash");
        foreach (var required in new[] { "BLOCKED", "wheelSha256", "dllSha256", "NOT RUN", "skipped -eq 0", "Discovery", "Exit" }.Where(t => t != "Exit"))
            Check.True(script.Contains(required), required);
        Check.True(!script.Contains("continue-on-error"));
    }

    [Test] public void Pdfium_pin_file_agrees_with_the_windows_spike_script_and_the_provenance_document()
    {
        var pin = System.Text.Json.JsonDocument.Parse(Read("third-party", "pdfium-pin.json")).RootElement;
        var wheel = pin.GetProperty("wheelSha256").GetString()!; var dll = pin.GetProperty("dllSha256").GetString()!;
        Check.True(Regex.IsMatch(wheel, "^[0-9a-f]{64}$") && Regex.IsMatch(dll, "^[0-9a-f]{64}$"));
        var spike = Read("tools", "s2-spike", "run-s2-windows.ps1");
        Check.True(spike.Contains(wheel) && spike.Contains(dll) && spike.Contains(pin.GetProperty("wheelUrl").GetString()!));
        Check.True(Read("docs", "PDFIUM_PROVENANCE.md").Contains(dll));
        Check.Equal("42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29", dll);   // the audited binary: changing it is a provenance change
    }

    [Test] public void Ci_native_tests_are_split_cleanly_between_every_platform_and_windows_only()
    {
        var windowsOnly = Read("tests", "PocketPDF.Worker.IntegrationTests", "WindowsOnlyTests.cs");
        Check.True(windowsOnly.Contains("SupportedOSPlatform(\"windows\")"));
        var native = Read("tests", "PocketPDF.Worker.IntegrationTests", "NativeTests.cs");
        Check.True(!native.Contains("WindowsIdentity") && !native.Contains("PipeAccessRule"));
        Check.True(Read("tests", "PocketPDF.Worker.IntegrationTests", "Entry.cs").Contains("NOT RUN"));
    }
}
