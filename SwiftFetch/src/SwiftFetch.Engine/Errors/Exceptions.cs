using System.Net;

namespace SwiftFetch.Engine.Errors;

public class DownloadException : Exception
{
    public DownloadException(string message, Exception? inner = null, bool transient = false) : base(message, inner)
        => IsTransient = transient;
    public bool IsTransient { get; }
}

public sealed class HttpStatusException : DownloadException
{
    public HttpStatusException(HttpStatusCode status, string reason, TimeSpan? retryAfter = null)
        : base($"Server returned {(int)status} {reason}", null, IsStatusTransient(status))
    {
        StatusCode = status;
        RetryAfter = retryAfter;
    }
    public HttpStatusCode StatusCode { get; }
    public TimeSpan? RetryAfter { get; }
    public static bool IsStatusTransient(HttpStatusCode s) =>
        s == HttpStatusCode.RequestTimeout || (int)s == 429 || ((int)s >= 500 && s != HttpStatusCode.NotImplemented && s != HttpStatusCode.HttpVersionNotSupported);
}

public sealed class AuthenticationRequiredException : DownloadException
{
    public AuthenticationRequiredException(HttpStatusCode status) : base($"Authentication required ({(int)status})") { }
}

/// <summary>The remote file is no longer the one the partial data came from.</summary>
public sealed class ResourceChangedException : DownloadException
{
    public ResourceChangedException(string message) : base(message) { }
}

/// <summary>The server answered a Range request with a full 200 response although the probe said ranges work.</summary>
public sealed class RangeNotHonoredException : DownloadException
{
    public RangeNotHonoredException() : base("Server ignored the Range header") { }
}

public sealed class InsufficientDiskSpaceException : DownloadException
{
    public InsufficientDiskSpaceException(long needed, long available)
        : base($"Not enough disk space: need {needed:N0} bytes, {available:N0} available") { }
}

public sealed class IntegrityException : DownloadException
{
    public IntegrityException(string message) : base(message) { }
}

public sealed class TooManyRedirectsException : DownloadException
{
    public TooManyRedirectsException(int max) : base($"Too many redirects (more than {max})") { }
}

public sealed class DiskWriteException : DownloadException
{
    public DiskWriteException(string path, Exception inner) : base($"Cannot write to '{path}': {inner.Message}", inner) { }
}

/// <summary>The stream ended before the expected number of bytes arrived. Retryable.</summary>
public sealed class IncompleteDataException : DownloadException
{
    public IncompleteDataException(string message) : base(message, null, true) { }
}

public sealed class InvalidResponseException : DownloadException
{
    public InvalidResponseException(string message) : base(message) { }
}
