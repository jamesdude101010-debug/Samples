namespace PocketPDF.Presentation.Printing;

/// <summary>Where and how large one page lands on one sheet. All lengths are PDF points; the origin is the top-left corner of the sheet.</summary>
public readonly record struct PagePlacement(double X, double Y, double Width, double Height, int QuarterTurns, double Scale, bool Clipped, bool Shrunk);

public static class PrintLayout
{
    /// <summary>Renders above this resolution gain nothing visible for documents and cost memory and time.</summary>
    public const double MaxDpi = 300;
    public const double MinDpi = 36;
    /// <summary>Hard limits on one rendered page, kept below the engine's own so a print request is never refused by it.</summary>
    public const long MaxPixels = 48_000_000;

    /// <summary>The sheet in points for the paper and orientation. Auto uses the orientation of <paramref name="firstPageWidth"/>/<paramref name="firstPageHeight"/>.</summary>
    public static (double Width, double Height, bool Landscape) Sheet(PaperSize paper, PrintOrientation orientation, double firstPageWidth, double firstPageHeight)
    {
        var landscape = orientation switch
        {
            PrintOrientation.Landscape => true,
            PrintOrientation.Portrait => false,
            _ => firstPageWidth > firstPageHeight,
        };
        var w = Math.Min(paper.WidthPoints, paper.HeightPoints); var h = Math.Max(paper.WidthPoints, paper.HeightPoints);
        return landscape ? (h, w, true) : (w, h, false);
    }

    /// <summary>The area the printer can actually reach on that sheet: (left, top, width, height). Margins are given for an upright sheet, so they turn with a landscape sheet.</summary>
    public static (double Left, double Top, double Width, double Height) PrintableArea(double sheetWidth, double sheetHeight, bool landscape, PrintMargins m)
    {
        var (l, t, r, b) = landscape ? (m.Bottom, m.Left, m.Top, m.Right) : (m.Left, m.Top, m.Right, m.Bottom);   // quarter turn counter-clockwise of an upright sheet
        var width = Math.Max(1, sheetWidth - l - r); var height = Math.Max(1, sheetHeight - t - b);
        return (l, t, width, height);
    }

    /// <summary>
    /// Fits one page on a sheet. Fit: as large as the printable area allows (up or down), keeping proportions. ActualSize: exactly 100%, anything that does
    /// not fit is cut off at the edge of the printable area (reported as Clipped). ShrinkOversized: 100% unless the page is bigger than the area, then as Fit.
    /// Centering applies to all three; without it the page sits at the top-left of the printable area.
    /// </summary>
    public static PagePlacement Place(double pageWidth, double pageHeight, double sheetWidth, double sheetHeight, bool landscape, PrintMargins margins, PrintScaling scaling, bool center, bool autoRotate)
    {
        if (!(pageWidth > 0 && pageHeight > 0 && sheetWidth > 0 && sheetHeight > 0)) return default;
        var (left, top, areaW, areaH) = PrintableArea(sheetWidth, sheetHeight, landscape, margins);
        var turns = 0; double w = pageWidth, h = pageHeight;
        if (scaling == PrintScaling.Fit && autoRotate)
        {
            // Rotating swaps the page's sides; take it when the page then fits at a larger scale. Ties keep the page upright.
            var upright = Math.Min(areaW / pageWidth, areaH / pageHeight);
            var turned = Math.Min(areaW / pageHeight, areaH / pageWidth);
            if (turned > upright * 1.0001) { turns = 1; w = pageHeight; h = pageWidth; }
        }
        double scale;
        var shrunk = false;
        switch (scaling)
        {
            case PrintScaling.ActualSize: scale = 1; break;
            case PrintScaling.ShrinkOversized:
                scale = Math.Min(1, Math.Min(areaW / w, areaH / h)); shrunk = scale < 1; break;
            default: scale = Math.Min(areaW / w, areaH / h); break;
        }
        var pw = w * scale; var ph = h * scale;
        var x = left + (center ? (areaW - pw) / 2 : 0);
        var y = top + (center ? (areaH - ph) / 2 : 0);
        var clipped = pw > areaW + 0.01 || ph > areaH + 0.01;
        return new PagePlacement(x, y, pw, ph, turns, scale, clipped, shrunk);
    }

    /// <summary>
    /// The resolution to render a placed page at: the printer-quality 300 dpi, lowered when the page would need more than <see cref="MaxPixels"/>
    /// (a very large page printed at actual size) and never below <see cref="MinDpi"/>. Returns 0 when even that is too large.
    /// </summary>
    public static double RenderDpi(PagePlacement p)
    {
        if (!(p.Width > 0 && p.Height > 0)) return 0;
        var dpi = MaxDpi;
        var pixels = p.Width / 72 * dpi * (p.Height / 72 * dpi);
        if (pixels > MaxPixels) dpi = Math.Floor(dpi * Math.Sqrt(MaxPixels / pixels));
        return dpi < MinDpi ? 0 : dpi;
    }

    /// <summary>The engine scale (1.0 = 72 dpi at 100%) that gives <paramref name="dpi"/> for a page placed with <see cref="PagePlacement.Scale"/>.</summary>
    public static double EngineScale(PagePlacement p, double dpi) => p.Scale * dpi / 72.0;
}
