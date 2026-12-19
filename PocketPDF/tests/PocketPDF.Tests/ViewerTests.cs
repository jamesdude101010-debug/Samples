using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Viewer;

namespace PocketPDF.Tests;

/// <summary>The viewer logic (layout, zoom, rotation, cache, render queue, thumbnails, search, failures) against a fake document service. No PDFium and no UI.</summary>
public sealed class ViewerTests
{
    // ---------------------------------------------------------------- fakes and helpers

    private sealed class NullLog : IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    private sealed class FakePdf : IPdfDocumentService
    {
        private readonly object _l = new();
        private int _nextDoc = 1;
        public int Generation = 1;
        public List<(double W, double H)> Pages = Enumerable.Repeat((612.0, 792.0), 10).ToList();
        public List<(int Page, double Scale, int Turns, int Doc)> Renders = [];
        public List<(int Page, PdfSearchOptions Options)> Searches = [];
        public HashSet<int> OpenDocs = [];
        public int Opens, Closes;
        public string? RequiredPassword;
        public Dictionary<string, string> PasswordsByPath = [];   // a document-specific password, keyed by the path the viewer opens
        public PdfErrorCode? FailOpen;
        public Func<int, PdfErrorCode?>? FailRenderPage;
        public int BusyRenders;
        public int CrashOnRenderNumber = -1;
        public TaskCompletionSource? RenderGate;
        public TaskCompletionSource? RenderStarted;
        public Dictionary<int, List<PdfSearchHit>> Hits = [];
        public int RenderCount { get { lock (_l) return Renders.Count; } }
        public (int Page, double Scale, int Turns, int Doc)[] RenderSnapshot() { lock (_l) return Renders.ToArray(); }

        public Task<PdfDocumentInfo> OpenAsync(string path, string? password, CancellationToken ct = default)
        {
            lock (_l)
            {
                Opens++;
                if (FailOpen is { } c) throw new PdfWorkerException(c, "fail");
                var required = PasswordsByPath.TryGetValue(path, out var perPath) ? perPath : RequiredPassword;
                if (required is not null && password != required)
                    throw new PdfWorkerException(password is null ? PdfErrorCode.PasswordRequiredOrIncorrect : PdfErrorCode.PasswordIncorrect, "password");
                var doc = _nextDoc++; OpenDocs.Add(doc);
                return Task.FromResult(new PdfDocumentInfo(new PdfDocumentHandle(Generation, doc), Pages.Count));
            }
        }
        public Task<WorkerHealth> CheckHealthAsync(CancellationToken ct = default) => Task.FromResult(new WorkerHealth(WorkerState.Ready, Generation, OpenDocs.Count, 0, 0, 0));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task CloseAsync(PdfDocumentHandle handle, CancellationToken ct = default) { lock (_l) { if (OpenDocs.Remove(handle.DocumentId)) Closes++; } return Task.CompletedTask; }
        private void Check(PdfDocumentHandle h, int page)
        {
            lock (_l) { if (h.Generation != Generation || !OpenDocs.Contains(h.DocumentId)) throw new PdfWorkerException(PdfErrorCode.UnknownDocument, "gone"); }
            if (page < 0 || page >= Pages.Count) throw new PdfWorkerException(PdfErrorCode.InvalidPage, "page");
        }
        public Task<PdfPageSize> GetPageSizeAsync(PdfDocumentHandle h, int page, CancellationToken ct = default) { Check(h, page); return Task.FromResult(new PdfPageSize(Pages[page].W, Pages[page].H)); }
        public async Task<PdfBitmap> RenderPageAsync(PdfDocumentHandle h, int page, double scale, int turns = 0, CancellationToken ct = default)
        {
            Check(h, page);
            int number;
            lock (_l)
            {
                Renders.Add((page, scale, turns, h.DocumentId)); number = Renders.Count;
                if (BusyRenders > 0) { BusyRenders--; Renders.RemoveAt(Renders.Count - 1); throw new PdfWorkerException(PdfErrorCode.Busy, "busy"); }
            }
            RenderStarted?.TrySetResult();
            if (RenderGate is { } gate) await gate.Task;
            if (number == CrashOnRenderNumber) { lock (_l) Generation++; throw new PdfWorkerException(PdfErrorCode.WorkerCrashed, "crash"); }
            if (FailRenderPage?.Invoke(page) is { } pc) throw new PdfWorkerException(pc, "fail");
            if (!RenderLimits.TryPlan(Pages[page].W, Pages[page].H, scale, turns, RenderLimits.MaxBitmapBytes, out var plan, out var err)) throw new PdfWorkerException(err, "plan");
            return new PdfBitmap(plan.Width, plan.Height, plan.Stride, new byte[plan.Bytes]);
        }
        public PdfOutline Outline = PdfOutline.Empty;
        public int OutlineCalls;
        public TaskCompletionSource? OutlineGate;
        public Func<PdfDocumentHandle, PdfOutline>? OutlineFor;
        public PdfErrorCode? OutlineError;
        public async Task<PdfOutline> GetOutlineAsync(PdfDocumentHandle h, CancellationToken ct = default)
        {
            lock (_l) OutlineCalls++;
            if (OutlineGate is { } g) await g.Task;
            if (OutlineError is { } e) throw new PdfWorkerException(e, "outline");
            return OutlineFor?.Invoke(h) ?? Outline;
        }
        public Task<PdfPageSearchResult> SearchPageAsync(PdfDocumentHandle h, int page, string query, PdfSearchOptions options = PdfSearchOptions.None, CancellationToken ct = default)
        {
            Check(h, page);
            lock (_l) Searches.Add((page, options));
            return Task.FromResult(new PdfPageSearchResult(page, Hits.TryGetValue(page, out var l) ? l : [], false));
        }
    }

    private static async Task WaitFor(Func<bool> condition, string what, int ms = 8000)
    {
        var end = Environment.TickCount64 + ms;
        while (!condition()) { if (Environment.TickCount64 > end) throw new Exception("Timed out waiting for: " + what); await Task.Delay(5); }
    }

    private sealed class RecordingLog : IAppLog
    {
        public readonly List<string> Lines = [];
        public void Info(string message) { lock (Lines) Lines.Add(message); }
        public void Warn(string message) { lock (Lines) Lines.Add(message); }
        public void Error(string message, Exception? exception = null) { lock (Lines) Lines.Add(message + " " + exception); }
        public string All() { lock (Lines) return string.Join("\n", Lines); }
    }

    private static async Task<(PdfViewerViewModel Vm, FakePdf Pdf)> OpenViewer(FakePdf? pdf = null, int pages = 10, double vw = 800, double vh = 600, bool debounce = false)
    {
        pdf ??= new FakePdf();
        if (pdf.Pages.Count != pages && pdf.Pages.Count == 10) pdf.Pages = Enumerable.Repeat((612.0, 792.0), pages).ToList();
        var vm = new PdfViewerViewModel(pdf, "/trusted/test.pdf", new NullLog()) { RenderDebounce = debounce ? TimeSpan.FromMilliseconds(150) : TimeSpan.Zero };
        await vm.OpenAsync();
        if (vm.IsReady) vm.SetViewport(vw, vh, 0);
        return (vm, pdf);
    }

    private static PdfSearchHit Hit(double l, double t, double r, double b) => new([new PdfRect(l, t, r, b)]);

    // ---------------------------------------------------------------- arithmetic

    [Test] public void V01_zoom_steps_fit_and_clamp()
    {
        Check.Equal(1.25, ViewerMath.NextZoomIn(1.0)); Check.Equal(0.75, ViewerMath.NextZoomOut(1.0));
        Check.Equal(1.0, ViewerMath.NextZoomIn(0.8)); Check.Equal(0.75, ViewerMath.NextZoomOut(0.8));
        Check.Equal(ViewerMath.MaxZoom, ViewerMath.NextZoomIn(ViewerMath.MaxZoom)); Check.Equal(ViewerMath.MinZoom, ViewerMath.NextZoomOut(ViewerMath.MinZoom));
        Check.Equal(ViewerMath.MaxZoom, ViewerMath.ClampZoom(100)); Check.Equal(ViewerMath.MinZoom, ViewerMath.ClampZoom(0.001)); Check.Equal(1.0, ViewerMath.ClampZoom(double.NaN));
        var fw = ViewerMath.FitWidthZoom(612, 792, 0, 800);
        Check.True(Math.Abs(fw * ViewerMath.UnitsPerPointAt100 * 612 - (800 - 32 - 20)) < 0.01);
        var fp = ViewerMath.FitPageZoom(612, 792, 0, 2000, 600);                                  // wide window: height decides
        Check.True(Math.Abs(fp * ViewerMath.UnitsPerPointAt100 * 792 - (600 - 32)) < 0.01);
        Check.True(ViewerMath.FitWidthZoom(612, 792, 1, 800) < fw);                                // rotated page is wider, so zoom is smaller
        Check.Equal(1.0, ViewerMath.FitWidthZoom(0, 0, 0, 800)); Check.Equal(1.0, ViewerMath.FitPageZoom(612, 792, 0, 0, 0));
    }

    [Test] public void V02_render_scale_never_asks_for_more_than_the_display_pixel_budget()
    {
        Check.Equal(1.33, ViewerMath.RenderScale(612, 792, 0, 1.33));
        var big = ViewerMath.RenderScale(14400, 14400, 0, 2.0);
        Check.True(14400.0 * big * 14400.0 * big <= ViewerMath.MaxDisplayPixels);
        Check.True(ViewerMath.RenderScale(612, 792, 0, 1000) * 612 * ViewerMath.RenderScale(612, 792, 0, 1000) * 792 <= ViewerMath.MaxDisplayPixels);
        Check.Equal(1.0, ViewerMath.RenderScale(612, 792, 0, double.NaN));
        Check.True(ViewerMath.RenderScale(612, 792, 0, 0) >= RenderLimits.MinScale);
        Check.True(RenderLimits.TryPlan(14400, 14400, big, 0, RenderLimits.MaxBitmapBytes, out _, out _));   // the engine accepts what the viewer asks for
        var thumb = ViewerMath.ThumbnailScale(612, 792, 0, 120);
        Check.True(Math.Abs(thumb * 612 - 120) < 3);   // the scale is rounded to hundredths
    }

    [Test] public void V03_rectangles_rotate_with_the_page_and_four_turns_are_the_identity()
    {
        var r = new PdfRect(10, 20, 40, 30);   // in a 100 wide, 200 tall page
        var t1 = ViewerMath.RotateRect(r, 100, 200, 1);
        Check.Equal((170.0, 10.0, 180.0, 40.0), (t1.Left, t1.Top, t1.Right, t1.Bottom));
        var t2 = ViewerMath.RotateRect(r, 100, 200, 2);
        Check.Equal((60.0, 170.0, 90.0, 180.0), (t2.Left, t2.Top, t2.Right, t2.Bottom));
        var t3 = ViewerMath.RotateRect(r, 100, 200, 3);
        Check.Equal((20.0, 60.0, 30.0, 90.0), (t3.Left, t3.Top, t3.Right, t3.Bottom));
        var back = r;
        var (w, h) = (100.0, 200.0);
        for (var i = 0; i < 4; i++) { back = ViewerMath.RotateRect(back, w, h, 1); (w, h) = (h, w); }
        Check.Equal(r, back);
        Check.Equal(ViewerMath.RotateRect(r, 100, 200, 5), t1);   // turns wrap
        Check.Equal(ViewerMath.RotateRect(r, 100, 200, -1), t3);
    }

    [Test] public void V04_page_layout_stacks_centres_and_finds_pages()
    {
        var sizes = new (double W, double H)[] { (100, 200), (200, 100), (100, 200) };
        var l = new PageLayout(sizes, 0, 1.0, 500);
        Check.Equal(3, l.Count);
        Check.Equal(ViewerMath.Margin, l.Top(0));
        Check.Equal(ViewerMath.Margin + 200 + ViewerMath.PageGap, l.Top(1));
        Check.Equal(500.0, l.ExtentWidth);
        Check.Equal((500 - 200) / 2.0, l.Left(1));
        Check.Equal(ViewerMath.Margin + 200 + 100 + 200 + 2 * ViewerMath.PageGap + ViewerMath.Margin, l.ExtentHeight);
        Check.Equal(0, l.PageAt(-50)); Check.Equal(0, l.PageAt(l.Top(1) - 1)); Check.Equal(1, l.PageAt(l.Top(1))); Check.Equal(2, l.PageAt(1e9));
        Check.Equal((0, 1), l.Visible(0, 230));
        Check.Equal(0, l.MostVisible(0, 100));
        Check.Equal(1, l.MostVisible(l.Top(1) - 10, 150));
        var rotated = new PageLayout(sizes, 1, 1.0, 100);
        Check.Equal(200.0, rotated.Width(0)); Check.Equal(100.0, rotated.Height(0)); Check.Equal(200 + 2 * ViewerMath.Margin, rotated.ExtentWidth);
        var empty = new PageLayout([], 0, 1.0, 100);
        Check.Equal((0, -1), empty.Visible(0, 100)); Check.Equal(0.0, empty.ExtentHeight);
    }

    [Test] public void V05_bitmap_cache_evicts_least_recently_used_within_its_budget()
    {
        PdfBitmap B(int side) => new(side, side, side * 4, new byte[side * side * 4]);
        var cache = new BitmapCache(2000);   // room for two 10x10 (400 B) ... use 20x20 = 1600 B
        cache.Add(RenderKey.For(0, 0, 1), B(20));
        cache.Add(RenderKey.For(1, 0, 1), B(10));        // 1600 + 400 = 2000, fits
        Check.Equal(2, cache.Count);
        cache.TryGet(RenderKey.For(0, 0, 1));            // page 0 is now the most recent
        cache.Add(RenderKey.For(2, 0, 1), B(10));        // 2400 > 2000: evicts the least recent (page 1)
        Check.True(cache.Contains(RenderKey.For(0, 0, 1))); Check.True(!cache.Contains(RenderKey.For(1, 0, 1))); Check.True(cache.Contains(RenderKey.For(2, 0, 1)));
        Check.True(cache.Bytes <= 2000);
        var one = new BitmapCache(10);
        one.Add(RenderKey.For(0, 0, 1), B(20));
        Check.Equal(1, one.Count);                       // a single oversized bitmap is kept: it is the page on screen
        one.Add(RenderKey.For(1, 0, 1), B(20));
        Check.Equal(1, one.Count); Check.True(one.Contains(RenderKey.For(1, 0, 1)));
        var any = new BitmapCache(100_000);
        any.Add(RenderKey.For(3, 0, 0.5), B(5)); any.Add(RenderKey.For(3, 0, 2.0), B(9)); any.Add(RenderKey.For(3, 1, 3.0), B(7));
        Check.Equal(9, any.TryGetAnyScale(3, 0)!.Width);   // the sharpest at that rotation
        Check.True(any.TryGetAnyScale(4, 0) is null);
        any.Clear(); Check.Equal(0, any.Count); Check.Equal(0L, any.Bytes);
    }

    // ---------------------------------------------------------------- opening and rendering

    [Test] public async Task V06_opening_shows_the_document_and_renders_the_visible_pages_only()
    {
        var (vm, pdf) = await OpenViewer(pages: 100);
        Check.True(vm.IsReady); Check.Equal(100, vm.PageCount); Check.Equal(100, vm.Thumbnails.Count); Check.True(vm.Message is null);
        Check.Equal("Page 1 of 100", vm.PageStatusText);
        await WaitFor(() => vm.Slots.Count > 0 && vm.Slots.Take(2).All(s => s.Bitmap is not null), "first pages rendered");
        await Task.Delay(150);
        var pagesAsked = pdf.RenderSnapshot().Select(r => r.Page).Distinct().ToArray();
        Check.True(pagesAsked.Contains(0));
        Check.True(pagesAsked.Max() < 8);                                     // a 600 px view shows about one page; a margin of one view more is prefetched
        Check.True(vm.Slots.Count < 8);                                       // slots exist only for pages near the view
        Check.True(vm.ExtentHeight > 100 * 700);                              // but the scrolled area is the whole document
        await vm.DisposeAsync();
    }

    [Test] public async Task V07_scrolling_moves_the_window_of_slots_and_updates_the_current_page()
    {
        var (vm, pdf) = await OpenViewer(pages: 100);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "first render");
        var target = vm.ExtentHeight * 0.5;
        vm.SetViewport(800, 600, target);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null && s.PageIndex > 40), "pages near the middle rendered");
        Check.True(vm.CurrentPage > 40 && vm.CurrentPage < 60);
        Check.True(vm.Slots.All(s => s.PageIndex > 30 && s.PageIndex < 70));  // pages 0.. are gone from the slot list
        Check.True(!pdf.RenderSnapshot().Any(r => r.Page is > 15 and < 38));  // nothing between was ever rendered
        Check.Equal($"Page {vm.CurrentPage} of 100", vm.PageStatusText);
        Check.Equal(vm.CurrentPage.ToString(), vm.PageInput);
        await vm.DisposeAsync();
    }

    [Test] public async Task V08_going_back_to_rendered_pages_does_not_render_them_again()
    {
        var (vm, pdf) = await OpenViewer(pages: 10);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "first render");
        await Task.Delay(200);
        var before = pdf.RenderCount;
        vm.SetViewport(800, 600, 3000); await Task.Delay(200);
        vm.SetViewport(800, 600, 0); await Task.Delay(300);
        var again = pdf.RenderSnapshot().Skip(before).Count(r => r.Page == 0);
        Check.Equal(0, again);                                                // page 1 came from the cache
        Check.True(vm.Slots.First(s => s.PageIndex == 0).Bitmap is not null);
        await vm.DisposeAsync();
    }

    // ---------------------------------------------------------------- navigation

    [Test] public async Task V09_page_navigation_commands_and_direct_entry()
    {
        var (vm, _) = await OpenViewer(pages: 25);
        var scrolls = new List<double>(); vm.ScrollRequested += scrolls.Add;
        vm.NextPageCommand.Execute(null); Check.Equal(2, vm.CurrentPage);
        vm.NextPageCommand.Execute(null); Check.Equal(3, vm.CurrentPage);
        vm.PreviousPageCommand.Execute(null); Check.Equal(2, vm.CurrentPage);
        vm.LastPageCommand.Execute(null); Check.Equal(25, vm.CurrentPage); Check.True(!vm.NextPageCommand.CanExecute(null));
        vm.FirstPageCommand.Execute(null); Check.Equal(1, vm.CurrentPage); Check.True(!vm.PreviousPageCommand.CanExecute(null));
        vm.PageInput = "17"; vm.GoToInputCommand.Execute(null); Check.Equal(17, vm.CurrentPage);
        Check.True(scrolls.Count >= 6 && scrolls.Last() > 0);
        foreach (var bad in new[] { "0", "26", "-3", "abc", "", "2.5" })
        {
            vm.PageInput = bad; vm.GoToInputCommand.Execute(null);
            Check.Equal(17, vm.CurrentPage); Check.Equal("17", vm.PageInput);                              // unchanged and restored
            Check.True(vm.Message!.Contains("1 to 25"));
        }
        vm.GoToPage(9999); Check.Equal(25, vm.CurrentPage); vm.GoToPage(-5); Check.Equal(1, vm.CurrentPage);
        await WaitFor(() => vm.Slots.Any(s => s.PageIndex == 0 && s.Bitmap is not null), "page 1 rendered");
        await vm.DisposeAsync();
    }

    [Test] public async Task V10_rapid_navigation_ends_on_the_target_page_without_rendering_every_page_passed()
    {
        var (vm, pdf) = await OpenViewer(pages: 200);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "first render");
        for (var p = 1; p <= 200; p += 4) vm.GoToPage(p);
        vm.GoToPage(120);
        await WaitFor(() => vm.Slots.Any(s => s.PageIndex == 119 && s.Bitmap is not null), "target rendered");
        Check.Equal(120, vm.CurrentPage);
        var distinct = pdf.RenderSnapshot().Select(r => r.Page).Distinct().Count();
        Check.True(distinct < 60);                                          // 50 page jumps did not queue 200 renders
        await vm.DisposeAsync();
    }

    // ---------------------------------------------------------------- zoom

    [Test] public async Task V11_zoom_in_out_actual_size_and_fit_modes()
    {
        var (vm, _) = await OpenViewer();
        Check.True(vm.IsFitWidth);
        var fit = ViewerMath.FitWidthZoom(612, 792, 0, 800);
        Check.True(Math.Abs(vm.Zoom - fit) < 1e-9);
        vm.ActualSizeCommand.Execute(null); Check.Equal(1.0, vm.Zoom); Check.Equal(ZoomMode.Custom, vm.ZoomMode); Check.Equal("100%", vm.ZoomText);
        vm.ZoomInCommand.Execute(null); Check.Equal(1.25, vm.Zoom);
        vm.ZoomOutCommand.Execute(null); vm.ZoomOutCommand.Execute(null); Check.Equal(0.75, vm.Zoom);
        for (var i = 0; i < 30; i++) vm.ZoomInCommand.Execute(null);
        Check.Equal(ViewerMath.MaxZoom, vm.Zoom);
        for (var i = 0; i < 30; i++) vm.ZoomOutCommand.Execute(null);
        Check.Equal(ViewerMath.MinZoom, vm.Zoom);
        vm.FitPageCommand.Execute(null); Check.True(vm.IsFitPage);
        var fp = ViewerMath.FitPageZoom(612, 792, 0, 800, 600); Check.True(Math.Abs(vm.Zoom - fp) < 1e-9);
        vm.SetViewport(1200, 900, 0);                                      // fit modes follow the window
        Check.True(Math.Abs(vm.Zoom - ViewerMath.FitPageZoom(612, 792, 0, 1200, 900)) < 1e-9);
        vm.FitWidthCommand.Execute(null); Check.True(vm.IsFitWidth);
        vm.SetViewport(500, 900, 0);
        Check.True(Math.Abs(vm.Zoom - ViewerMath.FitWidthZoom(612, 792, 0, 500)) < 1e-9);
        vm.ZoomInCommand.Execute(null); Check.Equal(ZoomMode.Custom, vm.ZoomMode);   // manual zoom leaves the fit mode
        vm.SetViewport(900, 900, 0); Check.True(vm.ZoomMode == ZoomMode.Custom);      // and a resize no longer changes it
        await vm.DisposeAsync();
    }

    [Test] public async Task V12_zoom_resizes_slots_rerenders_at_the_new_scale_and_keeps_the_place()
    {
        var (vm, pdf) = await OpenViewer(pages: 20);
        vm.ActualSizeCommand.Execute(null);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "render at 100%");
        vm.GoToPage(8);
        var w1 = vm.Slots.First(s => s.PageIndex == 7).Width;
        vm.ZoomInCommand.Execute(null);
        var w2 = vm.Slots.First(s => s.PageIndex == 7).Width;
        Check.True(Math.Abs(w2 / w1 - 1.25) < 0.001);
        Check.Equal(8, vm.CurrentPage);                                   // still on the same page
        await WaitFor(() => pdf.RenderSnapshot().Any(r => r.Page == 7 && Math.Abs(r.Scale - 1.25 * ViewerMath.UnitsPerPointAt100) < 0.02), "page 8 rendered at the new scale");
        await vm.DisposeAsync();
    }

    [Test] public async Task V13_a_burst_of_zoom_steps_renders_only_the_final_scale()
    {
        var (vm, pdf) = await OpenViewer(pages: 6, debounce: true);
        vm.ActualSizeCommand.Execute(null);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "initial render");
        await Task.Delay(400);
        var before = pdf.RenderCount;
        for (var i = 0; i < 6; i++) vm.ZoomInCommand.Execute(null);       // 125, 150, 200, 300, 400, 600 percent within a few milliseconds
        var finalScale = 6.0 * ViewerMath.UnitsPerPointAt100;
        await WaitFor(() => pdf.RenderSnapshot().Skip(before).Any(r => Math.Abs(r.Scale - ViewerMath.RenderScale(612, 792, 0, finalScale)) < 0.02), "final scale rendered");
        await Task.Delay(300);
        var scales = pdf.RenderSnapshot().Skip(before).Select(r => r.Scale).Distinct().ToArray();
        Check.Equal(1, scales.Length);                                    // no render at any intermediate zoom
        Check.True(vm.Slots.All(s => s.Bitmap is not null || s.IsLoading));
        await vm.DisposeAsync();
    }

    [Test] public async Task V14_the_old_picture_stays_on_screen_until_the_new_one_arrives()
    {
        var (vm, pdf) = await OpenViewer(pages: 3);
        vm.ActualSizeCommand.Execute(null);
        await WaitFor(() => vm.Slots.All(s => s.Bitmap is not null), "initial render");
        var old = vm.Slots.First(s => s.PageIndex == 0).Bitmap;
        pdf.RenderGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.ZoomInCommand.Execute(null);
        await Task.Delay(100);
        var slot = vm.Slots.First(s => s.PageIndex == 0);
        Check.True(slot.Bitmap is not null && ReferenceEquals(slot.Bitmap, old));   // no blank flash while rendering
        pdf.RenderGate.SetResult();
        await WaitFor(() => !ReferenceEquals(vm.Slots.First(s => s.PageIndex == 0).Bitmap, old), "sharper picture arrives");
        await vm.DisposeAsync();
    }

    // ---------------------------------------------------------------- rotation, single page, thumbnails

    [Test] public async Task V15_rotation_turns_pages_swaps_their_shape_and_renders_rotated()
    {
        var (vm, pdf) = await OpenViewer(pages: 4);
        vm.ActualSizeCommand.Execute(null);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "render");
        var s0 = vm.Slots.First(s => s.PageIndex == 0);
        var (w, h) = (s0.Width, s0.Height);
        vm.RotateRightCommand.Execute(null);
        Check.Equal(1, vm.RotationTurns);
        s0 = vm.Slots.First(s => s.PageIndex == 0);
        Check.True(Math.Abs(s0.Width - h) < 0.01 && Math.Abs(s0.Height - w) < 0.01);
        await WaitFor(() => pdf.RenderSnapshot().Any(r => r.Page == 0 && r.Turns == 1), "rendered with one quarter turn");
        vm.RotateRightCommand.Execute(null); vm.RotateRightCommand.Execute(null); vm.RotateRightCommand.Execute(null);
        Check.Equal(0, vm.RotationTurns);
        vm.RotateLeftCommand.Execute(null); Check.Equal(3, vm.RotationTurns);
        await WaitFor(() => pdf.RenderSnapshot().Any(r => r.Turns == 3), "rendered with three quarter turns");
        await vm.DisposeAsync();
    }

    [Test] public async Task V16_single_page_mode_shows_one_page_and_navigation_replaces_it()
    {
        var (vm, _) = await OpenViewer(pages: 10);
        vm.GoToPage(4);
        vm.ToggleViewModeCommand.Execute(null);
        Check.True(!vm.IsContinuous); Check.Equal(1, vm.Slots.Count); Check.Equal(3, vm.Slots[0].PageIndex); Check.Equal(4, vm.CurrentPage);
        Check.True(vm.ExtentHeight < 2000);                                          // one page, not ten
        vm.NextPageCommand.Execute(null);
        Check.Equal(1, vm.Slots.Count); Check.Equal(4, vm.Slots[0].PageIndex); Check.Equal(5, vm.CurrentPage);
        await WaitFor(() => vm.Slots[0].Bitmap is not null, "single page rendered");
        vm.ToggleViewModeCommand.Execute(null);
        Check.True(vm.IsContinuous); Check.Equal(5, vm.CurrentPage); Check.True(vm.Slots.Count > 1);
        await vm.DisposeAsync();
    }

    [Test] public async Task V17_thumbnails_render_only_where_the_strip_is_looking_and_select_pages()
    {
        var (vm, pdf) = await OpenViewer(pages: 300);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "pages first");
        vm.SetThumbnailViewport(0, 500);
        await WaitFor(() => vm.Thumbnails.Take(3).All(t => t.Bitmap is not null), "first thumbnails");
        var thumbs = vm.Thumbnails.Where(t => t.Bitmap is not null).ToArray();
        Check.True(thumbs.All(t => t.Bitmap!.Width <= ViewerMath.ThumbnailScale(612, 792, 0, 120) * 612 + 2));
        vm.SetThumbnailViewport(100 * PdfViewerViewModel.ThumbnailItemHeight, 500);
        await WaitFor(() => vm.Thumbnails[100].Bitmap is not null, "thumbnails further down");
        await Task.Delay(200);
        Check.True(vm.Thumbnails.Count(t => t.Bitmap is not null) < 40);            // not all 300
        Check.True(vm.Thumbnails[200].Bitmap is null);
        vm.Thumbnails[150].SelectCommand.Execute(null);
        Check.Equal(151, vm.CurrentPage); Check.True(vm.Thumbnails[150].IsSelected); Check.True(!vm.Thumbnails[0].IsSelected);
        Check.Equal("Page 151", vm.Thumbnails[150].Label);
        await vm.DisposeAsync();
    }

    // ---------------------------------------------------------------- search

    [Test] public async Task V18_search_collects_matches_navigates_and_highlights()
    {
        var pdf = new FakePdf();
        pdf.Hits[1] = [Hit(100, 100, 200, 112)];
        pdf.Hits[4] = [Hit(50, 300, 90, 312), Hit(50, 400, 90, 412)];
        var (vm, _) = await OpenViewer(pdf, pages: 8);
        vm.ActualSizeCommand.Execute(null);
        vm.SearchText = "fox"; vm.MatchCase = true;
        await ((PocketPDF.Presentation.Mvvm.AsyncRelayCommand)vm.SearchCommand).ExecuteAsync();
        Check.Equal(3, vm.MatchCount); Check.Equal("3 matches", vm.SearchStatus); Check.True(!vm.IsSearching);
        Check.Equal(1, vm.CurrentMatchNumber); Check.Equal(2, vm.CurrentPage);                       // went to the first match
        Check.True(pdf.Searches.All(s => s.Options == PdfSearchOptions.MatchCase)); Check.Equal(8, pdf.Searches.Count);
        var slot = vm.Slots.First(s => s.PageIndex == 1);
        var ppp = vm.Zoom * ViewerMath.UnitsPerPointAt100;
        Check.Equal(1, slot.Highlights.Count);
        Check.True(Math.Abs(slot.Highlights[0].X - 100 * ppp) < 0.01 && Math.Abs(slot.Highlights[0].Width - 100 * ppp) < 0.01 && slot.Highlights[0].IsCurrent);
        vm.NextMatchCommand.Execute(null); Check.Equal(2, vm.CurrentMatchNumber); Check.Equal(5, vm.CurrentPage);
        vm.NextMatchCommand.Execute(null); vm.NextMatchCommand.Execute(null); Check.Equal(1, vm.CurrentMatchNumber);   // wraps
        vm.PreviousMatchCommand.Execute(null); Check.Equal(3, vm.CurrentMatchNumber);                                 // wraps back
        vm.RotateRightCommand.Execute(null);
        slot = vm.Slots.First(s => s.PageIndex == 4);
        var h0 = slot.Highlights.First(); Check.True(Math.Abs(h0.X - (792 - 312) * vm.Zoom * ViewerMath.UnitsPerPointAt100) < 0.01);   // highlight turned with the page
        vm.ClearSearchCommand.Execute(null);
        Check.Equal(0, vm.MatchCount); Check.Equal("", vm.SearchText); Check.True(vm.Slots.All(s => s.Highlights.Count == 0));
        Check.True(!vm.NextMatchCommand.CanExecute(null));
        await vm.DisposeAsync();
    }

    [Test] public async Task V19_search_reports_no_matches_bad_text_and_a_newer_search_replaces_an_older_one()
    {
        var pdf = new FakePdf();
        var (vm, _) = await OpenViewer(pdf, pages: 6);
        var cmd = (PocketPDF.Presentation.Mvvm.AsyncRelayCommand)vm.SearchCommand;
        vm.SearchText = "   "; await cmd.ExecuteAsync(); Check.Equal("Type the text to search for.", vm.SearchStatus); Check.Equal(0, pdf.Searches.Count);
        vm.SearchText = new string('x', 300); await cmd.ExecuteAsync(); Check.True(vm.SearchStatus.Contains("256")); Check.Equal(0, pdf.Searches.Count);
        vm.SearchText = "nothing"; await cmd.ExecuteAsync(); Check.Equal("No matches", vm.SearchStatus); Check.Equal(0, vm.MatchCount);
        Check.True(!vm.NextMatchCommand.CanExecute(null));
        pdf.Hits[2] = [Hit(1, 1, 2, 2)];
        vm.SearchText = "again"; await cmd.ExecuteAsync(); Check.Equal(1, vm.MatchCount); Check.Equal("1 match", vm.SearchStatus);
        await vm.DisposeAsync();
    }

    // ---------------------------------------------------------------- errors, passwords, crashes, closing

    [Test] public async Task V20_open_failures_are_plain_messages_without_paths()
    {
        foreach (var code in new[] { PdfErrorCode.NotPdfOrDamaged, PdfErrorCode.FileTooLarge, PdfErrorCode.TooManyDocuments, PdfErrorCode.ResourceExhausted, PdfErrorCode.FileNotFound, PdfErrorCode.WorkerCrashed, PdfErrorCode.EngineLoadFailed, PdfErrorCode.WorkerUnavailable })
        {
            var (vm, _) = await OpenViewer(new FakePdf { FailOpen = code });
            Check.Equal(ViewerState.Failed, vm.State); Check.True(vm.HasProblem); Check.True(!vm.IsReady);
            Check.True(!string.IsNullOrWhiteSpace(vm.Message) && !vm.Message!.Contains("/trusted") && !vm.Message.Contains(code.ToString()));
            Check.True(!vm.NextPageCommand.CanExecute(null) && !vm.ZoomInCommand.CanExecute(null));       // no dead buttons
            await vm.DisposeAsync();
        }
        var (empty, _) = await OpenViewer(new FakePdf { Pages = [] }, pages: 0);
        Check.Equal(ViewerState.Failed, empty.State); await empty.DisposeAsync();
    }

    [Test] public async Task V21_a_protected_document_asks_for_the_password_and_opens_with_the_right_one()
    {
        var pdf = new FakePdf { RequiredPassword = "pocketpdf-test" };
        var (vm, _) = await OpenViewer(pdf);
        Check.Equal(ViewerState.NeedsPassword, vm.State); Check.True(vm.NeedsPassword); Check.True(vm.Message!.Contains("password"));
        var submit = (PocketPDF.Presentation.Mvvm.AsyncRelayCommand)vm.SubmitPasswordCommand;
        await submit.ExecuteAsync("wrong");
        Check.Equal(ViewerState.NeedsPassword, vm.State); Check.True(vm.Message!.Contains("not correct"));
        await submit.ExecuteAsync("pocketpdf-test");
        Check.True(vm.IsReady); Check.True(vm.Message is null);
        vm.SetViewport(800, 600, 0);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "protected document rendered");
        Check.True(!vm.Message?.Contains("pocketpdf-test") ?? true);
        await vm.DisposeAsync();
    }

    [Test] public async Task V22_one_bad_page_shows_its_own_error_and_is_not_asked_for_again()
    {
        var pdf = new FakePdf { FailRenderPage = p => p == 1 ? PdfErrorCode.RenderTooLarge : null };
        var (vm, _) = await OpenViewer(pdf, pages: 4);
        vm.ActualSizeCommand.Execute(null);
        await WaitFor(() => vm.Slots.Any(s => s.PageIndex == 1 && s.Error is not null) && vm.Slots.Any(s => s.PageIndex == 0 && s.Bitmap is not null), "page 2 error, page 1 fine");
        Check.True(vm.IsReady); Check.True(vm.Slots.First(s => s.PageIndex == 1).Error!.Contains("too large"));
        await Task.Delay(300);
        Check.Equal(1, pdf.RenderSnapshot().Count(r => r.Page == 1));
        vm.SetViewport(800, 600, 2000); vm.SetViewport(800, 600, 0); await Task.Delay(200);
        Check.Equal(1, pdf.RenderSnapshot().Count(r => r.Page == 1));
        await vm.DisposeAsync();
    }

    [Test] public async Task V23_a_worker_crash_while_rendering_stops_work_explains_and_reopen_recovers()
    {
        var pdf = new FakePdf { CrashOnRenderNumber = 2 };
        var (vm, _) = await OpenViewer(pdf, pages: 5);
        await WaitFor(() => vm.State == ViewerState.Failed, "failure noticed");
        Check.True(vm.Message!.Contains("stopped unexpectedly") && vm.Message.Contains("Reopen"));
        var countAtFailure = pdf.RenderCount; await Task.Delay(300);
        Check.Equal(countAtFailure, pdf.RenderCount);                           // it does not keep hammering a dead engine
        Check.True(!vm.NextPageCommand.CanExecute(null));
        pdf.CrashOnRenderNumber = -1;
        await ((PocketPDF.Presentation.Mvvm.AsyncRelayCommand)vm.ReopenCommand).ExecuteAsync();
        Check.True(vm.IsReady); vm.SetViewport(800, 600, 0);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "rendering again after reopen");
        await vm.DisposeAsync();
        Check.Equal(0, pdf.OpenDocs.Count);                                     // nothing left open in the engine
    }

    [Test] public async Task V24_closing_while_a_render_is_running_waits_for_it_then_closes_the_document_once()
    {
        var pdf = new FakePdf { RenderGate = new(TaskCreationOptions.RunContinuationsAsynchronously), RenderStarted = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var (vm, _) = await OpenViewer(pdf, pages: 5);
        await pdf.RenderStarted!.Task;
        var closing = vm.DisposeAsync().AsTask();
        await Task.Delay(150);
        Check.True(!closing.IsCompleted); Check.Equal(0, pdf.Closes);            // still waiting for the request that is in the engine
        pdf.RenderGate.SetResult();
        await closing;
        Check.Equal(1, pdf.Closes); Check.Equal(0, pdf.OpenDocs.Count);
        var after = pdf.RenderCount; await Task.Delay(100); Check.Equal(after, pdf.RenderCount);
        await vm.DisposeAsync();                                                 // twice is harmless
        Check.Equal(1, pdf.Closes); Check.Equal(ViewerState.Closed, vm.State); Check.Equal(0, vm.Slots.Count);
    }

    [Test] public async Task V25_a_busy_engine_is_retried_not_treated_as_a_failure()
    {
        var (vm, pdf) = await OpenViewer(new FakePdf { BusyRenders = 3 }, pages: 3);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "render after busy answers");
        Check.True(vm.IsReady); Check.True(vm.Slots.All(s => s.Error is null));
        await vm.DisposeAsync();
    }

    [Test] public async Task V26_several_viewers_share_one_engine_and_close_independently()
    {
        var pdf = new FakePdf();
        var (a, _) = await OpenViewer(pdf, pages: 3);
        var (b, _) = await OpenViewer(pdf, pages: 3);
        var (c, _) = await OpenViewer(pdf, pages: 3);
        Check.Equal(3, pdf.OpenDocs.Count);
        await WaitFor(() => new[] { a, b, c }.All(v => v.Slots.Any(s => s.Bitmap is not null)), "all three render");
        await b.DisposeAsync();
        Check.Equal(2, pdf.OpenDocs.Count);
        Check.True(a.IsReady && c.IsReady);
        a.GoToPage(3); Check.Equal(3, a.CurrentPage); Check.Equal(1, c.CurrentPage);   // independent position
        await a.DisposeAsync(); await c.DisposeAsync();
        Check.Equal(0, pdf.OpenDocs.Count); Check.Equal(3, pdf.Closes);
    }

    [Test] public async Task V27_a_very_large_page_renders_within_the_display_budget_and_keeps_its_shape()
    {
        var pdf = new FakePdf { Pages = [(14400, 14400), (612, 792)] };
        var (vm, _) = await OpenViewer(pdf, pages: 2);
        vm.ZoomInCommand.Execute(null); vm.ZoomInCommand.Execute(null); vm.ZoomInCommand.Execute(null);   // zoom in on the huge page
        await WaitFor(() => vm.Slots.Any(s => s.PageIndex == 0 && s.Bitmap is not null), "huge page rendered");
        var s0 = vm.Slots.First(s => s.PageIndex == 0);
        Check.True((long)s0.Bitmap!.Width * s0.Bitmap.Height <= ViewerMath.MaxDisplayPixels);
        Check.True(Math.Abs(s0.Width - s0.Height) < 0.5);                       // the slot keeps the page's real shape (square), the picture is stretched into it
        Check.True(s0.Width > s0.Bitmap.Width);                                  // and is larger than the picture: documented upscaling at extreme zoom
        await vm.DisposeAsync();
    }

    [Test] public async Task V28_a_document_is_never_rendered_after_the_viewer_is_disposed_or_replaced()
    {
        var pdf = new FakePdf();
        var (vm, _) = await OpenViewer(pdf, pages: 5);
        await WaitFor(() => vm.Slots.Any(s => s.Bitmap is not null), "render");
        var firstDoc = pdf.RenderSnapshot().First().Doc;
        await vm.OpenAsync();                                                    // reopen: new handle, old one closed
        vm.SetViewport(800, 600, 0);
        await WaitFor(() => pdf.RenderSnapshot().Any(r => r.Doc != firstDoc), "rendering the new handle");
        Check.True(!pdf.OpenDocs.Contains(firstDoc)); Check.Equal(1, pdf.OpenDocs.Count);
        await vm.DisposeAsync();
        Check.Equal(0, pdf.OpenDocs.Count);
    }

    // ---------------------------------------------------------------- app integration (MainViewModel + tabs)

    [Test] public async Task V29_each_new_tab_gets_a_viewer_that_opens_its_document_and_closing_the_tab_closes_it()
    {
        using var temp = new TempFolder();
        var pdf = new FakePdf();
        var s = new Session(Path.Combine(temp.Root, "data"), null, pdf);
        await s.Started;
        await s.Main.OpenPathsAsync([temp.File("a.pdf"), temp.File("b.pdf")]);
        Check.Equal(2, s.Main.Tabs.Count);
        Check.True(s.Main.Tabs.All(t => t.HasViewer && !t.HasNoViewer));
        await WaitFor(() => pdf.OpenDocs.Count == 2, "both documents open in the engine");
        // Opening the same file again selects the existing tab and does not open a third document.
        await s.Main.OpenPathsAsync([temp.File("a.pdf")]);
        Check.Equal(2, s.Main.Tabs.Count); Check.Equal(2, pdf.Opens);
        s.Main.Tabs[0].CloseCommand.Execute(null);
        await WaitFor(() => pdf.OpenDocs.Count == 1, "closing the tab closes the document");
    }

    [Test] public async Task V30_without_an_engine_the_tab_says_so_and_has_no_viewer()
    {
        using var temp = new TempFolder();
        var s = new Session(Path.Combine(temp.Root, "data"));
        await s.Started;
        await s.Main.OpenPathsAsync([temp.File("a.pdf")]);
        var tab = s.Main.Tabs.Single();
        Check.True(!tab.HasViewer && tab.HasNoViewer && tab.Viewer is null);
        Check.True(tab.ViewerNotice.Contains("not available"));
    }

    [Test] public async Task V31_closing_all_documents_closes_every_viewer_document()
    {
        using var temp = new TempFolder();
        var pdf = new FakePdf();
        var s = new Session(Path.Combine(temp.Root, "data"), null, pdf);
        await s.Started;
        await s.Main.OpenPathsAsync([temp.File("a.pdf"), temp.File("b.pdf"), temp.File("c.pdf")]);
        await WaitFor(() => pdf.OpenDocs.Count == 3, "three documents open");
        s.Main.CloseAllCommand.Execute(null);
        await WaitFor(() => pdf.OpenDocs.Count == 0, "all documents closed");
    }

    // ---------------------------------------------------------------- outline (bookmarks)

    private static PdfOutline Book() => OutlineLimits.BuildTree(
        [0, 1, 1, 0, 1, 0], [0, 1, 3, 5, -1, 8], ["Intro", "Background", "Scope", "Body", "Heading only", "End"], false);

    private static async Task<(PdfViewerViewModel Vm, FakePdf Pdf)> OpenWithOutline(PdfOutline? outline = null, int pages = 10)
    {
        var pdf = new FakePdf { Outline = outline ?? Book() };
        var (vm, p) = await OpenViewer(pdf, pages);
        await vm.OutlineLoaded;
        return (vm, p);
    }

    [Test] public async Task V32_the_outline_is_read_once_in_the_background_and_shown_as_a_tree()
    {
        var gate = new TaskCompletionSource();
        var pdf = new FakePdf { Outline = Book(), OutlineGate = gate };
        var (vm, _) = await OpenViewer(pdf);
        Check.Equal(OutlineState.Loading, vm.OutlineState); Check.True(vm.IsOutlineLoading && !vm.HasOutline);
        Check.True(vm.IsReady);                                                  // viewing is not held up by the outline
        gate.SetResult(); await vm.OutlineLoaded;
        Check.Equal(OutlineState.Ready, vm.OutlineState); Check.True(vm.HasOutline && !vm.IsOutlineLoading);
        Check.Equal(3, vm.OutlineRoots.Count); Check.Equal(6, vm.OutlineCount);
        Check.Equal("Background,Scope", string.Join(",", vm.OutlineRoots[0].Children.Select(c => c.Title)));
        Check.Equal(1, pdf.OutlineCalls);                                        // exactly one request
        vm.SetViewport(800, 600, 100); vm.GoToPage(4); vm.SetZoom(1.5, ZoomMode.Custom);
        Check.Equal(1, pdf.OutlineCalls);                                        // navigating and zooming never ask again
    }

    [Test] public async Task V33_a_document_without_bookmarks_shows_the_empty_state()
    {
        var (vm, _) = await OpenWithOutline(PdfOutline.Empty);
        Check.Equal(OutlineState.Empty, vm.OutlineState); Check.True(vm.OutlineIsEmpty && !vm.HasOutline);
        Check.True(vm.OutlineMessage.Contains("no bookmarks")); Check.Equal(0, vm.OutlineRoots.Count);
    }

    [Test] public async Task V34_a_failed_read_is_reported_the_viewer_keeps_working_and_retry_works()
    {
        var pdf = new FakePdf { Outline = Book(), OutlineError = PdfErrorCode.Timeout };
        var (vm, _) = await OpenViewer(pdf);
        await vm.OutlineLoaded;
        Check.Equal(OutlineState.Failed, vm.OutlineState); Check.True(vm.OutlineFailed); Check.True(vm.OutlineMessage.Contains("could not be read"));
        Check.True(vm.IsReady && vm.PageCount == 10);                            // the document is still viewable
        vm.GoToPage(3); Check.Equal(3, vm.CurrentPage);
        Check.True(vm.RetryOutlineCommand.CanExecute(null));
        pdf.OutlineError = null;
        vm.RetryOutlineCommand.Execute(null); await vm.OutlineLoaded;
        Check.Equal(OutlineState.Ready, vm.OutlineState); Check.Equal(2, pdf.OutlineCalls);
        Check.True(!vm.RetryOutlineCommand.CanExecute(null));
    }

    [Test] public async Task V35_clicking_a_bookmark_goes_to_its_page_nested_bookmarks_too()
    {
        var (vm, _) = await OpenWithOutline();
        vm.SetViewport(800, 600, 0);
        var scope = vm.OutlineRoots[0].Children[1];
        Check.True(scope.NavigateCommand.CanExecute(null));
        scope.NavigateCommand.Execute(null);
        Check.Equal(4, vm.CurrentPage);                                          // page index 3 is page 4
        vm.OutlineRoots[2].NavigateCommand.Execute(null);
        Check.Equal(9, vm.CurrentPage);
        vm.OutlineRoots[0].NavigateCommand.Execute(null);                        // a parent with a destination navigates too
        Check.Equal(1, vm.CurrentPage);
    }

    [Test] public async Task V36_entries_without_a_valid_page_never_navigate_and_expanding_never_navigates()
    {
        var (vm, _) = await OpenWithOutline(OutlineLimits.BuildTree([0, 1, 0], [-1, -1, 99], ["Part I", "Heading", "Beyond the end"], false));
        vm.SetViewport(800, 600, 0); vm.GoToPage(5);
        foreach (var n in new[] { vm.OutlineRoots[0], vm.OutlineRoots[0].Children[0], vm.OutlineRoots[1] })
        {
            n.NavigateCommand.Execute(null);
        }
        Check.Equal(5, vm.CurrentPage);                                          // nothing moved, and the engine was not asked for an invalid page
        var parent = vm.OutlineRoots[0]; parent.IsExpanded = false; parent.IsExpanded = true;
        Check.Equal(5, vm.CurrentPage);
        Check.True(!vm.OutlineRoots[0].CanNavigate && vm.OutlineRoots[0].DisplayTitle == "Part I");
        Check.True(vm.OutlineRoots[1].CanNavigate && vm.OutlineRoots[1].PageIndex == 99);   // the model keeps it; the view model refuses a page the document does not have
    }

    [Test] public async Task V37_the_active_section_follows_the_current_page_and_never_navigates()
    {
        var (vm, _) = await OpenWithOutline();
        vm.SetViewport(800, 600, 0);
        Check.Equal("Intro", vm.ActiveOutlineNode?.Title);                       // page 1
        vm.GoToPage(2); Check.Equal("Background", vm.ActiveOutlineNode?.Title);
        vm.GoToPage(3); Check.Equal("Background", vm.ActiveOutlineNode?.Title);  // still inside it
        vm.GoToPage(4); Check.Equal("Scope", vm.ActiveOutlineNode?.Title);
        vm.GoToPage(7); Check.Equal("Body", vm.ActiveOutlineNode?.Title);        // "Heading only" has no page and is never active
        vm.GoToPage(10); Check.Equal("End", vm.ActiveOutlineNode?.Title);
        Check.Equal(1, vm.OutlineRoots.Count(r => r.IsActive) + vm.OutlineRoots[0].Children.Count(c => c.IsActive));   // exactly one highlighted
        Check.Equal(10, vm.CurrentPage);                                         // updating the highlight never moved the page
    }

    [Test] public async Task V38_out_of_order_and_shared_destinations_still_give_one_sensible_active_section()
    {
        // Document order differs from page order, and two bookmarks share page 4.
        var o = OutlineLimits.BuildTree([0, 0, 0, 0], [6, 1, 3, 3], ["Late", "Early", "Shared A", "Shared B"], false);
        var (vm, _) = await OpenWithOutline(o);
        vm.SetViewport(800, 600, 0);
        Check.True(vm.ActiveOutlineNode is null);                                // page 1 comes before every destination: no section is active
        vm.GoToPage(2); Check.Equal("Early", vm.ActiveOutlineNode?.Title);
        vm.GoToPage(4); Check.Equal("Shared B", vm.ActiveOutlineNode?.Title);    // the later of the two on that page
        vm.GoToPage(8); Check.Equal("Late", vm.ActiveOutlineNode?.Title);
        vm.OutlineRoots[2].NavigateCommand.Execute(null);                        // the user clicks the first of the shared pair
        Check.Equal("Shared A", vm.ActiveOutlineNode?.Title);                    // their choice stays highlighted while they are on that page
    }

    [Test] public async Task V39_each_viewer_keeps_its_own_outline()
    {
        var a = new FakePdf { Outline = OutlineLimits.BuildTree([0], [0], ["Document A"], false) };
        var b = new FakePdf { Outline = OutlineLimits.BuildTree([0, 0], [0, 1], ["Document B1", "Document B2"], false) };
        var (va, _) = await OpenViewer(a); var (vb, _) = await OpenViewer(b);
        await va.OutlineLoaded; await vb.OutlineLoaded;
        Check.Equal("Document A", va.OutlineRoots.Single().Title);
        Check.Equal("Document B1,Document B2", string.Join(",", vb.OutlineRoots.Select(r => r.Title)));
        vb.OutlineRoots[1].NavigateCommand.Execute(null);
        Check.Equal(1, va.CurrentPage);                                          // navigating one never moves the other
    }

    [Test] public async Task V40_a_late_answer_after_reopening_or_closing_is_dropped()
    {
        var gate = new TaskCompletionSource();
        var pdf = new FakePdf { Outline = OutlineLimits.BuildTree([0], [0], ["Stale"], false), OutlineGate = gate };
        var (vm, _) = await OpenViewer(pdf);
        var firstLoad = vm.OutlineLoaded;
        pdf.OutlineFor = h => OutlineLimits.BuildTree([0], [0], ["Doc" + h.DocumentId], false);
        await vm.OpenAsync();                                                    // reopen while the first read is still waiting: new handle
        Check.Equal(OutlineState.Loading, vm.OutlineState);
        gate.SetResult(); await firstLoad; await vm.OutlineLoaded;
        Check.Equal(OutlineState.Ready, vm.OutlineState);
        Check.Equal("Doc2", vm.OutlineRoots.Single().Title);                     // the newest document's outline, never the stale one

        var gate2 = new TaskCompletionSource();
        var pdf2 = new FakePdf { Outline = Book(), OutlineGate = gate2 };
        var (vm2, _) = await OpenViewer(pdf2);
        var pending = vm2.OutlineLoaded;
        await vm2.DisposeAsync();                                                // closed during retrieval
        gate2.SetResult(); await pending;
        Check.Equal(0, vm2.OutlineRoots.Count); Check.True(!vm2.HasOutline);
    }

    [Test] public async Task V41_reopening_and_password_flows_reset_the_outline()
    {
        var pdf = new FakePdf { Outline = Book(), RequiredPassword = "pw" };
        var (vm, _) = await OpenViewer(pdf);
        Check.Equal(OutlineState.Idle, vm.OutlineState); Check.Equal(0, vm.OutlineRoots.Count);   // nothing read before the document opens
        Check.Equal(0, pdf.OutlineCalls);
        await vm.OpenAsync("pw"); await vm.OutlineLoaded;
        Check.True(vm.HasOutline); Check.Equal(1, pdf.OutlineCalls);
        pdf.FailOpen = PdfErrorCode.NotPdfOrDamaged;
        await vm.OpenAsync("pw");
        Check.Equal(0, vm.OutlineRoots.Count); Check.Equal(OutlineState.Idle, vm.OutlineState);   // a failed reopen leaves no old outline behind
    }

    [Test] public async Task V42_the_outline_panel_can_be_toggled_and_starts_hidden()
    {
        var (vm, _) = await OpenWithOutline();
        Check.True(!vm.ShowOutline);
        vm.ToggleOutlineCommand.Execute(null); Check.True(vm.ShowOutline);
        vm.ToggleOutlineCommand.Execute(null); Check.True(!vm.ShowOutline);
    }

    // ---------------------------------------------------------------- Phase 2F: passwords and open errors

    [Test] public async Task P01_an_empty_password_is_not_sent_and_the_prompt_stays()
    {
        var pdf = new FakePdf { RequiredPassword = "pw" };
        var (vm, _) = await OpenViewer(pdf);
        Check.Equal(ViewerState.NeedsPassword, vm.State); Check.Equal("Password required", vm.MessageTitle);
        var opens = pdf.Opens;
        vm.SubmitPasswordCommand.Execute(""); vm.SubmitPasswordCommand.Execute(null);
        await Task.Delay(30);
        Check.Equal(opens, pdf.Opens);                                            // the engine was not asked
        Check.Equal(ViewerState.NeedsPassword, vm.State); Check.True(vm.Message!.Contains("Enter the password"));
    }

    [Test] public async Task P02_a_wrong_password_can_be_retried_until_the_right_one_opens_the_document()
    {
        var pdf = new FakePdf { RequiredPassword = "right" };
        var (vm, _) = await OpenViewer(pdf);
        foreach (var wrong in new[] { "no", "nope", "still wrong" })
        {
            await vm.OpenAsync(wrong);
            Check.Equal(ViewerState.NeedsPassword, vm.State); Check.True(vm.Message!.Contains("not correct"));
            Check.True(vm.NeedsPassword && !vm.IsReady && !vm.IsLocked);
        }
        await vm.OpenAsync("right");
        Check.True(vm.IsReady && vm.Message is null && vm.MessageTitle is null); Check.Equal(10, vm.PageCount);
        Check.Equal(1, pdf.OpenDocs.Count);                                       // failed attempts left no document behind
    }

    [Test] public async Task P03_cancelling_locks_the_tab_without_opening_and_the_prompt_can_come_back()
    {
        var pdf = new FakePdf { RequiredPassword = "pw" };
        var (vm, _) = await OpenViewer(pdf);
        Check.True(vm.CancelPasswordCommand.CanExecute(null));
        vm.CancelPasswordCommand.Execute(null);
        Check.Equal(ViewerState.Locked, vm.State); Check.True(vm.IsLocked && !vm.NeedsPassword && !vm.IsReady);
        Check.True(vm.Message!.Contains("not been opened")); Check.Equal(0, pdf.OpenDocs.Count);
        Check.True(!vm.CancelPasswordCommand.CanExecute(null)); Check.True(vm.EnterPasswordCommand.CanExecute(null));
        vm.SubmitPasswordCommand.Execute("pw"); await Task.Delay(30);              // a stray submit while locked does nothing
        Check.True(vm.IsLocked && pdf.OpenDocs.Count == 0);
        vm.EnterPasswordCommand.Execute(null);
        Check.True(vm.NeedsPassword);
        await vm.OpenAsync("pw");
        Check.True(vm.IsReady);
        Check.True(!vm.CancelPasswordCommand.CanExecute(null));                    // nothing to cancel once open
    }

    [Test] public async Task P04_the_close_command_asks_the_owner_to_close_and_works_in_every_problem_state()
    {
        var pdf = new FakePdf { RequiredPassword = "pw" };
        var (vm, _) = await OpenViewer(pdf);
        var requests = 0; vm.CloseRequested += _ => requests++;
        vm.CloseCommand.Execute(null);                                            // at the password prompt
        vm.CancelPasswordCommand.Execute(null); vm.CloseCommand.Execute(null);    // when locked
        Check.Equal(2, requests);
        var failing = new FakePdf { FailOpen = PdfErrorCode.NotPdfOrDamaged };
        var (vm2, _) = await OpenViewer(failing);
        var r2 = 0; vm2.CloseRequested += _ => r2++; vm2.CloseCommand.Execute(null);
        Check.Equal(1, r2);
    }

    [Test] public async Task P05_the_password_never_reaches_the_log_or_any_message()
    {
        const string secret = "S3cr3t-P@ss-日本";
        var log = new RecordingLog();
        var pdf = new FakePdf { RequiredPassword = "other" };
        var vm = new PdfViewerViewModel(pdf, "/trusted/test.pdf", log) { RenderDebounce = TimeSpan.Zero };
        await vm.OpenAsync();
        await vm.OpenAsync(secret);                                               // wrong
        pdf.FailOpen = PdfErrorCode.WorkerCrashed; await vm.OpenAsync(secret);    // engine failure while the password is in flight
        pdf.FailOpen = null; pdf.RequiredPassword = secret; await vm.OpenAsync(secret);
        Check.True(vm.IsReady);
        Check.True(!log.All().Contains(secret) && !log.All().Contains("S3cr3t"));
        Check.True(!(vm.Message ?? "").Contains("S3cr3t") && !(vm.MessageTitle ?? "").Contains("S3cr3t"));
        Check.True(!new WorkerRequest(1, WorkerOps.Open, Path: "/x.pdf", Password: secret).ToString().Contains("S3cr3t"));   // nor in the protocol record's text
    }

    [Test] public async Task P06_every_failure_gets_a_plain_title_and_message_and_only_retryable_ones_offer_try_again()
    {
        var retryable = new HashSet<PdfErrorCode> { PdfErrorCode.FileLocked, PdfErrorCode.FileUnreadable, PdfErrorCode.FileNotFound, PdfErrorCode.AccessDenied, PdfErrorCode.Busy,
            PdfErrorCode.TooManyDocuments, PdfErrorCode.ResourceExhausted, PdfErrorCode.WorkerCrashed, PdfErrorCode.Timeout, PdfErrorCode.UnknownDocument };
        foreach (var code in new[] { PdfErrorCode.FileNotFound, PdfErrorCode.FileLocked, PdfErrorCode.AccessDenied, PdfErrorCode.FileUnreadable, PdfErrorCode.NotPdfOrDamaged, PdfErrorCode.FileTooLarge,
            PdfErrorCode.TooManyPages, PdfErrorCode.UnsupportedSecurity, PdfErrorCode.TooManyDocuments, PdfErrorCode.ResourceExhausted, PdfErrorCode.Busy, PdfErrorCode.WorkerCrashed, PdfErrorCode.Timeout,
            PdfErrorCode.WorkerUnavailable, PdfErrorCode.EngineLoadFailed, PdfErrorCode.IntegrityCheckFailed, PdfErrorCode.ProtocolError, PdfErrorCode.Internal })
        {
            var (vm, _) = await OpenViewer(new FakePdf { FailOpen = code });
            Check.Equal(ViewerState.Failed, vm.State);
            Check.True(!string.IsNullOrWhiteSpace(vm.MessageTitle) && !string.IsNullOrWhiteSpace(vm.Message), code.ToString());
            Check.True(!vm.Message!.Contains("Exception") && !vm.Message.Contains(" at ") && !vm.Message.Contains("/trusted") && !vm.Message.Contains(code.ToString()), code.ToString());
            Check.Equal(retryable.Contains(code), vm.CanReopen);
            Check.True(vm.OpenFailed);
        }
        foreach (var code in Enum.GetValues<PdfErrorCode>())                      // nothing falls through to an empty text
        {
            Check.True(ViewerMessages.ForOpen(code).Length > 10); Check.True(ViewerMessages.TitleFor(code).Length > 3);
        }
    }

    [Test] public async Task P07_try_again_after_the_file_is_released_opens_it_and_a_crash_during_the_password_asks_again()
    {
        var pdf = new FakePdf { FailOpen = PdfErrorCode.FileLocked };
        var (vm, _) = await OpenViewer(pdf);
        Check.True(vm.CanReopen && vm.Message!.Contains("Another program"));
        pdf.FailOpen = null;
        vm.ReopenCommand.Execute(null); await Task.Delay(50);
        Check.True(vm.IsReady && !vm.OpenFailed);

        var enc = new FakePdf { RequiredPassword = "pw" };
        var (vm2, _) = await OpenViewer(enc);
        enc.FailOpen = PdfErrorCode.WorkerCrashed;                                 // the worker dies while the password is being checked
        await vm2.OpenAsync("pw");
        Check.Equal(ViewerState.Failed, vm2.State); Check.True(vm2.CanReopen); Check.True(vm2.Message!.Contains("stopped"));
        enc.FailOpen = null;
        await vm2.OpenAsync();                                                     // try again: the password is not remembered, so it asks
        Check.Equal(ViewerState.NeedsPassword, vm2.State);
        await vm2.OpenAsync("pw"); Check.True(vm2.IsReady);
        enc.FailOpen = PdfErrorCode.Timeout; await vm2.OpenAsync("pw");            // and a timeout is handled the same way
        Check.True(vm2.State == ViewerState.Failed && vm2.CanReopen);
    }

    [Test] public async Task P08_closing_at_any_point_leaves_no_document_open_in_the_engine()
    {
        var pdf = new FakePdf { RequiredPassword = "pw" };
        var (vm, _) = await OpenViewer(pdf);
        await vm.DisposeAsync();                                                   // while the prompt is showing
        Check.Equal(0, pdf.OpenDocs.Count); Check.Equal(ViewerState.Closed, vm.State);
        await vm.OpenAsync("pw");                                                  // a closed viewer ignores late input
        Check.Equal(0, pdf.OpenDocs.Count);

        var (vm2, pdf2) = await OpenViewer(new FakePdf { RequiredPassword = "pw" });
        await vm2.OpenAsync("pw"); Check.Equal(1, pdf2.OpenDocs.Count);
        await vm2.DisposeAsync(); Check.Equal(0, pdf2.OpenDocs.Count);
        await vm2.DisposeAsync();                                                  // twice is harmless
    }

    [Test] public async Task P09_tabs_with_different_passwords_are_independent_and_a_failing_tab_does_not_disturb_the_others()
    {
        using var temp = new TempFolder();
        var a = temp.File("a.pdf"); var b = temp.File("b.pdf"); var c = temp.File("c.pdf"); var d = temp.File("d.pdf");
        var pdf = new FakePdf { PasswordsByPath = new() { [a] = "pw-a", [b] = "pw-b" } };
        var s = new Session(Path.Combine(temp.Root, "data"), null, pdf);
        await s.Started;
        await s.Main.OpenPathsAsync([a, b, c]);
        await WaitFor(() => s.Main.Tabs.Count == 3 && s.Main.Tabs[2].Viewer!.IsReady, "plain tab ready");
        var (ta, tb, tc) = (s.Main.Tabs[0].Viewer!, s.Main.Tabs[1].Viewer!, s.Main.Tabs[2].Viewer!);
        await WaitFor(() => ta.NeedsPassword && tb.NeedsPassword, "both encrypted tabs ask");
        await ta.OpenAsync("pw-b");                                                // the other document's password does not open A
        Check.True(ta.NeedsPassword && ta.Message!.Contains("not correct"));
        Check.True(tb.NeedsPassword && tb.Message!.Contains("password protected")); // B is unaffected by A's wrong attempt
        await ta.OpenAsync("pw-a");
        Check.True(ta.IsReady && tb.NeedsPassword && tc.IsReady);
        tb.CancelPasswordCommand.Execute(null);                                    // cancelling B touches nobody else
        Check.True(tb.IsLocked && ta.IsReady && tc.IsReady);
        tb.CloseCommand.Execute(null);                                             // "Close tab" on the locked tab
        await WaitFor(() => s.Main.Tabs.Count == 2, "locked tab closed");
        Check.True(s.Main.Tabs.All(t => t.Viewer!.IsReady));
        pdf.FailOpen = PdfErrorCode.NotPdfOrDamaged;                               // a new document that fails to open ...
        await s.Main.OpenPathsAsync([d]);
        await WaitFor(() => s.Main.Tabs.Count == 3 && s.Main.Tabs[2].Viewer!.OpenFailed, "failed tab");
        Check.True(s.Main.Tabs[0].Viewer!.IsReady && s.Main.Tabs[1].Viewer!.IsReady);   // ... leaves the others as they were
        Check.Equal(2, pdf.OpenDocs.Count);
    }

    [Test] public async Task P10_the_same_missing_file_does_not_pile_up_messages()
    {
        using var temp = new TempFolder();
        var s = new Session(Path.Combine(temp.Root, "data"), null, new FakePdf());
        await s.Started;
        var missing = Path.Combine(temp.Root, "gone.pdf");
        await s.Main.OpenPathsAsync([missing]);
        var first = s.Main.Notification;
        await s.Main.OpenPathsAsync([missing]);
        Check.True(first is not null && s.Main.Notification == first);             // replaced, not appended
        Check.Equal(1, s.Main.Notification!.Split('\n').Length);
        Check.Equal(0, s.Main.Tabs.Count);
    }

    [Test] public void P11_password_validation_rules()
    {
        Check.True(DocumentLimits.IsValidPassword(null) && DocumentLimits.IsValidPassword("") && DocumentLimits.IsValidPassword("pässwörd 日本語 😀"));
        Check.True(DocumentLimits.IsValidPassword(new string('x', DocumentLimits.MaxPasswordChars)));
        Check.True(!DocumentLimits.IsValidPassword(new string('x', DocumentLimits.MaxPasswordChars + 1)));
        Check.True(!DocumentLimits.IsValidPassword("a\0b"));
    }
}
