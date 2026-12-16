using System.Reflection;
using System.Runtime.InteropServices;

namespace PocketPDF.Pdf.Pdfium;

/// <summary>
/// The Phase 2A bindings, reduced to what Stage 1 and the Phase 2C render path use. C "unsigned long" is 32 bits on Windows and 64 bits on Linux,
/// so it is always <see cref="CULong"/>. Only the worker process may call these.
/// </summary>
internal static partial class PdfiumNative
{
    private const string Lib = "pdfium";
    private static bool _resolverSet;

    public static readonly string[] RequiredExports =
        ["FPDF_InitLibraryWithConfig", "FPDF_DestroyLibrary", "FPDF_LoadMemDocument64", "FPDF_CloseDocument", "FPDF_GetLastError", "FPDF_GetPageCount",
         "FPDF_LoadPage", "FPDF_ClosePage", "FPDF_GetPageWidthF", "FPDF_GetPageHeightF", "FPDFBitmap_CreateEx", "FPDFBitmap_FillRect", "FPDFBitmap_Destroy", "FPDF_RenderPageBitmap",
         "FPDFText_LoadPage", "FPDFText_ClosePage", "FPDFText_FindStart", "FPDFText_FindNext", "FPDFText_GetSchResultIndex", "FPDFText_GetSchCount", "FPDFText_FindClose", "FPDFText_CountRects", "FPDFText_GetRect", "FPDF_PageToDevice"];

    /// <summary>Loads an explicit absolute path. The library search path is never used.</summary>
    /// <summary>Number of times a native load was attempted in this process. Lets tests prove that a refused hash never reaches the loader.</summary>
    internal static int LoadAttempts;

    public static bool TryLoad(string absolutePath)
    {
        Interlocked.Increment(ref LoadAttempts);
        if (_resolverSet || !NativeLibrary.TryLoad(absolutePath, out var handle)) return false;
        if (RequiredExports.Any(name => !NativeLibrary.TryGetExport(handle, name, out _))) return false;
        NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), (name, _, _) => name == Lib ? handle : 0);
        _resolverSet = true;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct LibraryConfig { public int Version; public nint UserFontPaths, Isolate; public uint EmbedderSlot; public nint Platform; }

    [LibraryImport(Lib)] internal static partial void FPDF_InitLibraryWithConfig(in LibraryConfig config);
    [LibraryImport(Lib)] internal static partial void FPDF_DestroyLibrary();
    [LibraryImport(Lib)] internal static partial nint FPDF_LoadMemDocument64(nint data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);
    [LibraryImport(Lib)] internal static partial void FPDF_CloseDocument(nint document);
    [LibraryImport(Lib)] internal static partial CULong FPDF_GetLastError();
    [LibraryImport(Lib)] internal static partial int FPDF_GetPageCount(nint document);

    // Phase 2C (render path). Same signatures as the Phase 2A spike, which ran them on Linux and Windows. No form environment, no text or annotation-editing APIs.
    [LibraryImport(Lib)] internal static partial nint FPDF_LoadPage(nint document, int index);
    [LibraryImport(Lib)] internal static partial void FPDF_ClosePage(nint page);
    [LibraryImport(Lib)] internal static partial float FPDF_GetPageWidthF(nint page);
    [LibraryImport(Lib)] internal static partial float FPDF_GetPageHeightF(nint page);
    [LibraryImport(Lib)] internal static partial nint FPDFBitmap_CreateEx(int width, int height, int format, nint firstScan, int stride);
    [LibraryImport(Lib)] internal static partial int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, CULong color);
    [LibraryImport(Lib)] internal static partial void FPDFBitmap_Destroy(nint bitmap);
    [LibraryImport(Lib)] internal static partial void FPDF_RenderPageBitmap(nint bitmap, nint page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    // Text search (viewer step). The same functions the Phase 2A spike used for its search check; no text is ever returned to the host, only rectangles.
    [LibraryImport(Lib)] internal static partial nint FPDFText_LoadPage(nint page);
    [LibraryImport(Lib)] internal static partial void FPDFText_ClosePage(nint textPage);
    [LibraryImport(Lib)] internal static partial nint FPDFText_FindStart(nint textPage, nint findWhat, CULong flags, int startIndex);
    [LibraryImport(Lib)] internal static partial int FPDFText_FindNext(nint search);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetSchResultIndex(nint search);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetSchCount(nint search);
    [LibraryImport(Lib)] internal static partial void FPDFText_FindClose(nint search);
    [LibraryImport(Lib)] internal static partial int FPDFText_CountRects(nint textPage, int start, int count);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetRect(nint textPage, int index, out double left, out double top, out double right, out double bottom);
    [LibraryImport(Lib)] internal static partial int FPDF_PageToDevice(nint page, int startX, int startY, int sizeX, int sizeY, int rotate, double pageX, double pageY, out int deviceX, out int deviceY);
}
