using PocketPDF.Core.Settings;

namespace PocketPDF.Tests;

/// <summary>
/// Coverage for Phase 1.1 fixes that were checked only by reading the code. The rule behind each fix is tested here;
/// the WPF wiring that calls it is not.
/// </summary>
public sealed class CoverageTests : IDisposable
{
    private readonly TempFolder _temp = new();
    public void Dispose() => _temp.Dispose();

    private async Task<Session> Launch()
    {
        var session = new Session(Path.Combine(_temp.Root, "data"));
        await session.Started;
        return session;
    }

    [Test] public async Task B05_resizing_one_panel_keeps_the_other_width()
    {
        var s = await Launch();
        s.Main.SetPanelWidths(300, 400);
        s.Main.ResizePanel(leftSide: true, 250);
        Check.Equal((250d, 400d), (s.Main.SidebarWidth, s.Main.RightPanelWidth));
        s.Main.ResizePanel(leftSide: false, 350);
        Check.Equal((250d, 350d), (s.Main.SidebarWidth, s.Main.RightPanelWidth));
        s.Main.SwapSidebarCommand.Execute(null);   // the sidebar is now on the right
        s.Main.ResizePanel(leftSide: true, 300);
        Check.Equal((250d, 300d), (s.Main.SidebarWidth, s.Main.RightPanelWidth));
        s.Main.ResizePanel(leftSide: false, 200);
        Check.Equal((200d, 300d), (s.Main.SidebarWidth, s.Main.RightPanelWidth));
    }

    [Test] public void B07_minimizing_does_not_forget_maximized()
    {
        var memory = new MaximizedMemory();
        memory.Observe(isMinimized: false, isMaximized: true);
        memory.Observe(isMinimized: true, isMaximized: false);
        Check.True(memory.WasMaximized);
        memory.Observe(isMinimized: false, isMaximized: false);
        memory.Observe(isMinimized: true, isMaximized: false);
        Check.True(!memory.WasMaximized);
    }

    [Test] public async Task B10_an_outdated_missing_file_check_stops()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("a.pdf"), _temp.File("b.pdf"), _temp.File("c.pdf")]);
        await s.Main.MissingFileCheck;
        using var release = new ManualResetEventSlim();
        var calls = 0;
        s.Main.FileExists = _ => { Interlocked.Increment(ref calls); release.Wait(TimeSpan.FromSeconds(10)); return true; };
        s.Main.RecentItems[0].TogglePinCommand.Execute(null);   // first check starts and blocks on its first file
        var first = s.Main.MissingFileCheck;
        for (var i = 0; i < 500 && Volatile.Read(ref calls) == 0; i++) await Task.Delay(10);
        s.Main.RecentItems[0].TogglePinCommand.Execute(null);   // a second check replaces it
        var second = s.Main.MissingFileCheck;
        release.Set();
        await Task.WhenAll(first, second);
        Check.Equal(4, calls);   // 1 from the outdated check and 3 from the current one, not 6
    }

    [Test] public void B14_theme_is_reloaded_only_when_needed()
    {
        Check.True(ThemeRules.NeedsReload(null, ThemeVariant.Light));
        Check.True(!ThemeRules.NeedsReload(ThemeVariant.Dark, ThemeVariant.Dark));
        Check.True(ThemeRules.NeedsReload(ThemeVariant.Dark, ThemeVariant.Light));
        Check.True(ThemeRules.NeedsReload(ThemeVariant.HighContrast, ThemeVariant.HighContrast));
    }

    [Test] public void Theme_resolution_honours_preference_system_and_high_contrast()
    {
        Check.Equal(ThemeVariant.Light, ThemeRules.Resolve(ThemePreference.Light, systemIsDark: true, highContrast: false));
        Check.Equal(ThemeVariant.Dark, ThemeRules.Resolve(ThemePreference.Dark, false, false));
        Check.Equal(ThemeVariant.Dark, ThemeRules.Resolve(ThemePreference.System, true, false));
        Check.Equal(ThemeVariant.Light, ThemeRules.Resolve(ThemePreference.System, false, false));
        Check.Equal(ThemeVariant.HighContrast, ThemeRules.Resolve(ThemePreference.Dark, true, true));
    }
}
