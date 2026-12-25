using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SwiftFetch.App.Core.Services;

namespace SwiftFetch.App.Services;

public sealed class BrowserBridgeServer : IAsyncDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private readonly Func<JsonObject, Task<JsonObject>> _handler;
    private Task? _server;
    public string PipeName { get; } = "SwiftFetch." + Environment.UserName;

    public BrowserBridgeServer(Func<JsonObject, Task<JsonObject>> handler) => _handler = handler;

    public void Start()
    {
        _server = Task.Run(RunAsync);
    }

    private async Task RunAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 16,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(_cts.Token);
                _ = HandleClientAsync(pipe);
            }
            catch (OperationCanceledException) { break; }
            catch { await Task.Delay(100, _cts.Token).ConfigureAwait(false); }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe)
    {
        try
        {
            var lengthBytes = new byte[4];
            await pipe.ReadExactlyAsync(lengthBytes);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(lengthBytes);
            if (length is 0 or > 1_048_576) return;
            var payload = new byte[length];
            await pipe.ReadExactlyAsync(payload);
            var request = JsonNode.Parse(Encoding.UTF8.GetString(payload))?.AsObject();
            if (request == null) return;
            var response = await _handler(request);
            var responseBytes = Encoding.UTF8.GetBytes(response.ToJsonString());
            var responseLength = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(responseLength, (uint)responseBytes.Length);
            await pipe.WriteAsync(responseLength);
            await pipe.WriteAsync(responseBytes);
            await pipe.FlushAsync();
        }
        catch { }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        // Do not await the accept loop here. Named-pipe cancellation can remain pending briefly on Windows,
        // and application shutdown must never block waiting for a browser connection.
        _cts.Dispose();
    }
}
