namespace PocketPDF.Core.Pdf;

/// <summary>
/// Bitmap limits, ported from the Phase 2A spike. The check is made in floating point before any conversion or multiplication,
/// so NaN, infinity and huge values are refused instead of overflowing. Phase 2C: <see cref="TryPlan"/> is the single place that
/// decides a bitmap's size; the host and the worker both call it and must agree exactly, and <see cref="ValidateBitmap"/> checks
/// dimensions, stride and buffer size before any memory is touched.
/// </summary>
public static class RenderLimits
{
    public const long MaxPixels = 64_000_000;
    public const int MaxSide = 32_767;
    public const int BytesPerPixel = 4;                        // BGRA
    public const long MaxBitmapBytes = MaxPixels * BytesPerPixel;   // 256 MB

    /// <summary>Returns false when the size is invalid or too large. Rounds like the spike did.</summary>
    public static bool TryPixelSize(double widthPoints, double heightPoints, double scale, int quarterTurns, out int width, out int height)
    {
        width = height = 0;
        var w = Math.Max(1, Math.Round(widthPoints * scale));
        var h = Math.Max(1, Math.Round(heightPoints * scale));
        if (quarterTurns % 2 != 0) (w, h) = (h, w);
        if (!(w * h <= MaxPixels) || !(w <= MaxSide) || !(h <= MaxSide)) return false;   // negated tests also catch NaN
        width = (int)w; height = (int)h;
        return true;
    }

    public const double MinScale = 0.01;
    public const double MaxScale = 64.0;
    /// <summary>Largest page edge in points accepted from PDFium (200 inches is the PDF 1.6 limit; this allows a wide margin).</summary>
    public const double MaxPageEdgePoints = 1_000_000;

    /// <summary>Everything needed to render one page: the same numbers on both sides of the process boundary.</summary>
    public readonly record struct RenderPlan(int Width, int Height, int Stride, long Bytes, int QuarterTurns);

    public static int NormalizeQuarterTurns(int quarterTurns) => ((quarterTurns % 4) + 4) % 4;

    /// <summary>
    /// Decides the bitmap for a page. Refuses (with the error to report) a non-finite or non-positive page size, a scale outside
    /// [MinScale, MaxScale], and any result above <see cref="MaxPixels"/>, <see cref="MaxSide"/> or <paramref name="maxBitmapBytes"/>.
    /// Unlike <see cref="TryPixelSize"/> it never rounds a zero size up to one pixel.
    /// </summary>
    public static bool TryPlan(double widthPoints, double heightPoints, double scale, int quarterTurns, long maxBitmapBytes, out RenderPlan plan, out PdfErrorCode error)
    {
        plan = default; error = PdfErrorCode.None;
        if (maxBitmapBytes <= 0 || maxBitmapBytes > MaxBitmapBytes) { error = PdfErrorCode.InvalidRequest; return false; }
        if (!(widthPoints > 0 && widthPoints <= MaxPageEdgePoints && heightPoints > 0 && heightPoints <= MaxPageEdgePoints)) { error = PdfErrorCode.RenderFailed; return false; }   // negated tests also catch NaN
        if (!(scale >= MinScale && scale <= MaxScale)) { error = PdfErrorCode.RenderTooLarge; return false; }
        var turns = NormalizeQuarterTurns(quarterTurns);
        if (!TryPixelSize(widthPoints, heightPoints, scale, turns, out var w, out var h)) { error = PdfErrorCode.RenderTooLarge; return false; }
        var stride = StrideFor(w);
        var bytes = (long)stride * h;
        if (bytes > maxBitmapBytes) { error = PdfErrorCode.RenderTooLarge; return false; }
        plan = new RenderPlan(w, h, stride, bytes, turns);
        return true;
    }

    /// <summary>The row length for a tightly packed BGRA bitmap. The caller has already limited the width, so this cannot overflow.</summary>
    public static int StrideFor(int width) => checked(width * BytesPerPixel);

    /// <summary>
    /// Strict check of a bitmap description against a buffer. Dimensions must be 1..MaxSide, stride exactly width x 4 (no padding is
    /// ever produced, so a different value is a protocol violation), and stride x height must fit both the limit and the buffer.
    /// </summary>
    public static bool ValidateBitmap(int width, int height, int stride, long bufferBytes, long maxBitmapBytes)
    {
        if (width < 1 || width > MaxSide || height < 1 || height > MaxSide) return false;
        if (stride != width * BytesPerPixel) return false;                      // width <= 32,767, so the product fits an int
        if (maxBitmapBytes <= 0 || maxBitmapBytes > MaxBitmapBytes) return false;
        var bytes = (long)stride * height;
        return bytes <= maxBitmapBytes && bytes <= bufferBytes && (long)width * height <= MaxPixels;
    }
}
