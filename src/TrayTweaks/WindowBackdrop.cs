using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace TrayTweaks;

public static class WindowBackdrop
{
    /// <summary>
    /// Replaces the theme's solid or Mica background with glass. Windows' own backdrops can't be
    /// adjusted, so this uses the undocumented accent policy, which may stop working after a Windows
    /// update. On Windows 11 22H2 or later it is plain blur with no tint, so it can come out light or
    /// dark. On Windows 10 1809 or later it is a much wider blur (BlurBackdrop.cs) with a tint and
    /// a faint grain on top, and the window gets an outline, since Windows 10 gives it no border.
    /// Other versions keep their solid background.
    /// </summary>
    public static void UseGlass(Window window, Panel root)
    {
        if (IsWindows10)
        {
            if (GlassWanted)
                root.Background = Grain();
            AddOutline(root);
        }

        // WPF sets Mica and its frame again at several points (window creation, theme change),
        // so reapply rather than set once.
        window.SourceInitialized += (_, _) => Apply(window);
        window.ContentRendered += (_, _) => Apply(window);
        window.Activated += (_, _) => Apply(window);
        KeepGlass(window, () => Apply(window));
    }

    /// <summary>
    /// The plain blur with nothing drawn over it, for the desktop dashboard's white letters: no tint,
    /// grain or wide blur on Windows 10, and a dark background where there is no glass.
    /// </summary>
    public static void UseClearGlass(Window window)
    {
        window.Background = GlassWanted ? Brushes.Transparent : new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        void ApplyClear()
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (!GlassWanted || handle == IntPtr.Zero)
                return;
            HwndSource.FromHwnd(handle)!.CompositionTarget.BackgroundColor = Colors.Transparent;
            if (IsWindows10)
                SetAccent(handle, ACCENT_ENABLE_BLURBEHIND, 0, 0);
            else
                Apply(window);
        }
        window.SourceInitialized += (_, _) => ApplyClear();
        window.ContentRendered += (_, _) => ApplyClear();
        window.Activated += (_, _) => ApplyClear();
        KeepGlass(window, ApplyClear);
    }

    // Windows can drop the accent without telling the window (a display or remote-desktop change,
    // lock and unlock, the transparency setting), leaving it plain white, and a window that is never
    // activated gets no other chance to restore it. So reapply on those events and now and then.
    static void KeepGlass(Window window, Action apply)
    {
        void Later() => window.Dispatcher.BeginInvoke(() =>
        {
            if (window.IsVisible)
                apply();
        });
        void Display(object? s, EventArgs e) => Later();
        void Preference(object s, UserPreferenceChangedEventArgs e) => Later();
        void Session(object s, SessionSwitchEventArgs e) => Later();

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        timer.Tick += (_, _) => Later();
        SystemEvents.DisplaySettingsChanged += Display;
        SystemEvents.UserPreferenceChanged += Preference;
        SystemEvents.SessionSwitch += Session;
        window.SourceInitialized += (_, _) => timer.Start();
        window.Closed += (_, _) =>
        {
            timer.Stop();
            SystemEvents.DisplaySettingsChanged -= Display;
            SystemEvents.UserPreferenceChanged -= Preference;
            SystemEvents.SessionSwitch -= Session;
        };
    }

    /// <summary>
    /// Gives a tray menu the same untinted blur as the Settings window. The theme's own menu backdrop
    /// is Windows' acrylic, which goes flat grey when its window isn't the active one (a tray menu never
    /// is) and over a full-screen game. The menu paints a see-through version of the theme colour on top.
    /// </summary>
    public static void UseMenuGlass(ContextMenu menu)
    {
        if (!GlassWanted)
            return;
        menu.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(menu) is not HwndSource source)
                return;
            var handle = source.Handle;
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
            if (menu.TryFindResource("ApplicationBackgroundColor") is Color colour)
                menu.Background = new SolidColorBrush(colour) { Opacity = 0.6 };
            if (!IsWindows10)
            {
                var noBackdrop = DWMSBT_NONE;
                DwmSetWindowAttribute(handle, DWMWA_SYSTEMBACKDROP_TYPE, ref noBackdrop, sizeof(int));
                var margins = new MARGINS();
                DwmExtendFrameIntoClientArea(handle, ref margins);
                var round = DWMWCP_ROUND;
                DwmSetWindowAttribute(handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            }
            SetAccent(handle, ACCENT_ENABLE_BLURBEHIND, 0, 0);
        };
    }

    static int Build => Environment.OSVersion.Version.Build;

    static bool IsWindows10 => Build < 22000;

    static bool GlassWanted =>
        (Build is >= 17763 and < 22000 || Build >= 22621) && !SystemParameters.HighContrast && TransparencyEffectsOn;

    static void Apply(Window window)
    {
        if (!GlassWanted)
            return;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;

        if (IsWindows10)
        {
            // There is no Mica to remove here, but WPF paints the window opaque, which would hide the glass.
            // The window paints only the tint; the blur comes from BlurBackdrop behind it. (Acrylic
            // would do both, but drags badly.)
            window.Background = Tint(window);
            HwndSource.FromHwnd(handle)!.CompositionTarget.BackgroundColor = Colors.Transparent;
            // See-through to the blur behind, or the system's own narrow blur if that could not be made.
            if (HasWideBlur(window))
                SetAccent(handle, ACCENT_ENABLE_TRANSPARENTGRADIENT, 2, 0);
            else
                SetAccent(handle, ACCENT_ENABLE_BLURBEHIND, 0, 0);
        }
        else
        {
            // The accent only shows through once the system backdrop is off and the frame
            // WPF extended over the whole window is taken back.
            var noBackdrop = DWMSBT_NONE;
            DwmSetWindowAttribute(handle, DWMWA_SYSTEMBACKDROP_TYPE, ref noBackdrop, sizeof(int));
            var margins = new MARGINS();
            DwmExtendFrameIntoClientArea(handle, ref margins);

            // The Settings window has no native frame (a framed window's invisible border would be
            // glass too, spilling past the visible edge), so the rounded corners have to be asked for.
            var round = DWMWCP_ROUND;
            DwmSetWindowAttribute(handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

            // Flags must be 0: with the usual 2 (use the gradient colour) this state renders black.
            SetAccent(handle, ACCENT_ENABLE_BLURBEHIND, 0, 0);
        }
    }

    // Made once for each window; false if this PC's compositor refused.
    static bool HasWideBlur(Window window)
    {
        if (!WideBlurs.TryGetValue(window, out var made))
        {
            try
            {
                _ = new BlurBackdrop(window);
                made = true;
            }
            catch (Exception ex)
            {
                AppLog.Write("Wide blur unavailable: " + ex.Message);
                made = false;
            }
            WideBlurs.Add(window, made);
        }
        return (bool)made;
    }

    static readonly ConditionalWeakTable<Window, object> WideBlurs = new();

    // The theme's window colour, partly see-through.
    static SolidColorBrush Tint(Window window)
    {
        var colour = window.TryFindResource("ApplicationBackgroundColor") is Color themed ? themed : Colors.White;
        return new SolidColorBrush(Color.FromArgb(TintAlpha, colour.R, colour.G, colour.B));
    }

    // Random light and dark specks, faint, repeated across the window. Seeded, so it never changes.
    static ImageBrush Grain()
    {
        const int Size = 128;
        var random = new Random(1);
        var pixels = new byte[Size * Size * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var shade = random.Next(2) == 0 ? (byte)0 : (byte)255;
            pixels[i] = pixels[i + 1] = pixels[i + 2] = shade;
            pixels[i + 3] = (byte)random.Next(GrainAlpha);
        }
        var bitmap = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Bgra32, null, pixels, Size * 4);
        bitmap.Freeze();
        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, Size, Size),
        };
        brush.Freeze();
        return brush;
    }

    // A dark line with a light one inside it, so one of the two shows against anything behind.
    static void AddOutline(Panel root) => root.Children.Add(new Border
    {
        BorderThickness = new Thickness(1),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0xB0, 0x30, 0x30, 0x30)),
        IsHitTestVisible = false,
        SnapsToDevicePixels = true,
        Child = new Border
        {
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)),
        },
    });

    internal static void SetAccent(IntPtr handle, int state, int flags, uint colour)
    {
        var accent = new ACCENT_POLICY { AccentState = state, AccentFlags = flags, GradientColor = colour };
        var size = Marshal.SizeOf<ACCENT_POLICY>();
        var memory = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(accent, memory, false);
            var data = new WINDOWCOMPOSITIONATTRIBDATA { Attrib = WCA_ACCENT_POLICY, Data = memory, Size = size };
            SetWindowCompositionAttribute(handle, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    static bool TransparencyEffectsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is not 0;
        }
    }

    const byte TintAlpha = 0x8C;
    // The most opaque a speck can be, out of 255.
    const int GrainAlpha = 8;

    const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    const int DWMSBT_NONE = 1;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWCP_ROUND = 2;
    const int WCA_ACCENT_POLICY = 19;
    const int ACCENT_ENABLE_TRANSPARENTGRADIENT = 2;
    const int ACCENT_ENABLE_BLURBEHIND = 3;

    [StructLayout(LayoutKind.Sequential)]
    struct ACCENT_POLICY
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WINDOWCOMPOSITIONATTRIBDATA
    {
        public int Attrib;
        public IntPtr Data;
        public int Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MARGINS
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    [DllImport("user32.dll")]
    static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);
}
