using System.Net.Http;

namespace Sukun.Core.Prayer;

/// <summary>
/// Facade orchestrating prayer schedule resolution across strategy providers (<c>Vaktija.ba</c>,
/// <c>Vaktija.eu</c>, <c>AlAdhan</c>), two-tier memory/disk caching, and offline astronomical
/// fallback (<see cref="AstronomicalPrayerCalculator"/>).
/// </summary>
/// <remarks>
/// <para>
/// The service is thread-safe (the Swift original is an <c>actor</c>); cache access is serialized
/// through a semaphore while network calls stay concurrent.
/// </para>
/// <para>
/// Every time value produced here is an absolute <see cref="DateTimeKind.Utc"/> instant. The
/// location's <see cref="TimeZoneInfo"/> (from <see cref="PrayerPreferences.EffectiveTimeZone"/>) is
/// the only calendar used, so the machine's local zone never influences prayer math.
/// </para>
/// </remarks>
public sealed class PrayerTimesService : PrayerProvider
{
    private readonly HttpClient _httpClient;
    private readonly DiskJsonCache _diskCache;
    private readonly IReadOnlyDictionary<PrayerScheduleSource, PrayerScheduleProvider> _providers;
    private readonly VaktijaBaProvider _vaktijaBaProvider;
    private readonly VaktijaEuProvider _vaktijaEuProvider;
    private readonly AlAdhanProvider _alAdhanProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly List<VaktijaLocation> _cachedVaktijaLocations = new();
    private readonly List<VaktijaEuLocation> _cachedVaktijaEuLocations = new();
    private readonly Dictionary<string, RawDailyPrayerTimes> _memoryDailyCache = new(StringComparer.Ordinal);

    /// <param name="httpClient">Optional shared client override; defaults to <see cref="PrayerHttp.Shared"/>.</param>
    /// <param name="cacheDirectory">
    /// Directory for the JSON disk cache. <c>null</c> uses <c>%LOCALAPPDATA%\Sukun\PrayerCache</c>
    /// (the macOS app used Application Support); an empty string disables disk caching.
    /// </param>
    /// <param name="vaktijaBaProvider">Optional provider override (tests).</param>
    /// <param name="vaktijaEuProvider">Optional provider override (tests).</param>
    /// <param name="alAdhanProvider">Optional provider override (tests).</param>
    /// <param name="additionalProviders">Extra strategies registered by <see cref="PrayerScheduleProvider.Source"/>.</param>
    public PrayerTimesService(
        HttpClient? httpClient = null,
        string? cacheDirectory = null,
        VaktijaBaProvider? vaktijaBaProvider = null,
        VaktijaEuProvider? vaktijaEuProvider = null,
        AlAdhanProvider? alAdhanProvider = null,
        IEnumerable<PrayerScheduleProvider>? additionalProviders = null)
    {
        _httpClient = httpClient ?? PrayerHttp.Shared;
        _diskCache = new DiskJsonCache(cacheDirectory is null ? DefaultCacheDirectory() : cacheDirectory);

        _vaktijaBaProvider = vaktijaBaProvider ?? new VaktijaBaProvider(_httpClient);
        _vaktijaEuProvider = vaktijaEuProvider ?? new VaktijaEuProvider(_httpClient);
        _alAdhanProvider = alAdhanProvider ?? new AlAdhanProvider(_httpClient);

        var registry = new Dictionary<PrayerScheduleSource, PrayerScheduleProvider>
        {
            [PrayerScheduleSource.VaktijaBa] = _vaktijaBaProvider,
            [PrayerScheduleSource.VaktijaEu] = _vaktijaEuProvider,
            [PrayerScheduleSource.AlAdhan] = _alAdhanProvider,
        };

        if (additionalProviders is not null)
        {
            foreach (var provider in additionalProviders)
            {
                registry[provider.Source] = provider;
            }
        }

        _providers = registry;
    }

    /// <summary>Directory backing the JSON schedule cache.</summary>
    public string? CacheDirectory => _diskCache.DirectoryPath;

    // MARK: - Daily prayer fetching & caching

    /// <summary>
    /// Fetches today's and tomorrow's raw prayer times for the configured source, fetching
    /// <c>today</c> first so monthly/yearly batch responses warm the cache before resolving <c>tomorrow</c>.
    /// </summary>
    /// <param name="now">Reference instant (UTC preferred; a local value is converted, unspecified is treated as UTC).</param>
    /// <param name="preferences">Prayer configuration; its effective time zone defines the civil days.</param>
    public async Task<(RawDailyPrayerTimes Today, RawDailyPrayerTimes Tomorrow)> FetchSchedulePairAsync(
        DateTime now,
        PrayerPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        var timeZone = preferences.EffectiveTimeZone;
        var todayLocalDate = PrayerClockParser.LocalDate(now, timeZone);
        var tomorrowLocalDate = todayLocalDate.AddDays(1);
        var tomorrowInstant = PrayerTime.ToUtc(tomorrowLocalDate, timeZone);

        // Fetch today sequentially before tomorrow so batch providers populate the month/year cache once.
        var today = await FetchDailyTimesAsync(now, preferences, cancellationToken).ConfigureAwait(false);
        var tomorrow = await FetchDailyTimesAsync(tomorrowInstant, preferences, cancellationToken).ConfigureAwait(false);
        return (today, tomorrow);
    }

    /// <summary>Resolves the raw prayer times for the civil day of <paramref name="date"/>.</summary>
    /// <remarks>
    /// Resolution order mirrors the Swift facade: memory cache, disk cache, strategy provider, and
    /// finally the offline astronomical calculator so a schedule always exists.
    /// </remarks>
    public async Task<RawDailyPrayerTimes> FetchDailyTimesAsync(
        DateTime date,
        PrayerPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        var timeZone = preferences.EffectiveTimeZone;
        var instant = PrayerClockParser.AsInstant(date);
        var dateKey = PrayerClockParser.DateKey(PrayerClockParser.LocalDate(instant, timeZone));
        var cacheKey = preferences.CacheKey(dateKey);

        var cached = await TryGetCachedAsync(cacheKey, cancellationToken).ConfigureAwait(false);
        if (cached is not null && preferences.AcceptsCached(cached, dateKey)) return cached;

        if (_providers.TryGetValue(preferences.Source, out var provider))
        {
            var entries = await provider
                .FetchScheduleEntriesAsync(instant, preferences, timeZone, cancellationToken)
                .ConfigureAwait(false);

            if (entries.Count > 0)
            {
                foreach (var entry in entries)
                {
                    await StoreDailyCacheAsync(entry, preferences.CacheKey(entry.DateKey), cancellationToken)
                        .ConfigureAwait(false);
                }

                var match = entries.FirstOrDefault(entry => string.Equals(entry.DateKey, dateKey, StringComparison.Ordinal));
                if (match is not null) return match;
            }
        }

        // Offline astronomical fallback guarantees prayer schedules always work without internet.
        return AstronomicalPrayerCalculator.Calculate(
            instant,
            preferences.Latitude,
            preferences.Longitude,
            preferences.ActiveLocationLabel,
            preferences.CalculationMethod,
            preferences.AsrSchool,
            preferences.HighLatitudeRule,
            timeZone);
    }

    // MARK: - Location catalogs & search

    /// <summary>Returns the Bosnian location catalog (memory, disk, network, then built-in subset).</summary>
    public async Task<IReadOnlyList<VaktijaLocation>> FetchVaktijaLocationsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cachedVaktijaLocations.Count > 0) return _cachedVaktijaLocations.ToList();
        }
        finally
        {
            _gate.Release();
        }

        const string cacheFilename = "vaktija_locations.json";
        var diskLocations = _diskCache.Load<List<VaktijaLocation>>(cacheFilename);
        // Older builds cached only a 25-city subset; prefer the bundled verified 118-city catalog.
        if (diskLocations is { Count: >= 100 })
        {
            await ReplaceVaktijaLocationsAsync(diskLocations, cancellationToken).ConfigureAwait(false);
            return diskLocations;
        }

        var fetched = await _vaktijaBaProvider.FetchLocationsAsync(cancellationToken).ConfigureAwait(false);
        if (fetched is { Count: > 0 })
        {
            await ReplaceVaktijaLocationsAsync(fetched, cancellationToken).ConfigureAwait(false);
            _diskCache.Save(fetched.ToList(), cacheFilename);
            return fetched;
        }

        return VaktijaBaProvider.FallbackLocations;
    }

    /// <summary>Returns the European location catalog (memory, disk, network, then built-in subset).</summary>
    public async Task<IReadOnlyList<VaktijaEuLocation>> FetchVaktijaEuLocationsAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cachedVaktijaEuLocations.Count > 0) return _cachedVaktijaEuLocations.ToList();
        }
        finally
        {
            _gate.Release();
        }

        const string cacheFilename = "vaktija_eu_locations.json";
        var diskLocations = _diskCache.Load<List<VaktijaEuLocation>>(cacheFilename);
        if (diskLocations is { Count: > 0 })
        {
            await ReplaceVaktijaEuLocationsAsync(diskLocations, cancellationToken).ConfigureAwait(false);
            return diskLocations;
        }

        var fetched = await _vaktijaEuProvider.FetchLocationsAsync(cancellationToken).ConfigureAwait(false);
        if (fetched is { Count: > 0 })
        {
            await ReplaceVaktijaEuLocationsAsync(fetched, cancellationToken).ConfigureAwait(false);
            _diskCache.Save(fetched.ToList(), cacheFilename);
            return fetched;
        }

        return VaktijaEuProvider.FallbackLocations;
    }

    /// <summary>Searches cities through the AlAdhan/Open-Meteo provider (built-in catalog offline).</summary>
    public Task<IReadOnlyList<GeocodedCityResult>> SearchCitiesAsync(
        string query,
        CancellationToken cancellationToken = default) =>
        _alAdhanProvider.SearchCitiesAsync(query, cancellationToken);

    // MARK: - Private cache helpers

    private async Task<RawDailyPrayerTimes?> TryGetCachedAsync(string cacheKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_memoryDailyCache.TryGetValue(cacheKey, out var inMemory)) return inMemory;

            var onDisk = _diskCache.Load<RawDailyPrayerTimes>($"{cacheKey}.json");
            if (onDisk is null) return null;

            var normalized = EnsureUtc(onDisk);
            _memoryDailyCache[cacheKey] = normalized;
            return normalized;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task StoreDailyCacheAsync(RawDailyPrayerTimes item, string cacheKey, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _memoryDailyCache[cacheKey] = item;
        }
        finally
        {
            _gate.Release();
        }

        _diskCache.Save(item, $"{cacheKey}.json");
    }

    private async Task ReplaceVaktijaLocationsAsync(IReadOnlyList<VaktijaLocation> locations, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cachedVaktijaLocations.Clear();
            _cachedVaktijaLocations.AddRange(locations);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ReplaceVaktijaEuLocationsAsync(IReadOnlyList<VaktijaEuLocation> locations, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cachedVaktijaEuLocations.Clear();
            _cachedVaktijaEuLocations.AddRange(locations);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Repairs cached values whose <see cref="DateTimeKind"/> was lost by JSON round-tripping.</summary>
    private static RawDailyPrayerTimes EnsureUtc(RawDailyPrayerTimes value) =>
        IsUtc(value) ? value : value with
        {
            Fajr = AsUtc(value.Fajr),
            Sunrise = AsUtc(value.Sunrise),
            Dhuhr = AsUtc(value.Dhuhr),
            Asr = AsUtc(value.Asr),
            Maghrib = AsUtc(value.Maghrib),
            Isha = AsUtc(value.Isha),
        };

    private static bool IsUtc(RawDailyPrayerTimes value) =>
        value.Fajr.Kind == DateTimeKind.Utc
        && value.Sunrise.Kind == DateTimeKind.Utc
        && value.Dhuhr.Kind == DateTimeKind.Utc
        && value.Asr.Kind == DateTimeKind.Utc
        && value.Maghrib.Kind == DateTimeKind.Utc
        && value.Isha.Kind == DateTimeKind.Utc;

    private static DateTime AsUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private static string DefaultCacheDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(root))
        {
            root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }
        return Path.Combine(root, "Sukun", "PrayerCache");
    }

    // MARK: - Static forwarding helpers (preserving the public test & utility surface)

    /// <inheritdoc cref="VaktijaBaProvider.DecodeLocations(string)"/>
    public static IReadOnlyList<VaktijaLocation> DecodeVaktijaLocations(byte[] utf8) =>
        VaktijaBaProvider.DecodeLocations(utf8);

    /// <inheritdoc cref="VaktijaBaProvider.DecodeLocations(string)"/>
    public static IReadOnlyList<VaktijaLocation> DecodeVaktijaLocations(string json) =>
        VaktijaBaProvider.DecodeLocations(json);

    /// <inheritdoc cref="VaktijaBaProvider.DecodeDay(string, DateTime, string, TimeZoneInfo)"/>
    public static RawDailyPrayerTimes DecodeVaktijaDay(
        byte[] utf8,
        DateTime date,
        string fallbackLocation,
        TimeZoneInfo timeZone) =>
        VaktijaBaProvider.DecodeDay(utf8, date, fallbackLocation, timeZone);

    /// <inheritdoc cref="VaktijaBaProvider.DecodeDay(string, DateTime, string, TimeZoneInfo)"/>
    public static RawDailyPrayerTimes DecodeVaktijaDay(
        string json,
        DateTime date,
        string fallbackLocation,
        TimeZoneInfo timeZone) =>
        VaktijaBaProvider.DecodeDay(json, date, fallbackLocation, timeZone);

    /// <inheritdoc cref="VaktijaBaProvider.DecodeMonth(string, int, int, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeVaktijaMonth(
        byte[] utf8,
        int year,
        int month,
        string fallbackLocation,
        TimeZoneInfo timeZone) =>
        VaktijaBaProvider.DecodeMonth(utf8, year, month, fallbackLocation, timeZone);

    /// <inheritdoc cref="VaktijaBaProvider.DecodeMonth(string, int, int, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeVaktijaMonth(
        string json,
        int year,
        int month,
        string fallbackLocation,
        TimeZoneInfo timeZone) =>
        VaktijaBaProvider.DecodeMonth(json, year, month, fallbackLocation, timeZone);

    /// <inheritdoc cref="VaktijaEuProvider.DecodeLocations(string)"/>
    public static IReadOnlyList<VaktijaEuLocation> DecodeVaktijaEuLocations(byte[] utf8) =>
        VaktijaEuProvider.DecodeLocations(utf8);

    /// <inheritdoc cref="VaktijaEuProvider.DecodeLocations(string)"/>
    public static IReadOnlyList<VaktijaEuLocation> DecodeVaktijaEuLocations(string json) =>
        VaktijaEuProvider.DecodeLocations(json);

    /// <inheritdoc cref="VaktijaEuProvider.DecodeV4Year(string, int, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeVaktijaEuV4Year(
        byte[] utf8,
        int referenceYear,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone) =>
        VaktijaEuProvider.DecodeV4Year(utf8, referenceYear, fallbackLocation, fallbackTimeZone);

    /// <inheritdoc cref="VaktijaEuProvider.DecodeV4Year(string, int, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeVaktijaEuV4Year(
        string json,
        int referenceYear,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone) =>
        VaktijaEuProvider.DecodeV4Year(json, referenceYear, fallbackLocation, fallbackTimeZone);

    /// <inheritdoc cref="VaktijaEuProvider.DecodePageHtml(string, string, TimeZoneInfo, DateTime?)"/>
    public static VaktijaEuProvider.PageDecodeResult DecodeVaktijaEuPageHtml(
        byte[] utf8,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone,
        DateTime? now = null) =>
        VaktijaEuProvider.DecodePageHtml(utf8, fallbackLocation, fallbackTimeZone, now);

    /// <inheritdoc cref="VaktijaEuProvider.DecodePageHtml(string, string, TimeZoneInfo, DateTime?)"/>
    public static VaktijaEuProvider.PageDecodeResult DecodeVaktijaEuPageHtml(
        string html,
        string fallbackLocation,
        TimeZoneInfo fallbackTimeZone,
        DateTime? now = null) =>
        VaktijaEuProvider.DecodePageHtml(html, fallbackLocation, fallbackTimeZone, now);

    /// <summary>Ranked, diacritic-insensitive search over the European catalog (see <see cref="VaktijaEuProvider.SearchLocations"/>).</summary>
    public static IReadOnlyList<VaktijaEuLocation> SearchVaktijaEuLocations(
        IReadOnlyList<VaktijaEuLocation> locations,
        string query,
        string? countryCode = null,
        int limit = 40) =>
        VaktijaEuProvider.SearchLocations(locations, query, countryCode, limit);

    /// <summary>EU country code (ISO-3166-1 alpha-2) to primary IANA time zone mapping.</summary>
    public static string DefaultTimeZoneIdentifierForEuCountry(string code) =>
        PrayerPreferences.DefaultTimeZoneIdentifierForEuCountry(code);

    /// <inheritdoc cref="AlAdhanProvider.DecodeMonth(string, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeAlAdhanMonth(
        byte[] utf8,
        string locationLabel,
        TimeZoneInfo fallbackTimeZone) =>
        AlAdhanProvider.DecodeMonth(utf8, locationLabel, fallbackTimeZone);

    /// <inheritdoc cref="AlAdhanProvider.DecodeMonth(string, string, TimeZoneInfo)"/>
    public static IReadOnlyList<RawDailyPrayerTimes> DecodeAlAdhanMonth(
        string json,
        string locationLabel,
        TimeZoneInfo fallbackTimeZone) =>
        AlAdhanProvider.DecodeMonth(json, locationLabel, fallbackTimeZone);

    /// <inheritdoc cref="AlAdhanProvider.DecodeOpenMeteoCities(string)"/>
    public static IReadOnlyList<GeocodedCityResult> DecodeOpenMeteoCities(byte[] utf8) =>
        AlAdhanProvider.DecodeOpenMeteoCities(utf8);

    /// <inheritdoc cref="AlAdhanProvider.DecodeOpenMeteoCities(string)"/>
    public static IReadOnlyList<GeocodedCityResult> DecodeOpenMeteoCities(string json) =>
        AlAdhanProvider.DecodeOpenMeteoCities(json);

    /// <summary>Built-in European locations used before the first network refresh.</summary>
    public static IReadOnlyList<VaktijaEuLocation> FallbackEuropeanLocations => VaktijaEuProvider.FallbackLocations;

    /// <summary>Built-in Bosnian locations used before the first network refresh.</summary>
    public static IReadOnlyList<VaktijaLocation> FallbackBosnianLocations => VaktijaBaProvider.FallbackLocations;

    /// <summary>Built-in city catalog used before the first geocoding search.</summary>
    public static IReadOnlyList<GeocodedCityResult> BuiltInCities => AlAdhanProvider.BuiltInCities;
}
