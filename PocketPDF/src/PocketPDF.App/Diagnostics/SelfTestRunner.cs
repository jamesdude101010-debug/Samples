using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using PocketPDF.Application;
using PocketPDF.Application.Diagnostics;
using PocketPDF.Core.Navigation;
using PocketPDF.Core.Settings;
using PocketPDF.Desktop.Views;
using PocketPDF.Presentation.ViewModels;

namespace PocketPDF.Desktop.Diagnostics;

/// <summary>
/// Drives the real window on Windows, saves screenshots and writes pass/fail results.
/// It cannot perform OS drag gestures or operate native dialogs; docs/MANUAL_CHECKLIST.md lists those manual checks.
/// </summary>
public sealed class SelfTestRunner(SelfTestOptions options, MainWindow window, MainViewModel main, SettingsService settings)
{
    private readonly List<string> _lines = [];
    private readonly BindingErrorListener _bindingErrors = new();
    private int _failures;

    public async Task RunAsync(Task initialize)
    {
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(_bindingErrors);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var watchdog = new DispatcherTimer { Interval = TimeSpan.FromMinutes(3) };
        watchdog.Tick += (_, _) => { options.WriteCrash(new TimeoutException("Self-test timed out.")); Environment.Exit(2); };
        watchdog.Start();
        try
        {
            await initialize;
            await Settle();
            Expect(window.IsVisible, "Application launched and the main window is visible");
            if (options.VerifyPersistence) await VerifyPersistenceAsync();
            else await FirstRunAsync();
        }
        catch (Exception ex) { Expect(false, $"Self-test step threw: {ex}"); }

        Expect(options.UnhandledErrors.Count == 0, $"No unhandled UI errors ({options.UnhandledErrors.Count}) {string.Join(" | ", options.UnhandledErrors)}");
        Expect(_bindingErrors.Errors.Count == 0, $"No data binding errors ({_bindingErrors.Errors.Count})\n{string.Join("\n", _bindingErrors.Errors.Distinct())}");
        _lines.Add($"\n{(_failures == 0 ? "PASSED" : $"FAILED: {_failures} check(s)")}");
        File.WriteAllLines(Path.Combine(options.OutputFolder, $"results-{options.Phase}.txt"), _lines);
        watchdog.Stop();
        // Otherwise closing the last window shuts down with code 0 and hides failures.
        System.Windows.Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        window.Close();
        System.Windows.Application.Current.Shutdown(_failures == 0 ? 0 : 1);
    }

    private async Task FirstRunAsync()
    {
        window.Width = 1280;
        window.Height = 820;
        Expect(main.CurrentPage == NavPageId.Home && main.RecentItems.Count == 0, "First launch shows an empty Home page");
        SetTheme(ThemePreference.Light);
        await CapturePage("01-home-empty");

        foreach (var item in main.NavItems.Append(main.SettingsNavItem))
        {
            item.Command.Execute(null);
            await Settle();
            var expected = item.Id switch
            {
                NavPageId.Home => typeof(HomeView), NavPageId.AllTools => typeof(AllToolsView),
                NavPageId.Settings => typeof(SettingsView), _ => typeof(ToolPageView),
            };
            Expect(main.CurrentPage == item.Id && VisualTree.Descendants<UserControl>(window).Any(v => v.GetType() == expected),
                $"Navigation shows {item.Title}");
            if (expected == typeof(ToolPageView))
                Expect(VisualTree.Descendants<TextBlock>(window.PageContent).Any(t => t.Text == item.Title), $"{item.Title} page shows its own title");
            AuditButtons(item.Title);
            await CapturePage($"02-page-{item.Id}");
        }

        await TestSettingsControls();
        await TestFiles();
        await TestRealFiles();
        await TestMenus();
        await TestThemes();
        await TestPanels();

        // Leave a known state for the second launch to check.
        main.Navigate(NavPageId.Settings);
        await Settle();
        SetTheme(ThemePreference.Dark);
        Find<CheckBox>("SidebarOnRightBox").IsChecked = true;
        Find<CheckBox>("ShowRightPanelBox").IsChecked = false;
        var limit = Find<ComboBox>("RecentLimitBox");
        limit.SelectedItem = main.SettingsPage.RecentLimits.Single(o => o.Value == 50);
        main.SetPanelWidths(300, 320);
        window.Width = 980;
        window.Height = 680;
        await Settle();
    }

    private async Task VerifyPersistenceAsync()
    {
        var current = settings.Current;
        Expect(current.Theme == ThemePreference.Dark, "Theme persisted across launches");
        Expect(current.SidebarOnRight && !current.ShowRightPanel, "Panel side and visibility persisted");
        Expect(current.RecentFileLimit == 50, "Recent-file limit persisted");
        Expect(Math.Abs(current.SidebarWidth - 300) < 1 && Math.Abs(current.RightPanelWidth - 320) < 1, "Panel widths persisted");
        // Compare with what the first run saved: a small or scaled screen may have limited the requested size.
        var saved = current.Window;
        Expect(saved is not null && Math.Abs(window.ActualWidth - saved.Width) < 3 && Math.Abs(window.ActualHeight - saved.Height) < 3,
            $"Window size restored (saved {saved?.Width:0} x {saved?.Height:0}, got {window.ActualWidth:0} x {window.ActualHeight:0})");
        Expect(main.RecentItems.Count == 2, $"Recent files persisted (found {main.RecentItems.Count})");
        Expect(Grid.GetColumn(Find<SidebarView>("Sidebar")) == 4, "Sidebar is drawn on the right after restart");
        await CapturePage("09-after-restart");
    }

    private async Task TestSettingsControls()
    {
        main.Navigate(NavPageId.Settings);
        await Settle();
        Find<RadioButton>("StartupReopen").IsChecked = true;
        Expect(settings.Current.StartupBehavior == StartupBehavior.ReopenLastDocuments, "Startup radio button writes the setting");
        Find<RadioButton>("StartupLanding").IsChecked = true;
        Expect(settings.Current.StartupBehavior == StartupBehavior.ShowLandingPage, "Startup radio button can be switched back");
        var landing = Find<ComboBox>("LandingPageBox");
        landing.SelectedIndex = 1;
        Expect(settings.Current.DefaultLandingPage == NavPageId.AllTools, "Landing page list writes the setting");
        landing.SelectedIndex = 0;
        landing.IsDropDownOpen = true;
        await Settle();
        landing.IsDropDownOpen = false;
        var remember = Find<CheckBox>("RememberLayoutBox");
        remember.IsChecked = false;
        Expect(!settings.Current.RememberWindowLayout, "Check box writes the setting");
        remember.IsChecked = true;
    }

    private async Task TestFiles()
    {
        var fixtures = Path.Combine(options.OutputFolder, "fixtures");
        Directory.CreateDirectory(fixtures);
        string Fixture(string name, string content)
        {
            var path = Path.Combine(fixtures, name);
            File.WriteAllText(path, content);
            return path;
        }
        // Header-only fixtures: Phase 1 does not parse documents.
        var first = Fixture("Quarterly report.pdf", "%PDF-1.7\n%PocketPDF self-test\n");
        var second = Fixture("notes_with_underscores.pdf", "%PDF-1.4\n%PocketPDF self-test\n");
        var bad = Fixture("not-a-pdf.txt", "text");

        await window.OpenDroppedAsync(new DataObject(DataFormats.FileDrop, new[] { first, second, bad }));
        await Settle();
        Expect(main.Tabs.Count == 2, "Drop handler opens both PDFs (OS drag gesture still needs a manual check)");
        Expect(main.HasNotification && main.Notification!.Contains("not-a-pdf.txt"), "Rejected file is explained");
        Expect(VisualTree.Descendants<DocumentView>(window).Any(), "Document tab shows the file information view");
        AuditButtons("Document tab");
        await CapturePage("03-document-tab");
        main.DismissNotificationCommand.Execute(null);

        main.Tabs[0].SelectCommand.Execute(null);
        await Settle();
        Expect(main.SelectedTab?.FileName == "Quarterly report.pdf", "Selecting a tab switches documents");
        main.Tabs[0].CloseCommand.Execute(null);
        await Settle();
        Expect(main.Tabs.Count == 1, "Closing a tab removes it");
        await main.OpenPathsAsync([first]);
        await Settle();
        Expect(main.Tabs.Count == 2, "A closed file can be opened again");

        main.Navigate(NavPageId.Home);
        await main.MissingFileCheck;
        await Settle();
        Expect(main.RecentItems.Count == 2, "Recent list shows both files");
        AuditButtons("Home with recents");
        await CapturePage("04-home-recents");
    }

    /// <summary>Opens the real test PDFs, then removes them so the later persistence checks are unaffected.</summary>
    private async Task TestRealFiles()
    {
        if (options.FixtureFolder is null) { _lines.Add("SKIP  Real PDF files (no --fixtures folder)"); return; }
        var files = Directory.GetFiles(options.FixtureFolder, "*.pdf");
        FixtureManifest manifest;
        try { manifest = FixtureManifest.Load(options.FixtureFolder); }   // expected outcome of every fixture, by name
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            Expect(false, $"Real test PDFs: manifest.json in the fixture folder could not be read ({ex.GetType().Name}: {ex.Message})");
            return;
        }
        var tabsBefore = main.Tabs.ToList();
        await main.OpenPathsAsync(files);
        await Settle();
        var added = main.Tabs.Except(tabsBefore).ToList();
        // Compared by file name, not by count: a failure names the files, and a changed fixture folder cannot pass by accident.
        var problems = manifest.Verify(files.Select(Path.GetFileName)!, added.Select(t => t.FileName), main.Notification);
        Expect(problems.Count == 0,
            $"Real test PDFs: {added.Count} of {files.Length} opened as information tabs; the manifest expects {manifest.ExpectedOpen.Count()} to open and {manifest.ExpectedRejected.Count()} to be rejected"
            + (problems.Count == 0 ? "" : " -- " + string.Join(" | ", problems)));
        Expect(manifest.ExpectedRejected.All(n => main.Notification?.Contains(n) == true), "The damaged header and the renamed image are rejected by name");
        foreach (var tab in added)
        {
            tab.SelectCommand.Execute(null);
            await Settle();
        }
        await CapturePage("10-many-tabs");
        foreach (var tab in added) tab.CloseCommand.Execute(null);
        foreach (var item in main.RecentItems.Where(r => r.FullPath.StartsWith(options.FixtureFolder, StringComparison.OrdinalIgnoreCase)).ToList())
            item.RemoveCommand.Execute(null);
        main.DismissNotificationCommand.Execute(null);
        await Settle();
    }

    private async Task TestMenus()
    {
        var menu = Find<Menu>("MainMenu");
        var topLevel = menu.Items.OfType<MenuItem>().ToList();
        Expect(topLevel.Count == 4, $"Main menu has four top-level entries (found {topLevel.Count})");
        foreach (var top in topLevel)
        {
            top.IsSubmenuOpen = true;
            await Settle();
            var items = top.Items.OfType<MenuItem>().ToList();
            Expect(items.Count > 0 && items.All(i => i.Command is not null || i.HasItems || !i.IsEnabled),
                $"Menu {top.Header}: every entry has an action, a submenu or is disabled");
            foreach (var sub in items.Where(i => i.HasItems))
            {
                sub.IsSubmenuOpen = true;
                await Settle();
                var entries = Enumerable.Range(0, sub.Items.Count)
                    .Select(i => sub.ItemContainerGenerator.ContainerFromIndex(i)).OfType<MenuItem>().ToList();
                // If the popup did not open, nothing was inspected; that must not count as a pass.
                Expect(sub.Items.Count > 0 && entries.Count == sub.Items.Count,
                    $"Submenu {sub.Header}: inspected {entries.Count} of {sub.Items.Count} entries");
                Expect(entries.All(e => e.Command is not null), $"Submenu {sub.Header}: every entry has an action");
                sub.IsSubmenuOpen = false;
            }
            top.IsSubmenuOpen = false;
        }
    }

    private async Task TestThemes()
    {
        main.Navigate(NavPageId.Settings);
        await Settle();
        Find<RadioButton>("ThemeLight").IsChecked = true;
        Expect(settings.Current.Theme == ThemePreference.Light, "Light theme radio button writes the setting");
        await Settle();
        var light = BackgroundColor();
        await CapturePage("05-settings-light");
        Find<RadioButton>("ThemeDark").IsChecked = true;
        Expect(settings.Current.Theme == ThemePreference.Dark, "Dark theme radio button writes the setting");
        await Settle();
        var dark = BackgroundColor();
        await CapturePage("06-settings-dark");
        Expect(SystemParameters.HighContrast || light != dark, "Light and dark themes change the window colours");
        main.Navigate(NavPageId.Home);
        await CapturePage("07-home-dark");
        SetTheme(ThemePreference.System);
        await Settle();
    }

    private async Task TestPanels()
    {
        var sidebar = Find<SidebarView>("Sidebar");
        var context = Find<ContextPanelView>("ContextPanel");
        main.ToggleSidebarCommand.Execute(null);
        main.ToggleRightPanelCommand.Execute(null);
        await Settle();
        Expect(!sidebar.IsVisible && !context.IsVisible, "Both side panels can be hidden");
        main.ToggleSidebarCommand.Execute(null);
        main.ToggleRightPanelCommand.Execute(null);
        await Settle();
        Expect(sidebar.IsVisible && context.IsVisible && sidebar.ActualWidth > 150, "Both side panels can be shown again");
        main.SwapSidebarCommand.Execute(null);
        await Settle();
        Expect(Grid.GetColumn(sidebar) == 4 && Grid.GetColumn(context) == 0, "Sidebar can move to the right");
        main.SwapSidebarCommand.Execute(null);
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        main.SetPanelWidths(AppSettings.MaxSidebarWidth, AppSettings.MaxRightPanelWidth);
        await Settle();
        var host = Find<ContentControl>("PageHost");
        Expect(host.ActualWidth >= 355, $"Workspace stays usable at minimum window size ({host.ActualWidth:0} units)");
        await CapturePage("08-minimum-size");
        window.Width = 1280;
        window.Height = 820;
        main.ResetLayoutCommand.Execute(null);
        await Settle();
    }

    /// <summary>Every enabled, visible button that belongs to the app (not a control template) must have a command.</summary>
    private void AuditButtons(string page)
    {
        var dead = VisualTree.Descendants<Button>(window)
            .Where(b => b.IsVisible && b.IsEnabled && b.Command is null)
            .Select(b => System.Windows.Automation.AutomationProperties.GetName(b) is { Length: > 0 } n ? n : b.Content?.ToString())
            .ToList();
        Expect(dead.Count == 0, $"{page}: all enabled buttons have a command {string.Join(", ", dead)}");
        var strayToggles = VisualTree.Descendants<ToggleButton>(window)
            .Count(t => t.IsVisible && t is not CheckBox && t is not RadioButton && t.TemplatedParent is not ComboBox);
        Expect(strayToggles == 0, $"{page}: no unexplained toggle buttons");
    }

    private void SetTheme(ThemePreference theme) => main.SetThemeCommand.Execute(theme);

    private Color BackgroundColor() => ((SolidColorBrush)window.Background).Color;

    private T Find<T>(string name) where T : FrameworkElement =>
        VisualTree.Descendants<T>(window).FirstOrDefault(e => e.Name == name)
        ?? throw new InvalidOperationException($"Control '{name}' was not found.");

    private async Task CapturePage(string name)
    {
        await Settle();
        VisualTree.SavePng((FrameworkElement)window.Content, Path.Combine(options.OutputFolder, name + ".png"));
    }

    private static async Task Settle()
    {
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        await Task.Delay(120);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private void Expect(bool condition, string description)
    {
        if (!condition) _failures++;
        _lines.Add($"{(condition ? "PASS" : "FAIL")}  {description}");
    }
}
