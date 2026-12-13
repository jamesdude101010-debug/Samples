using System.Globalization;
using System.Text.RegularExpressions;
using PocketPDF.Core.Abstractions;

namespace PocketPDF.Storage;

/// <summary>One log file per day, size-capped, seven kept. File paths are redacted.</summary>
public sealed partial class FileLog : IAppLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private const int KeepFiles = 7;
    private readonly string _folder;
    private readonly Lock _gate = new();

    public FileLog(string folder)
    {
        _folder = folder;
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.GetFiles(folder, "pocketpdf-*.log").OrderDescending().Skip(KeepFiles)) File.Delete(old);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    /// <summary>Removes quoted paths and drive, network and Unix-style paths. Errs towards removing too much.</summary>
    public static string Redact(string text)
    {
        text = QuotedPath().Replace(text, "'<path>'");
        text = StackFrameSource().Replace(text, " in <source>");
        return BarePath().Replace(text, "<path>");
    }

    [GeneratedRegex("""(['"])(?:[A-Za-z]:[\\/]|\\\\|/)[^\r\n]*?\1(?=$|[\s.,:;)])""", RegexOptions.Multiline)]
    private static partial Regex QuotedPath();

    [GeneratedRegex(@" in (?:[A-Za-z]:[\\/]|/)[^\r\n]*")]
    private static partial Regex StackFrameSource();

    // An unquoted path may contain spaces, so redact to the end of the line.
    [GeneratedRegex(@"(?:(?<![A-Za-z])[A-Za-z]:[\\/]|\\\\(?=[^\\])|(?<![\w<])/(?=[\w.~-]+/))[^\r\n]*")]
    private static partial Regex BarePath();

    private void Write(string level, string message)
    {
        try
        {
            lock (_gate)
            {
                var file = Path.Combine(_folder, $"pocketpdf-{DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
                if (File.Exists(file) && new FileInfo(file).Length > MaxBytes) return;
                File.AppendAllText(file, $"{DateTime.UtcNow:O} {level} {Redact(message)}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
