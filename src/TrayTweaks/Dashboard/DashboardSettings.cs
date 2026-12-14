using System.IO;
using System.Text.Json;

namespace TrayTweaks.Dashboard;

/// <summary>
/// The desktop dashboard's own file, because TweakManager rewrites settings.json from its own copy.
/// The first run carries over what DeskDash, the app this came from, had saved.
/// </summary>
public sealed class DashboardSettings
{
    /// <summary>Off until asked for from the tray menu; then it opens with the app until the user closes it.</summary>
    public bool Open { get; set; }
    public int Darkness { get; set; }
    public bool Topmost { get; set; }
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }

    /// <summary>Carried over from DeskDash. Used for the weather when settings.json has no WeatherLocation.</summary>
    public string? Location { get; set; }

    static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    internal static string FilePath { get; set; } = Path.Combine(AppData, "TrayTweaks", "dashboard.json");
    internal static string DeskDashPath { get; set; } = Path.Combine(AppData, "DeskDash", "settings.json");

    public static DashboardSettings Load()
    {
        if (Read(FilePath) is { } saved)
            return saved;
        if (Read(DeskDashPath) is not { } carried)
            return new();
        carried.Save();
        return carried;
    }

    static DashboardSettings? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<DashboardSettings>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLog.Write($"The dashboard settings could not be loaded: {ex.GetType().Name}");
            return null;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"The dashboard settings could not be saved: {ex.GetType().Name}");
        }
    }
}
