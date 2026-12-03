using System.IO;
using System.Text.Json;

namespace TrayTweaks;

/// <summary>
/// Where the dump key saves, per app: set on the Dumps tab and kept on this PC only. Folders may use
/// environment variables, such as %USERPROFILE%. Its own file, because TweakManager rewrites
/// settings.json from its own copy.
/// </summary>
public static class DumpFolders
{
    internal static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayTweaks", "dumps.json");

    static Dictionary<string, string>? _folders;

    static Dictionary<string, string> Folders => _folders ??= Load();

    /// <summary>The folder as typed, or "" when none is set.</summary>
    public static string Get(string app) => Folders.GetValueOrDefault(app, "");

    /// <summary>The folder with variables filled in, or null when none is set or it isn't a full path.</summary>
    public static string? Resolve(string app)
    {
        var folder = Environment.ExpandEnvironmentVariables(Get(app).Trim().Trim('"'));
        return Path.IsPathFullyQualified(folder) ? folder : null;
    }

    public static void Set(string app, string folder)
    {
        if (folder == Get(app))
            return;
        if (folder.Length == 0)
            Folders.Remove(app);
        else
            Folders[app] = folder;
        Save();
    }

    static Dictionary<string, string> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            AppLog.Write($"The dump folders could not be loaded: {ex.GetType().Name} {ex.Message.Trim()}");
        }
        return [];
    }

    static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Folders, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"The dump folders could not be saved: {ex.GetType().Name} {ex.Message.Trim()}");
        }
    }
}
