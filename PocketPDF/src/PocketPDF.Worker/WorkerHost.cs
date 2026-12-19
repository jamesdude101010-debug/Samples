using PocketPDF.Core.Pdf;

namespace PocketPDF.Worker;

/// <summary>
/// The worker's request loop. Strictly one request at a time on one thread, which is how PDFium is serialised.
/// Messages carry no document content. Test operations exist only when the worker is started with --test-hooks.
/// </summary>
public sealed class WorkerHost(IPdfEngine engine, bool testHooks)
{
    public async Task<int> RunAsync(Stream pipe, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                WorkerRequest request;
                try { request = await Wire.ReadAsync<WorkerRequest>(pipe, ct).ConfigureAwait(false); }
                catch (EndOfStreamException) { return 0; }          // host closed the pipe: normal end
                catch (InvalidDataException) { return 3; }           // framing is untrustworthy: stop, host restarts us
                catch (OperationCanceledException) { return 0; }

                if (request.Op == WorkerOps.Shutdown) { await Wire.WriteAsync(pipe, Ok(request.Id), ct).ConfigureAwait(false); return 0; }
                if (testHooks && request.Op == WorkerOps.TestGarbage) { await pipe.WriteAsync(new byte[] { 1, 0, 0, 0, 0x7B }, ct).ConfigureAwait(false); await pipe.FlushAsync(ct).ConfigureAwait(false); continue; }
                var response = await HandleAsync(request, ct).ConfigureAwait(false);
                await Wire.WriteAsync(pipe, response, ct).ConfigureAwait(false);
            }
            return 0;
        }
        catch (IOException) { return 0; }   // pipe broke while answering: the host is gone or gave up
    }

    /// <summary>Test hook only: tries to start a child process. A Windows job with an active-process limit of 1 must refuse it.</summary>
    private static void TrySpawnChild()
    {
        var info = OperatingSystem.IsWindows()
            ? new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true }
            : new System.Diagnostics.ProcessStartInfo("/bin/true") { UseShellExecute = false };
        using var child = System.Diagnostics.Process.Start(info) ?? throw new InvalidOperationException("no child");
        child.WaitForExit(5000);
    }

    private static unsafe void TouchMemory(long bytes)
    {
        var block = System.Runtime.InteropServices.NativeMemory.Alloc((nuint)bytes);   // OutOfMemoryException if a limit forbids it
        try { new Span<byte>(block, checked((int)bytes)).Fill(1); }                     // really commit the pages
        finally { System.Runtime.InteropServices.NativeMemory.Free(block); }
    }

    /// <summary>
    /// Renders into a host-created shared buffer. The worker trusts nothing in the request: it reads the page size itself, makes the
    /// same plan the host made, requires the request to match it exactly, and only then maps the buffer at that exact size.
    /// </summary>
    private WorkerResponse Render(WorkerRequest r)
    {
        if (!SharedBitmapBuffer.IsValidName(r.SharedName)) return Fail(r.Id, PdfErrorCode.InvalidRequest);
        var (pw, ph) = engine.GetPageSize(r.DocumentId, r.PageIndex);
        if (!RenderLimits.TryPlan(pw, ph, r.Scale, r.QuarterTurns, r.MaxBitmapBytes, out var plan, out var error)) return Fail(r.Id, error);
        if (r.Width != plan.Width || r.Height != plan.Height || r.Stride != plan.Stride || r.QuarterTurns != plan.QuarterTurns) return Fail(r.Id, PdfErrorCode.InvalidRequest);
        SharedBitmapBuffer buffer;
        try { buffer = SharedBitmapBuffer.Open(r.SharedName!, plan.Bytes); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException) { return Fail(r.Id, PdfErrorCode.SharedMemoryFailed); }
        using (buffer)
            engine.RenderInto(r.DocumentId, r.PageIndex, buffer.Pointer, plan.Bytes, plan.Width, plan.Height, plan.Stride, plan.QuarterTurns);
        return Ok(r.Id) with { Width = plan.Width, Height = plan.Height, Stride = plan.Stride, PageWidthPoints = pw, PageHeightPoints = ph };
    }

    private WorkerResponse Ok(int id) => new(id, true, EngineReady: engine.Ready, OpenDocuments: engine.OpenDocuments, NativeBytes: engine.NativeBytes, ProcessId: Environment.ProcessId);
    private WorkerResponse Fail(int id, PdfErrorCode code) => Ok(id) with { Ok = false, Error = code };

    private async Task<WorkerResponse> HandleAsync(WorkerRequest r, CancellationToken ct)
    {
        try
        {
            switch (r.Op)
            {
                case WorkerOps.Init:
                    // Order matters: job limits, then hash, then load. No document is opened before all three succeed.
                    if (r.RequiredJobMemoryBytes > 0 && !JobVerifier.Verify(r.RequiredJobMemoryBytes)) return Fail(r.Id, PdfErrorCode.JobLimitNotApplied);
                    engine.Initialize(r.LibraryPath ?? "", r.LibrarySha256);
                    return Ok(r.Id);
                case WorkerOps.Ping:
                    return Ok(r.Id);
                case WorkerOps.Open:
                    if (!DocumentLimits.IsValidPassword(r.Password)) return Fail(r.Id, PdfErrorCode.InvalidRequest);
                    var (id, pages) = engine.Open(r.Path ?? "", r.Password, r.MaxFileBytes, r.MaxDocuments, r.MaxAggregateBytes);
                    return Ok(r.Id) with { DocumentId = id, PageCount = pages };
                case WorkerOps.Close:
                    engine.Close(r.DocumentId);
                    return Ok(r.Id);
                case WorkerOps.PageSize:
                {
                    var (pw, ph) = engine.GetPageSize(r.DocumentId, r.PageIndex);
                    return Ok(r.Id) with { PageWidthPoints = pw, PageHeightPoints = ph };
                }
                case WorkerOps.Render:
                    return Render(r);
                case WorkerOps.Search:
                {
                    if (!SearchLimits.IsValidQuery(r.Query) || !SearchLimits.IsValidOptions(r.SearchOptions)) return Fail(r.Id, PdfErrorCode.InvalidRequest);
                    var found = engine.SearchPage(r.DocumentId, r.PageIndex, r.Query!, r.SearchOptions);
                    var (counts, rects) = SearchLimits.Flatten(found.Hits);
                    return Ok(r.Id) with { HitCount = found.Hits.Count, Truncated = found.Truncated, RectCounts = counts, Rects = rects };
                }
                case WorkerOps.Outline:
                {
                    if (r.OutlineStart < 0 || r.OutlineStart >= OutlineLimits.MaxEntries) return Fail(r.Id, PdfErrorCode.InvalidRequest);
                    var chunk = engine.GetOutlineChunk(r.DocumentId, r.OutlineStart);
                    return Ok(r.Id) with { Truncated = chunk.Truncated, OutlineDepths = chunk.Depths, OutlinePages = chunk.Pages, OutlineTitles = chunk.Titles, OutlineNext = chunk.Next, OutlineTotal = chunk.Total };
                }
                case WorkerOps.TestCrash when testHooks:
                    // Abrupt termination with no cleanup and no crash reporting: the exit is immediate and the same on every system.
                    System.Diagnostics.Process.GetCurrentProcess().Kill();
                    return Fail(r.Id, PdfErrorCode.Internal);
                case WorkerOps.TestCrashAfter when testHooks:
                    await Task.Delay(r.Milliseconds, ct).ConfigureAwait(false);
                    System.Diagnostics.Process.GetCurrentProcess().Kill();
                    return Fail(r.Id, PdfErrorCode.Internal);
                case WorkerOps.TestFailFast when testHooks:
                    Environment.FailFast("test failfast");   // the runtime's own fatal path: on Windows this involves error reporting and can take seconds
                    return Fail(r.Id, PdfErrorCode.Internal);
                case WorkerOps.TestHang when testHooks:
                    await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
                    return Fail(r.Id, PdfErrorCode.Internal);
                case WorkerOps.TestSpawn when testHooks:
                    TrySpawnChild();
                    return Ok(r.Id);
                case WorkerOps.TestWrongId when testHooks:
                    return Ok(r.Id + 1000);   // a stale or foreign answer
                case WorkerOps.TestAlloc when testHooks:
                    try { TouchMemory(r.Bytes); } catch (OutOfMemoryException) { return Fail(r.Id, PdfErrorCode.ResourceExhausted); }   // a refused allocation, nothing else
                    return Ok(r.Id);
                case WorkerOps.TestAllocFatal when testHooks:
                    try { TouchMemory(r.Bytes); } catch (OutOfMemoryException) { Environment.FailFast("test: allocation refused"); }
                    return Ok(r.Id);
                case WorkerOps.TestJobLimits when testHooks:
                {
                    var j = JobVerifier.Query();
                    return Ok(r.Id) with { JobLimitBytes = j.ProcessMemoryLimit, JobPeakBytes = j.PeakProcessMemory, JobFlags = j.LimitFlags, JobActiveProcessLimit = j.ActiveProcessLimit, JobActiveProcesses = j.ActiveProcesses, EngineReady = j.InJob };
                }
                case WorkerOps.TestSlow when testHooks:
                    await Task.Delay(r.Milliseconds, ct).ConfigureAwait(false);
                    return Ok(r.Id);
                default:
                    return Fail(r.Id, PdfErrorCode.InvalidRequest);
            }
        }
        catch (PdfEngineException e) { return Fail(r.Id, e.Code); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return Fail(r.Id, PdfErrorCode.Internal); }   // message deliberately dropped: it could hold a path
    }
}
