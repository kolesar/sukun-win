using System.Globalization;
using System.Net.Http;
using System.Text.Json.Serialization;

namespace Sukun.Core.Prayer;

/// <summary>
/// Strategy implementation for the global <c>AlAdhan</c> prayer API plus Open-Meteo city geocoding.
/// </summary>
public sealed class AlAdhanProvider : PrayerScheduleProvider
{
    private const string CalendarBaseUrl = "https://api.aladhan.com/v1/calendar";
    private const string GeocodingBaseUrl = "https://geocoding-api.open-meteo.com/v1/search";

    /// <summary>Swift used <c>timeoutInterval = 12</c> for the calendar and <c>8</c> for geocoding.</summary>
    private static readonly TimeSpan CalendarTimeout = TimeSpan.FromSeconds(12);

    private static readonly TimeSpan GeocodingTimeout = TimeSpan.FromSeconds(8);

    private readonly HttpClient _httpClient;

    /// <param name="httpClient">Optional client override (tests, proxies); defaults to the shared client.</param>
    public AlAdhanProvider(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? PrayerHttp.Shared;
    }

    /// <inheritdoc />
    public PrayerScheduleSource Source => PrayerScheduleSource.AlAdhan;

    /// <inheritdoc />
    public async Task<IReadOnlyList<RawDailyPrayerTimes>> FetchScheduleEntriesAsync(
        DateTime date,
        PrayerPreferences preferences,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken = default)
    {
        var instant = PrayerClockParser.AsInstant(date);
        var localDate = PrayerTime.FromUtc(instant, timeZone).Date;
        var year = localDate.Year;
        var month = localDate.Month;

        var url =
            $"{CalendarBaseUrl}/{year}/{month}" +
            $"?latitude={preferences.Latitude.ToString(CultureInfo.InvariantCulture)}" +
            $"&longitude={preferences.Longitude.ToString(CultureInfo.InvariantCulture)}" +
            $"&method={preferences.CalculationMethod.AlAdhanMethodId()}" +
            $"&school={preferences.AsrSchool.AlAdhanSchoolId()}" +
            $"&latitudeAdjustmentMethod={preferences.HighLatitudeRule.AlAdhanLatitudeAdjustmentId()}";

        var data = await PrayerHttp
            .GetBytesAsync(_httpClient, url, CalendarTimeout, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (data is null) return Array.Empty<RawDailyPrayerTimes>();

        try
        {
            return DecodeMonth(data, preferences.CityName, timeZone);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return Array.Empty<RawDailyPrayerTimes>();
        }
    }

    /// <summary>
    /// Searches the built-in city catalog and, when a query is present, the Open-Meteo geocoding API.
    /// </summary>
    public async Task<IReadOnlyList<GeocodedCityResult>> SearchCitiesAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return BuiltInCities;
        }

        var normalizedQuery = CitySearch.Normalize(trimmed);
        var localMatches = BuiltInCities
            .Where(city =>
                CitySearch.Matches(city.Name, normalizedQuery)
                || CitySearch.Matches(city.Country, normalizedQuery))
            .ToList();

        // The geocoder is ASCII-oriented: "Bihać" returns no hits while "Bihac" returns the city.
        var geocodingQuery = CitySearch.Normalize(trimmed);
        var url =
            $"{GeocodingBaseUrl}?name={Uri.EscapeDataString(geocodingQuery)}&count=10&language=en&format=json";

        var data = await PrayerHttp
            .GetBytesAsync(_httpClient, url, GeocodingTimeout, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (data is null) return localMatches;

        try
        {
            var remote = DecodeOpenMeteoCities(data);
            return remote.Count == 0 ? localMatches : remote;
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return localMatches;
        }
    }

    // MARK: - Pure static decoders

    /// <summary>Decodes an AlAdhan monthly calendar payload into UTC-referenced timings.</summary>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeMonth(
        byte[] utf8,
        string locationLabel,
        TimeZoneInfo fallbackTimeZone) =>
        DecodeMonth(PrayerUtf8.Decode(utf8), locationLabel, fallbackTimeZone);

    /// <inheritdoc cref="DecodeMonth(byte[], string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeMonth(
        string json,
        string locationLabel,
        TimeZoneInfo fallbackTimeZone)
    {
        var response = PrayerJson.Deserialize<MonthResponse>(json, "AlAdhan calendar payload");
        var rows = response.Data
                   ?? throw PrayerProviderException.InvalidPayload("Missing 'data' array on the AlAdhan payload.");

        var results = new List<RawDailyPrayerTimes>(rows.Count);

        foreach (var entry in rows)
        {
            var timings = entry.Timings
                          ?? throw PrayerProviderException.InvalidPayload("Missing 'timings' on an AlAdhan day entry.");
            var gregorian = entry.Date?.Gregorian?.Date
                           ?? throw PrayerProviderException.InvalidPayload("Missing 'date.gregorian.date' on an AlAdhan day entry.");

            var timeZone = ResolveTimeZone(entry.Meta?.TimeZone, fallbackTimeZone);

            // AlAdhan sends day-first gregorian dates, e.g. "27-11-2026".
            var parts = gregorian.Split('-');
            if (parts.Length != 3
                || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var day)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var month)
                || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year))
            {
                continue;
            }

            if (year is < 1 or > 9999) continue;
            if (month is < 1 or > 12) continue;
            if (day < 1 || day > DateTime.DaysInMonth(year, month)) continue;

            var dayStart = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified);
            var dateKey = PrayerClockParser.DateKey(dayStart);

            var fajr = PrayerClockParser.Parse(timings.Fajr, dayStart);
            var sunrise = PrayerClockParser.Parse(timings.Sunrise, dayStart);
            var dhuhr = PrayerClockParser.Parse(timings.Dhuhr, dayStart);
            var asr = PrayerClockParser.Parse(timings.Asr, dayStart);
            var maghrib = PrayerClockParser.Parse(timings.Maghrib, dayStart);
            var rawIsha = PrayerClockParser.Parse(timings.Isha, dayStart);
            if (fajr is null || sunrise is null || dhuhr is null || asr is null || maghrib is null || rawIsha is null)
            {
                continue;
            }

            var isha = PrayerClockParser.NormalizeIsha(rawIsha.Value, maghrib.Value);

            results.Add(PrayerScheduleBuilder.FromLocal(
                dateKey,
                locationLabel,
                PrayerScheduleSource.AlAdhan,
                timeZone,
                fajr.Value,
                sunrise.Value,
                dhuhr.Value,
                asr.Value,
                maghrib.Value,
                isha));
        }

        return results;
    }

    /// <summary>Decodes the Open-Meteo geocoding response into selectable cities.</summary>
    public static IReadOnlyList<GeocodedCityResult> DecodeOpenMeteoCities(byte[] utf8) =>
        DecodeOpenMeteoCities(PrayerUtf8.Decode(utf8));

    /// <inheritdoc cref="DecodeOpenMeteoCities(byte[])"/>
    public static IReadOnlyList<GeocodedCityResult> DecodeOpenMeteoCities(string json)
    {
        var payload = PrayerJson.Deserialize<GeocodingResponse>(json, "Open-Meteo geocoding payload");
        if (payload.Results is null) return Array.Empty<GeocodedCityResult>();

        var cities = new List<GeocodedCityResult>(payload.Results.Count);
        foreach (var row in payload.Results)
        {
            var fallbackId = (int)(row.Latitude * 1000);
            var id = row.Id ?? fallbackId;
            cities.Add(new GeocodedCityResult(
                $"{id}-{row.Name}",
                row.Name,
                row.Country ?? string.Empty,
                row.Latitude,
                row.Longitude,
                row.TimeZone));
        }
        return cities;
    }

    /// <summary>Offline city catalog shown before the first network search completes.</summary>
    public static IReadOnlyList<GeocodedCityResult> BuiltInCities { get; } = new List<GeocodedCityResult>
    {
        new("sarajevo", "Sarajevo", "Bosnia and Herzegovina", 43.8563, 18.4131, "Europe/Sarajevo"),
        new("mostar", "Mostar", "Bosnia and Herzegovina", 43.3438, 17.8078, "Europe/Sarajevo"),
        new("tuzla", "Tuzla", "Bosnia and Herzegovina", 44.5384, 18.6671, "Europe/Sarajevo"),
        new("zenica", "Zenica", "Bosnia and Herzegovina", 44.2017, 17.9040, "Europe/Sarajevo"),
        new("banjaluka", "Banja Luka", "Bosnia and Herzegovina", 44.7722, 17.1910, "Europe/Sarajevo"),
        new("vienna", "Vienna", "Austria", 48.2082, 16.3738, "Europe/Vienna"),
        new("munich", "Munich", "Germany", 48.1351, 11.5820, "Europe/Berlin"),
        new("berlin", "Berlin", "Germany", 52.5200, 13.4050, "Europe/Berlin"),
        new("zurich", "Zurich", "Switzerland", 47.3769, 8.5417, "Europe/Zurich"),
        new("stockholm", "Stockholm", "Sweden", 59.3293, 18.0686, "Europe/Stockholm"),
        new("london", "London", "United Kingdom", 51.5074, -0.1278, "Europe/London"),
        new("istanbul", "Istanbul", "Turkey", 41.0082, 28.9784, "Europe/Istanbul"),
        new("makkah", "Makkah", "Saudi Arabia", 21.4225, 39.8262, "Asia/Riyadh"),
        new("madinah", "Madinah", "Saudi Arabia", 24.4672, 39.6112, "Asia/Riyadh"),
        new("cairo", "Cairo", "Egypt", 30.0444, 31.2357, "Africa/Cairo"),
        new("kualalumpur", "Kuala Lumpur", "Malaysia", 3.1390, 101.6869, "Asia/Kuala_Lumpur"),
        new("newyork", "New York", "United States", 40.7128, -74.0060, "America/New_York"),
        new("chicago", "Chicago", "United States", 41.8781, -87.6298, "America/Chicago"),
        new("toronto", "Toronto", "Canada", 43.6532, -79.3832, "America/Toronto"),
    };

    // MARK: - Private helpers

    private static bool IsRecoverable(Exception exception) =>
        exception is PrayerProviderException or System.Text.Json.JsonException or System.Text.DecoderFallbackException;

    /// <summary>Resolves an IANA identifier, falling back to the caller's zone (never the machine zone).</summary>
    private static TimeZoneInfo ResolveTimeZone(string? identifier, TimeZoneInfo fallback)
    {
        if (string.IsNullOrWhiteSpace(identifier)) return fallback;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(identifier);
        }
        catch (TimeZoneNotFoundException)
        {
            return fallback;
        }
        catch (InvalidTimeZoneException)
        {
            return fallback;
        }
    }

    // MARK: - Wire DTOs

    private sealed class MonthResponse
    {
        [JsonPropertyName("data")]
        [JsonRequired]
        public List<DayEntry>? Data { get; set; }
    }

    private sealed class DayEntry
    {
        [JsonPropertyName("timings")]
        [JsonRequired]
        public Timings? Timings { get; set; }

        [JsonPropertyName("date")]
        [JsonRequired]
        public DateWrapper? Date { get; set; }

        [JsonPropertyName("meta")]
        public Meta? Meta { get; set; }
    }

    private sealed class Timings
    {
        [JsonPropertyName("Fajr")]
        [JsonRequired]
        public string? Fajr { get; set; }

        [JsonPropertyName("Sunrise")]
        [JsonRequired]
        public string? Sunrise { get; set; }

        [JsonPropertyName("Dhuhr")]
        [JsonRequired]
        public string? Dhuhr { get; set; }

        [JsonPropertyName("Asr")]
        [JsonRequired]
        public string? Asr { get; set; }

        [JsonPropertyName("Maghrib")]
        [JsonRequired]
        public string? Maghrib { get; set; }

        [JsonPropertyName("Isha")]
        [JsonRequired]
        public string? Isha { get; set; }
    }

    private sealed class DateWrapper
    {
        [JsonPropertyName("gregorian")]
        [JsonRequired]
        public GregorianDate? Gregorian { get; set; }
    }

    private sealed class GregorianDate
    {
        [JsonPropertyName("date")]
        [JsonRequired]
        public string? Date { get; set; }
    }

    private sealed class Meta
    {
        [JsonPropertyName("timezone")]
        public string? TimeZone { get; set; }
    }

    private sealed class GeocodingResponse
    {
        [JsonPropertyName("results")]
        public List<CityRow>? Results { get; set; }
    }

    private sealed class CityRow
    {
        [JsonPropertyName("id")]
        public int? Id { get; set; }

        [JsonPropertyName("name")]
        [JsonRequired]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("country")]
        public string? Country { get; set; }

        [JsonPropertyName("latitude")]
        [JsonRequired]
        public double Latitude { get; set; }

        [JsonPropertyName("longitude")]
        [JsonRequired]
        public double Longitude { get; set; }

        [JsonPropertyName("timezone")]
        public string? TimeZone { get; set; }
    }
}
