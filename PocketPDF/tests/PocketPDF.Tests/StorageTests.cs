using PocketPDF.Core.Documents;
using PocketPDF.Core.Settings;
using PocketPDF.Storage;

namespace PocketPDF.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeLog _log = new();
    private AppDataPaths Paths => new(_temp.Root);
    private JsonSettingsStore Settings() => new(Paths, _log);
    public void Dispose() => _temp.Dispose();

    [Test] public void Settings_round_trip_all_fields()
    {
        var saved = new AppSettings
        {
            Theme = ThemePreference.Dark, StartupBehavior = StartupBehavior.ReopenLastDocuments, RecentFileLimit = 50,
            ShowSidebar = false, ShowRightPanel = false, SidebarOnRight = true, SidebarWidth = 300, RightPanelWidth = 400,
            Window = new WindowPlacement(10, 20, 1000, 700, true), LastOpenDocuments = ["/x/a.pdf"], RememberWindowLayout = true,
        };
        Settings().Save(saved);
        var loaded = Settings().Load();
        Check.Equal(null, loaded.Warning);
        Check.Equal(saved with { LastOpenDocuments = [] }, loaded.Value with { LastOpenDocuments = [] });
        Check.True(saved.LastOpenDocuments.SequenceEqual(loaded.Value.LastOpenDocuments));
    }

    [Test] public void Missing_files_give_defaults_without_warning()
    {
        var result = Settings().Load();
        Check.Equal(null, result.Warning);
        Check.Equal(ThemePreference.System, result.Value.Theme);
    }

    [Test] public void Damaged_file_restores_backup_and_keeps_evidence()
    {
        var store = Settings();
        store.Save(new AppSettings { Theme = ThemePreference.Dark });
        store.Save(new AppSettings { Theme = ThemePreference.Light });
        File.WriteAllText(Paths.SettingsFile, "{ not json");
        var result = Settings().Load();
        Check.Equal(ThemePreference.Dark, result.Value.Theme);
        Check.True(result.Warning is not null);
        Check.Equal(1, Directory.GetFiles(_temp.Root, "settings.json.corrupt-*").Length);
    }

    [Test] public void Damaged_file_without_backup_gives_defaults_and_warning()
    {
        File.WriteAllText(Paths.SettingsFile, "\0\0\0");
        var result = Settings().Load();
        Check.Equal(ThemePreference.System, result.Value.Theme);
        Check.True(result.Warning is not null);
    }

    [Test] public void Unknown_enum_value_does_not_discard_other_settings()
    {
        File.WriteAllText(Paths.SettingsFile, """{"Theme":"Sepia","StartupBehavior":7,"RecentFileLimit":50,"ShowSidebar":false}""");
        var result = Settings().Load();
        Check.Equal(ThemePreference.System, result.Value.Theme);
        Check.Equal(StartupBehavior.ShowLandingPage, result.Value.StartupBehavior);
        Check.Equal(50, result.Value.RecentFileLimit);
        Check.True(!result.Value.ShowSidebar);
    }

    [Test] public void Removed_document_paths_do_not_stay_in_backup()
    {
        var store = Settings();
        store.Save(new AppSettings { StartupBehavior = StartupBehavior.ReopenLastDocuments, LastOpenDocuments = ["/secret/name.pdf"] });
        store.Save(new AppSettings());
        foreach (var file in Directory.GetFiles(_temp.Root)) Check.True(!File.ReadAllText(file).Contains("secret"));
    }

    [Test] public void Recent_store_ignores_null_entries()
    {
        File.WriteAllText(Paths.RecentFilesFile, """[null,{"Path":""},{"Path":"/a.pdf","SizeBytes":1}]""");
        Check.Equal(1, new JsonRecentFilesStore(Paths, _log).Load().Value.Count);
    }

    [Test] public void Unwritable_location_throws_a_handled_exception_type()
    {
        var blocker = _temp.File("blocker", "x");
        var store = new JsonSettingsStore(new AppDataPaths(Path.Combine(blocker, "sub")), _log);
        try { store.Save(new AppSettings()); Check.True(false); }
        catch (Exception ex) { Check.True(ex is IOException or UnauthorizedAccessException); }
    }

    [Test] public void Portable_flag_selects_data_folder_beside_app()
    {
        _temp.File("portable.flag", "");
        var paths = AppDataPaths.Resolve(_temp.Root);
        Check.True(paths.IsPortable);
        Check.Equal(Path.Combine(_temp.Root, "Data"), paths.Root);
    }

    [Test] public void Log_redacts_paths()
    {
        string[] samples =
        [
            @"Could not find file 'C:\Users\Jane Doe\Tax Return.pdf'.",
            @"Access to the path 'C:\Users\O'Brien\secret plan.pdf' is denied.",
            @"failed for \\server\share\Jane\secret.pdf",
            @"open D:\Clients\Acme secret\a.pdf",
            "Could not find '/home/jane/secret.pdf'.",
            @"   at X.Y() in C:\src\secret\File.cs:line 4",
        ];
        foreach (var sample in samples)
        {
            var redacted = FileLog.Redact(sample);
            foreach (var leak in new[] { "Jane", "secret", "Brien", "Acme", "jane", "Tax" })
                Check.True(!redacted.Contains(leak), $"{sample} => {redacted}");
        }
        Check.Equal("Phase 1/2 and and/or stay", FileLog.Redact("Phase 1/2 and and/or stay"));
    }

    [Test] public void Log_writes_to_disk_redacted()
    {
        var log = new FileLog(Paths.LogFolder);
        log.Error("boom", new IOException(@"cannot read 'C:\private\x.pdf'"));
        var text = File.ReadAllText(Directory.GetFiles(Paths.LogFolder).Single());
        Check.True(text.Contains("boom") && !text.Contains("private"));
    }
}
