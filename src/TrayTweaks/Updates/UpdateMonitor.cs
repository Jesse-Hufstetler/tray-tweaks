using System.Windows.Threading;

namespace TrayTweaks.Updates;

/// <summary>
/// Looks for a new release shortly after start and then hourly, and installs it without asking.
/// Runs on the UI thread.
/// </summary>
/// <param name="busy">True while restarting would lose something the user is doing.</param>
/// <param name="notify">Shows the user a message.</param>
/// <param name="restart">Starts the new version and ends this one.</param>
public sealed class UpdateMonitor(Func<bool> busy, Action<string> notify, Action restart) : IDisposable
{
    static readonly TimeSpan FirstCheck = TimeSpan.FromMinutes(1);
    static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);

    readonly DispatcherTimer _timer = new() { Interval = FirstCheck };
    Version? _failed;
    bool _checking;

    public void Start()
    {
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = CheckEvery;
            await Check(asked: false);
        };
        _timer.Start();
    }

    /// <param name="asked">The user asked, so every outcome is reported and a failed version is tried again.</param>
    public async Task Check(bool asked)
    {
        if (_checking)
            return;
        _checking = true;
        Release? release = null;
        try
        {
            release = await Updater.FindNewer();
            if (release is null)
            {
                if (asked)
                    notify($"Version {AppVersion.Text} is the newest.");
                return;
            }
            if (!asked && (release.Version.Equals(_failed) || busy()))
                return;
            AppLog.Write($"Updating from {AppVersion.Text} to {AppVersion.Show(release.Version)}");
            await Updater.Install(release);
            restart();
        }
        catch (Exception ex)
        {
            AppLog.Write($"Update failed: {ex.GetType().Name} {ex.Message.Trim()}");
            // Said once for a build that won't install; being offline is not worth a message.
            var first = release is not null && !release.Version.Equals(_failed);
            _failed = release?.Version ?? _failed;
            if (asked || first)
                notify($"The update failed: {ex.Message}");
        }
        finally
        {
            _checking = false;
        }
    }

    public void Dispose() => _timer.Stop();
}
