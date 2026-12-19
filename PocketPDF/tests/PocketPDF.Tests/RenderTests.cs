using System.Runtime.InteropServices;
using PocketPDF.Application;
using PocketPDF.Core.Pdf;
using PocketPDF.Worker;

namespace PocketPDF.Tests;

/// <summary>
/// Phase 2C render path, everything that needs no PDFium: limits, plans, bitmap validation, the shared buffer, the protocol and the
/// worker host driven by a fake engine. Real rendering is covered by the native tests (POCKETPDF_PDFIUM_PATH).
/// </summary>
public sealed class RenderTests
{
    private const long Big = RenderLimits.MaxBitmapBytes;

    // ---------------------------------------------------------------- plan and validation

    [Test] public void R01_plan_for_a_letter_page()
    {
        Check.True(RenderLimits.TryPlan(612, 792, 1, 0, Big, out var p, out var e));
        Check.Equal(PdfErrorCode.None, e);
        Check.Equal(612, p.Width); Check.Equal(792, p.Height); Check.Equal(612 * 4, p.Stride); Check.Equal(612L * 792 * 4, p.Bytes);
        Check.True(RenderLimits.TryPlan(612, 792, 2, 0, Big, out p, out _));
        Check.Equal(1224, p.Width); Check.Equal(1584, p.Height);
    }

    [Test] public void R02_quarter_turns_swap_the_sides_and_are_normalised()
    {
        Check.True(RenderLimits.TryPlan(100, 200, 1, 1, Big, out var p, out _));
        Check.Equal(200, p.Width); Check.Equal(100, p.Height); Check.Equal(1, p.QuarterTurns);
        Check.True(RenderLimits.TryPlan(100, 200, 1, -1, Big, out p, out _)); Check.Equal(3, p.QuarterTurns);
        Check.True(RenderLimits.TryPlan(100, 200, 1, 6, Big, out p, out _)); Check.Equal(2, p.QuarterTurns);
        Check.Equal(0, RenderLimits.NormalizeQuarterTurns(int.MinValue + 4 - 4 + 0)); // int.MinValue is a multiple of 4
        Check.Equal(3, RenderLimits.NormalizeQuarterTurns(int.MaxValue));
    }

    [Test] public void R03_plan_refuses_unusable_sizes_scales_and_limits()
    {
        void Refused(double w, double h, double s, long max, PdfErrorCode code)
        {
            Check.True(!RenderLimits.TryPlan(w, h, s, 0, max, out var p, out var e));
            Check.Equal(code, e);
            Check.Equal(0, p.Width);   // nothing half-filled
        }
        Refused(double.NaN, 100, 1, Big, PdfErrorCode.RenderFailed);
        Refused(100, double.PositiveInfinity, 1, Big, PdfErrorCode.RenderFailed);
        Refused(0, 100, 1, Big, PdfErrorCode.RenderFailed);
        Refused(100, -1, 1, Big, PdfErrorCode.RenderFailed);
        Refused(RenderLimits.MaxPageEdgePoints + 1, 100, 1, Big, PdfErrorCode.RenderFailed);
        Refused(100, 100, 0, Big, PdfErrorCode.RenderTooLarge);
        Refused(100, 100, double.NaN, Big, PdfErrorCode.RenderTooLarge);
        Refused(100, 100, double.PositiveInfinity, Big, PdfErrorCode.RenderTooLarge);
        Refused(100, 100, RenderLimits.MinScale / 2, Big, PdfErrorCode.RenderTooLarge);
        Refused(100, 100, RenderLimits.MaxScale * 2, Big, PdfErrorCode.RenderTooLarge);
        Refused(8000, 8001, 1, Big, PdfErrorCode.RenderTooLarge);             // one row over the pixel limit
        Refused(612, 792, 1, 612L * 792 * 4 - 1, PdfErrorCode.RenderTooLarge);  // one byte under what it needs
        Refused(100, 100, 1, 0, PdfErrorCode.InvalidRequest);
        Refused(100, 100, 1, -5, PdfErrorCode.InvalidRequest);
        Refused(100, 100, 1, Big + 1, PdfErrorCode.InvalidRequest);
        Check.True(RenderLimits.TryPlan(8000, 8000, 1, 0, Big, out _, out _));   // exactly the limit is allowed
        Check.True(RenderLimits.TryPlan(612, 792, 1, 0, 612L * 792 * 4, out _, out _));
    }

    [Test] public void R04_bitmap_description_is_validated_strictly()
    {
        Check.True(RenderLimits.ValidateBitmap(10, 10, 40, 400, Big));
        Check.True(!RenderLimits.ValidateBitmap(0, 10, 0, 400, Big));
        Check.True(!RenderLimits.ValidateBitmap(10, 0, 40, 400, Big));
        Check.True(!RenderLimits.ValidateBitmap(-10, 10, -40, 400, Big));
        Check.True(!RenderLimits.ValidateBitmap(10, -10, 40, 400, Big));
        Check.True(!RenderLimits.ValidateBitmap(10, 10, 41, 410, Big));      // padded rows are never produced
        Check.True(!RenderLimits.ValidateBitmap(10, 10, 39, 400, Big));      // short stride
        Check.True(!RenderLimits.ValidateBitmap(10, 10, 40, 399, Big));      // buffer one byte too small
        Check.True(!RenderLimits.ValidateBitmap(10, 10, 40, 400, 399));      // over the allowed bytes
        Check.True(!RenderLimits.ValidateBitmap(10, 10, 40, 400, 0));
        Check.True(!RenderLimits.ValidateBitmap(10, 10, 40, 400, Big + 1));
        Check.True(!RenderLimits.ValidateBitmap(RenderLimits.MaxSide + 1, 1, (RenderLimits.MaxSide + 1) * 4, 1L << 40, Big));
        Check.True(!RenderLimits.ValidateBitmap(1, RenderLimits.MaxSide + 1, 4, 1L << 40, Big));
        Check.True(!RenderLimits.ValidateBitmap(int.MaxValue, int.MaxValue, int.MaxValue, long.MaxValue, Big));   // no overflow, no exception
        Check.True(!RenderLimits.ValidateBitmap(RenderLimits.MaxSide, RenderLimits.MaxSide, RenderLimits.MaxSide * 4, long.MaxValue, Big));   // 1 gigapixel
    }

    [Test] public void R05_a_bitmap_object_cannot_disagree_with_its_pixels()
    {
        var ok = new PdfBitmap(2, 3, 8, new byte[24]);
        Check.Equal(2, ok.Width); Check.Equal(24, ok.Bgra.Length);
        void Refused(Func<PdfBitmap> make) { try { make(); } catch (ArgumentException) { return; } throw new Exception("Expected ArgumentException."); }
        Refused(() => new PdfBitmap(2, 3, 8, new byte[23]));
        Refused(() => new PdfBitmap(2, 3, 8, new byte[25]));
        Refused(() => new PdfBitmap(2, 3, 9, new byte[27]));
        Refused(() => new PdfBitmap(0, 3, 0, []));
        Refused(() => new PdfBitmap(2, 0, 8, []));
    }

    // ---------------------------------------------------------------- shared buffer

    [Test] public void R06_shared_names_are_strict_so_a_name_can_never_be_a_path()
    {
        Check.True(SharedBitmapBuffer.IsValidName(SharedBitmapBuffer.NewName()));
        Check.True(!SharedBitmapBuffer.IsValidName(null));
        Check.True(!SharedBitmapBuffer.IsValidName(""));
        Check.True(!SharedBitmapBuffer.IsValidName("../etc/passwd"));
        Check.True(!SharedBitmapBuffer.IsValidName("pocketpdf-" + new string('a', 31)));
        Check.True(!SharedBitmapBuffer.IsValidName("pocketpdf-" + new string('a', 33)));
        Check.True(!SharedBitmapBuffer.IsValidName("pocketpdf-" + new string('A', 32)));
        Check.True(!SharedBitmapBuffer.IsValidName("pocketpdf-" + new string('a', 31) + "/"));
        Check.True(!SharedBitmapBuffer.IsValidName("other-" + new string('a', 36)));
        Check.True(!SharedBitmapBuffer.IsValidName("pocketpdf-" + new string('a', 32) + "\n"));
        Check.True(SharedBitmapBuffer.NewName() != SharedBitmapBuffer.NewName());
    }

    [Test] public void R07_a_buffer_carries_bytes_between_two_handles_and_is_removed()
    {
        var name = SharedBitmapBuffer.NewName();
        var host = SharedBitmapBuffer.Create(name, 4096);
        var path = OperatingSystem.IsWindows() ? null : Path.Combine(Directory.Exists("/dev/shm") ? "/dev/shm" : Path.GetTempPath(), name);
        try
        {
            if (path is not null) Check.True(File.Exists(path));
            using (var worker = SharedBitmapBuffer.Open(name, 4096))
            {
                var pattern = Enumerable.Range(0, 4096).Select(i => (byte)(i * 7)).ToArray();
                Marshal.Copy(pattern, 0, worker.Pointer, pattern.Length);   // what the worker's PDFium does, in effect
                var read = host.CopyOut(4096);
                Check.True(read.AsSpan().SequenceEqual(pattern));
                Check.Equal(10, host.CopyOut(10).Length);
            }
            if (path is not null) Check.True(File.Exists(path));   // the worker closing its handle does not remove the host's buffer
        }
        finally { host.Dispose(); }
        if (path is not null) Check.True(!File.Exists(path));
        host.Dispose();   // twice is harmless
        try { _ = host.Pointer; throw new Exception("Expected ObjectDisposedException."); } catch (ObjectDisposedException) { }
    }

    [Test] public void R08_a_buffer_refuses_wrong_sizes_duplicates_missing_and_oversized_requests()
    {
        void Throws<T>(Action a) where T : Exception { try { a(); } catch (T) { return; } catch (Exception e) { throw new Exception($"Expected {typeof(T).Name} but got {e.GetType().Name}."); } throw new Exception($"Expected {typeof(T).Name}."); }
        Throws<ArgumentException>(() => SharedBitmapBuffer.Create("not-a-valid-name", 100));
        Throws<ArgumentOutOfRangeException>(() => SharedBitmapBuffer.Create(SharedBitmapBuffer.NewName(), 0));
        Throws<ArgumentOutOfRangeException>(() => SharedBitmapBuffer.Create(SharedBitmapBuffer.NewName(), RenderLimits.MaxBitmapBytes + 1));
        Throws<ArgumentException>(() => SharedBitmapBuffer.Open("../x", 100));
        Throws<IOException>(() => SharedBitmapBuffer.Open(SharedBitmapBuffer.NewName(), 100));   // nobody created it
        var name = SharedBitmapBuffer.NewName();
        using var host = SharedBitmapBuffer.Create(name, 1000);
        Throws<IOException>(() => SharedBitmapBuffer.Create(name, 1000));                        // never silently reuses a name
        if (!OperatingSystem.IsWindows())
        {
            Throws<IOException>(() => SharedBitmapBuffer.Open(name, 2000));                      // larger than what exists
            Throws<IOException>(() => SharedBitmapBuffer.Open(name, 500));                       // smaller: sizes must agree exactly
        }
        Throws<ArgumentOutOfRangeException>(() => host.CopyOut(1001));
        Throws<ArgumentOutOfRangeException>(() => host.CopyOut(-1));
    }

    // ---------------------------------------------------------------- protocol

    [Test] public async Task R09_render_messages_round_trip_and_carry_no_pixels()
    {
        var req = new WorkerRequest(7, WorkerOps.Render, DocumentId: 3, PageIndex: 5, Scale: 1.5, QuarterTurns: 2, SharedName: "pocketpdf-" + new string('a', 32), Width: 10, Height: 20, Stride: 40, MaxBitmapBytes: Big);
        var ms = new MemoryStream();
        await Wire.WriteAsync(ms, req, default);
        ms.Position = 0;
        Check.Equal(req, await Wire.ReadAsync<WorkerRequest>(ms, default));
        var res = new WorkerResponse(7, true, Width: 10, Height: 20, Stride: 40, PageWidthPoints: 612.5, PageHeightPoints: 792);
        ms = new MemoryStream();
        await Wire.WriteAsync(ms, res, default);
        ms.Position = 0;
        Check.Equal(res, await Wire.ReadAsync<WorkerResponse>(ms, default));
        // Pixels never use the pipe: no message field can hold a byte array, and the frame limit is still small.
        foreach (var t in new[] { typeof(WorkerRequest), typeof(WorkerResponse) })
            Check.True(t.GetProperties().All(p => p.PropertyType != typeof(byte[]) && p.PropertyType != typeof(Memory<byte>)));
        Check.Equal(64 * 1024, Wire.MaxMessageBytes);
    }

    [Test] public void R10_the_render_functions_are_required_exports_of_the_library()
    {
        foreach (var name in new[] { "FPDF_LoadPage", "FPDF_ClosePage", "FPDF_GetPageWidthF", "FPDF_GetPageHeightF", "FPDFBitmap_CreateEx", "FPDFBitmap_FillRect", "FPDFBitmap_Destroy", "FPDF_RenderPageBitmap" })
            Check.True(PocketPDF.Pdf.Pdfium.PdfiumNative.RequiredExports.Contains(name));
        // Still no V8 and no form environment among the required functions.
        Check.True(PocketPDF.Pdf.Pdfium.PdfiumNative.RequiredExports.All(n => !n.Contains("V8") && !n.Contains("FormFill") && !n.Contains("Javascript", StringComparison.OrdinalIgnoreCase)));
    }

    // ---------------------------------------------------------------- worker host with a fake engine

    internal sealed class FakeEngine : IPdfEngine
    {
        public (double, double) Size = (100, 50);
        public PdfErrorCode? Throw;
        public int RenderCalls, SearchCalls;
        public PdfPageSearchResult SearchResult = new(0, [], false);
        public int OutlineCalls;
        public PdfOutlineChunk OutlineResult = new([], [], [], -1, 0, false);
        public PdfOutlineChunk GetOutlineChunk(int documentId, int start)
        {
            OutlineCalls++;
            if (Throw is { } c) throw new PdfEngineException(c);
            return OutlineResult;
        }
        public PdfPageSearchResult SearchPage(int documentId, int pageIndex, string query, int options)
        {
            SearchCalls++;
            if (Throw is { } c) throw new PdfEngineException(c);
            return SearchResult;
        }
        public (int W, int H, int Stride, int Turns, long Bytes) Last;
        public void Initialize(string libraryPath, string? expectedSha256) { }
        public (int DocumentId, int PageCount) Open(string path, string? password, long maxFileBytes, int maxDocuments, long maxAggregateBytes) => (1, 3);
        public void Close(int documentId) { }
        public int OpenDocuments => 1;
        public long NativeBytes => 0;
        public bool Ready => true;
        public (double WidthPoints, double HeightPoints) GetPageSize(int documentId, int pageIndex)
        {
            if (Throw is { } c) throw new PdfEngineException(c);
            return Size;
        }
        public void RenderInto(int documentId, int pageIndex, nint destination, long destinationBytes, int width, int height, int stride, int quarterTurns)
        {
            RenderCalls++; Last = (width, height, stride, quarterTurns, destinationBytes);
            if (Throw is { } c) throw new PdfEngineException(c);
            Marshal.Copy(Enumerable.Repeat((byte)0xAB, checked((int)destinationBytes)).ToArray(), 0, destination, checked((int)destinationBytes));
        }
        public void Dispose() { }
    }

    internal sealed class Duplex(Stream input, Stream output) : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => output.Flush();
        public override int Read(byte[] buffer, int offset, int count) => input.Read(buffer, offset, count);
        public override void Write(byte[] buffer, int offset, int count) => output.Write(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    internal static async Task<WorkerResponse> Ask(FakeEngine engine, WorkerRequest request)
    {
        var input = new MemoryStream();
        await Wire.WriteAsync(input, request, default);
        input.Position = 0;
        var output = new MemoryStream();
        Check.Equal(0, await new WorkerHost(engine, false).RunAsync(new Duplex(input, output), default));
        output.Position = 0;
        return await Wire.ReadAsync<WorkerResponse>(output, default);
    }

    private static WorkerRequest RenderRequest(string name, int w = 100, int h = 50, double scale = 1, int turns = 0, long max = Big, int? stride = null) =>
        new(1, WorkerOps.Render, DocumentId: 1, PageIndex: 0, Scale: scale, QuarterTurns: turns, SharedName: name, Width: w, Height: h, Stride: stride ?? w * 4, MaxBitmapBytes: max);

    [Test] public async Task R11_worker_renders_into_the_hosts_buffer_after_agreeing_the_plan()
    {
        var engine = new FakeEngine();
        var name = SharedBitmapBuffer.NewName();
        using var host = SharedBitmapBuffer.Create(name, 100 * 50 * 4);
        var r = await Ask(engine, RenderRequest(name));
        Check.True(r.Ok);
        Check.Equal(100, r.Width); Check.Equal(50, r.Height); Check.Equal(400, r.Stride);
        Check.Equal(1, engine.RenderCalls);
        Check.Equal((100, 50, 400, 0, 20000L), engine.Last);
        Check.True(host.CopyOut(20000).All(b => b == 0xAB));
    }

    [Test] public async Task R12_worker_applies_scale_and_rotation_from_the_page_size_it_read_itself()
    {
        var engine = new FakeEngine { Size = (100, 50) };
        var name = SharedBitmapBuffer.NewName();
        using var host = SharedBitmapBuffer.Create(name, 100 * 200 * 4);   // 2x, rotated: 100 wide, 200 tall
        var r = await Ask(engine, RenderRequest(name, w: 100, h: 200, scale: 2, turns: 1));
        Check.True(r.Ok);
        Check.Equal((100, 200, 400, 1), (engine.Last.W, engine.Last.H, engine.Last.Stride, engine.Last.Turns));
    }

    [Test] public async Task R13_worker_refuses_a_request_that_disagrees_with_its_own_plan()
    {
        var engine = new FakeEngine();
        var name = SharedBitmapBuffer.NewName();
        using var host = SharedBitmapBuffer.Create(name, 100 * 50 * 4);
        foreach (var bad in new[] { RenderRequest(name, w: 101), RenderRequest(name, h: 49), RenderRequest(name, stride: 404), RenderRequest(name, stride: 396), RenderRequest(name, turns: 1) })
        {
            var r = await Ask(engine, bad);
            Check.True(!r.Ok);
            Check.Equal(PdfErrorCode.InvalidRequest, r.Error);
        }
        Check.Equal(0, engine.RenderCalls);   // PDFium was never asked to draw
    }

    [Test] public async Task R14_worker_refuses_bad_names_limits_and_scales_before_touching_memory()
    {
        var engine = new FakeEngine();
        var name = SharedBitmapBuffer.NewName();
        using var host = SharedBitmapBuffer.Create(name, 100 * 50 * 4);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Ask(engine, RenderRequest("../../etc/passwd"))).Error);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Ask(engine, RenderRequest(null!))).Error);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Ask(engine, RenderRequest(name, max: 0))).Error);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Ask(engine, RenderRequest(name, max: Big + 1))).Error);
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Ask(engine, RenderRequest(name, max: 19999))).Error);
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Ask(engine, RenderRequest(name, scale: 0))).Error);
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Ask(engine, RenderRequest(name, scale: RenderLimits.MaxScale + 1))).Error);
        engine.Size = (8001, 8000);
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Ask(engine, RenderRequest(name, w: 8001, h: 8000))).Error);
        engine.Size = (double.NaN, 10);
        Check.Equal(PdfErrorCode.RenderFailed, (await Ask(engine, RenderRequest(name))).Error);
        Check.Equal(0, engine.RenderCalls);
    }

    [Test] public async Task R15_worker_reports_a_missing_or_wrongly_sized_buffer_without_rendering()
    {
        var engine = new FakeEngine();
        Check.Equal(PdfErrorCode.SharedMemoryFailed, (await Ask(engine, RenderRequest(SharedBitmapBuffer.NewName()))).Error);   // nobody created it
        if (!OperatingSystem.IsWindows())
        {
            var name = SharedBitmapBuffer.NewName();
            using var small = SharedBitmapBuffer.Create(name, 100 * 50 * 4 - 4);
            Check.Equal(PdfErrorCode.SharedMemoryFailed, (await Ask(engine, RenderRequest(name))).Error);
        }
        Check.Equal(0, engine.RenderCalls);
    }

    [Test] public async Task R16_worker_passes_engine_errors_through_as_codes_only()
    {
        var name = SharedBitmapBuffer.NewName();
        using var host = SharedBitmapBuffer.Create(name, 100 * 50 * 4);
        foreach (var code in new[] { PdfErrorCode.InvalidPage, PdfErrorCode.UnknownDocument, PdfErrorCode.RenderFailed })
        {
            var r = await Ask(new FakeEngine { Throw = code }, RenderRequest(name));
            Check.True(!r.Ok); Check.Equal(code, r.Error);
        }
        var size = await Ask(new FakeEngine { Size = (612, 792) }, new WorkerRequest(2, WorkerOps.PageSize, DocumentId: 1, PageIndex: 0));
        Check.True(size.Ok); Check.Equal(612.0, size.PageWidthPoints); Check.Equal(792.0, size.PageHeightPoints);
        var bad = await Ask(new FakeEngine { Throw = PdfErrorCode.InvalidPage }, new WorkerRequest(3, WorkerOps.PageSize, DocumentId: 1, PageIndex: 99));
        Check.Equal(PdfErrorCode.InvalidPage, bad.Error);
    }

    [Test] public async Task R17_render_operations_are_not_test_hooks_and_unknown_ops_are_still_refused()
    {
        Check.Equal(PdfErrorCode.InvalidRequest, (await Ask(new FakeEngine(), new WorkerRequest(1, "render.everything"))).Error);
        Check.True(!WorkerOps.Render.StartsWith("test.") && !WorkerOps.PageSize.StartsWith("test."));
    }

    // ---------------------------------------------------------------- host client without a worker

    private sealed class NullLog : PocketPDF.Core.Abstractions.IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    [Test] public async Task R18_the_client_refuses_stale_handles_and_bad_pages_without_starting_a_worker()
    {
        await using var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests("/nonexistent/PocketPDF.Worker"), new WorkerLimits(), new NullLog(), null);
        async Task<PdfErrorCode> Code(Func<Task> call) { try { await call(); } catch (PdfWorkerException e) { return e.Code; } throw new Exception("Expected PdfWorkerException."); }
        var handle = new PdfDocumentHandle(1, 1);
        Check.Equal(PdfErrorCode.InvalidPage, await Code(() => client.RenderPageAsync(handle, -1, 1)));
        Check.Equal(PdfErrorCode.InvalidPage, await Code(() => client.GetPageSizeAsync(handle, -1)));
        Check.Equal(PdfErrorCode.UnknownDocument, await Code(() => client.RenderPageAsync(handle, 0, 1)));
        Check.Equal(PdfErrorCode.UnknownDocument, await Code(() => client.GetPageSizeAsync(handle, 0)));
        Check.Equal(0, client.ProcessesStarted);   // a stale handle never starts a process
    }

    [Test] public async Task R19_a_disposed_client_refuses_rendering()
    {
        var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests("/nonexistent/PocketPDF.Worker"), new WorkerLimits(), new NullLog(), null);
        await client.DisposeAsync();
        try { await client.RenderPageAsync(new PdfDocumentHandle(1, 1), 0, 1); throw new Exception("Expected ObjectDisposedException."); }
        catch (ObjectDisposedException) { }
    }

    [Test] public void R20_the_default_budget_still_holds_one_bitmap_at_the_pixel_limit()
    {
        var limits = new WorkerLimits();
        limits.Validate();
        Check.True(limits.RenderReserveBytes >= RenderLimits.MaxBitmapBytes);   // the shared view lives in the worker, so it is inside the job limit's worst case
        Check.True(limits.WorstCaseBytes <= limits.MaxProcessMemoryBytes);
        Check.True(limits.WorstCaseBytes >= limits.MaxAggregateDocumentBytes + limits.RenderReserveBytes);
    }
}
