using TrayTweaks.Input;

namespace TrayTweaks.Tweaks;

/// <summary>Caps Lock acts as a Shift key, so it can no longer be left on by accident.</summary>
public sealed class CapsLockShiftTweak : ToggleTweak
{
    CapsLockHook? _hook;

    public override string Id => "caps-lock-shift";
    public override string Name => "Caps Lock as Shift";
    public override string Description => "Caps Lock works as a Shift key instead of locking capitals.";
    public override string Glyph => "\uE765";

    public override void Enable() => _hook ??= new CapsLockHook();

    public override void Disable()
    {
        _hook?.Dispose();
        _hook = null;
    }
}
