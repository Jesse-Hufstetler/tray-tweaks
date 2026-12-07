using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using System.Windows;
using TrayTweaks.Secrets;
using TrayTweaks.Updates;

namespace TrayTweaks;

public partial class App : Application
{
    Mutex? _singleInstance;
    TrayIcon? _tray;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The updater runs a downloaded build this way to see that it starts at all.
        if (e.Args.Contains(Updater.SelfCheckArgument))
        {
            Shutdown(0);
            return;
        }
        // For installerinstall.ps1.
        if (e.Args.Contains("--register-startup"))
        {
            StartupRegistration.SetEnabled(true);
            Shutdown(0);
            return;
        }
        var updated = false;
        if (e.Args is [Updater.UpdatedArgument, var previous] && int.TryParse(previous, out var processId))
        {
            updated = true;
            Updater.WaitForExit(processId);
        }

        // For dev.ps1: a build from source takes over from the copy that is running.
        if (e.Args.Contains("--replace"))
            EndOtherCopies();

        _singleInstance = new Mutex(true, @"Local\TrayTweaks.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        _tray = new TrayIcon();
        Updater.CleanUp();
        if (updated)
        {
            AppLog.Write($"Updated to {AppVersion.Text}");
            _tray.Notify($"Updated to version {AppVersion.Text}.");
        }

        // A secret saved by a copy started from another app's sandbox, or under another account,
        // is invisible or unreadable here, and nothing else would say so.
        using var identity = WindowsIdentity.GetCurrent();
        var readable = SecretStore.Slots.Select(slot => $"{slot.Id}={(SecretStore.Default.Has(slot.Id) ? SecretStore.Default.Get(slot.Id) is null ? "unreadable" : "ok" : "not set")}");
        AppLog.Write($"{AppVersion.Line}. Started as {identity.Name}, admin={new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)}, logon type {identity.AuthenticationType}, secrets: {string.Join(", ", readable)}");
    }

    static void EndOtherCopies()
    {
        using var current = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(current.ProcessName))
        {
            using (other)
            {
                if (other.Id == current.Id || other.SessionId != current.SessionId)
                    continue;
                try
                {
                    other.Kill();
                    other.WaitForExit(TimeSpan.FromSeconds(10));
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    AppLog.Write($"The running copy could not be ended: {ex.Message}");
                }
            }
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
