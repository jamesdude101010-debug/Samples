using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PocketPDF.Desktop.Views;
using PocketPDF.Presentation.Printing;

namespace PocketPDF.Desktop.Printing;

/// <summary>The print dialog: settings on the left, a live preview on the right. All decisions are in <see cref="PrintViewModel"/>; this class only draws the preview and closes the window.</summary>
public partial class PrintDialogWindow : Window
{
    private readonly PrintViewModel _vm;
    private readonly PdfBitmapConverter _converter = new();
    private bool _closeAllowed, _closing;

    public bool Submitted { get; private set; }

    public PrintDialogWindow(PrintViewModel viewModel)
    {
        _vm = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += OnCloseRequested;
        viewModel.PropertyChanged += OnViewModelChanged;
        Closing += OnClosing;
        Closed += (_, _) => { viewModel.CloseRequested -= OnCloseRequested; viewModel.PropertyChanged -= OnViewModelChanged; };
        DrawPreview();
    }

    private void OnCloseRequested(bool submitted)
    {
        Submitted = submitted;
        if (_closing) return;      // already closing (the window's own close button): calling Close again from inside Closing is not allowed
        _closeAllowed = true;
        Close();
    }

    // The window's close button and Esc behave like Cancel: while a job is running they cancel the job first and keep the window open until it has stopped.
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_closeAllowed) return;
        if (_vm.IsPrinting) { e.Cancel = true; _vm.Cancel(); return; }
        _closing = true;
        _vm.Cancel();   // stops the printer query and raises CloseRequested(false); the window is already closing
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        _vm.Cancel();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PrintViewModel.PreviewBitmap) or nameof(PrintViewModel.PreviewPlacement) or nameof(PrintViewModel.PreviewSheetWidth)
            or nameof(PrintViewModel.PreviewSheetHeight) or nameof(PrintViewModel.PreviewMargins) or null or "")
            DrawPreview();
    }

    /// <summary>Draws the sheet, the grey unprintable edge and the page picture at the place and size the real job will use (in PDF points; the Viewbox scales it to fit).</summary>
    private void DrawPreview()
    {
        var canvas = PreviewCanvas;
        canvas.Children.Clear();
        var sheetW = _vm.PreviewSheetWidth; var sheetH = _vm.PreviewSheetHeight;
        canvas.Width = sheetW; canvas.Height = sheetH;
        canvas.Children.Add(new System.Windows.Shapes.Rectangle { Width = sheetW, Height = sheetH, Fill = Brushes.White, Stroke = (Brush)FindResource("BorderBrush"), StrokeThickness = 1 });

        var landscape = sheetW > sheetH;
        var (left, top, width, height) = PrintLayout.PrintableArea(sheetW, sheetH, landscape, _vm.PreviewMargins);
        var edge = new SolidColorBrush(Color.FromArgb(40, 128, 128, 128));
        void Band(double x, double y, double w, double h)
        {
            if (w <= 0 || h <= 0) return;
            var band = new System.Windows.Shapes.Rectangle { Width = w, Height = h, Fill = edge };
            Canvas.SetLeft(band, x); Canvas.SetTop(band, y); canvas.Children.Add(band);
        }
        Band(0, 0, sheetW, top); Band(0, top + height, sheetW, sheetH - top - height); Band(0, top, left, height); Band(left + width, top, sheetW - left - width, height);

        if (_vm.PreviewBitmap is { } bitmap && _vm.PreviewPlacement is { } p && _converter.Convert(bitmap, typeof(ImageSource), null!, System.Globalization.CultureInfo.InvariantCulture) is ImageSource source)
        {
            var image = new Image { Source = source, Width = p.Width, Height = p.Height, Stretch = Stretch.Fill, Clip = new RectangleGeometry(new Rect(left - p.X, top - p.Y, width, height)) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            Canvas.SetLeft(image, p.X); Canvas.SetTop(image, p.Y);
            canvas.Children.Add(image);
        }
    }
}
