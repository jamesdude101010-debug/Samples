using System.Text.Json;
using PocketPDF.Core.Abstractions;

namespace PocketPDF.Storage;

/// <summary>Atomic JSON persistence with a backup copy and quarantine of damaged files.</summary>
internal sealed class JsonFile<T>(string path, IAppLog log) where T : class
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new TolerantEnumConverter() } };
    private readonly Lock _gate = new();
    private string BackupPath => path + ".bak";

    /// <returns>A null value when nothing usable is stored.</returns>
    public LoadResult<T?> Load()
    {
        lock (_gate)
        {
            var state = Read(path, out var value);
            if (state == ReadState.Ok) return new(value);
            // Only a file with bad content is set aside. A locked or inaccessible file may be perfectly good.
            if (state == ReadState.Damaged) Quarantine();
            var restored = Read(BackupPath, out var backup) == ReadState.Ok;
            var name = Path.GetFileName(path);
            if (state == ReadState.Unreadable)
                return new(backup, $"{name} could not be read; another program may be using it. "
                    + (restored ? "The previous copy is in use. " : "Defaults are in use. ")
                    + "Close PocketPDF without making changes, then try again.");
            if (restored) return new(backup, $"{name} was missing or damaged. The previous copy was restored.");
            return new(null, state == ReadState.Damaged
                ? $"{Path.GetFileName(path)} was damaged and could not be restored. Defaults are in use; a copy of the damaged file was kept."
                : null);
        }
    }

    public void Save(T value)
    {
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) File.Replace(temp, path, BackupPath);
            else File.Move(temp, path);
        }
    }

    public void Delete()
    {
        lock (_gate)
        {
            var folder = Path.GetDirectoryName(path)!;
            if (!Directory.Exists(folder)) return;
            // Covers the file, backup, temp and quarantined copies.
            foreach (var file in Directory.GetFiles(folder, Path.GetFileName(path) + "*")) File.Delete(file);
        }
    }

    private enum ReadState { Ok, Missing, Damaged, Unreadable }

    private ReadState Read(string file, out T? value)
    {
        value = null;
        if (!File.Exists(file)) return ReadState.Missing;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var stream = File.OpenRead(file);
                value = JsonSerializer.Deserialize<T>(stream, Options);
                return value is null ? ReadState.Damaged : ReadState.Ok;
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                log.Error($"Damaged data file {Path.GetFileName(file)}", ex);
                return ReadState.Damaged;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Virus scanners and sync tools often hold a file only briefly.
                if (attempt < 3) { Thread.Sleep(100); continue; }
                log.Error($"Could not read data file {Path.GetFileName(file)}", ex);
                return ReadState.Unreadable;
            }
        }
    }

    private void Quarantine()
    {
        try { File.Move(path, $"{path}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmssfff}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Error("Could not set aside a damaged data file", ex); }
    }
}
