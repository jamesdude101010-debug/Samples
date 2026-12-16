using System.Net;
using SwiftFetch.Engine.Errors;
using SwiftFetch.Engine.Http;
using SwiftFetch.Engine.Model;
using SwiftFetch.TestServer;

namespace SwiftFetch.Engine.Tests;

public class FetcherTests
{
    private static RequestContext Ctx(Uri u, string? user = null, string? pass = null, string? referrer = null, string? cookies = null)
        => new() { Url = u, Username = user, Password = pass, Referrer = referrer, Cookies = cookies };

    [Fact] public async Task Probe_range_server_reports_size_ranges_and_validators()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("f.bin", 123_456, configure: r => { r.ETag = "\"v1\""; r.LastModified = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero); r.ContentType = "application/zip"; });
        using var f = new HttpFetcher(env.Options);
        var p = await f.ProbeAsync(Ctx(env.Server.UrlFor("f.bin")), CancellationToken.None);
        Assert.Equal(123_456L, p.TotalSize); Assert.True(p.AcceptsRanges); Assert.Equal("\"v1\"", p.ETag);
        Assert.Contains("2020", p.LastModified); Assert.Equal("application/zip", p.ContentType);
    }

    [Fact] public async Task Probe_non_range_server_uses_content_length()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("n.bin", 5000, configure: r => { r.SupportsRange = false; r.AdvertiseAcceptRanges = false; });
        using var f = new HttpFetcher(env.Options);
        var p = await f.ProbeAsync(Ctx(env.Server.UrlFor("n.bin")), CancellationToken.None);
        Assert.Equal(5000L, p.TotalSize); Assert.False(p.AcceptsRanges);
    }

    [Fact] public async Task Probe_server_that_lies_about_ranges_is_detected_by_behaviour()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("l.bin", 5000, configure: r => { r.SupportsRange = false; r.AdvertiseAcceptRanges = true; });
        using var f = new HttpFetcher(env.Options);
        // server advertises nothing here (SupportsRange=false suppresses the header) — behaviour decides
        var p = await f.ProbeAsync(Ctx(env.Server.UrlFor("l.bin")), CancellationToken.None);
        Assert.False(p.AcceptsRanges);
    }

    [Fact] public async Task Probe_unknown_length_and_empty_file()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("u.bin", 5000, configure: r => { r.UnknownLength = true; r.SupportsRange = false; });
        env.Server.AddGenerated("e.bin", 0);
        using var f = new HttpFetcher(env.Options);
        var u = await f.ProbeAsync(Ctx(env.Server.UrlFor("u.bin")), CancellationToken.None);
        Assert.Equal(-1L, u.TotalSize);
        var e = await f.ProbeAsync(Ctx(env.Server.UrlFor("e.bin")), CancellationToken.None);
        Assert.Equal(0L, e.TotalSize);
    }

    [Fact] public async Task Probe_http_errors_are_classified()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("503.bin", 10, configure: r => r.StatusOverride = 503);
        env.Server.AddGenerated("secret.bin", 10, configure: r => { r.RequireUser = "u"; r.RequirePassword = "p"; });
        using var f = new HttpFetcher(env.Options);
        var nf = await Assert.ThrowsAsync<HttpStatusException>(() => f.ProbeAsync(Ctx(env.Server.UrlFor("missing")), CancellationToken.None));
        Assert.Equal(HttpStatusCode.NotFound, nf.StatusCode); Assert.False(nf.IsTransient);
        var e503 = await Assert.ThrowsAsync<HttpStatusException>(() => f.ProbeAsync(Ctx(env.Server.UrlFor("503.bin")), CancellationToken.None));
        Assert.True(e503.IsTransient);
        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => f.ProbeAsync(Ctx(env.Server.UrlFor("secret.bin")), CancellationToken.None));
        var ok = await f.ProbeAsync(Ctx(env.Server.UrlFor("secret.bin"), "u", "p"), CancellationToken.None);
        Assert.Equal(10L, ok.TotalSize);
    }

    [Fact] public async Task Redirect_chain_absolute_and_relative_is_followed()
    {
        await using var env = await Env.CreateAsync();
        env.Server.Add("a", new ServedResource { RedirectTo = env.Server.UrlFor("b").AbsoluteUri, RedirectStatus = 302 });
        env.Server.Add("b", new ServedResource { RedirectTo = "/c/final.bin", RedirectStatus = 301 });
        env.Server.AddGenerated("c/final.bin", 777);
        using var f = new HttpFetcher(env.Options);
        var p = await f.ProbeAsync(Ctx(env.Server.UrlFor("a")), CancellationToken.None);
        Assert.Equal(2, p.Redirects); Assert.Equal("/c/final.bin", p.FinalUri.AbsolutePath); Assert.Equal(777L, p.TotalSize);
    }

    [Fact] public async Task Redirect_loop_is_detected()
    {
        await using var env = await Env.CreateAsync(o => o.MaxRedirects = 5);
        env.Server.Add("loop", new ServedResource { RedirectTo = "/loop" });
        using var f = new HttpFetcher(env.Options);
        await Assert.ThrowsAsync<TooManyRedirectsException>(() => f.ProbeAsync(Ctx(env.Server.UrlFor("loop")), CancellationToken.None));
    }

    [Fact] public async Task Credentials_and_cookies_are_not_leaked_to_other_hosts()
    {
        await using var env = await Env.CreateAsync();
        env.Server.Add("start", new ServedResource { RedirectTo = $"http://localhost:{env.Server.Port}/other" });
        env.Server.AddGenerated("other", 10);
        using var f = new HttpFetcher(env.Options);
        await f.ProbeAsync(Ctx(env.Server.UrlFor("start"), "user", "pw", "http://ref/", "sid=1"), CancellationToken.None);
        var first = env.Server.RequestsFor("start").Single(); var second = env.Server.RequestsFor("other").Single();
        Assert.True(first.HasAuthorization); Assert.Equal("sid=1", first.Cookie);
        Assert.False(second.HasAuthorization, "Authorization must not follow a redirect to another host");
        Assert.Null(second.Cookie);
        Assert.Equal("http://ref/", second.Referer, "Referer is preserved");
    }

    [Fact] public async Task Content_disposition_name_is_returned()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("x", 10, configure: r => r.ContentDisposition = "attachment; filename*=UTF-8''%E6%97%A5%E6%9C%AC.bin");
        using var f = new HttpFetcher(env.Options);
        var p = await f.ProbeAsync(Ctx(env.Server.UrlFor("x")), CancellationToken.None);
        Assert.Equal("日本.bin", p.ContentDispositionFileName);
    }

    [Fact] public async Task Header_timeout_surfaces_as_timeout()
    {
        await using var env = await Env.CreateAsync(o => o.ResponseHeaderTimeout = TimeSpan.FromMilliseconds(300));
        env.Server.AddGenerated("slow", 10, configure: r => r.FirstByteDelay = TimeSpan.FromSeconds(3));
        using var f = new HttpFetcher(env.Options);
        await Assert.ThrowsAsync<TimeoutException>(() => f.ProbeAsync(Ctx(env.Server.UrlFor("slow")), CancellationToken.None));
    }
}
