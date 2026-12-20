using System.Runtime.InteropServices;

namespace PocketPDF.Desktop.Services;

/// <summary>
/// Windows only lets the process that currently has the user's attention hand it to another. A second PocketPDF launch has it (the user just started it), so it
/// allows the running instance to take the foreground before the running instance activates its window. Without this the window would only flash in the taskbar.
/// </summary>
internal static partial class ForegroundPermission
{
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);

    public static void Allow(int processId)
    {
        _ = AllowSetForegroundWindow(processId);   // failure only means the window may flash instead of coming forward
    }
}
