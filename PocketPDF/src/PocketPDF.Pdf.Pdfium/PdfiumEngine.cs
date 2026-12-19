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
    private sealed record Doc(nint Handle, nint Data, long Size, int Pages);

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
            catch (UnauthorizedAccessException) { throw new PdfEngineException(PdfErrorCode.AccessDenied); }
            catch (IOException e) when (IsSharingViolation(e)) { throw new PdfEngineException(PdfErrorCode.FileLocked); }
            catch (Exception e) when (e is IOException or OverflowException) { throw new PdfEngineException(PdfErrorCode.FileUnreadable); }
            catch (OutOfMemoryException) { throw new PdfEngineException(PdfErrorCode.ResourceExhausted); }

            var handle = LoadWithPassword(data, length, password);
            if (handle == 0) throw new PdfEngineException(MapError((uint)PdfiumNative.FPDF_GetLastError().Value, !string.IsNullOrEmpty(password)));
            var pages = PdfiumNative.FPDF_GetPageCount(handle);
            if (pages <= 0 || pages > DocumentLimits.MaxPages)
            {
                PdfiumNative.FPDF_CloseDocument(handle);
                throw new PdfEngineException(pages > DocumentLimits.MaxPages ? PdfErrorCode.TooManyPages : PdfErrorCode.NotPdfOrDamaged);
            }
            var id = ++_nextId;
            _docs[id] = new Doc(handle, data, length, pages);
            data = 0;   // now owned by the document
            return (id, pages);
        }
        finally { if (data != 0) NativeMemory.Free((void*)data); }
    }

    /// <summary>
    /// The password goes to PDFium as a NUL-terminated UTF-8 buffer that this method allocates, and wipes and frees as soon as the call returns
    /// (the marshaller's own temporary copy could not be wiped). The managed string it came from still exists until the garbage collector
    /// removes it: .NET strings cannot be overwritten, so this reduces how long the password sits in memory, it does not guarantee its removal.
    /// </summary>
    private static nint LoadWithPassword(nint data, long length, string? password)
    {
        if (string.IsNullOrEmpty(password)) return PdfiumNative.FPDF_LoadMemDocument64(data, (nuint)length, 0);
        var bytes = System.Text.Encoding.UTF8.GetBytes(password);
        var native = (nint)NativeMemory.Alloc((nuint)bytes.Length + 1);
        try
        {
            var span = new Span<byte>((void*)native, bytes.Length + 1);
            bytes.CopyTo(span); span[bytes.Length] = 0;
            return PdfiumNative.FPDF_LoadMemDocument64(data, (nuint)length, native);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(new Span<byte>((void*)native, bytes.Length + 1));
            NativeMemory.Free((void*)native);
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
        }
    }

    /// <summary>Windows: ERROR_SHARING_VIOLATION (32) and ERROR_LOCK_VIOLATION (33). Unix emulates sharing with advisory locks and reports EWOULDBLOCK (11).</summary>
    private static bool IsSharingViolation(IOException e) => (e.HResult & 0xFFFF) is 32 or 33 or 11;

    private const int BgraFormat = 4;          // FPDFBitmap_BGRA
    private const int AnnotationFlag = 0x01;   // FPDF_ANNOT: draw appearance streams only; there is no form environment, so nothing is interactive

    public (double WidthPoints, double HeightPoints) GetPageSize(int documentId, int pageIndex)
    {
        if (!Ready) throw new PdfEngineException(PdfErrorCode.EngineNotInitialized);
        var doc = Find(documentId, pageIndex);
        var page = PdfiumNative.FPDF_LoadPage(doc.Handle, pageIndex);
        if (page == 0) throw new PdfEngineException(PdfErrorCode.RenderFailed);
        try
        {
            double w = PdfiumNative.FPDF_GetPageWidthF(page), h = PdfiumNative.FPDF_GetPageHeightF(page);
            if (!(w > 0 && h > 0 && double.IsFinite(w) && double.IsFinite(h))) throw new PdfEngineException(PdfErrorCode.RenderFailed);
            return (w, h);
        }
        finally { PdfiumNative.FPDF_ClosePage(page); }
    }

    public void RenderInto(int documentId, int pageIndex, nint destination, long destinationBytes, int width, int height, int stride, int quarterTurns)
    {
        if (!Ready) throw new PdfEngineException(PdfErrorCode.EngineNotInitialized);
        // Every number is checked before PDFium or the destination is touched.
        if (destination == 0 || quarterTurns is < 0 or > 3 || !RenderLimits.ValidateBitmap(width, height, stride, destinationBytes, RenderLimits.MaxBitmapBytes))
            throw new PdfEngineException(PdfErrorCode.InvalidRequest);
        var doc = Find(documentId, pageIndex);
        var page = PdfiumNative.FPDF_LoadPage(doc.Handle, pageIndex);
        if (page == 0) throw new PdfEngineException(PdfErrorCode.RenderFailed);
        nint bitmap = 0;
        try
        {
            bitmap = PdfiumNative.FPDFBitmap_CreateEx(width, height, BgraFormat, destination, stride);   // wraps the caller's buffer; PDFium never frees it
            if (bitmap == 0) throw new PdfEngineException(PdfErrorCode.RenderFailed);
            PdfiumNative.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, new CULong(0xFFFFFFFF));          // opaque white paper
            PdfiumNative.FPDF_RenderPageBitmap(bitmap, page, 0, 0, width, height, quarterTurns, AnnotationFlag);
        }
        finally
        {
            if (bitmap != 0) PdfiumNative.FPDFBitmap_Destroy(bitmap);
            PdfiumNative.FPDF_ClosePage(page);
        }
    }

    private const int DeviceUnitsPerPoint = 16;   // FPDF_PageToDevice works in integers; 1/16 point keeps the rounding error far below a pixel

    public PdfPageSearchResult SearchPage(int documentId, int pageIndex, string query, int options)
    {
        if (!Ready) throw new PdfEngineException(PdfErrorCode.EngineNotInitialized);
        if (!SearchLimits.IsValidQuery(query) || !SearchLimits.IsValidOptions(options)) throw new PdfEngineException(PdfErrorCode.InvalidRequest);
        var doc = Find(documentId, pageIndex);
        var page = PdfiumNative.FPDF_LoadPage(doc.Handle, pageIndex);
        if (page == 0) throw new PdfEngineException(PdfErrorCode.RenderFailed);
        nint text = 0, search = 0, wide = 0;
        try
        {
            double pw = PdfiumNative.FPDF_GetPageWidthF(page), ph = PdfiumNative.FPDF_GetPageHeightF(page);
            if (!(pw > 0 && ph > 0 && double.IsFinite(pw) && double.IsFinite(ph) && pw <= RenderLimits.MaxPageEdgePoints && ph <= RenderLimits.MaxPageEdgePoints)) throw new PdfEngineException(PdfErrorCode.RenderFailed);
            int sx = (int)Math.Round(pw * DeviceUnitsPerPoint), sy = (int)Math.Round(ph * DeviceUnitsPerPoint);
            text = PdfiumNative.FPDFText_LoadPage(page);
            if (text == 0) return new PdfPageSearchResult(pageIndex, [], false);   // a page with no text layer has no matches
            wide = Marshal.StringToHGlobalUni(query);
            search = PdfiumNative.FPDFText_FindStart(text, wide, new CULong((uint)options), 0);
            if (search == 0) return new PdfPageSearchResult(pageIndex, [], false);
            var hits = new List<PdfSearchHit>();
            var truncated = false;
            while (PdfiumNative.FPDFText_FindNext(search) != 0)
            {
                if (hits.Count >= SearchLimits.MaxHitsPerPage) { truncated = true; break; }
                var rectCount = Math.Min(PdfiumNative.FPDFText_CountRects(text, PdfiumNative.FPDFText_GetSchResultIndex(search), PdfiumNative.FPDFText_GetSchCount(search)), SearchLimits.MaxRectsPerHit);
                var rects = new List<PdfRect>();
                for (var i = 0; i < rectCount; i++)
                {
                    if (PdfiumNative.FPDFText_GetRect(text, i, out var l, out var t, out var r, out var b) == 0) continue;
                    if (PdfiumNative.FPDF_PageToDevice(page, 0, 0, sx, sy, 0, l, t, out var x1, out var y1) == 0) continue;
                    if (PdfiumNative.FPDF_PageToDevice(page, 0, 0, sx, sy, 0, r, b, out var x2, out var y2) == 0) continue;
                    rects.Add(new PdfRect(Math.Min(x1, x2) / (double)DeviceUnitsPerPoint, Math.Min(y1, y2) / (double)DeviceUnitsPerPoint, Math.Max(x1, x2) / (double)DeviceUnitsPerPoint, Math.Max(y1, y2) / (double)DeviceUnitsPerPoint));
                }
                if (rects.Count > 0) hits.Add(new PdfSearchHit(rects));
            }
            return new PdfPageSearchResult(pageIndex, hits, truncated);
        }
        finally
        {
            if (search != 0) PdfiumNative.FPDFText_FindClose(search);
            if (wide != 0) Marshal.FreeHGlobal(wide);
            if (text != 0) PdfiumNative.FPDFText_ClosePage(text);
            PdfiumNative.FPDF_ClosePage(page);
        }
    }

    private const int MaxTitleBytes = 8192;   // a title needing more than this (4,095 characters) is not a heading: it is shown as empty instead of being copied

    /// <summary>
    /// Walks the bookmark tree depth first with an explicit stack (no recursion, so depth cannot exhaust the stack), skipping the first
    /// <paramref name="start"/> entries, and collects entries until the chunk is full. Everything is copied into managed values here;
    /// no native pointer leaves this method. A bookmark chain that loops back on itself is detected by remembering the nodes already seen.
    /// </summary>
    public PdfOutlineChunk GetOutlineChunk(int documentId, int start)
    {
        if (!Ready) throw new PdfEngineException(PdfErrorCode.EngineNotInitialized);
        if (!_docs.TryGetValue(documentId, out var doc)) throw new PdfEngineException(PdfErrorCode.UnknownDocument);
        if (start < 0 || start >= OutlineLimits.MaxEntries) throw new PdfEngineException(PdfErrorCode.InvalidRequest);

        var depths = new List<int>(); var pages = new List<int>(); var titles = new List<string>();
        var seen = new HashSet<nint>();
        var pending = new Stack<(nint Node, int Depth)>();   // the next sibling still to visit at each open level
        var first = PdfiumNative.FPDFBookmark_GetFirstChild(doc.Handle, 0);
        if (first != 0) pending.Push((first, 0));
        var index = 0; var visits = 0; var bytes = 0; var truncated = false; var next = -1;

        while (pending.Count > 0)
        {
            var (node, depth) = pending.Pop();
            if (++visits > OutlineLimits.MaxNodeVisits || !seen.Add(node)) { truncated |= visits > OutlineLimits.MaxNodeVisits; if (visits > OutlineLimits.MaxNodeVisits) break; continue; }
            if (index >= OutlineLimits.MaxEntries) { truncated = true; break; }

            // The sibling is looked up before the children are visited, and pushed first so it is visited after them.
            var sibling = PdfiumNative.FPDFBookmark_GetNextSibling(doc.Handle, node);
            if (sibling != 0) pending.Push((sibling, depth));

            if (index >= start)
            {
                var title = OutlineLimits.CleanTitle(ReadTitle(node));
                var cost = OutlineLimits.EstimateBytes(title);
                if (titles.Count > 0 && bytes + cost > OutlineLimits.MaxChunkBytes) { next = index; break; }   // this entry starts the next chunk
                bytes += cost;
                depths.Add(depth); pages.Add(ReadPage(doc, node)); titles.Add(title);
            }
            index++;

            if (depth + 1 >= OutlineLimits.MaxDepth)
            {
                // Deeper levels are not shown; say so instead of silently dropping them.
                if (PdfiumNative.FPDFBookmark_GetFirstChild(doc.Handle, node) != 0) truncated = true;
                continue;
            }
            var child = PdfiumNative.FPDFBookmark_GetFirstChild(doc.Handle, node);
            if (child != 0) pending.Push((child, depth + 1));
        }
        // Total is what this walk has seen so far; when the walk stopped for a full chunk, count the rest cheaply by the same rules.
        var total = next >= 0 ? CountEntries(doc, ref truncated) : index;
        return new PdfOutlineChunk([.. depths], [.. pages], [.. titles], next, total, truncated);
    }

    /// <summary>Counts entries with the same traversal and limits as the walk above, reading no titles or destinations.</summary>
    private static int CountEntries(Doc doc, ref bool truncated)
    {
        var seen = new HashSet<nint>(); var pending = new Stack<(nint Node, int Depth)>();
        var first = PdfiumNative.FPDFBookmark_GetFirstChild(doc.Handle, 0);
        if (first != 0) pending.Push((first, 0));
        int count = 0, visits = 0;
        while (pending.Count > 0)
        {
            var (node, depth) = pending.Pop();
            if (++visits > OutlineLimits.MaxNodeVisits) { truncated = true; break; }
            if (!seen.Add(node)) continue;
            if (count >= OutlineLimits.MaxEntries) { truncated = true; break; }
            var sibling = PdfiumNative.FPDFBookmark_GetNextSibling(doc.Handle, node);
            if (sibling != 0) pending.Push((sibling, depth));
            count++;
            if (depth + 1 >= OutlineLimits.MaxDepth) { if (PdfiumNative.FPDFBookmark_GetFirstChild(doc.Handle, node) != 0) truncated = true; continue; }
            var child = PdfiumNative.FPDFBookmark_GetFirstChild(doc.Handle, node);
            if (child != 0) pending.Push((child, depth + 1));
        }
        return count;
    }

    private static string ReadTitle(nint node)
    {
        var size = (long)PdfiumNative.FPDFBookmark_GetTitle(node, 0, new CULong(0)).Value;
        if (size <= 2 || size > MaxTitleBytes) return "";
        var buffer = (nint)NativeMemory.Alloc((nuint)size);
        try
        {
            var written = (long)PdfiumNative.FPDFBookmark_GetTitle(node, buffer, new CULong((uint)size)).Value;
            if (written <= 2 || written > size) return "";
            return Marshal.PtrToStringUni(buffer, (int)(written / 2) - 1);   // UTF-16LE, minus the terminator; unpaired surrogates stay as they are and are shown as the replacement glyph by the UI
        }
        finally { NativeMemory.Free((void*)buffer); }
    }

    /// <summary>The page a bookmark goes to, or NoPage. Only the destination is read; an action (a web link, a launch) is never looked at.</summary>
    private static int ReadPage(Doc doc, nint node)
    {
        var dest = PdfiumNative.FPDFBookmark_GetDest(doc.Handle, node);
        if (dest == 0) return PdfOutlineEntry.NoPage;
        var page = PdfiumNative.FPDFDest_GetDestPageIndex(doc.Handle, dest);
        return page >= 0 && page < doc.Pages ? page : PdfOutlineEntry.NoPage;
    }

    private Doc Find(int documentId, int pageIndex)
    {
        if (!_docs.TryGetValue(documentId, out var doc)) throw new PdfEngineException(PdfErrorCode.UnknownDocument);
        if (pageIndex < 0 || pageIndex >= doc.Pages) throw new PdfEngineException(PdfErrorCode.InvalidPage);
        return doc;
    }

    /// <summary>PDFium reports "password" with one code; this engine knows whether one was supplied, so it can say "needed" or "wrong".</summary>
    private static PdfErrorCode MapError(uint code, bool passwordSupplied) => code switch
    {
        2 => PdfErrorCode.FileUnreadable,
        3 => PdfErrorCode.NotPdfOrDamaged,
        4 => passwordSupplied ? PdfErrorCode.PasswordIncorrect : PdfErrorCode.PasswordRequired,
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
