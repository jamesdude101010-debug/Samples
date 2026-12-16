using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using SwiftFetch.App.Core.Commands;
using SwiftFetch.App.Core.Rows;
using SwiftFetch.App.Core.ViewModels;

namespace SwiftFetch.App;

/// <summary>
/// Thin view: menu, toolbar and list columns are generated from the tested models in SwiftFetch.App.Core
/// (<see cref="MainMenu"/>, <see cref="ListColumns"/>) so structure, captions and enable rules cannot drift from the reference.
/// Icons are original: Segoe MDL2 Assets glyphs (system font), not IDM artwork.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly List<(MenuItem Item, CommandId Cmd)> _menuItems = new();
    private readonly List<(Button Button, CommandId Cmd)> _toolbarButtons = new();

    private static readonly Dictionary<CommandId, (string Glyph, string Color)> Icons = new()
    {
        [CommandId.AddUrl] = ("\uE710", "#5FB88A"), [CommandId.Resume] = ("\uE896", "#C8C8C8"), [CommandId.Stop] = ("\uE71A", "#C8C8C8"),
        [CommandId.StopAll] = ("\uE71A", "#C8C8C8"), [CommandId.Delete] = ("\uE74D", "#E07A8A"), [CommandId.DeleteCompleted] = ("\uE8FB", "#E07A8A"),
        [CommandId.Options] = ("\uE713", "#9A8CF0"), [CommandId.Scheduler] = ("\uE121", "#D58AC0"), [CommandId.StartQueue] = ("\uE768", "#6CC4C4"),
        [CommandId.StopQueue] = ("\uE71A", "#E07A8A"), [CommandId.Grabber] = ("\uE774", "#E0A04A"), [CommandId.TellFriend] = ("\uE8E1", "#9A8CF0"),
    };

    public MainWindow(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm; DataContext = vm;
        Title = "SwiftFetch";
        BuildMenu(); BuildToolbar(); BuildColumns();
        CategoryTree.ItemsSource = vm.CategoryTree;
        DownloadList.ItemsSource = vm.Rows;
        vm.CommandStatesChanged += RefreshCommandStates;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.CategoriesVisible)) ApplyCategoryVisibility(); };
        Loaded += (_, _) =>
        {
            ApplyCategoryVisibility();
            Dispatcher.BeginInvoke(new Action(ExpandFirstNode), System.Windows.Threading.DispatcherPriority.Loaded);
            RefreshCommandStates();
        };
    }

    // ---------------------------------------------------------------- menu

    private void BuildMenu()
    {
        foreach (var top in MainMenu.TopLevel)
        {
            var topItem = new MenuItem { Header = top.Label };
            foreach (var def in top.Children!)
            {
                if (def.IsSeparator) { topItem.Items.Add(new Separator()); continue; }
                var mi = new MenuItem { Header = def.Label, InputGestureText = def.Shortcut ?? "", IsCheckable = def.IsCheckable };
                if (def.Command is { } cmd)
                {
                    _menuItems.Add((mi, cmd));
                    mi.Click += async (_, _) => await Run(cmd);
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
            var (glyph, color) = Icons.TryGetValue(def.Command, out var i) ? i : ("\uE700", "#C8C8C8");
            var icon = new TextBlock
            {
                Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets, Segoe Fluent Icons"), FontSize = 28,
                HorizontalAlignment = HorizontalAlignment.Center, Foreground = (Brush)new BrushConverter().ConvertFromString(color)!
            };
            var label = new TextBlock { Text = def.Label, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brushes.White };
            var stack = new StackPanel { Margin = new Thickness(6, 2, 6, 2) };
            stack.Children.Add(icon); stack.Children.Add(label);
            UIElement content = stack;
            if (def.HasDropDown)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(stack);
                row.Children.Add(new TextBlock { Text = "\u25BE", VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.White });
                content = row;
            }
            var b = new Button
            {
                Content = content, ToolTip = def.FullLabel, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(2), Focusable = false, Style = FlatButtonStyle()
            };
            var cmd = def.Command;
            b.Click += async (_, _) => await Run(cmd);
            _toolbarButtons.Add((b, cmd));
            ToolbarPanel.Children.Add(b);
        }
    }

    private static Style FlatButtonStyle()
    {
        var style = new Style(typeof(Button));
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border)); border.Name = "bd";
        border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.MarginProperty, new Thickness(2));
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A)), "bd"));
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
        template.Triggers.Add(hover); template.Triggers.Add(disabled);
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        return style;
    }

    // ---------------------------------------------------------------- list + tree

    private void BuildColumns()
    {
        double[] widths = { 146, 19, 75, 63, 74, 94, 64, 197 };          // measured from the reference at 1512 px display width
        string[] props = { nameof(DownloadItemViewModel.FileName), nameof(DownloadItemViewModel.Queue), nameof(DownloadItemViewModel.Size), nameof(DownloadItemViewModel.Status),
                           nameof(DownloadItemViewModel.TimeLeft), nameof(DownloadItemViewModel.Rate), nameof(DownloadItemViewModel.LastTry), nameof(DownloadItemViewModel.Description) };
        for (int i = 0; i < ListColumns.All.Count; i++)
            Columns.Columns.Add(new GridViewColumn { Header = ListColumns.All[i].Header, Width = widths[i], DisplayMemberBinding = new Binding(props[i]) });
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
        CategoryColumn.Width = v ? new GridLength(130) : new GridLength(0);
        RefreshCommandStates();
    }

    private void CategoryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is CategoryNode n) _vm.SelectedNode = n;
    }

    private void DownloadList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => _vm.SetSelection(DownloadList.SelectedItems.Cast<DownloadItemViewModel>());

    private void DownloadList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DownloadList.SelectedItem is DownloadItemViewModel row && row.Job.State != SwiftFetch.Engine.Model.DownloadState.Completed)
            new Dialogs.DownloadStatusWindow(row.Job, App.Host.Settings, App.Host.Engine) { Owner = this }.Show();
        else if (DownloadList.SelectedItem is DownloadItemViewModel done && done.Job.Snapshot().FinalPath is { } p && System.IO.File.Exists(p))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(p) { UseShellExecute = true });
    }

    // ---------------------------------------------------------------- commands

    private async Task Run(CommandId c)
    {
        try { await _vm.ExecuteAsync(c); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "SwiftFetch", MessageBoxButton.OK, MessageBoxImage.Warning); }
        RefreshCommandStates();
    }

    private void RefreshCommandStates()
    {
        foreach (var (item, cmd) in _menuItems)
        {
            item.IsEnabled = _vm.IsEnabled(cmd);
            if (cmd == CommandId.HideCategories) item.Header = _vm.HideCategoriesLabel;
            if (cmd == CommandId.DarkMode) item.IsChecked = _vm.Settings.DarkMode;
        }
        foreach (var (button, cmd) in _toolbarButtons) button.IsEnabled = _vm.IsEnabled(cmd);
    }
}
