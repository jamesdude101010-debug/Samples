using System.IO.MemoryMappedFiles;
using System.Text.RegularExpressions;

namespace PocketPDF.Core.Pdf;

/// <summary>
/// One shared-memory region that carries one rendered bitmap from the worker to the host. The host creates it at exactly the size
/// the plan needs; the worker opens it by name and PDFium draws straight into it. Names are random and strictly validated, so a
/// name taken from a message can never be a path. On Windows this is a named section (same-user default security, not a
/// hardened ACL: NOT VERIFIED on Windows). Elsewhere it is a file readable and writable by the current user only in /dev/shm
/// (or the temporary folder), because .NET supports named sections on Windows only. It is not a security boundary.
/// </summary>
public sealed partial class SharedBitmapBuffer : IDisposable
{
    public const string Prefix = "pocketpdf-";

    [GeneratedRegex("^pocketpdf-[0-9a-f]{32}$")]
    private static partial Regex NamePattern();

    private readonly MemoryMappedFile _map;
    private readonly MemoryMappedViewAccessor _view;
    private readonly string? _ownedPath;
    private bool _disposed;

    public string Name { get; }
    public long Length { get; }

    public static string NewName() => Prefix + Guid.NewGuid().ToString("N");
    public static bool IsValidName(string? name) => name is { Length: 42 } && NamePattern().IsMatch(name);

    private static string PathFor(string name) => Path.Combine(Directory.Exists("/dev/shm") ? "/dev/shm" : Path.GetTempPath(), name);

    private SharedBitmapBuffer(string name, long length, MemoryMappedFile map, string? ownedPath)
    {
        (Name, Length, _map, _ownedPath) = (name, length, map, ownedPath);
        try { _view = map.CreateViewAccessor(0, length); }
        catch { map.Dispose(); if (ownedPath is not null) TryDelete(ownedPath); throw; }
    }

    private static void CheckSize(long size) { if (size < 1 || size > RenderLimits.MaxBitmapBytes) throw new ArgumentOutOfRangeException(nameof(size)); }
    private static void CheckName(string name) { if (!IsValidName(name)) throw new ArgumentException("Invalid shared-memory name.", nameof(name)); }

    /// <summary>Host side: creates the region. Throws IOException when it already exists or cannot be made.</summary>
    public static SharedBitmapBuffer Create(string name, long size)
    {
        CheckName(name); CheckSize(size);
        if (OperatingSystem.IsWindows()) return new(name, size, MemoryMappedFile.CreateNew(name, size), null);
        var path = PathFor(name);
        using (var f = new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite })) f.SetLength(size);
        try { return new(name, size, MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, size), path); }
        catch { TryDelete(path); throw; }
    }

    /// <summary>Worker side: opens an existing region of exactly <paramref name="size"/> bytes (where the platform can tell).</summary>
    public static SharedBitmapBuffer Open(string name, long size)
    {
        CheckName(name); CheckSize(size);
        if (OperatingSystem.IsWindows()) return new(name, size, MemoryMappedFile.OpenExisting(name), null);
        var path = PathFor(name);
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != size || info.LinkTarget is not null) throw new IOException("The shared buffer is missing or is not the expected size.");
        return new(name, size, MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, size), null);
    }

    /// <summary>Address of the first byte. Valid until Dispose; the caller must not use it afterwards.</summary>
    public nint Pointer
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _view.SafeMemoryMappedViewHandle.DangerousGetHandle() + (nint)_view.PointerOffset;
        }
    }

    /// <summary>Copies the first <paramref name="count"/> bytes out. The count is bounded by the region length.</summary>
    public byte[] CopyOut(long count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (count < 0 || count > Length || count > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(count));
        var bytes = new byte[count];
        _view.ReadArray(0, bytes, 0, (int)count);
        return bytes;
    }

    private static void TryDelete(string path) { try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _view.Dispose(); _map.Dispose();
        if (_ownedPath is not null) TryDelete(_ownedPath);
    }
}
