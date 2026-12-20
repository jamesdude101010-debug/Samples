using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Printing;

namespace PocketPDF.Tests;

/// <summary>
/// Printing logic without a printer: page ranges, layout, copies, the dialog's behaviour and the job flow, against fake printer, job and PDF services.
/// These tests check OUR code. They do not check that Windows, a driver or a physical printer produces correct paper; that is the manual checklist.
/// </summary>
public sealed class PrintingTests
{
    // ------------------------------------------------------------------ fakes

    internal sealed class FakePdf : IPdfDocumentService
    {
        private readonly object _l = new();
        public List<(double W, double H)> Pages = Enumerable.Repeat((612.0, 792.0), 10).ToList();
        public List<(int Page, double Scale, int Turns)> Renders = [];
        public HashSet<int> OpenDocs = [];
        public int Generation = 1, Opens;
        public string? RequiredPassword;
        public Func<string, PdfErrorCode?>? FailOpenFor;      // by path: simulate a damaged or unreadable document
        public PdfErrorCode? FailRender;
        public Func<int, bool>? CrashOnPage;
        public Action<int>? RenderHook;                  // runs on the calling thread inside a render, to simulate a slow page
        private int _next = 1;
        public int RenderCount { get { lock (_l) return Renders.Count; } }
        public (int Page, double Scale, int Turns)[] Snapshot() { lock (_l) return Renders.ToArray(); }

        public Task<PdfDocumentInfo> OpenAsync(string path, string? password, CancellationToken ct = default)
        {
            lock (_l)
            {
                Opens++;
                if (FailOpenFor?.Invoke(path) is { } failure) throw new PdfWorkerException(failure, "open failed");
                if (RequiredPassword is not null && password != RequiredPassword)
                    throw new PdfWorkerException(password is null ? PdfErrorCode.PasswordRequiredOrIncorrect : PdfErrorCode.PasswordIncorrect, "password");
                var d = _next++; OpenDocs.Add(d);
                return Task.FromResult(new PdfDocumentInfo(new PdfDocumentHandle(Generation, d), Pages.Count));
            }
        }
        public Task<WorkerHealth> CheckHealthAsync(CancellationToken ct = default) => Task.FromResult(new WorkerHealth(WorkerState.Ready, Generation, OpenDocs.Count, 0, 0, 0));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task CloseAsync(PdfDocumentHandle h, CancellationToken ct = default) { lock (_l) OpenDocs.Remove(h.DocumentId); return Task.CompletedTask; }
        private void Verify(PdfDocumentHandle h, int page)
        {
            lock (_l)
            {
                if (h.Generation != Generation || !OpenDocs.Contains(h.DocumentId)) throw new PdfWorkerException(PdfErrorCode.UnknownDocument, "gone");
                if (page < 0 || page >= Pages.Count) throw new PdfWorkerException(PdfErrorCode.InvalidPage, "page");
            }
        }
        public Task<PdfPageSize> GetPageSizeAsync(PdfDocumentHandle h, int i, CancellationToken ct = default) { Verify(h, i); var p = Pages[i]; return Task.FromResult(new PdfPageSize(p.W, p.H)); }
        public Task<PdfBitmap> RenderPageAsync(PdfDocumentHandle h, int i, double scale, int turns = 0, CancellationToken ct = default)
        {
            Verify(h, i);
            lock (_l) Renders.Add((i + 1, scale, turns));
            RenderHook?.Invoke(i + 1);
            if (FailRender is { } c) throw new PdfWorkerException(c, "render failed C:\\secret\\path.pdf");
            if (CrashOnPage?.Invoke(i + 1) == true) throw new PdfWorkerException(PdfErrorCode.WorkerCrashed, "crash");
            return Task.FromResult(new PdfBitmap(2, 2, 8, new byte[16]));
        }
        public Task<PdfPageSearchResult> SearchPageAsync(PdfDocumentHandle h, int i, string q, PdfSearchOptions o = PdfSearchOptions.None, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PdfOutline> GetOutlineAsync(PdfDocumentHandle h, CancellationToken ct = default) => Task.FromResult(PdfOutline.Empty);
    }

    private sealed class FakePrinters : IPrinterService
    {
        public List<PrinterInfo> List = [new("Office", true, PrinterStatus.Ready), new("Microsoft Print to PDF", false, PrinterStatus.Ready)];
        public Dictionary<string, PrinterCapabilities> Caps = [];
        public Exception? ListFails, CapsFail;
        public bool HangList;
        public int ListCalls;
        public Task<IReadOnlyList<PrinterInfo>> GetPrintersAsync(CancellationToken ct = default)
        {
            ListCalls++;
            if (HangList) return Task.Delay(Timeout.Infinite, ct).ContinueWith<IReadOnlyList<PrinterInfo>>(_ => [], ct);
            if (ListFails is not null) throw ListFails;
            return Task.FromResult<IReadOnlyList<PrinterInfo>>(List.ToArray());
        }
        public Task<PrinterCapabilities> GetCapabilitiesAsync(string name, CancellationToken ct = default)
        {
            if (CapsFail is not null) throw CapsFail;
            return Task.FromResult(Caps.TryGetValue(name, out var c) ? c : Full);
        }
        public static readonly PrinterCapabilities Full = new([PaperSize.A4, PaperSize.A3, PaperSize.Letter, PaperSize.Legal], true,
            [DuplexMode.Off, DuplexMode.LongEdge, DuplexMode.ShortEdge], true, 99, new PrinterMargins(new Dictionary<string, PrintMargins>(), new PrintMargins(12, 12, 12, 12)), PaperSize.A4, true);
    }

    private sealed class FakeJobs : IPrintJobService
    {
        public List<PrintJobRequest> Requests = [];
        public List<int> Pulled = [];
        public int PullLimit = int.MaxValue;          // stop pulling after this many pages and wait for cancel
        public PrintResult? Result;
        public Exception? Throw;
        public TaskCompletionSource? Gate;
        public bool DedicatedThread;                  // run on its own thread, as the real job does, so a busy thread pool cannot stall the job itself
        public async Task<PrintResult> PrintAsync(PrintJobRequest request, IProgress<int> progress, CancellationToken ct)
        {
            Requests.Add(request);
            if (Throw is not null) throw Throw;
            if (DedicatedThread)
            {
                var tcs = new TaskCompletionSource<PrintResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                new Thread(() =>
                {
                    try
                    {
                        for (var i = 0; i < request.Source.Count; i++)
                        {
                            if (i >= PullLimit) { Gate?.TrySetResult(); ct.WaitHandle.WaitOne(); }
                            ct.ThrowIfCancellationRequested();
                            var page = request.Source.GetPage(i, ct);
                            lock (Pulled) Pulled.Add(page.Bitmap.Width);
                            progress.Report(i + 1);
                        }
                        tcs.SetResult(Result ?? new PrintResult(PrintOutcome.Submitted));
                    }
                    catch (Exception ex) { tcs.SetException(ex); }
                }) { IsBackground = true }.Start();
                return await tcs.Task;
            }
            await Task.Run(async () =>
            {
                for (var i = 0; i < request.Source.Count; i++)
                {
                    if (i >= PullLimit) { Gate?.TrySetResult(); await Task.Delay(Timeout.Infinite, ct); }
                    ct.ThrowIfCancellationRequested();
                    var page = request.Source.GetPage(i, ct);
                    Pulled.Add(page.Bitmap.Width);
                    progress.Report(i + 1);
                }
            }, ct);
            return Result ?? new PrintResult(PrintOutcome.Submitted);
        }
    }

    private sealed class FakeHost : IPrintDialogHost
    {
        public PrintViewModel? Dialog;
        public Func<PrintViewModel, Task<bool>>? Behaviour;
        public Task<bool> ShowAsync(PrintViewModel d) { Dialog = d; return Behaviour?.Invoke(d) ?? Task.FromResult(false); }
    }

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition()) { if (DateTime.UtcNow > until) throw new Exception("Timed out waiting for: " + what); await Task.Delay(5); }
    }

    private static async Task<(PrintViewModel Vm, FakePdf Pdf, FakePrinters Printers, FakeJobs Jobs, PdfDocumentHandle H)> Dialog(int pages = 10, int current = 1, Action<FakePrinters>? tweak = null, Action<FakePdf>? tweakPdf = null)
    {
        var pdf = new FakePdf { Pages = Enumerable.Repeat((612.0, 792.0), pages).ToList() };
        tweakPdf?.Invoke(pdf);
        var h = (await pdf.OpenAsync("x.pdf", null)).Handle;
        var printers = new FakePrinters(); tweak?.Invoke(printers);
        var jobs = new FakeJobs();
        var vm = new PrintViewModel(pdf, h, "doc.pdf", pages, current, printers, jobs) { PreviewDelay = TimeSpan.FromMilliseconds(1), PrinterQueryTimeout = TimeSpan.FromSeconds(5) };
        await vm.InitializeAsync();
        await vm.PreviewIdle;
        return (vm, pdf, printers, jobs, h);
    }

    // ------------------------------------------------------------------ page ranges

    [Test] public void G01_ranges_single_pages_ranges_open_ends_and_multiple_ranges()
    {
        Check.Equal("1,3,5", string.Join(",", PageRangeParser.Parse("1,3,5", 10).Pages));
        Check.Equal("2,3,4,5,6", string.Join(",", PageRangeParser.Parse("2-6", 10).Pages));
        Check.Equal("1,2,3,7,8,9,10", string.Join(",", PageRangeParser.Parse("1-3, 7-", 10).Pages));
        Check.Equal("1,2,3,4", string.Join(",", PageRangeParser.Parse("-4", 10).Pages));
        Check.Equal("1,2,3,5,9,10", string.Join(",", PageRangeParser.Parse(" 9 - 10 ; 5 , 1 - 3 , 2", 10).Pages));   // sorted, no duplicates, any spacing
        Check.Equal("4", string.Join(",", PageRangeParser.Parse("4", 4).Pages));
    }

    [Test] public void G02_invalid_ranges_are_refused_with_an_explanation()
    {
        foreach (var bad in new[] { "", "   ", "abc", "5-2", "0", "0-3", "11", "1-11", "1,,2", "1-2-3", "-", "1.5", "+3", "١٢", new string('1', 2000) })
        {
            var r = PageRangeParser.Parse(bad, 10);
            Check.True(!r.IsValid && !string.IsNullOrWhiteSpace(r.Error) && r.Pages.Count == 0);
        }
        Check.True(PageRangeParser.Parse("11", 10).Error!.Contains("10"));          // says how many pages there are
        Check.True(PageRangeParser.Parse("5-2", 10).Error!.Contains("5-2"));        // quotes what was wrong
    }

    [Test] public void G03_page_modes_all_current_odd_even()
    {
        Check.Equal(10, PageSelector.Resolve(PageSelectionMode.All, null, 4, 10).Pages.Count);
        Check.Equal("4", string.Join(",", PageSelector.Resolve(PageSelectionMode.Current, null, 4, 10).Pages));
        Check.Equal("1,3,5,7,9", string.Join(",", PageSelector.Resolve(PageSelectionMode.Odd, null, 4, 10).Pages));
        Check.Equal("2,4,6,8,10", string.Join(",", PageSelector.Resolve(PageSelectionMode.Even, null, 4, 10).Pages));
        Check.Equal("1,3", string.Join(",", PageSelector.Resolve(PageSelectionMode.Odd, null, 1, 4).Pages));
        Check.True(!PageSelector.Resolve(PageSelectionMode.Even, null, 1, 1).IsValid);      // a one-page document has no even pages: say so
        Check.True(!PageSelector.Resolve(PageSelectionMode.Current, null, 0, 10).IsValid);
        Check.True(!PageSelector.Resolve(PageSelectionMode.All, null, 1, 0).IsValid);
    }

    // ------------------------------------------------------------------ copies, collation

    [Test] public void G04_copies_and_collation_plans()
    {
        int[] pages = [2, 3];
        Check.Equal("2,3", string.Join(",", PrintPlan.Build(pages, 3, true, true, out var e1))); Check.True(e1 is null);       // driver repeats
        Check.Equal("2,3,2,3,2,3", string.Join(",", PrintPlan.Build(pages, 3, true, false, out _)));                          // software, collated
        Check.Equal("2,2,2,3,3,3", string.Join(",", PrintPlan.Build(pages, 3, false, false, out _)));                         // software, not collated
        Check.Equal("2,3", string.Join(",", PrintPlan.Build(pages, 1, false, false, out _)));
        PrintPlan.Build(pages, 0, true, true, out var e2); Check.True(e2 is not null);
        PrintPlan.Build([], 1, true, true, out var e3); Check.True(e3 is not null);
        PrintPlan.Build(Enumerable.Range(1, 5000).ToArray(), 99, true, false, out var e4); Check.True(e4 is not null);         // absurd total refused before anything is sent
    }

    // ------------------------------------------------------------------ orientation, paper, scaling

    [Test] public void G05_orientation_auto_portrait_landscape()
    {
        var p = PrintLayout.Sheet(PaperSize.A4, PrintOrientation.Auto, 612, 792); Check.True(!p.Landscape && p.Width < p.Height);
        var l = PrintLayout.Sheet(PaperSize.A4, PrintOrientation.Auto, 792, 612); Check.True(l.Landscape && l.Width > l.Height);
        var forced = PrintLayout.Sheet(PaperSize.A4, PrintOrientation.Landscape, 612, 792); Check.True(forced.Landscape && forced.Width > forced.Height);
        var back = PrintLayout.Sheet(PaperSize.A4, PrintOrientation.Portrait, 792, 612); Check.True(!back.Landscape);
    }

    [Test] public void G06_paper_sizes_are_the_standard_ones()
    {
        Check.True(Math.Abs(PaperSize.A4.WidthPoints - 595.28) < 0.01 && Math.Abs(PaperSize.A4.HeightPoints - 841.89) < 0.01);
        Check.True(Math.Abs(PaperSize.A3.WidthPoints - 841.89) < 0.01 && Math.Abs(PaperSize.A3.HeightPoints - 1190.55) < 0.01);
        Check.Equal(612.0, PaperSize.Letter.WidthPoints); Check.Equal(792.0, PaperSize.Letter.HeightPoints);
        Check.Equal(612.0, PaperSize.Legal.WidthPoints); Check.Equal(1008.0, PaperSize.Legal.HeightPoints);
        var a3 = PrintLayout.Sheet(PaperSize.A3, PrintOrientation.Portrait, 612, 792); Check.True(Math.Abs(a3.Height - 1190.55) < 0.01);
        var legalL = PrintLayout.Sheet(PaperSize.Legal, PrintOrientation.Landscape, 612, 792); Check.Equal(1008.0, legalL.Width);
    }

    [Test] public void G07_scaling_fit_actual_size_and_shrink_oversized()
    {
        var none = PrintMargins.None;
        // Letter page on A4: Fit scales to the narrower side.
        var fit = PrintLayout.Place(612, 792, 595.28, 841.89, false, none, PrintScaling.Fit, true, false);
        Check.True(Math.Abs(fit.Scale - 595.28 / 612) < 1e-6 && !fit.Clipped);
        // A small page is enlarged by Fit, left alone by Actual size and Shrink oversized.
        var small = PrintLayout.Place(300, 400, 595.28, 841.89, false, none, PrintScaling.Fit, true, false); Check.True(small.Scale > 1.9);
        var actual = PrintLayout.Place(300, 400, 595.28, 841.89, false, none, PrintScaling.ActualSize, true, false); Check.Equal(1.0, actual.Scale);
        var shrinkSmall = PrintLayout.Place(300, 400, 595.28, 841.89, false, none, PrintScaling.ShrinkOversized, true, false); Check.Equal(1.0, shrinkSmall.Scale);
        // A big page (A3 content on A4): Actual size clips, Shrink oversized shrinks it to fit.
        var bigActual = PrintLayout.Place(841.89, 1190.55, 595.28, 841.89, false, none, PrintScaling.ActualSize, true, false); Check.Equal(1.0, bigActual.Scale); Check.True(bigActual.Clipped);
        var bigShrink = PrintLayout.Place(841.89, 1190.55, 595.28, 841.89, false, none, PrintScaling.ShrinkOversized, true, false);
        Check.True(Math.Abs(bigShrink.Scale - 595.28 / 841.89) < 1e-6 && bigShrink.Shrunk && !bigShrink.Clipped);
    }

    [Test] public void G08_centering_and_unprintable_margins()
    {
        var m = new PrintMargins(10, 20, 10, 20);
        var centred = PrintLayout.Place(300, 400, 600, 800, false, m, PrintScaling.ActualSize, true, false);
        Check.True(Math.Abs(centred.X - 150) < 1e-6 && Math.Abs(centred.Y - 200) < 1e-6);
        var topLeft = PrintLayout.Place(300, 400, 600, 800, false, m, PrintScaling.ActualSize, false, false);
        Check.True(Math.Abs(topLeft.X - 10) < 1e-6 && Math.Abs(topLeft.Y - 20) < 1e-6);
        var fit = PrintLayout.Place(600, 800, 600, 800, false, m, PrintScaling.Fit, true, false);
        Check.True(fit.X >= 10 - 1e-6 && fit.Y >= 20 - 1e-6 && fit.X + fit.Width <= 590 + 1e-6 && fit.Y + fit.Height <= 780 + 1e-6);   // stays inside the printable area
    }

    [Test] public void G09_auto_rotate_turns_a_landscape_page_on_portrait_paper_only_with_fit()
    {
        var none = PrintMargins.None;
        var turned = PrintLayout.Place(792, 612, 595.28, 841.89, false, none, PrintScaling.Fit, true, true);
        Check.Equal(1, turned.QuarterTurns); Check.True(turned.Scale > 595.28 / 792 + 0.1);
        var off = PrintLayout.Place(792, 612, 595.28, 841.89, false, none, PrintScaling.Fit, true, false); Check.Equal(0, off.QuarterTurns);
        var actual = PrintLayout.Place(792, 612, 595.28, 841.89, false, none, PrintScaling.ActualSize, true, true); Check.Equal(0, actual.QuarterTurns);
        var square = PrintLayout.Place(500, 500, 600, 800, false, none, PrintScaling.Fit, true, true); Check.Equal(0, square.QuarterTurns);
    }

    [Test] public void G10_render_resolution_is_capped_so_one_page_never_needs_an_enormous_bitmap()
    {
        var normal = PrintLayout.Place(612, 792, 612, 792, false, PrintMargins.None, PrintScaling.Fit, true, false);
        Check.Equal(300.0, PrintLayout.RenderDpi(normal));
        var poster = PrintLayout.Place(5000, 5000, 5000, 5000, false, PrintMargins.None, PrintScaling.ActualSize, true, false);   // a 69-inch sheet at 300 dpi would be ~430 M pixels
        var dpi = PrintLayout.RenderDpi(poster);
        Check.True(dpi is > 0 and < 300);
        Check.True(poster.Width * dpi / 72 * (poster.Height * dpi / 72) <= PrintLayout.MaxPixels + 1);
        Check.True(Math.Abs(PrintLayout.EngineScale(normal, 300) - normal.Scale * 300 / 72) < 1e-9);
    }

    // ------------------------------------------------------------------ capabilities

    [Test] public void G11_capability_model_offers_only_what_the_driver_reports()
    {
        Check.True(!PrinterCapabilities.Basic.SupportsDuplex && !PrinterCapabilities.Basic.SupportsColor && !PrinterCapabilities.Basic.SupportsCollate);
        Check.True(FakePrinters.Full.SupportsDuplex);
        var simplexOnly = FakePrinters.Full with { Duplex = [DuplexMode.Off] };
        Check.True(!simplexOnly.SupportsDuplex);
        Check.True(FakePrinters.Full.MarginsFor(PaperSize.A4).Left == 12);
        Check.True(PrinterCapabilities.Basic.MarginsFor(PaperSize.A4) == PrintMargins.None);
        Check.True(new PrinterInfo("x", false, PrinterStatus.Offline).LooksUnavailable);
        Check.True(!new PrinterInfo("x", false, PrinterStatus.Busy).LooksUnavailable);
    }

    // ------------------------------------------------------------------ dialog: printers

    [Test] public async Task G12_default_printer_is_selected_first_and_listed_first()
    {
        var (vm, _, _, _, _) = await Dialog();
        Check.Equal(PrintDialogState.Ready, vm.State);
        Check.Equal("Office", vm.SelectedPrinter!.Name); Check.Equal("Office", vm.Printers[0].Name); Check.Equal(2, vm.Printers.Count);
        Check.True(vm.CanPrint); vm.Dispose();
    }

    [Test] public async Task G13_no_printers_installed_is_explained_and_printing_is_disabled()
    {
        var (vm, _, _, _, _) = await Dialog(tweak: p => p.List.Clear());
        Check.Equal(PrintDialogState.NoPrinters, vm.State); Check.True(vm.SelectedPrinter is null);
        Check.True(vm.HasMessage && vm.MessageIsError && vm.Message!.Contains("No printers"));
        Check.True(!vm.CanPrint && !vm.PrintCommand.CanExecute(null));
        Check.True(vm.RefreshPrintersCommand.CanExecute(null));
        vm.Dispose();
    }

    [Test] public async Task G14_an_unavailable_printer_is_flagged_and_not_chosen_as_default_when_another_is_ready()
    {
        var (vm, _, _, _, _) = await Dialog(tweak: p => p.List = [new("Office", true, PrinterStatus.Offline, "Offline"), new("Other", false, PrinterStatus.Ready)]);
        Check.Equal("Other", vm.SelectedPrinter!.Name);
        vm.SelectedPrinter = vm.Printers.First(x => x.Name == "Office");
        Check.True(vm.HasPrinterWarning && vm.PrinterWarning!.Contains("unavailable"));
        vm.Dispose();
    }

    [Test] public async Task G15_when_every_printer_is_offline_the_default_is_still_offered_with_a_warning()
    {
        var (vm, _, _, _, _) = await Dialog(tweak: p => p.List = [new("Office", true, PrinterStatus.Offline, "Offline")]);
        Check.Equal("Office", vm.SelectedPrinter!.Name); Check.True(vm.HasPrinterWarning);
        vm.Dispose();
    }

    [Test] public async Task G16_listing_printers_can_fail_or_hang_without_freezing_the_dialog()
    {
        var (a, _, _, _, _) = await Dialog(tweak: p => p.ListFails = new InvalidOperationException("spooler C:\\x"));
        Check.Equal(PrintDialogState.NoPrinters, a.State); Check.True(a.MessageIsError && !a.Message!.Contains("C:\\"));
        a.Dispose();

        var pdf = new FakePdf(); var h = (await pdf.OpenAsync("x", null)).Handle;
        var vm = new PrintViewModel(pdf, h, "d.pdf", 10, 1, new FakePrinters { HangList = true }, new FakeJobs()) { PrinterQueryTimeout = TimeSpan.FromMilliseconds(100), PreviewDelay = TimeSpan.Zero };
        await vm.InitializeAsync();
        Check.Equal(PrintDialogState.NoPrinters, vm.State); Check.True(vm.Message!.Contains("did not answer"));
        vm.Dispose();
    }

    [Test] public async Task G17_capability_failure_falls_back_to_basic_options_with_a_notice()
    {
        var (vm, _, _, _, _) = await Dialog(tweak: p => p.CapsFail = new InvalidOperationException("driver"));
        Check.True(vm.State == PrintDialogState.Ready && vm.CanPrint);
        Check.True(!vm.CanDuplex && !vm.CanColor); Check.True(vm.HasMessage && vm.Message!.Contains("basic options"));
        vm.Dispose();
    }

    [Test] public async Task G18_options_the_printer_does_not_support_are_not_offered_or_sent()
    {
        var mono = new PrinterCapabilities([PaperSize.A4], false, [DuplexMode.Off], false, 1, null, PaperSize.A4, true);
        var (vm, _, _, _, _) = await Dialog(tweak: p => p.Caps["Office"] = mono);
        Check.True(!vm.CanColor && !vm.CanDuplex && !vm.CanCollate); Check.Equal(1, vm.Papers.Count); Check.Equal(1, vm.MaxCopies);
        vm.Duplex = DuplexMode.LongEdge; vm.Color = PrintColorMode.Color;
        Check.Equal(DuplexMode.Off, vm.Settings.Duplex); Check.Equal(PrintColorMode.Grayscale, vm.Settings.Color);   // never sent
        vm.CopiesText = "2"; Check.True(vm.CopiesError is not null && !vm.CanPrint);
        vm.Dispose();
    }

    [Test] public async Task G19_switching_printer_resets_choices_the_new_printer_lacks()
    {
        var a5Only = new PrinterCapabilities([PaperSize.A5], true, [DuplexMode.Off, DuplexMode.LongEdge], true, 5, null, PaperSize.A5, true);
        var (vm, _, _, _, _) = await Dialog(tweak: p => p.Caps["Microsoft Print to PDF"] = a5Only);
        vm.Paper = PaperSize.Legal; vm.Duplex = DuplexMode.ShortEdge; vm.CopiesText = "50";
        vm.SelectedPrinter = vm.Printers.First(p => p.Name == "Microsoft Print to PDF");
        await WaitFor(() => vm.Papers.Count == 1, "capabilities loaded");
        Check.Equal("A5", vm.Paper.Name); Check.Equal(DuplexMode.Off, vm.Duplex); Check.Equal("5", vm.CopiesText);
        vm.Dispose();
    }

    // ------------------------------------------------------------------ dialog: validation

    [Test] public async Task G20_invalid_page_range_blocks_printing_and_says_why()
    {
        var (vm, _, _, _, _) = await Dialog(pages: 10);
        vm.Mode = PageSelectionMode.Range; vm.RangeText = "3-";
        Check.True(vm.CanPrint && vm.Selection.Pages.Count == 8);
        vm.RangeText = "99";
        Check.True(!vm.CanPrint && vm.PageRangeError!.Contains("10"));
        vm.RangeText = "2, 4-5";
        Check.True(vm.CanPrint && vm.Summary.Contains("3 pages"));
        vm.Mode = PageSelectionMode.Even; Check.True(vm.PageRangeError is null && vm.Selection.Pages.Count == 5);
        vm.Dispose();
    }

    [Test] public async Task G21_copies_must_be_a_whole_number_within_the_printer_limit()
    {
        var (vm, _, _, _, _) = await Dialog();
        foreach (var bad in new[] { "", "0", "-1", "abc", "1.5", "100", "1e2" }) { vm.CopiesText = bad; Check.True(vm.CopiesError is not null && !vm.CanPrint); }
        vm.CopiesText = "3"; Check.True(vm.CopiesError is null && vm.CanPrint && vm.Settings.Copies == 3 && vm.CanCollate);
        vm.CopiesText = "1"; Check.True(!vm.CanCollate);
        vm.Dispose();
    }

    [Test] public async Task G22_summary_counts_pages_copies_and_duplex_sheets()
    {
        var (vm, _, _, _, _) = await Dialog(pages: 10);
        Check.True(vm.Summary.Contains("10 pages") && vm.Summary.Contains("10 sheets"));
        vm.Duplex = DuplexMode.LongEdge; vm.CopiesText = "2";
        Check.True(vm.Summary.Contains("10 sheets"));            // 5 sheets x 2 copies
        vm.Mode = PageSelectionMode.Current; Check.True(vm.Summary.StartsWith("1 page,"));
        vm.Dispose();
    }

    // ------------------------------------------------------------------ dialog: preview

    [Test] public async Task G23_preview_shows_the_first_selected_page_and_follows_setting_changes()
    {
        var (vm, pdf, _, _, _) = await Dialog(pages: 10, current: 6);
        Check.True(vm.PreviewBitmap is not null && vm.PreviewPlacement is not null);
        Check.Equal(1, pdf.Snapshot().Last().Page);
        vm.Mode = PageSelectionMode.Current; await vm.PreviewIdle;
        Check.Equal(6, pdf.Snapshot().Last().Page);
        var before = vm.PreviewSheetWidth;
        vm.Orientation = PrintOrientation.Landscape; await vm.PreviewIdle;
        Check.True(vm.PreviewSheetWidth > vm.PreviewSheetHeight && vm.PreviewSheetWidth != before);
        vm.Paper = PaperSize.A3; await vm.PreviewIdle;
        Check.True(Math.Abs(vm.PreviewSheetWidth - 1190.55) < 0.01);
        vm.Scaling = PrintScaling.ActualSize; await vm.PreviewIdle;
        Check.Equal(1.0, vm.PreviewPlacement!.Value.Scale);
        vm.Dispose();
    }

    [Test] public async Task G24_preview_never_renders_more_than_one_page_per_change_and_not_at_all_for_invalid_input()
    {
        var (vm, pdf, _, _, _) = await Dialog(pages: 200);
        var start = pdf.RenderCount;
        Check.True(start <= 2);                                   // initial load: one preview (maybe a repeat after capabilities arrived), never all 200 pages
        vm.Mode = PageSelectionMode.Range; vm.RangeText = "garbage"; await vm.PreviewIdle;
        Check.True(vm.PreviewBitmap is null); Check.Equal(start, pdf.RenderCount);
        vm.RangeText = "150-160"; await vm.PreviewIdle;
        Check.Equal(150, pdf.Snapshot().Last().Page); Check.True(pdf.RenderCount <= start + 2);
        Check.True(pdf.Snapshot().All(r => r.Scale < 2));          // preview resolution, not print resolution
        vm.Dispose();
    }

    [Test] public async Task G25_a_slow_preview_that_is_out_of_date_is_dropped()
    {
        var (vm, pdf, _, _, _) = await Dialog(pages: 10);
        vm.PreviewDelay = TimeSpan.FromMilliseconds(150);
        vm.Mode = PageSelectionMode.Current;                      // starts a preview for page 1 (current=1)
        vm.Mode = PageSelectionMode.Range; vm.RangeText = "7";    // supersedes it before the delay ends
        await vm.PreviewIdle; await Task.Delay(300);
        Check.Equal(7, pdf.Snapshot().Last().Page);
        Check.True(pdf.Snapshot().Count(r => r.Page == 1) <= 2);   // the superseded request did not render
        Check.True(!vm.PreviewLoading);
        vm.Dispose();
    }

    [Test] public async Task G26_preview_errors_are_shown_in_words_and_do_not_block_the_dialog()
    {
        var (vm, pdf, _, _, _) = await Dialog(pages: 10);
        pdf.FailRender = PdfErrorCode.RenderTooLarge;
        vm.Scaling = PrintScaling.ActualSize; vm.Scaling = PrintScaling.Fit; await vm.PreviewIdle;
        Check.True(vm.PreviewError is not null && vm.PreviewBitmap is null && !vm.PreviewError.Contains("secret") && !vm.PreviewError.Contains("C:\\"));
        Check.True(vm.CanPrint);
        vm.Dispose();
    }

    [Test] public async Task G27_preview_navigation_steps_through_the_selected_pages()
    {
        var (vm, pdf, _, _, _) = await Dialog(pages: 10);
        vm.Mode = PageSelectionMode.Range; vm.RangeText = "2,5,9"; await vm.PreviewIdle;
        Check.Equal(3, vm.PreviewCount); Check.True(vm.PreviewLabel.Contains("Page 2"));
        vm.NextPreviewCommand.Execute(null); await vm.PreviewIdle; Check.Equal(5, pdf.Snapshot().Last().Page);
        vm.NextPreviewCommand.Execute(null); await vm.PreviewIdle; Check.Equal(9, pdf.Snapshot().Last().Page);
        Check.True(!vm.NextPreviewCommand.CanExecute(null));
        vm.RangeText = "2"; Check.Equal(0, vm.PreviewIndex);       // index never points past the new selection
        vm.Dispose();
    }

    // ------------------------------------------------------------------ job flow

    [Test] public async Task G28_printing_sends_exactly_the_selected_pages_one_at_a_time_and_closes_the_dialog()
    {
        var (vm, pdf, _, jobs, _) = await Dialog(pages: 10);
        vm.Mode = PageSelectionMode.Range; vm.RangeText = "2-4,8"; await vm.PreviewIdle;
        var closed = new List<bool>(); vm.CloseRequested += closed.Add;
        var before = pdf.RenderCount;
        await vm.PrintAsync();
        Check.Equal(PrintDialogState.Done, vm.State); Check.Equal(1, closed.Count); Check.True(closed[0]);
        Check.Equal(1, jobs.Requests.Count); Check.Equal(4, jobs.Requests[0].Source.Count); Check.Equal("doc.pdf", jobs.Requests[0].JobName);
        var printed = pdf.Snapshot().Skip(before).Select(r => r.Page).ToArray();
        Check.Equal("2,3,4,8", string.Join(",", printed));
        Check.True(pdf.Snapshot().Skip(before).All(r => r.Scale > 2));     // print resolution
        Check.Equal(4, vm.PagesTotal); vm.Dispose();
    }

    [Test] public async Task G29_the_driver_gets_copies_and_collation_when_it_supports_them()
    {
        var (vm, _, _, jobs, _) = await Dialog(pages: 5);
        vm.CopiesText = "3"; vm.Collate = true;
        await vm.PrintAsync();
        var r = jobs.Requests[0];
        Check.Equal(5, r.Source.Count); Check.Equal(3, r.SheetCopiesRequested); Check.True(r.Settings.Collate && r.Settings.Copies == 3);
        vm.Dispose();
    }

    [Test] public async Task G30_without_driver_copy_support_the_pages_are_repeated_in_software_in_the_right_order()
    {
        var soft = FakePrinters.Full with { DriverHandlesCopies = false };
        var (vm, pdf, _, jobs, _) = await Dialog(pages: 3, tweak: p => p.Caps["Office"] = soft);
        vm.CopiesText = "2"; vm.Collate = true; vm.Mode = PageSelectionMode.Range; vm.RangeText = "1-2"; await vm.PreviewIdle;
        var before = pdf.RenderCount;
        await vm.PrintAsync();
        Check.Equal(4, jobs.Requests[0].Source.Count); Check.Equal(1, jobs.Requests[0].SheetCopiesRequested);
        Check.Equal("1,2,1,2", string.Join(",", pdf.Snapshot().Skip(before).Select(r => r.Page)));
        vm.Dispose();
    }

    [Test] public async Task G31_settings_reach_the_job_exactly_as_chosen()
    {
        var (vm, _, _, jobs, _) = await Dialog();
        vm.Paper = PaperSize.Legal; vm.Orientation = PrintOrientation.Landscape; vm.Color = PrintColorMode.Grayscale; vm.Duplex = DuplexMode.ShortEdge;
        vm.Scaling = PrintScaling.ShrinkOversized; vm.Center = false;
        await vm.PrintAsync();
        var s = jobs.Requests[0].Settings;
        Check.Equal("Legal", s.Paper.Name); Check.Equal(PrintOrientation.Landscape, s.Orientation); Check.Equal(PrintColorMode.Grayscale, s.Color);
        Check.Equal(DuplexMode.ShortEdge, s.Duplex); Check.Equal(PrintScaling.ShrinkOversized, s.Scaling); Check.True(!s.Center); Check.Equal("Office", s.PrinterName);
        Check.True(jobs.Requests[0].Source.Landscape && jobs.Requests[0].Source.SheetWidthPoints > jobs.Requests[0].Source.SheetHeightPoints);
        vm.Dispose();
    }

    [Test] public async Task G32_cancelling_a_running_job_stops_pulling_pages_and_leaves_the_dialog_usable()
    {
        var (vm, pdf, _, jobs, _) = await Dialog(pages: 500, tweak: null);
        jobs.PullLimit = 3; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = pdf.RenderCount;
        var run = vm.PrintAsync();
        await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await WaitFor(() => vm.PagesDone == 3, $"progress reaches 3 (done={vm.PagesDone} total={vm.PagesTotal} state={vm.State})"); Check.True(vm.ProgressText.Contains("4 of 500"));
        Check.Equal(PrintDialogState.Printing, vm.State); Check.True(vm.IsPrinting && vm.CancelText == "Cancel printing");
        vm.CancelCommand.Execute(null);
        await run;
        Check.Equal(PrintDialogState.Ready, vm.State); Check.True(vm.Message!.Contains("cancelled")); Check.True(!vm.MessageIsError);
        Check.Equal(3, pdf.Snapshot().Skip(before).Count(r => r.Scale > 2));      // only the pages pulled before the cancel: a 500 page job did not render 500 pages
        Check.True(vm.CanPrint);
        vm.Dispose();
    }

    [Test] public async Task G33_the_job_service_can_report_cancel_failure_and_success_and_the_dialog_reacts()
    {
        var (vm, _, _, jobs, _) = await Dialog();
        jobs.Result = new PrintResult(PrintOutcome.Failed, "The printer is out of paper.");
        await vm.PrintAsync();
        Check.Equal(PrintDialogState.Failed, vm.State); Check.True(vm.MessageIsError && vm.Message == "The printer is out of paper."); Check.True(vm.CanPrint);   // can retry
        jobs.Result = new PrintResult(PrintOutcome.Cancelled);
        await vm.PrintAsync(); Check.Equal(PrintDialogState.Ready, vm.State);
        jobs.Result = null; await vm.PrintAsync(); Check.Equal(PrintDialogState.Done, vm.State);
        vm.Dispose();
    }

    [Test] public async Task G34_printer_exceptions_become_plain_messages_without_leaking_details()
    {
        var (vm, _, _, jobs, _) = await Dialog();
        jobs.Throw = new InvalidOperationException("RPC failure at \\\\server\\queue C:\\Users\\bob\\secret.pdf password=hunter2");
        await vm.PrintAsync();
        Check.Equal(PrintDialogState.Failed, vm.State);
        Check.True(!vm.Message!.Contains("hunter2") && !vm.Message.Contains("C:\\") && !vm.Message.Contains("server"));
        jobs.Throw = new PrintException("The printer is offline.");
        await vm.PrintAsync(); Check.Equal("The printer is offline.", vm.Message);
        vm.Dispose();
    }

    [Test] public async Task G35_a_worker_crash_while_preparing_pages_is_reported_and_nothing_hangs()
    {
        var (vm, pdf, _, _, _) = await Dialog(pages: 6);
        pdf.CrashOnPage = p => p == 3;
        vm.Mode = PageSelectionMode.Range; vm.RangeText = "1-6"; await vm.PreviewIdle;
        await vm.PrintAsync();
        Check.Equal(PrintDialogState.Failed, vm.State);
        Check.True(vm.Message!.Contains("PDF engine stopped") && vm.Message.Contains("Nothing was printed") || vm.Message.Contains("Printing failed"));
        Check.True(!vm.IsBusy);
        pdf.CrashOnPage = null; await vm.PrintAsync(); Check.Equal(PrintDialogState.Done, vm.State);      // a retry works once the engine is back
        vm.Dispose();
    }

    [Test] public async Task G36_a_document_that_closed_under_the_dialog_gives_a_clear_error()
    {
        var (vm, pdf, _, _, h) = await Dialog();
        await pdf.CloseAsync(h);
        await vm.PrintAsync();
        Check.Equal(PrintDialogState.Failed, vm.State); Check.True(vm.Message!.Contains("no longer open"));
        vm.Dispose();
    }

    [Test] public async Task G37_a_page_too_large_for_the_chosen_scaling_is_refused_in_words()
    {
        var (vm, _, _, jobs, _) = await Dialog(pages: 2, tweakPdf: p => p.Pages = [(200000, 200000), (612, 792)]);
        vm.Scaling = PrintScaling.ActualSize;
        await vm.PrintAsync();
        Check.Equal(PrintDialogState.Failed, vm.State); Check.True(vm.Message!.Contains("too large"));
        vm.Dispose();
    }

    [Test] public async Task G38_large_documents_are_planned_without_rendering_and_pulled_lazily()
    {
        var (vm, pdf, _, jobs, _) = await Dialog(pages: 20000);
        vm.Mode = PageSelectionMode.Range; vm.RangeText = "1-20000"; await vm.PreviewIdle;
        Check.Equal(20000, vm.Selection.Pages.Count); Check.True(vm.CanPrint);
        Check.True(pdf.RenderCount <= 3);                         // selecting 20,000 pages rendered at most the preview page
        jobs.PullLimit = 5; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = pdf.RenderCount;
        var run = vm.PrintAsync(); await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Check.Equal(5, pdf.RenderCount - before);                 // the job asks for pages as it goes
        vm.Cancel(); await run; vm.Dispose();
    }

    [Test] public async Task G39_the_page_source_renders_one_page_per_call_and_honours_cancellation_between_pages()
    {
        var pdf = new FakePdf(); var h = (await pdf.OpenAsync("x", null)).Handle;
        var src = await PdfPrintPageSource.CreateAsync(pdf, h, [3, 4], new PrintSettings(), FakePrinters.Full);
        Check.Equal(2, src.Count);
        var p = src.GetPage(1, CancellationToken.None); Check.Equal(4, pdf.Snapshot().Last().Page); Check.Equal(1, pdf.RenderCount);
        using var cts = new CancellationTokenSource(); cts.Cancel();
        var cancelled = false;
        try { src.GetPage(0, cts.Token); } catch (OperationCanceledException) { cancelled = true; }
        Check.True(cancelled); Check.Equal(1, pdf.RenderCount);                        // cancelled before asking the worker
        var bad = false; try { src.GetPage(5, CancellationToken.None); } catch (PrintException) { bad = true; }
        Check.True(bad);
        var empty = false; try { await PdfPrintPageSource.CreateAsync(pdf, h, [], new PrintSettings(), FakePrinters.Full); } catch (PrintException) { empty = true; }
        Check.True(empty);
        Check.True(p.Placement.Width > 0);
    }

    [Test] public async Task G40_disposing_the_dialog_cancels_work_and_releases_the_preview_bitmap()
    {
        var (vm, pdf, _, jobs, _) = await Dialog(pages: 100);
        jobs.PullLimit = 1; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = vm.PrintAsync(); await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.Dispose();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        Check.True(vm.PreviewBitmap is null);
        var count = pdf.RenderCount; await Task.Delay(100); Check.Equal(count, pdf.RenderCount);   // nothing keeps rendering after the dialog is gone
        vm.Dispose();                                                                              // second dispose is harmless
    }


    // ------------------------------------------------------------------ progress and cancellation (Windows failure of G32 — see docs/PHASE2G_G32_FIX_REPORT.md)

    /// <summary>Queues UI updates instead of running them, like a dispatcher whose thread is busy. The test decides when (and in what order) they run.</summary>
    private sealed class QueueDispatcher : IUiDispatcher
    {
        public readonly Queue<Action> Pending = new();
        public void Post(Action action) { lock (Pending) Pending.Enqueue(action); }
        public int Count { get { lock (Pending) return Pending.Count; } }
        public void RunAll() { while (true) { Action a; lock (Pending) { if (Pending.Count == 0) return; a = Pending.Dequeue(); } a(); } }
    }

    private static async Task<(PrintViewModel Vm, FakePdf Pdf, FakeJobs Jobs)> Dialog2(int pages, IUiDispatcher? ui = null)
    {
        var pdf = new FakePdf { Pages = Enumerable.Repeat((612.0, 792.0), pages).ToList() };
        var h = (await pdf.OpenAsync("x.pdf", null)).Handle;
        var jobs = new FakeJobs();
        var vm = new PrintViewModel(pdf, h, "doc.pdf", pages, 1, new FakePrinters(), jobs, ui) { PreviewDelay = TimeSpan.Zero, PrinterQueryTimeout = TimeSpan.FromSeconds(5) };
        await vm.InitializeAsync(); await vm.PreviewIdle;
        return (vm, pdf, jobs);
    }

    private static int PrintRenders(FakePdf pdf, int before) => pdf.Snapshot().Skip(before).Count(r => r.Scale > 2);

    [Test] public async Task G48_progress_is_recorded_on_the_job_thread_and_applied_to_the_ui_property_only_through_the_dispatcher_in_order()
    {
        var ui = new QueueDispatcher();
        var (vm, pdf, jobs) = await Dialog2(50, ui);
        jobs.PullLimit = 4; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = vm.PrintAsync();
        await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Check.Equal(0, vm.PagesDone);                         // the UI property is untouched by the job thread
        Check.Equal(1, ui.Count);                             // four reports were coalesced into one queued update
        ui.RunAll();
        Check.Equal(4, vm.PagesDone);
        vm.Cancel(); await run; vm.Dispose();
    }

    [Test] public async Task G49_progress_does_not_depend_on_the_thread_pool_or_on_a_synchronization_context()
    {
        var (vm, pdf, jobs) = await Dialog2(500);             // inline dispatcher: no context, as on Linux or in a plain test
        jobs.DedicatedThread = true; jobs.PullLimit = 3; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new ManualResetEventSlim();
        var blockers = Enumerable.Range(0, Environment.ProcessorCount * 2 + 8).Select(_ => Task.Run(() => release.Wait())).ToArray();   // keep the pool busy
        try
        {
            var run = vm.PrintAsync();
            var until = DateTime.UtcNow.AddSeconds(5);
            while (vm.PagesDone < 3 && DateTime.UtcNow < until) Thread.Sleep(5);                   // synchronous wait: nothing here needs the pool
            Check.Equal(3, vm.PagesDone);
            vm.Cancel();
            release.Set();
            await run.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { release.Set(); }
        await Task.WhenAll(blockers);
        Check.Equal(PrintDialogState.Ready, vm.State); vm.Dispose();
    }

    [Test] public async Task G50_progress_is_monotonic_and_complete_on_a_normal_job()
    {
        var (vm, pdf, jobs) = await Dialog2(40);
        var seen = new List<int>(); vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(PrintViewModel.PagesDone)) seen.Add(vm.PagesDone); };
        await vm.PrintAsync();
        Check.Equal(PrintDialogState.Done, vm.State);
        Check.True(seen.Count > 0 && seen.Zip(seen.Skip(1)).All(p => p.Second >= p.First));
        Check.Equal(40, vm.PagesDone); Check.Equal(40, jobs.Pulled.Count);
        vm.Dispose();
    }

    [Test] public async Task G51_out_of_order_progress_reports_never_move_the_value_backwards()
    {
        var ui = new QueueDispatcher();
        var (vm, pdf, jobs) = await Dialog2(10, ui);
        jobs.PullLimit = 6; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = vm.PrintAsync(); await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        ui.RunAll(); Check.Equal(6, vm.PagesDone);
        var sink = typeof(PrintViewModel).GetMethod("OnReported", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        foreach (var late in new[] { 2, 5, 1 }) sink.Invoke(vm, [late]);                           // stale reports arriving late
        ui.RunAll(); Check.Equal(6, vm.PagesDone);
        vm.Cancel(); await run; vm.Dispose();
    }

    [Test] public async Task G52_cancel_after_the_first_page_requests_no_more_pages()
    {
        var (vm, pdf, jobs) = await Dialog2(200);
        jobs.PullLimit = 1; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = pdf.RenderCount;
        var run = vm.PrintAsync(); await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.CancelCommand.Execute(null); await run.WaitAsync(TimeSpan.FromSeconds(10));
        Check.Equal(1, PrintRenders(pdf, before)); Check.Equal(PrintDialogState.Ready, vm.State); Check.True(vm.CanPrint);
        await Task.Delay(100); Check.Equal(1, PrintRenders(pdf, before));                         // and nothing arrives later
        vm.Dispose();
    }

    [Test] public async Task G53_cancel_after_several_pages_requests_no_more_pages()
    {
        var (vm, pdf, jobs) = await Dialog2(200);
        jobs.PullLimit = 7; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = pdf.RenderCount;
        var run = vm.PrintAsync(); await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
        vm.Cancel(); await run.WaitAsync(TimeSpan.FromSeconds(10));
        Check.Equal(7, PrintRenders(pdf, before)); Check.Equal(7, vm.PagesDone);
        await Task.Delay(100); Check.Equal(7, PrintRenders(pdf, before));
        vm.Dispose();
    }

    [Test] public async Task G54_cancel_during_a_slow_page_lets_that_page_finish_asks_for_no_further_page_and_leaves_the_dialog_usable()
    {
        var (vm, pdf, jobs) = await Dialog2(100);
        var entered = new ManualResetEventSlim(); var proceed = new ManualResetEventSlim();
        pdf.RenderHook = page => { if (page == 3) { entered.Set(); proceed.Wait(TimeSpan.FromSeconds(10)); } };
        jobs.DedicatedThread = true;
        var before = pdf.RenderCount;
        var run = vm.PrintAsync();
        Check.True(entered.Wait(TimeSpan.FromSeconds(10)));                                       // job thread is inside the render of page 3
        vm.Cancel();                                                                               // must not block on the busy job thread
        Check.True(vm.Message == "Cancelling…" && vm.State == PrintDialogState.Printing);
        proceed.Set();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        Check.Equal(3, PrintRenders(pdf, before));                                                 // page 3 finished; page 4 was never requested
        Check.Equal(PrintDialogState.Ready, vm.State); Check.True(vm.CanPrint && !vm.IsBusy);
        pdf.RenderHook = null; jobs.DedicatedThread = false;
        await vm.PrintAsync();                                                                     // the dialog works again
        Check.Equal(PrintDialogState.Done, vm.State);
        vm.Dispose();
    }

    [Test] public async Task G55_the_g32_scenario_is_stable_when_repeated()
    {
        for (var round = 0; round < 40; round++)
        {
            var (vm, pdf, jobs) = await Dialog2(500);
            jobs.PullLimit = 3; jobs.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var before = pdf.RenderCount;
            var run = vm.PrintAsync(); await jobs.Gate.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await WaitFor(() => vm.PagesDone == 3, $"round {round}: progress reaches 3 (done={vm.PagesDone})");
            vm.Cancel(); await run.WaitAsync(TimeSpan.FromSeconds(10));
            Check.Equal(3, PrintRenders(pdf, before)); Check.Equal(PrintDialogState.Ready, vm.State);
            vm.Dispose();
        }
    }

    // ------------------------------------------------------------------ MainViewModel integration: tabs, encrypted PDFs

    private static (Session S, FakePdf Pdf, FakeHost Host, FakeJobs Jobs) Wire(TempFolder temp, Action<FakePdf>? tweak = null)
    {
        var pdf = new FakePdf(); tweak?.Invoke(pdf);
        var s = new Session(Path.Combine(temp.Root, "data"), null, pdf);
        var host = new FakeHost(); var jobs = new FakeJobs();
        s.Main.ConfigurePrinting(new PrintingServices(new FakePrinters(), jobs, host));
        return (s, pdf, host, jobs);
    }

    [Test] public async Task G41_print_is_disabled_without_services_or_a_ready_document()
    {
        using var temp = new TempFolder();
        var pdf = new FakePdf();
        var s = new Session(Path.Combine(temp.Root, "data"), null, pdf);
        await s.Started;
        Check.True(!s.Main.PrintCommand.CanExecute(null));                              // nothing open
        await s.Main.OpenPathsAsync([temp.File("a.pdf")]);
        await WaitFor(() => s.Main.SelectedTab?.Viewer?.IsReady == true, "viewer ready");
        Check.True(!s.Main.PrintCommand.CanExecute(null) && !s.Main.PrintingAvailable);  // no printing services: disabled, never a button that does nothing
        s.Main.ConfigurePrinting(new PrintingServices(new FakePrinters(), new FakeJobs(), new FakeHost()));
        Check.True(s.Main.PrintCommand.CanExecute(null));
    }

    [Test] public async Task G42_print_is_disabled_while_a_document_needs_a_password_and_enabled_after_it_is_entered()
    {
        using var temp = new TempFolder();
        var (s, pdf, host, jobs) = Wire(temp, p => p.RequiredPassword = "s3cret-pw");
        await s.Started;
        await s.Main.OpenPathsAsync([temp.File("locked.pdf")]);
        var viewer = s.Main.SelectedTab!.Viewer!;
        await WaitFor(() => viewer.NeedsPassword, "password prompt");
        Check.True(!s.Main.PrintCommand.CanExecute(null));
        viewer.SubmitPasswordCommand.Execute("s3cret-pw");
        await WaitFor(() => viewer.IsReady, "unlocked");
        Check.True(s.Main.PrintCommand.CanExecute(null));
        host.Behaviour = async d => { await d.InitializeAsync(); await d.PrintAsync(); return d.State == PrintDialogState.Done; };
        await s.Main.PrintSelectedAsync();
        Check.Equal(1, jobs.Requests.Count);
        // The password appears nowhere a user or a log could see it.
        Check.True(s.Log.Errors.All(e => !e.Contains("s3cret-pw")));
        Check.True(s.Main.Notification is null || !s.Main.Notification.Contains("s3cret-pw"));
        Check.True(jobs.Requests[0].JobName == "locked.pdf" && !jobs.Requests[0].JobName.Contains("s3cret"));
    }

    [Test] public async Task G43_each_tab_prints_its_own_document_and_only_one_dialog_opens_at_a_time()
    {
        using var temp = new TempFolder();
        var (s, pdf, host, jobs) = Wire(temp);
        await s.Started;
        await s.Main.OpenPathsAsync([temp.File("a.pdf"), temp.File("b.pdf")]);
        await WaitFor(() => s.Main.Tabs.All(t => t.Viewer?.IsReady == true), "both ready");
        var handles = s.Main.Tabs.Select(t => t.Viewer!.Handle!.Value.DocumentId).ToArray();
        Check.True(handles[0] != handles[1]);

        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Behaviour = d => gate.Task;
        s.Main.Tabs[0].SelectCommand.Execute(null);
        var first = s.Main.PrintSelectedAsync();
        await WaitFor(() => host.Dialog is not null, "dialog shown");
        Check.Equal("a.pdf", host.Dialog!.Title.Replace("Print ", ""));
        Check.True(!s.Main.PrintCommand.CanExecute(null));          // a second Ctrl+P while a dialog is open does nothing
        await s.Main.PrintSelectedAsync();                          // returns at once, no second dialog
        gate.SetResult(false); await first;
        Check.True(s.Main.PrintCommand.CanExecute(null));

        host.Dialog = null; host.Behaviour = d => Task.FromResult(false);
        s.Main.Tabs[1].SelectCommand.Execute(null);
        await s.Main.PrintSelectedAsync();
        Check.Equal("b.pdf", host.Dialog!.Title.Replace("Print ", ""));
    }

    [Test] public async Task G44_a_submitted_job_is_confirmed_a_cancelled_dialog_is_silent_and_a_host_failure_is_survived()
    {
        using var temp = new TempFolder();
        var (s, pdf, host, jobs) = Wire(temp);
        await s.Started;
        await s.Main.OpenPathsAsync([temp.File("a.pdf")]);
        await WaitFor(() => s.Main.SelectedTab?.Viewer?.IsReady == true, "ready");
        host.Behaviour = d => Task.FromResult(false);
        await s.Main.PrintSelectedAsync(); Check.True(s.Main.Notification is null);
        host.Behaviour = d => Task.FromResult(true);
        await s.Main.PrintSelectedAsync(); Check.True(s.Main.Notification!.Contains("a.pdf"));
        host.Behaviour = d => throw new InvalidOperationException("window failed");
        await s.Main.PrintSelectedAsync();
        Check.True(s.Main.Notification!.Contains("could not be started")); Check.True(s.Log.Errors.Count >= 1);
        Check.True(s.Main.PrintCommand.CanExecute(null));          // still usable afterwards
    }

    [Test] public async Task G45_the_dialog_starts_on_the_viewers_current_page()
    {
        using var temp = new TempFolder();
        var (s, pdf, host, jobs) = Wire(temp);
        await s.Started;
        await s.Main.OpenPathsAsync([temp.File("a.pdf")]);
        var viewer = s.Main.SelectedTab!.Viewer!;
        await WaitFor(() => viewer.IsReady, "ready");
        viewer.GoToPage(4);
        await WaitFor(() => viewer.CurrentPage == 4, "page 4");
        host.Behaviour = d => { d.Mode = PageSelectionMode.Current; return Task.FromResult(false); };
        await s.Main.PrintSelectedAsync();
        Check.Equal(4, host.Dialog!.CurrentPageNumber); Check.Equal(4, host.Dialog.Selection.Pages[0]);
    }

    // ------------------------------------------------------------------ architecture guards

    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    [Test] public void G46_the_printing_logic_has_no_ui_no_pdfium_no_temp_files_and_no_password_handling()
    {
        var folder = Path.Combine(SourceRoot(), "src", "PocketPDF.Presentation", "Printing");
        foreach (var file in Directory.GetFiles(folder, "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (var banned in new[] { "System.Windows", "System.Printing", "PocketPDF.Pdf.Pdfium", "PdfiumNative", "GetTempPath", "GetTempFileName", "File.Write", "PasswordInput", "SubmitPassword", "OpenAsync(" })
                Check.True(!text.Contains(banned), $"{Path.GetFileName(file)} contains '{banned}'");
        }
    }

    [Test] public void G47_the_windows_printing_files_exist_and_never_write_document_contents_to_disk()
    {
        var app = Path.Combine(SourceRoot(), "src", "PocketPDF.App", "Printing");
        Check.True(Directory.Exists(app));
        foreach (var file in Directory.GetFiles(app, "*.cs"))
        {
            var text = File.ReadAllText(file);
            foreach (var banned in new[] { "GetTempPath", "GetTempFileName", "File.WriteAll", "new FileStream", "XpsDocument", "Process.Start", "Pdfium" })
                Check.True(!text.Contains(banned), $"{Path.GetFileName(file)} contains '{banned}'");
            Check.True(text.Contains("namespace PocketPDF.Desktop"), Path.GetFileName(file));
        }
    }
}
