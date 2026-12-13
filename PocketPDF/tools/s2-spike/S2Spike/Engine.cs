using System.Runtime.InteropServices;
using System.Text;
namespace S2Spike;

internal sealed class PdfException(uint code, string message) : Exception(message) { public uint Code { get; } = code; }

/// <summary>Owns the file bytes and the document handle. PDFium reads the bytes until the document is closed.</summary>
internal sealed class PdfDocument : IDisposable
{
    public const long MaxPixels = 64_000_000;   // 256 MB of BGRA
    public static int LiveDocuments, LivePages;
    private nint _data;
    public nint Handle { get; private set; }

    private PdfDocument(nint data, nint handle) { _data = data; Handle = handle; LiveDocuments++; }

    public static unsafe PdfDocument Open(byte[] bytes, string? password = null)
    {
        var data = (nint)NativeMemory.Alloc((nuint)Math.Max(1, bytes.Length));
        Marshal.Copy(bytes, 0, data, bytes.Length);
        var handle = Native.FPDF_LoadMemDocument64(data, (nuint)bytes.Length, password);
        if (handle != 0) return new PdfDocument(data, handle);
        var code = (uint)Native.FPDF_GetLastError().Value;
        NativeMemory.Free((void*)data);
        throw new PdfException(code, code switch { 2 => "file", 3 => "not a PDF or damaged", 4 => "password required or wrong", 5 => "unsupported security", 6 => "page", _ => "unknown" });
    }

    private nint Live => Handle != 0 ? Handle : throw new ObjectDisposedException(nameof(PdfDocument));
    public int PageCount => Native.FPDF_GetPageCount(Live);
    public (float Width, float Height) PageSize(int index) =>
        Native.FPDF_GetPageSizeByIndexF(Live, index, out var s) != 0 ? (s.Width, s.Height) : throw new PdfException(6, "page size");

    public T WithPage<T>(int index, Func<nint, T> action)
    {
        var page = Native.FPDF_LoadPage(Live, index);
        if (page == 0) throw new PdfException(6, $"cannot load page {index}");
        LivePages++;
        try { return action(page); }
        finally { Native.FPDF_ClosePage(page); LivePages--; }
    }

    public static (int Width, int Height) PixelSize((float Width, float Height) points, double scale, int quarterTurns = 0)
    {
        var w = Math.Max(1, Math.Round(points.Width * scale));
        var h = Math.Max(1, Math.Round(points.Height * scale));
        if (quarterTurns % 2 != 0) (w, h) = (h, w);
        // Checked in floating point, before any conversion or multiplication can overflow.
        if (!(w * h <= MaxPixels) || w > 32767 || h > 32767) throw new PdfException(0, $"refused: bitmap {w}x{h} exceeds the limit");
        return ((int)w, (int)h);
    }

    /// <summary>Renders into memory owned by the caller (BGRA, stride = width * 4). PDFium only borrows it.</summary>
    public void RenderInto(int index, nint buffer, int width, int height, int quarterTurns = 0) => WithPage(index, page =>
    {
        var bitmap = Native.FPDFBitmap_CreateEx(width, height, 4 /* BGRA */, buffer, width * 4);
        if (bitmap == 0) throw new PdfException(0, "bitmap");
        try
        {
            Native.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, new CULong(0xFFFFFFFF));
            Native.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, quarterTurns, 0x01 /* annotations */);
            return 0;
        }
        finally { Native.FPDFBitmap_Destroy(bitmap); }   // does not free the caller's buffer
    });

    public (byte[] Pixels, int Width, int Height) Render(int index, double scale, int quarterTurns = 0)
    {
        var (w, h) = PixelSize(PageSize(index), scale, quarterTurns);
        var pixels = new byte[checked(w * h * 4)];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try { RenderInto(index, pin.AddrOfPinnedObject(), w, h, quarterTurns); }
        finally { pin.Free(); }
        return (pixels, w, h);
    }

    public T WithText<T>(int index, Func<nint, T> action) => WithPage(index, page =>
    {
        var text = Native.FPDFText_LoadPage(page);
        if (text == 0) throw new PdfException(0, "text page");
        try { return action(text); }
        finally { Native.FPDFText_ClosePage(text); }
    });

    public string Text(int index) => WithText(index, t =>
    {
        var count = Native.FPDFText_CountChars(t);
        if (count <= 0) return "";
        var buffer = Marshal.AllocHGlobal(checked((count + 1) * 2));
        try
        {
            var written = Native.FPDFText_GetText(t, 0, count, buffer);   // includes the terminator
            return written <= 1 ? "" : Marshal.PtrToStringUni(buffer, written - 1);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    });

    /// <summary>Reads a UTF-16LE string through PDFium's "call twice" pattern, with a size cap.</summary>
    internal static string ReadUtf16(Func<nint, CULong, CULong> read)
    {
        var bytes = (long)read(0, new CULong(0)).Value;
        if (bytes <= 2 || bytes > 1_000_000) return "";
        var buffer = Marshal.AllocHGlobal((int)bytes);
        try { read(buffer, new CULong((uint)bytes)); return Marshal.PtrToStringUni(buffer, (int)bytes / 2 - 1); }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public string Meta(string tag) { var d = Live; return ReadUtf16((b, n) => Native.FPDF_GetMetaText(d, tag, b, n)); }

    public List<(int Depth, string Title, int Page)> Outline(int maxItems = 10_000, int maxDepth = 32)
    {
        var result = new List<(int, string, int)>();
        var seen = new HashSet<nint>();                    // guards against cycles in hostile files
        void Walk(nint parent, int depth)
        {
            for (var b = Native.FPDFBookmark_GetFirstChild(Live, parent); b != 0 && result.Count < maxItems && seen.Add(b); b = Native.FPDFBookmark_GetNextSibling(Live, b))
            {
                var item = b;
                var dest = Native.FPDFBookmark_GetDest(Live, item);
                result.Add((depth, ReadUtf16((buffer, n) => Native.FPDFBookmark_GetTitle(item, buffer, n)), dest == 0 ? -1 : Native.FPDFDest_GetDestPageIndex(Live, dest)));
                if (depth + 1 < maxDepth) Walk(item, depth + 1);
            }
        }
        Walk(0, 0);
        return result;
    }

    public unsafe void Dispose()
    {
        if (Handle == 0) return;                            // safe to call twice
        Native.FPDF_CloseDocument(Handle);                  // document first, then the bytes it reads
        Handle = 0; LiveDocuments--;
        NativeMemory.Free((void*)_data); _data = 0;
    }
}
