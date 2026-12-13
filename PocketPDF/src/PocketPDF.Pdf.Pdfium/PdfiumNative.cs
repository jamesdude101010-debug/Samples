using System.Reflection;
using System.Runtime.InteropServices;

namespace PocketPDF.Pdf.Pdfium;

/// <summary>
/// The Phase 2A bindings, reduced to what Stage 1 uses. C "unsigned long" is 32 bits on Windows and 64 bits on Linux,
/// so it is always <see cref="CULong"/>. Only the worker process may call these.
/// </summary>
internal static partial class PdfiumNative
{
    private const string Lib = "pdfium";
    private static bool _resolverSet;

    public static readonly string[] RequiredExports =
        ["FPDF_InitLibraryWithConfig", "FPDF_DestroyLibrary", "FPDF_LoadMemDocument64", "FPDF_CloseDocument", "FPDF_GetLastError", "FPDF_GetPageCount"];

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
}
