using System.Diagnostics;
using PocketPDF.Application;
using PocketPDF.Core.Documents;

namespace PocketPDF.Tests;

/// <summary>
/// The real files in tests/fixtures/pdf, put through the Phase 1 open workflow. Phase 1 reads only the header,
/// so damaged or encrypted files with a valid header open as information tabs. That is a documented limit.
/// </summary>
public sealed class PdfFileTests : IDisposable
{
    private readonly TempFolder _temp = new();
    public void Dispose() => _temp.Dispose();

    private static readonly (string Name, FileCheckStatus Expected)[] Fixtures =
    [
        ("one-page.pdf", FileCheckStatus.Ok), ("multi-page.pdf", FileCheckStatus.Ok), ("text.pdf", FileCheckStatus.Ok),
        ("images.pdf", FileCheckStatus.Ok), ("large.pdf", FileCheckStatus.Ok), ("password-protected.pdf", FileCheckStatus.Ok),
        ("corrupted-truncated.pdf", FileCheckStatus.Ok), ("corrupted-header.pdf", FileCheckStatus.NotPdfContent),
        ("renamed-image.pdf", FileCheckStatus.NotPdfContent),
    ];

    private static string FixturePath(string name) => Path.Combine(XamlContractTests.Root, "tests", "fixtures", "pdf", name);

    [Test] public async Task Each_fixture_gets_the_expected_result_and_is_not_modified()
    {
        foreach (var (name, expected) in Fixtures)
        {
            var path = FixturePath(name);
            var before = File.ReadAllBytes(path);
            var result = await new DocumentInspector(new FakeLog()).InspectAsync(path);
            Check.Equal(expected, result.Status, name);
            Check.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(path)), name + " unchanged");
            if (result.IsOk) Check.Equal((long)before.Length, result.Info!.SizeBytes, name);
        }
    }

    [Test] public async Task Opening_all_fixtures_at_once_opens_the_good_ones_and_names_the_rejected()
    {
        var s = new Session(Path.Combine(_temp.Root, "data"));
        await s.Started;
        await s.Main.OpenPathsAsync([.. Fixtures.Select(f => FixturePath(f.Name))]);
        Check.Equal(7, s.Main.Tabs.Count);
        Check.Equal(7, s.Main.RecentItems.Count);
        Check.True(s.Main.Notification!.Contains("corrupted-header.pdf") && s.Main.Notification.Contains("renamed-image.pdf"));
        foreach (var tab in s.Main.Tabs.ToList())
        {
            tab.SelectCommand.Execute(null);
            Check.True(ReferenceEquals(tab, s.Main.CurrentContent) && tab.IsSelected, tab.FileName);
            Check.Equal(1, s.Main.Tabs.Count(t => t.IsSelected));
        }
        s.Main.CloseAllCommand.Execute(null);
        Check.Equal(0, s.Main.Tabs.Count);
    }

    [Test] public async Task A_64_MB_file_is_checked_without_reading_it_all()
    {
        var path = _temp.File("huge.pdf");
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write)) stream.SetLength(64L * 1024 * 1024);
        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        var watch = Stopwatch.StartNew();
        var result = await new DocumentInspector(new FakeLog()).InspectAsync(path);
        Check.True(result.IsOk);
        Check.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Check.True(GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore < 8 * 1024 * 1024);
    }
}
