using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TrayTweaks.Dashboard;

/// <summary>
/// The dashboard has no frame and no resize handles of its own: its outer 8 pixels are reported to
/// Windows as the sizing border, so the edges, and FancyZones, can resize it.
/// </summary>
static class DashboardFrame
{
    /// <param name="closing">The user asked to close the window (Alt + F4), as opposed to the app exiting.</param>
    /// <param name="moved">A drag or edge resize has ended.</param>
    public static void Attach(Window window, Action closing, Action moved)
    {
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;

            // WindowChrome keeps the sizing-frame bit from drawing a frame.
            SetWindowLong(handle, GWL_STYLE, GetWindowLong(handle, GWL_STYLE) | WS_THICKFRAME);
            SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

            HwndSource.FromHwnd(handle)!.AddHook((IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (message == WM_SYSCOMMAND && (wParam.ToInt64() & 0xFFF0) == SC_CLOSE)
                    closing();
                else if (message == WM_EXITSIZEMOVE)
                    moved();
                else if (message == WM_NCHITTEST && HitTest(hwnd, lParam) is { } code)
                {
                    handled = true;
                    return code;
                }
                return IntPtr.Zero;
            });
        };
    }

    static IntPtr? HitTest(IntPtr handle, IntPtr position)
    {
        if (!GetWindowRect(handle, out var window))
            return null;

        var x = (short)(position.ToInt64() & 0xFFFF);
        var y = (short)((position.ToInt64() >> 16) & 0xFFFF);
        var edge = (int)(8 * GetDpiForWindow(handle) / 96);
        var column = x < window.Left + edge ? 0 : x >= window.Right - edge ? 2 : 1;
        var row = y < window.Top + edge ? 0 : y >= window.Bottom - edge ? 2 : 1;
        if (column == 1 && row == 1)
            return null;

        // HTTOPLEFT, HTTOP, HTTOPRIGHT, HTLEFT, -, HTRIGHT, HTBOTTOMLEFT, HTBOTTOM, HTBOTTOMRIGHT
        int[] codes = [13, 12, 14, 10, 0, 11, 16, 15, 17];
        return codes[row * 3 + column];
    }

    const int WM_NCHITTEST = 0x0084;
    const int WM_SYSCOMMAND = 0x0112;
    const int WM_EXITSIZEMOVE = 0x0232;
    const int SC_CLOSE = 0xF060;
    const int GWL_STYLE = -16;
    const int WS_THICKFRAME = 0x00040000;
    const uint SWP_NOSIZE = 0x0001;
    const uint SWP_NOMOVE = 0x0002;
    const uint SWP_NOZORDER = 0x0004;
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_FRAMECHANGED = 0x0020;

    [StructLayout(LayoutKind.Sequential)]
    struct Bounds
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out Bounds bounds);

    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
