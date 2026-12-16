using PocketPDF.Core.Pdf;

namespace PocketPDF.Presentation.Viewer;

public enum ViewMode { Continuous, SinglePage }
public enum ZoomMode { Custom, FitWidth, FitPage }

/// <summary>Pure layout and zoom arithmetic for the viewer. No UI types, so every rule is unit tested.</summary>
public static class ViewerMath
{
    /// <summary>1.0 = 100% = 96 device-independent units per inch, so one PDF point (1/72 inch) is 96/72 units.</summary>
    public const double UnitsPerPointAt100 = 96.0 / 72.0;
    public const double MinZoom = 0.1, MaxZoom = 8.0;
    public const double PageGap = 12, Margin = 16, ScrollbarAllowance = 20;
    /// <summary>Largest bitmap drawn for the screen. A page that would need more is drawn smaller and stretched, so one page can never fill the memory budget.</summary>
    public const long MaxDisplayPixels = 24_000_000;

    public static readonly double[] ZoomSteps = [0.1, 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 3.0, 4.0, 6.0, 8.0];

    public static double ClampZoom(double zoom) => double.IsFinite(zoom) ? Math.Clamp(zoom, MinZoom, MaxZoom) : 1.0;

    public static double NextZoomIn(double zoom) { foreach (var s in ZoomSteps) if (s > zoom + 1e-6) return s; return MaxZoom; }
    public static double NextZoomOut(double zoom) { for (var i = ZoomSteps.Length - 1; i >= 0; i--) if (ZoomSteps[i] < zoom - 1e-6) return ZoomSteps[i]; return MinZoom; }

    /// <summary>A page's displayed size in points after rotating by quarter turns.</summary>
    public static (double W, double H) Rotated(double w, double h, int turns) => (turns & 1) == 0 ? (w, h) : (h, w);

    public static double FitWidthZoom(double pageW, double pageH, int turns, double viewportWidth)
    {
        var (w, _) = Rotated(pageW, pageH, turns);
        if (!(w > 0) || !(viewportWidth > 0)) return 1.0;
        return ClampZoom((viewportWidth - 2 * Margin - ScrollbarAllowance) / w / UnitsPerPointAt100);
    }

    public static double FitPageZoom(double pageW, double pageH, int turns, double viewportWidth, double viewportHeight)
    {
        var (w, h) = Rotated(pageW, pageH, turns);
        if (!(w > 0) || !(h > 0) || !(viewportWidth > 0) || !(viewportHeight > 0)) return 1.0;
        var byWidth = (viewportWidth - 2 * Margin - ScrollbarAllowance) / w;
        var byHeight = (viewportHeight - 2 * Margin) / h;
        return ClampZoom(Math.Min(byWidth, byHeight) / UnitsPerPointAt100);
    }

    /// <summary>
    /// The pixels-per-point scale to ask PDFium for: what the screen needs, never above the library's limits, and never a bitmap above
    /// <see cref="MaxDisplayPixels"/>. When it is clamped the picture is stretched to the page's real size on screen.
    /// </summary>
    public static double RenderScale(double pageW, double pageH, int turns, double wantedPixelsPerPoint)
    {
        var scale = double.IsFinite(wantedPixelsPerPoint) ? wantedPixelsPerPoint : 1.0;
        scale = Math.Clamp(scale, RenderLimits.MinScale, RenderLimits.MaxScale);
        var (w, h) = Rotated(pageW, pageH, turns);
        if (w > 0 && h > 0)
        {
            var limit = Math.Sqrt(MaxDisplayPixels / (w * h));
            if (scale > limit) scale = Math.Max(limit * 0.98, RenderLimits.MinScale);   // a little under, so rounding up to whole pixels stays inside
        }
        return Math.Round(scale, 2) is var r && r > 0 ? r : RenderLimits.MinScale;
    }

    /// <summary>Scale for a thumbnail that is about <paramref name="targetWidth"/> pixels wide.</summary>
    public static double ThumbnailScale(double pageW, double pageH, int turns, double targetWidth)
    {
        var (w, h) = Rotated(pageW, pageH, turns);
        return RenderScale(pageW, pageH, turns, w > 0 ? targetWidth / w : 1.0);
    }

    /// <summary>Rotates a rectangle given in an unrotated page (top-left origin, size pageW x pageH) by clockwise quarter turns.</summary>
    public static PdfRect RotateRect(PdfRect r, double pageW, double pageH, int turns)
    {
        switch (((turns % 4) + 4) % 4)
        {
            case 1: return new PdfRect(pageH - r.Bottom, r.Left, pageH - r.Top, r.Right);
            case 2: return new PdfRect(pageW - r.Right, pageH - r.Bottom, pageW - r.Left, pageH - r.Top);
            case 3: return new PdfRect(r.Top, pageW - r.Right, r.Bottom, pageW - r.Left);
            default: return r;
        }
    }
}

/// <summary>Where each page sits in the scrolled area, in device-independent units. Pages are stacked and centred; recomputed whenever sizes, zoom, rotation or the viewport width change.</summary>
public sealed class PageLayout
{
    private readonly double[] _tops;
    private readonly double[] _heights;
    private readonly double[] _widths;

    public int Count { get; }
    public double ExtentWidth { get; }
    public double ExtentHeight { get; }

    /// <param name="sizes">Each page's size in points, unrotated.</param>
    /// <param name="pixelsPerPoint">Display units per point (zoom x 96/72).</param>
    public PageLayout(IReadOnlyList<(double W, double H)> sizes, int turns, double pixelsPerPoint, double viewportWidth)
    {
        Count = sizes.Count;
        _tops = new double[Count]; _heights = new double[Count]; _widths = new double[Count];
        var y = ViewerMath.Margin; double maxW = 0;
        for (var i = 0; i < Count; i++)
        {
            var (w, h) = ViewerMath.Rotated(sizes[i].W, sizes[i].H, turns);
            _widths[i] = Math.Max(1, w * pixelsPerPoint); _heights[i] = Math.Max(1, h * pixelsPerPoint);
            _tops[i] = y; y += _heights[i] + ViewerMath.PageGap; maxW = Math.Max(maxW, _widths[i]);
        }
        ExtentHeight = Count == 0 ? 0 : y - ViewerMath.PageGap + ViewerMath.Margin;
        ExtentWidth = Math.Max(viewportWidth, maxW + 2 * ViewerMath.Margin);
    }

    public double Top(int page) => _tops[page];
    public double Height(int page) => _heights[page];
    public double Width(int page) => _widths[page];
    public double Left(int page) => Math.Max(ViewerMath.Margin, (ExtentWidth - _widths[page]) / 2);

    /// <summary>First and last page that intersect [offset - before, offset + viewport + after]. Empty layout gives (0, -1).</summary>
    public (int First, int Last) Visible(double offset, double viewportHeight, double before = 0, double after = 0)
    {
        if (Count == 0) return (0, -1);
        double lo = offset - before, hi = offset + viewportHeight + after;
        var first = PageAt(lo); var last = PageAt(hi);
        return (first, last);
    }

    /// <summary>The page whose band (page plus the gap below it) contains y; clamped to the first and last page.</summary>
    public int PageAt(double y)
    {
        if (Count == 0) return 0;
        int lo = 0, hi = Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (_tops[mid] <= y) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    /// <summary>The page with the most visible area (ties go to the earlier page), which is the one called "current".</summary>
    public int MostVisible(double offset, double viewportHeight)
    {
        if (Count == 0) return 0;
        var (first, last) = Visible(offset, viewportHeight);
        int best = first; double bestArea = -1;
        for (var p = first; p <= last; p++)
        {
            var area = Math.Min(_tops[p] + _heights[p], offset + viewportHeight) - Math.Max(_tops[p], offset);
            if (area > bestArea + 1e-6) { bestArea = area; best = p; }
        }
        return best;
    }
}
