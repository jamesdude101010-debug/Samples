using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PocketPDF.Presentation.Viewer;

namespace PocketPDF.Desktop.Views;

/// <summary>
/// Thin glue between the scroll viewers and <see cref="PdfViewerViewModel"/>: it reports sizes and scroll positions and
/// carries out scroll requests. Everything else (layout, zoom, rendering, search) lives in the view model.
/// </summary>
public partial class PdfViewerView : UserControl
{
    private PdfViewerViewModel? _vm;

    public PdfViewerView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += (_, _) => Detach();
        BindKeys();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Detach();
        _vm = e.NewValue as PdfViewerViewModel;
        if (_vm is null) return;
        _vm.ScrollRequested += OnScrollRequested;
        _vm.ThumbnailScrollRequested += OnThumbnailScrollRequested;
        ReportViewport();
        ReportThumbnails();
    }

    private void Detach()
    {
        if (_vm is null) return;
        _vm.ScrollRequested -= OnScrollRequested;
        _vm.ThumbnailScrollRequested -= OnThumbnailScrollRequested;
        _vm = null;
    }

    // The view model may raise these from its background pump; scrolling must happen on the UI thread.
    private void OnScrollRequested(double offset) => Dispatcher.BeginInvoke(() => PageScroll.ScrollToVerticalOffset(offset));
    private void OnThumbnailScrollRequested(double offset) => Dispatcher.BeginInvoke(() => ThumbScroll.ScrollToVerticalOffset(offset));

    private void ReportViewport()
        => _vm?.SetViewport(PageScroll.ViewportWidth, PageScroll.ViewportHeight, PageScroll.VerticalOffset, VisualTreeHelper2.DpiScale(this));

    private void ReportThumbnails() => _vm?.SetThumbnailViewport(ThumbScroll.VerticalOffset, ThumbScroll.ViewportHeight);

    private void PageScroll_ScrollChanged(object sender, ScrollChangedEventArgs e) => ReportViewport();
    private void ThumbScroll_ScrollChanged(object sender, ScrollChangedEventArgs e) => ReportThumbnails();
    private void ThumbScroll_SizeChanged(object sender, SizeChangedEventArgs e) => ReportThumbnails();

    private void PageScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_vm is null || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (e.Delta > 0) _vm.ZoomInCommand.Execute(null); else if (e.Delta < 0) _vm.ZoomOutCommand.Execute(null);
        e.Handled = true;
    }

    // Enter or Space on the selected bookmark goes to its page, like a click. Arrow keys only move the selection and never navigate.
    private void OutlineTree_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Space)) return;
        if (OutlineTree.SelectedItem is OutlineNodeViewModel node && node.NavigateCommand.CanExecute(null))
        {
            node.NavigateCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void PageBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _vm?.GoToInputCommand.Execute(null);
        Focus();
        e.Handled = true;
    }

    private void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _vm is null) return;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) _vm.PreviousMatchCommand.Execute(null);
        else _vm.SearchCommand.Execute(null);
        e.Handled = true;
    }

    private void PasswordInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { SubmitPassword(); e.Handled = true; }
    }

    private void PasswordSubmit_Click(object sender, RoutedEventArgs e) => SubmitPassword();

    private void SubmitPassword()
    {
        if (_vm is null) return;
        // The password goes straight to the command and the box is cleared at once; it is never stored.
        var password = PasswordInput.Password;
        PasswordInput.Clear();
        _vm.SubmitPasswordCommand.Execute(password);
    }

    private void BindKeys()
    {
        Add(Key.OemPlus, ModifierKeys.Control, v => v.ZoomInCommand);
        Add(Key.Add, ModifierKeys.Control, v => v.ZoomInCommand);
        Add(Key.OemMinus, ModifierKeys.Control, v => v.ZoomOutCommand);
        Add(Key.Subtract, ModifierKeys.Control, v => v.ZoomOutCommand);
        Add(Key.D1, ModifierKeys.Control, v => v.ActualSizeCommand);
        Add(Key.D2, ModifierKeys.Control, v => v.FitWidthCommand);
        Add(Key.D3, ModifierKeys.Control, v => v.FitPageCommand);
        Add(Key.R, ModifierKeys.Control, v => v.RotateRightCommand);
        Add(Key.R, ModifierKeys.Control | ModifierKeys.Shift, v => v.RotateLeftCommand);
        Add(Key.Up, ModifierKeys.Control, v => v.PreviousPageCommand);
        Add(Key.Down, ModifierKeys.Control, v => v.NextPageCommand);
        Add(Key.PageUp, ModifierKeys.Control, v => v.PreviousPageCommand);
        Add(Key.PageDown, ModifierKeys.Control, v => v.NextPageCommand);
        Add(Key.Home, ModifierKeys.Control, v => v.FirstPageCommand);
        Add(Key.End, ModifierKeys.Control, v => v.LastPageCommand);
        Add(Key.B, ModifierKeys.Control, v => v.ToggleOutlineCommand);
        Add(Key.F3, ModifierKeys.None, v => v.NextMatchCommand);
        Add(Key.F3, ModifierKeys.Shift, v => v.PreviousMatchCommand);
        Add(Key.Escape, ModifierKeys.None, v => v.ClearSearchCommand);
        InputBindings.Add(new KeyBinding(new Relay(() => { SearchBox.Focus(); SearchBox.SelectAll(); }), Key.F, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new Relay(() => { PageBox.Focus(); PageBox.SelectAll(); }), Key.G, ModifierKeys.Control));
    }

    private void Add(Key key, ModifierKeys modifiers, Func<PdfViewerViewModel, ICommand> pick)
        => InputBindings.Add(new KeyBinding(new Relay(() => { if (_vm is not null) { var c = pick(_vm); if (c.CanExecute(null)) c.Execute(null); } }), key, modifiers));

    private sealed class Relay(Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => run();
    }
}

internal static class VisualTreeHelper2
{
    public static double DpiScale(System.Windows.Media.Visual visual) => System.Windows.Media.VisualTreeHelper.GetDpi(visual).DpiScaleX;
}
