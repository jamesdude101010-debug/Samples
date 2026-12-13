using PocketPDF.Application;
using PocketPDF.Application.Diagnostics;
using PocketPDF.Core.Documents;

namespace PocketPDF.Tests;

/// <summary>
/// Regression tests for the Windows smoke failure "Real test PDFs: 8 of 10 opened as information tabs".
/// Cause: the in-app self-test pinned the fixture folder to exactly 9 files; Phase 2B Stage 1 added actions.pdf (10th), so the pin failed
/// although all 8 files that should open did open and both bad files were rejected by name. The self-test now compares file names with
/// tests/fixtures/pdf/manifest.json, and these tests run the same comparison (same source file) in the unit suite.
/// </summary>
public sealed class SmokeFixtureTests : IDisposable
{
    private readonly TempFolder _temp = new();
    public void Dispose() => _temp.Dispose();

    private static string Folder => Path.Combine(XamlContractTests.Root, "tests", "fixtures", "pdf");
    private static FixtureManifest Manifest => FixtureManifest.Load(Folder);
    private static string[] Pdfs => Directory.GetFiles(Folder, "*.pdf");
    private static Task<FileCheckResult> Inspect(string path) => new DocumentInspector(new FakeLog()).InspectAsync(path);

    [Test] public void S01_every_fixture_file_is_listed_in_the_manifest_and_every_listed_file_exists()
    {
        var problems = Manifest.Verify(Pdfs.Select(Path.GetFileName)!, Manifest.ExpectedOpen, string.Join(" ", Manifest.ExpectedRejected));
        Check.True(problems.Count == 0, string.Join(" | ", problems));
        Check.Equal(10, Manifest.Entries.Count);     // 8 open, 2 rejected: written out so a change here is deliberate
        Check.Equal(8, Manifest.ExpectedOpen.Count());
        Check.Equal(2, Manifest.ExpectedRejected.Count());
    }

    [Test] public void S02_the_old_pinned_count_would_have_failed_and_the_name_comparison_does_not_depend_on_the_total()
    {
        Check.True(Pdfs.Length != 9, "the folder has more than the 9 files the old self-test pinned");
        // A fixture added without a manifest entry is reported by name, not by a count.
        var withExtra = Manifest.Verify(Pdfs.Select(Path.GetFileName).Append("new-one.pdf")!, Manifest.ExpectedOpen, string.Join(" ", Manifest.ExpectedRejected));
        Check.True(withExtra.Any(p => p.Contains("new-one.pdf") && p.Contains("not in manifest.json")));
        // A file that should open but did not is reported by name even though the total matches (one wrong file swapped for a right one).
        var open = Manifest.ExpectedOpen.ToList();
        var swapped = open.Where(n => n != "actions.pdf").Append("corrupted-header.pdf");
        var wrong = Manifest.Verify(Pdfs.Select(Path.GetFileName)!, swapped, string.Join(" ", Manifest.ExpectedRejected));
        Check.True(wrong.Any(p => p.StartsWith("actions.pdf")) && wrong.Any(p => p.Contains("corrupted-header.pdf")));
        // A rejected file that is not named to the user is reported.
        Check.True(Manifest.Verify(Pdfs.Select(Path.GetFileName)!, Manifest.ExpectedOpen, "").Count == 2);
    }

    [Test] public async Task S03_each_fixture_has_exactly_the_manifest_result_and_a_useful_message_when_rejected()
    {
        foreach (var e in Manifest.Entries)
        {
            var path = Path.Combine(Folder, e.Name);
            var before = File.ReadAllBytes(path);
            var result = await Inspect(path);
            Check.Equal(e.Expect, result.Status.ToString(), e.Name);
            Check.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(path)), e.Name + " is never modified");
            if (!e.ShouldOpen) Check.True(result.Message.Contains("no PDF header") && !result.IsOk && result.Info is null, e.Name + ": " + result.Message);
            else Check.True(result.IsOk && result.Info!.FileName == e.Name && result.Info.SizeBytes == before.Length, e.Name);
        }
    }

    [Test] public async Task S04_the_whole_folder_opens_as_the_manifest_says_and_the_bad_files_do_not_disturb_the_others()
    {
        var s = new Session(Path.Combine(_temp.Root, "data"));
        await s.Started;
        // An already open document must be untouched by a batch that contains bad files.
        await s.Main.OpenPathsAsync([Path.Combine(Folder, "one-page.pdf")]);
        var first = s.Main.Tabs.Single();
        await s.Main.OpenPathsAsync(Pdfs);
        var names = s.Main.Tabs.Select(t => t.FileName).ToList();
        var problems = Manifest.Verify(Pdfs.Select(Path.GetFileName)!, names, s.Main.Notification);
        Check.True(problems.Count == 0, string.Join(" | ", problems));
        Check.Equal(8, s.Main.Tabs.Count);                       // the already open one was not duplicated or replaced
        Check.True(ReferenceEquals(first, s.Main.Tabs[0]));
        Check.Equal(8, s.Main.RecentItems.Count);                // rejected files do not enter the recent list
        Check.True(s.Main.RecentItems.All(r => !r.FullPath.EndsWith("corrupted-header.pdf") && !r.FullPath.EndsWith("renamed-image.pdf")));
        Check.True(s.Main.Notification!.Contains("no PDF header"));   // says why, not only which
    }

    [Test] public async Task S05_a_valid_pdf_with_unusual_structure_actions_and_encryption_opens_as_an_information_tab()
    {
        var s = new Session(Path.Combine(_temp.Root, "data"));
        await s.Started;
        await s.Main.OpenPathsAsync([Path.Combine(Folder, "actions.pdf"), Path.Combine(Folder, "password-protected.pdf"), Path.Combine(Folder, "large.pdf")]);
        Check.Equal(3, s.Main.Tabs.Count);
        Check.True(s.Main.Notification is null);
        // The valid-but-different files are accepted for the right reason: the header is valid. Phase 1 does not parse, so it cannot claim
        // anything else about them (documented limit; password handling and damage detection belong to the worker engine, see native tests).
        Check.Equal("1.7", (await Inspect(Path.Combine(Folder, "actions.pdf"))).Info!.HeaderVersion);
    }

    [Test] public async Task S06_empty_truncated_renamed_and_wrongly_named_files_get_the_right_status_and_message()
    {
        string Write(string name, byte[] bytes) { var p = _temp.File(name); File.WriteAllBytes(p, bytes); return p; }
        var empty = await Inspect(Write("empty.pdf", []));
        Check.Equal(FileCheckStatus.Empty, empty.Status); Check.True(empty.Message.Contains("empty"));
        var four = await Inspect(Write("four.pdf", "%PDF"u8.ToArray()));
        Check.Equal(FileCheckStatus.NotPdfContent, four.Status);                      // header cut inside the signature
        var headerOnly = await Inspect(Write("header-only.pdf", "%PDF-1.4\n"u8.ToArray()));
        Check.Equal(FileCheckStatus.Ok, headerOnly.Status);                           // valid header, nothing else: Phase 1 cannot know it is truncated
        var png = await Inspect(Write("picture.pdf", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0]));
        Check.Equal(FileCheckStatus.NotPdfContent, png.Status);
        var wrongName = await Inspect(Write("real-pdf.txt", File.ReadAllBytes(Path.Combine(Folder, "one-page.pdf"))));
        Check.Equal(FileCheckStatus.NotPdfExtension, wrongName.Status); Check.True(wrongName.Message.Contains(".pdf"));
        var folder = await Inspect(_temp.Root);
        Check.Equal(FileCheckStatus.IsFolder, folder.Status);
        Check.Equal(FileCheckStatus.NotFound, (await Inspect(Path.Combine(_temp.Root, "missing.pdf"))).Status);
    }

    // ---- build-fix regression tests: the production manifest-loading path and how the app uses it ----

    private string ManifestFolder(string? json)
    {
        var dir = Path.Combine(_temp.Root, "m" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        if (json is not null) File.WriteAllText(Path.Combine(dir, "manifest.json"), json);
        return dir;
    }

    private static T Thrown<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T e) { return e; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    [Test] public void S07_a_missing_or_malformed_manifest_fails_clearly_and_never_falls_back_to_a_count()
    {
        Check.True(Thrown<FileNotFoundException>(() => FixtureManifest.Load(ManifestFolder(null))).Message.Contains("manifest.json was not found"));
        foreach (var (json, reason) in new[]
        {
            ("{ not json", "malformed"),
            ("{}", "malformed"),                                                                                              // no "fixtures"
            ("{\"fixtures\":[]}", "lists no fixtures"),
            ("{\"fixtures\":[{\"name\":\"a.pdf\",\"kind\":\"x\"}]}", "malformed"),                                         // no "expect"
            ("{\"fixtures\":[{\"name\":\"a.pdf\",\"expect\":\"Maybe\",\"kind\":\"x\"}]}", "unknown expected result 'Maybe'"),
            ("{\"fixtures\":[{\"name\":\"a.pdf\",\"expect\":7,\"kind\":\"x\"}]}", "malformed"),                           // wrong JSON type
            ("{\"fixtures\":[{\"name\":\"a.pdf\",\"expect\":\"Ok\",\"kind\":\"x\"},{\"name\":\"A.PDF\",\"expect\":\"Ok\",\"kind\":\"x\"}]}", "listed twice"),
            ("{\"fixtures\":[{\"name\":\"\",\"expect\":\"Ok\",\"kind\":\"x\"}]}", "empty name"),
        })
            Check.True(Thrown<InvalidDataException>(() => FixtureManifest.Load(ManifestFolder(json))).Message.Contains(reason), json);
        // A good minimal manifest loads, so the failures above are about the content, not about the loader.
        var ok = FixtureManifest.Load(ManifestFolder("{\"fixtures\":[{\"name\":\"a.pdf\",\"expect\":\"Ok\",\"kind\":\"valid\"},{\"name\":\"b.pdf\",\"expect\":\"NotPdfContent\",\"kind\":\"damaged\"}]}"));
        Check.Equal(1, ok.ExpectedOpen.Count()); Check.Equal(1, ok.ExpectedRejected.Count());
    }

    [Test] public void S08_the_production_loader_reads_the_repository_manifest_and_detects_an_unlisted_fixture_in_a_real_folder()
    {
        // The real folder: loaded by the production class, nothing linked from the app or the test output.
        Check.Equal(10, FixtureManifest.Load(Folder).Entries.Count);
        // A copy of the folder with one extra, unlisted PDF: reported by name.
        var copy = Path.Combine(_temp.Root, "copy"); Directory.CreateDirectory(copy);
        foreach (var f in Directory.GetFiles(Folder, "manifest.json")) File.Copy(f, Path.Combine(copy, Path.GetFileName(f)));
        foreach (var name in FixtureManifest.Load(Folder).Entries.Select(e => e.Name)) File.WriteAllBytes(Path.Combine(copy, name), "%PDF-1.4\n"u8.ToArray());
        File.WriteAllBytes(Path.Combine(copy, "surprise.pdf"), "%PDF-1.4\n"u8.ToArray());
        var m = FixtureManifest.Load(copy);
        var problems = m.Verify(Directory.GetFiles(copy, "*.pdf").Select(Path.GetFileName)!, m.ExpectedOpen, string.Join(" ", m.ExpectedRejected));
        Check.True(problems.Count == 1 && problems[0].Contains("surprise.pdf") && problems[0].Contains("not in manifest.json"), string.Join(" | ", problems));
    }

    [Test] public void S09_the_app_uses_the_production_manifest_with_no_hard_coded_counts_and_no_dependency_on_tests()
    {
        var app = Path.Combine(XamlContractTests.Root, "src", "PocketPDF.App");
        var runner = File.ReadAllText(Path.Combine(app, "Diagnostics", "SelfTestRunner.cs"));
        Check.True(runner.Contains("using PocketPDF.Application.Diagnostics;") && runner.Contains("FixtureManifest.Load(options.FixtureFolder)"));
        Check.True(!System.Text.RegularExpressions.Regex.IsMatch(runner, @"files\.Length\s*==|Count\s*==\s*(8|9|10)\b.*Real test"), "no hard-coded fixture count in the self-test");
        // The manifest implementation is production code in the Application project, not in the app and not in tests.
        Check.True(File.Exists(Path.Combine(XamlContractTests.Root, "src", "PocketPDF.Application", "Diagnostics", "FixtureManifest.cs")));
        Check.True(!File.Exists(Path.Combine(app, "Diagnostics", "FixtureManifest.cs")));
        // The app project references no test project and links no outside source file.
        var csproj = File.ReadAllText(Path.Combine(app, "PocketPDF.App.csproj"));
        Check.True(!csproj.Contains("tests", StringComparison.OrdinalIgnoreCase) && !csproj.Contains("<Compile Include", StringComparison.Ordinal));
        var tests = File.ReadAllText(Path.Combine(XamlContractTests.Root, "tests", "PocketPDF.Tests", "PocketPDF.Tests.csproj"));
        Check.True(!tests.Contains("PocketPDF.App.csproj", StringComparison.Ordinal) && !tests.Contains("PocketPDF.App/", StringComparison.Ordinal), "the unit tests do not link or reference the WPF app");
    }

    [Test] public void S10_every_source_file_in_the_app_project_uses_the_apps_root_namespace()
    {
        // The app's RootNamespace is PocketPDF.Desktop (the csproj explains why). A file declaring PocketPDF.App.* compiles in a unit-test
        // project that links it but is not found by code in the app: exactly the defect that broke the Windows release build.
        var wrong = Directory.GetFiles(Path.Combine(XamlContractTests.Root, "src", "PocketPDF.App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllLines(f).Any(l => l.StartsWith("namespace ", StringComparison.Ordinal) && !l.StartsWith("namespace PocketPDF.Desktop", StringComparison.Ordinal)))
            .Select(Path.GetFileName).ToList();
        Check.True(wrong.Count == 0, "outside PocketPDF.Desktop: " + string.Join(", ", wrong));
    }
}
