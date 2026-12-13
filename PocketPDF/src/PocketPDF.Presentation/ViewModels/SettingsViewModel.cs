using System.Windows.Input;
using PocketPDF.Application;
using PocketPDF.Core.Navigation;
using PocketPDF.Core.Settings;
using PocketPDF.Presentation.Mvvm;
using PocketPDF.Presentation.Services;

namespace PocketPDF.Presentation.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly RecentFilesService _recent;

    public SettingsViewModel(SettingsService settings, RecentFilesService recent, AppEnvironment environment,
        ICommand clearHistory, ICommand openDataFolder, ICommand openLogFolder, ICommand resetLayout)
    {
        _settings = settings;
        _recent = recent;
        Environment = environment;
        ClearHistoryCommand = clearHistory;
        OpenDataFolderCommand = openDataFolder;
        OpenLogFolderCommand = openLogFolder;
        ResetLayoutCommand = resetLayout;
        LandingPages = [.. AppSettings.LandingPageOptions.Select(p => new Option<NavPageId>(p == NavPageId.Home ? "Home" : "All Tools", p))];
        RecentLimits = [.. AppSettings.RecentFileLimitOptions.Select(n => new Option<int>(n == 0 ? "None (pinned files stay)" : $"{n} files", n))];
        _settings.Changed += (_, _) => OnAllPropertiesChanged();
    }

    public AppEnvironment Environment { get; }
    public string StorageModeText => Environment.IsPortable ? "Portable mode: data is stored beside the application." : "Data is stored in your Windows user profile.";
    public ICommand ClearHistoryCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand OpenLogFolderCommand { get; }
    public ICommand ResetLayoutCommand { get; }
    public IReadOnlyList<Option<NavPageId>> LandingPages { get; }
    public IReadOnlyList<Option<int>> RecentLimits { get; }

    public bool IsThemeSystem { get => Current.Theme == ThemePreference.System; set => SetTheme(value, ThemePreference.System); }
    public bool IsThemeLight { get => Current.Theme == ThemePreference.Light; set => SetTheme(value, ThemePreference.Light); }
    public bool IsThemeDark { get => Current.Theme == ThemePreference.Dark; set => SetTheme(value, ThemePreference.Dark); }

    public bool IsStartupLandingPage
    {
        get => Current.StartupBehavior == StartupBehavior.ShowLandingPage;
        set { if (value) _settings.Update(s => s with { StartupBehavior = StartupBehavior.ShowLandingPage }); }
    }

    public bool IsStartupReopen
    {
        get => Current.StartupBehavior == StartupBehavior.ReopenLastDocuments;
        set { if (value) _settings.Update(s => s with { StartupBehavior = StartupBehavior.ReopenLastDocuments }); }
    }

    public Option<NavPageId> SelectedLandingPage
    {
        get => LandingPages.First(o => o.Value == Current.DefaultLandingPage);
        set { if (value is not null) _settings.Update(s => s with { DefaultLandingPage = value.Value }); }
    }

    public Option<int> SelectedRecentLimit
    {
        get => RecentLimits.First(o => o.Value == Current.RecentFileLimit);
        set
        {
            if (value is null || value.Value == Current.RecentFileLimit) return;
            _settings.Update(s => s with { RecentFileLimit = value.Value });
            _recent.ApplyLimit();
        }
    }

    public bool RememberWindowLayout { get => Current.RememberWindowLayout; set => _settings.Update(s => s with { RememberWindowLayout = value }); }
    public bool ShowSidebar { get => Current.ShowSidebar; set => _settings.Update(s => s with { ShowSidebar = value }); }
    public bool ShowRightPanel { get => Current.ShowRightPanel; set => _settings.Update(s => s with { ShowRightPanel = value }); }
    public bool SidebarOnRight { get => Current.SidebarOnRight; set => _settings.Update(s => s with { SidebarOnRight = value }); }

    private AppSettings Current => _settings.Current;

    private void SetTheme(bool selected, ThemePreference theme)
    {
        if (selected) _settings.Update(s => s with { Theme = theme });
    }
}
