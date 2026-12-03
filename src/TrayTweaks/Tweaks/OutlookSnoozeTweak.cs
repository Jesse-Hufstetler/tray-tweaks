using System.Windows.Threading;
using TrayTweaks.Input;

namespace TrayTweaks.Tweaks;

/// <summary>
/// Ctrl + Shift + S in front of Outlook's reminder window snoozes it for three minutes, a choice the
/// window's own list doesn't have. The key is claimed only while a reminder window is open, so Save As
/// in every other app is left alone the rest of the time.
/// </summary>
public sealed class OutlookSnoozeTweak : ToggleTweak
{
    const string SnoozeText = "3 mins";

    DispatcherTimer? _timer;
    HotKey? _hotKey;
    bool _claimFailureLogged;

    public override string Id => "outlook-snooze";
    public override bool IsWork => true;
    public override bool OnByDefault => false;
    public override string Name => "Outlook 3-minute snooze";
    public override string Description => "While Outlook's reminder window is open, Ctrl + Shift + S snoozes it for 3 minutes.";
    public override string Glyph => "";

    public override void Enable()
    {
        if (_timer is not null)
            return;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Watch();
        _timer.Start();
    }

    public override void Disable()
    {
        _timer?.Stop();
        _timer = null;
        ReleaseKey();
    }

    public static bool IsReminderWindow(string? processName, string title) =>
        string.Equals(processName, "OUTLOOK", StringComparison.OrdinalIgnoreCase)
        && title.Contains("Reminder", StringComparison.OrdinalIgnoreCase);

    public static IntPtr FindReminderWindow() =>
        WindowSearch.FindByTitle("Reminder", window => IsReminderWindow(ForegroundApp.ProcessName(window), ForegroundApp.WindowTitle(window)));

    void Watch()
    {
        var open = FindReminderWindow() != IntPtr.Zero;
        if (open && _hotKey is null)
        {
            try
            {
                _hotKey = new HotKey(Keyboard.Letter('s'), "Ctrl + Shift + S", Pressed, HotKey.Control | HotKey.Shift);
            }
            catch (Exception ex)
            {
                if (!_claimFailureLogged)
                    AppLog.Write("Outlook snooze: " + ex.Message);
                _claimFailureLogged = true;
            }
        }
        else if (!open)
        {
            ReleaseKey();
            _claimFailureLogged = false;
        }
    }

    void ReleaseKey()
    {
        _hotKey?.Dispose();
        _hotKey = null;
    }

    void Pressed()
    {
        var window = FindReminderWindow();
        if (window != IntPtr.Zero)
            Task.Run(() => Snooze(window));
    }

    /// <summary>Focuses the reminder window and types the snooze time into the snooze box, three Tab stops back from where the focus starts.</summary>
    public static void Snooze(IntPtr window)
    {
        Keyboard.ReleaseModifiers();
        if (!WindowSearch.Activate(window))
            return;
        Thread.Sleep(100);
        for (var i = 0; i < 3; i++)
        {
            Keyboard.Chord(Keyboard.Shift, Keyboard.Tab);
            Thread.Sleep(30);
        }
        Keyboard.TypeText(SnoozeText);
        Keyboard.Type(Keyboard.Enter);
    }
}
