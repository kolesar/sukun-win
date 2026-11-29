using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sukun.Core.Prayer;

/// <summary>
/// Strategy implementation for the official Islamic Community in Bosnia &amp; Herzegovina
/// (<c>Vaktija.ba</c>) API.
/// </summary>
public sealed class VaktijaBaProvider : PrayerScheduleProvider
{
    private const string BaseUrl = "https://api.vaktija.ba/vaktija/v1";

    /// <summary>Swift used <c>timeoutInterval = 10</c> for every Vaktija.ba request.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    private readonly HttpClient _httpClient;

    /// <param name="httpClient">Optional client override (tests, proxies); defaults to the shared client.</param>
    public VaktijaBaProvider(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? PrayerHttp.Shared;
    }

    /// <inheritdoc />
    public PrayerScheduleSource Source => PrayerScheduleSource.VaktijaBa;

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
        var day = localDate.Day;
        var locationId = CanonicalLocationId(preferences.VaktijaLocationId, preferences.VaktijaLocationName);

        // Try the monthly endpoint first to populate the entire month cache in a single request.
        var monthUrl = $"{BaseUrl}/{locationId}/{year}/{month}";
        var monthData = await PrayerHttp
            .GetBytesAsync(_httpClient, monthUrl, RequestTimeout, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (monthData is not null)
        {
            var monthEntries = TryDecodeMonth(monthData, year, month, preferences.VaktijaLocationName, timeZone);
            if (monthEntries is { Count: > 0 })
            {
                return monthEntries;
            }
        }

        // Fall through to the single-day endpoint.
        var dayUrl = $"{BaseUrl}/{locationId}/{year}/{month}/{day}";
        var dayData = await PrayerHttp
            .GetBytesAsync(_httpClient, dayUrl, RequestTimeout, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (dayData is null)
        {
            return Array.Empty<RawDailyPrayerTimes>();
        }

        try
        {
            return new[] { DecodeDay(dayData, instant, preferences.VaktijaLocationName, timeZone) };
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return Array.Empty<RawDailyPrayerTimes>();
        }
    }

    /// <summary>
    /// Repairs location ids saved by older builds whose offline fallback used the wrong array indexes.
    /// The city name is authoritative for the bundled catalog; unknown names keep the caller's id.
    /// </summary>
    public static int CanonicalLocationId(int locationId, string? locationName)
    {
        var normalized = CitySearch.Normalize(locationName);
        if (normalized.Length == 0) return locationId;
        foreach (var location in FallbackLocations)
        {
            if (CitySearch.Normalize(location.Name) == normalized) return location.Id;
        }
        return locationId;
    }
    /// <summary>Fetches the location catalog; <c>null</c> when the endpoint is unreachable or invalid.</summary>
    public async Task<IReadOnlyList<VaktijaLocation>?> FetchLocationsAsync(CancellationToken cancellationToken = default)
    {
        var data = await PrayerHttp
            .GetBytesAsync(_httpClient, $"{BaseUrl}/lokacije", RequestTimeout, cancellationToken: cancellationToken)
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

    // MARK: - Pure static decoders

    /// <summary>
    /// Diacritic-insensitive search over the Vaktija.ba catalog. Exact and prefix matches rank first,
    /// then substring matches; limit applies after ranking.
    /// </summary>
    public static IReadOnlyList<VaktijaLocation> SearchLocations(
        IReadOnlyList<VaktijaLocation> locations,
        string? query,
        int limit = 40)
    {
        var normalizedQuery = CitySearch.Normalize(query);
        if (normalizedQuery.Length == 0)
        {
            return locations.Take(limit).ToList();
        }

        return locations
            .Select(location => new
            {
                Location = location,
                Score = CitySearch.Score(location.Name, null, null, normalizedQuery),
            })
            .Where(candidate => candidate.Score is not null)
            .OrderBy(candidate => candidate.Score!.Value)
            .ThenBy(candidate => candidate.Location.Name.Length)
            .ThenBy(candidate => candidate.Location.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(limit)
            .Select(candidate => candidate.Location)
            .ToList();
    }
    /// <summary>Decodes <c>["Banja Luka", "Bihać", ...]</c> into zero-based location ids.</summary>
    public static IReadOnlyList<VaktijaLocation> DecodeLocations(byte[] utf8) => DecodeLocations(PrayerUtf8.Decode(utf8));

    /// <inheritdoc cref="DecodeLocations(byte[])"/>
    public static IReadOnlyList<VaktijaLocation> DecodeLocations(string json)
    {
        var names = PrayerJson.Deserialize<List<string>>(json, "Vaktija.ba locations payload");

        var locations = new List<VaktijaLocation>(names.Count);
        for (var index = 0; index < names.Count; index++)
        {
            locations.Add(new VaktijaLocation(index, names[index]));
        }
        return locations;
    }

    /// <summary>Decodes a single-day <c>{"lokacija": ..., "vakat": [...]}</c> payload.</summary>
    public static RawDailyPrayerTimes DecodeDay(
        byte[] utf8,
        DateTime date,
        string fallbackLocation,
        TimeZoneInfo timeZone) =>
        DecodeDay(PrayerUtf8.Decode(utf8), date, fallbackLocation, timeZone);

    /// <inheritdoc cref="DecodeDay(byte[], DateTime, string, TimeZoneInfo)"/>
    public static RawDailyPrayerTimes DecodeDay(
        string json,
        DateTime date,
        string fallbackLocation,
        TimeZoneInfo timeZone)
    {
        var payload = PrayerJson.Deserialize<DayPayload>(json, "Vaktija.ba day payload");

        var vakat = payload.Vakat;
        if (vakat is null || vakat.Count < 6)
        {
            throw PrayerProviderException.InvalidPayload(
                $"Expected 6 vakat entries, received {vakat?.Count ?? 0}");
        }

        var dayStart = PrayerTime.FromUtc(PrayerClockParser.AsInstant(date), timeZone).Date;
        var dateKey = PrayerClockParser.DateKey(dayStart);
        var label = payload.Lokacija ?? fallbackLocation;

        var times = new DateTime[6];
        for (var index = 0; index < 6; index++)
        {
            var raw = vakat[index];
            times[index] = PrayerClockParser.Parse(raw, dayStart)
                           ?? throw PrayerProviderException.InvalidPayload($"Unrecognized time string '{raw}'");
        }

        var isha = PrayerClockParser.NormalizeIsha(times[5], times[4]);

        return PrayerScheduleBuilder.FromLocal(
            dateKey,
            label,
            PrayerScheduleSource.VaktijaBa,
            timeZone,
            times[0],
            times[1],
            times[2],
            times[3],
            times[4],
            isha);
    }

    /// <summary>Decodes a monthly <c>{"lokacija": ..., "dan": [{"vakat": [...]}, ...]}</c> payload.</summary>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeMonth(
        byte[] utf8,
        int year,
        int month,
        string fallbackLocation,
        TimeZoneInfo timeZone) =>
        DecodeMonth(PrayerUtf8.Decode(utf8), year, month, fallbackLocation, timeZone);

    /// <inheritdoc cref="DecodeMonth(byte[], int, int, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeMonth(
        string json,
        int year,
        int month,
        string fallbackLocation,
        TimeZoneInfo timeZone)
    {
        var payload = PrayerJson.Deserialize<MonthPayload>(json, "Vaktija.ba month payload");

        if (payload.Dan is null)
        {
            throw PrayerProviderException.InvalidPayload("Missing 'dan' array on the Vaktija.ba month payload.");
        }

        var label = payload.Lokacija ?? fallbackLocation;
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var results = new List<RawDailyPrayerTimes>(payload.Dan.Count);

        for (var index = 0; index < payload.Dan.Count; index++)
        {
            var dayItem = payload.Dan[index];
            var vakat = dayItem.Vakat;
            if (vakat is null || vakat.Count < 6) continue;

            var dayNumber = index + 1;
            if (dayNumber > daysInMonth) continue;

            var dayStart = new DateTime(year, month, dayNumber, 0, 0, 0, DateTimeKind.Unspecified);
            var dateKey = PrayerClockParser.DateKey(dayStart);

            var parsedTimes = new List<DateTime>(6);
            for (var slot = 0; slot < 6; slot++)
            {
                var parsed = PrayerClockParser.Parse(vakat[slot], dayStart);
                if (parsed is null) break;
                parsedTimes.Add(parsed.Value);
            }
            if (parsedTimes.Count != 6) continue;

            var isha = PrayerClockParser.NormalizeIsha(parsedTimes[5], parsedTimes[4]);

            results.Add(PrayerScheduleBuilder.FromLocal(
                dateKey,
                label,
                PrayerScheduleSource.VaktijaBa,
                timeZone,
                parsedTimes[0],
                parsedTimes[1],
                parsedTimes[2],
                parsedTimes[3],
                parsedTimes[4],
                isha));
        }

        return results;
    }

    /// <summary>Built-in subset of Bosnia &amp; Herzegovina / Sandžak location ids for immediate offline startup.</summary>
    /// <summary>
    /// Offline location catalog, verified against the live Vaktija.ba <c>/lokacije</c> array on 2026-11-29.
    /// Ids are the array indexes used by the schedule endpoints, so they must not be reordered or guessed.
    /// </summary>
    public static IReadOnlyList<VaktijaLocation> FallbackLocations { get; } = new List<VaktijaLocation>
    {
        new(0, "Banovići"),
        new(1, "Banja Luka"),
        new(2, "Bihać"),
        new(3, "Bijeljina"),
        new(4, "Bileća"),
        new(5, "Bosanski Brod"),
        new(6, "Bosanska Dubica"),
        new(7, "Bosanska Gradiška"),
        new(8, "Bosansko Grahovo"),
        new(9, "Bosanska Krupa"),
        new(10, "Bosanski Novi"),
        new(11, "Bosanski Petrovac"),
        new(12, "Bosanski Šamac"),
        new(13, "Bratunac"),
        new(14, "Brčko"),
        new(15, "Breza"),
        new(16, "Bugojno"),
        new(17, "Busovača"),
        new(18, "Bužim"),
        new(19, "Cazin"),
        new(20, "Čajniče"),
        new(21, "Čapljina"),
        new(22, "Čelić"),
        new(23, "Čelinac"),
        new(24, "Čitluk"),
        new(25, "Derventa"),
        new(26, "Doboj"),
        new(27, "Donji Vakuf"),
        new(28, "Drvar"),
        new(29, "Foča"),
        new(30, "Fojnica"),
        new(31, "Gacko"),
        new(32, "Glamoč"),
        new(33, "Goražde"),
        new(34, "Gornji Vakuf"),
        new(35, "Gračanica"),
        new(36, "Gradačac"),
        new(37, "Grude"),
        new(38, "Hadžići"),
        new(39, "Han-Pijesak"),
        new(40, "Hlivno"),
        new(41, "Ilijaš"),
        new(42, "Jablanica"),
        new(43, "Jajce"),
        new(44, "Kakanj"),
        new(45, "Kalesija"),
        new(46, "Kalinovik"),
        new(47, "Kiseljak"),
        new(48, "Kladanj"),
        new(49, "Ključ"),
        new(50, "Konjic"),
        new(51, "Kotor-Varoš"),
        new(52, "Kreševo"),
        new(53, "Kupres"),
        new(54, "Laktaši"),
        new(55, "Lopare"),
        new(56, "Lukavac"),
        new(57, "Ljubinje"),
        new(58, "Ljubuški"),
        new(59, "Maglaj"),
        new(60, "Modriča"),
        new(61, "Mostar"),
        new(62, "Mrkonjić-Grad"),
        new(63, "Neum"),
        new(64, "Nevesinje"),
        new(65, "Novi Travnik"),
        new(66, "Odžak"),
        new(67, "Olovo"),
        new(68, "Orašje"),
        new(69, "Pale"),
        new(70, "Posušje"),
        new(71, "Prijedor"),
        new(72, "Prnjavor"),
        new(73, "Prozor"),
        new(74, "Rogatica"),
        new(75, "Rudo"),
        new(76, "Sanski Most"),
        new(77, "Sarajevo"),
        new(78, "Skender-Vakuf"),
        new(79, "Sokolac"),
        new(80, "Srbac"),
        new(81, "Srebrenica"),
        new(82, "Srebrenik"),
        new(83, "Stolac"),
        new(84, "Šekovići"),
        new(85, "Šipovo"),
        new(86, "Široki Brijeg"),
        new(87, "Teslić"),
        new(88, "Tešanj"),
        new(89, "Tomislav-Grad"),
        new(90, "Travnik"),
        new(91, "Trebinje"),
        new(92, "Trnovo"),
        new(93, "Tuzla"),
        new(94, "Ugljevik"),
        new(95, "Vareš"),
        new(96, "Velika Kladuša"),
        new(97, "Visoko"),
        new(98, "Višegrad"),
        new(99, "Vitez"),
        new(100, "Vlasenica"),
        new(101, "Zavidovići"),
        new(102, "Zenica"),
        new(103, "Zvornik"),
        new(104, "Žepa"),
        new(105, "Žepče"),
        new(106, "Živinice"),
        new(107, "Bijelo Polje"),
        new(108, "Gusinje"),
        new(109, "Nova Varoš"),
        new(110, "Novi Pazar"),
        new(111, "Plav"),
        new(112, "Pljevlja"),
        new(113, "Priboj"),
        new(114, "Prijepolje"),
        new(115, "Rožaje"),
        new(116, "Sjenica"),
        new(117, "Tutin"),
    };

    // MARK: - Private helpers

    private static IReadOnlyList<RawDailyPrayerTimes>? TryDecodeMonth(
        byte[] data,
        int year,
        int month,
        string fallbackLocation,
        TimeZoneInfo timeZone)
    {
        try
        {
            return DecodeMonth(data, year, month, fallbackLocation, timeZone);
        }
        catch (Exception exception) when (IsRecoverable(exception))
        {
            return null;
        }
    }

    private static bool IsRecoverable(Exception exception) =>
        exception is PrayerProviderException or JsonException or System.Text.DecoderFallbackException;

    private sealed class DayPayload
    {
        [JsonPropertyName("lokacija")]
        public string? Lokacija { get; set; }

        [JsonPropertyName("vakat")]
        public List<string>? Vakat { get; set; }
    }

    private sealed class MonthDayPayload
    {
        [JsonPropertyName("vakat")]
        public List<string>? Vakat { get; set; }
    }

    private sealed class MonthPayload
    {
        [JsonPropertyName("lokacija")]
        public string? Lokacija { get; set; }

        [JsonPropertyName("dan")]
        public List<MonthDayPayload>? Dan { get; set; }
    }
}
