using System.IO;
using System.Runtime.InteropServices;

namespace TrayTweaks.Input;

/// <summary>
/// Says whether a game is in front, so the tweaks that send keys or close things can stay out of
/// it. Any one of three things counts: Windows reports a full-screen app in front (the same check
/// it uses to hold back notifications while gaming), the program's exe sits in a game launcher's
/// library folder, or its name is on the list in <see cref="KnownGameApps"/> or the settings file.
/// </summary>
public static class GameDetector
{
    // Folders games are installed into, wherever the drive or the library is.
    static readonly string[] GameFolders =
    [
        @"\steamapps\common\", @"\Epic Games\", @"\GOG Galaxy\Games\", @"\GOG Games\", @"\XboxGames\",
        @"\Riot Games\", @"\Ubisoft Game Launcher\games\", @"\EA Games\", @"\Origin Games\",
    ];

    /// <summary>Games the other two checks can miss: windowed, and not in a launcher's folder.</summary>
    public static readonly IReadOnlyList<string> KnownGameApps = ["javaw", "Minecraft.Windows"];

    static readonly Lazy<HashSet<string>> ExtraApps = new(() =>
        new(AppSettings.Load().GameApps ?? [], StringComparer.OrdinalIgnoreCase));

    public static bool IsGameInFront() => IsGame(ForegroundApp.GetForegroundWindow());

    public static bool IsGame(IntPtr window)
    {
        if (window == IntPtr.Zero)
            return false;
        if (FullScreenAppRunning())
            return true;
        return ForegroundApp.ProcessPath(window) is { } path && IsGameProgram(path, ExtraApps.Value);
    }

    /// <summary>Whether this exe is a game by where it is installed or what it is called.</summary>
    public static bool IsGameProgram(string exePath, IReadOnlySet<string>? extraApps = null)
    {
        foreach (var folder in GameFolders)
            if (exePath.Contains(folder, StringComparison.OrdinalIgnoreCase))
                return true;
        var name = Path.GetFileNameWithoutExtension(exePath);
        return KnownGameApps.Contains(name, StringComparer.OrdinalIgnoreCase) || extraApps?.Contains(name) == true;
    }

    // QUNS_BUSY: a full-screen app (borderless or not) is running. QUNS_RUNNING_D3D_FULL_SCREEN: an
    // exclusive full-screen Direct3D app is running.
    static bool FullScreenAppRunning() =>
        SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3;

    [DllImport("shell32.dll")]
    static extern int SHQueryUserNotificationState(out int state);
}
