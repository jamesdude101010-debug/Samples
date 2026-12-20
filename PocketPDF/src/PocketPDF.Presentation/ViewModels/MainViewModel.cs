using PocketPDF.Core.Pdf;
using System.Collections.ObjectModel;
using System.Windows.Input;
using PocketPDF.Application;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Navigation;
using PocketPDF.Core.Settings;
using PocketPDF.Presentation.Mvvm;
using PocketPDF.Presentation.Services;

namespace PocketPDF.Presentation.ViewModels;

/// <summary>Shell state: navigation, tabs, panels and status. Document and recent-file workflows are in the other partial files.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly RecentFilesService _recent;
    private readonly IDocumentInspector _inspector;
    private readonly IFilePicker _filePicker;
    private readonly IDialogService _dialogs;
    private readonly IShellService _shell;
    private readonly IThemeService _theme;
    private readonly IAppLog _log;
    private readonly AppEnvironment _environment;

    private object _currentContent = null!;
    private DocumentTabViewModel? _selectedTab;
    private ContextPanelViewModel _contextPanel = null!;
    private string _statusText = "Ready";
    private string? _notification;
    private NavPageId? _currentPage;
    private ThemePreference? _appliedTheme;
    private double _sidebarWidth = AppSettings.DefaultSidebarWidth;
    private double _rightPanelWidth = AppSettings.DefaultRightPanelWidth;

    private readonly IPdfDocumentService? _pdf;

    public MainViewModel(SettingsService settings, RecentFilesService recent, IDocumentInspector inspector, IFilePicker filePicker,
        IDialogService dialogs, IShellService shell, IThemeService theme, IAppLog log, AppEnvironment environment, IPdfDocumentService? pdf = null)
    {
        _pdf = pdf;
        (_settings, _recent, _inspector, _filePicker) = (settings, recent, inspector, filePicker);
        (_dialogs, _shell, _theme, _log, _environment) = (dialogs, shell, theme, log, environment);

        OpenFileCommand = new AsyncRelayCommand(_ => PickAndOpenAsync(), ReportUnexpected);
        OpenRecentCommand = new AsyncRelayCommand(p => p is string path ? OpenPathsAsync([path]) : Task.CompletedTask, ReportUnexpected);
        NavigateCommand = new RelayCommand(p => { if (p is NavPageId id) Navigate(id); });
        CloseTabCommand = new RelayCommand(() => { if (SelectedTab is not null) Close(SelectedTab); }, () => SelectedTab is not null);
        CloseAllCommand = new RelayCommand(CloseAll, () => Tabs.Count > 0);
        NextTabCommand = new RelayCommand(() => CycleTab(1), () => Tabs.Count > 0);
        PreviousTabCommand = new RelayCommand(() => CycleTab(-1), () => Tabs.Count > 0);
        ShowInFolderCommand = new RelayCommand(() => { if (SelectedTab is not null) ShowInFolder(SelectedTab.FullPath); }, () => SelectedTab is not null);
        CopyPathCommand = new RelayCommand(() => { if (SelectedTab is not null) CopyPath(SelectedTab.FullPath); }, () => SelectedTab is not null);
        ToggleSidebarCommand = new RelayCommand(() => _settings.Update(s => s with { ShowSidebar = !s.ShowSidebar }));
        ToggleRightPanelCommand = new RelayCommand(() => _settings.Update(s => s with { ShowRightPanel = !s.ShowRightPanel }));
        SwapSidebarCommand = new RelayCommand(() => _settings.Update(s => s with { SidebarOnRight = !s.SidebarOnRight }));
        ResetLayoutCommand = new RelayCommand(ResetLayout);
        SetThemeCommand = new RelayCommand(p => { if (p is ThemePreference t) _settings.Update(s => s with { Theme = t }); });
        ClearHistoryCommand = new RelayCommand(ClearHistory);
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(_environment.DataFolder));
        OpenLogFolderCommand = new RelayCommand(() => OpenFolder(_environment.LogFolder));
        DismissNotificationCommand = new RelayCommand(() => Notification = null);
        AboutCommand = new RelayCommand(ShowAbout);
        FocusRecentCommand = new RelayCommand(() => FocusRecentRequested?.Invoke(this, EventArgs.Empty));
        PrintCommand = new RelayCommand(() => _ = PrintSelectedAsync(), CanPrintSelected);
        ExitCommand = new RelayCommand(() => CloseRequested?.Invoke(this, EventArgs.Empty));

        NavItems =
        [
            NavItem(NavPageId.Home, "Home", null),
            NavItem(NavPageId.AllTools, "All Tools", null),
            .. ToolCatalog.All.Select(t => NavItem(t.Id, t.Title, t.Schedule)),
        ];
        SettingsNavItem = NavItem(NavPageId.Settings, "Settings", null);

        SettingsPage = new SettingsViewModel(settings, recent, environment, ClearHistoryCommand, OpenDataFolderCommand, OpenLogFolderCommand, ResetLayoutCommand);
        HomePage = new HomeViewModel(this, BuildQuickActions());
        AllToolsPage = new AllToolsViewModel([.. ToolCatalog.All.Select(t =>
            new ActionViewModel(t.Title, t.Description, Glyphs.For(t.Id), NavigateTo(t.Id), $"Not available yet · {t.Schedule}"))]);

        _settings.Changed += (_, _) => OnSettingsChanged();
        _settings.SaveFailed += (_, message) => Notification = message;
        _recent.Changed += (_, _) => RefreshRecent();
        _recent.SaveFailed += (_, message) => Notification = message;
        Tabs.CollectionChanged += (_, _) => OnTabsChanged();

        Navigate(NavPageId.Home);
    }

    /// <summary>The view closes the window.</summary>
    public event EventHandler? CloseRequested;
    /// <summary>The view moves keyboard focus to the recent list.</summary>
    public event EventHandler? FocusRecentRequested;
    /// <summary>The view re-reads panel visibility, side and widths.</summary>
    public event EventHandler? LayoutChanged;

    public ICommand OpenFileCommand { get; }
    public ICommand OpenRecentCommand { get; }
    public ICommand NavigateCommand { get; }
    public RelayCommand CloseTabCommand { get; }
    public RelayCommand CloseAllCommand { get; }
    public RelayCommand NextTabCommand { get; }
    public RelayCommand PreviousTabCommand { get; }
    public RelayCommand ShowInFolderCommand { get; }
    public RelayCommand PrintCommand { get; }
    public RelayCommand CopyPathCommand { get; }
    public ICommand ToggleSidebarCommand { get; }
    public ICommand ToggleRightPanelCommand { get; }
    public ICommand SwapSidebarCommand { get; }
    public ICommand ResetLayoutCommand { get; }
    public ICommand SetThemeCommand { get; }
    public ICommand ClearHistoryCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand OpenLogFolderCommand { get; }
    public ICommand DismissNotificationCommand { get; }
    public ICommand AboutCommand { get; }
    public ICommand FocusRecentCommand { get; }
    public ICommand ExitCommand { get; }

    public IReadOnlyList<NavItemViewModel> NavItems { get; }
    public NavItemViewModel SettingsNavItem { get; }
    public HomeViewModel HomePage { get; }
    public AllToolsViewModel AllToolsPage { get; }
    public SettingsViewModel SettingsPage { get; }
    public ObservableCollection<DocumentTabViewModel> Tabs { get; } = [];
    public bool HasTabs => Tabs.Count > 0;

    /// <summary>A page view model or the selected document tab.</summary>
    public object CurrentContent { get => _currentContent; private set => SetProperty(ref _currentContent, value); }

    /// <summary>Null while a document tab is shown.</summary>
    public NavPageId? CurrentPage { get => _currentPage; private set => SetProperty(ref _currentPage, value); }

    public DocumentTabViewModel? SelectedTab { get => _selectedTab; private set => SetProperty(ref _selectedTab, value); }
    public ContextPanelViewModel ContextPanel { get => _contextPanel; private set => SetProperty(ref _contextPanel, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public string DocumentCountText => Tabs.Count == 1 ? "1 document open" : $"{Tabs.Count} documents open";
    public string ThemeText => $"Theme: {_settings.Current.Theme}";

    public string? Notification
    {
        get => _notification;
        set { if (SetProperty(ref _notification, value)) OnPropertyChanged(nameof(HasNotification)); }
    }

    public bool HasNotification => !string.IsNullOrEmpty(Notification);

    public bool ShowSidebar => _settings.Current.ShowSidebar;
    public bool ShowRightPanel => _settings.Current.ShowRightPanel;
    public bool SidebarOnRight => _settings.Current.SidebarOnRight;
    public double SidebarWidth => _sidebarWidth;
    public double RightPanelWidth => _rightPanelWidth;
    public bool IsThemeSystem => _settings.Current.Theme == ThemePreference.System;
    public bool IsThemeLight => _settings.Current.Theme == ThemePreference.Light;
    public bool IsThemeDark => _settings.Current.Theme == ThemePreference.Dark;

    public void Navigate(NavPageId id)
    {
        SetSelectedTab(null);
        CurrentPage = id;
        CurrentContent = id switch
        {
            NavPageId.Home => HomePage,
            NavPageId.AllTools => AllToolsPage,
            NavPageId.Settings => SettingsPage,
            _ => new ToolPageViewModel(ToolCatalog.Get(id), NavigateTo(NavPageId.Home)),
        };
        UpdateNavSelection();
        StatusText = CurrentContent is ToolPageViewModel tool ? $"{tool.Tool.Title} is not available yet" : "Ready";
        RefreshContextPanel();
    }

    public void SetPanelWidths(double sidebar, double rightPanel)
    {
        var next = (_settings.Current with { SidebarWidth = sidebar, RightPanelWidth = rightPanel }).Normalize();
        (_sidebarWidth, _rightPanelWidth) = (next.SidebarWidth, next.RightPanelWidth);
        if (next.RememberWindowLayout)
            _settings.Update(s => s with { SidebarWidth = _sidebarWidth, RightPanelWidth = _rightPanelWidth });
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Stores the width of the one panel the user resized. The other may be shrunk temporarily to fit a narrow
    /// window, so its stored width is left alone.
    /// </summary>
    public void ResizePanel(bool leftSide, double width)
    {
        if (leftSide != SidebarOnRight) SetPanelWidths(width, RightPanelWidth);
        else SetPanelWidths(SidebarWidth, width);
    }

    public void ReportUnexpected(Exception exception)
    {
        _log.Error("Unexpected error", exception);
        Notification = "Something went wrong and the action did not finish. Details are in the log folder (Help menu).";
    }

    private ICommand NavigateTo(NavPageId id) => new RelayCommand(() => Navigate(id));

    private NavItemViewModel NavItem(NavPageId id, string title, string? schedule) => new(id, title, schedule, NavigateTo(id));

    private void UpdateNavSelection()
    {
        foreach (var item in NavItems.Append(SettingsNavItem)) item.IsSelected = item.Id == CurrentPage;
    }

    private IReadOnlyList<ActionViewModel> BuildQuickActions()
    {
        ActionViewModel Planned(string title, string description, NavPageId id) =>
            new(title, description, Glyphs.For(id), NavigateTo(id), $"Not available yet · {ToolCatalog.Get(id).Schedule}. Select to see the plan.");

        return
        [
            new("Open File", "Open one or more PDF files.", Glyphs.OpenFile, OpenFileCommand),
            new("Recent Files", "Jump to the recent documents list.", Glyphs.Recent, FocusRecentCommand),
            new("Create PDF", "Start a new PDF.", Glyphs.Add, new RelayCommand(() => { }, () => false), "Not available yet · Phase 5"),
            Planned("Combine Files", "Merge several PDFs.", NavPageId.CombineFiles),
            Planned("Organize Pages", "Reorder and manage pages.", NavPageId.OrganizePages),
            Planned("Convert PDF", "Convert to and from other formats.", NavPageId.ExportPdf),
            Planned("OCR", "Make scans searchable.", NavPageId.ScanOcr),
        ];
    }

    private void OnSettingsChanged()
    {
        ApplyTheme();
        if (_settings.Current.StartupBehavior == StartupBehavior.ReopenLastDocuments) RememberOpenDocuments();
        foreach (var name in new[] { nameof(ShowSidebar), nameof(ShowRightPanel), nameof(SidebarOnRight), nameof(ThemeText),
                     nameof(IsThemeSystem), nameof(IsThemeLight), nameof(IsThemeDark) })
            OnPropertyChanged(name);
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyTheme()
    {
        var wanted = _settings.Current.Theme;
        if (_appliedTheme == wanted) return;
        try { _theme.Apply(wanted); _appliedTheme = wanted; }
        catch (Exception ex) { ReportUnexpected(ex); }
    }

    private void ResetLayout()
    {
        (_sidebarWidth, _rightPanelWidth) = (AppSettings.DefaultSidebarWidth, AppSettings.DefaultRightPanelWidth);
        _settings.Update(s => s with
        {
            ShowSidebar = true, ShowRightPanel = true, SidebarOnRight = false,
            SidebarWidth = AppSettings.DefaultSidebarWidth, RightPanelWidth = AppSettings.DefaultRightPanelWidth,
        });
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        StatusText = "Panel layout reset";
    }

    private void OpenFolder(string folder) => RunShell(() => _shell.OpenFolder(folder), "The folder could not be opened.");

    private bool RunShell(Action action, string failureMessage)
    {
        try { action(); return true; }
        catch (Exception ex)
        {
            _log.Error(failureMessage, ex);
            Notification = failureMessage;
            return false;
        }
    }

    private void ShowAbout() => _dialogs.ShowInformation("About PocketPDF",
        $"PocketPDF {_environment.Version}\n\nPhase 1: desktop shell. PDF viewing and editing are not available yet.\n"
        + "PocketPDF contains no networking features. PocketPDF is a working name.");
}
