using System.Runtime.InteropServices;
using System.Text;

namespace TrayTweaks.Input;

public static class WindowSearch
{
    /// <summary>The first visible top-level window whose title contains <paramref name="titlePart"/>, or zero.</summary>
    public static IntPtr FindByTitle(string titlePart, Func<IntPtr, bool>? alsoRequire = null)
    {
        var found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || !ForegroundApp.WindowTitle(window).Contains(titlePart, StringComparison.OrdinalIgnoreCase))
                return true;
            if (alsoRequire is not null && !alsoRequire(window))
                return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Brings the window to the front and waits for it to have the focus; false if it never gets it.</summary>
    public static bool Activate(IntPtr window, int waitMilliseconds = 2000)
    {
        if (IsIconic(window))
            ShowWindow(window, SW_RESTORE);
        SetForegroundWindow(window);
        for (var waited = 0; waited < waitMilliseconds; waited += 25)
        {
            if (ForegroundApp.GetForegroundWindow() == window)
                return true;
            Thread.Sleep(25);
        }
        return false;
    }

    /// <summary>Waits for a standard Windows dialog other than <paramref name="from"/> to take the focus; zero if none does.</summary>
    public static IntPtr WaitForDialog(IntPtr from, TimeSpan limit)
    {
        var until = DateTime.UtcNow + limit;
        while (DateTime.UtcNow < until)
        {
            var window = ForegroundApp.GetForegroundWindow();
            if (window != from && ClassName(window) == "#32770")
                return window;
            Thread.Sleep(50);
        }
        return IntPtr.Zero;
    }

    public static string ClassName(IntPtr window)
    {
        var name = new StringBuilder(256);
        return GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    const int SW_RESTORE = 9;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr window, StringBuilder name, int maxCount);

    delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);

    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
}
