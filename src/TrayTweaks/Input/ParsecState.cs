using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace TrayTweaks.Input;

/// <summary>
/// Whether Parsec is showing its own screens (the computer list) or a session with another computer.
/// Its window doesn't say, but its log does: each connection writes "Client Status received: N", 20
/// while connecting, 0 once in, and a negative number when it is over. Those meanings were read off
/// the log, not from any documentation of Parsec's.
/// </summary>
public static partial class ParsecState
{
    // Far more than the status lines are ever apart in practice. If none is in it, the answer is "no".
    const int Tail = 1024 * 1024;

    [GeneratedRegex(@"Client Status received: (-?\d+)")]
    private static partial Regex Status();

    /// <summary>
    /// True only when the log clearly says the last connection is over. Anything else, a missing or
    /// unreadable log included, is false, so that a button is left to a session that may be open.
    /// </summary>
    public static bool OnComputerList()
    {
        // Installed for one user, or for the whole computer; whichever log was written last is the live one.
        var log = new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData }
            .Select(folder => new FileInfo(Path.Combine(Environment.GetFolderPath(folder), "Parsec", "log.txt")))
            .Where(file => file.Exists)
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault();
        return log is not null && OnComputerList(log.FullName);
    }

    internal static bool OnComputerList(string logFile)
    {
        try
        {
            using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(-Math.Min(Tail, stream.Length), SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var last = Status().Matches(reader.ReadToEnd()).LastOrDefault();
            return last is not null && last.Groups[1].Value.StartsWith('-');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Write($"Parsec's log could not be read: {ex.GetType().Name} {ex.Message.Trim()}");
            return false;
        }
    }
}
