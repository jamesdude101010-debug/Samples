using System.Text;

namespace SwiftFetch.App.Services;

/// <summary>Tiny append-only file log (%LOCALAPPDATA%\SwiftFetch\logs\swiftfetch.log). Every command and every unhandled error ends up here.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _path;

    public static string Path
    {
        get
        {
            if (_path != null) return _path;
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftFetch", "logs");
            System.IO.Directory.CreateDirectory(dir);
            return _path = System.IO.Path.Combine(dir, "swiftfetch.log");
        }
        set => _path = value;
    }

    public static void Info(string message) => Write("INFO ", message);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex == null ? message : message + "\n" + ex);

    private static void Write(string level, string text)
    {
        try
        {
            lock (Gate)
            {
                var fi = new System.IO.FileInfo(Path);
                if (fi.Exists && fi.Length > 2_000_000) System.IO.File.Move(Path, Path + ".old", true);
                System.IO.File.AppendAllText(Path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {text}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch (Exception) { /* logging must never crash the app */ }
    }
}
