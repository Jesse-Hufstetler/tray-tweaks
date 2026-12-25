using TrayTweaks.Input;

namespace TrayTweaks.Tweaks;

/// <summary>
/// Volume keys for keyboards without media keys: Ctrl + Alt + Up and Down change the volume (held, they
/// repeat) and Ctrl + Alt + M mutes. They press the media volume keys, so Windows shows its volume
/// overlay and handles the step size and un-muting as it does for a keyboard that has those keys.
/// </summary>
public sealed class VolumeKeysTweak : ToggleTweak
{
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
            _hotKeys.Add(new HotKey(VkUp, "Ctrl + Alt + Up", () => Keyboard.Chord(Keyboard.VolumeUp), modifiers, repeat: true));
            _hotKeys.Add(new HotKey(VkDown, "Ctrl + Alt + Down", () => Keyboard.Chord(Keyboard.VolumeDown), modifiers, repeat: true));
            _hotKeys.Add(new HotKey(Keyboard.Letter('m'), "Ctrl + Alt + M", () => Keyboard.Chord(Keyboard.VolumeMute), modifiers));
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
}
