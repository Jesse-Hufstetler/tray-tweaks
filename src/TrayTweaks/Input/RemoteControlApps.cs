namespace TrayTweaks.Input;

/// <summary>
/// Remote-control tools: in these, the mouse's side buttons belong to the other computer, so the
/// button tweaks leave them alone.
/// </summary>
public static class RemoteControlApps
{
    static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase) { "parsecd", "TeamViewer", "synergys" };

    /// <param name="processName">The exe name without ".exe".</param>
    public static bool Contains(string processName) => Names.Contains(processName);
}
