namespace PocketPDF.Core.Settings;

/// <summary>Window bounds in device-independent units.</summary>
public sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool IsMaximized)
{
    // Small enough for 1920x1080 at 200% scaling (960x540 units, less the taskbar).
    public const double MinWidth = 800;
    public const double MinHeight = 480;

    /// <summary>Limits a window size to the available area, even when that is below the usual minimum.</summary>
    public static (double Width, double Height) FitSize(double width, double height, double areaWidth, double areaHeight) =>
        (Math.Min(Math.Max(width, MinWidth), areaWidth), Math.Min(Math.Max(height, MinHeight), areaHeight));

    /// <summary>True when the values are finite and enough of the title area lies on the virtual desktop to be dragged.</summary>
    public bool IsVisibleOn(double areaLeft, double areaTop, double areaWidth, double areaHeight)
    {
        if (!double.IsFinite(Left) || !double.IsFinite(Top) || !double.IsFinite(Width) || !double.IsFinite(Height)) return false;
        if (Width < 200 || Height < 150) return false;
        var overlapX = Math.Min(Left + Width, areaLeft + areaWidth) - Math.Max(Left, areaLeft);
        return overlapX >= 120 && Top >= areaTop - 8 && Top <= areaTop + areaHeight - 40;
    }
}
