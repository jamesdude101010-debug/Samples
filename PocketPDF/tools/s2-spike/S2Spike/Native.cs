using System.Reflection;
using System.Runtime.InteropServices;
namespace S2Spike;

// Hand-written bindings for the part of PDFium's public C API used by the spike.
// C "unsigned long" is 32 bits on Windows and 64 bits on Linux, so it is always CULong here.
internal static partial class Native
{
    private const string Lib = "pdfium";
    public static string LibraryPath = "";

    public static void Load(string path)
    {
        LibraryPath = Path.GetFullPath(path);          // only ever an explicit absolute path
        var handle = NativeLibrary.Load(LibraryPath);
        NativeLibrary.SetDllImportResolver(Assembly.GetExecutingAssembly(), (name, _, _) => name == Lib ? handle : 0);
        var config = new LibraryConfig { Version = 2 };  // no V8 isolate, no user font paths
        FPDF_InitLibraryWithConfig(in config);
    }

    public static IReadOnlyList<string> ImportNames => typeof(Native).GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
        .Where(m => m.Name.StartsWith("FPDF") || m.Name.StartsWith("FORM_")).Select(m => m.Name).Distinct().Order().ToList();

    [StructLayout(LayoutKind.Sequential)]
    internal struct LibraryConfig { public int Version; public nint UserFontPaths, Isolate; public uint EmbedderSlot; public nint Platform; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct SizeF { public float Width, Height; }

    [LibraryImport(Lib)] internal static partial void FPDF_InitLibraryWithConfig(in LibraryConfig config);
    [LibraryImport(Lib)] internal static partial void FPDF_DestroyLibrary();
    [LibraryImport(Lib)] internal static partial nint FPDF_LoadMemDocument64(nint data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);
    [LibraryImport(Lib)] internal static partial void FPDF_CloseDocument(nint document);
    [LibraryImport(Lib)] internal static partial CULong FPDF_GetLastError();
    [LibraryImport(Lib)] internal static partial int FPDF_GetPageCount(nint document);
    [LibraryImport(Lib)] internal static partial int FPDF_GetPageSizeByIndexF(nint document, int index, out SizeF size);
    [LibraryImport(Lib)] internal static partial nint FPDF_LoadPage(nint document, int index);
    [LibraryImport(Lib)] internal static partial void FPDF_ClosePage(nint page);
    [LibraryImport(Lib)] internal static partial int FPDFPage_GetRotation(nint page);
    [LibraryImport(Lib)] internal static partial nint FPDFBitmap_CreateEx(int width, int height, int format, nint firstScan, int stride);
    [LibraryImport(Lib)] internal static partial int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, CULong color);
    [LibraryImport(Lib)] internal static partial void FPDFBitmap_Destroy(nint bitmap);
    [LibraryImport(Lib)] internal static partial void FPDF_RenderPageBitmap(nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);

    [LibraryImport(Lib)] internal static partial nint FPDFText_LoadPage(nint page);
    [LibraryImport(Lib)] internal static partial void FPDFText_ClosePage(nint textPage);
    [LibraryImport(Lib)] internal static partial int FPDFText_CountChars(nint textPage);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetText(nint textPage, int start, int count, nint result);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetCharBox(nint textPage, int index, out double left, out double right, out double bottom, out double top);
    [LibraryImport(Lib)] internal static partial nint FPDFText_FindStart(nint textPage, nint findWhat, CULong flags, int startIndex);
    [LibraryImport(Lib)] internal static partial int FPDFText_FindNext(nint search);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetSchResultIndex(nint search);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetSchCount(nint search);
    [LibraryImport(Lib)] internal static partial void FPDFText_FindClose(nint search);
    [LibraryImport(Lib)] internal static partial int FPDFText_CountRects(nint textPage, int start, int count);
    [LibraryImport(Lib)] internal static partial int FPDFText_GetRect(nint textPage, int index, out double left, out double top, out double right, out double bottom);

    [LibraryImport(Lib)] internal static partial nint FPDFBookmark_GetFirstChild(nint document, nint bookmark);
    [LibraryImport(Lib)] internal static partial nint FPDFBookmark_GetNextSibling(nint document, nint bookmark);
    [LibraryImport(Lib)] internal static partial CULong FPDFBookmark_GetTitle(nint bookmark, nint buffer, CULong length);
    [LibraryImport(Lib)] internal static partial nint FPDFBookmark_GetDest(nint document, nint bookmark);
    [LibraryImport(Lib)] internal static partial int FPDFDest_GetDestPageIndex(nint document, nint dest);
    [LibraryImport(Lib)] internal static partial CULong FPDF_GetMetaText(nint document, [MarshalAs(UnmanagedType.LPUTF8Str)] string tag, nint buffer, CULong length);

    [LibraryImport(Lib)] internal static partial int FPDFDoc_GetJavaScriptActionCount(nint document);
    [LibraryImport(Lib)] internal static partial nint FPDFDOC_InitFormFillEnvironment(nint document, nint formInfo);
    [LibraryImport(Lib)] internal static partial void FPDFDOC_ExitFormFillEnvironment(nint form);
    [LibraryImport(Lib)] internal static partial void FORM_DoDocumentJSAction(nint form);
    [LibraryImport(Lib)] internal static partial void FORM_DoDocumentOpenAction(nint form);
    [LibraryImport(Lib)] internal static partial void FORM_OnAfterLoadPage(nint page, nint form);
    [LibraryImport(Lib)] internal static partial void FORM_DoPageAAction(nint page, nint form, int action);
    [LibraryImport(Lib)] internal static partial void FORM_OnBeforeClosePage(nint page, nint form);

    // Used only by the JavaScript trigger matrix (security test).
    [LibraryImport(Lib)] internal static partial void FORM_DoDocumentAAction(nint form, int type);
    [LibraryImport(Lib)] internal static partial int FORM_OnMouseMove(nint form, nint page, int modifier, double x, double y);
    [LibraryImport(Lib)] internal static partial int FORM_OnLButtonDown(nint form, nint page, int modifier, double x, double y);
    [LibraryImport(Lib)] internal static partial int FORM_OnLButtonUp(nint form, nint page, int modifier, double x, double y);
    [LibraryImport(Lib)] internal static partial int FORM_OnChar(nint form, nint page, int character, int modifier);
    [LibraryImport(Lib)] internal static partial int FORM_ForceToKillFocus(nint form);
    [LibraryImport(Lib)] internal static partial int FPDFPage_GetAnnotCount(nint page);
    [LibraryImport(Lib)] internal static partial nint FPDFPage_GetAnnot(nint page, int index);
    [LibraryImport(Lib)] internal static partial void FPDFPage_CloseAnnot(nint annot);
    [LibraryImport(Lib)] internal static partial CULong FPDFAnnot_GetFormFieldName(nint form, nint annot, nint buffer, CULong length);
    [LibraryImport(Lib)] internal static partial CULong FPDFAnnot_GetFormFieldValue(nint form, nint annot, nint buffer, CULong length);
}
