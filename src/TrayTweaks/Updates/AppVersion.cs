namespace TrayTweaks.Updates;

/// <summary>
/// The build's version is the UTC time it was made, as <c>YYYY.MMDD.HHMM</c>: 2026.1207.1530 is 7 Dec 2026,
/// 15:30 UTC. It is a real version number (each part is below 65535, and a later build is always a
/// higher number), so it also orders releases, and it is much higher than the 0.2.n numbers used before.
/// .github/workflows/release.yml stamps releases; a build from source stamps its own build time.
/// </summary>
public static class AppVersion
{
    /// <summary>For comparing: the version of this build.</summary>
    public static Version Current => Updater.CurrentVersion;

    /// <summary>For showing: "2026.1207.1530", with the zeros a Version drops put back.</summary>
    public static string Show(Version version) =>
        version.Major >= 2000 ? $"{version.Major}.{version.Minor:0000}.{version.Build:0000}" : version.ToString();

    public static string Text => Show(Current);

    /// <summary>Says whether this copy is the kind that keeps itself up to date.</summary>
    public static string Kind => Updater.IsInstalled
        ? "installed copy, updates itself"
        : "built from source, does not update itself";

    /// <summary>The last line of the tray tooltip, and a line in the log.</summary>
    public static string Line => Updater.IsInstalled ? $"TrayTweaks {Text}" : $"TrayTweaks {Text} (source build)";
}
