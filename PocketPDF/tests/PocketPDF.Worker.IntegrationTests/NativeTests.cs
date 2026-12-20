using System.Diagnostics;
using System.Security.Cryptography;
using PocketPDF.Application;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;
using PocketPDF.Tests;

namespace PocketPDF.Worker.IntegrationTests;

/// <summary>Opens real PDFs through the real worker process and the real PDFium library. Trusted repository fixtures only.</summary>
public sealed class NativeTests : IDisposable
{
    public const string EnvVar = "POCKETPDF_PDFIUM_PATH";
    private const string Password = "pocketpdf-test";

    private sealed class NullLog : IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    private static readonly string Library = Environment.GetEnvironmentVariable(EnvVar)!;
    private static readonly string Fixtures = FindFixtures();
    private readonly List<PdfWorkerClient> _clients = [];
    private readonly Dictionary<string, string> _hashes = [];

    public void Dispose()
    {
        foreach (var c in _clients) c.DisposeAsync().AsTask().GetAwaiter().GetResult();
        // A source PDF must never change.
        foreach (var (path, hash) in _hashes) Check.Equal(hash, Hash(path));
    }

    private static string FindFixtures()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return Path.Combine(dir.FullName, "tests", "fixtures", "pdf");
        throw new DirectoryNotFoundException("repository root not found");
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static string WorkerPath => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "PocketPDF.Worker.exe" : "PocketPDF.Worker");

    private string Fx(string name)
    {
        var path = Path.Combine(Fixtures, name);
        _hashes[path] = Hash(path);
        return path;
    }

    private string FxEnc(string name)
    {
        var path = Path.Combine(Path.GetDirectoryName(Fixtures)!, "encrypted", name);
        _hashes[path] = Hash(path);
        return path;
    }

    private PdfWorkerClient Make(WorkerLimits? limits = null, string? sha = null)
    {
        // The hash is always supplied: the actual hash of the library under test unless a test passes a deliberately different one.
        var hash = sha ?? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Library)));
        var client = new PdfWorkerClient(new WorkerStartOptions(WorkerPath, Library, hash) { TestHooks = true, AllowUnlimitedForTests = true }, limits ?? new WorkerLimits(), new NullLog(), null);
        _clients.Add(client);
        return client;
    }

    private static async Task<PdfWorkerException> Expect(Task task)
    {
        try { await task; }
        catch (PdfWorkerException e) { return e; }
        throw new Exception("Expected a PdfWorkerException.");
    }

    [Test] public async Task N01_valid_pdfs_open_report_pages_and_close()
    {
        var client = Make();
        var one = await client.OpenAsync(Fx("one-page.pdf"), null);
        Check.Equal(1, one.PageCount);
        var multi = await client.OpenAsync(Fx("multi-page.pdf"), null);
        Check.True(multi.PageCount > 1);
        var health = await client.CheckHealthAsync();
        Check.Equal(2, health.OpenDocuments);
        Check.True(health.NativeBytes >= new FileInfo(Fx("one-page.pdf")).Length + new FileInfo(Fx("multi-page.pdf")).Length);
        await client.CloseAsync(one.Handle);
        await client.CloseAsync(multi.Handle);
        health = await client.CheckHealthAsync();
        Check.Equal(0, health.OpenDocuments);
        Check.Equal(0L, health.NativeBytes);
    }

    [Test] public async Task N02_text_image_and_large_fixtures_open()
    {
        var client = Make();
        foreach (var name in new[] { "text.pdf", "images.pdf", "large.pdf" })
        {
            var doc = await client.OpenAsync(Fx(name), null);
            Check.True(doc.PageCount >= 1);
            await client.CloseAsync(doc.Handle);
        }
    }

    [Test] public async Task N03_invalid_and_damaged_files_are_rejected_and_the_worker_survives()
    {
        var client = Make();
        foreach (var name in new[] { "corrupted-header.pdf", "corrupted-truncated.pdf", "renamed-image.pdf" })
            Check.Equal(PdfErrorCode.NotPdfOrDamaged, (await Expect(client.OpenAsync(Fx(name), null))).Code);
        var empty = Path.Combine(Path.GetTempPath(), "pocketpdf-empty-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(empty, []);
        try { Check.Equal(PdfErrorCode.NotPdfOrDamaged, (await Expect(client.OpenAsync(empty, null))).Code); }
        finally { File.Delete(empty); }
        Check.Equal(PdfErrorCode.FileNotFound, (await Expect(client.OpenAsync(Path.Combine(Fixtures, "no-such-file.pdf"), null))).Code);
        var health = await client.CheckHealthAsync();
        Check.Equal(WorkerState.Ready, health.State);
        Check.Equal(1, health.Generation);   // none of that restarted the worker
        Check.Equal(0, health.OpenDocuments);
        Check.Equal(0L, health.NativeBytes);  // rejected files left no native buffer behind
    }

    [Test] public async Task N04_password_protected_pdf_needs_the_right_password()
    {
        var client = Make();
        var path = Fx("password-protected.pdf");
        Check.Equal(PdfErrorCode.PasswordRequired, (await Expect(client.OpenAsync(path, null))).Code);          // Phase 2F: "needed" and "wrong" are told apart
        Check.Equal(PdfErrorCode.PasswordIncorrect, (await Expect(client.OpenAsync(path, "wrong-password"))).Code);
        var doc = await client.OpenAsync(path, Password);
        Check.True(doc.PageCount >= 1);
        await client.CloseAsync(doc.Handle);
        Check.Equal(0L, (await client.CheckHealthAsync()).NativeBytes);
    }

    [Test] public async Task N05_repeated_open_close_cycles_release_everything()
    {
        var client = Make();
        var path = Fx("multi-page.pdf");
        for (var i = 0; i < 200; i++)
        {
            var doc = await client.OpenAsync(path, null);
            await client.CloseAsync(doc.Handle);
        }
        var health = await client.CheckHealthAsync();
        Check.Equal(0, health.OpenDocuments);
        Check.Equal(0L, health.NativeBytes);
        Check.Equal(1, health.Generation);
    }

    [Test] public async Task N06_several_documents_stay_independent_and_the_limit_is_enforced()
    {
        var limits = new WorkerLimits { MaxOpenDocuments = 3 };
        var client = Make(limits);
        var a = await client.OpenAsync(Fx("one-page.pdf"), null);
        var b = await client.OpenAsync(Fx("text.pdf"), null);
        var c = await client.OpenAsync(Fx("multi-page.pdf"), null);
        Check.True(a.Handle != b.Handle && b.Handle != c.Handle);
        Check.Equal(PdfErrorCode.TooManyDocuments, (await Expect(client.OpenAsync(Fx("images.pdf"), null))).Code);
        await client.CloseAsync(b.Handle);                       // out of order
        Check.Equal(2, (await client.CheckHealthAsync()).OpenDocuments);
        var d = await client.OpenAsync(Fx("images.pdf"), null);  // a slot is free again
        await client.CloseAsync(a.Handle); await client.CloseAsync(c.Handle); await client.CloseAsync(d.Handle);
        Check.Equal(0, (await client.CheckHealthAsync()).OpenDocuments);
    }

    [Test] public async Task N07_closing_twice_or_an_unknown_document_is_an_error_not_a_crash()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        await client.CloseAsync(doc.Handle);
        Check.Equal(PdfErrorCode.UnknownDocument, (await Expect(client.CloseAsync(doc.Handle))).Code);
        Check.Equal(WorkerState.Ready, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task N08_a_crash_with_documents_open_restarts_clean_and_old_handles_are_dead()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        var firstPid = (await client.CheckHealthAsync()).ProcessId;
        Check.Equal(PdfErrorCode.WorkerCrashed, (await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default))).Code);
        var again = await client.OpenAsync(Fx("one-page.pdf"), null);   // restart on demand, engine initialised again
        Check.Equal(2, again.Handle.Generation);
        var health = await client.CheckHealthAsync();
        Check.Equal(1, health.OpenDocuments);   // only the new document; the old worker's documents died with it
        Check.True(health.ProcessId != firstPid);
        await client.CloseAsync(doc.Handle);    // stale generation: ignored
        Check.Equal(1, (await client.CheckHealthAsync()).OpenDocuments);
        await client.CloseAsync(again.Handle);
    }

    [Test] public async Task N09_a_hung_worker_with_the_engine_loaded_is_killed_and_replaced()
    {
        var client = Make(new WorkerLimits { RequestTimeout = TimeSpan.FromSeconds(2), CancelGrace = TimeSpan.FromMilliseconds(100) });
        await client.OpenAsync(Fx("one-page.pdf"), null);
        Check.Equal(PdfErrorCode.Timeout, (await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestHang), default))).Code);
        var doc = await client.OpenAsync(Fx("text.pdf"), null);
        Check.Equal(2, doc.Handle.Generation);
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N10_a_pre_cancelled_open_is_rejected_before_it_reaches_pdfium_and_leaves_a_usable_worker()
    {
        var client = Make(new WorkerLimits { CancelGrace = TimeSpan.FromSeconds(2) });
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try { await client.OpenAsync(Fx("large.pdf"), null, cts.Token); }
        catch (OperationCanceledException) { }
        catch (PdfWorkerException e) { Check.Equal(PdfErrorCode.Cancelled, e.Code); }
        var health = await client.CheckHealthAsync();
        Check.Equal(0, health.OpenDocuments);
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N11_oversize_files_and_relative_paths_are_refused_before_loading()
    {
        var client = Make(new WorkerLimits { MaxFileBytes = 100 });
        Check.Equal(PdfErrorCode.FileTooLarge, (await Expect(client.OpenAsync(Fx("multi-page.pdf"), null))).Code);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(client.OpenAsync("relative/file.pdf", null))).Code);
        Check.Equal(0L, (await client.CheckHealthAsync()).NativeBytes);
    }

    [Test] public async Task N12_a_swapped_or_wrong_library_hash_is_refused_before_it_is_loaded()
    {
        var wrong = Make(sha: new string('0', 64));
        Check.Equal(PdfErrorCode.IntegrityCheckFailed, (await Expect(wrong.OpenAsync(Fx("one-page.pdf"), null))).Code);
        var right = Make(sha: Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Library))));
        await right.CloseAsync((await right.OpenAsync(Fx("one-page.pdf"), null)).Handle);
    }

    [Test] public async Task N13_the_worker_is_a_separate_process_and_the_password_is_not_on_its_command_line()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("password-protected.pdf"), Password);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        Check.True(pid != Environment.ProcessId);
        if (File.Exists($"/proc/{pid}/cmdline"))   // Linux only; the Windows equivalent has not been run
            Check.True(!File.ReadAllText($"/proc/{pid}/cmdline").Contains(Password));
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N14_disposing_the_client_with_documents_open_ends_the_worker()
    {
        var client = Make();
        await client.OpenAsync(Fx("one-page.pdf"), null);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        await client.DisposeAsync();
        var alive = true;
        try { using var p = Process.GetProcessById(pid); alive = !p.HasExited; } catch (ArgumentException) { alive = false; }
        Check.True(!alive);
    }

    [Test] public async Task N15_the_worker_admission_check_enforces_the_aggregate_budget_even_if_a_request_asks_for_more()
    {
        // WorkerLimits.Validate makes count x file fit the aggregate, so the client can never ask for more. The worker does not trust
        // that: this test sends raw requests with an aggregate that is too small for the files, as a buggy or hostile host could.
        long a = new FileInfo(Fx("one-page.pdf")).Length, m = new FileInfo(Fx("multi-page.pdf")).Length, t = new FileInfo(Fx("text.pdf")).Length;
        Check.True(t <= m && a < t);
        var client = Make();
        WorkerRequest Open(string name, long aggregate) => new(0, WorkerOps.Open, Path: Fx(name), MaxFileBytes: m, MaxDocuments: 4, MaxAggregateBytes: aggregate);
        var d1 = await client.SendAsync(Open("one-page.pdf", a + m), default);
        var d2 = await client.SendAsync(Open("multi-page.pdf", a + m), default);                  // exactly a + m: fits
        Check.Equal(PdfErrorCode.ResourceExhausted, (await Expect(client.SendAsync(Open("text.pdf", a + m), default))).Code);
        Check.Equal(a + m, (await client.CheckHealthAsync()).NativeBytes);                        // the refusal allocated nothing
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Close, DocumentId: d2.DocumentId), default);
        var d3 = await client.SendAsync(Open("text.pdf", a + m), default);                        // closing freed the budget
        Check.Equal(a + t, (await client.CheckHealthAsync()).NativeBytes);
        Check.Equal(PdfErrorCode.ResourceExhausted, (await Expect(client.SendAsync(Open("multi-page.pdf", a + m - 1), default))).Code);   // one byte short
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Close, DocumentId: d1.DocumentId), default);
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Close, DocumentId: d3.DocumentId), default);
        Check.Equal(0L, (await client.CheckHealthAsync()).NativeBytes);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.Open, Path: Fx("one-page.pdf"), MaxFileBytes: m, MaxDocuments: 4, MaxAggregateBytes: 0), default))).Code);   // limits are mandatory
    }

    [Test] public async Task N16_the_host_never_loads_pdfium_and_the_worker_does()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        static bool HasPdfium(Process p) { try { return p.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.Contains("pdfium", StringComparison.OrdinalIgnoreCase)); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { throw new Exception("cannot list modules"); } }
        using (var self = Process.GetCurrentProcess()) Check.True(!HasPdfium(self));
        using (var worker = Process.GetProcessById(pid)) Check.True(HasPdfium(worker));
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N17_documents_with_uri_launch_and_submit_actions_and_javascript_open_inertly()
    {
        // Revised in the Windows repair. The earlier version compared the machine-wide process count before and after, which any
        // unrelated process can change, so it failed on Windows and could never have proved safety. What this test now asserts is what
        // can be asserted on every system: the documents open and close, the worker stays the same healthy process, and the worker
        // exposes no host callback at all (W32: no action, form or JavaScript API is bound). Whether the worker or anything it started
        // created a process is NOT asserted here: that needs per-worker monitoring, which is done on Windows by WIN15-WIN17 with a
        // positive control (WIN16). On this system that part is reported as NOT VERIFIED below.
        var client = Make();
        foreach (var name in new[] { "actions.pdf", Path.Combine("..", "..", "..", "tools", "s2-spike", "fixtures", "javascript.pdf"), Path.Combine("..", "..", "..", "tools", "s2-spike", "fixtures", "javascript-triggers.pdf") })
        {
            var path = Path.GetFullPath(Path.Combine(Fixtures, name));
            _hashes[path] = Hash(path);
            var doc = await client.OpenAsync(path, null);
            Check.True(doc.PageCount >= 1);
            await client.CloseAsync(doc.Handle);
        }
        var health = await client.CheckHealthAsync();
        Check.Equal(WorkerState.Ready, health.State);
        Check.Equal(1, health.Generation);
        Check.Equal(0, health.OpenDocuments);
        if (!OperatingSystem.IsWindows()) Console.WriteLine("    NOT VERIFIED on this operating system: that the worker started no process. Windows-only tests WIN15-WIN17 do it with job accounting and a positive control.");
    }

    [Test] public async Task N18_a_worker_request_for_a_file_that_is_a_directory_or_has_nul_is_refused()
    {
        var client = Make();
        Check.True((await Expect(client.OpenAsync(Fixtures, null))).Code is PdfErrorCode.FileUnreadable or PdfErrorCode.FileNotFound or PdfErrorCode.AccessDenied);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(client.OpenAsync(Path.Combine(Fixtures, "one-page.pdf") + "\0.pdf", null))).Code);
        Check.Equal(WorkerState.Ready, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task N19_forced_termination_of_a_slow_operation_discards_the_old_documents_and_a_new_worker_starts_clean()
    {
        // The operation is the artificial test-hook delay, not a PDFium call: it exercises cancel -> grace -> kill -> restart with the engine loaded.
        var client = Make(new WorkerLimits { RequestTimeout = TimeSpan.FromSeconds(20), CancelGrace = TimeSpan.FromMilliseconds(100) });
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        var firstPid = (await client.CheckHealthAsync()).ProcessId;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        Check.Equal(PdfErrorCode.Cancelled, (await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 10_000), cts.Token))).Code);
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
        await client.CloseAsync(doc.Handle);                                  // stale generation: ignored, no error
        var fresh = await client.OpenAsync(Fx("text.pdf"), null);             // restart; PDFium initialised again
        Check.Equal(2, fresh.Handle.Generation);
        var health = await client.CheckHealthAsync();
        Check.True(health.ProcessId != firstPid);
        Check.Equal(1, health.OpenDocuments);                                  // only the new document: the old one died with its worker
        await client.CloseAsync(fresh.Handle);
        Check.Equal(0L, (await client.CheckHealthAsync()).NativeBytes);
    }

    // ---------------------------------------------------------------- Phase 2C: render path (real PDFium, real worker process, real shared memory)

    private static IEnumerable<string> SharedFiles() =>
        OperatingSystem.IsWindows() || !Directory.Exists("/dev/shm") ? [] : Directory.GetFiles("/dev/shm", SharedBitmapBuffer.Prefix + "*");

    private static (int White, int Total, bool AllOpaque) Scan(PdfBitmap b)
    {
        int white = 0, total = b.Width * b.Height; var opaque = true;
        for (var i = 0; i < b.Bgra.Length; i += 4)
        {
            if (b.Bgra[i + 3] != 0xFF) opaque = false;
            if (b.Bgra[i] == 0xFF && b.Bgra[i + 1] == 0xFF && b.Bgra[i + 2] == 0xFF) white++;
        }
        return (white, total, opaque);
    }

    [Test] public async Task N20_a_page_renders_at_the_size_the_plan_promised_with_drawn_content()
    {
        var before = SharedFiles().Count();
        var client = Make();
        var doc = await client.OpenAsync(Fx("text.pdf"), null);
        var size = await client.GetPageSizeAsync(doc.Handle, 0);
        Check.True(size.WidthPoints > 0 && size.HeightPoints > 0);
        var bmp = await client.RenderPageAsync(doc.Handle, 0, 1.0);
        Check.True(RenderLimits.TryPlan(size.WidthPoints, size.HeightPoints, 1.0, 0, RenderLimits.MaxBitmapBytes, out var plan, out _));
        Check.Equal((plan.Width, plan.Height, plan.Stride), (bmp.Width, bmp.Height, bmp.Stride));
        Check.Equal((long)bmp.Stride * bmp.Height, (long)bmp.Bgra.Length);
        var (white, total, opaque) = Scan(bmp);
        Check.True(opaque);                                  // opaque white paper, no transparency
        Check.True(white > 0 && white < total);              // paper and something drawn on it
        Check.Equal(before, SharedFiles().Count());          // the shared buffer is gone after the call
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N21_scale_and_rotation_change_the_bitmap_as_planned_and_rendering_is_deterministic()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        var one = await client.RenderPageAsync(doc.Handle, 0, 1.0);
        var two = await client.RenderPageAsync(doc.Handle, 0, 2.0);
        Check.True(Math.Abs(two.Width - 2 * one.Width) <= 1 && Math.Abs(two.Height - 2 * one.Height) <= 1);
        var turned = await client.RenderPageAsync(doc.Handle, 0, 1.0, quarterTurns: 1);
        Check.Equal((one.Height, one.Width), (turned.Width, turned.Height));
        var again = await client.RenderPageAsync(doc.Handle, 0, 1.0);
        Check.True(again.Bgra.AsSpan().SequenceEqual(one.Bgra));
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N22_every_page_of_a_multi_page_document_renders_and_bad_pages_are_refused_without_a_restart()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("multi-page.pdf"), null);
        for (var i = 0; i < doc.PageCount; i++) Check.True((await client.RenderPageAsync(doc.Handle, i, 0.5)).Bgra.Length > 0);
        foreach (var bad in new[] { doc.PageCount, doc.PageCount + 1000, int.MaxValue })
        {
            Check.Equal(PdfErrorCode.InvalidPage, (await Expect(client.RenderPageAsync(doc.Handle, bad, 1.0))).Code);
            Check.Equal(PdfErrorCode.InvalidPage, (await Expect(client.GetPageSizeAsync(doc.Handle, bad))).Code);
        }
        Check.Equal(PdfErrorCode.InvalidPage, (await Expect(client.RenderPageAsync(doc.Handle, -1, 1.0))).Code);
        Check.Equal(1, (await client.CheckHealthAsync()).Generation);   // none of that restarted the worker
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N23_oversized_scales_are_refused_before_any_memory_is_allocated_and_the_worker_survives()
    {
        var before = SharedFiles().Count();
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Expect(client.RenderPageAsync(doc.Handle, 0, RenderLimits.MaxScale))).Code);   // tens of thousands of pixels a side
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Expect(client.RenderPageAsync(doc.Handle, 0, RenderLimits.MaxScale * 2))).Code);
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Expect(client.RenderPageAsync(doc.Handle, 0, 0))).Code);
        Check.Equal(PdfErrorCode.RenderTooLarge, (await Expect(client.RenderPageAsync(doc.Handle, 0, double.NaN))).Code);
        Check.Equal(before, SharedFiles().Count());                     // refused before a buffer was even created
        Check.Equal(1, (await client.CheckHealthAsync()).Generation);
        Check.True((await client.RenderPageAsync(doc.Handle, 0, 1.0)).Bgra.Length > 0);   // and it still works
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N24_a_large_but_allowed_bitmap_renders_through_shared_memory()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        var size = await client.GetPageSizeAsync(doc.Handle, 0);
        var scale = Math.Floor(Math.Sqrt(30_000_000.0 / (size.WidthPoints * size.HeightPoints)) * 10) / 10;   // about 30 megapixels
        var bmp = await client.RenderPageAsync(doc.Handle, 0, scale);
        Check.True((long)bmp.Width * bmp.Height > 20_000_000 && (long)bmp.Width * bmp.Height <= RenderLimits.MaxPixels);
        Check.True(Scan(bmp).AllOpaque);
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N25_closed_unknown_and_stale_documents_cannot_be_rendered()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        await client.CloseAsync(doc.Handle);
        Check.Equal(PdfErrorCode.UnknownDocument, (await Expect(client.RenderPageAsync(doc.Handle, 0, 1.0))).Code);
        Check.Equal(PdfErrorCode.UnknownDocument, (await Expect(client.RenderPageAsync(new PdfDocumentHandle(doc.Handle.Generation, 9999), 0, 1.0))).Code);
        Check.Equal(PdfErrorCode.UnknownDocument, (await Expect(client.RenderPageAsync(new PdfDocumentHandle(doc.Handle.Generation + 5, doc.Handle.DocumentId), 0, 1.0))).Code);
        Check.Equal(1, (await client.CheckHealthAsync()).Generation);
    }

    [Test] public async Task N26_every_trusted_fixture_that_opens_also_renders_including_the_action_and_encrypted_ones()
    {
        var before = SharedFiles().Count();
        var client = Make();
        foreach (var name in new[] { "one-page.pdf", "multi-page.pdf", "text.pdf", "images.pdf", "large.pdf", "actions.pdf", "password-protected.pdf" })
        {
            var doc = await client.OpenAsync(Fx(name), name.StartsWith("password") ? Password : null);
            var bmp = await client.RenderPageAsync(doc.Handle, 0, 1.0);
            Check.True(Scan(bmp).AllOpaque, name);
            await client.CloseAsync(doc.Handle);
        }
        Check.Equal(1, (await client.CheckHealthAsync()).Generation);   // rendering the action fixture did not disturb the worker
        Check.Equal(before, SharedFiles().Count());
    }

    [Test] public async Task N27_cancelling_a_render_leaves_no_shared_buffer_and_a_usable_client()
    {
        var before = SharedFiles().Count();
        var client = Make();
        var doc = await client.OpenAsync(Fx("large.pdf"), null);
        using (var pre = new CancellationTokenSource())
        {
            pre.Cancel();
            try { await client.RenderPageAsync(doc.Handle, 0, 4.0, 0, pre.Token); throw new Exception("Expected cancellation."); } catch (OperationCanceledException) { }
        }
        using (var soon = new CancellationTokenSource(TimeSpan.FromMilliseconds(2)))
        {
            try { await client.RenderPageAsync(doc.Handle, 0, 6.0, 0, soon.Token); }                      // may finish first on a fast machine
            catch (Exception e) when (e is OperationCanceledException or PdfWorkerException { Code: PdfErrorCode.Cancelled }) { }
        }
        Check.Equal(before, SharedFiles().Count());
        var doc2 = await client.OpenAsync(Fx("one-page.pdf"), null);                                          // after a possible restart
        Check.True((await client.RenderPageAsync(doc2.Handle, 0, 1.0)).Bgra.Length > 0);
        await client.CloseAsync(doc2.Handle);
    }

    [Test] public async Task N28_rendering_does_not_change_the_documents_memory_accounting_or_leave_the_worker_busy()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("text.pdf"), null);
        var h0 = await client.CheckHealthAsync();
        for (var i = 0; i < 5; i++) await client.RenderPageAsync(doc.Handle, 0, 1.0);
        var h1 = await client.CheckHealthAsync();
        Check.Equal(h0.NativeBytes, h1.NativeBytes);   // the bitmap lives in shared memory, not in the document budget
        Check.Equal(WorkerState.Ready, h1.State);
        Check.Equal(1, h1.OpenDocuments);
        await client.CloseAsync(doc.Handle);
    }

    // ---------------------------------------------------------------- viewer step: text search (real PDFium)

    [Test] public async Task N30_search_finds_every_occurrence_with_rectangles_inside_the_page()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("text.pdf"), null);
        var size = await client.GetPageSizeAsync(doc.Handle, 0);
        for (var page = 0; page < doc.PageCount; page++)
        {
            var r = await client.SearchPageAsync(doc.Handle, page, "quick brown");
            Check.Equal(55, r.Hits.Count);                       // one per line, 55 lines per page
            Check.True(!r.Truncated);
            foreach (var rect in r.Hits.SelectMany(h => h.Rects))
                Check.True(rect.Left >= 0 && rect.Top >= 0 && rect.Right <= size.WidthPoints + 1 && rect.Bottom <= size.HeightPoints + 1 && rect.Width > 5 && rect.Height > 3);
            // Reading order: top of each hit never above the previous one.
            for (var i = 1; i < r.Hits.Count; i++) Check.True(r.Hits[i].Rects[0].Top >= r.Hits[i - 1].Rects[0].Top);
        }
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N31_search_options_case_whole_word_and_no_text_pages()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("text.pdf"), null);
        Check.Equal(55, (await client.SearchPageAsync(doc.Handle, 0, "QUICK BROWN")).Hits.Count);                                   // ignores case by default
        Check.Equal(0, (await client.SearchPageAsync(doc.Handle, 0, "QUICK BROWN", PdfSearchOptions.MatchCase)).Hits.Count);
        Check.Equal(55, (await client.SearchPageAsync(doc.Handle, 0, "quick brown", PdfSearchOptions.MatchCase)).Hits.Count);
        Check.Equal(0, (await client.SearchPageAsync(doc.Handle, 0, "qui", PdfSearchOptions.WholeWord)).Hits.Count);
        Check.Equal(55, (await client.SearchPageAsync(doc.Handle, 0, "qui")).Hits.Count);
        Check.Equal(0, (await client.SearchPageAsync(doc.Handle, 0, "zebra-not-present")).Hits.Count);
        var many = await client.SearchPageAsync(doc.Handle, 0, "e");                                                                   // more than the per-page cap
        Check.Equal(SearchLimits.MaxHitsPerPage, many.Hits.Count); Check.True(many.Truncated);
        await client.CloseAsync(doc.Handle);
        var img = await client.OpenAsync(Fx("images.pdf"), null);                                                                       // image-only pages have no text
        for (var p = 0; p < img.PageCount; p++) Check.Equal(0, (await client.SearchPageAsync(img.Handle, p, "the")).Hits.Count);
        await client.CloseAsync(img.Handle);
    }

    [Test] public async Task N32_search_locates_text_on_the_right_page_and_near_the_top_of_it()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("multi-page.pdf"), null);
        Check.Equal(25, doc.PageCount);
        for (var p = 0; p < doc.PageCount; p++)
        {
            var r = await client.SearchPageAsync(doc.Handle, p, $"page {p + 1} of 25");
            Check.Equal(1, r.Hits.Count);
            Check.True(r.Hits[0].Rects[0].Top is > 40 and < 90);   // the line is drawn about 72 points from the top of an A4 page
            if (p > 0) Check.Equal(0, (await client.SearchPageAsync(doc.Handle, p, $"page {p} of 25")).Hits.Count);
        }
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N33_search_rejects_bad_pages_and_queries_and_the_worker_survives()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("one-page.pdf"), null);
        Check.Equal(PdfErrorCode.InvalidPage, (await Expect(client.SearchPageAsync(doc.Handle, 5, "x"))).Code);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(client.SearchPageAsync(doc.Handle, 0, ""))).Code);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(client.SearchPageAsync(doc.Handle, 0, new string('x', 1000)))).Code);
        await client.CloseAsync(doc.Handle);
        Check.Equal(PdfErrorCode.UnknownDocument, (await Expect(client.SearchPageAsync(doc.Handle, 0, "x"))).Code);
        Check.Equal(1, (await client.CheckHealthAsync()).Generation);
    }

    // ---- viewer fixtures: small trusted PDFs written by the test itself (rotation, huge pages), so no binary fixture or manifest hash changes ----

    private static string WriteTrustedPdf(string name, params (string Box, int Rotate)[] pages)
    {
        var kids = new List<string>();
        for (var i = 0; i < pages.Length; i++) kids.Add($"{4 + i * 2} 0 R");
        // Layout: 1 catalog, 2 pages, 3 font, then (page, content) pairs.
        var objs = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", $"<< /Type /Pages /Kids [{string.Join(' ', kids)}] /Count {pages.Length} >>", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>" };
        for (var i = 0; i < pages.Length; i++)
        {
            var content = $"BT /F1 24 Tf 40 60 Td (Rotated fixture page {i + 1}) Tj ET";
            objs.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [{pages[i].Box}] /Rotate {pages[i].Rotate} /Resources << /Font << /F1 3 0 R >> >> /Contents {5 + i * 2} 0 R >>");
            objs.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }
        var sb = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objs.Count; i++) { offsets.Add(sb.Length); sb.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n"); }
        var xref = sb.Length;
        sb.Append($"xref\n0 {objs.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) sb.Append($"{o:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objs.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var path = Path.Combine(Path.GetTempPath(), $"pocketpdf-viewer-{Guid.NewGuid():N}-{name}");
        File.WriteAllBytes(path, System.Text.Encoding.ASCII.GetBytes(sb.ToString()));
        return path;
    }

    [Test] public async Task N34_rotated_pages_report_their_displayed_size_and_render_and_search_correctly()
    {
        var path = WriteTrustedPdf("rotated.pdf", ("0 0 400 200", 0), ("0 0 400 200", 90), ("0 0 400 200", 180), ("0 0 400 200", 270));
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            Check.Equal(4, doc.PageCount);
            var sizes = new List<PdfPageSize>();
            for (var p = 0; p < 4; p++) sizes.Add(await client.GetPageSizeAsync(doc.Handle, p));
            Check.True(sizes[0].WidthPoints > sizes[0].HeightPoints && sizes[2].WidthPoints > sizes[2].HeightPoints);   // 0 and 180: landscape
            Check.True(sizes[1].WidthPoints < sizes[1].HeightPoints && sizes[3].WidthPoints < sizes[3].HeightPoints);   // 90 and 270: portrait
            foreach (var turns in new[] { 0, 1, 2, 3 })
            {
                var bmp = await client.RenderPageAsync(doc.Handle, 1, 1.0, turns);
                var landscape = (turns % 2 == 0) == (sizes[1].WidthPoints > sizes[1].HeightPoints);
                Check.True((bmp.Width > bmp.Height) == landscape);
                Check.True(bmp.Bgra.Any(b => b != 255));                                                              // the text drew something
            }
            Check.Equal(1, (await client.SearchPageAsync(doc.Handle, 1, "fixture page 2")).Hits.Count);
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N35_a_page_of_the_maximum_PDF_size_is_refused_or_drawn_within_limits_never_crashing_the_worker()
    {
        var path = WriteTrustedPdf("huge.pdf", ("0 0 14400 14400", 0), ("0 0 400 200", 0));
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            var huge = await client.GetPageSizeAsync(doc.Handle, 0);
            Check.True(huge.WidthPoints >= 14000);
            // At 100% (scale 1.333 display units) this is 19200 px per side = 368 Mpx: over the pixel limit, so the plan refuses it before anything is allocated.
            await Expect(client.RenderPageAsync(doc.Handle, 0, 96.0 / 72.0));
            // The same page at a small scale is fine, and the worker is still alive for the next page.
            var small = await client.RenderPageAsync(doc.Handle, 0, 0.25);
            Check.True(small.Width <= 3600 && small.Width > 0);
            var next = await client.RenderPageAsync(doc.Handle, 1, 1.0);
            Check.True(next.Width > 0);
            Check.Equal(WorkerState.Ready, (await client.CheckHealthAsync()).State);
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N36_several_documents_stay_open_independently_and_close_one_by_one()
    {
        var client = Make();
        var a = await client.OpenAsync(Fx("multi-page.pdf"), null);
        var b = await client.OpenAsync(Fx("text.pdf"), null);
        var c = await client.OpenAsync(Fx("one-page.pdf"), null);
        Check.True((await client.CheckHealthAsync()).OpenDocuments == 3);
        var pa = await client.RenderPageAsync(a.Handle, 24, 0.5);
        var pb = await client.RenderPageAsync(b.Handle, 0, 0.5);
        Check.True(pa.Width > 0 && pb.Width > 0);
        await client.CloseAsync(b.Handle);
        Check.True((await client.RenderPageAsync(c.Handle, 0, 0.5)).Width > 0);                                  // the others are untouched
        await Expect(client.RenderPageAsync(b.Handle, 0, 0.5));            // the closed one is gone
        await client.CloseAsync(a.Handle); await client.CloseAsync(c.Handle);
        Check.Equal(0, (await client.CheckHealthAsync()).OpenDocuments);
    }

    // ---- outline (bookmarks): trusted PDFs written by the test itself, read through the real worker and the real PDFium ----

    private sealed record Bm(string Title, string? Dest, List<Bm>? Kids = null);

    /// <summary>Writes a PDF with <paramref name="pages"/> blank pages and the given bookmark tree. Dest: null = none, "n" = page index n, "uri" = a web-link action, "goto:n" = a GoTo action to page n, "loop" is not used here.</summary>
    private static string WriteOutlinePdf(string name, int pages, List<Bm> roots, Action<List<string>, int[]>? tamper = null)
    {
        var flat = new List<(Bm Node, int Parent, List<int> Kids)>();
        // preorder numbering without recursion: object number of bookmark k is 4 + pages + k
        var stack = new Stack<(Bm Node, int Parent)>();
        for (var i = roots.Count - 1; i >= 0; i--) stack.Push((roots[i], -1));
        var childrenOf = new Dictionary<int, List<int>>();
        var rootIds = new List<int>();
        while (stack.Count > 0)
        {
            var (node, parent) = stack.Pop();
            var id = flat.Count;
            flat.Add((node, parent, []));
            if (parent < 0) rootIds.Add(id); else flat[parent].Kids.Add(id);
            if (node.Kids is { } kids) for (var i = kids.Count - 1; i >= 0; i--) stack.Push((kids[i], id));
        }
        int Obj(int k) => 4 + pages + k;
        string Hex(string t) => "<FEFF" + string.Concat(System.Text.Encoding.BigEndianUnicode.GetBytes(t).Select(b => b.ToString("X2"))) + ">";
        var objs = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R" + (flat.Count > 0 ? " /Outlines 3 0 R" : "") + " >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(0, pages).Select(p => $"{4 + p} 0 R"))}] /Count {pages} >>",
            flat.Count > 0 ? $"<< /Type /Outlines /First {Obj(rootIds[0])} 0 R /Last {Obj(rootIds[^1])} 0 R /Count {flat.Count} >>" : "<< /Type /Outlines >>",
        };
        for (var p = 0; p < pages; p++) objs.Add("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>");
        for (var k = 0; k < flat.Count; k++)
        {
            var (node, parent, kids) = flat[k];
            var siblings = parent < 0 ? rootIds : flat[parent].Kids;
            var at = siblings.IndexOf(k);
            var sb = new System.Text.StringBuilder($"<< /Title {Hex(node.Title)} /Parent {(parent < 0 ? 3 : Obj(parent))} 0 R");
            if (at > 0) sb.Append($" /Prev {Obj(siblings[at - 1])} 0 R");
            if (at < siblings.Count - 1) sb.Append($" /Next {Obj(siblings[at + 1])} 0 R");
            if (kids.Count > 0) sb.Append($" /First {Obj(kids[0])} 0 R /Last {Obj(kids[^1])} 0 R /Count {kids.Count}");
            if (node.Dest is "uri") sb.Append(" /A << /S /URI /URI (http://127.0.0.1:9/never-opened) >>");
            else if (node.Dest is { } d && d.StartsWith("goto:")) sb.Append($" /A << /S /GoTo /D [{4 + int.Parse(d[5..])} 0 R /Fit] >>");
            else if (node.Dest is { } n) sb.Append($" /Dest [{(int.Parse(n) < pages ? (4 + int.Parse(n)).ToString() : "9999")} 0 R /Fit]");
            sb.Append(" >>");
            objs.Add(sb.ToString());
        }
        tamper?.Invoke(objs, [pages, flat.Count]);
        var text = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objs.Count; i++) { offsets.Add(text.Length); text.Append($"{i + 1} 0 obj\n{objs[i]}\nendobj\n"); }
        var xref = text.Length;
        text.Append($"xref\n0 {objs.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) text.Append($"{o:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {objs.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var path = Path.Combine(Path.GetTempPath(), $"pocketpdf-outline-{Guid.NewGuid():N}-{name}");
        File.WriteAllBytes(path, System.Text.Encoding.ASCII.GetBytes(text.ToString()));
        return path;
    }

    private static string Titles(PdfOutline o) => string.Join("|", OutlineLimits.Walk(o).Select(e => new string(' ', 0) + e.Title));

    [Test] public async Task N40_a_document_without_bookmarks_gives_an_empty_outline_quickly()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("multi-page.pdf"), null);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var outline = await client.GetOutlineAsync(doc.Handle);
        Check.True(outline.IsEmpty && outline.Roots.Count == 0 && !outline.Truncated);
        Check.True(sw.ElapsedMilliseconds < 2000);
        await client.CloseAsync(doc.Handle);
    }

    [Test] public async Task N41_nested_unicode_bookmarks_on_different_pages_come_back_with_their_real_pages()
    {
        var tree = new List<Bm>
        {
            new("Chapter 1", "0", [new("Section 1.1", "1"), new("Übersicht — Größe", "3", [new("第一章 はじめに", "4")])]),
            new("مقدمة وعنوان", "5"),
            new("Привет, мир 😀", "2"),
        };
        var path = WriteOutlinePdf("nested.pdf", 6, tree);
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            var o = await client.GetOutlineAsync(doc.Handle);
            Check.Equal(6, o.Count); Check.Equal(3, o.Roots.Count);
            Check.Equal("Chapter 1|Section 1.1|Übersicht — Größe|第一章 はじめに|مقدمة وعنوان|Привет, мир 😀", Titles(o));
            Check.Equal("0,1,3,4,5,2", string.Join(",", OutlineLimits.Walk(o).Select(e => e.PageIndex)));
            Check.Equal("Section 1.1,Übersicht — Größe", string.Join(",", o.Roots[0].Children.Select(c => c.Title)));
            Check.Equal("第一章 はじめに", o.Roots[0].Children[1].Children.Single().Title);
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N42_missing_invalid_and_action_destinations_are_not_navigable_and_nothing_is_opened()
    {
        var tree = new List<Bm>
        {
            new("No destination", null),
            new("Page that does not exist", "50"),
            new("Web link", "uri"),
            new("GoTo action", "goto:2"),
            new("Normal", "1"),
        };
        var path = WriteOutlinePdf("dests.pdf", 3, tree);
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            var o = await client.GetOutlineAsync(doc.Handle);
            Check.Equal("No destination|Page that does not exist|Web link|GoTo action|Normal", Titles(o));
            Check.Equal("-1,-1,-1,2,1", string.Join(",", OutlineLimits.Walk(o).Select(e => e.PageIndex)));   // a GoTo resolves to its page; a link never does
            Check.True(OutlineLimits.Walk(o).Where(e => e.Title is "Web link" or "No destination").All(e => !e.CanNavigate));
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N43_a_large_outline_arrives_in_several_slices_and_is_reassembled_exactly()
    {
        var tree = Enumerable.Range(0, 3000).Select(i => new Bm($"Entry {i:D4} " + new string('é', 90), (i % 7).ToString())).ToList();
        var path = WriteOutlinePdf("large.pdf", 7, tree);
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            var o = await client.GetOutlineAsync(doc.Handle);
            Check.Equal(3000, o.Count); Check.True(!o.Truncated);
            Check.Equal("Entry 0000 " + new string('é', 90), o.Roots[0].Title); Check.Equal("Entry 2999 " + new string('é', 90), o.Roots[2999].Title);
            Check.Equal(2999 % 7, o.Roots[2999].PageIndex);
            Check.True(OutlineLimits.Walk(o).Select(e => e.Id).SequenceEqual(Enumerable.Range(0, 3000)));   // no entry lost, repeated or reordered across slices
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N44_more_bookmarks_than_the_limit_are_cut_off_and_reported_not_rejected()
    {
        var tree = Enumerable.Range(0, OutlineLimits.MaxEntries + 50).Select(i => new Bm("b" + i, "0")).ToList();
        var path = WriteOutlinePdf("huge-outline.pdf", 1, tree);
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            var o = await client.GetOutlineAsync(doc.Handle);
            Check.Equal(OutlineLimits.MaxEntries, o.Count); Check.True(o.Truncated);
            Check.Equal("Worker still alive", (await client.CheckHealthAsync()).State == WorkerState.Ready ? "Worker still alive" : "dead");
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N45_excessive_nesting_is_cut_at_the_depth_limit_and_reported()
    {
        var node = new Bm("L" + 60, "0");
        for (var d = 59; d >= 0; d--) node = new Bm("L" + d, "0", [node]);
        var path = WriteOutlinePdf("deep.pdf", 1, [node]);
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            var o = await client.GetOutlineAsync(doc.Handle);
            Check.Equal(OutlineLimits.MaxDepth, o.Count); Check.True(o.Truncated);
            Check.Equal("L" + (OutlineLimits.MaxDepth - 1), OutlineLimits.Walk(o).Last().Title);
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N46_a_bookmark_chain_that_loops_back_on_itself_ends_and_the_worker_survives()
    {
        var tree = new List<Bm> { new("one", "0"), new("two", "0", [new("two-a", "0")]), new("three", "0") };
        // Make the last bookmark's Next point back to the first, and the child's Next to its own parent.
        var path = WriteOutlinePdf("loop.pdf", 1, tree, (objs, info) =>
        {
            var first = 4 + info[0];
            objs[first + 3 - 1] = objs[first + 3 - 1].Replace(" >>", $" /Next {first} 0 R >>");          // "three" -> "one"
            objs[first + 2 - 1] = objs[first + 2 - 1].Replace(" >>", $" /Next {first + 1} 0 R >>");      // "two-a" -> "two"
        });
        try
        {
            var client = Make();
            var doc = await client.OpenAsync(path, null);
            var o = await client.GetOutlineAsync(doc.Handle);
            Check.True(o.Count is >= 1 and <= 4);                                                         // finite, and never more entries than the file has
            Check.Equal(WorkerState.Ready, (await client.CheckHealthAsync()).State);
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N47_outline_of_a_closed_or_unknown_document_is_an_error_and_other_documents_are_unaffected()
    {
        var path = WriteOutlinePdf("two.pdf", 2, [new("A", "0"), new("B", "1")]);
        try
        {
            var client = Make();
            var a = await client.OpenAsync(path, null);
            var b = await client.OpenAsync(Fx("multi-page.pdf"), null);
            await client.CloseAsync(a.Handle);
            Check.Equal(PdfErrorCode.UnknownDocument, (await Expect(client.GetOutlineAsync(a.Handle))).Code);
            Check.True((await client.GetOutlineAsync(b.Handle)).IsEmpty);                                 // the other document answers on its own
            await client.CloseAsync(b.Handle);
        }
        finally { File.Delete(path); }
    }

    // ---- Phase 2F: passwords and file errors, through the real worker and the real PDFium ----

    [Test] public async Task N50_user_and_owner_passwords_open_the_document_and_a_wrong_or_missing_one_does_not()
    {
        var client = Make();
        var path = FxEnc("user-aes256.pdf");                                                         // user password differs from owner password
        Check.Equal(PdfErrorCode.PasswordRequired, (await Expect(client.OpenAsync(path, null))).Code);
        Check.Equal(PdfErrorCode.PasswordRequired, (await Expect(client.OpenAsync(path, ""))).Code);   // empty means none
        Check.Equal(PdfErrorCode.PasswordIncorrect, (await Expect(client.OpenAsync(path, "wrong"))).Code);
        Check.Equal(PdfErrorCode.PasswordIncorrect, (await Expect(client.OpenAsync(path, "USER-PASS-256"))).Code);   // case matters
        foreach (var pw in new[] { "user-pass-256", "owner-pass-256" })
        {
            var doc = await client.OpenAsync(path, pw);
            Check.True((await client.RenderPageAsync(doc.Handle, 0, 0.5)).Width > 0);                // really readable, not just "opened"
            await client.CloseAsync(doc.Handle);
        }
        Check.Equal(0L, (await client.CheckHealthAsync()).NativeBytes);                                // failed attempts left nothing behind
    }

    [Test] public async Task N51_a_document_with_only_an_owner_password_opens_without_asking()
    {
        var client = Make();
        var doc = await client.OpenAsync(FxEnc("owner-only-aes256.pdf"), null);
        Check.True((await client.RenderPageAsync(doc.Handle, 0, 0.5)).Width > 0);
        await client.CloseAsync(doc.Handle);
        var withOwner = await client.OpenAsync(FxEnc("owner-only-aes256.pdf"), "owner-pass-only");   // supplying the owner password is fine too
        await client.CloseAsync(withOwner.Handle);
    }

    [Test] public async Task N52_older_128_bit_AES_and_unicode_passwords_work()
    {
        var client = Make();
        var a = await client.OpenAsync(FxEnc("user-aes128.pdf"), "user-pass-128");
        var b = await client.OpenAsync(FxEnc("unicode-aes256.pdf"), "pässwörd-日本語");
        Check.True(a.PageCount == 1 && b.PageCount == 1);
        Check.Equal(PdfErrorCode.PasswordIncorrect, (await Expect(client.OpenAsync(FxEnc("unicode-aes256.pdf"), "passwörd-日本語"))).Code);
        await client.CloseAsync(a.Handle); await client.CloseAsync(b.Handle);
    }

    [Test] public async Task N53_unacceptable_passwords_are_refused_before_the_engine_sees_them()
    {
        var client = Make();
        var path = FxEnc("user-aes256.pdf");
        Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(client.OpenAsync(path, "abc\0def"))).Code);
        Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(client.OpenAsync(path, new string('x', DocumentLimits.MaxPasswordChars + 1)))).Code);
        var ok = await client.OpenAsync(path, "user-pass-256");                                         // the worker is unharmed
        await client.CloseAsync(ok.Handle);
    }

    [Test] public async Task N54_several_encrypted_documents_open_independently_and_close_one_by_one()
    {
        var client = Make();
        var copyA = CopyFixture(FxEnc("user-aes256.pdf"), "tab-a.pdf");
        var copyB = CopyFixture(FxEnc("unicode-aes256.pdf"), "tab-b.pdf");
        try
        {
            var a = await client.OpenAsync(copyA, "user-pass-256");
            Check.Equal(PdfErrorCode.PasswordIncorrect, (await Expect(client.OpenAsync(copyB, "user-pass-256"))).Code);   // A's password does not open B
            var b = await client.OpenAsync(copyB, "pässwörd-日本語");
            Check.Equal(2, (await client.CheckHealthAsync()).OpenDocuments);
            await client.CloseAsync(a.Handle);
            Check.True((await client.RenderPageAsync(b.Handle, 0, 0.5)).Width > 0);                                      // B is untouched
            await client.CloseAsync(b.Handle);
            Check.Equal(0L, (await client.CheckHealthAsync()).NativeBytes);
        }
        finally { File.Delete(copyA); File.Delete(copyB); }
    }

    private static string CopyFixture(string source, string name)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pocketpdf-pw-{Guid.NewGuid():N}-{name}");
        File.Copy(source, path);
        return path;
    }

    [Test] public async Task N55_missing_file_folder_and_corrupted_files_give_the_right_codes()
    {
        var client = Make();
        Check.Equal(PdfErrorCode.FileNotFound, (await Expect(client.OpenAsync(Path.Combine(Path.GetTempPath(), $"pocketpdf-none-{Guid.NewGuid():N}.pdf"), null))).Code);
        Check.Equal(PdfErrorCode.FileNotFound, (await Expect(client.OpenAsync(Path.Combine(Path.GetTempPath(), $"pocketpdf-nodir-{Guid.NewGuid():N}", "x.pdf"), null))).Code);
        Check.Equal(PdfErrorCode.AccessDenied, (await Expect(client.OpenAsync(Path.GetTempPath(), null))).Code);          // a folder is not a file the user may read as one
        foreach (var name in new[] { "corrupted-header.pdf", "corrupted-truncated.pdf", "renamed-image.pdf" })
            Check.Equal(PdfErrorCode.NotPdfOrDamaged, (await Expect(client.OpenAsync(Fx(name), null))).Code);
        var fine = await client.OpenAsync(Fx("one-page.pdf"), null);                                                          // and the worker carries on
        await client.CloseAsync(fine.Handle);
    }

    [Test] public async Task N56_a_file_another_handle_holds_exclusively_is_reported_as_in_use()
    {
        var path = CopyFixture(Fx("one-page.pdf"), "locked.pdf");
        try
        {
            var client = Make();
            await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Check.Equal(PdfErrorCode.FileLocked, (await Expect(client.OpenAsync(path, null))).Code);
            }
            var doc = await client.OpenAsync(path, null);                                                                     // released: now it opens
            await client.CloseAsync(doc.Handle);
        }
        finally { File.Delete(path); }
    }

    [Test] public async Task N57_a_document_claiming_too_many_pages_is_refused_and_the_worker_and_memory_are_unharmed()
    {
        var path = WriteOutlinePdf("too-many-pages.pdf", DocumentLimits.MaxPages + 1, []);
        try
        {
            var client = Make();
            Check.Equal(PdfErrorCode.TooManyPages, (await Expect(client.OpenAsync(path, null))).Code);
            Check.Equal(0, (await client.CheckHealthAsync()).OpenDocuments); Check.Equal(0L, (await client.CheckHealthAsync()).NativeBytes);
            var fine = await client.OpenAsync(Fx("one-page.pdf"), null);
            await client.CloseAsync(fine.Handle);
        }
        finally { File.Delete(path); }
    }


    // ---- Phase 2G: the print page source against the real engine (no printer involved) ----

    private static bool HasInk(PdfBitmap b)
    {
        // Opaque white where nothing is drawn; any other pixel means the page has content.
        for (var i = 0; i < b.Bgra.Length; i += 4) if (b.Bgra[i] != 255 || b.Bgra[i + 1] != 255 || b.Bgra[i + 2] != 255) return true;
        return false;
    }

    [Test] public async Task N58_the_print_page_source_renders_real_pages_at_print_resolution_one_at_a_time()
    {
        var client = Make();
        var doc = await client.OpenAsync(Fx("multi-page.pdf"), null);
        var settings = new PocketPDF.Presentation.Printing.PrintSettings();                       // A4, fit, centred
        var caps = PocketPDF.Presentation.Printing.PrinterCapabilities.Basic;
        var source = await PocketPDF.Presentation.Printing.PdfPrintPageSource.CreateAsync(client, doc.Handle, [2, 1], settings, caps);
        Check.Equal(2, source.Count);
        var first = await Task.Run(() => source.GetPage(0, CancellationToken.None));              // the job service calls from a background thread, never the UI thread
        Check.True(first.Bitmap.Width > 1000 && first.Bitmap.Height > 1000);                       // ~300 dpi on A4 is about 2480 x 3508 pixels
        Check.True(first.Placement.Scale > 0 && first.Placement.Width <= source.SheetWidthPoints + 0.01 && first.Placement.Height <= source.SheetHeightPoints + 0.01);
        Check.True(HasInk(first.Bitmap));
        var second = await Task.Run(() => source.GetPage(1, CancellationToken.None));
        Check.True(second.Bitmap.Width > 0);
        await client.CloseAsync(doc.Handle);
        var gone = false;
        try { await Task.Run(() => source.GetPage(0, CancellationToken.None)); } catch (PocketPDF.Presentation.Printing.PrintException e) { gone = e.Message.Contains("no longer open"); }
        Check.True(gone);                                                                          // a closed document gives a plain message, not a crash
    }

    [Test] public async Task N59_an_encrypted_document_prints_after_the_password_was_accepted_and_the_password_is_not_in_any_print_text()
    {
        var client = Make();
        var doc = await client.OpenAsync(FxEnc("user-aes256.pdf"), "user-pass-256");
        var source = await PocketPDF.Presentation.Printing.PdfPrintPageSource.CreateAsync(client, doc.Handle, Enumerable.Range(1, doc.PageCount).ToArray(),
            new PocketPDF.Presentation.Printing.PrintSettings(), PocketPDF.Presentation.Printing.PrinterCapabilities.Basic);
        var page = await Task.Run(() => source.GetPage(0, CancellationToken.None));
        Check.True(page.Bitmap.Width > 0 && HasInk(page.Bitmap));
        await client.CloseAsync(doc.Handle);
        var vm = new PocketPDF.Presentation.Printing.PrintViewModel(client, doc.Handle, "user-aes256.pdf", doc.PageCount, 1, new NoPrinters(), new NoJobs());
        await vm.InitializeAsync();
        Check.True(!(vm.Message ?? "").Contains("user-pass-256") && !vm.Title.Contains("user-pass-256"));
        vm.Dispose();
    }

    private sealed class NoPrinters : PocketPDF.Presentation.Printing.IPrinterService
    {
        public Task<IReadOnlyList<PocketPDF.Presentation.Printing.PrinterInfo>> GetPrintersAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<PocketPDF.Presentation.Printing.PrinterInfo>>([]);
        public Task<PocketPDF.Presentation.Printing.PrinterCapabilities> GetCapabilitiesAsync(string printerName, CancellationToken ct = default) => throw new NotSupportedException();
    }
    private sealed class NoJobs : PocketPDF.Presentation.Printing.IPrintJobService
    {
        public Task<PocketPDF.Presentation.Printing.PrintResult> PrintAsync(PocketPDF.Presentation.Printing.PrintJobRequest request, IProgress<int> progress, CancellationToken ct) => throw new NotSupportedException();
    }

    // NOT SUPPORTED: cancellation of a PDFium open that is already running. FPDF_LoadMemDocument64 has no pause or cancel hook, and
    // the worker reads its next message only after the current one finishes. The only mechanism is the bounded kill tested above.
}
