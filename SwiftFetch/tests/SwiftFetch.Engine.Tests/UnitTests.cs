using System.Diagnostics;
using System.Net;
using System.Text;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Errors;
using SwiftFetch.Engine.Http;
using SwiftFetch.Engine.Model;
using SwiftFetch.Engine.Speed;

namespace SwiftFetch.Engine.Tests;

public class FileNameTests
{
    [Fact] public void Sanitize_replaces_reserved_characters()
        => Assert.Equal("a_b_c_d_e_f_g_h_i_j.txt", FileNames.Sanitize("a<b>c:d\"e/f\\g|h?i*j.txt"));

    [Fact] public void Sanitize_handles_windows_device_names_and_trailing_dots()
    {
        Assert.Equal("_CON.txt", FileNames.Sanitize("CON.txt"));
        Assert.Equal("_nul", FileNames.Sanitize("nul"));
        Assert.Equal("_com1.bin", FileNames.Sanitize("com1.bin"));
        Assert.Equal("name", FileNames.Sanitize("name. . "));
        Assert.Equal("download", FileNames.Sanitize(""));
        Assert.Equal("download", FileNames.Sanitize("  ..  "));
    }

    [Fact] public void Sanitize_keeps_unicode()
        => Assert.Equal("日本語ファイル €.zip", FileNames.Sanitize("日本語ファイル €.zip"));

    [Fact] public void Sanitize_truncates_long_names_keeping_extension_and_valid_utf16()
    {
        var s = FileNames.Sanitize(new string('a', 500) + ".mp4");
        Assert.True(s.Length <= FileNames.MaxNameLength); Assert.True(s.EndsWith(".mp4"));
        var emoji = FileNames.Sanitize(string.Concat(Enumerable.Repeat("😀", 150)) + ".txt");
        Assert.True(emoji.Length <= FileNames.MaxNameLength);
        Assert.Equal(emoji, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(emoji)), "name must round-trip through UTF-8 (no cut surrogate pairs)");
        Assert.True(emoji.EndsWith(".txt"));
    }

    [Fact] public void ContentDisposition_variants()
    {
        Assert.Equal("report 2024.pdf", FileNames.ParseContentDisposition("attachment; filename=\"report 2024.pdf\""));
        Assert.Equal("plain.bin", FileNames.ParseContentDisposition("attachment; filename=plain.bin"));
        Assert.Equal("€ rates.txt", FileNames.ParseContentDisposition("attachment; filename*=UTF-8''%E2%82%AC%20rates.txt"));
        Assert.Equal("€ rates.txt", FileNames.ParseContentDisposition("attachment; filename=\"fallback.txt\"; filename*=UTF-8''%E2%82%AC%20rates.txt"), "filename* wins");
        Assert.Equal("passwd", FileNames.ParseContentDisposition("attachment; filename=\"../../etc/passwd\""));
        Assert.Equal("日本語", FileNames.ParseContentDisposition("attachment; filename=\"=?UTF-8?B?5pel5pys6Kqe?=\""));
        Assert.Null(FileNames.ParseContentDisposition("inline"));
        Assert.Null(FileNames.ParseContentDisposition(null));
    }

    [Fact] public void FromUri_decodes_and_ignores_query()
    {
        Assert.Equal("My File €.zip", FileNames.FromUri(new Uri("http://h/a/b/My%20File%20%E2%82%AC.zip?x=1#f")));
        Assert.Null(FileNames.FromUri(new Uri("http://h/")));
    }

    [Fact] public void MakeUnique_counts_and_handles_tar_gz()
    {
        var taken = new HashSet<string> { Path.Combine("d", "a.txt"), Path.Combine("d", "a (1).txt"), Path.Combine("d", "b.tar.gz") };
        Assert.Equal(Path.Combine("d", "a (2).txt"), FileNames.MakeUnique("d", "a.txt", taken.Contains));
        Assert.Equal(Path.Combine("d", "b (1).tar.gz"), FileNames.MakeUnique("d", "b.tar.gz", taken.Contains));
        Assert.Equal(Path.Combine("d", "free.bin"), FileNames.MakeUnique("d", "free.bin", taken.Contains));
    }
}

public class SegmentTests
{
    private static void CheckContiguous(List<SegmentInfo> s, long total)
    {
        Assert.Equal(0L, s[0].Start);
        for (int i = 1; i < s.Count; i++) Assert.Equal(s[i - 1].End + 1, s[i].Start, "gap/overlap between segments");
        Assert.Equal(total - 1, s[^1].End);
        Assert.Equal(total, s.Sum(x => x.Length));
    }

    [Fact] public void Planner_covers_file_exactly()
    {
        foreach (var (total, conns, min) in new[] { (1000L, 8, 1L), (1_000_003L, 8, 1000L), (10L, 3, 1L), (5L, 8, 1L), (1L, 8, 1L), (100L, 4, 1_000L) })
        {
            var s = SegmentPlanner.Plan(total, conns, min);
            CheckContiguous(s, total);
            Assert.True(s.Count <= conns);
        }
        Assert.Equal(1, SegmentPlanner.Plan(100, 4, 1000).Count, "below min segment size => single segment");
        Assert.Equal(0, SegmentPlanner.Plan(0, 4, 1).Count);
    }

    [Fact] public void Planner_handles_multi_terabyte_sizes_without_overflow()
    {
        long total = 10L * 1024 * 1024 * 1024 * 1024 + 12345;   // 10 TiB
        var s = SegmentPlanner.Plan(total, 32, 512 * 1024);
        Assert.Equal(32, s.Count);
        CheckContiguous(s, total);
    }

    [Fact] public void LiveSegment_reserve_commit_and_clip_at_end()
    {
        var seg = new LiveSegment(0, 100, 199, 0);
        Assert.Equal(60, seg.Reserve(60, out var off)); Assert.Equal(100L, off);
        Assert.Equal(40, seg.Reserve(60, out off), "clipped to segment end"); Assert.Equal(160L, off);
        Assert.Equal(0, seg.Reserve(10, out _));
        Assert.False(seg.IsComplete);
        seg.Commit(60); seg.Commit(40);
        Assert.True(seg.IsComplete);
    }

    [Fact] public void LiveSegment_reset_forgets_unwritten_reservations()
    {
        var seg = new LiveSegment(0, 0, 999, 0);
        seg.Reserve(500, out _); seg.Commit(200);
        seg.ResetReserved();
        Assert.Equal(1, seg.Reserve(1, out var off)); Assert.Equal(200L, off);
    }

    [Fact] public void LiveSegment_split_never_takes_bytes_already_reserved()
    {
        var seg = new LiveSegment(0, 0, 999_999, 0);
        seg.Reserve(100_000, out _);
        var tail = seg.TrySplit(1, 10_000);
        Assert.NotNull(tail);
        Assert.True(tail!.Start >= 100_000, "split point must lie beyond reserved bytes");
        Assert.Equal(tail.Start - 1, seg.End);
        Assert.Equal(999_999L, tail.End);
        // the original can now only reserve up to its new end
        long granted = 0; int n; while ((n = seg.Reserve(7777, out _)) > 0) granted += n;
        Assert.Equal(seg.End + 1 - 100_000, granted);
        Assert.Null(new LiveSegment(0, 0, 1000, 0).TrySplit(1, 10_000), "too small to split");
        Assert.Null(new LiveSegment(0, 0, -1, 0).TrySplit(1, 1), "open-ended segments cannot be split");
    }

    [Fact] public void LiveSegment_unknown_length_finishes_at_eof()
    {
        var seg = new LiveSegment(0, 0, -1, 0);
        seg.Reserve(50, out _); seg.Commit(50);
        Assert.False(seg.IsComplete);
        seg.FinishUnknown();
        Assert.True(seg.IsComplete); Assert.Equal(49L, seg.End);
    }
}

public class SpeedTests
{
    [Fact] public void SpeedCalculator_moving_window()
    {
        var c = new SpeedCalculator(windowSeconds: 5, clock: () => 0);
        c.Add(0, 0); c.Add(1000, 1); c.Add(2000, 2);
        Assert.InRange(c.BytesPerSecond, 999, 1001, "steady 1000 B/s");
        c.Add(2000, 3); c.Add(2000, 4); c.Add(2000, 5); c.Add(2000, 6); c.Add(2000, 7); c.Add(2000, 8);
        Assert.InRange(c.BytesPerSecond, 0, 1, "stalled download decays to 0 once old samples leave the window");
        Assert.Equal(10.0, SpeedCalculator.Eta(10_000, 1000)!.Value.TotalSeconds);
        Assert.Null(SpeedCalculator.Eta(10_000, 0));
    }

    [Fact] public async Task RateLimiter_throttles_to_configured_rate()
    {
        var rl = new RateLimiter(200_000);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++) await rl.AcquireAsync(20_000, CancellationToken.None);   // 200 KB
        sw.Stop();
        Assert.InRange(sw.Elapsed.TotalSeconds, 0.55, 2.5, "200 KB at 200 KB/s (minus 250 ms burst)");
    }

    [Fact] public async Task RateLimiter_unlimited_is_free_and_can_change_at_runtime()
    {
        var rl = new RateLimiter(0);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 1000; i++) await rl.AcquireAsync(1 << 20, CancellationToken.None);
        Assert.True(sw.ElapsedMilliseconds < 500);
        rl.BytesPerSecond = 100_000;
        sw.Restart();
        for (int i = 0; i < 5; i++) await rl.AcquireAsync(30_000, CancellationToken.None);
        Assert.True(sw.Elapsed.TotalSeconds > 0.5, "limit applied after being set at runtime");
    }

    [Fact] public async Task RateLimiter_wait_is_cancellable()
    {
        var rl = new RateLimiter(1000);
        await rl.AcquireAsync(1000, CancellationToken.None);
        using var cts = new CancellationTokenSource(100);
        await Assert.ThrowsAsync<TaskCanceledException>(async () => await rl.AcquireAsync(100_000, cts.Token));
    }
}

public class RetryTests
{
    [Fact] public void Backoff_grows_then_caps_with_jitter()
    {
        var o = new EngineOptions { RetryBaseDelay = TimeSpan.FromSeconds(1), RetryMaxDelay = TimeSpan.FromSeconds(10) };
        Assert.InRange(RetryPolicy.Delay(o, 1).TotalSeconds, 0.8, 1.2);
        Assert.InRange(RetryPolicy.Delay(o, 3).TotalSeconds, 3.2, 4.8);
        Assert.InRange(RetryPolicy.Delay(o, 20).TotalSeconds, 8.0, 12.0, "capped near max");
        Assert.InRange(RetryPolicy.Delay(o, 1, TimeSpan.FromSeconds(5)).TotalSeconds, 5.0, 5.0, "honours Retry-After");
    }

    [Fact] public void Classification()
    {
        Assert.True(RetryPolicy.IsTransient(new HttpStatusException(HttpStatusCode.ServiceUnavailable, "x")));
        Assert.True(RetryPolicy.IsTransient(new HttpStatusException((HttpStatusCode)429, "x")));
        Assert.False(RetryPolicy.IsTransient(new HttpStatusException(HttpStatusCode.NotFound, "x")));
        Assert.False(RetryPolicy.IsTransient(new HttpStatusException(HttpStatusCode.Forbidden, "x")));
        Assert.True(RetryPolicy.IsTransient(new IOException("reset")));
        Assert.True(RetryPolicy.IsTransient(new TimeoutException()));
        Assert.False(RetryPolicy.IsTransient(new ResourceChangedException("x")));
        Assert.False(RetryPolicy.IsTransient(new DiskWriteException("p", new IOException("disk full"))));
        Assert.False(RetryPolicy.IsTransient(new OperationCanceledException()));
    }
}
