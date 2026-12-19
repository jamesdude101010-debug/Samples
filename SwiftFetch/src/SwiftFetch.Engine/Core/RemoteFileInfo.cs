using System.Net;
using System.Net.Http;
using SwiftFetch.Engine.Errors;

namespace SwiftFetch.Engine.Core;

/// <summary>What a server tells us about a URL before we commit to downloading it.</summary>
public sealed record RemoteFileInfo(
    Uri FinalUri,
    long Size,                 // -1 = unknown
    bool AcceptsRanges,
    string? ContentType,
    string SuggestedFileName,
    string? ETag,
    string? LastModified);

/// <summary>Turns low-level exceptions into the one-line explanations shown in dialogs.</summary>
public static class ProbeErrors
{
    public static string Describe(Exception ex) => ex switch
    {
        AuthenticationRequiredException => "The server requires a login and password (HTTP 401/407). Tick \"Use authorization\" and enter them.",
        HttpStatusException { StatusCode: HttpStatusCode.NotFound or HttpStatusCode.Gone } h => $"The file was not found on the server ({(int)h.StatusCode}).",
        HttpStatusException { StatusCode: HttpStatusCode.Forbidden } => "The server refused access to this file (403). It may need a referrer, cookies or a login.",
        HttpStatusException h => $"The server answered {(int)h.StatusCode} {h.Message}.",
        TooManyRedirectsException => "The address redirects too many times.",
        TimeoutException => "The server did not answer in time.",
        HttpRequestException h when IsTls(h) => "A secure (TLS) connection could not be established: the server's certificate is not trusted.",
        HttpRequestException h => "Cannot connect to the server: " + Innermost(h).Message,
        IOException io => "Connection lost: " + io.Message,
        DownloadException d => d.Message,
        _ => ex.Message
    };

    private static bool IsTls(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is System.Security.Authentication.AuthenticationException) return true;
        return false;
    }

    private static Exception Innermost(Exception e) { while (e.InnerException != null) e = e.InnerException; return e; }
}
