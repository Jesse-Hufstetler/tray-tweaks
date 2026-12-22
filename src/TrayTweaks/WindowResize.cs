using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace TrayTweaks;

/// <summary>
/// Resizing for the frameless Settings window, and keeping it on a small screen. ResizeMode=CanResize
/// is not used: it gives the window a native sizing frame, whose invisible border would show as glass.
/// So all four edges and corners are drag handles of our own.
/// </summary>
public static class WindowResize
{
    const double AutoHeightLimit = 760;
    const double EdgeSize = 6;
    const double CornerSize = 12;

    public static void Attach(Window window, Panel root)
    {
        var area = SystemParameters.WorkArea;
        window.SourceInitialized += (_, _) => AllowOutsideResize(window);
        // Once open, the size is fixed: while WPF is fitting the window to its content it undoes a
        // size set from outside, by FancyZones for one.
        window.ContentRendered += (_, _) => StopFitting(window);
        // The window opens fitted to its content, but never beyond the screen.
        window.MaxHeight = Math.Min(AutoHeightLimit, area.Height);
        window.Width = Math.Min(window.Width, area.Width);
        window.MinWidth = Math.Min(window.MinWidth, area.Width);
        window.MinHeight = Math.Min(window.MinHeight, area.Height);

        // A taller tab grows the window downwards, which can push it off the bottom.
        window.SizeChanged += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (window.SizeToContent == SizeToContent.Manual || handle == IntPtr.Zero || !GetWindowRect(handle, out var rect))
                return;
            var workArea = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
            if (rect.Bottom > workArea.Bottom)
                SetWindowPos(handle, IntPtr.Zero, rect.Left, Math.Max(workArea.Top, workArea.Bottom - (rect.Bottom - rect.Top)),
                    0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        };

        // -1 is the left or top side, 1 the right or bottom one. Corners come last, to sit above the edges.
        (int X, int Y, Cursor Cursor)[] sides =
        [
            (-1, 0, Cursors.SizeWE), (1, 0, Cursors.SizeWE), (0, -1, Cursors.SizeNS), (0, 1, Cursors.SizeNS),
            (-1, -1, Cursors.SizeNWSE), (1, -1, Cursors.SizeNESW), (-1, 1, Cursors.SizeNESW), (1, 1, Cursors.SizeNWSE),
        ];
        foreach (var (x, y, cursor) in sides)
            AddHandle(window, root, x, y, cursor);
    }

    static void AddHandle(Window window, Panel root, int x, int y, Cursor cursor)
    {
        var isCorner = x != 0 && y != 0;
        var handle = new Thumb
        {
            Cursor = cursor,
            Focusable = false,
            Template = HandleTemplate(),
            HorizontalAlignment = x < 0 ? HorizontalAlignment.Left : x > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
            VerticalAlignment = y < 0 ? VerticalAlignment.Top : y > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch,
            Width = isCorner ? CornerSize : x != 0 ? EdgeSize : double.NaN,
            Height = isCorner ? CornerSize : y != 0 ? EdgeSize : double.NaN,
        };
        // The top handles are in the caption strip, where a drag would otherwise move the window.
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(handle, true);
        // The root grid has several rows (tabs, then the pinned volume bar); the handles must reach the
        // window's real bottom edge, not just the end of the first row.
        if (root is Grid grid && grid.RowDefinitions.Count > 1)
            Grid.SetRowSpan(handle, grid.RowDefinitions.Count);

        // Worked out in screen pixels from where the drag began, and set in one call: moving Left and
        // Width one after the other makes the far edge shake when dragging the left or top side.
        RECT start = default;
        POINT from = default;
        handle.DragStarted += (_, _) =>
        {
            StopFitting(window);
            GetWindowRect(new WindowInteropHelper(window).Handle, out start);
            GetCursorPos(out from);
        };
        handle.DragDelta += (_, _) =>
        {
            GetCursorPos(out var to);
            Resize(window, start, x, y, to.X - from.X, to.Y - from.Y);
        };
        root.Children.Add(handle);
    }

    static void StopFitting(Window window)
    {
        if (window.SizeToContent == SizeToContent.Manual && double.IsPositiveInfinity(window.MaxHeight))
            return;
        var width = window.ActualWidth;
        var height = window.ActualHeight;
        window.SizeToContent = SizeToContent.Manual;
        window.Width = width;
        window.Height = height;
        window.MaxHeight = double.PositiveInfinity;
    }

    // FancyZones only moves, and never resizes, a window without the sizing-frame style. Setting the
    // bit alone adds no frame: WindowChrome keeps the whole window as drawing area and the handles
    // here still do the dragging. Windows 11 only; not tried on Windows 10, whose frame is invisible
    // but takes up room.
    static void AllowOutsideResize(Window window)
    {
        if (Environment.OSVersion.Version.Build < 22000)
            return;
        var handle = new WindowInteropHelper(window).Handle;
        SetWindowLong(handle, GWL_STYLE, GetWindowLong(handle, GWL_STYLE) | WS_THICKFRAME);
        SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    // The side being dragged moves by the mouse's travel; the opposite one stays put.
    static void Resize(Window window, RECT start, int x, int y, int dx, int dy)
    {
        var scale = VisualTreeHelper.GetDpi(window);
        var minWidth = (int)Math.Ceiling(window.MinWidth * scale.DpiScaleX);
        var minHeight = (int)Math.Ceiling(window.MinHeight * scale.DpiScaleY);
        var rect = start;
        if (x < 0)
            rect.Left = Math.Min(start.Left + dx, start.Right - minWidth);
        if (x > 0)
            rect.Right = Math.Max(start.Right + dx, start.Left + minWidth);
        if (y < 0)
            rect.Top = Math.Min(start.Top + dy, start.Bottom - minHeight);
        if (y > 0)
            rect.Bottom = Math.Max(start.Bottom + dy, start.Top + minHeight);
        SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero,
            rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    // Invisible. Transparent, not null, so that the whole area takes the mouse.
    static ControlTemplate HandleTemplate()
    {
        var area = new FrameworkElementFactory(typeof(Border));
        area.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        return new ControlTemplate(typeof(Thumb)) { VisualTree = area };
    }
    const uint SWP_NOSIZE = 0x0001;
    const uint SWP_NOMOVE = 0x0002;
    const uint SWP_NOZORDER = 0x0004;
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_FRAMECHANGED = 0x0020;
    const int GWL_STYLE = -16;
    const int WS_THICKFRAME = 0x00040000;

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [StructLayout(LayoutKind.Sequential)]
    struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT
    {
        public int X, Y;
    }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
