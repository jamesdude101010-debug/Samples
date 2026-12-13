using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
namespace S2Spike;

internal sealed record Request(int Id, string Op, string? Path = null, string? Password = null, int Page = 0, double Scale = 1, string? Map = null);
internal sealed record Response(int Id, bool Ok, string? Error = null, int Pages = 0, int Width = 0, int Height = 0, string? Text = null, double Ms = 0);

/// <summary>Length-prefixed JSON with a hard size limit. Pixels never go through the pipe.</summary>
internal static class Wire
{
    public const int MaxMessage = 4 * 1024 * 1024;
    public static async Task Write<T>(Stream s, T value, CancellationToken ct)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(value);
        if (body.Length > MaxMessage) throw new InvalidDataException("message too large");
        var length = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(length, body.Length);
        await s.WriteAsync(length, ct); await s.WriteAsync(body, ct); await s.FlushAsync(ct);
    }
    public static async Task<T> Read<T>(Stream s, CancellationToken ct)
    {
        var length = new byte[4]; await s.ReadExactlyAsync(length, ct);
        var n = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (n is < 1 or > MaxMessage) throw new InvalidDataException("bad message length");
        var body = new byte[n]; await s.ReadExactlyAsync(body, ct);
        return JsonSerializer.Deserialize<T>(body) ?? throw new InvalidDataException("empty message");
    }
}

/// <summary>Named map on Windows; a file in /dev/shm elsewhere (named maps are Windows-only in .NET).</summary>
internal sealed class SharedBuffer : IDisposable
{
    private readonly MemoryMappedFile _map; private readonly string? _owned;
    public MemoryMappedViewAccessor View { get; }
    private SharedBuffer(MemoryMappedFile map, string? owned, long size) { _map = map; _owned = owned; View = map.CreateViewAccessor(0, size); }
    private static string ShmPath(string name) => Path.Combine("/dev/shm", name);
    public static SharedBuffer Create(string name, long size)
    {
        if (OperatingSystem.IsWindows()) return new(MemoryMappedFile.CreateNew(name, size), null, size);
        var path = ShmPath(name);
        using (var f = new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite })) f.SetLength(size);
        return new(MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, size), path, size);
    }
    public static SharedBuffer Open(string name, long size) => OperatingSystem.IsWindows()
        ? new(MemoryMappedFile.OpenExisting(name), null, size)
        : new(MemoryMappedFile.CreateFromFile(ShmPath(name), FileMode.Open, null, size), null, size);
    public void Dispose() { View.Dispose(); _map.Dispose(); if (_owned != null) File.Delete(_owned); }
}

internal static class WorkerProcess
{
    public const long BufferSize = 64L * 1024 * 1024;

    /// <summary>Worker side. One request at a time on one thread, so PDFium is never entered concurrently.</summary>
    public static void Serve(string pipeName)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
        pipe.Connect(10_000);
        PdfDocument? document = null;
        while (true)
        {
            Request q;
            try { q = Wire.Read<Request>(pipe, default).GetAwaiter().GetResult(); }
            catch (EndOfStreamException) { break; }          // host went away: exit
            var watch = Stopwatch.StartNew();
            Response a;
            try
            {
                switch (q.Op)
                {
                    case "ping": a = new(q.Id, true); break;
                    case "open":
                        document?.Dispose(); document = null;
                        document = PdfDocument.Open(File.ReadAllBytes(q.Path!), q.Password);
                        a = new(q.Id, true, Pages: document.PageCount); break;
                    case "render": a = Render(q, document ?? throw new InvalidOperationException("no document")); break;
                    case "text": a = new(q.Id, true, Text: (document ?? throw new InvalidOperationException("no document")).Text(q.Page)); break;
                    case "crash": Environment.FailFast("spike: deliberate worker crash"); return;
                    case "hang": Thread.Sleep(Timeout.Infinite); return;
                    case "allocate":                          // used to test a Windows job-object memory limit
                        var blocks = new List<nint>(); var mb = 0;
                        try { for (; mb < 2048; mb += 64) { var p = Marshal.AllocHGlobal(64 << 20); for (var o = 0; o < 64 << 20; o += 4096) Marshal.WriteByte(p, o, 1); blocks.Add(p); } }
                        catch (OutOfMemoryException) { }
                        foreach (var p in blocks) Marshal.FreeHGlobal(p);
                        a = new(q.Id, true, Pages: mb); break;
                    default: a = new(q.Id, false, "unknown operation"); break;
                }
            }
            catch (PdfException e) { a = new(q.Id, false, $"pdf:{e.Code}:{e.Message}"); }
            catch (Exception e) { a = new(q.Id, false, e.GetType().Name); }   // no paths or content in errors
            Wire.Write(pipe, a with { Ms = watch.Elapsed.TotalMilliseconds }, default).GetAwaiter().GetResult();
        }
        document?.Dispose();
    }

    private static unsafe Response Render(Request q, PdfDocument document)
    {
        var (w, h) = PdfDocument.PixelSize(document.PageSize(q.Page), q.Scale);
        if ((long)w * h * 4 > BufferSize) return new(q.Id, false, "bitmap larger than shared buffer");
        using var shared = SharedBuffer.Open(q.Map!, BufferSize);
        byte* pointer = null;
        shared.View.SafeMemoryMappedViewHandle.AcquirePointer(ref pointer);
        try { document.RenderInto(q.Page, (nint)(pointer + shared.View.PointerOffset), w, h); }
        finally { shared.View.SafeMemoryMappedViewHandle.ReleasePointer(); }
        return new(q.Id, true, Width: w, Height: h);
    }
}

/// <summary>Host side. This process never loads PDFium.</summary>
internal sealed class WorkerClient : IDisposable
{
    private readonly NamedPipeServerStream _pipe; private int _nextId;
    public Process Process { get; }
    public PipeStream Pipe => _pipe;
    private WorkerClient(NamedPipeServerStream pipe, Process process) { _pipe = pipe; Process = process; }

    public static async Task<WorkerClient> Start(string library)
    {
        var name = "pocketpdf-s2-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12));
        var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var arg in new[] { "serve", library, name }) start.ArgumentList.Add(arg);   // no paths of documents, no passwords
        var process = System.Diagnostics.Process.Start(start)!;
        process.BeginErrorReadLine(); process.BeginOutputReadLine();
        using var limit = new CancellationTokenSource(10_000);
        await pipe.WaitForConnectionAsync(limit.Token);
        return new(pipe, process);
    }

    public async Task<Response> Send(Request request, int timeoutMs = 20_000)
    {
        var q = request with { Id = ++_nextId };
        using var limit = new CancellationTokenSource(timeoutMs);
        try
        {
            await Wire.Write(_pipe, q, limit.Token);
            var a = await Wire.Read<Response>(_pipe, limit.Token);
            return a.Id == q.Id ? a : throw new InvalidDataException("response id mismatch");
        }
        catch (OperationCanceledException) { Kill(); throw new TimeoutException("worker timed out and was killed"); }
        catch (IOException) { Kill(); throw new IOException("worker connection lost"); }
    }

    public void Kill() { if (!Process.HasExited) Process.Kill(); Process.WaitForExit(5000); }
    public void Dispose() { _pipe.Dispose(); if (!Process.WaitForExit(3000)) Kill(); Process.Dispose(); }
}

internal static class WorkerTests
{
    private static bool PdfiumLoaded(Process process)
    {
        var file = Path.GetFileName(_library);
        if (OperatingSystem.IsLinux()) return File.ReadLines($"/proc/{process.Id}/maps").Any(l => l.EndsWith("/" + file, StringComparison.Ordinal));
        process.Refresh();
        return process.Modules.Cast<ProcessModule>().Any(m => m.ModuleName.Equals(file, StringComparison.OrdinalIgnoreCase));
    }
    private static string _library = "";

    public static async Task Run(string library, string existing, string extra, string outDir)
    {
        _library = library;
        Report.Section("Worker process, pipe and shared memory");
        var text500 = Path.GetFullPath(Path.Combine(extra, "text-500.pdf"));
        var cold = new List<double>();
        for (var i = 0; i < 5; i++)
        {
            var map = "pocketpdf-s2-map-" + Guid.NewGuid().ToString("N");
            using var buffer = SharedBuffer.Create(map, WorkerProcess.BufferSize);
            var watch = Stopwatch.StartNew();
            using var w = await WorkerClient.Start(library);
            await w.Send(new(0, "open", text500));
            var r = await w.Send(new(0, "render", Scale: 96.0 / 72, Map: map));
            if (!r.Ok) throw new InvalidOperationException(r.Error);
            cold.Add(watch.Elapsed.TotalMilliseconds);
        }
        cold.Sort();
        Report.Line($"TIME  new worker -> open 500-page file -> page 1 at 96 DPI in shared memory | median {cold[2]:0} ms (min {cold[0]:0}, max {cold[^1]:0}, n=5, OS file cache warm)");

        var mapName = "pocketpdf-s2-map-" + Guid.NewGuid().ToString("N");
        using var shared = SharedBuffer.Create(mapName, WorkerProcess.BufferSize);
        var worker = await WorkerClient.Start(library);
        if (OperatingSystem.IsWindows()) { var acl = PipeAcl.Inspect(worker.Pipe); Report.Check("pipe access list allows only the current user", acl.OnlyCurrentUser, acl.Detail); }
        else Report.Skip("pipe access list", "Windows only; NOT executed (on Linux the pipe is a Unix socket)");
        try
        {
            var opened = await worker.Send(new(0, "open", text500));
            Report.Check("open through the worker", opened is { Ok: true, Pages: 500 });
            var rendered = await worker.Send(new(0, "render", Page: 4, Scale: 2, Map: mapName));
            var pixels = new byte[rendered.Width * rendered.Height * 4];
            shared.View.ReadArray(0, pixels, 0, pixels.Length);
            Png.Save(Path.Combine(outDir, "worker-shared-p5.png"), pixels, rendered.Width, rendered.Height);
            File.WriteAllText(Path.Combine(outDir, "worker-shared-p5.sha256"), Convert.ToHexString(SHA256.HashData(pixels)));
            Report.Check("host reads rendered pixels from shared memory", rendered.Ok && pixels.Where((v, i) => i % 4 == 0 && v < 128).Count() > 1000, $"{rendered.Width}x{rendered.Height}, {pixels.Length / 1024 / 1024.0:0.0} MB, SHA-256 {Convert.ToHexString(SHA256.HashData(pixels))}");
            Report.Check("positive control: the detection finds PDFium inside the worker", PdfiumLoaded(worker.Process));
            var text = await worker.Send(new(0, "text", Page: 436));
            Report.Check("text through the worker", text.Ok && text.Text!.Contains("PageMarker-0437"));

            async Task<double> Median(Request q, int n = 25)
            {
                var t = new double[n];
                for (var i = 0; i < n; i++) { var s = Stopwatch.StartNew(); var a = await worker.Send(q); t[i] = s.Elapsed.TotalMilliseconds; if (!a.Ok) throw new InvalidOperationException(a.Error); }
                Array.Sort(t); return t[n / 2];
            }
            Report.Line($"TIME  pipe round trip (ping) | median {await Median(new(0, "ping")):0.00} ms, n=25");
            Report.Line($"TIME  render page 1 at 96 DPI via worker, including IPC | median {await Median(new(0, "render", Scale: 96.0 / 72, Map: mapName)):0.00} ms, n=25");
            Report.Line($"TIME  render page 1 at 192 DPI via worker, including IPC | median {await Median(new(0, "render", Scale: 192.0 / 72, Map: mapName)):0.00} ms, n=25");

            var locked = Path.GetFullPath(Path.Combine(existing, "password-protected.pdf"));
            var none = await worker.Send(new(0, "open", locked));
            var right = await worker.Send(new(0, "open", locked, "pocketpdf-test"));
            Report.Check("password goes over the pipe (not the command line); missing password reports code 4", none.Error?.StartsWith("pdf:4:") == true && right.Ok);
            var bad = await worker.Send(new(0, "open", Path.GetFullPath(Path.Combine(existing, "corrupted-header.pdf"))));
            var alive = await worker.Send(new(0, "ping"));
            Report.Check("damaged file returns an error and the worker keeps serving", !bad.Ok && alive.Ok, bad.Error ?? "");

            async Task<bool> Fails<T>(string op, int timeout) where T : Exception { try { await worker.Send(new(0, op), timeout); return false; } catch (T) { return true; } }
            var detected = await Fails<IOException>("crash", 20_000);
            Report.Check("worker crash is detected and the host survives", detected && worker.Process.HasExited, $"exit code {worker.Process.ExitCode}");
            worker.Dispose(); worker = await WorkerClient.Start(library);
            Report.Check("a replacement worker opens the document again", (await worker.Send(new(0, "open", text500))).Pages == 500);
            var watch = Stopwatch.StartNew();
            var timedOut = await Fails<TimeoutException>("hang", 1500);
            Report.Check("hung worker is killed after the timeout", timedOut && worker.Process.HasExited, $"{watch.ElapsedMilliseconds} ms for a 1500 ms timeout");
        }
        finally { worker.Dispose(); }

        if (OperatingSystem.IsWindows())
        {
            using var limited = await WorkerClient.Start(library);
            using var job = WindowsJob.Limit(limited.Process, 512L << 20);
            try { var a = await limited.Send(new(0, "allocate"), 60_000); Report.Check("job object caps worker memory at 512 MB", a.Pages < 512, $"allocated {a.Pages} MB before failure"); }
            catch (IOException) { Report.Check("job object caps worker memory at 512 MB", true, "worker was terminated"); }
        }
        else Report.Skip("job object memory limit", "Windows only; code is present but has NOT been executed");

        Report.Check("host process never loaded PDFium", !PdfiumLoaded(Process.GetCurrentProcess()));
    }
}
