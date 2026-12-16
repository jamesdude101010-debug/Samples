using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using PocketPDF.Core.Settings;
using PocketPDF.Desktop.Services;
using PocketPDF.Platform.Windows;
using PocketPDF.Presentation.ViewModels;

namespace PocketPDF.Desktop;

/// <summary>View-only behaviour: panel layout, window placement, drag and drop, native theme hooks.</summary>
public partial class MainWindow : Window
{
    private const int SettingChangeMessage = 0x001A;
    private const double MinWorkspaceWidth = 360, SplitterWidth = 4;
    private readonly MainViewModel _main;
    private readonly WpfThemeService _theme;
    private readonly MaximizedMemory _maximized = new();

    public MainWindow(MainViewModel main, WpfThemeService theme, AppSettings settings)
    {
        _main = main;
        _theme = theme;
        InitializeComponent();
        DataContext = main;
        FitToScreen(SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
        if (settings.RememberWindowLayout) RestorePlacement(settings.Window);

        main.LayoutChanged += (_, _) => ApplyLayout();
        main.CloseRequested += (_, _) => Close();
        main.PropertyChanged += OnMainPropertyChanged;
        theme.ThemeApplied += (_, _) => ApplyTitleBar();
        Workspace.SizeChanged += (_, _) => ApplyLayout();
    }

    /// <summary>Saves layout and the open-document list. Safe to call more than once.</summary>
    public void SaveSession() => _main.EndSession(CurrentPlacement());

    /// <summary>The page area, for the self-test.</summary>
    public ContentControl PageContent => PageHost;

    /// <summary>Opens the files in a drop payload. Used by the drop event and the self-test.</summary>
    public async Task OpenDroppedAsync(IDataObject data)
    {
        try
        {
            if (data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths) await _main.OpenPathsAsync(paths);
            else _main.Notification = "Only files can be dropped here.";
        }
        catch (Exception ex) { _main.ReportUnexpected(ex); }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(WindowHook);
        ApplyTitleBar();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel) SaveSession();
    }

    private IntPtr WindowHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Windows theme or high-contrast change.
        if (message == SettingChangeMessage) Dispatcher.BeginInvoke(DispatcherPriority.Background, _theme.Refresh);
        return IntPtr.Zero;
    }

    private void ApplyTitleBar() => TitleBarTheme.Apply(new WindowInteropHelper(this).Handle, _theme.IsDark);

    private void RestorePlacement(WindowPlacement? p)
    {
        if (p is null || !p.IsVisibleOn(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)) return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top) = (p.Left, p.Top);
        (Width, Height) = WindowPlacement.FitSize(p.Width, p.Height,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!p.IsMaximized) return;
        _maximized.Observe(isMinimized: false, isMaximized: true);
        WindowState = WindowState.Maximized;
    }

    /// <summary>Keeps the default window inside small or highly scaled screens.</summary>
    private void FitToScreen(double areaWidth, double areaHeight)
    {
        if (areaWidth <= 0 || areaHeight <= 0) return;
        MinWidth = Math.Min(MinWidth, areaWidth);
        MinHeight = Math.Min(MinHeight, areaHeight);
        (Width, Height) = WindowPlacement.FitSize(Width, Height, areaWidth, areaHeight);
    }

    private void HandleStateChanged(object? sender, EventArgs e)
    {
        _maximized.Observe(WindowState == WindowState.Minimized, WindowState == WindowState.Maximized);
    }

    private WindowPlacement? CurrentPlacement()
    {
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top)) return null;
        // A window closed while minimized keeps the state it had before.
        return new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, _maximized.WasMaximized);
    }

    private void ApplyLayout()
    {
        var swapped = _main.SidebarOnRight;
        Grid.SetColumn(Sidebar, swapped ? 4 : 0);
        Grid.SetColumn(ContextPanel, swapped ? 0 : 4);

        var sidebar = (Visible: _main.ShowSidebar, Width: _main.SidebarWidth, Min: AppSettings.MinSidebarWidth, Max: AppSettings.MaxSidebarWidth);
        var context = (Visible: _main.ShowRightPanel, Width: _main.RightPanelWidth, Min: AppSettings.MinRightPanelWidth, Max: AppSettings.MaxRightPanelWidth);
        var left = swapped ? context : sidebar;
        var right = swapped ? sidebar : context;
        Sidebar.Visibility = sidebar.Visible ? Visibility.Visible : Visibility.Collapsed;
        ContextPanel.Visibility = context.Visible ? Visibility.Visible : Visibility.Collapsed;

        // In a narrow window, shrink the side panels so the workspace stays usable.
        var wanted = (left.Visible ? left.Width : 0) + (right.Visible ? right.Width : 0);
        var available = Workspace.ActualWidth - MinWorkspaceWidth - 2 * SplitterWidth;
        var scale = Workspace.ActualWidth > 0 && wanted > available && wanted > 0 ? Math.Max(0, available) / wanted : 1;

        SetColumn(LeftColumn, LeftSplitter, left.Visible, left.Width * scale, left.Min * Math.Min(1, scale), left.Max);
        SetColumn(RightColumn, RightSplitter, right.Visible, right.Width * scale, right.Min * Math.Min(1, scale), right.Max);
    }

    private static void SetColumn(ColumnDefinition column, GridSplitter splitter, bool visible, double width, double min, double max)
    {
        // Clear the constraints first so the new values never conflict with the old ones.
        column.MinWidth = 0;
        column.MaxWidth = double.PositiveInfinity;
        column.Width = new GridLength(visible ? width : 0);
        if (visible)
        {
            column.MinWidth = min;
            column.MaxWidth = max;
        }
        splitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSplitterDragCompleted(object sender, DragCompletedEventArgs e) => StorePanelWidth(sender);

    private void OnSplitterKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right) StorePanelWidth(sender);
    }

    /// <summary>Stores only the resized panel: the other may be temporarily shrunk to fit a narrow window.</summary>
    private void StorePanelWidth(object splitter)
    {
        var isLeft = ReferenceEquals(splitter, LeftSplitter);
        _main.ResizePanel(isLeft, (isLeft ? LeftColumn : RightColumn).ActualWidth);
    }

    private void OnMainPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Keep the selected tab visible when there are more tabs than fit.
        if (e.PropertyName != nameof(MainViewModel.SelectedTab) || _main.SelectedTab is not { } tab) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (TabStrip.Child is ScrollViewer { Content: ItemsControl items }
                && items.ItemContainerGenerator.ContainerFromItem(tab) is FrameworkElement element)
                element.BringIntoView();
        });
    }

    private void HandleDragOver(object sender, DragEventArgs e)
    {
        var isFiles = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = isFiles ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.Visibility = isFiles ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    // Also fires between child elements; the drag-over that follows at once shows the overlay again.
    // Hiding only at the window edge could leave the overlay stuck after a fast exit.
    private void HandleDragLeave(object sender, DragEventArgs e) => DropOverlay.Visibility = Visibility.Collapsed;

    private async void HandleDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        DropOverlay.Visibility = Visibility.Collapsed;
        Activate();
        await OpenDroppedAsync(e.Data);
    }
}
