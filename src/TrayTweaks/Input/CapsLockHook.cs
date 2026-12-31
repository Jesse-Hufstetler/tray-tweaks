using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TrayTweaks.Input;

/// <summary>
/// Turns Caps Lock into a Shift key. It is a low-level keyboard hook, so every keystroke passes
/// through <see cref="Callback"/>; it looks only at Caps Lock, never at the others, and keeps nothing.
/// Caps Lock is swallowed before Windows toggles it, and Shift is pressed and released in its place.
/// Create and dispose it on the UI thread.
/// </summary>
public sealed class CapsLockHook : IDisposable
{
    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYUP = 0x0101;
    const int WM_SYSKEYUP = 0x0105;
    const ushort VkCapital = 0x14;

    readonly HookProc _proc;
    bool _shiftDown;
    IntPtr _hook;

    public CapsLockHook()
    {
        // A Caps Lock that is already on would otherwise stay on with nothing left to turn it off.
        if ((GetKeyState(VkCapital) & 1) != 0)
            Keyboard.Chord(VkCapital);
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
            throw new Win32Exception();
    }

    public void Dispose()
    {
        if (_hook == IntPtr.Zero)
            return;
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        // Switched off while the key was held: the release would no longer be seen.
        Release();
    }

    IntPtr Callback(int code, IntPtr wParam, IntPtr lParam)
    {
        // The key code is the first field of the structure lParam points to.
        if (code < 0 || (uint)Marshal.ReadInt32(lParam) != VkCapital)
            return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);

        if (wParam == WM_KEYUP || wParam == WM_SYSKEYUP)
            Release();
        else if (!_shiftDown)
        {
            _shiftDown = true;
            Keyboard.Hold(Keyboard.LeftShift);
        }
        return 1;
    }

    void Release()
    {
        if (!_shiftDown)
            return;
        _shiftDown = false;
        Keyboard.Release(Keyboard.LeftShift);
    }

    delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern short GetKeyState(int key);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string? lpModuleName);
}
