using PocketPDF.Core.Documents;

namespace PocketPDF.Application.Launch;

/// <summary>What a launch asked for: where it was started from and the arguments it carried (already split by Windows, so quotes and spaces are resolved).</summary>
public sealed record LaunchRequest(string WorkingDirectory, IReadOnlyList<string> Arguments);

/// <summary>The files to open (full paths, no repeats) and plain-language notes about arguments that could not be used.</summary>
public sealed record LaunchPlan(IReadOnlyList<string> Paths, IReadOnlyList<string> Problems)
{
    public bool IsEmpty => Paths.Count == 0 && Problems.Count == 0;
}

/// <summary>
/// Turns command-line arguments into full paths. Only paths are accepted: there are no switches. It does not look at the disk; whether a path is a file, a PDF,
/// readable, encrypted or damaged is decided later by the normal open pipeline (DocumentInspector, then the viewer), so there is one set of rules and one set of messages.
/// </summary>
public static class LaunchParser
{
    public const int MaxArguments = 2000;          // Windows limits a command line to 32,767 characters, so more than this cannot arrive from a shell; the cap protects the pipe path
    public const int MaxPathChars = 32767;

    public static LaunchPlan Parse(IEnumerable<string?> arguments, string? workingDirectory)
    {
        var paths = new List<string>();
        var problems = new List<string>();
        var count = 0;
        foreach (var raw in arguments)
        {
            if (++count > MaxArguments)
            {
                problems.Add($"Only the first {MaxArguments} files on the command line were used.");
                break;
            }
            if (string.IsNullOrWhiteSpace(raw)) { problems.Add("An empty file name on the command line was ignored."); continue; }

            var arg = raw.Trim();
            // A path such as "C:\folder\" in quotes ends with \" which Windows reads as a literal quote: strip stray quotes at the ends.
            if (arg.Length >= 2 && arg[0] == '"') arg = arg[1..];
            arg = arg.TrimEnd('"');
            if (arg.Length == 0) { problems.Add("An empty file name on the command line was ignored."); continue; }

            if (arg.StartsWith('-')) { problems.Add($"\"{Shorten(arg)}\" is not a file. PocketPDF accepts file paths only."); continue; }
            if (arg.Length > MaxPathChars || arg.Contains('\0')) { problems.Add($"\"{Shorten(arg)}\" is not a valid path."); continue; }
            if (arg.StartsWith(@"\\.\", StringComparison.Ordinal) || arg.StartsWith(@"\\?\GLOBALROOT", StringComparison.OrdinalIgnoreCase))
            { problems.Add($"\"{Shorten(arg)}\" is a device path, not a file."); continue; }

            string full;
            try
            {
                if (Path.IsPathRooted(arg)) full = Path.GetFullPath(arg);
                else if (!string.IsNullOrWhiteSpace(workingDirectory) && Path.IsPathFullyQualified(workingDirectory)) full = Path.GetFullPath(arg, workingDirectory);
                else { problems.Add($"\"{Shorten(arg)}\" is a relative path and the folder PocketPDF was started from is not known."); continue; }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
            {
                problems.Add($"\"{Shorten(arg)}\" is not a valid path.");
                continue;
            }
            paths.Add(full);
        }
        // The same file named twice is opened once (the open pipeline also de-duplicates against tabs that are already open).
        var distinct = paths.Distinct(PathRules.Comparer).ToList();
        return new LaunchPlan(distinct, problems);
    }

    /// <summary>Keeps messages short and avoids echoing a very long argument back to the user.</summary>
    private static string Shorten(string text)
    {
        var name = text.Length > 80 ? text[..77] + "…" : text;
        return name.Replace('\n', ' ').Replace('\r', ' ');
    }
}
