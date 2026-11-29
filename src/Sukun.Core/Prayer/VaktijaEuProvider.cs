using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sukun.Core.Prayer;

/// <summary>
/// Strategy implementation for <c>Vaktija.eu</c>, covering 6,600+ European cities (Austria, Germany,
/// Switzerland, Sweden, France, Benelux, Italy, the Balkans, and more).
/// </summary>
public sealed class VaktijaEuProvider : PrayerScheduleProvider
{
    private const string ApiBaseUrl = "https://api.vaktija.eu/v4";
    private const string PageBaseUrl = "https://vaktija.eu";

    /// <summary>Swift used <c>timeoutInterval = 12</c> for both the v4 API and the public page.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(12);

    private readonly HttpClient _httpClient;

    /// <param name="httpClient">Optional client override (tests, proxies); defaults to the shared client.</param>
    public VaktijaEuProvider(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? PrayerHttp.Shared;
    }

    /// <inheritdoc />
    public PrayerScheduleSource Source => PrayerScheduleSource.VaktijaEu;

    /// <inheritdoc />
    public async Task<IReadOnlyList<RawDailyPrayerTimes>> FetchScheduleEntriesAsync(
        DateTime date,
        PrayerPreferences preferences,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken = default)
    {
        var instant = PrayerClockParser.AsInstant(date);
        var referenceYear = PrayerTime.FromUtc(instant, timeZone).Year;

        // Optional authenticated v4 API (returns the entire year when an `api-key` is provided).
        var trimmedKey = (preferences.VaktijaEuApiKey ?? string.Empty).Trim();
        if (trimmedKey.Length > 0)
        {
            var apiUrl = $"{ApiBaseUrl}/locations/{preferences.VaktijaEuLocationId}";
            var data = await PrayerHttp
                .GetBytesAsync(
                    _httpClient,
                    apiUrl,
                    RequestTimeout,
                    headers: new Dictionary<string, string> { ["api-key"] = trimmedKey },
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (data is not null)
            {
                var yearEntries = TryDecodeV4Year(data, referenceYear, preferences.VaktijaEuLocationName, timeZone);
                if (yearEntries is { Count: > 0 })
                {
                    return yearEntries;
                }
            }
        }

        // Zero-config public schedule page embedding `__NEXT_DATA__` with the full current month + IANA time zone.
        var slug = (preferences.VaktijaEuLocationSlug ?? string.Empty).Trim();
        if (slug.Length == 0) return Array.Empty<RawDailyPrayerTimes>();

        var pageUrl = $"{PageBaseUrl}/{Uri.EscapeDataString(slug)}";
        if (!Uri.TryCreate(pageUrl, UriKind.Absolute, out _)) return Array.Empty<RawDailyPrayerTimes>();

        var pageData = await PrayerHttp
            .GetBytesAsync(
                _httpClient,
                pageUrl,
                RequestTimeout,
                userAgent: PrayerHttp.BrowserUserAgent,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (pageData is null) return Array.Empty<RawDailyPrayerTimes>();

        try
        {
            return DecodePageHtml(pageData, preferences.VaktijaEuLocationName, timeZone).Entries;
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return Array.Empty<RawDailyPrayerTimes>();
        }
    }

    /// <summary>Fetches the European location catalog; <c>null</c> when the endpoint is unreachable or invalid.</summary>
    public async Task<IReadOnlyList<VaktijaEuLocation>?> FetchLocationsAsync(CancellationToken cancellationToken = default)
    {
        var data = await PrayerHttp
            .GetBytesAsync(_httpClient, $"{ApiBaseUrl}/locations", RequestTimeout, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (data is null) return null;

        try
        {
            var decoded = DecodeLocations(data);
            return decoded.Count == 0 ? null : decoded;
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return null;
        }
    }

    // MARK: - Pure static decoders & search helpers

    /// <summary>Decodes the v4 <c>/locations</c> catalog, defaulting missing coordinates to Vienna.</summary>
    public static IReadOnlyList<VaktijaEuLocation> DecodeLocations(byte[] utf8) => DecodeLocations(PrayerUtf8.Decode(utf8));

    /// <inheritdoc cref="DecodeLocations(byte[])"/>
    public static IReadOnlyList<VaktijaEuLocation> DecodeLocations(string json)
    {
        var response = PrayerJson.Deserialize<LocationsResponse>(json, "Vaktija.eu locations payload");

        var rows = response.Data
                   ?? throw PrayerProviderException.InvalidPayload("Missing 'data' array on the Vaktija.eu locations payload.");

        var locations = rows.Select(row => new VaktijaEuLocation(
                row.Id,
                row.Name ?? string.Empty,
                row.Slug ?? string.Empty,
                row.Latitude ?? 48.2082,
                row.Longitude ?? 16.3738,
                row.Country?.Code ?? string.Empty,
                row.Country?.Name ?? string.Empty))
            .ToList();

        locations.Sort(static (lhs, rhs) =>
        {
            var compare = string.Compare(lhs.Name, rhs.Name, StringComparison.CurrentCultureIgnoreCase);
            return compare != 0 ? compare : string.CompareOrdinal(lhs.Name, rhs.Name);
        });

        return locations;
    }

    /// <summary>Decodes the authenticated v4 year payload (<c>data.months[*].days[*]</c>).</summary>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeV4Year(
        byte[] utf8,
        int referenceYear,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone) =>
        DecodeV4Year(PrayerUtf8.Decode(utf8), referenceYear, fallbackLocation, fallbackTimeZone);

    /// <inheritdoc cref="DecodeV4Year(byte[], int, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeV4Year(
        string json,
        int referenceYear,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone)
    {
        var response = PrayerJson.Deserialize<YearResponse>(json, "Vaktija.eu year payload");

        var location = response.Data
                       ?? throw PrayerProviderException.InvalidPayload("Missing 'data' object on the Vaktija.eu year payload.");

        var timeZone = ResolveTimeZone(location.Timezone, fallbackTimeZone);
        var label = location.Name ?? fallbackLocation;
        var results = new List<RawDailyPrayerTimes>();

        if (location.Months is null)
        {
            throw PrayerProviderException.InvalidPayload("Missing 'months' object on the Vaktija.eu year payload.");
        }

        foreach (var monthContainer in location.Months.Values)
        {
            if (monthContainer.Days is null) continue;
            foreach (var dayRow in monthContainer.Days.Values)
            {
                var day = dayRow.Day;
                var month = dayRow.Month;
                if (day is null || month is null) continue;
                if (month is < 1 or > 12) continue;
                if (day < 1 || day > DateTime.DaysInMonth(referenceYear, month.Value)) continue;

                var dayStart = new DateTime(referenceYear, month.Value, day.Value, 0, 0, 0, DateTimeKind.Unspecified);
                var dateKey = PrayerClockParser.DateKey(dayStart);

                var fajr = PrayerClockParser.Parse(dayRow.Fajr, dayStart);
                var sunrise = PrayerClockParser.Parse(dayRow.Sunrise, dayStart);
                var dhuhr = PrayerClockParser.Parse(dayRow.Dhuhr, dayStart);
                var asr = PrayerClockParser.Parse(dayRow.Asr, dayStart);
                var maghrib = PrayerClockParser.Parse(dayRow.Maghrib, dayStart);
                var rawIsha = PrayerClockParser.Parse(dayRow.Isha, dayStart);
                if (fajr is null || sunrise is null || dhuhr is null || asr is null || maghrib is null || rawIsha is null)
                {
                    continue;
                }

                var isha = PrayerClockParser.NormalizeIsha(rawIsha.Value, maghrib.Value);

                results.Add(PrayerScheduleBuilder.FromLocal(
                    dateKey,
                    label,
                    PrayerScheduleSource.VaktijaEu,
                    timeZone,
                    fajr.Value,
                    sunrise.Value,
                    dhuhr.Value,
                    asr.Value,
                    maghrib.Value,
                    isha));
            }
        }

        results.Sort(static (lhs, rhs) => string.CompareOrdinal(lhs.DateKey, rhs.DateKey));
        return results;
    }

    /// <summary>Result of decoding the public Vaktija.eu schedule page.</summary>
    public sealed record PageDecodeResult(
        IReadOnlyList<RawDailyPrayerTimes> Entries,
        string? ResolvedTimeZoneIdentifier);

    /// <summary>Extracts and decodes the <c>__NEXT_DATA__</c> JSON embedded in a Vaktija.eu schedule page.</summary>
    /// <param name="now">Reference instant for the single-day fallback; defaults to <see cref="DateTime.UtcNow"/>.</param>
    public static PageDecodeResult DecodePageHtml(
        byte[] utf8,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone,
        DateTime? now = null)
    {
        string html;
        try
        {
            html = PrayerUtf8.Decode(utf8);
        }
        catch (System.Text.DecoderFallbackException)
        {
            throw PrayerProviderException.InvalidPayload("Unable to decode Vaktija.eu page UTF-8 text.");
        }

        return DecodePageHtml(html, fallbackLocation, fallbackTimeZone, now);
    }

    /// <inheritdoc cref="DecodePageHtml(byte[], string, TimeZoneInfo, DateTime?)"/>
    public static PageDecodeResult DecodePageHtml(
        string html,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone,
        DateTime? now = null)
    {
        const string marker = "id=\"__NEXT_DATA__\"";

        var markerIndex = html.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex < 0)
        {
            throw PrayerProviderException.InvalidPayload("Missing __NEXT_DATA__ payload on Vaktija.eu page.");
        }

        var openEnd = html.IndexOf('>', markerIndex + marker.Length);
        if (openEnd < 0)
        {
            throw PrayerProviderException.InvalidPayload("Missing __NEXT_DATA__ payload on Vaktija.eu page.");
        }

        var closeStart = html.IndexOf("</script>", openEnd + 1, StringComparison.Ordinal);
        if (closeStart < 0)
        {
            throw PrayerProviderException.InvalidPayload("Missing __NEXT_DATA__ payload on Vaktija.eu page.");
        }

        var json = html[(openEnd + 1)..closeStart];

        var nextData = PrayerJson.Deserialize<NextData>(json, "Vaktija.eu __NEXT_DATA__ payload");

        var pageProps = nextData.Props?.PageProps
                        ?? throw PrayerProviderException.InvalidPayload("Missing pageProps on the Vaktija.eu page payload.");

        var resolvedTimeZoneIdentifier = pageProps.LocationRes?.TimeZone;
        var timeZone = ResolveTimeZone(resolvedTimeZoneIdentifier, fallbackTimeZone);
        var label = pageProps.LocationRes?.Name ?? fallbackLocation;

        int? parsedYear = null;
        int? parsedMonth = null;
        var monthParts = pageProps.MonthStart?.Split('-');
        if (monthParts is { Length: 3 })
        {
            if (int.TryParse(monthParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var year))
            {
                parsedYear = year;
            }
            if (int.TryParse(monthParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var month))
            {
                parsedMonth = month;
            }
        }

        var results = new List<RawDailyPrayerTimes>();

        if (parsedYear is not null
            && parsedMonth is not null
            && pageProps.MonthDays is { Count: > 0 })
        {
            foreach (var row in pageProps.MonthDays)
            {
                var day = row.Day;
                if (day < 1 || day > DateTime.DaysInMonth(parsedYear.Value, parsedMonth.Value)) continue;

                var dayStart = new DateTime(parsedYear.Value, parsedMonth.Value, day, 0, 0, 0, DateTimeKind.Unspecified);
                var dateKey = PrayerClockParser.DateKey(dayStart);

                var fajr = PrayerClockParser.Parse(row.Fajr, dayStart);
                var sunrise = PrayerClockParser.Parse(row.Sunrise, dayStart);
                var dhuhr = PrayerClockParser.Parse(row.Dhuhr, dayStart);
                var asr = PrayerClockParser.Parse(row.Asr, dayStart);
                var maghrib = PrayerClockParser.Parse(row.Maghrib, dayStart);
                var rawIsha = PrayerClockParser.Parse(row.Isha, dayStart);
                if (fajr is null || sunrise is null || dhuhr is null || asr is null || maghrib is null || rawIsha is null)
                {
                    continue;
                }

                var isha = PrayerClockParser.NormalizeIsha(rawIsha.Value, maghrib.Value);

                results.Add(PrayerScheduleBuilder.FromLocal(
                    dateKey,
                    label,
                    PrayerScheduleSource.VaktijaEu,
                    timeZone,
                    fajr.Value,
                    sunrise.Value,
                    dhuhr.Value,
                    asr.Value,
                    maghrib.Value,
                    isha));
            }
        }

        if (results.Count == 0 && pageProps.DailyPrayersRes is { } daily)
        {
            var referenceInstant = PrayerClockParser.AsInstant(now ?? DateTime.UtcNow);
            var targetDate = PrayerTime.FromUtc(referenceInstant, timeZone).Date;
            if (parsedYear is not null && parsedMonth is not null && pageProps.TodayDay is not null)
            {
                var todayDay = pageProps.TodayDay.Value;
                if (todayDay >= 1 && todayDay <= DateTime.DaysInMonth(parsedYear.Value, parsedMonth.Value))
                {
                    targetDate = new DateTime(parsedYear.Value, parsedMonth.Value, todayDay, 0, 0, 0, DateTimeKind.Unspecified);
                }
            }

            var dateKey = PrayerClockParser.DateKey(targetDate);

            var fajr = PrayerClockParser.Parse(daily.Fajr, targetDate);
            var sunrise = PrayerClockParser.Parse(daily.Sunrise, targetDate);
            var dhuhr = PrayerClockParser.Parse(daily.Dhuhr, targetDate);
            var asr = PrayerClockParser.Parse(daily.Asr, targetDate);
            var maghrib = PrayerClockParser.Parse(daily.Maghrib, targetDate);
            var rawIsha = PrayerClockParser.Parse(daily.Isha, targetDate);
            if (fajr is not null && sunrise is not null && dhuhr is not null && asr is not null && maghrib is not null && rawIsha is not null)
            {
                var isha = PrayerClockParser.NormalizeIsha(rawIsha.Value, maghrib.Value);
                results.Add(PrayerScheduleBuilder.FromLocal(
                    dateKey,
                    label,
                    PrayerScheduleSource.VaktijaEu,
                    timeZone,
                    fajr.Value,
                    sunrise.Value,
                    dhuhr.Value,
                    asr.Value,
                    maghrib.Value,
                    isha));
            }
        }

        if (results.Count == 0)
        {
            throw PrayerProviderException.InvalidPayload("No prayer times found in Vaktija.eu page data.");
        }

        return new PageDecodeResult(results, resolvedTimeZoneIdentifier);
    }

    /// <summary>
    /// Ranked, diacritic-insensitive search over the European catalog (exact match, prefix, contains, country).
    /// </summary>
    public static IReadOnlyList<VaktijaEuLocation> SearchLocations(
        IReadOnlyList<VaktijaEuLocation> locations,
        string query,
        string? countryCode = null,
        int limit = 40)
    {
        IReadOnlyList<VaktijaEuLocation> countryFiltered;
        if (!string.IsNullOrEmpty(countryCode))
        {
            countryFiltered = locations
                .Where(location => string.Equals(location.CountryCode, countryCode, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
        else
        {
            countryFiltered = locations;
        }

        var trimmed = (query ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return countryFiltered.Take(limit).ToList();
        }

        var normalizedQuery = NormalizeSearchText(trimmed);
        var aliasTerms = EuCityAliases.TryGetValue(normalizedQuery, out var aliases) ? aliases : Array.Empty<string>();
        var candidateTerms = new List<string>(aliasTerms.Length + 1) { normalizedQuery };
        candidateTerms.AddRange(aliasTerms);

        var scored = new List<(VaktijaEuLocation Location, int Score)>(Math.Min(countryFiltered.Count, limit * 2));

        foreach (var location in countryFiltered)
        {
            var normalizedName = NormalizeSearchText(location.Name);
            var normalizedSlug = NormalizeSearchText(location.Slug.Replace('-', ' '));
            var normalizedCountry = NormalizeSearchText(location.DisplayCountryName);

            int? bestScore = null;
            foreach (var term in candidateTerms)
            {
                int score;
                if (normalizedName == term || normalizedSlug == term)
                {
                    score = 0;
                }
                else if (normalizedName.StartsWith(term, StringComparison.Ordinal) || normalizedSlug.StartsWith(term, StringComparison.Ordinal))
                {
                    score = 1;
                }
                else if (normalizedName.Contains(term, StringComparison.Ordinal) || normalizedSlug.Contains(term, StringComparison.Ordinal))
                {
                    score = 2;
                }
                else if (normalizedName.Replace(" ", string.Empty, StringComparison.Ordinal)
                             .Contains(term.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal)
                         || normalizedSlug.Replace(" ", string.Empty, StringComparison.Ordinal)
                             .Contains(term.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal))
                {
                    score = 2;
                }
                else if (normalizedCountry.Contains(term, StringComparison.Ordinal))
                {
                    score = 3;
                }
                else
                {
                    continue;
                }

                bestScore = bestScore is null ? score : Math.Min(bestScore.Value, score);
            }

            if (bestScore is not null)
            {
                scored.Add((location, bestScore.Value));
            }
        }

        scored.Sort(static (lhs, rhs) =>
        {
            if (lhs.Score != rhs.Score) return lhs.Score.CompareTo(rhs.Score);
            if (lhs.Location.Name.Length != rhs.Location.Name.Length)
            {
                return lhs.Location.Name.Length.CompareTo(rhs.Location.Name.Length);
            }
            var compare = string.Compare(lhs.Location.Name, rhs.Location.Name, StringComparison.CurrentCultureIgnoreCase);
            return compare != 0 ? compare : string.CompareOrdinal(lhs.Location.Name, rhs.Location.Name);
        });

        return scored.Take(limit).Select(static entry => entry.Location).ToList();
    }

    /// <summary>Folds diacritics and case so "Muenchen", "München" and "munchen" all match.</summary>
    public static string NormalizeSearchText(string raw) => CitySearch.Normalize(raw);
    private static readonly Dictionary<string, string[]> EuCityAliases = new(StringComparer.Ordinal)
    {
        ["vienna"] = new[] { "wien" },
        ["munich"] = new[] { "muenchen", "munchen" },
        ["cologne"] = new[] { "koeln", "koln" },
        ["nuremberg"] = new[] { "nuernberg", "nurnberg" },
        ["copenhagen"] = new[] { "kobenhavn", "kopenhagen" },
        ["gothenburg"] = new[] { "goteborg", "goeteborg" },
        ["geneva"] = new[] { "geneve", "genf" },
        ["zurich"] = new[] { "zuerich", "zurich" },
        ["prague"] = new[] { "praha" },
        ["belgrade"] = new[] { "beograd" },
        ["milan"] = new[] { "milano" },
        ["rome"] = new[] { "roma" },
        ["venice"] = new[] { "venezia" },
        ["florence"] = new[] { "firenze" },
        ["naples"] = new[] { "napoli" },
        ["turin"] = new[] { "torino" },
        ["warsaw"] = new[] { "warszawa" },
        ["brussels"] = new[] { "bruxelles", "brussel" },
    };

    /// <summary>Popular European locations with verified Vaktija.eu v4 ids and slugs for instant offline selection.</summary>
    public static IReadOnlyList<VaktijaEuLocation> FallbackLocations { get; } = new List<VaktijaEuLocation>
    {
        new(288, "Wien", "wien", 48.2082, 16.3738, "AT", "Austria"),
        new(277, "Graz", "graz", 47.0707, 15.4395, "AT", "Austria"),
        new(280, "Linz", "linz", 48.3069, 14.2858, "AT", "Austria"),
        new(283, "Salzburg", "salzburg", 47.8095, 13.0550, "AT", "Austria"),
        new(278, "Innsbruck", "innsbruck", 47.2692, 11.4041, "AT", "Austria"),
        new(5, "München", "muenchen", 48.1351, 11.5820, "DE", "Germany"),
        new(3, "Berlin", "berlin", 52.5200, 13.4050, "DE", "Germany"),
        new(4, "Frankfurt", "frankfurt", 50.1109, 8.6821, "DE", "Germany"),
        new(1, "Stuttgart", "stuttgart", 48.7758, 9.1829, "DE", "Germany"),
        new(2, "Hamburg", "hamburg", 53.5511, 9.9937, "DE", "Germany"),
        new(63, "Köln", "koeln", 50.9375, 6.9603, "DE", "Germany"),
        new(7, "Ulm", "ulm", 48.4011, 9.9876, "DE", "Germany"),
        new(240, "Zürich", "zuerich", 47.3769, 8.5417, "CH", "Switzerland"),
        new(243, "Basel", "basel", 47.5596, 7.5886, "CH", "Switzerland"),
        new(244, "Bern", "bern", 46.9480, 7.4474, "CH", "Switzerland"),
        new(4932, "Lausanne", "lausanne", 46.5667, 6.5993, "CH", "Switzerland"),
        new(122, "Stockholm", "stockholm", 59.3293, 18.0686, "SE", "Sweden"),
        new(118, "Malmö", "malmoe", 55.6050, 13.0038, "SE", "Sweden"),
        new(114, "Göteborg", "goeteborg", 57.7089, 11.9746, "SE", "Sweden"),
        new(77, "København", "kopenhagen", 55.6761, 12.5683, "DK", "Denmark"),
        new(97, "Oslo", "oslo", 59.9139, 10.7522, "NO", "Norway"),
        new(260, "Amsterdam", "amsterdam", 52.3676, 4.9041, "NL", "Netherlands"),
        new(261, "Rotterdam", "rotterdam", 51.9244, 4.4777, "NL", "Netherlands"),
        new(258, "Luxembourg", "luxembourg", 49.6116, 6.1319, "LU", "Luxembourg"),
        new(530, "Paris", "paris", 48.8566, 2.3522, "FR", "France"),
        new(521, "Lyon", "lyon", 45.7640, 4.8357, "FR", "France"),
        new(500, "Ljubljana", "ljubljana", 46.0569, 14.5058, "SI", "Slovenia"),
        new(484, "Zagreb", "zagreb", 45.8150, 15.9819, "HR", "Croatia"),
        new(132, "Sarajevo", "sarajevo", 43.8563, 18.4131, "BA", "Bosnia & Herzegovina"),
        new(194, "Mostar", "mostar", 43.3438, 17.8078, "BA", "Bosnia & Herzegovina"),
        new(225, "Tuzla", "tuzla", 44.5384, 18.6763, "BA", "Bosnia & Herzegovina"),
        new(134, "Banja Luka", "banja-luka", 44.7722, 17.1910, "BA", "Bosnia & Herzegovina"),
        new(453, "Beograd", "beograd", 44.7866, 20.4489, "RS", "Serbia"),
        new(463, "Podgorica", "podgorica", 42.4304, 19.2594, "ME", "Montenegro"),
    };

    // MARK: - Private helpers

    private static IReadOnlyList<RawDailyPrayerTimes>? TryDecodeV4Year(
        byte[] data,
        int referenceYear,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone)
    {
        try
        {
            return DecodeV4Year(data, referenceYear, fallbackLocation, fallbackTimeZone);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return null;
        }
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is PrayerProviderException or JsonException or System.Text.DecoderFallbackException;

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

    private sealed class LocationsResponse
    {
        [JsonPropertyName("data")]
        public List<LocationRow>? Data { get; set; }
    }

    private sealed class LocationRow
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("slug")]
        public string? Slug { get; set; }

        [JsonPropertyName("latitude")]
        public double? Latitude { get; set; }

        [JsonPropertyName("longitude")]
        public double? Longitude { get; set; }

        [JsonPropertyName("country")]
        public CountryRow? Country { get; set; }
    }

    private sealed class CountryRow
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("code")]
        public string? Code { get; set; }
    }

    private sealed class YearResponse
    {
        [JsonPropertyName("data")]
        public LocationData? Data { get; set; }
    }

    private sealed class LocationData
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("timezone")]
        public string? Timezone { get; set; }

        [JsonPropertyName("months")]
        [JsonRequired]
        public Dictionary<string, MonthContainer>? Months { get; set; }
    }

    private sealed class MonthContainer
    {
        [JsonPropertyName("days")]
        [JsonRequired]
        public Dictionary<string, DayRow>? Days { get; set; }
    }

    private sealed class DayRow
    {
        [JsonPropertyName("day")]
        public int? Day { get; set; }

        [JsonPropertyName("month")]
        public int? Month { get; set; }

        [JsonPropertyName("fajr")]
        [JsonRequired]
        public string? Fajr { get; set; }

        [JsonPropertyName("sunrise")]
        [JsonRequired]
        public string? Sunrise { get; set; }

        [JsonPropertyName("dhuhr")]
        [JsonRequired]
        public string? Dhuhr { get; set; }

        [JsonPropertyName("asr")]
        [JsonRequired]
        public string? Asr { get; set; }

        [JsonPropertyName("maghrib")]
        [JsonRequired]
        public string? Maghrib { get; set; }

        [JsonPropertyName("isha")]
        [JsonRequired]
        public string? Isha { get; set; }
    }

    private sealed class NextData
    {
        [JsonPropertyName("props")]
        [JsonRequired]
        public PropsWrapper? Props { get; set; }
    }

    private sealed class PropsWrapper
    {
        [JsonPropertyName("pageProps")]
        [JsonRequired]
        public PageProps? PageProps { get; set; }
    }

    private sealed class PageProps
    {
        [JsonPropertyName("locationRes")]
        public LocationRes? LocationRes { get; set; }

        [JsonPropertyName("dailyPrayersRes")]
        public PrayerBlock? DailyPrayersRes { get; set; }

        [JsonPropertyName("monthStart")]
        public string? MonthStart { get; set; }

        [JsonPropertyName("monthDays")]
        public List<PageMonthDay>? MonthDays { get; set; }

        [JsonPropertyName("todayDay")]
        public int? TodayDay { get; set; }
    }

    private sealed class LocationRes
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("timezone")]
        public string? TimeZone { get; set; }
    }

    private sealed class PrayerBlock
    {
        [JsonPropertyName("fajr")]
        [JsonRequired]
        public string? Fajr { get; set; }

        [JsonPropertyName("sunrise")]
        [JsonRequired]
        public string? Sunrise { get; set; }

        [JsonPropertyName("dhuhr")]
        [JsonRequired]
        public string? Dhuhr { get; set; }

        [JsonPropertyName("asr")]
        [JsonRequired]
        public string? Asr { get; set; }

        [JsonPropertyName("maghrib")]
        [JsonRequired]
        public string? Maghrib { get; set; }

        [JsonPropertyName("isha")]
        [JsonRequired]
        public string? Isha { get; set; }
    }

    private sealed class PageMonthDay
    {
        [JsonPropertyName("day")]
        public int Day { get; set; }

        [JsonPropertyName("fajr")]
        [JsonRequired]
        public string? Fajr { get; set; }

        [JsonPropertyName("sunrise")]
        [JsonRequired]
        public string? Sunrise { get; set; }

        [JsonPropertyName("dhuhr")]
        [JsonRequired]
        public string? Dhuhr { get; set; }

        [JsonPropertyName("asr")]
        [JsonRequired]
        public string? Asr { get; set; }

        [JsonPropertyName("maghrib")]
        [JsonRequired]
        public string? Maghrib { get; set; }

        [JsonPropertyName("isha")]
        [JsonRequired]
        public string? Isha { get; set; }
    }
}
