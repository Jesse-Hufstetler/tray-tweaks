using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TrayTweaks.Input;

/// <summary>
/// Calls back on the UI thread when another window comes to the front. Create and dispose it there.
/// It also checks once a second, in case Windows doesn't report a change.
/// </summary>
public sealed class ForegroundWatcher : IDisposable
{
    const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    const uint WINEVENT_OUTOFCONTEXT = 0;

    readonly WinEventProc _callback;
    readonly DispatcherTimer _timer;
    IntPtr _hook;

    public ForegroundWatcher(Action changed)
    {
        _callback = (_, _, _, _, _, _, _) => changed();
        _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _callback, 0, 0, WINEVENT_OUTOFCONTEXT);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => changed();
        _timer.Start();
        changed();
    }

    public void Dispose()
    {
        _timer.Stop();
        if (_hook != IntPtr.Zero)
            UnhookWinEvent(_hook);
        _hook = IntPtr.Zero;
    }

    delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr window, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(IntPtr hook);
}
