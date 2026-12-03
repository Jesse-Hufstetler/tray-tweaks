using System.IO;
using TrayTweaks.Input;

namespace TrayTweaks.Tweaks;

/// <summary>One program the dump key works in: the keys that open its Save As dialog, and what the file is.</summary>
/// <param name="App">Names the folder set on the Dumps tab; versions of one app share it.</param>
public sealed record DumpTarget(string ProcessName, string App, Action OpenSaveAs, string Extension = "");

/// <summary>
/// Ctrl + Shift + D saves what is open in the front app as a new file named after the time, in the
/// folder set for that app on the Dumps tab. The key is claimed only while one of those apps is in
/// front and has a folder, so it keeps its usual meaning everywhere else. Carried over from the
/// AutoHotkey script, except Paint, which had no hotkey there. Unlike the script, nothing is typed
/// unless the Save As dialog really opened.
/// </summary>
public sealed class DumpKeyTweak : ToggleTweak
{
    public static readonly IReadOnlyList<DumpTarget> Targets =
    [
        new("azuredatastudio", "Azure Data Studio", CommandPaletteSaveAs, ".sql"),
        new("LINQPad8", "LINQPad", () => FileMenuSaveAs()),
        new("LINQPad", "LINQPad", () => FileMenuSaveAs()),
        new("Ssms", "SSMS", () => FileMenuSaveAs(before: 500), ".sql"),
        new("sublime_text", "Sublime Text", () => FileMenuSaveAs(), ".txt"),
        new("Code", "VS Code", () => FileMenuSaveAs()),
        new("vbsedit", "VbsEdit", VbsEditSaveAs),
        new("mspaint", "Paint", () => Keyboard.Type(Keyboard.F12), ".png"),
        // Classic Paint, the Windows 7 one installed beside the new Paint.
        new("mspaint1", "Paint", () => Keyboard.Type(Keyboard.F12), ".png"),
    ];

    public static IEnumerable<string> Apps => Targets.Select(target => target.App).Distinct();

    ForegroundWatcher? _watcher;
    HotKey? _hotKey;
    bool _claimFailureLogged;

    public override string Id => "dump-key";
    public override string Name => "Dump key";
    public override string Description => "Ctrl + Shift + D saves the open file under a timestamp, in the folder set for that app on the Dumps tab.";
    public override string Glyph => "";

    public static DumpTarget? TargetFor(string? processName) =>
        Targets.FirstOrDefault(target => target.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase));

    public static string PathFor(DumpTarget target, string folder, DateTime time) =>
        Path.Combine(folder, TimestampKeyTweak.Format(time) + target.Extension);

    public override void Enable()
    {
        _watcher ??= new ForegroundWatcher(Watch);
    }

    public override void Disable()
    {
        _watcher?.Dispose();
        _watcher = null;
        ReleaseKey();
    }

    void Watch()
    {
        var wanted = TargetFor(ForegroundApp.ProcessName()) is { } target && DumpFolders.Resolve(target.App) is not null;
        if (wanted && _hotKey is null)
        {
            try
            {
                _hotKey = new HotKey(Keyboard.Letter('d'), "Ctrl + Shift + D", Pressed, HotKey.Control | HotKey.Shift);
            }
            catch (Exception ex)
            {
                if (!_claimFailureLogged)
                    AppLog.Write("Dump key: " + ex.Message);
                _claimFailureLogged = true;
            }
        }
        else if (!wanted)
        {
            ReleaseKey();
        }
    }

    void ReleaseKey()
    {
        _hotKey?.Dispose();
        _hotKey = null;
    }

    void Pressed()
    {
        var window = ForegroundApp.GetForegroundWindow();
        if (TargetFor(ForegroundApp.ProcessName(window)) is { } target && DumpFolders.Resolve(target.App) is { } folder)
            RunAction?.Invoke(new DumpAction(this, target, window, folder));
    }

    sealed class DumpAction(DumpKeyTweak tweak, DumpTarget target, IntPtr window, string folder) : ActionTweak
    {
        public override string Id => tweak.Id;
        public override string Name => tweak.Name;
        public override string? Run() => Dump(target, window, PathFor(target, folder, DateTime.Now));
    }

    /// <summary>Saves what is open in <paramref name="window"/> to <paramref name="path"/>. Returns what went wrong, or null.</summary>
    public static string? Dump(DumpTarget target, IntPtr window, string path)
    {
        // The menu keys must not combine with the Ctrl and Shift of the hot key.
        if (!Keyboard.WaitForModifiersUp(TimeSpan.FromSeconds(3)))
            return "Nothing was saved: Ctrl, Alt or Shift stayed held down.";
        if (ForegroundApp.GetForegroundWindow() != window)
            return null;

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        target.OpenSaveAs();

        var dialog = WindowSearch.WaitForDialog(window, TimeSpan.FromSeconds(8));
        if (dialog == IntPtr.Zero)
        {
            AppLog.Write($"Dump key: no Save As dialog in {target.App}; the front window is of class {WindowSearch.ClassName(ForegroundApp.GetForegroundWindow())}.");
            return $"Nothing was saved: {target.App}'s Save As dialog didn't open.";
        }

        // The dialog is on screen a moment before its file name box is ready.
        Thread.Sleep(500);
        if (ForegroundApp.GetForegroundWindow() != dialog)
            return "Nothing was saved: the Save As dialog lost the focus.";
        Keyboard.TypeText(path);
        Thread.Sleep(100);
        if (ForegroundApp.GetForegroundWindow() != dialog)
            return "The file wasn't saved: the Save As dialog lost the focus while its name was typed.";
        Keyboard.Type(Keyboard.Enter);
        return null;
    }

    static void FileMenuSaveAs(int before = 0)
    {
        Thread.Sleep(before);
        Keyboard.Chord(Keyboard.Alt, Keyboard.Letter('f'));
        Thread.Sleep(150);
        Keyboard.Type(Keyboard.Letter('a'));
    }

    static void CommandPaletteSaveAs()
    {
        Keyboard.Chord(Keyboard.Control, Keyboard.Shift, Keyboard.Letter('p'));
        Thread.Sleep(100);
        Keyboard.TypeText("save as");
        Thread.Sleep(100);
        Keyboard.Type(Keyboard.Enter);
    }

    static void VbsEditSaveAs()
    {
        Keyboard.Chord(Keyboard.Alt, Keyboard.Letter('f'));
        Thread.Sleep(150);
        Keyboard.Type(Keyboard.Letter('s'), Keyboard.Letter('s'), Keyboard.Enter);
    }
}
