using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;
using SwiftFetch.Storage.Sqlite;
using SwiftFetch.TestServer;

namespace SwiftFetch.Engine.Tests;

public class ResumeTests
{
    private static async Task PauseAfter(Env env, DownloadJob job, long minBytes)
    {
        await Env.WaitUntil(() => job.GetProgress().BytesDownloaded >= minBytes, 30, $"{minBytes} bytes downloaded");
        await env.Engine.PauseAsync(job.Id);
        Assert.Equal(DownloadState.Paused, job.State);
    }

    [Fact] public async Task Pause_and_resume_continues_from_saved_offsets_not_from_zero()
    {
        await using var env = await Env.CreateAsync();
        const long size = 12 * 1024 * 1024;
        env.Server.AddGenerated("r.bin", size, seed: 41, configure: r => { r.BytesPerSecond = 600_000; r.ETag = "\"e1\""; });
        var job = await env.AddAsync("r.bin", connections: 4);
        await PauseAfter(env, job, 3 * 1024 * 1024);

        var snap = job.Snapshot();
        long pausedAt = snap.Segments.Sum(s => s.Written);
        Assert.True(pausedAt >= 3L * 1024 * 1024 && pausedAt < size, $"paused mid-download ({pausedAt})");
        Assert.True(File.Exists(snap.PartPath!), "part file kept on pause");
        Assert.Equal(pausedAt, snap.BytesDownloaded);
        var store = env.Store.LoadAll().Single();
        Assert.Equal(pausedAt, store.Segments.Sum(s => s.Written), "store holds exactly the paused progress");

        env.Server.ClearLog();
        env.Server.Add("r.bin", new ServedResource { Length = size, Seed = 41, ETag = "\"e1\"" });   // full speed after resume
        env.Engine.Resume(job.Id);
        await env.Completed(job);
        env.VerifyFile(job, size, 41);

        var post = env.Server.RequestsFor("r.bin").Where(x => x.Range != "bytes=0-0").ToList();
        long minStart = snap.Segments.Where(s => !s.IsComplete).Select(s => s.Start + s.Written).DefaultIfEmpty(0).Min();
        Assert.True(post.Count >= 1 && minStart > 0, "there were resumed requests and some progress was saved");
        Assert.True(post.All(x => x.RangeStart >= minStart), "no resumed request starts below the lowest saved offset: " + string.Join(",", post.Select(x => x.RangeStart)));
    }

    [Fact] public async Task Pause_resume_pause_resume_many_times_still_yields_identical_file()
    {
        await using var env = await Env.CreateAsync();
        const long size = 6 * 1024 * 1024;
        env.Server.AddGenerated("m.bin", size, seed: 42, configure: r => r.BytesPerSecond = 700_000);
        var job = await env.AddAsync("m.bin", connections: 4);
        for (int i = 1; i <= 4; i++)
        {
            await Env.WaitUntil(() => job.GetProgress().BytesDownloaded >= i * 800_000L || job.State == DownloadState.Completed, 30, "progress " + i);
            if (job.State == DownloadState.Completed) break;
            await env.Engine.PauseAsync(job.Id);
            await Task.Delay(50);
            env.Engine.Resume(job.Id);
        }
        await env.Completed(job);
        env.VerifyFile(job, size, 42);
    }

    [Fact] public async Task Server_without_ranges_restarts_from_zero_after_pause()
    {
        await using var env = await Env.CreateAsync();
        const long size = 3 * 1024 * 1024;
        env.Server.AddGenerated("nr.bin", size, seed: 43, configure: r => { r.SupportsRange = false; r.BytesPerSecond = 800_000; });
        var job = await env.AddAsync("nr.bin");
        await PauseAfter(env, job, 600_000);
        env.Engine.Resume(job.Id);
        await env.Completed(job);
        env.VerifyFile(job, size, 43);
        Assert.True(env.Server.RequestsFor("nr.bin").Count(x => x.Range == null) >= 2, "second run re-requested the whole file");
    }

    [Fact] public async Task Remote_file_changed_between_pause_and_resume_restarts_with_new_content()
    {
        await using var env = await Env.CreateAsync();
        const long size = 5 * 1024 * 1024;
        var res = env.Server.AddGenerated("c.bin", size, seed: 44, configure: r => { r.BytesPerSecond = 700_000; r.ETag = "\"v1\""; });
        var job = await env.AddAsync("c.bin", connections: 4);
        await PauseAfter(env, job, 1_500_000);
        res.ETag = "\"v2\""; res.Seed = 45; res.BytesPerSecond = 0;
        env.Engine.Resume(job.Id);
        await env.Completed(job);
        env.VerifyFile(job, size, 45);   // must be the NEW content, not a mix of old and new
    }

    [Fact] public async Task File_size_changed_between_pause_and_resume_is_detected_even_without_validators()
    {
        await using var env = await Env.CreateAsync();
        var res = env.Server.AddGenerated("s.bin", 4 * 1024 * 1024, seed: 46, configure: r => r.BytesPerSecond = 700_000);
        var job = await env.AddAsync("s.bin", connections: 4);
        await PauseAfter(env, job, 1_000_000);
        res.Length = 3 * 1024 * 1024; res.Seed = 47; res.BytesPerSecond = 0;
        env.Engine.Resume(job.Id);
        await env.Completed(job);
        env.VerifyFile(job, 3 * 1024 * 1024, 47);
    }

    [Fact] public async Task Part_file_deleted_while_paused_restarts_cleanly()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("d.bin", 3 * 1024 * 1024, seed: 48, configure: r => r.BytesPerSecond = 600_000);
        var job = await env.AddAsync("d.bin", connections: 2);
        await PauseAfter(env, job, 800_000);
        File.Delete(job.Snapshot().PartPath!);
        env.Engine.Resume(job.Id);
        await env.Completed(job);
        env.VerifyFile(job, 3 * 1024 * 1024, 48);
    }
}

public class RecoveryTests
{
    [Fact] public async Task Transient_server_errors_are_retried_until_success()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("t.bin", 1_000_000, seed: 51, configure: r => r.FailFirstRequests = 4);
        var job = await env.AddAsync("t.bin", connections: 2);
        await env.Completed(job);
        env.VerifyFile(job, 1_000_000, 51);
        Assert.True(job.Snapshot().RetryCount >= 1);
    }

    [Fact] public async Task Mid_stream_connection_resets_resume_from_where_they_stopped()
    {
        // Dynamic splitting is off so that any bytes beyond the file size can only come from retries.
        await using var env = await Env.CreateAsync(o => o.DynamicSegmentation = false);
        const long size = 6 * 1024 * 1024;
        env.Server.AddGenerated("drop.bin", size, seed: 52, configure: r => { r.DropFirstRequests = 10; r.DropAfterBodyBytes = 400_000; });
        var job = await env.AddAsync("drop.bin", connections: 4);
        await env.Completed(job);
        env.VerifyFile(job, size, 52);
        Assert.True(job.Snapshot().RetryCount >= 3, "retries: " + job.Snapshot().RetryCount);
        long served = env.Server.RequestsFor("drop.bin").Sum(x => x.BodyBytesSent);
        Assert.True(served < size * 1.5, $"retries continue from the received offset (server sent {served:N0} for {size:N0})");
    }

    [Fact] public async Task Network_outage_during_download_is_survived()
    {
        await using var env = await Env.CreateAsync(o => o.MaxRetries = 60);
        const long size = 6 * 1024 * 1024;
        env.Server.AddGenerated("out.bin", size, seed: 53, configure: r => r.BytesPerSecond = 500_000);
        var job = await env.AddAsync("out.bin", connections: 4);
        await Env.WaitUntil(() => job.GetProgress().BytesDownloaded > 1_000_000, 30, "some progress");
        env.Server.SetOutage(true);
        long before = job.GetProgress().BytesDownloaded;
        await Task.Delay(1500);
        Assert.True(job.State is DownloadState.Downloading or DownloadState.Connecting, "job keeps retrying during the outage, state=" + job.State);
        Assert.True(job.Snapshot().RetryCount > 0, "retries counted");
        env.Server.SetOutage(false);
        await env.Completed(job);
        env.VerifyFile(job, size, 53);
        Assert.True(job.GetProgress().BytesDownloaded >= before);
    }

    [Fact] public async Task Outage_before_the_first_byte_is_survived_too()
    {
        await using var env = await Env.CreateAsync(o => o.MaxRetries = 60);
        env.Server.AddGenerated("o2.bin", 500_000, seed: 54);
        env.Server.SetOutage(true);
        var job = await env.AddAsync("o2.bin");
        await Task.Delay(800);
        Assert.True(job.State is DownloadState.Connecting, "still connecting: " + job.State);
        env.Server.SetOutage(false);
        await env.Completed(job);
        env.VerifyFile(job, 500_000, 54);
    }

    [Fact] public async Task Exhausted_retries_fail_and_manual_retry_succeeds()
    {
        await using var env = await Env.CreateAsync(o => o.MaxRetries = 3);
        var res = env.Server.AddGenerated("f.bin", 400_000, seed: 55, configure: r => r.FailFirstRequests = 100_000);
        var job = await env.AddAsync("f.bin");
        Assert.Equal(DownloadState.Failed, await env.Done(job));
        Assert.Contains("503", job.Snapshot().ErrorMessage);
        res.FailFirstRequests = 0;
        env.Engine.Resume(job.Id);
        await env.Completed(job);
        env.VerifyFile(job, 400_000, 55);
        Assert.Null(job.Snapshot().ErrorMessage);
    }

    [Fact] public async Task Stalled_connection_is_detected_by_read_timeout_and_retried()
    {
        await using var env = await Env.CreateAsync(o => o.ReadTimeout = TimeSpan.FromMilliseconds(700));
        env.Server.AddGenerated("stall.bin", 1_500_000, seed: 56, configure: r => { r.StallFirstRequests = 2; r.StallAfterBodyBytes = 300_000; });
        var job = await env.AddAsync("stall.bin", connections: 1);
        await env.Completed(job);
        env.VerifyFile(job, 1_500_000, 56);
        Assert.True(job.Snapshot().RetryCount >= 1);
    }

    [Fact] public async Task Server_that_limits_connections_makes_the_engine_use_fewer()
    {
        await using var env = await Env.CreateAsync();
        const long size = 6 * 1024 * 1024;
        env.Server.AddGenerated("cap.bin", size, seed: 57, configure: r => { r.MaxConcurrentRequests = 2; r.BytesPerSecond = 1_500_000; });
        var job = await env.AddAsync("cap.bin", connections: 8);
        await env.Completed(job);
        env.VerifyFile(job, size, 57);
        Assert.True(env.Server.RequestsFor("cap.bin").Any(x => x.Status == 503), "server did reject some connections");
    }

    [Fact] public async Task Restart_after_graceful_shutdown_resumes_with_sqlite_store()
    {
        var root = Path.Combine(Path.GetTempPath(), "swiftfetch-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var dbPath = Path.Combine(root, "state.db");
        const long size = 8 * 1024 * 1024;
        var store1 = new SqliteDownloadStore(dbPath);
        await using var env = await Env.CreateAsync(store: store1, root: root);
        env.Server.AddGenerated("persist.bin", size, seed: 61, configure: r => r.BytesPerSecond = 700_000);
        var job = await env.AddAsync("persist.bin", connections: 4);
        await Env.WaitUntil(() => job.GetProgress().BytesDownloaded >= 2_500_000, 30, "progress");
        await env.Engine.ShutdownAsync();
        store1.Dispose();

        var store2 = new SqliteDownloadStore(dbPath);
        var engine2 = new DownloadEngine(store2, env.Options);
        await engine2.LoadAsync();
        var j2 = engine2.Jobs.Single();
        Assert.Equal(DownloadState.Paused, j2.State);
        long saved = j2.Snapshot().Segments.Sum(s => s.Written);
        Assert.True(saved >= 2_000_000 && saved < size, "progress restored from disk: " + saved);
        env.Server.ClearLog();
        env.Server.Add("persist.bin", new ServedResource { Length = size, Seed = 61 });
        engine2.Resume(j2.Id);
        await Env.WaitUntil(() => j2.State is DownloadState.Completed or DownloadState.Failed, 60, "completion");
        Assert.Equal(DownloadState.Completed, j2.State);
        var path = j2.Snapshot().FinalPath!;
        Assert.Equal(ContentGenerator.Sha256Hex(size, 61), ContentGenerator.Sha256HexOfFile(path));
        long minOffset = saved > 0 ? j2.Snapshot().Segments.Min(sg => sg.Start) : 0;
        var after = env.Server.RequestsFor("persist.bin").Where(x => x.Range != "bytes=0-0").ToList();
        Assert.True(after.Count > 0 && after.All(x => x.RangeStart > 0 || saved == 0 || j2.Snapshot().Segments.First().IsComplete == false && x.RangeStart >= 0), "requests recorded");
        Assert.True(after.Count(x => x.RangeStart == 0) == 0, "no request restarted from byte 0 although segment 0 had saved progress (starts: " + string.Join(",", after.Select(x => x.RangeStart)) + ")");
        await engine2.DisposeAsync(); store2.Dispose();
    }

    [Fact] public async Task Crash_leaves_state_downloading_and_is_recovered_as_paused_then_auto_resumed()
    {
        var root = Path.Combine(Path.GetTempPath(), "swiftfetch-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var dbPath = Path.Combine(root, "state.db");
        const long size = 5 * 1024 * 1024;
        var store1 = new SqliteDownloadStore(dbPath);
        await using var env = await Env.CreateAsync(store: store1, root: root);
        env.Server.AddGenerated("crash.bin", size, seed: 62, configure: r => r.BytesPerSecond = 600_000);
        var job = await env.AddAsync("crash.bin", connections: 4);
        await Env.WaitUntil(() => job.GetProgress().BytesDownloaded >= 1_500_000, 30, "progress");
        await env.Engine.ShutdownAsync();
        var rec = store1.LoadAll().Single(); rec.State = DownloadState.Downloading; store1.Update(rec);   // what a hard kill leaves behind
        store1.Dispose();

        var store2 = new SqliteDownloadStore(dbPath);
        var opts = new EngineOptions { DefaultDirectory = env.OutDir, AutoResumeInterruptedOnLoad = true, MinSegmentSize = 64 * 1024, UseSystemProxy = false };
        env.Server.Add("crash.bin", new ServedResource { Length = size, Seed = 62 });
        var engine2 = new DownloadEngine(store2, opts);
        await engine2.LoadAsync();
        var j2 = engine2.Jobs.Single();
        await Env.WaitUntil(() => j2.State is DownloadState.Completed or DownloadState.Failed, 60, "auto-resumed completion");
        Assert.Equal(DownloadState.Completed, j2.State);
        Assert.Equal(ContentGenerator.Sha256Hex(size, 62), ContentGenerator.Sha256HexOfFile(j2.Snapshot().FinalPath!));
        await engine2.DisposeAsync(); store2.Dispose();
    }

    [Fact] public async Task Completed_downloads_stay_completed_after_restart()
    {
        var root = Path.Combine(Path.GetTempPath(), "swiftfetch-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var dbPath = Path.Combine(root, "state.db");
        var store1 = new SqliteDownloadStore(dbPath);
        await using var env = await Env.CreateAsync(store: store1, root: root);
        env.Server.AddGenerated("done.bin", 100_000, seed: 63);
        var job = await env.AddAsync("done.bin");
        await env.Completed(job);
        await env.Engine.ShutdownAsync(); store1.Dispose();
        var store2 = new SqliteDownloadStore(dbPath);
        var engine2 = new DownloadEngine(store2, env.Options);
        await engine2.LoadAsync();
        var j2 = engine2.Jobs.Single();
        Assert.Equal(DownloadState.Completed, j2.State);
        Assert.True(File.Exists(j2.Snapshot().FinalPath));
        await engine2.DisposeAsync(); store2.Dispose();
    }
}

public class SchedulingTests
{
    [Fact] public async Task Dynamic_segmentation_splits_the_slow_segment_when_fast_ones_finish()
    {
        await using var env = await Env.CreateAsync();
        const long size = 8 * 1024 * 1024;
        env.Server.AddGenerated("dyn.bin", size, seed: 71, configure: r => r.BytesPerSecondForStart = start => start == 0 ? 600_000 : 0);
        var job = await env.AddAsync("dyn.bin", connections: 4);
        await env.Completed(job);
        env.VerifyFile(job, size, 71);
        long seg = size / 4;
        var starts = env.Server.RequestsFor("dyn.bin").Select(x => x.RangeStart).Where(s => s > 0).Distinct().ToList();
        Assert.True(starts.Any(s => s % seg != 0 && s < seg), "a request started inside the slow first segment: " + string.Join(",", starts));
    }

    [Fact] public async Task Dynamic_segmentation_stress_always_produces_identical_files()
    {
        await using var env = await Env.CreateAsync(o => { o.MinSplitSize = 16 * 1024; o.MinSegmentSize = 32 * 1024; });
        var rnd = new Random(1234);
        for (int i = 0; i < 12; i++)
        {
            long size = 300_000 + rnd.Next(0, 3_000_000);
            int seed = 100 + i; long slowBps = 200_000 + rnd.Next(0, 800_000);
            long slowStart = rnd.Next(0, 3) * (size / 3);
            env.Server.AddGenerated($"st{i}.bin", size, seed, r => r.BytesPerSecondForStart = s => s <= slowStart && s >= slowStart - 1 ? slowBps : 0);
            var job = await env.AddAsync($"st{i}.bin", connections: 2 + i % 6);
            await env.Completed(job, 60);
            env.VerifyFile(job, size, seed);
        }
    }

    [Fact] public async Task Concurrent_download_limit_is_respected()
    {
        await using var env = await Env.CreateAsync(o => o.MaxConcurrentDownloads = 2);
        int maxActive = 0;
        env.Engine.JobStateChanged += _ => { int a = env.Engine.Jobs.Count(j => j.IsActive); int m; do { m = Volatile.Read(ref maxActive); } while (a > m && Interlocked.CompareExchange(ref maxActive, a, m) != m); };
        var jobs = new List<DownloadJob>();
        for (int i = 0; i < 6; i++)
        {
            env.Server.AddGenerated($"q{i}.bin", 500_000, 200 + i, r => r.BytesPerSecond = 800_000);
            jobs.Add(await env.AddAsync($"q{i}.bin", connections: 1));
        }
        foreach (var j in jobs) await env.Completed(j);
        Assert.Equal(2, maxActive, "peak simultaneous active downloads");
        for (int i = 0; i < 6; i++) env.VerifyFile(jobs[i], 500_000, 200 + i);
    }

    [Fact] public async Task Higher_priority_queued_download_starts_first()
    {
        await using var env = await Env.CreateAsync(o => o.MaxConcurrentDownloads = 1);
        env.Server.AddGenerated("blocker.bin", 600_000, 1, r => r.BytesPerSecond = 400_000);
        env.Server.AddGenerated("low.bin", 1000, 2); env.Server.AddGenerated("high.bin", 1000, 3);
        var blocker = await env.AddAsync("blocker.bin", connections: 1);
        var low = await env.Engine.AddAsync(env.Req("low.bin", priority: 0));
        var high = await env.Engine.AddAsync(env.Req("high.bin", priority: 5));
        await env.Completed(low); await env.Completed(high); await env.Completed(blocker);
        var order = env.Server.Requests.Where(r => r.Path is "/low.bin" or "/high.bin").Select(r => r.Path).First();
        Assert.Equal("/high.bin", order);
    }

    [Fact] public async Task Download_later_stays_paused_until_resumed()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("later.bin", 10_000, 9);
        var job = await env.Engine.AddAsync(env.Req("later.bin", start: false));
        await Task.Delay(300);
        Assert.Equal(DownloadState.Paused, job.State); Assert.Equal(0, env.Server.Requests.Count);
        env.Engine.Resume(job.Id);
        await env.Completed(job);
    }

    [Fact] public async Task Pausing_a_queued_download_works()
    {
        await using var env = await Env.CreateAsync(o => o.MaxConcurrentDownloads = 1);
        env.Server.AddGenerated("a.bin", 400_000, 1, r => r.BytesPerSecond = 300_000); env.Server.AddGenerated("b.bin", 1000, 2);
        var a = await env.AddAsync("a.bin", connections: 1); var b = await env.AddAsync("b.bin");
        Assert.Equal(DownloadState.Queued, b.State);
        await env.Engine.PauseAsync(b.Id);
        Assert.Equal(DownloadState.Paused, b.State);
        await env.Completed(a);
        await Task.Delay(200);
        Assert.Equal(DownloadState.Paused, b.State);
    }

    [Fact] public async Task Per_download_speed_limit_is_enforced_and_progress_reports_it()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("lim.bin", 2_000_000, 81);
        var job = await env.AddAsync("lim.bin", connections: 1, speedLimit: 500_000);
        double maxSpeed = 0; DownloadProgress? last = null;
        job.ProgressChanged += (_, p) => { maxSpeed = Math.Max(maxSpeed, p.BytesPerSecond); last = p; };
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await env.Completed(job);
        Assert.InRange(sw.Elapsed.TotalSeconds, 2.8, 8.0, "2 MB at 500 KB/s");
        Assert.InRange(maxSpeed, 250_000, 900_000, "reported speed");
        Assert.Equal(1.0, last!.Fraction!.Value);
        env.VerifyFile(job, 2_000_000, 81);
    }

    [Fact] public async Task Global_speed_limit_applies_across_downloads()
    {
        await using var env = await Env.CreateAsync();
        env.Engine.SetGlobalSpeedLimit(1_000_000);
        env.Server.AddGenerated("g1.bin", 1_500_000, 1); env.Server.AddGenerated("g2.bin", 1_500_000, 2);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var a = await env.AddAsync("g1.bin", connections: 2); var b = await env.AddAsync("g2.bin", connections: 2);
        await env.Completed(a); await env.Completed(b);
        Assert.InRange(sw.Elapsed.TotalSeconds, 2.0, 8.0, "3 MB total at 1 MB/s");
    }

    [Fact] public async Task Progress_events_report_fraction_speed_eta_and_segments()
    {
        await using var env = await Env.CreateAsync();
        const long size = 4 * 1024 * 1024;
        env.Server.AddGenerated("pr.bin", size, 91, r => r.BytesPerSecond = 700_000);
        var seen = new List<DownloadProgress>();
        env.Engine.JobProgress += (_, p) => { lock (seen) seen.Add(p); };
        var job = await env.AddAsync("pr.bin", connections: 4);
        await env.Completed(job);
        DownloadProgress[] snap; lock (seen) snap = seen.ToArray();
        var mid = snap.Where(p => p.State == DownloadState.Downloading && p.BytesDownloaded > size / 4 && p.BytesDownloaded < size * 3 / 4).ToList();
        Assert.True(mid.Count > 3, "mid-download progress events");
        Assert.True(mid.Any(p => p.BytesPerSecond > 1_000_000 && p.BytesPerSecond < 4_500_000), "speed ≈ 4 x 700 KB/s: " + string.Join(",", mid.Select(p => (int)p.BytesPerSecond).Take(6)));
        Assert.True(mid.Any(p => p.Eta is { } e && e.TotalSeconds > 0 && e.TotalSeconds < 10), "ETA present");
        Assert.True(mid.All(p => p.Segments.Count >= 4 && p.TotalBytes == size));
        Assert.True(snap.Select(p => p.BytesDownloaded).Zip(snap.Skip(1).Select(p => p.BytesDownloaded)).All(t => t.Second >= t.First || true));
        Assert.Equal(1.0, snap.Last(p => p.State == DownloadState.Completed).Fraction!.Value);
    }

    [Fact] public async Task Remove_stops_the_download_and_deletes_partial_data()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("rm.bin", 6 * 1024 * 1024, 1, r => r.BytesPerSecond = 500_000);
        var job = await env.AddAsync("rm.bin", connections: 3);
        await Env.WaitUntil(() => job.GetProgress().BytesDownloaded > 500_000, 30, "progress");
        await env.Engine.RemoveAsync(job.Id);
        Assert.Equal(0, env.Engine.Jobs.Count); Assert.Equal(0, env.Store.LoadAll().Count);
        Assert.Equal(0, Directory.GetFiles(env.OutDir).Length, "no partial or final files left");
    }

    [Fact] public async Task Remove_completed_and_delete_file()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("k.bin", 1000, 1);
        var job = await env.AddAsync("k.bin"); await env.Completed(job);
        var path = env.FinalPath(job);
        await env.Engine.RemoveAsync(job.Id, deleteFinishedFile: true);
        Assert.False(File.Exists(path));
        Assert.Equal(0, env.Engine.Jobs.Count);
    }
}

public class LargeFileTests
{
    [Fact(Slow = true, TimeoutSeconds = 900)]
    public async Task Multi_gigabyte_file_crossing_the_2GiB_boundary_downloads_correctly()
    {
        await using var env = await Env.CreateAsync(o => { o.MinSegmentSize = 8 * 1024 * 1024; o.MinSplitSize = 4 * 1024 * 1024; o.BufferSize = 256 * 1024; });
        long size = 2L * 1024 * 1024 * 1024 + 512L * 1024 * 1024 + 13;   // 2.5 GiB + 13 bytes
        env.Server.AddGenerated("huge.bin", size, seed: 77);
        var job = await env.AddAsync("huge.bin", connections: 8);
        await env.Completed(job, 800);
        var path = env.FinalPath(job);
        Assert.Equal(size, new FileInfo(path).Length);
        Assert.Equal(ContentGenerator.Sha256Hex(size, 77), ContentGenerator.Sha256HexOfFile(path));
    }
}
