using System.Windows.Input;
using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.Viewer;

public readonly record struct HighlightRect(double X, double Y, double Width, double Height, bool IsCurrent);

/// <summary>One page as the scrolling view sees it. Position and size are in display units inside the scrolled area.</summary>
public sealed class PageSlotViewModel(int pageIndex) : ObservableObject
{
    private double _x, _y, _width, _height;
    private PdfBitmap? _bitmap;
    private string? _error;
    private IReadOnlyList<HighlightRect> _highlights = [];

    public int PageIndex { get; } = pageIndex;
    public int PageNumber => PageIndex + 1;
    public double X { get => _x; set => SetProperty(ref _x, value); }
    public double Y { get => _y; set => SetProperty(ref _y, value); }
    public double Width { get => _width; set => SetProperty(ref _width, value); }
    public double Height { get => _height; set => SetProperty(ref _height, value); }
    /// <summary>The newest picture of this page, possibly at another scale (the view stretches it to Width x Height). Null until the first render arrives.</summary>
    public PdfBitmap? Bitmap { get => _bitmap; set { if (SetProperty(ref _bitmap, value)) OnPropertyChanged(nameof(IsLoading)); } }
    public string? Error { get => _error; set { if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(IsLoading)); } }
    public bool IsLoading => _bitmap is null && _error is null;
    public IReadOnlyList<HighlightRect> Highlights { get => _highlights; set => SetProperty(ref _highlights, value); }
}

public sealed class ThumbnailViewModel : ObservableObject
{
    private PdfBitmap? _bitmap;
    private bool _isSelected;

    public ThumbnailViewModel(int pageIndex, Action<int> select)
    {
        PageIndex = pageIndex;
        SelectCommand = new RelayCommand(() => select(pageIndex));
    }

    public int PageIndex { get; }
    public int PageNumber => PageIndex + 1;
    public string Label => $"Page {PageNumber}";
    public ICommand SelectCommand { get; }
    public PdfBitmap? Bitmap { get => _bitmap; set => SetProperty(ref _bitmap, value); }
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

/// <summary>One search match: the page, and its rectangles in unrotated page points.</summary>
public sealed record SearchMatch(int PageIndex, IReadOnlyList<PdfRect> Rects);
