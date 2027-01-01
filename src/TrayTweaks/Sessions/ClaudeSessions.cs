using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrayTweaks.Sessions;

/// <summary>A Code session of the Claude desktop app. <see cref="Opened"/> is when it was last looked at.</summary>
public sealed record ClaudeSession(string Id, string Title, DateTimeOffset Opened, bool Archived)
{
    public Uri Link => new($"claude://claude.ai/epitaxy/{Id}");
}

/// <summary>
/// Reads the Claude desktop app's own session records, one JSON file each. Read only. The format is
/// internal to that app and undocumented, so an update to it can break this. Chats outside the Code
/// tab are not kept there.
/// </summary>
public static partial class ClaudeSessions
{
    // The id goes into a link that is opened, so anything unexpected is skipped.
    [GeneratedRegex(@"^local_[A-Za-z0-9-]+\z")]
    private static partial Regex SessionId();

    // What each file held when last read, so that looking again only reads the files that changed.
    static readonly Dictionary<string, (DateTime Written, long Length, ClaudeSession? Session)> Cache = [];
    static readonly HashSet<string> Unreadable = [];

    /// <summary>All sessions, archived ones included, the most recently opened first.</summary>
    public static List<ClaudeSession> Load() => Load(Folders());

    internal static List<ClaudeSession> Load(IEnumerable<string> folders)
    {
        var sessions = new Dictionary<string, ClaudeSession>();
        foreach (var file in folders.SelectMany(Files))
        {
            if (ReadFile(file) is { } session
                && (!sessions.TryGetValue(session.Id, out var other) || other.Opened < session.Opened))
                sessions[session.Id] = session;
        }
        return [.. sessions.Values.OrderByDescending(session => session.Opened)];
    }

    static ClaudeSession? ReadFile(string file)
    {
        var known = Cache.TryGetValue(file, out var last);
        try
        {
            var info = new FileInfo(file);
            var (written, length) = (info.LastWriteTimeUtc, info.Length);
            if (known && last.Written == written && last.Length == length)
                return last.Session;
            // The app may be writing the file at this moment.
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var json = JsonDocument.Parse(stream);
            var session = Read(json.RootElement);
            Cache[file] = (written, length, session);
            Unreadable.Remove(file);
            return session;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Keep what was there before, so a row doesn't blink out while its file is being rewritten.
            if (Unreadable.Add(file))
                AppLog.Write($"A Claude session file could not be read: {ex.GetType().Name}");
            return last.Session;
        }
    }

    static ClaudeSession? Read(JsonElement record)
    {
        if (record.ValueKind != JsonValueKind.Object
            || Text(record, "sessionId") is not { } id || !SessionId().IsMatch(id))
            return null;
        var archived = record.TryGetProperty("isArchived", out var flag) && flag.ValueKind == JsonValueKind.True;
        var time = Time(record, "lastFocusedAt") ?? Time(record, "lastActivityAt") ?? Time(record, "createdAt");
        var title = Text(record, "title");
        return time is null ? null : new(id, string.IsNullOrWhiteSpace(title) ? "(untitled)" : title, time.Value, archived);
    }

    static string? Text(JsonElement record, string name) =>
        record.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // Milliseconds since 1970.
    static DateTimeOffset? Time(JsonElement record, string name) =>
        record.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var time) && time is > 0 and < 253_402_000_000_000
            ? DateTimeOffset.FromUnixTimeMilliseconds(time) : null;

    static IEnumerable<string> Files(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.GetFiles(folder, "local_*.json", SearchOption.AllDirectories)
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"Claude sessions could not be listed: {ex.GetType().Name} {ex.Message.Trim()}");
            return [];
        }
    }

    // Where the store is depends on how the Claude app was installed: the packaged (MSIX) app here
    // uses a Claude-Data folder, an unpackaged one the usual %AppData%\Claude.
    static IEnumerable<string> Folders()
    {
        const string store = "claude-code-sessions";
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Path.Combine(roaming, "Claude", store);
        var data = Path.Combine(local, "Claude-Data");
        if (Directory.Exists(data))
            foreach (var profile in Directory.GetDirectories(data))
                yield return Path.Combine(profile, store);
    }
}
