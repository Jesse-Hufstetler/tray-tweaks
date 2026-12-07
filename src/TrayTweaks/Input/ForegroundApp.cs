using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace TrayTweaks.Input;

public static class ForegroundApp
{
    /// <summary>The focused window's exe name without ".exe" (e.g. "chrome"), or null when it can't be read.</summary>
    public static string? ProcessName() => ProcessName(GetForegroundWindow());

    public static string? ProcessName(IntPtr window) =>
        ProcessPath(window) is { } path ? Path.GetFileNameWithoutExtension(path) : null;

    /// <summary>The full path of the exe that owns the window, or null when it can't be read.</summary>
    public static string? ProcessPath(IntPtr window)
    {
        if (window == IntPtr.Zero)
            return null;

        GetWindowThreadProcessId(window, out var processId);
        var process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == IntPtr.Zero)
            return null;

        try
        {
            var path = new StringBuilder(1024);
            var length = path.Capacity;
            return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    /// <summary>The focused window's title, or "" when there is none.</summary>
    public static string WindowTitle() => WindowTitle(GetForegroundWindow());

    public static string WindowTitle(IntPtr window)
    {
        var title = new StringBuilder(512);
        return window != IntPtr.Zero && GetWindowText(window, title, title.Capacity) > 0 ? title.ToString() : "";
    }

    const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll")]
    static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exeName, ref int size);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
}
