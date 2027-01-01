using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using TrayTweaks.Dashboard;
using TrayTweaks.Input;
using TrayTweaks.Sessions;
using TrayTweaks.Updates;
using TrayTweaks.Weather;
using Forms = System.Windows.Forms;

namespace TrayTweaks;

public sealed class TrayIcon : IDisposable
{
    readonly TweakManager _tweaks = new();
    readonly Forms.NotifyIcon _icon;
    SettingsWindow? _settings;
    long _settingsDeactivated;
    ClaudeSessionsWindow? _sessions;
    readonly DashboardSettings _dashboardSettings = DashboardSettings.Load();
    DashboardWindow? _dashboard;
    readonly WeatherMonitor _weather;
    System.Drawing.Icon? _drawnIcon;
    (string, int, int) _drawn;

    readonly UpdateMonitor _updates;

    const string WeatherPage = "https://jesse-hufstetler.github.io/weather.html";

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);

    public TrayIcon()
    {
        _icon = new Forms.NotifyIcon { Text = AppVersion.Line };
        // The icon is the weather; the monitor shows "--" until the first forecast arrives.
        _weather = new(AppSettings.Load().WeatherLocation ?? _dashboardSettings.Location);
        _weather.Updated += ShowWeather;
        _weather.Start();
        _icon.Visible = true;
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Right)
                ShowMenu();
            else if (e.Button == Forms.MouseButtons.Left)
                ToggleSettings();
        };

        _tweaks.TweakFailed += (tweak, ex) =>
            _icon.ShowBalloonTip(5000, $"{tweak.Name} failed", ex.Message, Forms.ToolTipIcon.Error);
        _tweaks.ActionFinished += (tweak, message) =>
            _icon.ShowBalloonTip(5000, tweak.Name, message, Forms.ToolTipIcon.Info);
        _tweaks.StartEnabledTweaks();

        // Not while Settings is open: a restart would drop a password being typed there.
        _updates = new(() => _settings is not null, Notify, () =>
        {
            Updater.StartInstalled();
            Application.Current.Shutdown();
        });
        if (Updater.IsInstalled)
            _updates.Start();

        // Not activated: opening with the app must not take the focus from what is being typed.
        if (_dashboardSettings.Open)
            ShowDashboard(activate: false);
    }

    public void Notify(string message) => _icon.ShowBalloonTip(5000, "TrayTweaks", message, Forms.ToolTipIcon.Info);

    // The version goes last, and it is the weather that gives way: NotifyIcon refuses tooltips over 127 characters.
    static string Tooltip(string weather)
    {
        var room = 127 - AppVersion.Line.Length - 1;
        return (weather.Length <= room ? weather : weather[..room]) + "\n" + AppVersion.Line;
    }

    void ShowWeather(WeatherReading reading)
    {
        _icon.Text = Tooltip(reading.Tooltip);

        var size = Forms.SystemInformation.SmallIconSize.Width;
        var background = WeatherIcon.Background(reading.Tint);
        if (_drawn == (reading.Text, background.ToArgb(), size))
            return;
        var icon = WeatherIcon.Create(reading.Text, background, size);
        _icon.Icon = icon;
        _drawnIcon?.Dispose();
        _drawnIcon = icon;
        _drawn = (reading.Text, background.ToArgb(), size);
    }

    static void OpenWeatherPage()
    {
        // The browser must not inherit this app's administrator rights.
        if (!UnelevatedLauncher.Start(WeatherPage))
            AppLog.Write("The weather page could not be opened: Explorer was not available.");
    }

    void ShowMenu()
    {
        // MousePoint only keeps the menu on the screen, so a tall menu opened from the tray
        // slid under the taskbar. Place it at the mouse, then pull it inside the work area.
        var menu = new ContextMenu
        {
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = (popupSize, _, _) =>
            {
                var cursor = System.Windows.Forms.Cursor.Position;
                var area = System.Windows.Forms.Screen.FromPoint(cursor).WorkingArea;
                var x = Math.Max(area.Left, Math.Min(cursor.X, area.Right - (int)popupSize.Width));
                var y = Math.Max(area.Top, Math.Min(cursor.Y, area.Bottom - (int)popupSize.Height));
                return [new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.None)];
            },
        };

        // First, so it is plain which copy is answering: dev.ps1 swaps one for the other.
        var kind = Updater.IsInstalled ? "Installed version" : "Dev version";
        menu.Items.Add(new MenuItem { Header = $"{kind}  {AppVersion.Text}", IsEnabled = false });
        menu.Items.Add(new Separator());

        // The tweaks are behind one item to keep the menu short; Settings is where they are usually changed.
        var tweaks = new MenuItem { Header = "Tweaks", Icon = GlyphIcon("\uE90F") };
        menu.Items.Add(tweaks);

        foreach (var action in TweakManager.AllTweaks.OfType<ActionTweak>())
        {
            var item = CommandItem(action.Name, action.Glyph, () => _tweaks.Run(action));
            item.ToolTip = action.Description;
            tweaks.Items.Add(item);
        }

        var workStarted = false;
        foreach (var toggle in TweakManager.AllTweaks.OfType<ToggleTweak>().OrderBy(toggle => toggle.IsWork))
        {
            if (toggle.IsWork && !workStarted)
            {
                workStarted = true;
                tweaks.Items.Add(new Separator());
                tweaks.Items.Add(new MenuItem { Header = "Work", IsEnabled = false });
            }

            // Not IsCheckable: the Fluent theme gives checkable items their own column,
            // which leaves the icons of the other items indented. The check goes in the icon slot instead.
            var enabled = _tweaks.IsEnabled(toggle);
            var item = new MenuItem
            {
                Header = toggle.Name,
                Icon = enabled ? GlyphIcon("") : null,
                ToolTip = toggle.Description,
            };
            AutomationProperties.SetItemStatus(item, enabled ? "On" : "Off");
            item.Click += (_, _) => _tweaks.SetEnabled(toggle, !enabled);
            tweaks.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        var sessions = CommandItem("Claude sessions", "\uE8BD", ShowClaudeSessions);
        // Claude's own logo where it can be had; the speech bubble otherwise.
        if (ClaudeIcon.Load() is { } logo)
            sessions.Icon = new Image { Source = logo, Width = 16, Height = 16 };
        menu.Items.Add(sessions);
        menu.Items.Add(CommandItem("Desktop dashboard", "\uE7F4", () => ShowDashboard()));
        menu.Items.Add(CommandItem("Weather consensus", "", OpenWeatherPage));
        menu.Items.Add(CommandItem("Settings", "", ShowSettings));
        if (Updater.IsInstalled)
            menu.Items.Add(CommandItem($"Check for updates ({AppVersion.Text})", "",
                () => _ = _updates.Check(asked: true)));
        menu.Items.Add(CommandItem("Exit", "", () => Application.Current.Shutdown()));

        // Volume at the very bottom: scroll the wheel over it to change the volume silently.
        // The item has no template of its own so the Fluent menu highlight doesn't paint over the slider.
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        var exit = (MenuItem)menu.Items[menu.Items.Count - 1]; // Exit, the last item so far
        menu.Items.Add(new Separator());
        var volume = new Audio.VolumeControl { MinWidth = 230, HorizontalAlignment = HorizontalAlignment.Stretch };
        // Put the mute glyph in the icon column: line it up with the Exit item's icon once laid out.
        volume.Loaded += (_, _) =>
        {
            if (exit.Icon is FrameworkElement icon)
                volume.AlignGlyphWith(icon, menu);
        };
        menu.Items.Add(new MenuItem
        {
            Header = volume,
            StaysOpenOnClick = true,
            Focusable = false,
            Template = new ControlTemplate(typeof(MenuItem)) { VisualTree = presenter },
        });

        WindowBackdrop.UseMenuGlass(menu);

        // A menu opened from the tray only closes on an outside click if it owns the foreground.
        menu.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(menu) is HwndSource source)
                SetForegroundWindow(source.Handle);
        };
        menu.IsOpen = true;
    }

    static MenuItem CommandItem(string text, string glyph, Action action)
    {
        var item = new MenuItem { Header = text, Icon = GlyphIcon(glyph) };
        item.Click += (_, _) => action();
        return item;
    }

    static TextBlock GlyphIcon(string glyph) => new()
    {
        Text = glyph,
        FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
        FontSize = 16,
        Width = 16,
        TextAlignment = TextAlignment.Center,
    };

    // Pressing the icon takes the focus from Settings before the click arrives, so a window that
    // lost it a moment ago is the one the click was meant to put away.
    void ToggleSettings()
    {
        var wasInFront = _settings is { IsVisible: true, WindowState: not WindowState.Minimized }
            && (_settings.IsActive || Environment.TickCount64 - _settingsDeactivated < 750);
        if (wasInFront)
            _settings!.Close();
        else
            ShowSettings();
    }

    void ShowSettings()
    {
        if (_settings is null)
        {
            _settings = new SettingsWindow(_tweaks);
            _settings.Closed += (_, _) => _settings = null;
            _settings.Deactivated += (_, _) => _settingsDeactivated = Environment.TickCount64;
            _settings.Show();
        }
        if (_settings.WindowState == WindowState.Minimized)
            _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }

    void ShowClaudeSessions()
    {
        if (_sessions is null)
        {
            _sessions = new ClaudeSessionsWindow();
            _sessions.Closed += (_, _) => _sessions = null;
            _sessions.Show();
        }
        if (_sessions.WindowState == WindowState.Minimized)
            _sessions.WindowState = WindowState.Normal;
        _sessions.Activate();
    }

    void ShowDashboard(bool activate = true)
    {
        if (_dashboard is null)
        {
            var window = new DashboardWindow(_dashboardSettings, _weather) { ShowActivated = activate };
            window.Closed += (_, _) =>
            {
                _dashboard = null;
                if (window.ClosedByUser)
                    SetDashboardOpen(false);
            };
            _dashboard = window;
            window.Show();
        }
        SetDashboardOpen(true);
        if (!activate)
            return;
        if (_dashboard.WindowState == WindowState.Minimized)
            _dashboard.WindowState = WindowState.Normal;
        _dashboard.Activate();
    }

    void SetDashboardOpen(bool open)
    {
        if (_dashboardSettings.Open == open)
            return;
        _dashboardSettings.Open = open;
        _dashboardSettings.Save();
    }

    public void Dispose()
    {
        _updates.Dispose();
        _weather.Dispose();
        _tweaks.StopAll();
        _icon.Visible = false;
        _icon.Dispose();
        _drawnIcon?.Dispose();
    }
}
