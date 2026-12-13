using PocketPDF.Application;
using PocketPDF.Core.Documents;
using PocketPDF.Core.Settings;
using PocketPDF.Storage;

namespace PocketPDF.Tests;

public sealed class ApplicationTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeLog _log = new();
    public void Dispose() => _temp.Dispose();

    private async Task<FileCheckStatus> Status(string path) => (await new DocumentInspector(_log).InspectAsync(path)).Status;

    [Test] public async Task Inspector_accepts_a_pdf_header_and_reports_facts()
    {
        var path = _temp.File("Report.PDF");
        var result = await new DocumentInspector(_log).InspectAsync(path);
        Check.True(result.IsOk);
        Check.Equal("1.7", result.Info!.HeaderVersion);
        Check.Equal("Report.PDF", result.Info.FileName);
        Check.Equal(new FileInfo(path).Length, result.Info.SizeBytes);
    }

    [Test] public async Task Inspector_rejects_bad_inputs()
    {
        Check.Equal(FileCheckStatus.InvalidPath, await Status(""));
        Check.Equal(FileCheckStatus.InvalidPath, await Status("relative.pdf"));
        Check.Equal(FileCheckStatus.NotFound, await Status(Path.Combine(_temp.Root, "none.pdf")));
        Check.Equal(FileCheckStatus.IsFolder, await Status(_temp.Root));
        Check.Equal(FileCheckStatus.NotPdfExtension, await Status(_temp.File("a.txt")));
        Check.Equal(FileCheckStatus.Empty, await Status(_temp.File("e.pdf", "")));
        Check.Equal(FileCheckStatus.NotPdfContent, await Status(_temp.File("f.pdf", "hello world")));
        Check.Equal(FileCheckStatus.NotPdfContent, await Status(_temp.File("t.pdf", "%PDF-")));
    }

    [Test] public async Task Inspector_does_not_change_or_lock_the_file()
    {
        var path = _temp.File("a.pdf");
        var before = (File.ReadAllText(path), File.GetLastWriteTimeUtc(path));
        await Status(path);
        Check.Equal(before, (File.ReadAllText(path), File.GetLastWriteTimeUtc(path)));
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    private (SettingsService, RecentFilesService) Services()
    {
        var paths = new AppDataPaths(_temp.Root);
        var settings = new SettingsService(new JsonSettingsStore(paths, _log), _log);
        settings.Load();
        var recent = new RecentFilesService(new JsonRecentFilesStore(paths, _log), settings, _log, new StepClock());
        recent.Load();
        return (settings, recent);
    }

    private sealed class StepClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now = _now.AddMinutes(1);
    }

    private static DocumentFileInfo Info(string name) =>
        new("/docs/" + name, name, 10, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, "1.7", false);

    [Test] public void Recents_are_newest_first_without_duplicates()
    {
        var (_, recent) = Services();
        recent.Record(Info("a.pdf")); recent.Record(Info("b.pdf")); recent.Record(Info("a.pdf"));
        Check.Equal("/docs/a.pdf,/docs/b.pdf", string.Join(",", recent.Files.Select(f => f.Path)));
    }

    [Test] public void Limit_trims_unpinned_but_keeps_pinned_even_at_zero()
    {
        var (settings, recent) = Services();
        for (var i = 0; i < 25; i++) recent.Record(Info($"{i}.pdf"));
        Check.Equal(20, recent.Files.Count);
        recent.SetPinned("/docs/10.pdf", true);
        settings.Update(s => s with { RecentFileLimit = 0 }); recent.ApplyLimit();
        Check.Equal("/docs/10.pdf", recent.Files.Single().Path);
        recent.Record(Info("new.pdf"));
        Check.Equal(1, recent.Files.Count);
    }

    [Test] public void Recents_persist_across_launches()
    {
        var (_, first) = Services();
        first.Record(Info("a.pdf")); first.SetPinned("/docs/a.pdf", true);
        var (_, second) = Services();
        Check.True(second.Files.Single().IsPinned);
    }

    [Test] public void Remove_and_clear_leave_no_copy_on_disk()
    {
        var (_, recent) = Services();
        recent.Record(Info("secretA.pdf")); recent.Record(Info("secretB.pdf")); recent.Record(Info("keep.pdf"));
        recent.Remove("/docs/secretA.pdf");
        foreach (var f in Directory.GetFiles(_temp.Root)) Check.True(!File.ReadAllText(f).Contains("secretA"));
        recent.Clear();
        foreach (var f in Directory.GetFiles(_temp.Root)) Check.True(!File.ReadAllText(f).Contains("secret"));
        Check.Equal(0, Services().Item2.Files.Count);
    }

    [Test] public void Settings_save_failure_is_reported_not_thrown()
    {
        var blocker = _temp.File("blocker", "x");
        var settings = new SettingsService(new JsonSettingsStore(new AppDataPaths(Path.Combine(blocker, "sub")), _log), _log);
        string? message = null;
        settings.SaveFailed += (_, m) => message = m;
        settings.Update(s => s with { Theme = ThemePreference.Dark });
        Check.True(message is not null);
        Check.Equal(ThemePreference.Dark, settings.Current.Theme);
    }
}
