using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SwiftFetch.Engine.Files;

internal static class SparseFile
{
    private const uint FSCTL_SET_SPARSE = 0x000900C4;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle hDevice, uint dwIoControlCode, IntPtr inBuf, uint inSize,
        IntPtr outBuf, uint outSize, out uint bytesReturned, IntPtr overlapped);

    /// <summary>
    /// On NTFS, writing at offset X of a non-sparse file first zero-fills everything below X, which would make
    /// the first write of every later segment of a preallocated file very slow. Marking the file sparse avoids that.
    /// Best effort: failure (FAT/exFAT/network shares) only costs speed.
    /// </summary>
    public static bool TryMarkSparse(SafeFileHandle handle)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { return DeviceIoControl(handle, FSCTL_SET_SPARSE, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero); }
        catch (Exception) { return false; }
    }
}
