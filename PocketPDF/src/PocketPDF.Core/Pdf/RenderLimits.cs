namespace PocketPDF.Core.Pdf;

/// <summary>
/// Bitmap limits, ported from the Phase 2A spike. The check is made in floating point before any conversion or multiplication,
/// so NaN, infinity and huge values are refused instead of overflowing. Nothing renders in Stage 1; this exists so the
/// worker's memory budget has a defined render reserve.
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
}
