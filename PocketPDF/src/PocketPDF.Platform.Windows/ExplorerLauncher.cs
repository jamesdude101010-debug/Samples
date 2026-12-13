using System.Diagnostics;
using System.Runtime.Versioning;

namespace PocketPDF.Platform.Windows;

/// <summary>Opens File Explorer. Never launches the document itself.</summary>
[SupportedOSPlatform("windows")]
public static class ExplorerLauncher
{
    private static string Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    public static void ShowInFolder(string filePath)
    {
        var full = Path.GetFullPath(filePath);
        if (!File.Exists(full)) throw new FileNotFoundException("File not found.");
        // Windows file names cannot contain quotes, so quoting the whole path is sufficient.
        using var process = Process.Start(new ProcessStartInfo(Explorer, $"/select,\"{full}\"") { UseShellExecute = false });
    }

    public static void OpenFolder(string folderPath)
    {
        var full = Path.GetFullPath(folderPath);
        Directory.CreateDirectory(full);
        using var process = Process.Start(new ProcessStartInfo(Explorer, $"\"{Path.TrimEndingDirectorySeparator(full)}\"") { UseShellExecute = false });
    }
}
