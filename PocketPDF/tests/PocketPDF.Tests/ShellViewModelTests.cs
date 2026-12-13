using PocketPDF.Core.Navigation;
using PocketPDF.Core.Settings;
using PocketPDF.Presentation.Mvvm;
using PocketPDF.Presentation.ViewModels;

namespace PocketPDF.Tests;

public sealed class ShellViewModelTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string Data => Path.Combine(_temp.Root, "data");
    public void Dispose() => _temp.Dispose();

    private async Task<Session> Launch()
    {
        var session = new Session(Data);
        await session.Started;
        return session;
    }

    [Test] public async Task Every_navigation_entry_shows_its_page()
    {
        var s = await Launch();
        Check.Equal(13, s.Main.NavItems.Count);
        foreach (var item in s.Main.NavItems.Append(s.Main.SettingsNavItem))
        {
            item.Command.Execute(null);
            Check.Equal<NavPageId?>(item.Id, s.Main.CurrentPage);
            Check.Equal(item, s.Main.NavItems.Append(s.Main.SettingsNavItem).Single(i => i.IsSelected));
            if (item.IsLater) Check.Equal(item.Id, ((ToolPageViewModel)s.Main.CurrentContent).Tool.Id);
            Check.True(s.Main.ContextPanel.Title.Length > 0);
        }
    }

    [Test] public async Task Open_file_uses_picker_creates_tabs_and_records_recent()
    {
        var s = await Launch();
        s.Ui.NextPick = [_temp.File("a.pdf"), _temp.File("b.pdf")];
        await ((AsyncRelayCommand)s.Main.OpenFileCommand).ExecuteAsync();
        Check.Equal(2, s.Main.Tabs.Count);
        Check.Equal("b.pdf", s.Main.SelectedTab!.FileName);
        Check.True(ReferenceEquals(s.Main.CurrentContent, s.Main.SelectedTab));
        Check.Equal(2, s.Main.RecentItems.Count);
        Check.True(s.Main.NavItems.All(i => !i.IsSelected));
    }

    [Test] public async Task Cancelled_picker_changes_nothing()
    {
        var s = await Launch();
        await ((AsyncRelayCommand)s.Main.OpenFileCommand).ExecuteAsync();
        Check.Equal(0, s.Main.Tabs.Count);
        Check.Equal<NavPageId?>(NavPageId.Home, s.Main.CurrentPage);
    }

    [Test] public async Task Reopening_a_file_selects_its_existing_tab()
    {
        var s = await Launch();
        var a = _temp.File("a.pdf");
        await s.Main.OpenPathsAsync([a, a]);
        await s.Main.OpenPathsAsync([_temp.File("b.pdf")]);
        await s.Main.OpenPathsAsync([a]);
        Check.Equal(2, s.Main.Tabs.Count);
        Check.Equal("a.pdf", s.Main.SelectedTab!.FileName);
    }

    [Test] public async Task Simultaneous_opens_do_not_duplicate_tabs()
    {
        var s = await Launch();
        var a = _temp.File("a.pdf");
        var first = s.Main.OpenPathsAsync([a]);
        var second = s.Main.OpenPathsAsync([a]);
        await Task.WhenAll(first, second);
        Check.Equal(1, s.Main.Tabs.Count);
    }

    [Test] public async Task Mixed_drop_opens_good_files_and_explains_bad_ones()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("good.pdf"), _temp.File("bad.txt"), _temp.Root]);
        Check.Equal(1, s.Main.Tabs.Count);
        Check.True(s.Main.Notification!.Contains("bad.txt") && s.Main.Notification.Contains("Folders cannot"));
        s.Main.DismissNotificationCommand.Execute(null);
        Check.True(!s.Main.HasNotification);
    }

    [Test] public async Task Tabs_close_and_cycle_correctly()
    {
        var s = await Launch();
        Check.True(!s.Main.CloseTabCommand.CanExecute(null));
        await s.Main.OpenPathsAsync([_temp.File("a.pdf"), _temp.File("b.pdf"), _temp.File("c.pdf")]);
        s.Main.NextTabCommand.Execute(null);
        Check.Equal("a.pdf", s.Main.SelectedTab!.FileName);
        s.Main.PreviousTabCommand.Execute(null);
        Check.Equal("c.pdf", s.Main.SelectedTab!.FileName);
        s.Main.Tabs[0].CloseCommand.Execute(null);
        Check.Equal("c.pdf", s.Main.SelectedTab!.FileName);
        s.Main.CloseTabCommand.Execute(null);
        Check.Equal("b.pdf", s.Main.SelectedTab!.FileName);
        s.Main.CloseTabCommand.Execute(null);
        Check.Equal<NavPageId?>(NavPageId.Home, s.Main.CurrentPage);
        Check.True(!s.Main.CloseAllCommand.CanExecute(null));
    }

    [Test] public async Task Close_all_from_a_tool_page_stays_on_that_page()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("a.pdf")]);
        s.Main.Navigate(NavPageId.Redact);
        s.Main.CloseAllCommand.Execute(null);
        Check.Equal<NavPageId?>(NavPageId.Redact, s.Main.CurrentPage);
        Check.Equal(0, s.Main.Tabs.Count);
    }

    [Test] public async Task Recent_item_commands_pin_open_show_and_remove()
    {
        var s = await Launch();
        var a = _temp.File("my_file.pdf");
        await s.Main.OpenPathsAsync([a]);
        s.Main.CloseAllCommand.Execute(null);
        s.Main.RecentItems[0].TogglePinCommand.Execute(null);
        Check.True(s.Main.RecentItems[0].IsPinned);
        Check.Equal("my__file.pdf", s.Main.RecentItems[0].MenuHeader);
        s.Main.RecentItems[0].OpenCommand.Execute(null);
        for (var i = 0; i < 100 && s.Main.Tabs.Count == 0; i++) await Task.Delay(20);
        Check.Equal(1, s.Main.Tabs.Count);
        s.Main.RecentItems[0].ShowInFolderCommand.Execute(null);
        Check.True(s.Ui.Shell.Contains("show:" + a));
        s.Main.RecentItems[0].RemoveCommand.Execute(null);
        Check.Equal(0, s.Main.RecentItems.Count);
    }

    [Test] public async Task Missing_recent_file_is_marked_and_open_explains()
    {
        var s = await Launch();
        var a = _temp.File("gone.pdf");
        await s.Main.OpenPathsAsync([a]);
        s.Main.CloseAllCommand.Execute(null);
        File.Delete(a);
        var again = await Launch();
        await again.Main.MissingFileCheck;
        Check.True(again.Main.RecentItems.Single().IsMissing);
        again.Main.RecentItems[0].ShowInFolderCommand.Execute(null);
        Check.True(again.Main.Notification!.Contains("no longer"));
        await again.Main.OpenPathsAsync([a]);
        Check.True(again.Main.Notification!.Contains("not found"));
    }

    [Test] public async Task Clear_history_asks_first()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("a.pdf")]);
        s.Ui.ConfirmAnswer = false;
        s.Main.ClearHistoryCommand.Execute(null);
        Check.Equal(1, s.Main.RecentItems.Count);
        s.Ui.ConfirmAnswer = true;
        s.Main.ClearHistoryCommand.Execute(null);
        Check.Equal(0, s.Main.RecentItems.Count);
        Check.Equal(0, (await Launch()).Main.RecentItems.Count);
    }

    [Test] public async Task All_settings_survive_a_restart()
    {
        var s = await Launch();
        var page = s.Main.SettingsPage;
        page.IsThemeDark = true;
        page.SelectedLandingPage = page.LandingPages[1];
        page.IsStartupReopen = true;
        page.SelectedRecentLimit = page.RecentLimits[3];
        page.ShowSidebar = false;
        page.ShowRightPanel = false;
        page.SidebarOnRight = true;
        s.Main.SetPanelWidths(333, 444);
        s.Main.EndSession(new WindowPlacement(5, 6, 1100, 700, true));

        var r = await Launch();
        var p = r.Main.SettingsPage;
        Check.True(p.IsThemeDark && p.IsStartupReopen && !p.ShowSidebar && !p.ShowRightPanel && p.SidebarOnRight);
        Check.Equal(NavPageId.AllTools, p.SelectedLandingPage.Value);
        Check.Equal(50, p.SelectedRecentLimit.Value);
        Check.Equal(333d, r.Main.SidebarWidth);
        Check.Equal(444d, r.Main.RightPanelWidth);
        Check.Equal(new WindowPlacement(5, 6, 1100, 700, true), r.Settings.Current.Window);
        Check.Equal<NavPageId?>(NavPageId.AllTools, r.Main.CurrentPage);
        Check.Equal(ThemePreference.Dark, r.Ui.Themes.Last());
    }

    [Test] public async Task Layout_is_not_remembered_when_switched_off()
    {
        var s = await Launch();
        s.Main.SettingsPage.RememberWindowLayout = false;
        s.Main.SetPanelWidths(333, 444);
        Check.Equal(333d, s.Main.SidebarWidth);
        s.Main.EndSession(new WindowPlacement(5, 6, 1100, 700, true));
        var r = await Launch();
        Check.Equal(AppSettings.DefaultSidebarWidth, r.Main.SidebarWidth);
        Check.Equal(null, r.Settings.Current.Window);
    }

    [Test] public async Task Reopen_last_documents_restores_tabs_in_order()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("a.pdf"), _temp.File("b.pdf")]);
        s.Main.SettingsPage.IsStartupReopen = true;   // enabled while documents are already open
        s.Main.EndSession(null);
        var r = await Launch();
        Check.Equal("a.pdf,b.pdf", string.Join(",", r.Main.Tabs.Select(t => t.FileName)));
        var third = await Launch();                    // restoring must not shrink the saved list
        Check.Equal(2, third.Main.Tabs.Count);
    }

    [Test] public async Task Reopen_skips_missing_files_with_a_message()
    {
        var s = await Launch();
        s.Main.SettingsPage.IsStartupReopen = true;
        var a = _temp.File("a.pdf");
        await s.Main.OpenPathsAsync([a, _temp.File("b.pdf")]);
        s.Main.EndSession(null);
        File.Delete(a);
        var r = await Launch();
        Check.Equal(1, r.Main.Tabs.Count);
        Check.True(r.Main.Notification!.Contains("a.pdf"));
    }

    [Test] public async Task Landing_page_startup_does_not_reopen_or_store_documents()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("a.pdf")]);
        s.Main.EndSession(null);
        var r = await Launch();
        Check.Equal(0, r.Main.Tabs.Count);
        Check.Equal(0, r.Settings.Current.LastOpenDocuments.Count);
    }

    [Test] public async Task Damaged_data_is_reported_at_startup()
    {
        Directory.CreateDirectory(Data);
        File.WriteAllText(Path.Combine(Data, "recent-files.json"), "garbage");
        var s = await Launch();
        Check.True(s.Main.Notification!.Contains("recent-files.json"));
    }

    [Test] public async Task Panel_commands_and_theme_commands_work()
    {
        var s = await Launch();
        s.Main.ToggleSidebarCommand.Execute(null);
        s.Main.ToggleRightPanelCommand.Execute(null);
        s.Main.SwapSidebarCommand.Execute(null);
        Check.True(!s.Main.ShowSidebar && !s.Main.ShowRightPanel && s.Main.SidebarOnRight);
        s.Main.ResetLayoutCommand.Execute(null);
        Check.True(s.Main.ShowSidebar && s.Main.ShowRightPanel && !s.Main.SidebarOnRight);
        s.Main.SetThemeCommand.Execute(ThemePreference.Light);
        Check.True(s.Main.IsThemeLight);
        Check.Equal(ThemePreference.Light, s.Ui.Themes.Last());
    }

    [Test] public async Task Context_panel_actions_and_shell_failures()
    {
        var s = await Launch();
        var a = _temp.File("a.pdf");
        await s.Main.OpenPathsAsync([a]);
        s.Main.CopyPathCommand.Execute(null);
        Check.True(s.Ui.Shell.Contains("copy:" + a));
        s.Ui.ShellFails = true;
        s.Main.OpenDataFolderCommand.Execute(null);
        Check.True(s.Main.Notification!.Contains("could not be opened"));
    }

    [Test] public async Task Only_create_pdf_is_disabled_on_home_and_explains_why()
    {
        var s = await Launch();
        var disabled = s.Main.HomePage.QuickActions.Where(a => !a.Command.CanExecute(null)).ToList();
        Check.Equal("Create PDF", disabled.Single().Title);
        Check.True(disabled[0].Status!.Contains("Phase 5"));
        Check.Equal(11, s.Main.AllToolsPage.Tools.Count);
    }
}
