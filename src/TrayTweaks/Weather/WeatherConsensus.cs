using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrayTweaks.Weather;

/// <summary>One source's forecast of one metric: spans of unix time and the value that holds in each.</summary>
public sealed record Series(string Source, string Metric, IReadOnlyList<Span> Spans);

public readonly record struct Span(double Start, double End, double Value);

/// <summary>The consensus for one moment. Rain is the chance in percent with full pessimism applied.</summary>
public sealed record Conditions(double FeelsLike, double? DewPoint, double? Wind, double? Rain, int Sources);

public sealed record Place(double Latitude, double Longitude, string Name);

/// <summary>
/// The weather consensus from jesse-hufstetler.github.io/weather.html, ported from its
/// weather-data.js: every free source is fetched, and "now" is the plain average of what each
/// one says for this moment. OpenWeatherMap (needs a key) and the 15-minute source (rain rate
/// only) are left out. Keep this in step with the page.
/// </summary>
public static class WeatherConsensus
{
    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("TrayTweaks/0.1");
        return client;
    }

    static async Task<JsonElement> GetJson(string url)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var document = JsonDocument.Parse(await Http.GetStringAsync(url));
                return document.RootElement.Clone();
            }
            catch (Exception) when (attempt < 2)
            {
                await Task.Delay(1500);
            }
        }
    }

    static string F(double value) => value.ToString("F4", CultureInfo.InvariantCulture);

    // ───────────── location ─────────────

    /// <summary>"lat, lon" or a US zip code; blank locates by IP address, as the weather screensaver does.</summary>
    public static async Task<Place> Locate(string? text)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0)
        {
            var ip = await GetJson("https://ipwho.is/");
            var city = ip.TryGetProperty("city", out var c) ? c.GetString() : null;
            var region = ip.TryGetProperty("region_code", out var r) ? r.GetString() : null;
            return new(ip.GetProperty("latitude").GetDouble(), ip.GetProperty("longitude").GetDouble(),
                string.Join(", ", new[] { city, region }.Where(part => !string.IsNullOrEmpty(part))));
        }

        var pair = Regex.Match(text, @"^(-?\d+(?:\.\d+)?)\s*[, ]\s*(-?\d+(?:\.\d+)?)$");
        if (pair.Success)
            return new(double.Parse(pair.Groups[1].Value, CultureInfo.InvariantCulture),
                double.Parse(pair.Groups[2].Value, CultureInfo.InvariantCulture), text);

        var zip = Regex.Match(text, @"^(\d{5})(?:-\d{4})?$");
        if (!zip.Success)
            throw new FormatException("WeatherLocation must be \"lat, lon\" or a US zip code.");
        var place = (await GetJson($"https://api.zippopotam.us/us/{zip.Groups[1].Value}")).GetProperty("places")[0];
        return new(double.Parse(place.GetProperty("latitude").GetString()!, CultureInfo.InvariantCulture),
            double.Parse(place.GetProperty("longitude").GetString()!, CultureInfo.InvariantCulture),
            $"{place.GetProperty("place name").GetString()}, {place.GetProperty("state abbreviation").GetString()}");
    }

    // ───────────── fetching ─────────────

    /// <summary>Every source's series. A source that fails is logged and left out.</summary>
    public static async Task<List<Series>> Fetch(Place place)
    {
        async Task<List<Series>> Try(string name, Func<Place, Task<List<Series>>> fetch)
        {
            try { return await fetch(place); }
            catch (Exception ex)
            {
                // The type only: a message can carry the request URL, and with it the location.
                AppLog.Write($"Weather source {name} failed: {ex.GetType().Name}");
                return [];
            }
        }

        var results = await Task.WhenAll(
            Try("NWS", FetchNws), Try("MET Norway", FetchMetNorway), Try("Open-Meteo", FetchOpenMeteo));
        var series = results.SelectMany(list => list).ToList();
        series.AddRange(DeriveFeelsLike(series));
        return series;
    }

    static double CToF(double c) => c * 9 / 5 + 32;
    static double KmhToMph(double k) => k * 0.621371;
    static double MsToMph(double m) => m * 2.236936;

    static void Keep(List<Series> list, string source, string metric, List<Span> spans)
    {
        if (spans.Count > 0)
            list.Add(new(source, metric, spans.OrderBy(span => span.Start).ToList()));
    }

    /// <summary>A point sample owns the time nearest to it (midpoint before to midpoint after).</summary>
    static List<Span> Voronoi(List<(double Time, double Value)> points)
    {
        points = points.OrderBy(point => point.Time).ToList();
        return points.Select((point, i) =>
        {
            var previous = i > 0 ? point.Time - points[i - 1].Time
                : i + 1 < points.Count ? points[i + 1].Time - point.Time : 3600;
            var next = i + 1 < points.Count ? points[i + 1].Time - point.Time : previous;
            return new Span(point.Time - previous / 2, point.Time + next / 2, point.Value);
        }).ToList();
    }

    static double Unix(string iso) => DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture).ToUnixTimeSeconds();

    static async Task<List<Series>> FetchNws(Place place)
    {
        var point = await GetJson($"https://api.weather.gov/points/{F(place.Latitude)},{F(place.Longitude)}");
        var grid = (await GetJson(point.GetProperty("properties").GetProperty("forecastGridData").GetString()!))
            .GetProperty("properties");
        var list = new List<Series>();

        void Add(string key, string metric, Func<double, double> convert)
        {
            if (!grid.TryGetProperty(key, out var property) || !property.TryGetProperty("values", out var values))
                return;
            var spans = new List<Span>();
            foreach (var item in values.EnumerateArray())
            {
                if (item.GetProperty("value").ValueKind != JsonValueKind.Number)
                    continue;
                var time = item.GetProperty("validTime").GetString()!.Split('/');
                var start = Unix(time[0]);
                spans.Add(new(start, start + IsoDurationSeconds(time[1]), convert(item.GetProperty("value").GetDouble())));
            }
            Keep(list, "nws", metric, spans);
        }

        Add("temperature", "temp", CToF);
        Add("apparentTemperature", "feels", CToF);
        Add("dewpoint", "dew", CToF);
        Add("windSpeed", "wind", KmhToMph);
        Add("probabilityOfPrecipitation", "pop", v => v);
        return list;
    }

    static double IsoDurationSeconds(string duration)
    {
        var m = Regex.Match(duration, @"^P(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?)?$");
        int Part(int group) => m.Groups[group].Success ? int.Parse(m.Groups[group].Value) : 0;
        return Part(1) * 86400 + Part(2) * 3600 + Part(3) * 60;
    }

    static async Task<List<Series>> FetchMetNorway(Place place)
    {
        var json = await GetJson(
            $"https://api.met.no/weatherapi/locationforecast/2.0/complete?lat={F(place.Latitude)}&lon={F(place.Longitude)}");
        var times = json.GetProperty("properties").GetProperty("timeseries").EnumerateArray().ToList();
        var list = new List<Series>();

        void Instant(string field, string metric, Func<double, double> convert)
        {
            var points = new List<(double, double)>();
            foreach (var item in times)
                if (item.GetProperty("data").GetProperty("instant").GetProperty("details").TryGetProperty(field, out var v))
                    points.Add((Unix(item.GetProperty("time").GetString()!), convert(v.GetDouble())));
            Keep(list, "metno", metric, Voronoi(points));
        }

        Instant("air_temperature", "temp", CToF);
        Instant("dew_point_temperature", "dew", CToF);
        Instant("wind_speed", "wind", MsToMph);

        var rain = new List<Span>();
        foreach (var item in times)
        {
            var data = item.GetProperty("data");
            var hours = 1;
            if (!data.TryGetProperty("next_1_hours", out var block))
            {
                hours = 6;
                if (!data.TryGetProperty("next_6_hours", out block))
                    continue;
            }
            if (block.TryGetProperty("details", out var details)
                && details.TryGetProperty("probability_of_precipitation", out var chance))
            {
                var start = Unix(item.GetProperty("time").GetString()!);
                rain.Add(new(start, start + hours * 3600, chance.GetDouble()));
            }
        }
        Keep(list, "metno", "pop", rain);
        return list;
    }

    static async Task<List<Series>> FetchOpenMeteo(Place place)
    {
        (string Model, string Source)[] models =
        [
            ("gfs_seamless", "gfs"), ("ecmwf_ifs025", "ecmwf"), ("icon_seamless", "icon"), ("gem_seamless", "gem"),
            ("ukmo_seamless", "ukmo"), ("meteofrance_seamless", "mf"), ("jma_seamless", "jma"), ("gfs_hrrr", "hrrr"),
            ("ncep_nbm_conus", "nbm"),
        ];
        // "Preceding" values describe the hour ending at their time; the rest are point samples.
        (string Api, string Metric, bool Preceding)[] variables =
        [
            ("temperature_2m", "temp", false), ("apparent_temperature", "feels", false), ("dew_point_2m", "dew", false),
            ("wind_speed_10m", "wind", false), ("precipitation_probability", "pop", true),
        ];

        var json = await GetJson(
            $"https://api.open-meteo.com/v1/forecast?latitude={F(place.Latitude)}&longitude={F(place.Longitude)}"
            + $"&hourly={string.Join(',', variables.Select(v => v.Api))}&models={string.Join(',', models.Select(m => m.Model))}"
            + "&temperature_unit=fahrenheit&wind_speed_unit=mph&timeformat=unixtime&forecast_days=3&timezone=auto");
        var hourly = json.GetProperty("hourly");
        var times = hourly.GetProperty("time").EnumerateArray().Select(t => t.GetDouble()).ToList();
        var list = new List<Series>();

        foreach (var (model, source) in models)
        foreach (var (api, metric, preceding) in variables)
        {
            if (!hourly.TryGetProperty($"{api}_{model}", out var array))
                continue;
            var points = array.EnumerateArray()
                .Select((v, i) => (Value: v, Time: times[i]))
                .Where(p => p.Value.ValueKind == JsonValueKind.Number)
                .Select(p => (p.Time, Value: p.Value.GetDouble()))
                .ToList();
            Keep(list, source, metric, preceding
                ? points.Select(p => new Span(p.Time - 3600, p.Time, p.Value)).ToList()
                : Voronoi(points));
        }
        return list;
    }

    // ───────────── math ─────────────

    static double RelativeHumidity(double tempF, double dewF)
    {
        double c = (tempF - 32) * 5 / 9, d = (dewF - 32) * 5 / 9;
        const double a = 17.62, b = 243.12;
        return Math.Min(100, 100 * Math.Exp(a * d / (b + d) - a * c / (b + c)));
    }

    /// <summary>Wind chill when cold and breezy, heat index when hot, else air temperature.</summary>
    public static double FeelsLikeF(double t, double dew, double wind)
    {
        if (t <= 50 && wind > 3)
        {
            var v = Math.Pow(wind, 0.16);
            return 35.74 + 0.6215 * t - 35.75 * v + 0.4275 * t * v;
        }
        if (t < 80)
            return t;
        var rh = RelativeHumidity(t, dew);
        var hi = -42.379 + 2.04901523 * t + 10.14333127 * rh - .22475541 * t * rh - .00683783 * t * t
            - .05481717 * rh * rh + .00122874 * t * t * rh + .00085282 * t * rh * rh - .00000199 * t * t * rh * rh;
        if (rh < 13 && t <= 112)
            hi -= (13 - rh) / 4 * Math.Sqrt((17 - Math.Abs(t - 95)) / 17);
        else if (rh > 85 && t <= 87)
            hi += (rh - 85) / 10 * ((87 - t) / 5);
        return hi;
    }

    /// <summary>Gives each source without its own "feels like" one worked out from its temperature, dew point and wind.</summary>
    static IEnumerable<Series> DeriveFeelsLike(List<Series> all)
    {
        static double? At(Series series, double time)
        {
            foreach (var span in series.Spans)
                if (span.Start <= time && time < span.End)
                    return span.Value;
            return null;
        }

        foreach (var group in all.GroupBy(series => series.Source).ToList())
        {
            if (group.Any(s => s.Metric == "feels"))
                continue;
            var temp = group.FirstOrDefault(s => s.Metric == "temp");
            var dew = group.FirstOrDefault(s => s.Metric == "dew");
            var wind = group.FirstOrDefault(s => s.Metric == "wind");
            if (temp is null || dew is null || wind is null)
                continue;
            var spans = new List<Span>();
            foreach (var span in temp.Spans)
            {
                var middle = (span.Start + span.End) / 2;
                if (At(dew, middle) is { } d && At(wind, middle) is { } w)
                    spans.Add(span with { Value = FeelsLikeF(span.Value, d, w) });
            }
            if (spans.Count > 0)
                yield return new(group.Key, "feels", spans);
        }
    }

    /// <summary>The page's "full pessimism" bend of a rain chance, both in percent: y = sqrt(1 - (1 - x)^2).</summary>
    public static double Pessimistic(double percent)
    {
        var x = Math.Clamp(percent / 100, 0, 1);
        return Math.Sqrt(1 - (1 - x) * (1 - x)) * 100;
    }

    /// <summary>The consensus at <paramref name="time"/>, or null when no source covers it with a "feels like".</summary>
    public static Conditions? At(IReadOnlyList<Series> series, DateTimeOffset time)
    {
        var now = (double)time.ToUnixTimeSeconds();

        // Each source's value for this moment. Where two of its spans overlap it, the page takes the
        // one furthest outside the comfortable range.
        List<double> Values(string metric, double goodLow, double goodHigh) => series
            .Where(s => s.Metric == metric)
            .Select(s => s.Spans
                .Where(span => span.End > now && span.Start < now + 1)
                .OrderByDescending(span => Math.Max(0, Math.Max(goodLow - span.Value, span.Value - goodHigh)))
                .Select(span => (double?)span.Value)
                .FirstOrDefault())
            .OfType<double>()
            .ToList();

        var feels = Values("feels", 65, 75);
        if (feels.Count == 0)
            return null;
        var dew = Values("dew", 40, 60);
        var wind = Values("wind", 0, 10);
        var rain = Values("pop", 0, 15);

        // Rain: average the forecasts' own chances, then apply pessimism once, not per source.
        return new(feels.Average(),
            dew.Count > 0 ? dew.Average() : null,
            wind.Count > 0 ? wind.Average() : null,
            rain.Count > 0 ? Pessimistic(rain.Average()) : null,
            feels.Count);
    }
}
