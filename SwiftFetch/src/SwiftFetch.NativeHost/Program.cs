using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SwiftFetch.NativeHost;

public static class Program
{
    private const string PipePrefix = @"SwiftFetch.";

    public static async Task<int> Main(string[] args)
    {
        try
        {
            await using var input = Console.OpenStandardInput();
            await using var output = Console.OpenStandardOutput();
            while (true)
            {
                var lengthBytes = new byte[4];
                var read = await input.ReadAsync(lengthBytes.AsMemory(0, 4));
                if (read == 0) return 0;
                if (read != 4) return 2;
                var length = BinaryPrimitives.ReadUInt32LittleEndian(lengthBytes);
                if (length is 0 or > 1_048_576) return 3;
                var payload = new byte[length];
                var offset = 0;
                while (offset < payload.Length)
                {
                    var n = await input.ReadAsync(payload.AsMemory(offset, payload.Length - offset));
                    if (n == 0) return 4;
                    offset += n;
                }

                var reply = await HandleAsync(Encoding.UTF8.GetString(payload));
                var bytes = Encoding.UTF8.GetBytes(reply);
                var responseLength = new byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(responseLength, (uint)bytes.Length);
                await output.WriteAsync(responseLength);
                await output.WriteAsync(bytes);
                await output.FlushAsync();
            }
        }
        catch
        {
            return 1;
        }
    }

    private static async Task<string> HandleAsync(string json)
    {
        try
        {
            var message = JsonNode.Parse(json)?.AsObject()
                ?? throw new InvalidDataException("Message must be a JSON object.");
            var id = message["id"]?.GetValue<string>() ?? "";
            var type = message["type"]?.GetValue<string>() ?? "";
            if (message["v"]?.GetValue<int>() != 1)
                return Json("{\"v\":1,\"id\":\"" + Escape(id) + "\",\"type\":\"error\",\"code\":\"unsupported_version\"}");

            if (type == "ping")
                return Reply(id, "pong", null);
            if (type is "hello" or "download.add" or "download.query" or "media.list" or "settings.get" or "settings.set")
            {
                var response = await RelayAsync(message);
                if (response != null) return response;
                if (type == "hello")
                    return Reply(id, "hello.ok", "{\"hostVersion\":\"1.0\",\"appRunning\":false,\"minExtVersion\":\"1.0\"}");
            }
            return Reply(id, "error", "{\"code\":\"unknown_type\"}");
        }
        catch (Exception ex)
        {
            return "{\"v\":1,\"type\":\"error\",\"code\":\"invalid_message\",\"message\":\"" + Escape(ex.Message) + "\"}";
        }
    }

    private static async Task<string?> RelayAsync(JsonObject message)
    {
        var pipeName = PipePrefix + Environment.UserName;
        for (var attempt = 0; attempt < 12; attempt++)
        {
            try
            {
                await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(750);
                var payload = Encoding.UTF8.GetBytes(message.ToJsonString());
                var len = new byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(len, (uint)payload.Length);
                await pipe.WriteAsync(len);
                await pipe.WriteAsync(payload);
                await pipe.FlushAsync();

                var responseLength = new byte[4];
                await pipe.ReadExactlyAsync(responseLength);
                var response = new byte[BinaryPrimitives.ReadUInt32LittleEndian(responseLength)];
                await pipe.ReadExactlyAsync(response);
                return Encoding.UTF8.GetString(response);
            }
            catch (Exception ex) when (ex is TimeoutException or IOException)
            {
                if (attempt == 0) StartApplicationIfInstalled();
                if (attempt < 11) await Task.Delay(250);
            }
        }
        return null;
    }

    private static void StartApplicationIfInstalled()
    {
        var appPath = Path.Combine(AppContext.BaseDirectory, "SwiftFetch.exe");
        if (!File.Exists(appPath)) return;
        Process.Start(new ProcessStartInfo(appPath) { UseShellExecute = true });
    }

    private static string Reply(string id, string type, string? fields)
    {
        var extra = string.IsNullOrEmpty(fields) ? "" : "," + fields.Trim('{', '}');
        return $"{{\"v\":1,\"id\":\"{Escape(id)}\",\"type\":\"{Escape(type)}\"{extra}}}";
    }

    private static string Json(string value) => value;
    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
