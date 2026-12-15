using System.Globalization;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TrayTweaks.Weather;

namespace TrayTweaks.Dashboard;

public partial class DashboardWindow : Window
{
    static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    static readonly (string Label, TimeZoneInfo Zone)[] UsZones =
    [
        ("Calif (Pacific)", Zone("America/Los_Angeles")),
        ("Ariz (Mntn Std)", Zone("America/Phoenix")),
        ("Mountain Timzn.", Zone("America/Denver")),
        ("Nash/Tex (Cent)", Zone("America/Chicago")),
    ];

    static readonly (string Label, TimeZoneInfo Zone)[] OtherZones =
    [
        ("Reykjavík (UTC)", TimeZoneInfo.Utc),
        ("Frnc (Cent Eur)", Zone("Europe/Paris")),
    ];

    const double SmallTextWidth = 356;
    const double WidestColumn = 720;

    readonly DashboardSettings _settings;
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly WeatherMonitor _weather;
    DateTime _randomAt;
    string _random = "";

    /// <summary>Closed with its own button, menu or Alt + F4, so it should stay closed.</summary>
    public bool ClosedByUser { get; private set; }

    public DashboardWindow(DashboardSettings settings, WeatherMonitor weather)
    {
        _settings = settings;
        _weather = weather;
        InitializeComponent();
        RestorePlace();
        SetDarkness(_settings.Darkness);
        WindowBackdrop.UseClearGlass(this);
        DashboardFrame.Attach(this, () => ClosedByUser = true, SavePlace);
        BuildMenu();
        Root.SizeChanged += (_, e) => ChooseLayout(e.NewSize);

        MouseLeftButtonDown += (_, _) => DragMove();
        MouseEnter += (_, _) => CloseButton.Opacity = 0.8;
        MouseLeave += (_, _) => CloseButton.Opacity = 0;
        CloseButton.Click += (_, _) => CloseByUser();
        Closing += (_, _) => SavePlace();

        _clock.Tick += (_, _) => ShowTime();
        _clock.Start();
        ShowTime();

        // Feels like and dew point are two elements; the row lights up as one.
        Weather.MouseEnter += (_, _) => Feels.HighlightAll = Dew.HighlightAll = true;
        Weather.MouseLeave += (_, _) => Feels.HighlightAll = Dew.HighlightAll = false;

        _weather.Updated += OnWeather;
        ShowWeather();
        Closed += (_, _) =>
        {
            _clock.Stop();
            _weather.Updated -= OnWeather;
        };
    }

    void CloseByUser()
    {
        ClosedByUser = true;
        Close();
    }

    static TimeZoneInfo Zone(string id) => TimeZoneInfo.FindSystemTimeZoneById(id);

    void ChooseLayout(Size size)
    {
        var wide = size.Width > size.Height * 1.3;
        Columns.Orientation = wide ? Orientation.Horizontal : Orientation.Vertical;
        Small.Margin = wide ? new Thickness(20, 0, 0, 0) : new Thickness(0, 16, 0, 0);

        // Stacked, the time and date widen until the whole stack has the window's shape, so they are
        // as large as they can be. Never narrower than the small text.
        Big.Width = SmallTextWidth;
        if (wide || size.Width <= 24 || size.Height <= 24)
            return;
        Columns.UpdateLayout();
        var shape = (size.Width - 24) / (size.Height - 24);
        var grows = (TimeBox.ActualHeight + DateBox.ActualHeight) / SmallTextWidth;
        var fixedHeight = Columns.ActualHeight - TimeBox.ActualHeight - DateBox.ActualHeight;
        var fitted = shape * grows < 1 ? shape * fixedHeight / (1 - shape * grows) : WidestColumn;
        Big.Width = Math.Clamp(fitted, SmallTextWidth, WidestColumn);
    }

    void ShowTime()
    {
        var now = DateTimeOffset.Now;
        WeekDay.Text = now.ToString("ddd", Us);
        Date.Text = $"{now.ToString("MMM", Us)} {Ordinal(now.Day)} {now.Year}";
        Time.Text = now.ToString("h:mm:ss", Us);

        static string Lines((string Label, TimeZoneInfo Zone)[] zones, DateTimeOffset now) =>
            string.Join("\n", zones.Select(z =>
                $"{z.Label}: {TimeZoneInfo.ConvertTime(now, z.Zone).ToString("hh:mm:ss tt", Us)}"));

        Zones.Text = Lines(UsZones, now);

        // New random values every 5 seconds, as on the phone.
        if (DateTime.UtcNow - _randomAt >= TimeSpan.FromSeconds(5))
        {
            _randomAt = DateTime.UtcNow;
            var number = (Random.Shared.NextDouble() * 100_000_000).ToString("N2", Us).PadLeft(13, '0');
            var text = RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789", 20);
            _random = $"Random Number: {number}\nRandom: {text}";
        }
        Extras.Text = Lines(OtherZones, now) + "\n" + _random;
    }

    static string Ordinal(int day) => day + (day is >= 11 and <= 13 ? "th" : (day % 10) switch
    {
        1 => "st",
        2 => "nd",
        3 => "rd",
        _ => "th",
    });

    void OnWeather(WeatherReading reading) => ShowWeather();

    void ShowWeather()
    {
        static string Degrees(double? value) =>
            value is { } v ? $"{Math.Round(v, MidpointRounding.AwayFromZero)}°" : "--°";

        var now = _weather.Current;
        Feels.Text = Degrees(now?.FeelsLike);
        Dew.Text = "/" + Degrees(now?.DewPoint);
        Weather.ToolTip = now is null
            ? "Waiting for the weather"
            : $"Feels like / dew point\n{_weather.PlaceName}, {now.Sources} sources at {_weather.Fetched:t}\n"
                + $"Wind {now.Wind?.ToString("F0") ?? "?"} mph, rain {now.Rain?.ToString("F0") ?? "?"}%";
    }

    void BuildMenu()
    {
        TopmostItem.IsChecked = Topmost = _settings.Topmost;
        TopmostItem.Click += (_, _) =>
        {
            Topmost = _settings.Topmost = TopmostItem.IsChecked;
            _settings.Save();
        };

        foreach (var (name, alpha) in new[] { ("None", 0), ("Light", 60), ("Medium", 115), ("Dark", 175), ("Solid", 255) })
        {
            var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = alpha == _settings.Darkness, Tag = alpha };
            item.Click += (_, _) =>
            {
                SetDarkness(_settings.Darkness = alpha);
                foreach (MenuItem other in DarknessMenu.Items)
                    other.IsChecked = (int)other.Tag == alpha;
                _settings.Save();
            };
            DarknessMenu.Items.Add(item);
        }

        CloseItem.Click += (_, _) => CloseByUser();
    }

    // Never fully clear: a zero-alpha background lets clicks fall through to the window behind.
    void SetDarkness(int alpha) =>
        Root.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(alpha, 1, 255), 0, 0, 0));

    void RestorePlace()
    {
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (_settings is not { Left: { } left, Top: { } top, Width: { } width, Height: { } height })
            return;
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // A monitor that has gone away must not take the window with it.
        if (!screens.IntersectsWith(new Rect(left + 40, top + 40, 1, 1)))
            return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top, Width, Height) = (left, top, width, height);
    }

    void SavePlace()
    {
        var bounds = RestoreBounds;
        if (bounds.IsEmpty)
            return;
        (_settings.Left, _settings.Top, _settings.Width, _settings.Height) =
            (bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        _settings.Save();
    }
}
