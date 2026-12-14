using System.Windows.Threading;

namespace TrayTweaks.Weather;

/// <summary>What the tray shows: the icon's text, how yellow it is (0 to 1), and the tooltip.</summary>
public sealed record WeatherReading(string Text, double Tint, string Tooltip);

/// <summary>
/// Keeps the current weather up to date. Forecasts are fetched every 15 minutes and re-read
/// every minute, so the number follows the hour even between fetches. Runs on the UI thread.
/// </summary>
public sealed class WeatherMonitor : IDisposable
{
    // The yellow starts where the weather page's gradient leaves green, and is full where the
    // page's colour says there is no doubt: orange for wind, deep blue for rain chance.
    public const double WindTintFromMph = 10;
    public const double WindTintFullMph = 25;
    public const double RainTintFromPercent = 23;
    public const double RainTintFullPercent = 64;

    /// <summary>How yellow the icon is, from 0 to 1: the worse of the wind and the rain chance.</summary>
    public static double Tint(double? windMph, double? rainPercent)
    {
        static double Ramp(double? value, double from, double full) =>
            value is { } v ? Math.Clamp((v - from) / (full - from), 0, 1) : 0;

        return Math.Max(Ramp(windMph, WindTintFromMph, WindTintFullMph),
            Ramp(rainPercent, RainTintFromPercent, RainTintFullPercent));
    }

    static readonly TimeSpan FetchEvery = TimeSpan.FromMinutes(15);
    static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);
    static readonly TimeSpan StaleAfter = TimeSpan.FromHours(3);

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    readonly string? _location;
    IReadOnlyList<Series> _series = [];
    Place? _place;
    DateTimeOffset _fetched = DateTimeOffset.MinValue;
    DateTimeOffset _nextFetch = DateTimeOffset.MinValue;
    bool _fetching;

    public event Action<WeatherReading>? Updated;

    /// <summary>The consensus for now, or null while there is none fresh enough.</summary>
    public Conditions? Current { get; private set; }
    public string? PlaceName => _place?.Name;
    public DateTimeOffset Fetched => _fetched;

    public WeatherMonitor(string? location)
    {
        _location = location;
        _timer.Tick += (_, _) => Tick();
    }

    public void Start()
    {
        _timer.Start();
        Tick();
    }

    async void Tick()
    {
        Publish();
        if (_fetching || DateTimeOffset.Now < _nextFetch)
            return;
        _fetching = true;
        _nextFetch = DateTimeOffset.Now + RetryAfter;
        try
        {
            // Located again each time, so a laptop that moves is followed.
            var place = await WeatherConsensus.Locate(_location);
            var series = await WeatherConsensus.Fetch(place);
            if (WeatherConsensus.At(series, DateTimeOffset.Now) is not null)
            {
                (_place, _series, _fetched) = (place, series, DateTimeOffset.Now);
                _nextFetch = _fetched + FetchEvery;
                Publish();
            }
        }
        catch (Exception ex)
        {
            AppLog.Write($"The weather could not be fetched: {ex.GetType().Name}");
        }
        finally
        {
            _fetching = false;
        }
    }

    void Publish()
    {
        var current = Current = DateTimeOffset.Now - _fetched < StaleAfter ? WeatherConsensus.At(_series, DateTimeOffset.Now) : null;
        Updated?.Invoke(current is null
            ? new("--", 0, "Waiting for the weather")
            : Describe(current, _place!.Name, _fetched));
    }

    public static WeatherReading Describe(Conditions now, string place, DateTimeOffset fetched)
    {
        var feels = (int)Math.Round(now.FeelsLike, MidpointRounding.AwayFromZero);
        var tooltip = $"Feels like {feels}°F\n"
            + $"Wind {now.Wind?.ToString("F0") ?? "?"} mph, rain {now.Rain?.ToString("F0") ?? "?"}%\n"
            + $"{place} at {fetched:t}";
        return new(feels.ToString(), Tint(now.Wind, now.Rain), tooltip);
    }

    public void Dispose() => _timer.Stop();
}
