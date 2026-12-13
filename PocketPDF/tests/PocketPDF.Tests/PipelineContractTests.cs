using System.Text.RegularExpressions;
using System.Xml.Linq;
using PocketPDF.Core.Navigation;

namespace PocketPDF.Tests;

/// <summary>
/// Keeps the CI pipeline, the GUI smoke test and the build settings consistent with the source.
/// These are text checks. They do not run the pipeline or the GUI.
/// </summary>
public sealed class PipelineContractTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([XamlContractTests.Root, .. parts]));

    private static IEnumerable<string> SourceFiles(string pattern) =>
        new[] { "src", "tests" }.SelectMany(f => Directory.GetFiles(Path.Combine(XamlContractTests.Root, f), pattern, SearchOption.AllDirectories))
            .Where(p => !p.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"));

    [Test] public void Pipeline_gui_smoke_uses_automation_ids_that_exist()
    {
        var script = Read("build", "gui-smoke.ps1");
        var markup = string.Join("\n", SourceFiles("*.xaml").Select(File.ReadAllText));
        var wanted = Regex.Matches(script, "'((?:Nav_|Page_|Theme|Toolbar|HomeOpen|Recent|MainMenu)[A-Za-z_]*)'")
            .Select(m => m.Groups[1].Value).Where(id => !id.EndsWith('_')).Distinct().ToList();
        Check.True(wanted.Count >= 10, $"Only {wanted.Count} ids found in the script; the check may be broken");
        var missing = wanted.Where(id => !id.StartsWith("Nav_") && !markup.Contains($"AutomationProperties.AutomationId=\"{id}\"")).ToList();
        Check.True(missing.Count == 0, "Missing in XAML: " + string.Join(", ", missing));
        // Navigation ids come from one binding. The format must be quoted inside the markup extension.
        Check.True(markup.Contains("AutomationProperties.AutomationId=\"{Binding Id, StringFormat='Nav_{0}'}\""), "Nav binding");
        var list = Regex.Match(script, @"\$pages = (.+)").Groups[1].Value;
        var pages = Regex.Matches(list, "'([A-Za-z]+)'").Select(m => m.Groups[1].Value).Order().ToList();
        Check.Equal(string.Join(",", Enum.GetNames<NavPageId>().Order()), string.Join(",", pages));
    }

    [Test] public void Pipeline_warnings_stay_errors()
    {
        Check.Equal("true", XDocument.Parse(Read("Directory.Build.props")).Descendants("TreatWarningsAsErrors").Single().Value);
        var problems = new List<string>();
        foreach (var file in SourceFiles("*.csproj").Append(Path.Combine(XamlContractTests.Root, "Directory.Build.props")))
            foreach (var element in XDocument.Load(file).Descendants())
                if (element.Name.LocalName is "NoWarn" or "WarningsNotAsErrors" or "WarningLevel"
                    || element.Name.LocalName == "TreatWarningsAsErrors" && element.Value != "true")
                    problems.Add($"{Path.GetFileName(file)}: {element.Name.LocalName}");
        // Assembled from parts so this file does not match itself.
        var suppression = new Regex("#pragma\\s+warning\\s+" + "disable|Suppress" + "Message");
        problems.AddRange(SourceFiles("*.cs").Where(f => suppression.IsMatch(File.ReadAllText(f))).Select(f => Path.GetFileName(f)!));
        Check.True(problems.Count == 0, "Warning suppressions: " + string.Join(", ", problems));
    }

    [Test] public void Pipeline_manifest_version_matches_project_version()
    {
        var version = XDocument.Parse(Read("Directory.Build.props")).Descendants("VersionPrefix").Single().Value;
        var manifest = XDocument.Parse(Read("src", "PocketPDF.App", "app.manifest")).Root!
            .Elements().Single(e => e.Name.LocalName == "assemblyIdentity");
        Check.Equal(version + ".0", (string?)manifest.Attribute("version"));
    }

    [Test] public void Pipeline_workflow_runs_the_local_scripts_and_hides_no_failures()
    {
        var workflow = Read(".github", "workflows", "windows-ci.yml");
        foreach (var required in new[] { "push:", "pull_request:", "workflow_dispatch:", "runs-on: windows-latest" })
            Check.True(workflow.Contains(required), "Missing " + required);
        Check.True(!workflow.Contains("continue-on-error"), "continue-on-error is not allowed");
        var scripts = Regex.Matches(workflow, @"\.\\build\\([a-z0-9-]+\.ps1)").Select(m => m.Groups[1].Value).ToList();
        foreach (var script in new[] { "ci-build.ps1", "ci-test.ps1", "ci-smoke.ps1", "ci-package.ps1" })
            Check.True(scripts.Contains(script) && File.Exists(Path.Combine(XamlContractTests.Root, "build", script)), script);
        var actions = Regex.Matches(workflow, @"uses:\s+(\S+)").Select(m => m.Groups[1].Value).ToList();
        Check.True(actions.Count > 0 && actions.All(a => Regex.IsMatch(a, "@[0-9a-f]{40}$")), "Actions must be pinned to commits");
    }

    [Test] public void Pipeline_compiled_xaml_check_reads_resource_names_as_utf16()
    {
        // WPF stores compiled XAML under names such as "mainwindow.baml" in a .NET resource file.
        var stream = new MemoryStream();
        using (var writer = new System.Resources.ResourceWriter(stream))
        {
            writer.AddResource("mainwindow.baml", new byte[] { 1 });
            writer.Generate();
        }
        var bytes = stream.ToArray().AsSpan();
        Check.True(bytes.IndexOf(System.Text.Encoding.Unicode.GetBytes("mainwindow.baml")) >= 0, "UTF-16 name present");
        Check.True(bytes.IndexOf("mainwindow.baml"u8) < 0, "A one-byte text search cannot find the name");
        Check.True(Read("build", "ci-build.ps1").Contains("Test-ResourceNames"), "ci-build.ps1 must use the UTF-16 search");
    }

    [Test] public void Pipeline_gui_smoke_theme_pattern_matches_saved_settings()
    {
        using var temp = new TempFolder();
        var session = new Session(Path.Combine(temp.Root, "data"));
        session.Started.GetAwaiter().GetResult();
        session.Main.SettingsPage.IsThemeDark = true;
        var saved = File.ReadAllText(Path.Combine(temp.Root, "data", "settings.json"));
        var pattern = Regex.Match(Read("build", "gui-smoke.ps1"), @"-Raw\) -match '([^']+)'").Groups[1].Value;
        Check.True(pattern.Length > 0 && Regex.IsMatch(saved, pattern), "Pattern: " + pattern);
    }
}
