using System.Runtime.InteropServices;
using System.Security.Cryptography;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Pdf.Pdfium;

/// <summary>
/// PDFium adapter. One instance per worker process, used from one thread only. The file is opened read-only and never
/// written. The document owns a native copy of the file bytes; they are freed after the document is closed.
/// No form-fill environment and no JavaScript platform are ever created (see docs/PHASE2_S2_SECURITY_AUDIT.md).
/// </summary>
public sealed unsafe class PdfiumEngine : IPdfEngine
{
    private sealed record Doc(nint Handle, nint Data, long Size);

    private readonly Dictionary<int, Doc> _docs = [];
    private int _nextId;
    private bool _initialized, _disposed;

    public bool Ready => _initialized && !_disposed;
    public int OpenDocuments => _docs.Count;
    public long NativeBytes => _docs.Values.Sum(d => d.Size);

    /// <summary>Expected and actual hash of the last verification, for diagnostics. Hashes only: no path, no file content.</summary>
    public string? LastIntegrityDiagnostic { get; private set; }

    /// <summary>
    /// Loads the library only after its SHA-256 matches. The hash is mandatory: missing, empty, wrong-length or non-hex values are
    /// rejected before the file is even opened. The file is held open with write and delete sharing denied while it is hashed and
    /// loaded, so on Windows it cannot be swapped between the check and the load.
    /// </summary>
    public void Initialize(string libraryPath, string? expectedSha256)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(PdfiumEngine));
        if (_initialized) throw new PdfEngineException(PdfErrorCode.EngineAlreadyInitialized);
        if (!Sha256Pin.TryParse(expectedSha256, out var expected)) throw new PdfEngineException(PdfErrorCode.IntegrityHashInvalid);
        if (string.IsNullOrEmpty(libraryPath) || !Path.IsPathFullyQualified(libraryPath) || libraryPath.Contains('\0') || !File.Exists(libraryPath))
            throw new PdfEngineException(PdfErrorCode.EngineLoadFailed);
        FileStream hold;
        try { hold = new FileStream(libraryPath, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new PdfEngineException(PdfErrorCode.EngineLoadFailed); }
        using (hold)
        {
            var actual = Sha256Pin.Compute(hold);
            LastIntegrityDiagnostic = $"expected={expected.Value} actual={actual}";
            // Compared and refused before any native loading call is made.
            if (!string.Equals(actual, expected.Value, StringComparison.Ordinal)) throw new PdfEngineException(PdfErrorCode.IntegrityCheckFailed);
            if (!PdfiumNative.TryLoad(libraryPath)) throw new PdfEngineException(PdfErrorCode.EngineLoadFailed);
        }
        var config = new PdfiumNative.LibraryConfig { Version = 2 };   // no V8 isolate, no user font paths
        PdfiumNative.FPDF_InitLibraryWithConfig(in config);
        _initialized = true;
    }

    public (int DocumentId, int PageCount) Open(string path, string? password, long maxFileBytes, int maxDocuments, long maxAggregateBytes)
    {
        if (!Ready) throw new PdfEngineException(PdfErrorCode.EngineNotInitialized);
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || path.Contains('\0')) throw new PdfEngineException(PdfErrorCode.InvalidRequest);
        if (_docs.Count >= Math.Max(1, maxDocuments)) throw new PdfEngineException(PdfErrorCode.TooManyDocuments);

        nint data = 0;
        try
        {
            long length;
            try
            {
                using var file = new FileStream(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read, Options = FileOptions.SequentialScan });
                length = file.Length;
                // Limits are mandatory: zero or negative means the request is malformed, never "unlimited".
                if (maxFileBytes <= 0 || maxFileBytes > WorkerLimits.HardMaxFileBytes || maxAggregateBytes <= 0) throw new PdfEngineException(PdfErrorCode.InvalidRequest);
                if (length > maxFileBytes) throw new PdfEngineException(PdfErrorCode.FileTooLarge);
                // Admission: refuse before allocating anything if the aggregate budget has no room.
                if (length > maxAggregateBytes - NativeBytes) throw new PdfEngineException(PdfErrorCode.ResourceExhausted);
                data = (nint)NativeMemory.Alloc((nuint)Math.Max(1, length));
                var span = new Span<byte>((void*)data, checked((int)length));   // limit < 2 GiB, so the cast is safe
                file.ReadExactly(span);
            }
            catch (FileNotFoundException) { throw new PdfEngineException(PdfErrorCode.FileNotFound); }
            catch (DirectoryNotFoundException) { throw new PdfEngineException(PdfErrorCode.FileNotFound); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OverflowException) { throw new PdfEngineException(PdfErrorCode.FileUnreadable); }
            catch (OutOfMemoryException) { throw new PdfEngineException(PdfErrorCode.ResourceExhausted); }

            var handle = PdfiumNative.FPDF_LoadMemDocument64(data, (nuint)length, string.IsNullOrEmpty(password) ? null : password);
            if (handle == 0) throw new PdfEngineException(MapError((uint)PdfiumNative.FPDF_GetLastError().Value));
            if (PdfiumNative.FPDF_GetPageCount(handle) is var pages && pages <= 0)
            {
                PdfiumNative.FPDF_CloseDocument(handle);
                throw new PdfEngineException(PdfErrorCode.NotPdfOrDamaged);
            }
            var id = ++_nextId;
            _docs[id] = new Doc(handle, data, length);
            data = 0;   // now owned by the document
            return (id, pages);
        }
        finally { if (data != 0) NativeMemory.Free((void*)data); }
    }

    private static PdfErrorCode MapError(uint code) => code switch
    {
        2 => PdfErrorCode.FileUnreadable,
        3 => PdfErrorCode.NotPdfOrDamaged,
        4 => PdfErrorCode.PasswordRequiredOrIncorrect,
        5 => PdfErrorCode.UnsupportedSecurity,
        _ => PdfErrorCode.Internal,
    };

    public void Close(int documentId)
    {
        if (!_docs.Remove(documentId, out var doc)) throw new PdfEngineException(PdfErrorCode.UnknownDocument);
        Free(doc);
    }

    private static void Free(Doc doc)
    {
        PdfiumNative.FPDF_CloseDocument(doc.Handle);   // the document first, then the bytes it reads
        NativeMemory.Free((void*)doc.Data);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var doc in _docs.Values) Free(doc);
        _docs.Clear();
        if (_initialized) PdfiumNative.FPDF_DestroyLibrary();
    }
}
