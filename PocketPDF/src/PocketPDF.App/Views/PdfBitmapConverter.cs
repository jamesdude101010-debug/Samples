using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Desktop.Views;

/// <summary>Turns a rendered page (BGRA bytes from the worker) into a frozen image. Each bitmap is converted once and remembered while it is alive.</summary>
public sealed class PdfBitmapConverter : IValueConverter
{
    private static readonly ConditionalWeakTable<PdfBitmap, BitmapSource> Converted = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not PdfBitmap bitmap) return DependencyProperty.UnsetValue;
        if (Converted.TryGetValue(bitmap, out var existing)) return existing;
        var source = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, PixelFormats.Bgra32, null, bitmap.Bgra, bitmap.Stride);
        source.Freeze();
        Converted.Add(bitmap, source);
        return source;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
