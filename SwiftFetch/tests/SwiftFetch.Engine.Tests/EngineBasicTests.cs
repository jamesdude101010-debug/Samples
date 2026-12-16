using SwiftFetch.Engine.Errors;
using SwiftFetch.Engine.Model;
using SwiftFetch.TestServer;

namespace SwiftFetch.Engine.Tests;

public class EngineBasicTests
{
    [Fact] public async Task Small_file_downloads_and_matches_hash()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("small.bin", 10_000, seed: 5);
        var job = await env.AddAsync("small.bin");
        await env.Completed(job);
        env.VerifyFile(job, 10_000, 5);
        Assert.Equal("small.bin", Path.GetFileName(env.FinalPath(job)));
    }

    [Fact] public async Task Empty_file_completes_with_zero_bytes()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("empty.bin", 0);
        env.Server.AddGenerated("empty2.bin", 0, configure: r => { r.SupportsRange = false; });
        var a = await env.AddAsync("empty.bin"); var b = await env.AddAsync("empty2.bin");
        await env.Completed(a); await env.Completed(b);
        Assert.Equal(0L, new FileInfo(env.FinalPath(a)).Length); Assert.Equal(0L, new FileInfo(env.FinalPath(b)).Length);
    }

    [Fact] public async Task Multi_connection_download_uses_several_ranged_connections()
    {
        await using var env = await Env.CreateAsync();
        const long size = 8 * 1024 * 1024;
        env.Server.AddGenerated("big.bin", size, seed: 9, configure: r => r.BytesPerSecond = 2_000_000);
        var job = await env.AddAsync("big.bin", connections: 4);
        await env.Completed(job);
        env.VerifyFile(job, size, 9);
        var ranged = env.Server.RequestsFor("big.bin").Where(r => r.Range != null && r.Range != "bytes=0-0").ToList();
        Assert.True(ranged.Count >= 4, $"expected >=4 ranged requests, got {ranged.Count}");
        Assert.True(env.Server.Requests.Select(r => r.RangeStart).Distinct().Count() >= 4, "distinct start offsets");
        var res = env.Server.RequestsFor("big.bin");
        Assert.True(res.Count > 0);
    }

    [Fact] public async Task Parallelism_is_real_server_sees_concurrent_requests()
    {
        await using var env = await Env.CreateAsync();
        var r = env.Server.AddGenerated("p.bin", 6 * 1024 * 1024, configure: x => x.BytesPerSecond = 1_000_000);
        var job = await env.AddAsync("p.bin", connections: 4);
        await env.Completed(job);
        Assert.True(r.MaxObservedConcurrency >= 3, "max concurrent connections observed: " + r.MaxObservedConcurrency);
    }

    [Fact] public async Task Single_connection_setting_uses_exactly_one_data_connection()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("one.bin", 3 * 1024 * 1024, seed: 2);
        var job = await env.AddAsync("one.bin", connections: 1);
        await env.Completed(job);
        env.VerifyFile(job, 3 * 1024 * 1024, 2);
        var data = env.Server.RequestsFor("one.bin").Where(x => x.Range != "bytes=0-0").ToList();
        Assert.Equal(1, data.Count, "data requests");
        Assert.Equal($"bytes=0-{3 * 1024 * 1024 - 1}", data[0].Range, "the single data request covers the whole file");
    }

    [Fact] public async Task Server_without_range_support_falls_back_to_single_stream()
    {
        await using var env = await Env.CreateAsync();
        const long size = 4 * 1024 * 1024;
        var r = env.Server.AddGenerated("norange.bin", size, seed: 3, configure: x => { x.SupportsRange = false; x.AdvertiseAcceptRanges = false; });
        var job = await env.AddAsync("norange.bin", connections: 8);
        await env.Completed(job);
        env.VerifyFile(job, size, 3);
        var log = env.Server.RequestsFor("norange.bin");
        Assert.Equal(1, log.Count(x => x.Range == null), "exactly one plain full-body request");
        Assert.True(log.All(x => x.Range == null || x.Range == "bytes=0-0"), "no other ranged requests");
        Assert.Equal(1, job.Snapshot().AcceptsRanges ? 0 : 1);
    }

    [Fact] public async Task Server_that_stops_honouring_range_after_the_probe_falls_back_to_single_stream()
    {
        await using var env = await Env.CreateAsync();
        const long size = 2 * 1024 * 1024;
        // Probe (request 1) gets a proper 206; every later request is answered with a plain 200 full body.
        var r = env.Server.AddGenerated("liar.bin", size, seed: 4, configure: x => x.HonorRangeForFirstRequests = 1);
        var job = await env.AddAsync("liar.bin", connections: 4);
        await env.Completed(job);
        env.VerifyFile(job, size, 4);
        Assert.False(job.Snapshot().AcceptsRanges, "job must record that ranges do not work");
        Assert.True(env.Server.RequestsFor("liar.bin").Count(x => x.Range == null) >= 1, "a plain full request was made");
    }

    [Fact] public async Task Unknown_length_chunked_and_close_delimited()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("chunked.bin", 700_000, seed: 6, configure: r => { r.UnknownLength = true; r.SupportsRange = false; r.UnknownMode = UnknownLengthMode.Chunked; });
        env.Server.AddGenerated("closed.bin", 700_001, seed: 7, configure: r => { r.UnknownLength = true; r.SupportsRange = false; r.UnknownMode = UnknownLengthMode.CloseDelimited; });
        var a = await env.AddAsync("chunked.bin"); var b = await env.AddAsync("closed.bin");
        await env.Completed(a); await env.Completed(b);
        env.VerifyFile(a, 700_000, 6); env.VerifyFile(b, 700_001, 7);
        Assert.Equal(700_000L, a.Snapshot().TotalSize, "size becomes known at EOF");
        Assert.Equal(700_001L, b.Snapshot().TotalSize);
    }

    [Fact] public async Task Redirects_and_content_disposition_decide_the_file_name()
    {
        await using var env = await Env.CreateAsync();
        env.Server.Add("r1", new ServedResource { RedirectTo = "/r2" });
        env.Server.Add("r2", new ServedResource { RedirectTo = "/real/data.bin", RedirectStatus = 301 });
        env.Server.AddGenerated("real/data.bin", 300_000, seed: 8, configure: r => r.ContentDisposition = "attachment; filename=\"final name.dat\"");
        var job = await env.AddAsync("r1");
        await env.Completed(job);
        Assert.Equal("final name.dat", Path.GetFileName(env.FinalPath(job)));
        env.VerifyFile(job, 300_000, 8);
    }

    [Fact] public async Task Name_from_redirect_target_url_when_no_content_disposition()
    {
        await using var env = await Env.CreateAsync();
        env.Server.Add("dl", new ServedResource { RedirectTo = "/files/archive%20v2.zip" });
        env.Server.AddGenerated("files/archive%20v2.zip", 1000);
        var job = await env.AddAsync("dl");
        await env.Completed(job);
        Assert.Equal("archive v2.zip", Path.GetFileName(env.FinalPath(job)));
    }

    [Fact] public async Task User_supplied_file_name_wins_over_server_names()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("x.bin", 1000, configure: r => r.ContentDisposition = "attachment; filename=\"server.bin\"");
        var job = await env.AddAsync("x.bin", fileName: "mine.bin");
        await env.Completed(job);
        Assert.Equal("mine.bin", Path.GetFileName(env.FinalPath(job)));
    }

    [Fact] public async Task Unicode_special_and_very_long_names()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("f/%E6%97%A5%E6%9C%AC%E8%AA%9E%20file%20%231.bin", 5000, seed: 11);
        env.Server.AddGenerated("evil", 5000, seed: 12, configure: r => r.ContentDisposition = "attachment; filename=\"a<b>c?d*e|f.bin\"");
        env.Server.AddGenerated("long", 5000, seed: 13, configure: r => r.ContentDisposition = $"attachment; filename=\"{new string('x', 400)}.mp4\"");
        var a = await env.AddAsync("f/%E6%97%A5%E6%9C%AC%E8%AA%9E%20file%20%231.bin");
        var b = await env.AddAsync("evil"); var c = await env.AddAsync("long");
        await env.Completed(a); await env.Completed(b); await env.Completed(c);
        Assert.Equal("日本語 file #1.bin", Path.GetFileName(env.FinalPath(a))); env.VerifyFile(a, 5000, 11);
        Assert.Equal("a_b_c_d_e_f.bin", Path.GetFileName(env.FinalPath(b))); env.VerifyFile(b, 5000, 12);
        var ln = Path.GetFileName(env.FinalPath(c)); Assert.True(ln.Length <= 200 && ln.EndsWith(".mp4")); env.VerifyFile(c, 5000, 13);
    }

    [Fact] public async Task Duplicate_file_names_are_renamed_never_overwritten()
    {
        await using var env = await Env.CreateAsync();
        var existing = Path.Combine(env.OutDir, "dup.bin");
        File.WriteAllText(existing, "precious");
        env.Server.AddGenerated("dup.bin", 2000, seed: 1);
        env.Server.AddGenerated("a/same.bin", 3000, seed: 2); env.Server.AddGenerated("b/same.bin", 4000, seed: 3);
        var j1 = await env.AddAsync("dup.bin");
        var j2 = await env.AddAsync("a/same.bin"); var j3 = await env.AddAsync("b/same.bin");
        await env.Completed(j1); await env.Completed(j2); await env.Completed(j3);
        Assert.Equal("precious", File.ReadAllText(existing), "pre-existing file untouched");
        Assert.Equal("dup (1).bin", Path.GetFileName(env.FinalPath(j1)));
        var names = new[] { j2, j3 }.Select(j => Path.GetFileName(env.FinalPath(j))).OrderBy(x => x).ToArray();
        Assert.Equal("same (1).bin", names[0]); Assert.Equal("same.bin", names[1]);
        env.VerifyFile(j2, 3000, 2); env.VerifyFile(j3, 4000, 3);
    }

    [Fact] public async Task Overwrite_policy_replaces_existing_file()
    {
        await using var env = await Env.CreateAsync();
        var existing = Path.Combine(env.OutDir, "o.bin"); File.WriteAllText(existing, "old");
        env.Server.AddGenerated("o.bin", 2000, seed: 4);
        var job = await env.Engine.AddAsync(env.Req("o.bin", policy: DuplicatePolicy.Overwrite));
        await env.Completed(job);
        Assert.Equal(existing, env.FinalPath(job)); env.VerifyFile(job, 2000, 4);
    }

    [Fact] public async Task Name_taken_while_downloading_is_resolved_at_completion()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("late.bin", 1_000_000, seed: 5, configure: r => r.BytesPerSecond = 500_000);
        var job = await env.AddAsync("late.bin", connections: 1);
        await Env.WaitUntil(() => job.State == DownloadState.Downloading, 10, "downloading");
        File.WriteAllText(Path.Combine(env.OutDir, "late.bin"), "intruder");
        await env.Completed(job);
        Assert.Equal("late (1).bin", Path.GetFileName(env.FinalPath(job)));
        Assert.Equal("intruder", File.ReadAllText(Path.Combine(env.OutDir, "late.bin")));
        env.VerifyFile(job, 1_000_000, 5);
    }

    [Fact] public async Task Invalid_urls_are_rejected()
    {
        await using var env = await Env.CreateAsync();
        foreach (var url in new[] { "ftp://x/y", "not a url", "", "file:///etc/passwd", "/relative" })
            await Assert.ThrowsAsync<ArgumentException>(() => env.Engine.AddAsync(new DownloadRequest { Url = url }));
    }

    [Fact] public async Task Http_errors_fail_cleanly_without_retrying_permanent_errors()
    {
        await using var env = await Env.CreateAsync();
        var job = await env.AddAsync("does-not-exist.bin");
        Assert.Equal(DownloadState.Failed, await env.Done(job));
        Assert.Contains("404", job.Snapshot().ErrorMessage);
        Assert.Equal(1, env.Server.RequestsFor("does-not-exist.bin").Count, "404 is not retried");
    }

    [Fact] public async Task Authentication_referer_and_cookie_requirements()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("auth.bin", 20_000, seed: 1, configure: r => { r.RequireUser = "bob"; r.RequirePassword = "s3cret"; });
        env.Server.AddGenerated("ref.bin", 20_000, seed: 2, configure: r => r.RequireReferer = "https://site.example/page");
        env.Server.AddGenerated("cookie.bin", 20_000, seed: 3, configure: r => r.RequireCookie = "session=abc");
        var denied = await env.AddAsync("auth.bin");
        Assert.Equal(DownloadState.Failed, await env.Done(denied)); Assert.Contains("Authentication", denied.Snapshot().ErrorMessage);
        var ok = await env.Engine.AddAsync(env.Req("auth.bin", user: "bob", pass: "s3cret", fileName: "auth-ok.bin"));
        var rf = await env.Engine.AddAsync(env.Req("ref.bin", referrer: "https://site.example/page"));
        var ck = await env.Engine.AddAsync(env.Req("cookie.bin", cookies: "theme=x; session=abc"));
        await env.Completed(ok); await env.Completed(rf); await env.Completed(ck);
        env.VerifyFile(ok, 20_000, 1); env.VerifyFile(rf, 20_000, 2); env.VerifyFile(ck, 20_000, 3);
        var wrongRef = await env.AddAsync("ref.bin");
        Assert.Equal(DownloadState.Failed, await env.Done(wrongRef)); Assert.Contains("403", wrongRef.Snapshot().ErrorMessage);
    }

    [Fact] public async Task Integrity_check_accepts_correct_and_rejects_wrong_hash()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("h.bin", 500_000, seed: 21);
        var good = await env.Engine.AddAsync(env.Req("h.bin", sha: ContentGenerator.Sha256Hex(500_000, 21).ToLowerInvariant(), fileName: "good.bin"));
        await env.Completed(good); env.VerifyFile(good, 500_000, 21);
        var bad = await env.Engine.AddAsync(env.Req("h.bin", sha: new string('0', 64), fileName: "bad.bin"));
        Assert.Equal(DownloadState.Failed, await env.Done(bad)); Assert.Contains("SHA-256", bad.Snapshot().ErrorMessage);
        Assert.False(File.Exists(Path.Combine(env.OutDir, "bad.bin")), "corrupt file must not be published");
        Assert.Equal(0, Directory.GetFiles(env.OutDir, "*.sfpart").Length);
    }

    [Fact] public async Task Https_with_self_signed_certificate_needs_explicit_opt_in()
    {
        await using (var env = await Env.CreateAsync(https: true))
        {
            env.Server.AddGenerated("s.bin", 300_000, seed: 31);
            var job = await env.AddAsync("s.bin", connections: 3);
            await env.Completed(job); env.VerifyFile(job, 300_000, 31);
        }
        await using var strict = await Env.CreateAsync(o => o.UnsafeAcceptAnyCertificate = false, https: true);
        strict.Server.AddGenerated("s.bin", 1000);
        var j = await strict.AddAsync("s.bin");
        Assert.Equal(DownloadState.Failed, await strict.Done(j));
        Assert.Contains("TLS", j.Snapshot().ErrorMessage);
        Assert.Equal(0, j.Snapshot().RetryCount, "certificate errors are not retried");
    }
}
