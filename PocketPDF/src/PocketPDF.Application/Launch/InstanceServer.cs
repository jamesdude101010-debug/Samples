using System.IO.Pipes;
using PocketPDF.Core.Abstractions;

namespace PocketPDF.Application.Launch;

/// <summary>Implemented by whoever owns the running application. <see cref="Receive"/> must only queue work and return quickly; <see cref="Activate"/> brings the window forward.</summary>
public interface IInstanceRequestHandler
{
    InstanceReply Receive(LaunchRequest request);
    void Activate();
}

/// <summary>
/// Listens on a per-user local named pipe for later launches of PocketPDF. The reply means "received and queued", never "opened": opening happens afterwards on the UI
/// thread and its problems are shown there. After replying, the server waits for the sender to finish (so the sender can first allow this process to take focus) and then asks the handler to activate.
/// </summary>
public sealed class InstanceServer : IDisposable
{
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SenderGrace = TimeSpan.FromSeconds(2);

    private readonly string _pipeName;
    private readonly IInstanceRequestHandler _handler;
    private readonly IAppLog? _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _gate = new();
    private readonly List<Task> _connections = [];
    private NamedPipeServerStream? _listening;
    private Task? _loop;
    private bool _disposed;

    public InstanceServer(string pipeName, IInstanceRequestHandler handler, IAppLog? log = null)
    {
        _pipeName = pipeName; _handler = handler; _log = log;
    }

    /// <summary>Creates the pipe before returning, so a launch that starts right afterwards finds it.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(InstanceServer));
            if (_loop is not null) return;
            _listening = Create();
            _loop = Task.Run(AcceptLoopAsync);
        }
    }

    private NamedPipeServerStream Create() => new(_pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);   // only the same Windows user can connect

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            NamedPipeServerStream? stream;
            lock (_gate) { stream = _listening; _listening = null; }
            if (stream is null) return;
            try
            {
                await stream.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                lock (_gate)
                {
                    if (_disposed) { stream.Dispose(); return; }
                    _listening = Create();                      // the next sender can connect while this one is handled
                    _connections.Add(HandleAsync(stream));
                    _connections.RemoveAll(t => t.IsCompleted);
                }
            }
            catch (OperationCanceledException) { stream.Dispose(); return; }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or UnauthorizedAccessException)
            {
                stream.Dispose();
                if (_stop.IsCancellationRequested) return;
                _log?.Warn($"The instance pipe failed ({ex.GetType().Name}); listening again.");
                lock (_gate) { if (_disposed) return; try { _listening = Create(); } catch (Exception) { return; } }
                try { await Task.Delay(200, _stop.Token).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
            }
        }
    }

    private async Task HandleAsync(NamedPipeServerStream stream)
    {
        var accepted = false;
        try
        {
            using (stream)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                timeout.CancelAfter(ReadTimeout);
                WireRequest? wire = null;
                try { wire = await InstanceProtocol.ReadAsync<WireRequest>(stream, timeout.Token).ConfigureAwait(false); }
                catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or EndOfStreamException or OperationCanceledException or IOException)
                { _log?.Warn($"A launch request could not be read ({ex.GetType().Name})."); }

                InstanceReply reply;
                if (wire is null || wire.V != InstanceProtocol.Version || wire.Args is null || wire.Args.Length > LaunchParser.MaxArguments + 1)
                    reply = new InstanceReply(false, "The request was not understood.");
                else
                {
                    try { reply = _handler.Receive(new LaunchRequest(wire.Cwd ?? "", wire.Args)); }
                    catch (Exception ex) { _log?.Error("Handling a launch request failed", ex); reply = new InstanceReply(false, "PocketPDF could not accept the request."); }
                }
                accepted = reply.Accepted;
                var frame = InstanceProtocol.Encode(new WireReply(InstanceProtocol.Version, reply.Accepted ? "accepted" : "rejected", Environment.ProcessId, reply.Message));
                using var write = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                write.CancelAfter(ReadTimeout);
                await stream.WriteAsync(frame, write.Token).ConfigureAwait(false);
                await stream.FlushAsync(write.Token).ConfigureAwait(false);

                if (accepted)
                {
                    // The sender may now allow this process to take the foreground; it closes the pipe when done (or the grace period ends).
                    using var grace = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                    grace.CancelAfter(SenderGrace);
                    try { await stream.ReadAsync(new byte[1], grace.Token).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            _log?.Warn($"A launch connection ended early ({ex.GetType().Name}).");
        }
        if (accepted && !_stop.IsCancellationRequested)
        {
            try { _handler.Activate(); } catch (Exception ex) { _log?.Error("Bringing the window forward failed", ex); }
        }
    }

    public void Dispose()
    {
        Task[] pending;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _stop.Cancel();
            _listening?.Dispose(); _listening = null;
            pending = _connections.ToArray();
        }
        try { Task.WaitAll([.. pending, .. (_loop is null ? [] : new[] { _loop })], TimeSpan.FromSeconds(3)); } catch (AggregateException) { }
        _stop.Dispose();
    }
}
