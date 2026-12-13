using PocketPDF.Application;
using PocketPDF.Core.Documents;
using PocketPDF.Core.Settings;
using PocketPDF.Storage;

namespace PocketPDF.Tests;

/// <summary>One test per Phase 1.1 bug that can be reproduced without Windows. IDs match BUG_REPORT.md.</summary>
public sealed class RegressionTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string Data => Path.Combine(_temp.Root, "data");
    public void Dispose() => _temp.Dispose();

    private async Task<Session> Launch(StubInspector? inspector = null)
    {
        var session = new Session(Data, inspector);
        await session.Started;
        return session;
    }

    [Test] public async Task B02_save_failure_message_survives_a_successful_open()
    {
        var s = await Launch();
        var a = _temp.File("a.pdf");
        // A folder where the recent list belongs makes saving it fail.
        Directory.CreateDirectory(Path.Combine(Data, "recent-files.json"));
        await s.Main.OpenPathsAsync([a]);
        Check.Equal(1, s.Main.Tabs.Count);
        Check.True(s.Main.Notification?.Contains("could not be saved") == true);
    }

    [Test] public async Task B03_changes_after_an_aborted_Windows_shutdown_are_still_saved()
    {
        var s = await Launch();
        s.Main.SettingsPage.IsStartupReopen = true;
        await s.Main.OpenPathsAsync([_temp.File("a.pdf")]);
        s.Main.EndSession(new WindowPlacement(1, 1, 1000, 700, false)); // Windows asks to end the session
        await s.Main.OpenPathsAsync([_temp.File("b.pdf")]);              // shutdown was cancelled; work continues
        s.Main.EndSession(new WindowPlacement(9, 9, 1100, 800, false));  // real close
        var r = await Launch();
        Check.Equal(2, r.Main.Tabs.Count);
        Check.Equal(9d, r.Settings.Current.Window!.Left);
    }

    [Test] public void B04_a_temporarily_locked_settings_file_is_not_treated_as_damaged()
    {
        var paths = new AppDataPaths(Data);
        var store = new JsonSettingsStore(paths, new FakeLog());
        store.Save(new AppSettings { Theme = ThemePreference.Light });
        store.Save(new AppSettings { Theme = ThemePreference.Dark }); // the backup now holds Light
        using (new FileStream(paths.SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var loaded = new JsonSettingsStore(paths, new FakeLog()).Load();
            Check.True(loaded.Warning is not null);
        }
        Check.Equal(0, Directory.GetFiles(Data, "*.corrupt-*").Length);
        Check.Equal(ThemePreference.Dark, new JsonSettingsStore(paths, new FakeLog()).Load().Value.Theme);
    }

    [Test] public async Task B08_home_panel_document_count_stays_current()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("a.pdf")]);
        s.Main.Navigate(PocketPDF.Core.Navigation.NavPageId.Home);
        s.Main.CloseAllCommand.Execute(null);
        Check.Equal("0", s.Main.ContextPanel.Rows.Single(r => r.Label == "Open documents").Value);
    }

    [Test] public async Task B13_one_failing_file_check_does_not_abandon_the_others()
    {
        var real = new DocumentInspector(new FakeLog());
        var s = await Launch(new StubInspector(p => p.EndsWith("boom.pdf") ? throw new InvalidOperationException("boom") : real.InspectAsync(p)));
        await s.Main.OpenPathsAsync([_temp.File("boom.pdf"), _temp.File("ok.pdf")]);
        Check.Equal(1, s.Main.Tabs.Count);
        Check.True(s.Main.Notification?.Contains("boom.pdf") == true);
    }
}
