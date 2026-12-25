using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using SwiftFetch.App.Core.Commands;
using SwiftFetch.App.Core.Rows;
using SwiftFetch.App.Core.Services;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.App.Services;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.App;

/// <summary>
/// Thin view. Menu, toolbar and list columns are generated from the tested models in SwiftFetch.App.Core
/// (<see cref="MainMenu"/>, <see cref="ListColumns"/>); enabling/disabling and command execution live in <see cref="MainViewModel"/>.
/// Commands that are not implemented are shown disabled (grey, with an explanatory tooltip) — never clickable-but-dead.
/// Icons are original (Segoe MDL2 glyphs), colours are the Velorin palette.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly List<(MenuItem Item, CommandId Cmd)> _menuItems = new();
    private readonly List<(Button Button, CommandId Cmd)> _toolbarButtons = new();
    private readonly List<(MenuItem Item, CommandId Cmd)> _contextItems = new();
    private readonly ClipboardMonitor _clipboardMonitor;
    private readonly DispatcherTimer _clipboardTimer;

    private static readonly Dictionary<CommandId, (string Glyph, string Color)> Icons = new()
    {
        [CommandId.AddUrl] = ("\uE710", "AccentBrush"), [CommandId.Resume] = ("\uE768", "MutedTextBrush"), [CommandId.Stop] = ("\uE71A", "ErrorBrush"),
        [CommandId.StopAll] = ("\uE15B", "ErrorBrush"), [CommandId.Delete] = ("\uE74D", "ErrorBrush"), [CommandId.DeleteCompleted] = ("\uE8FB", "AccentBrush"),
        [CommandId.Options] = ("\uE713", "MutedTextBrush"), [CommandId.Scheduler] = ("\uE121", "MutedTextBrush"), [CommandId.StartQueue] = ("\uE768", "MutedTextBrush"),
        [CommandId.StopQueue] = ("\uE71A", "MutedTextBrush"), [CommandId.Grabber] = ("\uE774", "MutedTextBrush"), [CommandId.TellFriend] = ("\uE8E1", "MutedTextBrush"),
    };

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm; DataContext = vm;
        _clipboardMonitor = new ClipboardMonitor(
            () => Clipboard.ContainsText(TextDataFormat.Text) ? Clipboard.GetText(TextDataFormat.Text) : null,
            uri => _vm.Settings.AutoStartClipboardUrls && CaptureFilter.ShouldAutoStart(uri, null, _vm.Settings));
        _clipboardTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clipboardTimer.Tick += async (_, _) =>
        {
            try
            {
                if (_clipboardMonitor.Poll() is { } captured) await _vm.AddCapturedUrlAsync(captured.Url);
            }
            catch (ExternalException ex) { Log.Error("Clipboard could not be read", ex); }
            catch (Exception ex)
            {
                Log.Error("Could not add a clipboard download", ex);
                MessageBox.Show(this, ex.Message, "Clipboard download", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        };

        // Size relative to the screen instead of a fixed 1512x803 (which overflowed smaller / scaled displays).
        var wa = SystemParameters.WorkArea;
        Width = Math.Min(1180, wa.Width * 0.9); Height = Math.Min(720, wa.Height * 0.9);

        BuildMenu(); BuildToolbar(); BuildColumns(); BuildContextMenu(); BuildShortcuts();
        CategoryTree.ItemsSource = vm.CategoryTree;
        DownloadList.ItemsSource = vm.Rows;
        StatusText.SetBinding(TextBlock.TextProperty, new Binding(nameof(MainViewModel.StatusText)) { Source = vm });
        AutomationProperties.SetAutomationId(DownloadList, "DownloadList");
        AutomationProperties.SetAutomationId(MenuBar, "MenuBar");

        vm.CommandStatesChanged += RefreshCommandStates;
        vm.Rows.CollectionChanged += (_, _) => UpdateEmptyHint();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.CategoriesVisible)) ApplyCategoryVisibility(); };
        Loaded += (_, _) =>
        {
            ApplyCategoryVisibility(); UpdateEmptyHint();
            _clipboardTimer.Start();
            Dispatcher.BeginInvoke(new Action(ExpandFirstNode), System.Windows.Threading.DispatcherPriority.Loaded);
            RefreshCommandStates();
        };
        Closing += (_, _) => { _clipboardTimer.Stop(); Log.Info("Main window closing"); };
    }

    // ---------------------------------------------------------------- menu

    private void BuildMenu()
    {
        foreach (var top in MainMenu.TopLevel)
        {
            var topItem = new MenuItem { Header = top.Label };
            AutomationProperties.SetAutomationId(topItem, "menu:" + top.Label.TrimStart('_'));
            foreach (var def in top.Children!)
            {
                if (def.IsSeparator) { topItem.Items.Add(new Separator()); continue; }
                var mi = new MenuItem { Header = def.Label, InputGestureText = def.Shortcut ?? "", IsCheckable = false };
                ToolTipService.SetShowOnDisabled(mi, true);
                AutomationProperties.SetAutomationId(mi, $"menu:{top.Label.TrimStart('_')}/{def.Label}");
                if (def.Command is { } cmd)
                {
                    _menuItems.Add((mi, cmd));
                    mi.Click += async (_, _) => await Run(cmd, "menu " + def.Label);
                }
                topItem.Items.Add(mi);
            }
            topItem.SubmenuOpened += (_, _) => RefreshCommandStates();
            MenuBar.Items.Add(topItem);
        }
    }

    // ---------------------------------------------------------------- toolbar

    private void BuildToolbar()
    {
        foreach (var def in MainMenu.ToolbarButtons)
        {
            var (glyph, color) = Icons.TryGetValue(def.Command, out var i) ? i : ("\uE700", "MutedTextBrush");
            var icon = new TextBlock
            {
                Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2)
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty, color);
            var label = new TextBlock { Text = def.FullLabel, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
            var stack = new StackPanel { MinWidth = 58 };
            stack.Children.Add(icon); stack.Children.Add(label);
            UIElement content = stack;
            if (def.HasDropDown)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(stack);
                row.Children.Add(new TextBlock { Text = "\uE70D", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 0, 0) });
                content = row;
            }
            var b = new Button { Content = content, Style = (Style)FindResource("ToolbarButtonStyle"), Margin = new Thickness(1, 0, 1, 0), ToolTip = def.FullLabel };
            ToolTipService.SetShowOnDisabled(b, true);
            AutomationProperties.SetAutomationId(b, "toolbar:" + def.FullLabel);
            AutomationProperties.SetName(b, def.FullLabel);
            var cmd = def.Command;
            b.Click += async (_, _) => await Run(cmd, "toolbar " + def.FullLabel);
            _toolbarButtons.Add((b, cmd));
            ToolbarPanel.Children.Add(b);
        }
    }

    // ---------------------------------------------------------------- list, context menu, shortcuts

    private void BuildColumns()
    {
        double[] widths = { 280, 30, 95, 150, 90, 110, 130, 220 };
        string[] props = { nameof(DownloadItemViewModel.FileName), nameof(DownloadItemViewModel.Queue), nameof(DownloadItemViewModel.Size), nameof(DownloadItemViewModel.Status),
                           nameof(DownloadItemViewModel.TimeLeft), nameof(DownloadItemViewModel.Rate), nameof(DownloadItemViewModel.LastTry), nameof(DownloadItemViewModel.Description) };
        for (int i = 0; i < ListColumns.All.Count; i++)
        {
            var column = new GridViewColumn { Header = ListColumns.All[i].FullHeader, Width = widths[i] };
            var template = props[i] switch
            {
                nameof(DownloadItemViewModel.FileName) => "NameCell",
                nameof(DownloadItemViewModel.Size) => "SizeCell",
                nameof(DownloadItemViewModel.Status) => "StatusCell",
                nameof(DownloadItemViewModel.TimeLeft) => "TimeCell",
                nameof(DownloadItemViewModel.Rate) => "RateCell",
                _ => null
            };
            if (template != null) column.CellTemplate = (DataTemplate)FindResource(template);
            else column.DisplayMemberBinding = new Binding(props[i]);
            Columns.Columns.Add(column);
        }
    }

    private void BuildContextMenu()
    {
        var menu = new ContextMenu();
        void Add(string header, CommandId c)
        {
            var mi = new MenuItem { Header = header };
            AutomationProperties.SetAutomationId(mi, "context:" + header);
            mi.Click += async (_, _) => await Run(c, "context " + header);
            _contextItems.Add((mi, c)); menu.Items.Add(mi);
        }
        Add("Resume", CommandId.Resume); Add("Stop", CommandId.Stop); menu.Items.Add(new Separator());
        Add("Redownload", CommandId.Redownload); Add("Delete", CommandId.Delete);
        var moveToQueue = new MenuItem { Header = "Move to Queue" };
        AutomationProperties.SetAutomationId(moveToQueue, "context:Move to Queue");
        menu.Items.Add(moveToQueue);
        menu.Items.Add(new Separator());
        var open = new MenuItem { Header = "Open" }; open.Click += (_, _) => OpenSelected(false);
        var folder = new MenuItem { Header = "Open folder" }; folder.Click += (_, _) => OpenSelected(true);
        AutomationProperties.SetAutomationId(open, "context:Open"); AutomationProperties.SetAutomationId(folder, "context:Open folder");
        menu.Items.Add(open); menu.Items.Add(folder);
        menu.Opened += (_, _) =>
        {
            RefreshCommandStates();
            moveToQueue.Items.Clear();
            foreach (var queue in App.Host.Queues.Queues)
            {
                var queueItem = new MenuItem { Header = queue.Name };
                queueItem.Click += async (_, _) => await MoveSelectionToQueueAsync(queue.Id);
                moveToQueue.Items.Add(queueItem);
            }
            moveToQueue.IsEnabled = _vm.Selection.Count > 0;
            bool done = _vm.Selection.Count == 1 && _vm.Selection[0].State == DownloadState.Completed;
            open.IsEnabled = folder.IsEnabled = done;
        };
        DownloadList.ContextMenu = menu;
    }

    private async Task MoveSelectionToQueueAsync(long queueId)
    {
        foreach (var item in _vm.Selection.ToList())
            await App.Host.Engine.MoveToQueueAsync(item.Id, queueId);
    }

    private void BuildShortcuts()
    {
        // Documented shortcuts (reference Downloads menu): Ctrl+F, F3. Delete removes the selected downloads.
        void Bind(Key key, ModifierKeys mod, CommandId c) =>
            InputBindings.Add(new KeyBinding(new RelayCommand(() => _ = Run(c, "shortcut " + key)), key, mod));
        Bind(Key.F, ModifierKeys.Control, CommandId.Find);
        Bind(Key.F3, ModifierKeys.None, CommandId.FindNext);
        Bind(Key.Delete, ModifierKeys.None, CommandId.Delete);
    }

    private void OpenSelected(bool folder)
    {
        if (_vm.Selection.Count != 1) return;
        var path = _vm.Selection[0].Job.Snapshot().FinalPath;
        if (path == null || !System.IO.File.Exists(path)) { MessageBox.Show(this, "The file no longer exists.", "Velorin"); return; }
        try
        {
            if (folder) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Error("Open failed", ex); MessageBox.Show(this, ex.Message, "Velorin"); }
    }

    private void ExpandFirstNode()
    {
        if (CategoryTree.ItemContainerGenerator.ContainerFromIndex(0) is TreeViewItem first) { first.IsExpanded = true; first.IsSelected = true; }
    }

    private void ApplyCategoryVisibility()
    {
        bool v = _vm.CategoriesVisible;
        CategoryPane.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
        Splitter.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
        CategoryColumn.Width = v ? new GridLength(190) : new GridLength(0);
        RefreshCommandStates();
    }

    private void UpdateEmptyHint() => EmptyHint.Visibility = _vm.Rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void CloseCategories_Click(object sender, RoutedEventArgs e) => _ = Run(CommandId.HideCategories, "pane close");

    private void CategoryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is CategoryNode n) _vm.SelectedNode = n;
    }

    private void DownloadList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => _vm.SetSelection(DownloadList.SelectedItems.Cast<DownloadItemViewModel>());

    private void DownloadList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DownloadList.SelectedItem is not DownloadItemViewModel row) return;
        if (row.Job.State == DownloadState.Completed) OpenSelected(false);
        else new Dialogs.DownloadStatusWindow(row.Job, App.Host.Settings, App.Host.Engine) { Owner = this }.Show();
    }

    // ---------------------------------------------------------------- command plumbing

    /// <summary>Single entry point for menu, toolbar, context menu and shortcuts: logs, runs, reports errors, refreshes enabling.</summary>
    private async Task Run(CommandId c, string source)
    {
        Log.Info($"Command {c} from {source}");
        try { await _vm.ExecuteAsync(c); }
        catch (Exception ex)
        {
            Log.Error($"Command {c} failed", ex);
            MessageBox.Show(this, ex.Message, "Velorin", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        RefreshCommandStates();
    }

    /// <summary>Public for the UI smoke test: runs a command exactly like a click would.</summary>
    public Task RunCommandAsync(CommandId c) => Run(c, "test");

    public IReadOnlyList<(MenuItem Item, CommandId Cmd)> MenuCommandItems => _menuItems;
    public IReadOnlyList<(Button Button, CommandId Cmd)> ToolbarCommandButtons => _toolbarButtons;
    public IReadOnlyList<(MenuItem Item, CommandId Cmd)> ContextCommandItems => _contextItems;
    public Menu MenuBarControl => MenuBar;
    public ListView ListControl => DownloadList;
    public TreeView TreeControl => CategoryTree;

    private void RefreshCommandStates()
    {
        void Apply(MenuItem item, CommandId cmd)
        {
            bool implemented = MainViewModel.Implemented.Contains(cmd);
            item.IsEnabled = _vm.IsEnabled(cmd);
            item.ToolTip = implemented ? null : "Not available yet";
            if (cmd == CommandId.HideCategories) item.Header = _vm.HideCategoriesLabel;
            if (cmd == CommandId.DarkMode) item.IsChecked = false;
        }
        foreach (var (item, cmd) in _menuItems) Apply(item, cmd);
        foreach (var (item, cmd) in _contextItems) Apply(item, cmd);
        foreach (var (button, cmd) in _toolbarButtons)
        {
            button.IsEnabled = _vm.IsEnabled(cmd);
            button.ToolTip = MainViewModel.Implemented.Contains(cmd) ? MainMenu.ToolbarButtons.First(t => t.Command == cmd).FullLabel
                                                                       : MainMenu.ToolbarButtons.First(t => t.Command == cmd).FullLabel + " (not available yet)";
        }
    }
}
