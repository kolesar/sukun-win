using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Sukun.Core.Prayer;

/// <summary>
/// Marker interface for the prayer scheduling components of Sukun (schedule providers,
/// the resolution facade and the offline calculator).
/// </summary>
public interface PrayerProvider
{
}

/// <summary>
/// Strategy port implemented by each remote prayer schedule source (<c>Vaktija.ba</c>,
/// <c>Vaktija.eu</c>, <c>AlAdhan</c>). Keeps <see cref="PrayerTimesService"/> open to new
/// schedule sources without modifying core caching or fallback orchestration (OCP).
/// </summary>
/// <remarks>
/// Implementations return absolute instants (<see cref="DateTimeKind.Utc"/>) and never throw:
/// an unreachable or unparsable source yields an empty list so the facade can fall back to the
/// offline astronomical calculator.
/// </remarks>
public interface PrayerScheduleProvider : PrayerProvider
{
    /// <summary>Schedule source identity used for cache keys and UI affordances.</summary>
    PrayerScheduleSource Source { get; }

    /// <summary>
    /// Fetches daily prayer entries (commonly an entire month or year batch) containing <paramref name="date"/>.
    /// </summary>
    /// <param name="date">Reference instant; its civil date in <paramref name="timeZone"/> selects the batch.</param>
    /// <param name="preferences">User configuration (location ids, method, Asr school, credentials).</param>
    /// <param name="timeZone">The location's time zone; API wall-clock times are resolved through it.</param>
    /// <param name="cancellationToken">Cancels the HTTP request.</param>
    Task<IReadOnlyList<RawDailyPrayerTimes>> FetchScheduleEntriesAsync(
        DateTime date,
        PrayerPreferences preferences,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Raised when a prayer payload cannot be decoded, or when a request fails in a way the caller
/// must surface (for example a configured API key was rejected).
/// </summary>
public class PrayerProviderException : Exception
{
    public PrayerProviderException(string detail, Exception? innerException = null)
        : base($"Prayer schedule parsing failed: {detail}", innerException)
    {
        Detail = detail;
    }

    /// <summary>Raw detail without the shared prefix.</summary>
    public string Detail { get; }

    /// <summary>Creates the equivalent of the Swift <c>PrayerServiceError.invalidPayload</c> case.</summary>
    public static PrayerProviderException InvalidPayload(string detail) => new(detail);
}

/// <summary>
/// Shared clock-time parsing helper used across all prayer schedule providers (DRY).
/// </summary>
/// <remarks>
/// Parsing works on the location's civil ("wall clock") timeline and returns
/// <see cref="DateTimeKind.Unspecified"/> values. Callers convert to UTC exactly once with
/// <see cref="PrayerTime.ToUtc"/>, which keeps DST transitions and post-midnight Isha handling
/// on the location's calendar instead of the machine's.
/// </remarks>
public static class PrayerClockParser
{
    /// <summary>Parses <c>"HH:mm"</c> or <c>"HH:mm (CET)"</c> onto the civil date of <paramref name="dayStart"/>.</summary>
    /// <param name="raw">Provider time string, for example <c>"05:27"</c> or <c>"04:55 (CET)"</c>.</param>
    /// <param name="dayStart">Any value on the target civil date; only year/month/day are used.</param>
    /// <returns>The wall-clock time on that date, or <c>null</c> when the text is not a valid clock time.</returns>
    public static DateTime? Parse(string? raw, DateTime dayStart)
    {
        if (raw is null) return null;

        // Swift: `raw.split(separator: " ").first` — only the first space-delimited token carries the clock time.
        var tokens = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var clean = (tokens.Length > 0 ? tokens[0] : raw).Trim();

        var parts = clean.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return null;

        if (!int.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var hour)) return null;
        if (!int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var minute)) return null;
        if (hour is < 0 or > 23) return null;
        if (minute is < 0 or > 59) return null;

        return new DateTime(dayStart.Year, dayStart.Month, dayStart.Day, hour, minute, 0, DateTimeKind.Unspecified);
    }

    /// <summary>
    /// Handles post-midnight Isha timestamps (for example <c>"00:18"</c> in high-latitude summers)
    /// by rolling onto the following calendar day whenever the parsed Isha precedes Maghrib.
    /// </summary>
    public static DateTime NormalizeIsha(DateTime isha, DateTime maghrib) =>
        isha < maghrib ? isha.AddDays(1) : isha;

    /// <summary>Formats the civil date of a wall-clock value as the persisted <c>yyyy-MM-dd</c> key.</summary>
    public static string DateKey(DateTime localDate) => localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Normalizes any <see cref="DateTime"/> to an absolute UTC instant.
    /// </summary>
    /// <remarks>
    /// <see cref="DateTimeKind.Unspecified"/> is treated as UTC so prayer math can never depend on the
    /// machine's local zone. Callers should normally pass <see cref="DateTimeKind.Utc"/> values.
    /// </remarks>
    public static DateTime AsInstant(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    /// <summary>Civil date of an absolute instant in the location's time zone.</summary>
    public static DateTime LocalDate(DateTime utcInstant, TimeZoneInfo timeZone) =>
        PrayerTime.FromUtc(AsInstant(utcInstant), timeZone).Date;
}

/// <summary>
/// Generic JSON file cache helper eliminating repetitive disk read/write boilerplate.
/// </summary>
/// <remarks>
/// Mirrors the Swift <c>DiskJSONCache</c>: one JSON document per cache key
/// (<c>{cacheKey}.json</c>) and no age-based invalidation — the cache key already embeds the
/// date and the location/method configuration, so a stale document can only be served for the
/// same civil day. Reads and writes are best-effort; failures degrade to "no cache" exactly like
/// the Swift <c>try?</c> calls.
/// </remarks>
public sealed class DiskJsonCache
{
    private readonly string? _directory;

    /// <param name="cacheDirectory">
    /// Directory holding the JSON documents, or <c>null</c>/empty to disable disk caching.
    /// </param>
    public DiskJsonCache(string? cacheDirectory)
    {
        _directory = string.IsNullOrWhiteSpace(cacheDirectory) ? null : cacheDirectory;
    }

    /// <summary>Effective cache directory, or <c>null</c> when disk caching is disabled.</summary>
    public string? DirectoryPath => _directory;

    /// <summary>Loads a cached document, returning <c>null</c> when absent or unreadable.</summary>
    public T? Load<T>(string filename) where T : class
    {
        if (_directory is null) return null;

        try
        {
            var path = ResolvePath(filename);
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, SukunJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Persists a document atomically (temp file + replace), ignoring I/O failures.</summary>
    public void Save<T>(T value, string filename) where T : class
    {
        if (_directory is null) return;

        try
        {
            Directory.CreateDirectory(_directory);
            var path = ResolvePath(filename);
            var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(value, SukunJson.Options), new UTF8Encoding(false));
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch (IOException)
        {
            // Best-effort cache write; the schedule still resolves from the network or calculator.
        }
        catch (UnauthorizedAccessException)
        {
        }
        catch (NotSupportedException)
        {
        }
    }

    private string ResolvePath(string filename)
    {
        var sanitized = filename;
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            sanitized = sanitized.Replace(invalid, '_');
        }
        return Path.Combine(_directory!, sanitized);
    }
}

/// <summary>
/// Shared <see cref="HttpClient"/> plumbing for the prayer providers.
/// </summary>
/// <remarks>
/// Models the Swift app's <c>URLSession.shared</c> usage: a single pooled client, an identifying
/// user agent, and a per-request timeout that mirrors the Swift <c>timeoutInterval</c> values
/// (10 s for Vaktija.ba, 12 s for Vaktija.eu and AlAdhan, 8 s for Open-Meteo geocoding).
/// </remarks>
public static class PrayerHttp
{
    /// <summary>Identifying user agent sent with API requests.</summary>
    public const string UserAgent = "Sukun/1.0 (Windows; .NET 8) PrayerSync";

    /// <summary>
    /// Browser-like user agent used only when reading the public Vaktija.eu schedule page,
    /// preserved verbatim from the macOS app so the site serves the same HTML payload.
    /// </summary>
    public const string BrowserUserAgent = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)";

    private static readonly Lazy<HttpClient> SharedClient = new(CreateSharedClient, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Process-wide pooled client used when a provider is not given an explicit client.</summary>
    public static HttpClient Shared => SharedClient.Value;

    private static HttpClient CreateSharedClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            ConnectTimeout = TimeSpan.FromSeconds(10),
        };

        var client = new HttpClient(handler)
        {
            // Per-request timeouts are applied through linked cancellation tokens; this is the hard ceiling.
            Timeout = TimeSpan.FromSeconds(30),
        };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        return client;
    }

    /// <summary>
    /// Issues a GET request and returns the body only for a 2xx response.
    /// </summary>
    /// <returns>The response body, or <c>null</c> on transport failure, timeout or non-success status.</returns>
    public static async Task<byte[]?> GetBytesAsync(
        HttpClient client,
        string url,
        TimeSpan timeout,
        string? userAgent = null,
        IReadOnlyDictionary<string, string>? headers = null,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(userAgent))
        {
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        }
        if (headers is not null)
        {
            foreach (var header in headers)
            {
                request.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            using var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadAsByteArrayAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Request-level timeout: behave like the Swift `catch` that falls through to the next endpoint.
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }
}

/// <summary>
/// JSON decoding shared by the payload decoders. Every malformed payload surfaces as
/// <see cref="PrayerProviderException"/> so callers only handle one error type.
/// </summary>
internal static class PrayerJson
{
    public static T Deserialize<T>(string json, string context) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, SukunJson.Options)
                   ?? throw PrayerProviderException.InvalidPayload($"{context}: empty JSON document.");
        }
        catch (JsonException exception)
        {
            throw new PrayerProviderException($"{context}: {exception.Message}", exception);
        }
    }
}

/// <summary>Strict UTF-8 decoding shared by the payload decoders (Swift's failable <c>String(data:encoding:)</c>).</summary>
internal static class PrayerUtf8
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <exception cref="DecoderFallbackException">The bytes are not valid UTF-8.</exception>
    public static string Decode(byte[] data) => Strict.GetString(data);
}

/// <summary>
/// Builds <see cref="RawDailyPrayerTimes"/> from the provider's civil wall-clock times,
/// converting them through the location's time zone exactly once.
/// </summary>
internal static class PrayerScheduleBuilder
{
    public static RawDailyPrayerTimes FromLocal(
        string dateKey,
        string locationLabel,
        PrayerScheduleSource source,
        TimeZoneInfo timeZone,
        DateTime fajr,
        DateTime sunrise,
        DateTime dhuhr,
        DateTime asr,
        DateTime maghrib,
        DateTime isha) =>
        new(
            dateKey,
            locationLabel,
            source,
            PrayerTime.ToUtc(fajr, timeZone),
            PrayerTime.ToUtc(sunrise, timeZone),
            PrayerTime.ToUtc(dhuhr, timeZone),
            PrayerTime.ToUtc(asr, timeZone),
            PrayerTime.ToUtc(maghrib, timeZone),
            PrayerTime.ToUtc(isha, timeZone));
}
