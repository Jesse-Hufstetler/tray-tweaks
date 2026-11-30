using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace TrayTweaks;

/// <summary>
/// A wide blur for Windows 10: the compositor's picture of what is behind a window, run through a
/// Gaussian blur of any strength. The compositor draws over whatever a window paints itself, so it
/// can't go in the WPF window. It gets a bare window of its own, kept exactly behind that one.
/// The interop comes from Jesse's compositor-effects-gallery repo.
/// </summary>
sealed class BlurBackdrop : IDisposable
{
    const float BlurAmount = 30;

    readonly Window _window;
    readonly IntPtr _front;
    readonly System.Windows.Forms.NativeWindow _back = new();
    readonly HwndSourceHook _hook;
    Compositor? _compositor;
    DesktopWindowTarget? _target;

    /// <summary>Call on the UI thread once the window has a handle. Throws where the compositor won't do this.</summary>
    public BlurBackdrop(Window window)
    {
        _window = window;
        _front = new WindowInteropHelper(window).Handle;
        _back.CreateHandle(new System.Windows.Forms.CreateParams
        {
            Style = WS_POPUP,
            ExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP,
        });
        try
        {
            Build();
        }
        catch
        {
            _back.DestroyHandle();
            throw;
        }

        // Windows animates opening and minimizing, which would show the two windows apart.
        var off = 1;
        DwmSetWindowAttribute(_front, DWMWA_TRANSITIONS_FORCEDISABLED, ref off, sizeof(int));
        DwmSetWindowAttribute(_back.Handle, DWMWA_TRANSITIONS_FORCEDISABLED, ref off, sizeof(int));

        _hook = (IntPtr _, int message, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (message == WM_WINDOWPOSCHANGED)
                Follow();
            return IntPtr.Zero;
        };
        HwndSource.FromHwnd(_front)!.AddHook(_hook);
        window.Closed += (_, _) => Dispose();
        Follow();
    }

    void Build()
    {
        EnsureDispatcherQueue();
        // Windows 10's way of letting an ordinary window see the picture behind it.
        WindowBackdrop.SetAccent(_back.Handle, ACCENT_ENABLE_HOSTBACKDROP, 0, 0);

        _compositor = new Compositor();
        _compositor.As<ICompositorDesktopInterop>().CreateDesktopWindowTarget(_back.Handle, false, out var raw);
        _target = DesktopWindowTarget.FromAbi(raw);
        Marshal.Release(raw);

        var effect = new GaussianBlurEffect(new CompositionEffectSourceParameter("behind"), BlurAmount);
        var brush = _compositor.CreateEffectFactory(effect).CreateBrush();
        brush.SetSourceParameter("behind", _compositor.CreateHostBackdropBrush());

        var visual = _compositor.CreateSpriteVisual();
        visual.RelativeSizeAdjustment = Vector2.One;
        visual.Brush = brush;
        _target.Root = visual;
    }

    // Same place and size as the window in front, and just below it. Hidden while that one is.
    void Follow()
    {
        if (_back.Handle == IntPtr.Zero)
            return;
        if (!IsWindowVisible(_front) || IsIconic(_front))
        {
            ShowWindow(_back.Handle, SW_HIDE);
            return;
        }
        GetWindowRect(_front, out var rect);
        SetWindowPos(_back.Handle, _front, rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top,
            SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public void Dispose()
    {
        if (_back.Handle == IntPtr.Zero)
            return;
        HwndSource.FromHwnd(_front)?.RemoveHook(_hook);
        _target?.Dispose();
        _compositor?.Dispose();
        _back.DestroyHandle();
    }

    // Windows.UI.Composition needs a dispatcher queue on the thread that creates the Compositor.
    static IntPtr _queue;

    static void EnsureDispatcherQueue()
    {
        if (_queue != IntPtr.Zero)
            return;
        var options = new DispatcherQueueOptions { Size = 12, ThreadType = 2 /* this thread */, ApartmentType = 2 /* STA */ };
        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options, out _queue));
    }

    const int WS_POPUP = unchecked((int)0x80000000);
    const int WS_EX_TOOLWINDOW = 0x80;
    const int WS_EX_NOACTIVATE = 0x08000000;
    const int WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    const int WM_WINDOWPOSCHANGED = 0x0047;
    const int SW_HIDE = 0;
    const uint SWP_NOACTIVATE = 0x0010;
    const uint SWP_SHOWWINDOW = 0x0040;
    const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
    const int ACCENT_ENABLE_HOSTBACKDROP = 5;

    struct DispatcherQueueOptions
    {
        public int Size, ThreadType, ApartmentType;
    }

    struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("CoreMessaging.dll")]
    static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr hwnd);
}

[ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ICompositorDesktopInterop
{
    void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool isTopmost, out IntPtr target);
}

// What the compositor asks an effect description for.
[ComImport, Guid("2FC57384-A068-44D7-A331-30982FCF7177"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IGraphicsEffectD2D1Interop
{
    [PreserveSig] int GetEffectId(out Guid id);
    [PreserveSig] int GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name, out uint index, out int mapping);
    [PreserveSig] int GetPropertyCount(out uint count);
    [PreserveSig] int GetProperty(uint index, out IntPtr value);
    [PreserveSig] int GetSource(uint index, out IntPtr source);
    [PreserveSig] int GetSourceCount(out uint count);
}

// A description of Direct2D's Gaussian blur, written by hand so that Win2D is not needed.
sealed class GaussianBlurEffect(IGraphicsEffectSource source, float amount)
    : IGraphicsEffect, IGraphicsEffectSource, ICustomQueryInterface
{
    public string Name { get; set; } = "";

    CustomQueryInterfaceResult ICustomQueryInterface.GetInterface(ref Guid iid, out IntPtr ppv)
    {
        if (iid == typeof(IGraphicsEffectD2D1Interop).GUID)
        {
            ppv = Marshal.GetComInterfaceForObject(new Interop(source, amount), typeof(IGraphicsEffectD2D1Interop));
            return CustomQueryInterfaceResult.Handled;
        }
        ppv = IntPtr.Zero;
        return CustomQueryInterfaceResult.NotHandled;
    }

    sealed class Interop(IGraphicsEffectSource source, float amount) : IGraphicsEffectD2D1Interop
    {
        const int E_INVALIDARG = unchecked((int)0x80070057);
        static readonly Guid PropertyValueIid = new("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
        // Standard deviation, optimization (1 = balanced), border mode (1 = hard).
        readonly object[] _properties = [amount, 1u, 1u];

        public int GetEffectId(out Guid id)
        {
            id = new Guid("1feb6d69-2fe6-4ac9-8c58-1d7f93e7a6a5");
            return 0;
        }

        public int GetNamedPropertyMapping(string name, out uint index, out int mapping)
        {
            index = 0;
            mapping = 0;
            return E_INVALIDARG;
        }

        public int GetPropertyCount(out uint count)
        {
            count = (uint)_properties.Length;
            return 0;
        }

        public int GetProperty(uint index, out IntPtr value)
        {
            value = IntPtr.Zero;
            if (index >= _properties.Length)
                return E_INVALIDARG;
            var boxed = MarshalInspectable<object>.FromManaged(_properties[index]);
            var iid = PropertyValueIid;
            var result = Marshal.QueryInterface(boxed, in iid, out value);
            Marshal.Release(boxed);
            return result;
        }

        public int GetSource(uint index, out IntPtr result)
        {
            result = IntPtr.Zero;
            if (index != 0)
                return E_INVALIDARG;
            result = MarshalInterface<IGraphicsEffectSource>.FromManaged(source);
            return 0;
        }

        public int GetSourceCount(out uint count)
        {
            count = 1;
            return 0;
        }
    }
}
