using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
namespace S2Spike;

internal static class Probe
{
    public static void Run(string existing, string extra, string outDir)
    {
        string E(string n) => Path.Combine(existing, n);
        string X(string n) => Path.Combine(extra, n);
        PdfDocument Open(string path, string? pw = null) => PdfDocument.Open(File.ReadAllBytes(path), pw);
        var all = Directory.GetFiles(existing, "*.pdf").Concat(Directory.GetFiles(extra, "*.pdf")).Order().ToList();
        string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
        var before = all.ToDictionary(p => p, Hash);

        Report.Section("Binding");
        var handle = NativeLibrary.Load(Native.LibraryPath);
        var missing = Native.ImportNames.Where(n => !NativeLibrary.TryGetExport(handle, n, out _)).ToList();
        Report.Check($"all {Native.ImportNames.Count} imported functions exist in the library", missing.Count == 0 && Native.ImportNames.Count > 30, string.Join(",", missing));

        Report.Section("Open, page count, size (existing repository fixtures)");
        foreach (var (file, pages) in new[] { ("one-page.pdf", 1), ("multi-page.pdf", 25), ("text.pdf", 3), ("images.pdf", 2), ("large.pdf", 6) })
            Report.Try($"{file}: opens with {pages} pages, all A4", () =>
            {
                using var d = Open(E(file));
                var a4 = Enumerable.Range(0, d.PageCount).All(i => { var s = d.PageSize(i); return Math.Abs(s.Width - 595.276) < 0.5 && Math.Abs(s.Height - 841.89) < 0.5; });
                return (d.PageCount == pages && a4, $"pages={d.PageCount}");
            });

        Report.Section("Rendering");
        foreach (var file in new[] { "one-page.pdf", "text.pdf", "images.pdf", "large.pdf" })
            Report.Try($"{file} page 1 renders non-blank at 72 DPI", () =>
            {
                using var d = Open(E(file));
                var (px, w, h) = d.Render(0, 1.0);
                var ink = Enumerable.Range(0, w * h).Count(i => px[i * 4] < 250 || px[i * 4 + 1] < 250 || px[i * 4 + 2] < 250);
                Png.Save(Path.Combine(outDir, Path.GetFileNameWithoutExtension(file) + "-p1.png"), px, w, h);
                return (w == 595 && h == 842 && ink > 50, $"{w}x{h}, non-white pixels={ink}");
            });
        Report.Try("multi-page.pdf: every page renders and neighbouring pages differ", () =>
        {
            using var d = Open(E("multi-page.pdf"));
            var hashes = Enumerable.Range(0, d.PageCount).Select(i => Convert.ToHexString(SHA256.HashData(d.Render(i, 1.0).Pixels))).ToList();
            return (hashes.Count == 25 && hashes.Distinct().Count() == 25, $"{hashes.Distinct().Count()} distinct images");
        });
        Report.Try("higher scale gives proportionally larger bitmap", () =>
        {
            using var d = Open(E("one-page.pdf"));
            var (_, w, h) = d.Render(0, 3.0);
            return (w == 1786 && h == 2526, $"{w}x{h}");
        });

        Report.Section("Rotation and geometry");
        Report.Try("page /Rotate 0,90,180,270: reported rotation, displayed size and marker corner", () =>
        {
            using var d = Open(X("geometry.pdf"));
            var expectedCorner = new[] { "TL", "TR", "BR", "BL" };
            var notes = new List<string>(); var ok = true;
            for (var i = 0; i < 4; i++)
            {
                var rotation = d.WithPage(i, Native.FPDFPage_GetRotation);
                var (px, w, h) = d.Render(i, 1.0);
                Png.Save(Path.Combine(outDir, $"rotate-{i * 90}.png"), px, w, h);
                var corner = RedCorner(px, w, h);
                var size = i % 2 == 0 ? (w == 200 && h == 400) : (w == 400 && h == 200);
                ok &= rotation == i && size && corner == expectedCorner[i];
                notes.Add($"{i * 90}: rot={rotation} {w}x{h} marker={corner}");
            }
            return (ok, string.Join("; ", notes));
        });
        Report.Try("temporary view rotation 0..3 moves the marker clockwise", () =>
        {
            using var d = Open(X("geometry.pdf"));
            var corners = Enumerable.Range(0, 4).Select(q => { var (px, w, h) = d.Render(0, 1.0, q); return $"{w}x{h}:{RedCorner(px, w, h)}"; }).ToList();
            var unchanged = d.WithPage(0, Native.FPDFPage_GetRotation) == 0;
            return (string.Join(' ', corners) == "200x400:TL 400x200:TR 200x400:BR 400x200:BL" && unchanged, string.Join(' ', corners));
        });
        Report.Try("different page size is reported", () => { using var d = Open(X("geometry.pdf")); var s = d.PageSize(4); return (s == (600f, 200f), $"{s}"); });
        Report.Try("14400x14400 pt page: oversized render is refused before allocation; small scale works", () =>
        {
            using var d = Open(X("geometry.pdf"));
            var refused = false;
            try { d.Render(5, 2.0); } catch (PdfException e) { refused = e.Message.StartsWith("refused"); }
            var (_, w, h) = d.Render(5, 0.05);
            return (refused && w == 720 && h == 720, $"refused={refused}, small={w}x{h}");
        });

        Report.Section("Text, boxes, search");
        Report.Try("one-page.pdf text and character boxes", () =>
        {
            using var d = Open(E("one-page.pdf"));
            var text = d.Text(0); var (pw, ph) = d.PageSize(0);
            var boxes = d.WithText(0, t => Enumerable.Range(0, Native.FPDFText_CountChars(t))
                .Select(i => Native.FPDFText_GetCharBox(t, i, out var l, out var r, out var b, out var top) != 0 && l >= 0 && r <= pw && b >= 0 && top <= ph && r >= l && top >= b).ToList());
            return (text.Trim().Length > 10 && boxes.Count > 0 && boxes.All(x => x), $"{boxes.Count} chars, all boxes inside the page; text=\"{text.Trim()}\"");
        });
        Report.Try("text-500.pdf: page 437 contains its own marker only", () =>
        {
            using var d = Open(X("text-500.pdf"));
            var t = d.Text(436);
            return (d.PageCount == 500 && t.Contains("PageMarker-0437") && !t.Contains("PageMarker-0436"), $"pages={d.PageCount}, chars={t.Length}");
        });
        Report.Try("native find: case-insensitive and case-sensitive counts, with highlight rectangles", () =>
        {
            using var d = Open(X("text-500.pdf"));
            int Count(string term, uint flags) => d.WithText(0, t =>
            {
                var wide = Marshal.StringToHGlobalUni(term);
                var s = Native.FPDFText_FindStart(t, wide, new CULong(flags), 0);
                try
                {
                    var n = 0;
                    while (Native.FPDFText_FindNext(s) != 0)
                    {
                        var rects = Native.FPDFText_CountRects(t, Native.FPDFText_GetSchResultIndex(s), Native.FPDFText_GetSchCount(s));
                        if (rects < 1 || Native.FPDFText_GetRect(t, 0, out var l, out var top, out var r, out var b) == 0 || r <= l || top <= b) return -1;
                        n++;
                    }
                    return n;
                }
                finally { Native.FPDFText_FindClose(s); Marshal.FreeHGlobal(wide); }
            });
            int insensitive = Count("QUICK BROWN", 0), sensitive = Count("QUICK BROWN", 1), word = Count("qui", 2), part = Count("qui", 0);
            return (insensitive == 55 && sensitive == 0 && word == 0 && part == 55, $"ignore-case={insensitive}, case={sensitive}, whole-word 'qui'={word}, partial 'qui'={part}");
        });
        Report.Try("image-only and scanned pages yield no text", () =>
        {
            using var a = Open(E("images.pdf")); using var b = Open(X("scanned.pdf"));
            var total = Enumerable.Range(0, a.PageCount).Sum(i => a.Text(i).Trim().Length) + b.Text(0).Trim().Length;
            var (px, w, h) = b.Render(0, 1.0); Png.Save(Path.Combine(outDir, "scanned-p1.png"), px, w, h);
            return (total == 0 && px.Where((_, i) => i % 4 == 0).Count(v => v < 128) > 500, $"characters={total}, scanned page renders with ink");
        });

        Report.Section("Metadata and outline");
        Report.Try("Unicode metadata", () => { using var d = Open(X("outline.pdf")); var t = d.Meta("Title"); return (t == "Outline test – Ünïcode 日本" && d.Meta("Author") == "PocketPDF fixtures", t); });
        Report.Try("two-level outline with destinations", () =>
        {
            using var d = Open(X("outline.pdf"));
            var s = string.Join(" | ", d.Outline().Select(o => $"{o.Depth}:{o.Title}>{o.Page}"));
            return (s == "0:Chapter 1>0 | 1:Section 1.1 – café>1 | 1:Section 1.2>2 | 0:Chapter 2 日本>4", s);
        });
        Report.Try("document without outline gives an empty list", () => { using var d = Open(E("one-page.pdf")); return (d.Outline().Count == 0, ""); });

        Report.Section("Passwords and damaged input");
        uint ErrorOf(byte[] bytes, string? pw = null) { try { using var d = PdfDocument.Open(bytes, pw); return 0; } catch (PdfException e) { return e.Code; } }
        var locked = File.ReadAllBytes(E("password-protected.pdf"));
        Report.Try("encrypted: no password -> error 4", () => { var c = ErrorOf(locked); return (c == 4, $"code={c}"); });
        Report.Try("encrypted: wrong password -> error 4", () => { var c = ErrorOf(locked, "wrong"); return (c == 4, $"code={c}"); });
        Report.Try("encrypted: retry with correct password opens and renders", () => { using var d = PdfDocument.Open(locked, "pocketpdf-test"); var r = d.Render(0, 1.0); return (d.PageCount >= 1 && r.Width > 0, $"pages={d.PageCount}"); });
        foreach (var file in new[] { "corrupted-header.pdf", "renamed-image.pdf" })
            Report.Try($"{file} is rejected with a format error", () => { var c = ErrorOf(File.ReadAllBytes(E(file))); return (c == 3, $"code={c}"); });
        Report.Try("corrupted-truncated.pdf: no crash; behaviour recorded", () =>
        {
            try { using var d = Open(E("corrupted-truncated.pdf")); return (true, $"PDFium ACCEPTED it after internal recovery, pages={d.PageCount}, page-1 chars={(d.PageCount > 0 ? d.Text(0).Length : 0)}"); }
            catch (PdfException e) { return (true, $"rejected, code={e.Code}"); }
        });
        Report.Try("empty input is rejected", () => { var c = ErrorOf([]); return (c != 0, $"code={c}"); });
        Report.Try("200 mutated inputs (truncations and byte flips of two fixtures): no crash", () =>
        {
            var random = new Random(1234); int opened = 0, rejected = 0, pageErrors = 0;
            var seeds = new[] { File.ReadAllBytes(E("multi-page.pdf")), File.ReadAllBytes(X("outline.pdf")) };
            for (var i = 0; i < 200; i++)
            {
                var bytes = seeds[i % 2].ToArray();
                if (i % 4 < 2) bytes = bytes[..random.Next(1, bytes.Length)];
                else for (var k = 0; k < 20; k++) bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
                try { using var d = PdfDocument.Open(bytes); opened++; if (d.PageCount > 0) { d.Render(0, 0.25); d.Text(0); d.Outline(100); } }
                catch (PdfException e) { if (e.Code == 3 || e.Code == 4 || e.Code == 5) rejected++; else pageErrors++; }
            }
            return (opened + rejected + pageErrors >= 200, $"opened={opened}, rejected={rejected}, later errors={pageErrors} (smoke test, not fuzzing)");
        });

        Report.Section("Ownership and memory");
        Report.Try("double dispose is safe and use after dispose throws a managed exception", () =>
        {
            var d = Open(E("one-page.pdf")); d.Dispose(); d.Dispose();
            try { _ = d.PageCount; return (false, "no exception"); } catch (ObjectDisposedException) { return (true, ""); }
        });
        Report.Try("600 open/render/text/close cycles: no handle leak, bounded memory growth", () =>
        {
            var bytes = File.ReadAllBytes(E("images.pdf"));
            long Cycle(int n) { for (var i = 0; i < n; i++) { using var d = PdfDocument.Open(bytes); d.Render(0, 1.0); d.Text(0); } GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); var p = Process.GetCurrentProcess(); p.Refresh(); return p.WorkingSet64; }
            var a = Cycle(200); var b = Cycle(200); var c = Cycle(200);
            const double mb = 1024 * 1024;
            return (PdfDocument.LiveDocuments == 0 && PdfDocument.LivePages == 0 && c - a < 60 * mb, $"working set after 200/400/600 cycles: {a / mb:0}/{b / mb:0}/{c / mb:0} MB");
        });
        Report.Try("render all 500 pages one at a time at 100%: memory stays bounded", () =>
        {
            using var d = Open(X("text-500.pdf"));
            const double mb = 1024 * 1024; long peak = 0; var p = Process.GetCurrentProcess(); p.Refresh(); var start = p.WorkingSet64; var w = Stopwatch.StartNew();
            for (var i = 0; i < 500; i++) { d.Render(i, 96.0 / 72); if (i % 25 == 24) { p.Refresh(); peak = Math.Max(peak, p.WorkingSet64); } }
            return (peak < 600 * mb, $"start {start / mb:0} MB, sampled peak {peak / mb:0} MB, total {w.Elapsed.TotalSeconds:0.0} s ({w.Elapsed.TotalMilliseconds / 500:0.0} ms/page)");
        });

        Report.Section("Timings (in-process, warm)");
        foreach (var (label, path) in new[] { ("one-page", E("one-page.pdf")), ("text", E("text.pdf")), ("images", E("images.pdf")), ("large 7 MB images", E("large.pdf")), ("500-page text", X("text-500.pdf")) })
        {
            var bytes = File.ReadAllBytes(path);
            Report.Time($"{label}: open+close (bytes already in memory)", () => PdfDocument.Open(bytes).Dispose());
            using var d = PdfDocument.Open(bytes);
            Report.Time($"{label}: render page 1 at 96 DPI", () => d.Render(0, 96.0 / 72));
            Report.Time($"{label}: render page 1 at 192 DPI", () => d.Render(0, 192.0 / 72));
            Report.Time($"{label}: extract text of page 1", () => d.Text(0));
        }
        { using var d = Open(X("text-500.pdf")); Report.Time("500-page text: extract text of ALL pages", () => { for (var i = 0; i < 500; i++) d.Text(i); }, 3); }

        Report.Section("Source preservation");
        var changed = all.Where(p => Hash(p) != before[p]).ToList();
        Report.Check($"SHA-256 of all {all.Count} fixture files unchanged", changed.Count == 0 && all.Count >= 14, string.Join(",", changed.Select(Path.GetFileName)));
    }

    private static string RedCorner(byte[] px, int w, int h)
    {
        bool Red(int x, int y) { var p = (y * w + x) * 4; return px[p + 2] > 200 && px[p + 1] < 60 && px[p] < 60; }
        var found = new[] { ("TL", 20, 20), ("TR", w - 21, 20), ("BR", w - 21, h - 21), ("BL", 20, h - 21) }.Where(c => Red(c.Item2, c.Item3)).Select(c => c.Item1);
        return string.Join("+", found);
    }
}
