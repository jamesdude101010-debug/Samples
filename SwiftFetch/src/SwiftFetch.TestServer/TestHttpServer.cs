using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SwiftFetch.TestServer;

/// <summary>
/// A small real HTTP/1.1 server on raw sockets (one request per connection) built for testing download clients:
/// range / no-range, unknown length, throttling, abrupt resets, stalls, outages, auth, redirects, HTTPS.
/// </summary>
public sealed class TestHttpServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly bool _https;
    private readonly X509Certificate2? _cert;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, ServedResource> _resources = new(StringComparer.Ordinal);
    private readonly List<RequestLogEntry> _log = new();
    private readonly object _lock = new();
    private readonly HashSet<TcpClient> _clients = new();
    private Task? _acceptLoop;
    private volatile bool _outage;

    public TestHttpServer(bool https = false, int port = 0)
    {
        _https = https;
        if (https) _cert = CreateSelfSignedCertificate();
        _listener = new TcpListener(IPAddress.Loopback, port);
    }

    /// <summary>Optional dynamic resources (used by the stand-alone CLI): path+query → resource.</summary>
    public Func<string, ServedResource?>? Fallback { get; set; }

    public int Port { get; private set; }
    public Uri BaseUri => new($"{(_https ? "https" : "http")}://127.0.0.1:{Port}/");
    public Uri UrlFor(string path) => new(BaseUri, path.TrimStart('/'));

    public TestHttpServer Start()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
        return this;
    }

    public ServedResource Add(string path, ServedResource resource)
    {
        lock (_lock) _resources["/" + path.TrimStart('/')] = resource;
        return resource;
    }

    public ServedResource AddGenerated(string path, long length, int seed = 1, Action<ServedResource>? configure = null)
    {
        var r = new ServedResource { Length = length, Seed = seed };
        configure?.Invoke(r);
        return Add(path, r);
    }

    public IReadOnlyList<RequestLogEntry> Requests { get { lock (_lock) return _log.ToList(); } }
    public IReadOnlyList<RequestLogEntry> RequestsFor(string path)
    { lock (_lock) return _log.Where(r => r.Path == "/" + path.TrimStart('/')).ToList(); }
    public void ClearLog() { lock (_lock) _log.Clear(); }

    /// <summary>Simulates a network outage: live connections are reset and new ones are closed immediately.</summary>
    public void SetOutage(bool on)
    {
        _outage = on;
        if (!on) return;
        List<TcpClient> victims;
        lock (_lock) victims = _clients.ToList();
        foreach (var c in victims) Abort(c);
    }

    private static void Abort(TcpClient c)
    {
        try { c.LingerState = new LingerOption(true, 0); c.Close(); } catch { }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token).ConfigureAwait(false); }
            catch { return; }
            if (_outage) { Abort(client); continue; }
            lock (_lock) _clients.Add(client);
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        try
        {
            client.NoDelay = true;
            Stream stream = client.GetStream();
            if (_https)
            {
                var ssl = new SslStream(stream, false);
                await ssl.AuthenticateAsServerAsync(_cert!).ConfigureAwait(false);
                stream = ssl;
            }
            using var _ = stream;
            await ServeOneAsync(client, stream).ConfigureAwait(false);
        }
        catch { /* client went away, TLS rejected, outage… all expected in fault tests */ }
        finally
        {
            lock (_lock) _clients.Remove(client);
            try { client.Close(); } catch { }
        }
    }

    private static async Task<(string Method, string Target, Dictionary<string, string> Headers)?> ReadRequestAsync(Stream s, CancellationToken ct)
    {
        var sb = new StringBuilder();
        var one = new byte[1];
        while (sb.Length < 32 * 1024)
        {
            int n = await s.ReadAsync(one, ct).ConfigureAwait(false);
            if (n == 0) return null;
            sb.Append((char)one[0]);
            if (sb.Length >= 4 && sb[^4] == '\r' && sb[^3] == '\n' && sb[^2] == '\r' && sb[^1] == '\n') break;
        }
        var lines = sb.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0) return null;
        var first = lines[0].Split(' ');
        if (first.Length < 2) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in lines.Skip(1))
        {
            int c = l.IndexOf(':');
            if (c > 0) headers[l[..c].Trim()] = l[(c + 1)..].Trim();
        }
        return (first[0], first[1], headers);
    }

    private async Task ServeOneAsync(TcpClient client, Stream stream)
    {
        var ct = _cts.Token;
        var req = await ReadRequestAsync(stream, ct).ConfigureAwait(false);
        if (req == null) return;
        var (method, target, h) = req.Value;
        string path = target.Contains('?') ? target[..target.IndexOf('?')] : target;

        h.TryGetValue("Range", out var range);
        h.TryGetValue("If-Range", out var ifRange);
        h.TryGetValue("Referer", out var referer);
        h.TryGetValue("Cookie", out var cookie);
        h.TryGetValue("User-Agent", out var ua);
        var entry = new RequestLogEntry(DateTime.UtcNow, method, path, range, ifRange, referer, cookie, h.ContainsKey("Authorization"), ua);
        lock (_lock) _log.Add(entry);

        ServedResource? res;
        lock (_lock) _resources.TryGetValue(path, out res);
        res ??= Fallback?.Invoke(target);
        if (res == null) { await WriteSimpleAsync(stream, 404, "Not Found", entry).ConfigureAwait(false); return; }

        int n = Interlocked.Increment(ref res.RequestCounter);
        int active = Interlocked.Increment(ref res.Active);
        try
        {
            int seenMax;
            do { seenMax = Volatile.Read(ref res.MaxActive); } while (active > seenMax && Interlocked.CompareExchange(ref res.MaxActive, active, seenMax) != seenMax);

            if (res.MaxConcurrentRequests > 0 && active > res.MaxConcurrentRequests)
            { await WriteSimpleAsync(stream, 503, "Service Unavailable", entry, "Retry-After: 0\r\n").ConfigureAwait(false); return; }
            if (n <= res.FailFirstRequests)
            { await WriteSimpleAsync(stream, res.FailStatus, "Injected Failure", entry).ConfigureAwait(false); return; }

            if (res.RequireUser != null)
            {
                var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{res.RequireUser}:{res.RequirePassword}"));
                if (!h.TryGetValue("Authorization", out var auth) || auth != expected)
                { await WriteSimpleAsync(stream, 401, "Unauthorized", entry, "WWW-Authenticate: Basic realm=\"test\"\r\n").ConfigureAwait(false); return; }
            }
            if (res.RequireReferer != null && referer != res.RequireReferer)
            { await WriteSimpleAsync(stream, 403, "Forbidden", entry).ConfigureAwait(false); return; }
            if (res.RequireCookie != null && (cookie == null || !cookie.Contains(res.RequireCookie)))
            { await WriteSimpleAsync(stream, 403, "Forbidden", entry).ConfigureAwait(false); return; }

            if (res.RedirectTo != null)
            { await WriteSimpleAsync(stream, res.RedirectStatus, "Redirect", entry, $"Location: {res.RedirectTo}\r\n").ConfigureAwait(false); return; }
            if (res.StatusOverride is { } so)
            { await WriteSimpleAsync(stream, so, "Override", entry).ConfigureAwait(false); return; }

            if (res.FirstByteDelay > TimeSpan.Zero) await Task.Delay(res.FirstByteDelay, ct).ConfigureAwait(false);
            await WriteResourceAsync(client, stream, method, res, res.HonorRangeForFirstRequests > 0 && n > res.HonorRangeForFirstRequests ? null : range, ifRange, entry, ct).ConfigureAwait(false);
        }
        finally { Interlocked.Decrement(ref res.Active); }
    }

    private static async Task WriteSimpleAsync(Stream s, int status, string reason, RequestLogEntry entry, string extra = "")
    {
        entry.Status = status;
        var body = Encoding.ASCII.GetBytes(reason);
        var head = $"HTTP/1.1 {status} {reason}\r\n{extra}Content-Type: text/plain\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(head)).ConfigureAwait(false);
        await s.WriteAsync(body).ConfigureAwait(false);
        await s.FlushAsync().ConfigureAwait(false);
    }

    private async Task WriteResourceAsync(TcpClient client, Stream s, string method, ServedResource r, string? rangeHeader, string? ifRange, RequestLogEntry entry, CancellationToken ct)
    {
        long len = r.EffectiveLength;
        bool known = !r.UnknownLength;
        long start = 0, end = len - 1;
        bool partial = false;

        // If-Range: honour only when it matches our current validator.
        bool ifRangeOk = ifRange == null ||
                         (r.ETag != null && ifRange == r.ETag) ||
                         (r.LastModified != null && ifRange == r.LastModified.Value.UtcDateTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture));

        if (r.SupportsRange && known && rangeHeader != null && ifRangeOk && rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) && !rangeHeader.Contains(','))
        {
            var spec = rangeHeader[6..].Trim();
            int dash = spec.IndexOf('-');
            string a = spec[..dash], b = spec[(dash + 1)..];
            if (a.Length == 0)
            {
                long suffix = long.Parse(b);
                start = Math.Max(0, len - suffix); end = len - 1;
            }
            else
            {
                start = long.Parse(a);
                end = b.Length == 0 ? len - 1 : Math.Min(long.Parse(b), len - 1);
            }
            if (start >= len || start > end)
            {
                entry.Status = 416;
                var h416 = $"HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: bytes */{len}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                await s.WriteAsync(Encoding.ASCII.GetBytes(h416), ct).ConfigureAwait(false);
                return;
            }
            partial = true;
        }

        long bodyLen = end - start + 1;
        var sb = new StringBuilder();
        sb.Append(partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
        sb.Append($"Content-Type: {r.ContentType}\r\n");
        if (r.SupportsRange && r.AdvertiseAcceptRanges && known) sb.Append("Accept-Ranges: bytes\r\n");
        else if (r.AdvertiseAcceptRanges && !r.SupportsRange) sb.Append("Accept-Ranges: none\r\n");
        if (r.ETag != null) sb.Append($"ETag: {r.ETag}\r\n");
        if (r.LastModified != null) sb.Append($"Last-Modified: {r.LastModified.Value.UtcDateTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}\r\n");
        if (r.ContentDisposition != null) sb.Append($"Content-Disposition: {r.ContentDisposition}\r\n");
        if (partial) sb.Append($"Content-Range: bytes {start}-{end}/{len}\r\n");
        bool chunked = false;
        if (known) sb.Append($"Content-Length: {bodyLen}\r\n");
        else if (r.UnknownMode == UnknownLengthMode.Chunked) { sb.Append("Transfer-Encoding: chunked\r\n"); chunked = true; }
        sb.Append("Connection: close\r\n\r\n");
        entry.Status = partial ? 206 : 200;
        await s.WriteAsync(Encoding.UTF8.GetBytes(sb.ToString()), ct).ConfigureAwait(false);
        await s.FlushAsync(ct).ConfigureAwait(false);
        if (method == "HEAD") return;

        // fault selection for this request
        bool drop = r.DropAfterBodyBytes > 0 && Interlocked.Increment(ref r.DropCounter) <= r.DropFirstRequests;
        bool stall = r.StallAfterBodyBytes > 0 && Interlocked.Increment(ref r.StallCounter) <= r.StallFirstRequests;
        long bps = r.BytesPerSecondForStart?.Invoke(start) ?? r.BytesPerSecond;

        var buf = new byte[32 * 1024];
        long sent = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        long total = known ? bodyLen : len;       // unknown-length resources still have a real byte count to produce
        long position = start;
        while (sent < total)
        {
            if (_outage) { Abort(client); return; }
            int n = (int)Math.Min(buf.Length, total - sent);
            if (drop) n = (int)Math.Min(n, Math.Max(0, r.DropAfterBodyBytes - sent));
            if (stall) n = (int)Math.Min(n, Math.Max(0, r.StallAfterBodyBytes - sent));
            if (drop && n == 0) { entry.BodyBytesSent = sent; Abort(client); return; }
            if (stall && n == 0) { entry.BodyBytesSent = sent; await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false); return; }

            if (r.Content != null) Array.Copy(r.Content, position, buf, 0, n); else ContentGenerator.Fill(buf.AsSpan(0, n), position, r.Seed);
            if (chunked) await s.WriteAsync(Encoding.ASCII.GetBytes(n.ToString("x") + "\r\n"), ct).ConfigureAwait(false);
            await s.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
            if (chunked) await s.WriteAsync("\r\n"u8.ToArray(), ct).ConfigureAwait(false);
            sent += n; position += n;
            entry.BodyBytesSent = sent;

            if (bps > 0)
            {
                double expectedSeconds = (double)sent / bps;
                double ahead = expectedSeconds - clock.Elapsed.TotalSeconds;
                if (ahead > 0.005) { await s.FlushAsync(ct).ConfigureAwait(false); await Task.Delay(TimeSpan.FromSeconds(ahead), ct).ConfigureAwait(false); }
            }
        }
        if (chunked) await s.WriteAsync("0\r\n\r\n"u8.ToArray(), ct).ConfigureAwait(false);
        await s.FlushAsync(ct).ConfigureAwait(false);
    }

    private static X509Certificate2 CreateSelfSignedCertificate()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost"); san.AddIpAddress(IPAddress.Loopback);
        req.CertificateExtensions.Add(san.Build());
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        // Round-trip through PFX so the private key is usable by SslStream on every platform (Windows needs this).
        return new X509Certificate2(cert.Export(X509ContentType.Pfx), (string?)null, X509KeyStorageFlags.Exportable);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { _listener.Stop(); } catch { }
        List<TcpClient> all; lock (_lock) all = _clients.ToList();
        foreach (var c in all) Abort(c);
        if (_acceptLoop != null) { try { await _acceptLoop.ConfigureAwait(false); } catch { } }
        _cert?.Dispose();
    }
}
