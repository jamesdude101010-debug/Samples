using System.Buffers.Binary;
using System.Text.Json;

namespace PocketPDF.Core.Pdf;

public static class WorkerOps
{
    public const string Init = "init", Ping = "ping", Open = "open", Close = "close", Shutdown = "shutdown", PageSize = "pagesize", Render = "render", Search = "search", Outline = "outline";
    // Accepted only by a worker that was started with --test-hooks. The application never starts one that way.
    public const string TestCrash = "test.crash", TestCrashAfter = "test.crashafter", TestFailFast = "test.failfast", TestHang = "test.hang", TestSlow = "test.slow", TestGarbage = "test.garbage", TestWrongId = "test.wrongid", TestAlloc = "test.alloc", TestSpawn = "test.spawn", TestJobLimits = "test.joblimits", TestAllocFatal = "test.allocfatal";
}

/// <summary>One request. Passwords travel here and nowhere else: never in the command line, a log or ToString.</summary>
public sealed record WorkerRequest(
    int Id, string Op,
    string? Path = null, string? Password = null,
    string? LibraryPath = null, string? LibrarySha256 = null,
    int DocumentId = 0, long MaxFileBytes = 0, int MaxDocuments = 0, int Milliseconds = 0,
    long MaxAggregateBytes = 0, long Bytes = 0, long RequiredJobMemoryBytes = 0,
    int PageIndex = 0, double Scale = 1.0, int QuarterTurns = 0, string? SharedName = null, int Width = 0, int Height = 0, int Stride = 0, long MaxBitmapBytes = 0,
    string? Query = null, int SearchOptions = 0, int OutlineStart = 0)
{
    public override string ToString() => $"WorkerRequest(Id={Id}, Op={Op})";   // never the password, the path or the search text
}

public sealed record WorkerResponse(
    int Id, bool Ok, PdfErrorCode Error = PdfErrorCode.None,
    int DocumentId = 0, int PageCount = 0, int OpenDocuments = 0, long NativeBytes = 0, bool EngineReady = false, int ProcessId = 0, int Generation = 0,
    long JobLimitBytes = 0, long JobPeakBytes = 0, int JobActiveProcesses = 0, uint JobFlags = 0, int JobActiveProcessLimit = 0,
    double PageWidthPoints = 0, double PageHeightPoints = 0, int Width = 0, int Height = 0, int Stride = 0,
    int HitCount = 0, bool Truncated = false, int[]? RectCounts = null, double[]? Rects = null,
    // Outline slice, parallel arrays in document order. The titles are display text only: nothing in them is ever opened, run or sent anywhere.
    int[]? OutlineDepths = null, int[]? OutlinePages = null, string[]? OutlineTitles = null, int OutlineNext = -1, int OutlineTotal = 0)
{
    public override string ToString() => $"WorkerResponse(Id={Id}, Ok={Ok}, Error={Error})";
}

/// <summary>Length-prefixed JSON. The size limit is checked before anything is allocated.</summary>
public static class Wire
{
    public const int MaxMessageBytes = 64 * 1024;   // requests and responses are small; pixels never use the pipe (they travel in shared memory)

    public static async Task WriteAsync<T>(Stream stream, T message, CancellationToken ct)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        if (body.Length > MaxMessageBytes) throw new InvalidDataException("message too large");
        var frame = new byte[4 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, body.Length);
        body.CopyTo(frame, 4);
        await stream.WriteAsync(frame, ct).ConfigureAwait(false);   // one write, so frames never interleave
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<T> ReadAsync<T>(Stream stream, CancellationToken ct)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, ct).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 2 or > MaxMessageBytes) throw new InvalidDataException("bad message length");
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, ct).ConfigureAwait(false);
        try { return JsonSerializer.Deserialize<T>(body) ?? throw new InvalidDataException("empty message"); }
        catch (JsonException) { throw new InvalidDataException("malformed message"); }
    }
}
