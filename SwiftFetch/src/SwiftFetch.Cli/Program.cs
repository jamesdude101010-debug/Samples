using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;
using SwiftFetch.Storage.Sqlite;

// Developer front-end for the engine (not the product UI).
//   swiftfetch get <url> [-c N] [-d DIR] [--limit KBPS] [--referer URL] [--user U --pass P] [--sha256 HEX] [--db FILE]
//   swiftfetch list [--db FILE]
//   swiftfetch resume <id> [--db FILE]     (also resumes everything interrupted if no id is given)
// Ctrl+C pauses safely; run "resume" later to continue from the saved offsets.

static string Arg(string[] a, string name, string? def = null)
{
    int i = Array.IndexOf(a, name);
    return i >= 0 && i + 1 < a.Length ? a[i + 1] : def ?? "";
}
static string Size(long b) => b switch { < 1024 => $"{b} B", < 1 << 20 => $"{b / 1024.0:F1} KiB", < 1 << 30 => $"{b / 1048576.0:F1} MiB", _ => $"{b / 1073741824.0:F2} GiB" };

if (args.Length == 0) { Console.WriteLine("usage: swiftfetch get <url> | list | resume [id]   (see source header for options)"); return 1; }
var cmd = args[0];
var db = Arg(args, "--db", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftFetch", "swiftfetch.db"));
using var store = new SqliteDownloadStore(db);
var opts = new EngineOptions();
await using var engine = new DownloadEngine(store, opts);
await engine.LoadAsync();

if (cmd == "list")
{
    foreach (var j in engine.Jobs)
    {
        var r = j.Snapshot();
        Console.WriteLine($"{r.Id,4}  {r.State,-11} {Size(r.BytesDownloaded),10} / {(r.TotalSize >= 0 ? Size(r.TotalSize) : "?"),-10}  {r.FileName}  {r.ErrorMessage}");
    }
    return 0;
}

DownloadJob? job = null;
if (cmd == "get" && args.Length >= 2)
{
    job = await engine.AddAsync(new DownloadRequest
    {
        Url = args[1],
        MaxConnections = int.Parse(Arg(args, "-c", "0")),
        DestinationDirectory = Arg(args, "-d") is { Length: > 0 } d ? d : null,
        SpeedLimitBytesPerSecond = long.Parse(Arg(args, "--limit", "0")) * 1024,
        Referrer = Arg(args, "--referer") is { Length: > 0 } rf ? rf : null,
        Username = Arg(args, "--user") is { Length: > 0 } u ? u : null,
        Password = Arg(args, "--pass") is { Length: > 0 } p ? p : null,
        ExpectedSha256 = Arg(args, "--sha256") is { Length: > 0 } h ? h : null
    });
}
else if (cmd == "resume")
{
    if (args.Length >= 2 && long.TryParse(args[1], out var id)) { job = engine.Get(id); engine.Resume(id); }
    else { engine.ResumeAll(); job = engine.Jobs.FirstOrDefault(); }
}
if (job == null) { Console.Error.WriteLine("nothing to do"); return 1; }

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
try
{
    while (!cts.IsCancellationRequested && engine.Jobs.Any(j => j.IsActive || j.State == DownloadState.Queued))
    {
        var p = job.GetProgress();
        var frac = p.Fraction is { } f ? $"{f * 100,5:F1}%" : "  ?  ";
        Console.Write($"\r{p.State,-11} {frac} {Size(p.BytesDownloaded),10} {Size((long)p.BytesPerSecond)}/s  conns={p.ActiveConnections}  eta={(p.Eta is { } e ? e.ToString(@"hh\:mm\:ss") : "--")}   ");
        await Task.Delay(250, cts.Token).ContinueWith(_ => { });
    }
}
finally { Console.WriteLine(); }
if (cts.IsCancellationRequested) { await engine.PauseAllAsync(); Console.WriteLine($"Paused. Continue with: swiftfetch resume {job.Id}"); return 2; }
var rec = job.Snapshot();
Console.WriteLine(rec.State == DownloadState.Completed ? $"Saved to {rec.FinalPath}" : $"{rec.State}: {rec.ErrorMessage}");
return rec.State == DownloadState.Completed ? 0 : 1;
