using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Text;
using SwiftFetch.Engine.Errors;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.Engine.Http;

/// <summary>Everything needed to build a request for one download (credentials and cookies go only to <see cref="Url"/>'s host).</summary>
public sealed class RequestContext
{
    public required Uri Url { get; init; }
    public string? Referrer { get; init; }
    public string? UserAgent { get; init; }
    public string? Cookies { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
    public IReadOnlyDictionary<string, string>? Headers { get; init; }

    public static RequestContext From(DownloadRecord r) => new()
    {
        Url = new Uri(r.Url),
        Referrer = r.Referrer,
        UserAgent = r.UserAgent,
        Cookies = r.Cookies,
        Username = r.Username,
        Password = r.Password,
        Headers = r.Headers
    };
}

public sealed class FetchResponse : IDisposable
{
    internal FetchResponse(HttpResponseMessage message, Uri finalUri, int redirects)
    { Message = message; FinalUri = finalUri; Redirects = redirects; }
    public HttpResponseMessage Message { get; }
    public Uri FinalUri { get; }
    public int Redirects { get; }
    public void Dispose() => Message.Dispose();
}

public sealed record ProbeResult(
    Uri FinalUri,
    long TotalSize,
    bool AcceptsRanges,
    string? ETag,
    string? LastModified,
    string? ContentType,
    string? ContentDispositionFileName,
    int Redirects);

/// <summary>Thin wrapper over HttpClient: manual redirects, Range / If-Range, per-host credentials, probing.</summary>
public sealed class HttpFetcher : IDisposable
{
    private static readonly HashSet<string> Forbidden = new(StringComparer.OrdinalIgnoreCase)
    { "Host", "Range", "If-Range", "Content-Length", "Accept-Encoding", "Connection", "Transfer-Encoding" };

    private readonly EngineOptions _options;
    private readonly HttpClient _client;

    public HttpFetcher(EngineOptions options)
    {
        _options = options;
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false,
            ConnectTimeout = options.ConnectTimeout,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ResponseHeaderEncodingSelector = (_, _) => Encoding.UTF8,
            UseProxy = options.UseSystemProxy || options.Proxy != null,
            Proxy = options.Proxy,
            MaxConnectionsPerServer = int.MaxValue
        };
        if (options.UnsafeAcceptAnyCertificate)
            handler.SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = (_, _, _, _) => true };
        _client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>GET with optional byte range. Follows redirects manually. Caller disposes the response.</summary>
    public async Task<FetchResponse> GetAsync(RequestContext ctx, Uri url, long? rangeFrom, long? rangeTo, string? ifRange, CancellationToken ct)
    {
        var current = url;
        for (int hop = 0; hop <= _options.MaxRedirects; hop++)
        {
            using var req = BuildRequest(ctx, current, rangeFrom, rangeTo, ifRange);
            HttpResponseMessage resp;
            using (var hdrCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                hdrCts.CancelAfter(_options.ResponseHeaderTimeout);
                try { resp = await _client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, hdrCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                { throw new TimeoutException("Timed out waiting for the server's response headers"); }
            }

            if (IsRedirect(resp.StatusCode) && resp.Headers.Location is { } loc)
            {
                resp.Dispose();
                var next = loc.IsAbsoluteUri ? loc : new Uri(current, loc);
                if (next.Scheme != Uri.UriSchemeHttp && next.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidResponseException($"Redirect to unsupported scheme '{next.Scheme}'");
                current = next;
                continue;
            }
            return new FetchResponse(resp, current, hop);
        }
        throw new TooManyRedirectsException(_options.MaxRedirects);
    }

    private static bool IsRedirect(HttpStatusCode c) =>
        c is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
          or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private HttpRequestMessage BuildRequest(RequestContext ctx, Uri url, long? from, long? to, string? ifRange)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, url) { Version = HttpVersion.Version11 };
        var h = req.Headers;
        h.TryAddWithoutValidation("User-Agent", ctx.UserAgent ?? _options.UserAgent);
        h.TryAddWithoutValidation("Accept", "*/*");
        h.TryAddWithoutValidation("Accept-Encoding", "identity");
        if (!string.IsNullOrEmpty(ctx.Referrer)) h.TryAddWithoutValidation("Referer", ctx.Referrer);

        bool sameHost = string.Equals(url.Host, ctx.Url.Host, StringComparison.OrdinalIgnoreCase);
        if (sameHost)
        {
            if (!string.IsNullOrEmpty(ctx.Cookies)) h.TryAddWithoutValidation("Cookie", ctx.Cookies);
            if (!string.IsNullOrEmpty(ctx.Username))
            {
                var raw = Encoding.UTF8.GetBytes($"{ctx.Username}:{ctx.Password}");
                h.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(raw));
            }
        }
        if (ctx.Headers != null)
            foreach (var (k, v) in ctx.Headers)
                if (!Forbidden.Contains(k)) h.TryAddWithoutValidation(k, v);

        if (from.HasValue)
        {
            h.Range = new RangeHeaderValue(from, to);
            if (!string.IsNullOrEmpty(ifRange)) h.TryAddWithoutValidation("If-Range", ifRange);
        }
        return req;
    }

    /// <summary>
    /// Asks for bytes 0-0 to learn size, range support and validators without downloading the body.
    /// Range support is decided by observed behaviour (206), not by the Accept-Ranges header.
    /// </summary>
    public async Task<ProbeResult> ProbeAsync(RequestContext ctx, CancellationToken ct)
    {
        using var r = await GetAsync(ctx, ctx.Url, 0, 0, null, ct).ConfigureAwait(false);
        var m = r.Message;
        var ch = m.Content.Headers;
        string? etag = m.Headers.ETag?.ToString();
        string? lastMod = ch.LastModified?.UtcDateTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        string? ctype = ch.ContentType?.ToString();
        string? cdName = FileNames.FromContentDisposition(m);

        switch ((int)m.StatusCode)
        {
            case 206:
            {
                long total = ch.ContentRange?.Length ?? -1;
                return new ProbeResult(r.FinalUri, total, true, etag, lastMod, ctype, cdName, r.Redirects);
            }
            case 200:
            {
                long total = ch.ContentLength ?? -1;
                return new ProbeResult(r.FinalUri, total, false, etag, lastMod, ctype, cdName, r.Redirects);
            }
            case 416:
            {
                // bytes=0-0 is unsatisfiable only for an empty file.
                long len = ch.ContentRange?.Length ?? 0;
                if (len != 0) throw new InvalidResponseException("Server answered 416 for a satisfiable range");
                return new ProbeResult(r.FinalUri, 0, true, etag, lastMod, ctype, cdName, r.Redirects);
            }
            case 401:
            case 407:
                throw new AuthenticationRequiredException(m.StatusCode);
            default:
                if ((int)m.StatusCode >= 400)
                    throw new HttpStatusException(m.StatusCode, m.ReasonPhrase ?? "", RetryAfterOf(m));
                throw new InvalidResponseException($"Unexpected response {(int)m.StatusCode}");
        }
    }

    public static TimeSpan? RetryAfterOf(HttpResponseMessage m)
    {
        var ra = m.Headers.RetryAfter;
        if (ra?.Delta is { } d) return d;
        if (ra?.Date is { } date) { var span = date - DateTimeOffset.UtcNow; return span > TimeSpan.Zero ? span : TimeSpan.Zero; }
        return null;
    }

    public void Dispose() => _client.Dispose();
}
