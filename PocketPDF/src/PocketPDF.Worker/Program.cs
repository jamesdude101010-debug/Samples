using System.IO.Pipes;
using PocketPDF.Pdf.Pdfium;

namespace PocketPDF.Worker;

internal static class Program
{
    /// <summary>Usage: PocketPDF.Worker --pipe NAME [--test-hooks]. No password or path is ever a command-line argument.</summary>
    private static async Task<int> Main(string[] args)
    {
        string? pipe = null;
        var hooks = false;
        string? startup = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--pipe" && i + 1 < args.Length) pipe = args[++i];
            else if (args[i] == "--test-hooks") hooks = true;
            else if (args[i] is "--test-startup-hang" or "--test-startup-exit") startup = args[i];   // honoured only with --test-hooks
            else return 2;
        }
        if (string.IsNullOrEmpty(pipe)) return 2;
        if (hooks && startup == "--test-startup-hang") { await Task.Delay(Timeout.Infinite).ConfigureAwait(false); }   // never connects
        if (hooks && startup == "--test-startup-exit") return 5;

        using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await client.ConnectAsync(10_000).ConfigureAwait(false); }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { return 4; }

        using var engine = new PdfiumEngine();
        return await new WorkerHost(engine, hooks).RunAsync(client, CancellationToken.None).ConfigureAwait(false);
    }
}
