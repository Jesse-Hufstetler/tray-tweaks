using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace TrayTweaks;

/// <summary>
/// Reopens a window where it was last closed. The size comes back only if the user chose one;
/// otherwise the window keeps fitting its content. Kept apart from settings.json: it belongs to this
/// PC's screens, and TweakManager rewrites that file from its own copy.
/// </summary>
public static class WindowMemory
{
    internal static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayTweaks", "window.json");

    /// <summary>In screen pixels. <see cref="Sized"/> says the user has resized the window.</summary>
    internal sealed record Placement(int Left, int Top, int Width, int Height, bool Sized);

    /// <param name="path">Where this window's place is kept; the Settings window's file when left out.</param>
    public static void Attach(Window window, string? path = null)
    {
        var file = path ?? FilePath;
        var saved = Load(file);
        var target = saved is null ? null : Fit(saved, Forms.Screen.AllScreens.Select(screen => screen.WorkingArea));
        if (target is not null)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            if (target.Sized)
            {
                window.SizeToContent = SizeToContent.Manual;
                window.MaxHeight = double.PositiveInfinity;
            }
            window.SourceInitialized += (_, _) => SetWindowPos(new WindowInteropHelper(window).Handle, IntPtr.Zero,
                target.Left, target.Top, target.Width, target.Height,
                SWP_NOZORDER | SWP_NOACTIVATE | (target.Sized ? 0 : SWP_NOSIZE));
        }

        // Noted as it changes, because a minimized window no longer knows where it was.
        Placement? last = null;
        // The size the window opened at by fitting its content; any other size was chosen by someone.
        (int Width, int Height)? fitted = null;
        window.ContentRendered += (_, _) =>
        {
            if (GetWindowRect(new WindowInteropHelper(window).Handle, out var opened))
                fitted = (opened.Right - opened.Left, opened.Bottom - opened.Top);
        };
        void Note()
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (window.WindowState != WindowState.Normal || handle == IntPtr.Zero || !GetWindowRect(handle, out var rect) || rect.Left <= -32000)
                return;
            var size = (Width: rect.Right - rect.Left, Height: rect.Bottom - rect.Top);
            var chosen = target?.Sized == true || (fitted is not null && size != fitted);
            last = new(rect.Left, rect.Top, size.Width, size.Height, chosen);
        }
        window.LocationChanged += (_, _) => Note();
        window.SizeChanged += (_, _) => Note();
        window.Closing += (object? _, CancelEventArgs _) =>
        {
            Note();
            if (last is not null)
                Save(file, last);
        };
    }

    /// <summary>
    /// The saved placement moved fully onto the screen that holds most of it, or null when less than
    /// half of it is on any screen (that screen is gone, say), so the window opens as if new.
    /// </summary>
    internal static Placement? Fit(Placement saved, IEnumerable<System.Drawing.Rectangle> screens)
    {
        if (saved.Width <= 0 || saved.Height <= 0)
            return null;
        var window = new System.Drawing.Rectangle(saved.Left, saved.Top, saved.Width, saved.Height);
        long Shown(System.Drawing.Rectangle screen)
        {
            var both = System.Drawing.Rectangle.Intersect(screen, window);
            return (long)both.Width * both.Height;
        }
        var best = screens.OrderByDescending(Shown).FirstOrDefault();
        if (Shown(best) * 2 < (long)saved.Width * saved.Height)
            return null;

        var width = Math.Min(saved.Width, best.Width);
        var height = Math.Min(saved.Height, best.Height);
        return saved with
        {
            Left = Math.Clamp(saved.Left, best.Left, best.Right - width),
            Top = Math.Clamp(saved.Top, best.Top, best.Bottom - height),
            Width = width,
            Height = height,
        };
    }

    static Placement? Load(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<Placement>(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLog.Write($"The window position could not be loaded: {ex.GetType().Name} {ex.Message.Trim()}");
            return null;
        }
    }

    static void Save(string file, Placement placement)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(placement));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"The window position could not be saved: {ex.GetType().Name} {ex.Message.Trim()}");
        }
    }

    const uint SWP_NOSIZE = 0x0001;
    const uint SWP_NOZORDER = 0x0004;
    const uint SWP_NOACTIVATE = 0x0010;

    struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
