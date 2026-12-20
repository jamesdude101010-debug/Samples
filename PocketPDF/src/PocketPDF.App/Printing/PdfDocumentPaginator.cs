// The WPF base class declares Source without a nullable annotation; this file turns nullable analysis off so the override is not a warning.
#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PocketPDF.Presentation.Printing;

namespace PocketPDF.Desktop.Printing;

/// <summary>
/// Gives the Windows print system one page at a time. WPF asks for page n when it is ready to write it, so only one rendered bitmap is alive at a time and
/// a cancelled job stops asking. Runs on the job's own thread, never the UI thread. NOT VERIFIED on Windows.
/// </summary>
internal sealed class PdfDocumentPaginator(IPrintPageSource source, PrintMargins margins, CancellationToken ct, Action<int> pageReady) : DocumentPaginator
{
    private const double PointToDip = 96.0 / 72.0;

    public override bool IsPageCountValid => true;
    public override int PageCount => source.Count;
    public override Size PageSize { get => new(source.SheetWidthPoints * PointToDip, source.SheetHeightPoints * PointToDip); set { } }
    public override IDocumentPaginatorSource Source => null;

    public override DocumentPage GetPage(int pageNumber)
    {
        ct.ThrowIfCancellationRequested();
        var page = source.GetPage(pageNumber, ct);
        var bitmap = page.Bitmap;
        var image = BitmapSource.Create(bitmap.Width, bitmap.Height, 96, 96, PixelFormats.Bgr32, null, bitmap.Bgra, bitmap.Stride);   // Bgr32: the alpha byte is ignored, the page is opaque
        image.Freeze();

        var p = page.Placement;
        var (areaLeft, areaTop, areaWidth, areaHeight) = PrintLayout.PrintableArea(source.SheetWidthPoints, source.SheetHeightPoints, source.Landscape, margins);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new RectangleGeometry(new Rect(areaLeft * PointToDip, areaTop * PointToDip, areaWidth * PointToDip, areaHeight * PointToDip)));   // nothing is drawn where the printer cannot print
            dc.DrawImage(image, new Rect(p.X * PointToDip, p.Y * PointToDip, p.Width * PointToDip, p.Height * PointToDip));
            dc.Pop();
        }
        var size = PageSize;
        pageReady(pageNumber + 1);
        return new DocumentPage(visual, size, new Rect(size), new Rect(size));
    }
}
