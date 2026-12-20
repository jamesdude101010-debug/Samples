using System.IO.Pipes;

namespace PocketPDF.Application.Launch;

public enum ForwardStatus
{
    /// <summary>The running instance confirmed that it received the request and queued it. It has not necessarily opened the files yet.</summary>
    Forwarded,
    /// <summary>The running instance answered and refused (for example it is closing).</summary>
    Refused,
    /// <summary>No running instance could be reached before the deadline.</summary>
    Unreachable,
    /// <summary>The request was sent but no valid answer came back. The files may or may not have been received.</summary>
    NoAnswer,
}

public sealed record ForwardResult(ForwardStatus Status, string Message)
{
    public bool Succeeded => Status == ForwardStatus.Forwarded;
}

/// <summary>Sends this launch's request to the running instance. Never reports success unless the instance confirmed receipt.</summary>
public static class InstanceClient
{
    public static async Task<ForwardResult> ForwardAsync(string pipeName, LaunchRequest request, TimeSpan connectDeadline, TimeSpan replyTimeout,
        Action<int>? serverProcessKnown = null, CancellationToken ct = default)
    {
        byte[] frame;
        try { frame = InstanceProtocol.Encode(new WireRequest(InstanceProtocol.Version, request.WorkingDirectory, [.. request.Arguments])); }
        catch (InvalidOperationException) { return new(ForwardStatus.Refused, "The list of files is too long to send to the running PocketPDF."); }

        var deadline = DateTime.UtcNow + connectDeadline;
        var delay = 50;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var connected = false;
            try
            {
                var remaining = deadline - DateTime.UtcNow;
                await client.ConnectAsync((int)Math.Clamp(remaining.TotalMilliseconds, 1, 1000), ct).ConfigureAwait(false);
                connected = true;
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
            {
                client.Dispose();
                // The first instance may still be starting: its pipe appears shortly after it takes the single-instance lock, so keep trying until the deadline.
                if (DateTime.UtcNow >= deadline)
                    return new(ForwardStatus.Unreachable, "PocketPDF is already running but did not accept the request. If it is still starting, wait a moment and try again; otherwise close it from Task Manager and start it again.");
                await Task.Delay(delay, ct).ConfigureAwait(false);
                delay = Math.Min(delay * 2, 400);
            }
            if (!connected) continue;

            // After the request is written it is not retried: a lost answer must not turn into the files being opened twice.
            using (client)
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(replyTimeout);
                    await client.WriteAsync(frame, timeout.Token).ConfigureAwait(false);
                    await client.FlushAsync(timeout.Token).ConfigureAwait(false);
                    var reply = await InstanceProtocol.ReadAsync<WireReply>(client, timeout.Token).ConfigureAwait(false);
                    if (reply is null || reply.V != InstanceProtocol.Version) return new(ForwardStatus.NoAnswer, "The running PocketPDF gave an answer that could not be understood. The files may not have been opened.");
                    if (reply.Pid > 0) { try { serverProcessKnown?.Invoke(reply.Pid); } catch (Exception) { /* focus permission is a courtesy */ } }
                    return reply.Status == "accepted"
                        ? new(ForwardStatus.Forwarded, "Sent to the running PocketPDF.")
                        : new(ForwardStatus.Refused, string.IsNullOrWhiteSpace(reply.Message) ? "The running PocketPDF did not accept the request." : reply.Message);
                }
                catch (Exception ex) when (ex is IOException or EndOfStreamException or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException)
                {
                    if (ct.IsCancellationRequested) throw;
                    return new(ForwardStatus.NoAnswer, "The running PocketPDF stopped answering (it may have been closing). The files may not have been opened; start PocketPDF again if it is gone.");
                }
            }
        }
    }
}
