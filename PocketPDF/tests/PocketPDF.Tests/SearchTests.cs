using PocketPDF.Application;
using PocketPDF.Core.Pdf;
using PocketPDF.Worker;

namespace PocketPDF.Tests;

/// <summary>Text search through the worker protocol, without PDFium. The real engine is covered by the native tests.</summary>
public sealed class SearchTests
{
    private static PdfSearchHit Hit(params (double l, double t, double r, double b)[] rs) => new(rs.Select(x => new PdfRect(x.l, x.t, x.r, x.b)).ToArray());

    [Test] public void Q01_queries_and_options_are_validated()
    {
        Check.True(SearchLimits.IsValidQuery("fox"));
        Check.True(SearchLimits.IsValidQuery(new string('a', SearchLimits.MaxQueryChars)));
        Check.True(!SearchLimits.IsValidQuery(new string('a', SearchLimits.MaxQueryChars + 1)));
        Check.True(!SearchLimits.IsValidQuery(null));
        Check.True(!SearchLimits.IsValidQuery(""));
        Check.True(!SearchLimits.IsValidQuery("   "));
        Check.True(!SearchLimits.IsValidQuery("a\0b"));
        foreach (var ok in new[] { 0, 1, 2, 3 }) Check.True(SearchLimits.IsValidOptions(ok));
        foreach (var bad in new[] { -1, 4, 255, int.MaxValue, int.MinValue }) Check.True(!SearchLimits.IsValidOptions(bad));
    }

    [Test] public void Q02_hits_round_trip_through_the_flat_wire_form()
    {
        var hits = new[] { Hit((10, 20, 50, 32)), Hit((1.234, 2.345, 3.456, 4.567), (5, 6, 7, 8)) };
        var (counts, rects) = SearchLimits.Flatten(hits);
        Check.Equal("1,2", string.Join(",", counts));
        Check.Equal(12, rects.Length);
        var back = SearchLimits.TryUnflatten(2, counts, rects)!;
        Check.Equal(2, back.Count); Check.Equal(2, back[1].Rects.Count);
        Check.Equal(1.23, back[1].Rects[0].Left); Check.Equal(4.57, back[1].Rects[0].Bottom);   // two decimals on the wire
        Check.Equal(0, SearchLimits.TryUnflatten(0, null, null)!.Count);
    }

    [Test] public void Q03_an_inconsistent_search_answer_is_refused()
    {
        double[] one = [1, 2, 3, 4];
        Check.True(SearchLimits.TryUnflatten(1, [1], one) is not null);
        Check.True(SearchLimits.TryUnflatten(-1, [], []) is null);
        Check.True(SearchLimits.TryUnflatten(2, [1], one) is null);                                    // count array too short
        Check.True(SearchLimits.TryUnflatten(1, [1], [1, 2, 3]) is null);                              // rectangle numbers missing
        Check.True(SearchLimits.TryUnflatten(1, [1], [1, 2, 3, 4, 5]) is null);                        // extra numbers
        Check.True(SearchLimits.TryUnflatten(1, [0], []) is null);                                     // a hit with no rectangle
        Check.True(SearchLimits.TryUnflatten(1, [SearchLimits.MaxRectsPerHit + 1], new double[(SearchLimits.MaxRectsPerHit + 1) * 4]) is null);
        Check.True(SearchLimits.TryUnflatten(1, [-1], []) is null);
        Check.True(SearchLimits.TryUnflatten(SearchLimits.MaxHitsPerPage + 1, new int[SearchLimits.MaxHitsPerPage + 1], []) is null);
        Check.True(SearchLimits.TryUnflatten(1, [1], [1, 2, double.NaN, 4]) is null);
        Check.True(SearchLimits.TryUnflatten(1, [1], [1, 2, double.PositiveInfinity, 4]) is null);
        Check.True(SearchLimits.TryUnflatten(1, [1], [0, 0, SearchLimits.MaxCoordinate * 2, 4]) is null);
        Check.True(SearchLimits.TryUnflatten(1, [1], [10, 0, 5, 4]) is null);                          // right before left
        Check.True(SearchLimits.TryUnflatten(1, [1], [0, 10, 5, 4]) is null);                          // bottom above top
    }

    [Test] public async Task Q04_the_worker_answers_a_search_with_numbers_only()
    {
        var engine = new RenderTests.FakeEngine { SearchResult = new(2, [Hit((10, 20, 50, 32)), Hit((60, 20, 90, 32), (10, 40, 30, 52))], true) };
        var r = await RenderTests.Ask(engine, new WorkerRequest(1, WorkerOps.Search, DocumentId: 1, PageIndex: 2, Query: "fox", SearchOptions: 1));
        Check.True(r.Ok);
        Check.Equal(2, r.HitCount); Check.True(r.Truncated);
        Check.Equal("1,2", string.Join(",", r.RectCounts!)); Check.Equal(12, r.Rects!.Length);
        Check.Equal(1, engine.SearchCalls);
        Check.True(typeof(WorkerResponse).GetProperties().All(p => p.PropertyType != typeof(string)));   // the answer cannot carry page text
        Check.True(!new WorkerRequest(1, WorkerOps.Search, Query: "secret words").ToString().Contains("secret"));   // the search text is not logged
    }

    [Test] public async Task Q05_the_worker_refuses_bad_queries_and_passes_engine_errors_as_codes()
    {
        var engine = new RenderTests.FakeEngine();
        foreach (var bad in new[] { null, "", "  ", new string('x', 257), "a\0b" })
            Check.Equal(PdfErrorCode.InvalidRequest, (await RenderTests.Ask(engine, new WorkerRequest(1, WorkerOps.Search, DocumentId: 1, Query: bad))).Error);
        Check.Equal(PdfErrorCode.InvalidRequest, (await RenderTests.Ask(engine, new WorkerRequest(1, WorkerOps.Search, DocumentId: 1, Query: "ok", SearchOptions: 9))).Error);
        Check.Equal(0, engine.SearchCalls);   // PDFium was never asked
        foreach (var code in new[] { PdfErrorCode.InvalidPage, PdfErrorCode.UnknownDocument, PdfErrorCode.RenderFailed })
        {
            var r = await RenderTests.Ask(new RenderTests.FakeEngine { Throw = code }, new WorkerRequest(1, WorkerOps.Search, DocumentId: 1, Query: "ok"));
            Check.True(!r.Ok); Check.Equal(code, r.Error);
        }
    }

    private sealed class NullLog : PocketPDF.Core.Abstractions.IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    [Test] public async Task Q06_the_client_refuses_bad_searches_and_stale_handles_without_starting_a_worker()
    {
        await using var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests("/nonexistent/PocketPDF.Worker"), new WorkerLimits(), new NullLog(), null);
        async Task<PdfErrorCode> Code(Func<Task> call) { try { await call(); } catch (PdfWorkerException e) { return e.Code; } throw new Exception("Expected PdfWorkerException."); }
        var h = new PdfDocumentHandle(1, 1);
        Check.Equal(PdfErrorCode.InvalidPage, await Code(() => client.SearchPageAsync(h, -1, "x")));
        Check.Equal(PdfErrorCode.InvalidRequest, await Code(() => client.SearchPageAsync(h, 0, "")));
        Check.Equal(PdfErrorCode.InvalidRequest, await Code(() => client.SearchPageAsync(h, 0, new string('x', 300))));
        Check.Equal(PdfErrorCode.InvalidRequest, await Code(() => client.SearchPageAsync(h, 0, "x", (PdfSearchOptions)77)));
        Check.Equal(PdfErrorCode.UnknownDocument, await Code(() => client.SearchPageAsync(h, 0, "x")));
        Check.Equal(0, client.ProcessesStarted);
    }

    [Test] public void Q07_the_text_and_coordinate_functions_are_required_exports_and_no_form_or_script_api_is_added()
    {
        foreach (var name in new[] { "FPDFText_LoadPage", "FPDFText_FindStart", "FPDFText_FindNext", "FPDFText_GetRect", "FPDFText_CountRects", "FPDF_PageToDevice" })
            Check.True(PocketPDF.Pdf.Pdfium.PdfiumNative.RequiredExports.Contains(name));
        Check.True(PocketPDF.Pdf.Pdfium.PdfiumNative.RequiredExports.All(n => !n.Contains("V8") && !n.Contains("FORM_") && !n.Contains("FormFill") && !n.Contains("Action")));
    }
}
