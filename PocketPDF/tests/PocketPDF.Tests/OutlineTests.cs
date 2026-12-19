using PocketPDF.Application;
using PocketPDF.Core.Pdf;
using PocketPDF.Worker;

namespace PocketPDF.Tests;

/// <summary>The outline (bookmark) model, its validation, and its worker protocol, without PDFium. The real engine is covered by the native tests.</summary>
public sealed class OutlineTests
{
    private static PdfOutline Tree(params (int Depth, int Page, string Title)[] e) =>
        OutlineLimits.BuildTree(e.Select(x => x.Depth).ToArray(), e.Select(x => x.Page).ToArray(), e.Select(x => x.Title).ToArray(), false);

    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    private sealed class NullLog : PocketPDF.Core.Abstractions.IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    // ---- model ----

    [Test] public void O01_an_empty_outline_is_empty()
    {
        var o = Tree();
        Check.True(o.IsEmpty); Check.Equal(0, o.Roots.Count); Check.Equal(0, o.Count);
        Check.True(PdfOutline.Empty.IsEmpty);
    }

    [Test] public void O02_one_bookmark_and_several_top_level_bookmarks()
    {
        var one = Tree((0, 3, "Only"));
        Check.Equal(1, one.Roots.Count); Check.Equal(3, one.Roots[0].PageIndex); Check.True(one.Roots[0].CanNavigate); Check.Equal(0, one.Roots[0].Id);
        var many = Tree((0, 0, "A"), (0, 5, "B"), (0, 9, "C"));
        Check.Equal("A,B,C", string.Join(",", many.Roots.Select(r => r.Title)));
        Check.Equal("0,1,2", string.Join(",", many.Roots.Select(r => r.Id)));
    }

    [Test] public void O03_nesting_keeps_parents_children_and_document_order()
    {
        var o = Tree((0, 0, "1"), (1, 1, "1.1"), (2, 2, "1.1.1"), (2, 3, "1.1.2"), (1, 4, "1.2"), (0, 5, "2"), (1, 6, "2.1"));
        Check.Equal(2, o.Roots.Count); Check.Equal(7, o.Count);
        Check.Equal("1.1,1.2", string.Join(",", o.Roots[0].Children.Select(c => c.Title)));
        Check.Equal("1.1.1,1.1.2", string.Join(",", o.Roots[0].Children[0].Children.Select(c => c.Title)));
        Check.Equal("2.1", o.Roots[1].Children.Single().Title);
        Check.Equal("1,1.1,1.1.1,1.1.2,1.2,2,2.1", string.Join(",", OutlineLimits.Walk(o).Select(e => e.Title)));
        Check.Equal("0,1,2,3,4,5,6", string.Join(",", OutlineLimits.Walk(o).Select(e => e.Id)));
    }

    [Test] public void O04_unicode_titles_survive_exactly()
    {
        var titles = new[] { "Chapter 1", "Übersicht — Größe", "第一章 はじめに", "مقدمة", "Привет, мир", "😀 emoji 𝒳" };
        var o = Tree(titles.Select(t => (0, 0, t)).ToArray());
        Check.Equal(string.Join("|", titles), string.Join("|", o.Roots.Select(r => r.Title)));
        foreach (var t in titles) Check.Equal(t, OutlineLimits.CleanTitle(t));
    }

    [Test] public void O05_titles_are_cleaned_and_shortened_without_splitting_characters()
    {
        Check.Equal("", OutlineLimits.CleanTitle(null)); Check.Equal("", OutlineLimits.CleanTitle("")); Check.Equal("", OutlineLimits.CleanTitle(" \t\r\n "));
        Check.Equal("a b c", OutlineLimits.CleanTitle("  a\r\n\tb\u0000 c  ").Replace("  ", " "));
        var longTitle = new string('x', 500);
        var cut = OutlineLimits.CleanTitle(longTitle);
        Check.Equal(OutlineLimits.MaxTitleChars, cut.Length); Check.True(cut.EndsWith('…'));
        // a surrogate pair straddling the cut is dropped whole, never half
        var emoji = new string('a', OutlineLimits.MaxTitleChars - 2) + "😀😀😀";
        var cut2 = OutlineLimits.CleanTitle(emoji);
        Check.True(cut2.Length <= OutlineLimits.MaxTitleChars);
        for (var i = 0; i < cut2.Length; i++) { if (char.IsHighSurrogate(cut2[i])) Check.True(i + 1 < cut2.Length && char.IsLowSurrogate(cut2[i + 1])); }
    }

    [Test] public void O06_entries_without_a_destination_are_kept_but_cannot_navigate()
    {
        var o = Tree((0, -1, "Heading only"), (1, 4, "With page"), (1, -1, ""));
        Check.True(!o.Roots[0].CanNavigate); Check.Equal(PdfOutlineEntry.NoPage, o.Roots[0].PageIndex);
        Check.True(o.Roots[0].Children[0].CanNavigate); Check.Equal("", o.Roots[0].Children[1].Title);
    }

    [Test] public void O07_inconsistent_data_is_refused()
    {
        void Refused(int[] d, int[] p, string[] t) { try { OutlineLimits.BuildTree(d, p, t, false); } catch (ArgumentException) { return; } throw new Exception("Expected ArgumentException."); }
        Refused([0, 1], [0], ["a", "b"]);                       // lengths differ
        Refused([1], [0], ["a"]);                               // first entry must be top level
        Refused([0, 2], [0, 0], ["a", "b"]);                    // jumps two levels
        Refused([0, -1], [0, 0], ["a", "b"]);                   // negative depth
        Refused([OutlineLimits.MaxDepth], [0], ["a"]);          // too deep
        Refused([0], [-2], ["a"]);                              // page below "none"
        Refused(new int[OutlineLimits.MaxEntries + 1], new int[OutlineLimits.MaxEntries + 1], new string[OutlineLimits.MaxEntries + 1]);
    }

    [Test] public void O08_the_largest_supported_outline_builds_without_recursion_problems()
    {
        // maximum depth: one chain of MaxDepth levels
        var chain = Tree(Enumerable.Range(0, OutlineLimits.MaxDepth).Select(i => (i, i, "L" + i)).ToArray());
        Check.Equal(OutlineLimits.MaxDepth, chain.Count);
        var depth = 0; for (var e = chain.Roots[0]; ; e = e.Children[0]) { depth++; if (e.Children.Count == 0) break; }
        Check.Equal(OutlineLimits.MaxDepth, depth);
        // maximum count: a wide outline
        var wide = OutlineLimits.BuildTree(new int[OutlineLimits.MaxEntries], new int[OutlineLimits.MaxEntries], Enumerable.Repeat("t", OutlineLimits.MaxEntries).ToArray(), true);
        Check.Equal(OutlineLimits.MaxEntries, wide.Count); Check.Equal(OutlineLimits.MaxEntries, wide.Roots.Count); Check.True(wide.Truncated);
    }

    // ---- chunk validation (what the host checks on every worker answer) ----

    private static PdfOutlineChunk Chunk(int[] d, int[] p, string[] t, int next = -1, int total = -1) => new(d, p, t, next, total < 0 ? d.Length : total, false);

    [Test] public void O09_valid_chunks_pass_and_malformed_chunks_are_refused()
    {
        Check.True(OutlineLimits.IsValidChunk(Chunk([0, 1, 1, 0], [0, 1, -1, 3], ["a", "b", "", "d"]), 0, -1));
        Check.True(OutlineLimits.IsValidChunk(Chunk([], [], []), 0, -1));
        Check.True(OutlineLimits.IsValidChunk(Chunk([2, 0], [1, 2], ["x", "y"]), 5, 1));               // a continuation may go down at once
        Check.True(!OutlineLimits.IsValidChunk(Chunk([1], [0], ["a"]), 0, -1));                           // first entry not top level
        Check.True(!OutlineLimits.IsValidChunk(Chunk([2], [0], ["a"]), 3, 0));                            // rises two levels from the previous chunk
        Check.True(!OutlineLimits.IsValidChunk(Chunk([0, 0], [0], ["a", "b"]), 0, -1));                   // ragged arrays
        Check.True(!OutlineLimits.IsValidChunk(Chunk([0], [-5], ["a"]), 0, -1));                          // impossible page
        Check.True(!OutlineLimits.IsValidChunk(Chunk([0], [0], [new string('x', OutlineLimits.MaxTitleChars + 1)]), 0, -1));
        Check.True(!OutlineLimits.IsValidChunk(Chunk([0], [0], [null!]), 0, -1));
        Check.True(!OutlineLimits.IsValidChunk(Chunk([OutlineLimits.MaxDepth], [0], ["a"]), 0, OutlineLimits.MaxDepth - 1), "depth limit");
        Check.True(!OutlineLimits.IsValidChunk(Chunk([0], [0], ["a"], next: 7, total: 20), 0, -1));       // continuation must be exactly the next unread entry
        Check.True(!OutlineLimits.IsValidChunk(Chunk([0], [0], ["a"], next: 1, total: 1), 0, -1));        // continuation beyond the total
        Check.True(!OutlineLimits.IsValidChunk(Chunk([], [], [], next: 0, total: 5), 0, -1));             // an empty chunk that claims more would loop forever
        Check.True(OutlineLimits.IsValidChunk(Chunk([0], [0], ["a"], next: 1, total: 5), 0, -1));
    }

    // ---- worker protocol ----

    [Test] public async Task O10_the_worker_answers_an_outline_request_with_parallel_arrays()
    {
        var engine = new RenderTests.FakeEngine { OutlineResult = new([0, 1, 0], [0, 4, -1], ["Intro", "Übersicht 第一章", ""], -1, 3, false) };
        var r = await RenderTests.Ask(engine, new WorkerRequest(1, WorkerOps.Outline, DocumentId: 1));
        Check.True(r.Ok);
        Check.Equal("0,1,0", string.Join(",", r.OutlineDepths!)); Check.Equal("0,4,-1", string.Join(",", r.OutlinePages!));
        Check.Equal("Intro|Übersicht 第一章|", string.Join("|", r.OutlineTitles!));   // Unicode survives the JSON round trip
        Check.Equal(-1, r.OutlineNext); Check.Equal(3, r.OutlineTotal); Check.Equal(1, engine.OutlineCalls);
    }

    [Test] public async Task O11_an_empty_outline_is_a_normal_answer()
    {
        var r = await RenderTests.Ask(new RenderTests.FakeEngine(), new WorkerRequest(1, WorkerOps.Outline, DocumentId: 1));
        Check.True(r.Ok); Check.Equal(0, r.OutlineDepths!.Length); Check.Equal(-1, r.OutlineNext);
    }

    [Test] public async Task O12_bad_requests_and_engine_errors_come_back_as_codes()
    {
        var engine = new RenderTests.FakeEngine();
        foreach (var bad in new[] { -1, OutlineLimits.MaxEntries, int.MaxValue })
            Check.Equal(PdfErrorCode.InvalidRequest, (await RenderTests.Ask(engine, new WorkerRequest(1, WorkerOps.Outline, DocumentId: 1, OutlineStart: bad))).Error);
        Check.Equal(0, engine.OutlineCalls);   // PDFium was never asked
        foreach (var code in new[] { PdfErrorCode.UnknownDocument, PdfErrorCode.EngineNotInitialized, PdfErrorCode.Internal })
        {
            var r = await RenderTests.Ask(new RenderTests.FakeEngine { Throw = code }, new WorkerRequest(1, WorkerOps.Outline, DocumentId: 1));
            Check.True(!r.Ok); Check.Equal(code, r.Error);
        }
    }

    [Test] public async Task O13_the_largest_possible_chunk_fits_in_one_frame()
    {
        // Worst case: every title as long as allowed and made of characters that JSON escapes to six bytes each, packed up to the chunk budget.
        var title = new string('\u4E2D', OutlineLimits.MaxTitleChars);
        var n = OutlineLimits.MaxChunkBytes / OutlineLimits.EstimateBytes(title);
        var engine = new RenderTests.FakeEngine { OutlineResult = new(new int[n], new int[n], Enumerable.Repeat(title, n).ToArray(), -1, n, false) };
        var r = await RenderTests.Ask(engine, new WorkerRequest(1, WorkerOps.Outline, DocumentId: 1));   // would throw "message too large" if it did not fit
        Check.Equal(n, r.OutlineTitles!.Length);
        Check.True(n >= 30);
        // a frame that is too large is refused by the wire layer, so an oversized answer can never be produced or accepted
        var huge = new WorkerResponse(1, true, OutlineTitles: [new string('x', Wire.MaxMessageBytes)]);
        try { await Wire.WriteAsync(new MemoryStream(), huge, default); throw new Exception("Expected InvalidDataException."); } catch (InvalidDataException) { }
    }

    [Test] public async Task O14_the_client_refuses_an_outline_for_a_stale_handle_without_starting_a_worker()
    {
        await using var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests("/nonexistent/PocketPDF.Worker"), new WorkerLimits(), new NullLog(), null);
        try { await client.GetOutlineAsync(new PdfDocumentHandle(1, 1)); throw new Exception("Expected PdfWorkerException."); }
        catch (PdfWorkerException e) { Check.Equal(PdfErrorCode.UnknownDocument, e.Code); }
        Check.Equal(0, client.ProcessesStarted);
    }

    [Test] public void O15_the_bookmark_bindings_read_destinations_only_and_never_actions()
    {
        foreach (var name in new[] { "FPDFBookmark_GetFirstChild", "FPDFBookmark_GetNextSibling", "FPDFBookmark_GetTitle", "FPDFBookmark_GetDest", "FPDFDest_GetDestPageIndex" })
            Check.True(PocketPDF.Pdf.Pdfium.PdfiumNative.RequiredExports.Contains(name));
        Check.True(!PocketPDF.Pdf.Pdfium.PdfiumNative.RequiredExports.Any(n => n.Contains("GetAction") || n.Contains("FPDFAction")));
        var source = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Pdf.Pdfium", "PdfiumNative.cs"));
        Check.True(!source.Contains("FPDFBookmark_GetAction", StringComparison.Ordinal) && !source.Contains("FPDFAction_", StringComparison.Ordinal));
    }

    // ---- WPF contract (static: the XAML is read as text because WPF cannot be compiled here; Windows build and manual checks cover the rest) ----

    [Test] public void O16_the_viewer_xaml_has_the_bookmark_panel_with_all_states_and_expand_never_navigates()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.App", "Views", "PdfViewerView.xaml"));
        foreach (var needed in new[] { "Viewer_OutlinePanel", "Viewer_OutlineTree", "Viewer_OutlineToggle", "Viewer_OutlineMessage", "Viewer_OutlineRetry", "HierarchicalDataTemplate",
                                       "ItemsSource=\"{Binding OutlineRoots}\"", "ItemsSource=\"{Binding Children}\"", "{Binding HasOutline,", "{Binding OutlineMessage,", "{Binding OutlineFailed,",
                                       "{Binding RetryOutlineCommand}", "{Binding ShowOutline", "{Binding IsExpanded, Mode=TwoWay}", "{Binding IsActive}", "Text=\"Bookmarks\"", "TextTrimming=\"CharacterEllipsis\"" })
            Check.True(xaml.Contains(needed, StringComparison.Ordinal), needed);
        // Navigation is bound to a click on the bookmark's own text area, never to the tree item or its expander, and not to selection or expansion changes.
        Check.Equal(1, System.Text.RegularExpressions.Regex.Matches(xaml, "Gesture=\"LeftClick\"").Count);
        Check.True(!xaml.Contains("Expanded=", StringComparison.Ordinal) && !xaml.Contains("SelectedItemChanged", StringComparison.Ordinal) && !xaml.Contains("Selected=", StringComparison.Ordinal));
        var code = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.App", "Views", "PdfViewerView.xaml.cs"));
        Check.True(code.Contains("OutlineTree_KeyDown") && code.Contains("Key.Enter or Key.Space"));
        // The tree is not a second navigation path: the only navigation entry point in the view model is GoToPage.
        var vm = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Presentation", "Viewer", "PdfViewerViewModel.Outline.cs"));
        Check.Equal(1, System.Text.RegularExpressions.Regex.Matches(vm, @"\bGoToPage\(").Count);
    }
}
