using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using SwiftFetch.Engine.Errors;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.Engine.Core;

public static class RetryPolicy
{
    /// <summary>Exponential back-off with +-20% jitter. attempt is 1-based.</summary>
    public static TimeSpan Delay(EngineOptions o, int attempt, TimeSpan? serverHint = null)
    {
        double ms = o.RetryBaseDelay.TotalMilliseconds * Math.Pow(2, Math.Max(0, attempt - 1));
        ms = Math.Min(ms, o.RetryMaxDelay.TotalMilliseconds);
        ms *= 0.8 + Random.Shared.NextDouble() * 0.4;
        var delay = TimeSpan.FromMilliseconds(ms);
        if (serverHint is { } hint && hint > delay) delay = hint < o.RetryMaxDelay ? hint : o.RetryMaxDelay;
        return delay;
    }

    /// <summary>True when trying again could plausibly succeed (network trouble, 5xx, stalls).</summary>
    public static bool IsTransient(Exception ex) => ex switch
    {
        OperationCanceledException => false,
        DownloadException d => d.IsTransient,
        HttpRequestException h => !IsTlsFailure(h),
        TimeoutException => true,
        SocketException => true,
        IOException => true,
        _ => false
    };

    private static bool IsTlsFailure(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is AuthenticationException) return true;
        return false;
    }

    public static string Describe(Exception ex)
    {
        if (ex is HttpRequestException h && IsTlsFailure(h)) return "TLS/certificate error: " + Innermost(h).Message;
        if (ex is HttpRequestException) return "Network error: " + Innermost(ex).Message;
        return ex.Message;
    }

    private static Exception Innermost(Exception e) { while (e.InnerException != null) e = e.InnerException; return e; }
}
