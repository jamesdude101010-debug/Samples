using PocketPDF.Core.Abstractions;

namespace PocketPDF.Application.Launch;

/// <summary>
/// Holds launch requests (this process's own command line and forwarded ones) until the application can open documents, then opens them one request at a time through
/// the normal open pipeline. Requests are never dropped: before <see cref="MarkReady"/> they wait; after <see cref="Close"/> they are refused with a message, so the sender knows.
/// Platform-independent: the caller supplies how to open files, report problems, activate the window and run code on the UI thread.
/// </summary>
public sealed class LaunchCoordinator : IInstanceRequestHandler
{
    private readonly Func<IReadOnlyList<string>, Task> _open;
    private readonly Action<IReadOnlyList<string>> _report;
    private readonly Action _activate;
    private readonly Action<Action> _post;
    private readonly IAppLog? _log;
    private readonly object _gate = new();
    private readonly Queue<LaunchRequest> _queue = new();
    private bool _ready, _closed, _draining;

    public LaunchCoordinator(Func<IReadOnlyList<string>, Task> open, Action<IReadOnlyList<string>> reportProblems, Action activate, Action<Action> postToUi, IAppLog? log = null)
    {
        _open = open; _report = reportProblems; _activate = activate; _post = postToUi; _log = log;
    }

    public int Pending { get { lock (_gate) return _queue.Count + (_draining ? 1 : 0); } }
    public bool IsReady { get { lock (_gate) return _ready; } }

    /// <summary>Queues a request (the first instance's own command line uses this directly).</summary>
    public void Enqueue(LaunchRequest request)
    {
        lock (_gate) _queue.Enqueue(request);
        Kick();
    }

    public InstanceReply Receive(LaunchRequest request)
    {
        lock (_gate)
        {
            if (_closed) return new InstanceReply(false, "PocketPDF is closing, so the files were not opened.");
            _queue.Enqueue(request);
        }
        Kick();
        return new InstanceReply(true);
    }

    public void Activate()
    {
        lock (_gate) if (_closed) return;
        _post(_activate);
    }

    /// <summary>The window exists and documents can be opened: everything waiting is processed now.</summary>
    public void MarkReady()
    {
        lock (_gate) _ready = true;
        Kick();
    }

    /// <summary>The application is shutting down: queued requests are discarded and new ones refused.</summary>
    public void Close()
    {
        lock (_gate) { _closed = true; _queue.Clear(); }
    }

    private void Kick()
    {
        lock (_gate)
        {
            if (!_ready || _closed || _draining || _queue.Count == 0) return;
            _draining = true;
        }
        _post(() => _ = DrainAsync());
    }

    private async Task DrainAsync()
    {
        while (true)
        {
            LaunchRequest request;
            lock (_gate)
            {
                if (_closed || _queue.Count == 0) { _draining = false; return; }
                request = _queue.Dequeue();
            }
            try
            {
                var plan = LaunchParser.Parse(request.Arguments, request.WorkingDirectory);
                if (plan.Paths.Count > 0) await _open(plan.Paths).ConfigureAwait(true);
                if (plan.Problems.Count > 0) _report(plan.Problems);
            }
            catch (Exception ex)
            {
                _log?.Error("Opening files from a launch request failed", ex);
                try { _report(["The files from the command line could not be opened."]); } catch (Exception) { }
            }
        }
    }
}
