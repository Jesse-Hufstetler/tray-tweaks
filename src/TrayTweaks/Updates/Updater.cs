using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace TrayTweaks.Updates;

/// <summary>A published build: its version, where its zip is and the zip's SHA-256 in hex.</summary>
public sealed record Release(Version Version, string Url, string Sha256);

/// <summary>
/// Keeps the installed copy at the newest GitHub release (built by .github/workflows/release.yml).
/// Only the copy in Program Files updates itself; a build run from the source tree never does.
/// Everything is downloaded and unpacked inside the install folder, which only administrators can
/// write to, so nothing unprivileged can swap the files of this elevated app on the way.
/// </summary>
public static class Updater
{
    public const string SelfCheckArgument = "--self-check";
    public const string UpdatedArgument = "--updated";
    const string AssetName = "TrayTweaks-win-x64.zip";
    const string LatestRelease = "https://api.github.com/repos/Jesse-Hufstetler/tray-tweaks/releases/latest";
    const string DownloadPrefix = "https://github.com/Jesse-Hufstetler/tray-tweaks/releases/download/";
    const string StagingName = "_update";
    const string RetiredName = "_old";

    public static readonly string InstallFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TrayTweaks");

    public static bool IsInstalled { get; } = string.Equals(
        Path.GetDirectoryName(Environment.ProcessPath), InstallFolder, StringComparison.OrdinalIgnoreCase);

    public static Version CurrentVersion { get; } = Trim(Assembly.GetExecutingAssembly().GetName().Version!);

    static Version Trim(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build));

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TrayTweaks/0.2");
        return client;
    }

    /// <summary>The newest release when it is newer than this build, otherwise null.</summary>
    public static async Task<Release?> FindNewer()
    {
        var release = Parse(await Http.GetStringAsync(LatestRelease));
        return release is not null && release.Version > CurrentVersion ? release : null;
    }

    /// <summary>Reads GitHub's "latest release" answer; null when it holds no build this app can verify.</summary>
    public static Release? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version))
            return null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != AssetName)
                continue;
            var url = asset.GetProperty("browser_download_url").GetString();
            var digest = asset.TryGetProperty("digest", out var value) ? value.GetString() : null;
            if (url is null || !url.StartsWith(DownloadPrefix, StringComparison.Ordinal)
                || digest is null || !digest.StartsWith("sha256:", StringComparison.Ordinal))
                return null;
            return new(Trim(version), url, digest["sha256:".Length..]);
        }
        return null;
    }

    /// <summary>
    /// Downloads the release, makes sure its exe can start, and puts its files in place of the
    /// installed ones. Throws, leaving the installed files as they were, if any step fails.
    /// </summary>
    public static async Task Install(Release release)
    {
        var staging = Path.Combine(InstallFolder, StagingName);
        if (Directory.Exists(staging))
            Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);

        var zip = Path.Combine(staging, AssetName);
        await using (var file = File.Create(zip))
        await using (var download = await Http.GetStreamAsync(release.Url))
            await download.CopyToAsync(file);

        var files = Path.Combine(staging, "files");
        await Task.Run(() =>
        {
            Verify(zip, release.Sha256);
            ZipFile.ExtractToDirectory(zip, files);
            SelfCheck(Path.Combine(files, "TrayTweaks.exe"));
        });
        Swap(InstallFolder, files);
    }

    public static void Verify(string file, string sha256)
    {
        using var stream = File.OpenRead(file);
        if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The download does not match the release's checksum.");
    }

    // A build that can't even start must not replace one that works.
    static void SelfCheck(string exe)
    {
        using var process = Process.Start(new ProcessStartInfo(exe, SelfCheckArgument) { UseShellExecute = false })!;
        if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
        {
            process.Kill();
            throw new InvalidOperationException("The new version did not finish its start-up check.");
        }
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"The new version failed its start-up check ({process.ExitCode}).");
    }

    /// <summary>
    /// Replaces what is in <paramref name="folder"/> with what is in <paramref name="incoming"/>.
    /// A running program's files can't be overwritten but can be moved, so the old ones are moved
    /// aside and deleted at the next start. A failure moves everything back.
    /// </summary>
    public static void Swap(string folder, string incoming)
    {
        var retired = Path.Combine(folder, RetiredName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(retired);
        var moved = new List<(string From, string To)>();

        void Move(string from, string to)
        {
            Directory.Move(from, to); // moves files too
            moved.Add((from, to));
        }

        try
        {
            foreach (var entry in Directory.GetFileSystemEntries(folder))
                if (Path.GetFileName(entry) is not (StagingName or RetiredName))
                    Move(entry, Path.Combine(retired, Path.GetFileName(entry)));
            foreach (var entry in Directory.GetFileSystemEntries(incoming))
                Move(entry, Path.Combine(folder, Path.GetFileName(entry)));
        }
        catch
        {
            foreach (var (from, to) in Enumerable.Reverse(moved))
                Directory.Move(to, from);
            throw;
        }
    }

    /// <summary>Starts the freshly installed exe, which waits for this process to end.</summary>
    public static void StartInstalled() => Process.Start(new ProcessStartInfo(
        Path.Combine(InstallFolder, "TrayTweaks.exe"), $"{UpdatedArgument} {Environment.ProcessId}")
    {
        UseShellExecute = false,
        WorkingDirectory = InstallFolder,
    })?.Dispose();

    public static void WaitForExit(int processId)
    {
        try
        {
            using var old = Process.GetProcessById(processId);
            old.WaitForExit(TimeSpan.FromSeconds(30));
        }
        catch (ArgumentException)
        {
            // Already gone.
        }
    }

    /// <summary>Deletes what earlier updates left behind. Whatever is still in use waits for next time.</summary>
    public static void CleanUp()
    {
        if (!IsInstalled)
            return;
        foreach (var name in new[] { StagingName, RetiredName })
        {
            try
            {
                var path = Path.Combine(InstallFolder, name);
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }
}
