using PocketPDF.Application;
using PocketPDF.Core.Pdf;
using PocketPDF.Pdf.Pdfium;

namespace PocketPDF.Tests;

/// <summary>Findings 2 and 4: the library hash is mandatory and verified before any load; the memory budget rejects every invalid input.</summary>
public sealed class IntegrityAndLimitsTests : IDisposable
{
    private readonly TempFolder _temp = new();
    public void Dispose() => _temp.Dispose();

    private string FileWith(byte[] bytes) { var p = Path.Combine(_temp.Root, Guid.NewGuid().ToString("N") + ".bin"); File.WriteAllBytes(p, bytes); return p; }
    private static string HashOf(byte[] bytes) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
    private static readonly byte[] NotALibrary = "this is not a native library"u8.ToArray();

    private static PdfEngineException Init(string path, string? hash)
    {
        using var engine = new PdfiumEngine();
        try { engine.Initialize(path, hash); }
        catch (PdfEngineException e) { return e; }
        throw new Exception("Initialize was accepted.");
    }

    // ---- Finding 2 ----

    [Test] public void I01_a_missing_hash_is_rejected_before_the_file_is_touched()
    {
        var before = PdfiumNative_Attempts();
        Check.Equal(PdfErrorCode.IntegrityHashInvalid, Init(Path.Combine(_temp.Root, "does-not-exist"), null).Code);   // the file does not exist: the hash is checked first
        Check.Equal(before, PdfiumNative_Attempts());
    }

    [Test] public void I02_empty_short_long_and_non_hex_hashes_are_rejected_without_any_load()
    {
        var path = FileWith(NotALibrary);
        var before = PdfiumNative_Attempts();
        foreach (var bad in new[] { "", " ", new string('a', 63), new string('a', 65), new string('g', 64), new string('a', 63) + "!", new string('a', 32) + " " + new string('a', 31), "0x" + new string('a', 62) })
            Check.Equal(PdfErrorCode.IntegrityHashInvalid, Init(path, bad).Code);
        Check.Equal(before, PdfiumNative_Attempts());
    }

    [Test] public void I03_a_well_formed_but_wrong_hash_is_rejected_and_nothing_is_loaded()
    {
        var path = FileWith(NotALibrary);
        var before = PdfiumNative_Attempts();
        var error = Init(path, new string('0', 64));
        Check.Equal(PdfErrorCode.IntegrityCheckFailed, error.Code);   // not EngineLoadFailed: the loader was never reached
        Check.Equal(before, PdfiumNative_Attempts());
    }

    [Test] public void I04_a_file_changed_after_its_hash_was_recorded_is_rejected()
    {
        var original = (byte[])NotALibrary.Clone();
        var recorded = HashOf(original);
        var tampered = (byte[])original.Clone(); tampered[5] ^= 0x01;
        var path = FileWith(tampered);
        var before = PdfiumNative_Attempts();
        Check.Equal(PdfErrorCode.IntegrityCheckFailed, Init(path, recorded).Code);
        Check.Equal(before, PdfiumNative_Attempts());
    }

    [Test] public void I05_the_correct_hash_reaches_the_loader_exactly_once_and_either_casing_is_accepted()
    {
        // The file is not a real library, so the load is refused: that is how this test sees that the hash check passed.
        foreach (var text in new[] { HashOf(NotALibrary), HashOf(NotALibrary).ToUpperInvariant() })
        {
            var path = FileWith(NotALibrary);
            var before = PdfiumNative_Attempts();
            Check.Equal(PdfErrorCode.EngineLoadFailed, Init(path, text).Code);
            Check.Equal(before + 1, PdfiumNative_Attempts());
        }
    }

    [Test] public void I06_the_diagnostic_shows_both_hashes_and_nothing_else()
    {
        var path = FileWith(NotALibrary);
        using var engine = new PdfiumEngine();
        try { engine.Initialize(path, new string('1', 64)); } catch (PdfEngineException) { }
        var text = engine.LastIntegrityDiagnostic!;
        Check.Equal($"expected={new string('1', 64)} actual={HashOf(NotALibrary)}", text);
        Check.True(!text.Contains(_temp.Root) && !text.Contains("native library"));
    }

    [Test] public void I07_a_relative_library_path_is_rejected_even_with_the_right_hash()
    {
        Check.Equal(PdfErrorCode.EngineLoadFailed, Init("relative/library.so", HashOf(NotALibrary)).Code);
    }

    [Test] public void I08_the_sha256_pin_type_accepts_only_exactly_64_hex_characters_and_normalises_case()
    {
        Check.True(Sha256Pin.TryParse(new string('A', 64), out var pin) && pin.Value == new string('a', 64));
        foreach (var bad in new string?[] { null, "", new string('a', 63), new string('a', 65), new string('z', 64) }) Check.True(!Sha256Pin.TryParse(bad, out _));
        try { Sha256Pin.Parse(null); throw new Exception("accepted"); } catch (ArgumentException) { }
    }

    [Test] public void I09_production_start_options_cannot_be_built_without_a_valid_hash_or_with_relative_paths()
    {
        var worker = Path.GetFullPath("worker"); var lib = Path.GetFullPath("lib");
        foreach (var bad in new string?[] { null, "", new string('a', 10), new string('x', 64) })
        {
            try { _ = new WorkerStartOptions(worker, lib, bad!); throw new Exception("accepted " + bad); } catch (ArgumentException) { }
        }
        try { _ = new WorkerStartOptions("worker", lib, new string('a', 64)); throw new Exception("accepted"); } catch (ArgumentException) { }
        try { _ = new WorkerStartOptions(worker, "lib", new string('a', 64)); throw new Exception("accepted"); } catch (ArgumentException) { }
        var ok = new WorkerStartOptions(worker, lib, new string('A', 64));
        Check.Equal(new string('a', 64), ok.LibrarySha256!.Value.Value);
    }

    [Test] public async Task I10_the_worker_refuses_an_init_request_that_has_no_hash()
    {
        // A request built by hand, bypassing the host-side options, still cannot make the worker load an unverified library.
        var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "PocketPDF.Worker.exe" : "PocketPDF.Worker")), new WorkerLimits(), new WorkerTests.QuietLogForTests(), null);
        try
        {
            var lib = FileWith(NotALibrary);
            foreach (var bad in new string?[] { null, "", "abc" })
            {
                try { await client.SendAsync(new WorkerRequest(0, WorkerOps.Init, LibraryPath: lib, LibrarySha256: bad), default); throw new Exception("accepted"); }
                catch (PdfWorkerException e) { Check.Equal(PdfErrorCode.IntegrityHashInvalid, e.Code); }
            }
        }
        finally { await client.DisposeAsync(); }
    }

    private static int PdfiumNative_Attempts() => (int)typeof(PdfiumEngine).Assembly.GetType("PocketPDF.Pdf.Pdfium.PdfiumNative")!
        .GetField("LoadAttempts", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!.GetValue(null)!;

    // ---- Finding 4 ----

    private static void Rejects(WorkerLimits limits, string because)
    {
        try { limits.Validate(); }
        catch (ArgumentException) { return; }
        throw new Exception("Accepted: " + because);
    }

    [Test] public void V01_negative_reserves_are_rejected_and_cannot_hide_a_too_small_limit()
    {
        var d = new WorkerLimits();
        Rejects(d with { ManagedReserveBytes = -1 }, "negative managed reserve");
        Rejects(d with { RenderReserveBytes = -1 }, "negative render reserve");
        // The old defect: huge negative reserves cancel the document budget and make an impossible configuration look fine.
        Rejects(d with { ManagedReserveBytes = -(10L << 30), MaxProcessMemoryBytes = 64L << 20 }, "negative reserve cancelling the worst case");
        Check.True(!(d with { ManagedReserveBytes = -1 }).TryComputeWorstCase(out _));
    }

    [Test] public void V02_zero_values_are_rejected_where_zero_has_no_meaning()
    {
        var d = new WorkerLimits();
        Rejects(d with { ManagedReserveBytes = 0 }, "zero managed reserve");
        Rejects(d with { RenderReserveBytes = 0 }, "zero render reserve");
        Rejects(d with { MaxFileBytes = 0 }, "zero file size");
        Rejects(d with { MaxAggregateDocumentBytes = 0 }, "zero aggregate");
        Rejects(d with { MaxOpenDocuments = 0 }, "zero documents");
        Rejects(d with { MaxProcessMemoryBytes = 0 }, "zero worker limit");
        Rejects(d with { MaxFailures = 0 }, "zero failures");
        Rejects(d with { RequestTimeout = TimeSpan.Zero }, "zero timeout");
        Rejects(d with { QueueTimeout = TimeSpan.FromSeconds(-1) }, "negative timeout");
    }

    [Test] public void V03_nan_and_infinite_and_out_of_range_overhead_factors_are_rejected()
    {
        var d = new WorkerLimits();
        foreach (var f in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0.0, 0.99, -2.0, WorkerLimits.HardMaxOverheadFactor + 0.01 })
            Rejects(d with { ParseOverheadFactor = f }, "factor " + f);
    }

    [Test] public void V04_extremely_large_sizes_counts_and_limits_are_rejected()
    {
        var d = new WorkerLimits();
        Rejects(d with { MaxFileBytes = long.MaxValue }, "huge file");
        Rejects(d with { MaxFileBytes = WorkerLimits.HardMaxFileBytes + 1 }, "file over the ceiling");
        Rejects(d with { MaxOpenDocuments = int.MaxValue }, "huge document count");
        Rejects(d with { MaxOpenDocuments = WorkerLimits.HardMaxOpenDocuments + 1 }, "count over the ceiling");
        Rejects(d with { MaxProcessMemoryBytes = long.MaxValue }, "huge process limit");
        Rejects(d with { MaxQueuedRequests = int.MaxValue }, "huge queue");
    }

    [Test] public void V05_arithmetic_overflow_is_rejected_and_never_wraps()
    {
        var d = new WorkerLimits { MaxProcessMemoryBytes = WorkerLimits.HardMaxProcessMemoryBytes };
        var overflow = d with { MaxAggregateDocumentBytes = long.MaxValue, MaxFileBytes = 1, MaxOpenDocuments = 1 };
        Check.True(!overflow.TryComputeWorstCase(out _));
        Rejects(overflow, "aggregate x factor overflows");
        var sum = d with { MaxAggregateDocumentBytes = 1L << 30, ManagedReserveBytes = long.MaxValue - 100, RenderReserveBytes = 200 };
        Check.True(!sum.TryComputeWorstCase(out _));
        Rejects(sum, "reserve sum overflows");
        try { _ = overflow.WorstCaseBytes; throw new Exception("returned a value"); } catch (InvalidOperationException) { }
    }

    [Test] public void V06_the_aggregate_budget_must_cover_every_allowed_file_and_the_allowed_number_of_them()
    {
        var d = new WorkerLimits();
        Rejects(d with { MaxFileBytes = d.MaxAggregateDocumentBytes + 1 }, "one file larger than the aggregate");
        Rejects(d with { MaxFileBytes = d.MaxAggregateDocumentBytes / d.MaxOpenDocuments + 1 }, "count x file exceeds the aggregate by one byte");
        Rejects(d with { MaxOpenDocuments = d.MaxOpenDocuments + 1 }, "one more document than the aggregate covers");
        (d with { MaxFileBytes = d.MaxAggregateDocumentBytes / d.MaxOpenDocuments }).Validate();   // the exact boundary
        Rejects(d with { MaxProcessMemoryBytes = d.WorstCaseBytes - 1 }, "worst case one byte over the limit");
        (d with { MaxProcessMemoryBytes = d.WorstCaseBytes }).Validate();
    }

    [Test] public void V07_the_minimum_normal_and_maximum_supported_configurations_are_valid()
    {
        var minimum = new WorkerLimits { MaxFileBytes = 1, MaxAggregateDocumentBytes = 1, MaxOpenDocuments = 1, ManagedReserveBytes = 1, RenderReserveBytes = 1, ParseOverheadFactor = 1.0, MaxProcessMemoryBytes = 4, MaxQueuedRequests = 0 };
        minimum.Validate();
        Check.Equal(3L, minimum.WorstCaseBytes);
        var normal = new WorkerLimits();
        normal.Validate();
        Check.Equal((512L << 20) + (96L << 20) + 256_000_000L, normal.WorstCaseBytes);    // 256 MiB x 2.0 + 96 MiB + one 64 Mpx BGRA bitmap (256,000,000 B) = 893,534,208 B, about 852 MiB
        var maximum = new WorkerLimits
        {
            MaxFileBytes = WorkerLimits.HardMaxFileBytes / WorkerLimits.HardMaxOpenDocuments, MaxOpenDocuments = WorkerLimits.HardMaxOpenDocuments,
            MaxAggregateDocumentBytes = WorkerLimits.HardMaxFileBytes, ParseOverheadFactor = 8.0, ManagedReserveBytes = 1L << 30, RenderReserveBytes = 1L << 30,
            MaxProcessMemoryBytes = WorkerLimits.HardMaxProcessMemoryBytes, MaxQueuedRequests = WorkerLimits.HardMaxQueuedRequests,
        };
        maximum.Validate();
        Check.Equal(10L << 30, maximum.WorstCaseBytes);    // 1 GiB x 8 + 1 GiB + 1 GiB
    }

    [Test] public void V08_validation_never_changes_the_values_it_is_given()
    {
        var d = new WorkerLimits { ManagedReserveBytes = -5 };
        try { d.Validate(); } catch (ArgumentException) { }
        Check.Equal(-5L, d.ManagedReserveBytes);   // rejected, not clamped
    }
}
