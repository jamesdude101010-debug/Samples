using System.Text.Json;

namespace PocketPDF.Application.Launch;

public sealed record InstanceReply(bool Accepted, string? Message = null);

internal sealed record WireRequest(int V, string? Cwd, string[]? Args);
internal sealed record WireReply(int V, string Status, int Pid, string? Message);

/// <summary>Length-prefixed JSON frames: 4 bytes little-endian length, then UTF-8 JSON. Both directions are capped so a broken or hostile peer cannot make the reader allocate without limit.</summary>
internal static class InstanceProtocol
{
    public const int Version = 1;
    public const int MaxFrameBytes = 4 * 1024 * 1024;

    public static byte[] Encode<T>(T message)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(message);
        if (json.Length > MaxFrameBytes) throw new InvalidOperationException("The request is too large.");
        var frame = new byte[4 + json.Length];
        BitConverter.TryWriteBytes(frame.AsSpan(0, 4), json.Length);
        json.CopyTo(frame, 4);
        return frame;
    }

    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken ct) where T : class
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, ct).ConfigureAwait(false);
        var length = BitConverter.ToInt32(header);
        if (length <= 0 || length > MaxFrameBytes) throw new InvalidDataException("Bad frame length.");
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(body);
    }
}
