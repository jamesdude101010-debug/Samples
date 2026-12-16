using System.Globalization;
using SwiftFetch.TestServer;

// Stand-alone mode for manual testing:
//   dotnet run --project src/SwiftFetch.TestServer -- [--port 8080] [--https]
// Then download e.g.  http://127.0.0.1:8080/gen/50000000?seed=3&ranges=1&bps=2000000
// Query options: ranges=0|1  unknown=1  bps=<bytes/s>  etag=<value>  name=<Content-Disposition filename>
//                fail=<n first requests with 503>  drop=<n first requests cut after dropat=<bytes>>
int port = 8080; bool https = false;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--port" && i + 1 < args.Length) port = int.Parse(args[++i]);
    else if (args[i] == "--https") https = true;
}

await using var server = new TestHttpServer(https, port);
server.Fallback = target =>
{
    var q = target.IndexOf('?');
    var path = q >= 0 ? target[..q] : target;
    var query = q >= 0 ? System.Web.HttpUtility.ParseQueryString(target[(q + 1)..]) : new System.Collections.Specialized.NameValueCollection();
    if (!path.StartsWith("/gen/") || !long.TryParse(path[5..], out var size)) return null;
    var r = new ServedResource { Length = size, Seed = int.Parse(query["seed"] ?? "1", CultureInfo.InvariantCulture) };
    r.SupportsRange = query["ranges"] != "0";
    r.UnknownLength = query["unknown"] == "1";
    r.BytesPerSecond = long.Parse(query["bps"] ?? "0", CultureInfo.InvariantCulture);
    r.ETag = query["etag"];
    if (query["name"] is { } n) r.ContentDisposition = $"attachment; filename=\"{n}\"";
    r.FailFirstRequests = int.Parse(query["fail"] ?? "0", CultureInfo.InvariantCulture);
    if (query["drop"] is { } d) { r.DropFirstRequests = int.Parse(d, CultureInfo.InvariantCulture); r.DropAfterBodyBytes = long.Parse(query["dropat"] ?? "1000000", CultureInfo.InvariantCulture); }
    return r;
};
server.Start();
Console.WriteLine($"SwiftFetch test server listening on {server.BaseUri}  (Ctrl+C to stop)");
Console.WriteLine($"  example: {server.BaseUri}gen/50000000?seed=3");
var stop = new TaskCompletionSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
await stop.Task;
