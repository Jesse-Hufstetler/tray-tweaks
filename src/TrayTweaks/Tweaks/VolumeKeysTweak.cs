using TrayTweaks.Audio;
using TrayTweaks.Input;

namespace TrayTweaks.Tweaks;

/// <summary>
/// Volume keys for keyboards without media keys: Ctrl + Alt + Up and Down change the volume (held, they
/// repeat) and Ctrl + Alt + M mutes. Like the volume slider, they change it silently.
/// </summary>
public sealed class VolumeKeysTweak : ToggleTweak
{
    const int Step = 2;
    const ushort VkUp = 0x26;
    const ushort VkDown = 0x28;

    readonly List<HotKey> _hotKeys = [];

    public override string Id => "volume-keys";
    public override string Name => "Volume keys";
    public override string Description => "Ctrl + Alt + Up and Down change the volume, Ctrl + Alt + M mutes. For keyboards without media keys.";
    public override string Glyph => "\uE767";

    public override void Enable()
    {
        if (_hotKeys.Count > 0)
            return;
        const uint modifiers = HotKey.Control | HotKey.Alt;
        try
        {
            _hotKeys.Add(new HotKey(VkUp, "Ctrl + Alt + Up", () => Change(Step), modifiers, repeat: true));
            _hotKeys.Add(new HotKey(VkDown, "Ctrl + Alt + Down", () => Change(-Step), modifiers, repeat: true));
            _hotKeys.Add(new HotKey(Keyboard.Letter('m'), "Ctrl + Alt + M", ToggleMute, modifiers));
        }
        catch
        {
            Disable();
            throw;
        }
    }

    public override void Disable()
    {
        _hotKeys.ForEach(hotKey => hotKey.Dispose());
        _hotKeys.Clear();
    }

    static void Change(int delta)
    {
        if (MasterVolume.Change(delta) is null)
            return;
        // Turning it up while muted un-mutes, as with the wheel and the Windows flyout.
        if (delta > 0 && MasterVolume.IsMuted() == true)
            MasterVolume.SetMuted(false);
    }

    static void ToggleMute() => MasterVolume.SetMuted(MasterVolume.IsMuted() != true);
}
