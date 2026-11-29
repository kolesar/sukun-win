using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sukun.Core.Integrations;

/// <summary>The signed-in Microsoft 365 user profile (<c>/me</c>).</summary>
public sealed record M365UserProfile(string DisplayName, string? Mail, string? UserPrincipalName);

/// <summary>Classification of a Microsoft Graph failure, suitable for retry/refresh decisions.</summary>
public enum MicrosoftGraphErrorKind
{
    /// <summary>The access token is missing, expired or lacks consent (401/403).</summary>
    Unauthorized,
    /// <summary>The requested resource does not exist (404).</summary>
    NotFound,
    /// <summary>Graph throttled the request (429).</summary>
    Throttled,
    /// <summary>Graph returned a transient server error (5xx).</summary>
    ServerError,
    /// <summary>The request never produced an HTTP response (DNS, TLS, timeout).</summary>
    Network,
    /// <summary>Graph returned a body Sukun could not decode.</summary>
    InvalidPayload,
    /// <summary>Any other non-success status.</summary>
    Unknown,
}

/// <summary>A Microsoft Graph call failure. Never carries the bearer token or other secrets.</summary>
public sealed class MicrosoftGraphException : Exception
{
    /// <summary>HTTP status code, or -1 for network failures.</summary>
    public int StatusCode { get; }

    /// <summary>Coarse failure kind.</summary>
    public MicrosoftGraphErrorKind Kind { get; }

    /// <summary>Throttle hint from the <c>Retry-After</c> header, when present.</summary>
    public TimeSpan? RetryAfter { get; }

    public MicrosoftGraphException(
        MicrosoftGraphErrorKind kind,
        int statusCode,
        string message,
        TimeSpan? retryAfter = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
        StatusCode = statusCode;
        RetryAfter = retryAfter;
    }

    /// <summary>True when re-authenticating (or refreshing the token) is the right recovery.</summary>
    public bool IsAuthenticationFailure => StatusCode is 401 or 403;
}

/// <summary>The outcome of a calendarView fetch, including cache/conditional-GET metadata.</summary>
public sealed record CalendarViewResult(
    IReadOnlyList<CalendarEventSummary> Events,
    string? ETag,
    bool NotModified,
    bool FromCache,
    DateTime FetchedAtUtc);

/// <summary>
/// Microsoft Graph calendar + Teams presence client (port of Swift's <c>MicrosoftGraphService</c>).
/// Adds what a timer-driven Windows app needs: <c>@odata.nextLink</c> paging, retry with exponential
/// backoff honouring <c>Retry-After</c>, ETag-conditional caching and thread-safe, immutable results.
/// All returned date values are absolute <see cref="DateTimeKind.Utc"/> instants.
/// </summary>
public sealed class MicrosoftGraphService
{
    /// <summary>Public Microsoft Graph (global cloud) v1.0 base URL.</summary>
    public const string DefaultBaseUrl = "https://graph.microsoft.com/v1.0";

    /// <summary>Maximum number of pages followed for a single calendarView request.</summary>
    public const int MaxCalendarPages = 10;

    /// <summary>Safety cap on events decoded from one calendarView request.</summary>
    public const int MaxCalendarEvents = 1000;

    private const string EventSelect =
        "id,subject,start,end,isAllDay,showAs,isCancelled,attendees,organizer";

    private const string DefaultEventTitle = "Outlook Meeting";
    private const string ErrorDomain = "MicrosoftGraphService";
    private const int MaxErrorBodyLength = 2048;

    private readonly HttpClient _httpClient;
    private readonly object _cacheGate = new();
    private readonly Dictionary<string, CalendarCacheEntry> _calendarCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PresenceCacheEntry> _presenceCache = new(StringComparer.Ordinal);

    /// <summary>
    /// Creates the service. Pass a custom <see cref="HttpClient"/> only for tests; the shared Sukun
    /// client is used by default.
    /// </summary>
    public MicrosoftGraphService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? IntegrationsHttpClient.Shared;
    }

    /// <summary>Number of retries after the first attempt for throttled/transient failures (default 3).</summary>
    public int MaxRetryAttempts { get; init; } = 3;

    /// <summary>
    /// Graph base URL. Defaults to the global cloud; override for national clouds
    /// (for example <c>https://graph.microsoft.us/v1.0</c>) or for tests.
    /// </summary>
    public string GraphBaseUrl { get; init; } = DefaultBaseUrl;

    /// <summary>Per-attempt timeout (default 20 seconds); the caller's token still wins.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>How long a calendarView response is served from memory before revalidating (default 60s).</summary>
    public TimeSpan CalendarCacheTtl { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>How long presence is served from memory before re-fetching (default 30s).</summary>
    public TimeSpan PresenceCacheTtl { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Fetches the signed-in user's profile.</summary>
    public async Task<M365UserProfile> FetchProfileAsync(string accessToken, CancellationToken cancellationToken = default)
    {
        var url = new Uri($"{GraphBaseUrl}/me?$select=displayName,mail,userPrincipalName");
        var response = await SendWithRetryAsync(url, accessToken, null, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, "MicrosoftGraphService.Me");

        try
        {
            var profile = JsonSerializer.Deserialize<M365UserProfile>(response.Body, SukunJson.Options);
            if (profile is null || string.IsNullOrWhiteSpace(profile.DisplayName))
            {
                throw new MicrosoftGraphException(
                    MicrosoftGraphErrorKind.InvalidPayload,
                    response.StatusCode,
                    "Microsoft Graph returned an empty user profile.");
            }

            return profile;
        }
        catch (JsonException ex)
        {
            throw new MicrosoftGraphException(
                MicrosoftGraphErrorKind.InvalidPayload,
                response.StatusCode,
                "Microsoft Graph returned a malformed user profile.",
                innerException: ex);
        }
    }

    /// <summary>
    /// Fetches live Teams presence. Results are cached for <see cref="PresenceCacheTtl"/> per access token
    /// so a UI timer can poll cheaply.
    /// </summary>
    public async Task<TeamsPresenceSnapshot> FetchTeamsPresenceAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = TokenFingerprint(accessToken);
        lock (_cacheGate)
        {
            if (_presenceCache.TryGetValue(cacheKey, out var cached) &&
                DateTime.UtcNow - cached.FetchedAtUtc < PresenceCacheTtl)
            {
                return cached.Snapshot;
            }
        }

        var url = new Uri($"{GraphBaseUrl}/me/presence");
        var response = await SendWithRetryAsync(url, accessToken, null, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(response, ErrorDomain);

        var snapshot = DecodePresence(response.Body, DateTime.UtcNow);
        lock (_cacheGate)
        {
            _presenceCache[cacheKey] = new PresenceCacheEntry(snapshot);
        }

        return snapshot;
    }

    /// <summary>
    /// Fetches the calendar view between two UTC instants (Graph returns single instances, expanded from
    /// recurring series). Follows <c>@odata.nextLink</c> paging and returns classified summaries.
    /// </summary>
    public async Task<IReadOnlyList<CalendarEventSummary>> FetchCalendarViewAsync(
        string accessToken,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        var result = await FetchCalendarViewResultAsync(accessToken, fromUtc, toUtc, useCache: true, cancellationToken)
            .ConfigureAwait(false);
        return result.Events;
    }

    /// <summary>
    /// Fetches the calendar view with ETag-conditional caching. A <c>304 Not Modified</c> answer returns
    /// the previously decoded events with <see cref="CalendarViewResult.NotModified"/> set.
    /// </summary>
    public async Task<CalendarViewResult> FetchCalendarViewResultAsync(
        string accessToken,
        DateTime fromUtc,
        DateTime toUtc,
        bool useCache = true,
        CancellationToken cancellationToken = default)
    {
        if (toUtc <= fromUtc)
        {
            return new CalendarViewResult(Array.Empty<CalendarEventSummary>(), null, false, false, DateTime.UtcNow);
        }

        var normalizedFrom = NormalizeUtc(fromUtc);
        var normalizedTo = NormalizeUtc(toUtc);
        var cacheKey = $"{TokenFingerprint(accessToken)}|{normalizedFrom.Ticks}|{normalizedTo.Ticks}";

        CalendarCacheEntry? cached = null;
        if (useCache)
        {
            lock (_cacheGate)
            {
                _calendarCache.TryGetValue(cacheKey, out cached);
            }

            if (cached is not null && DateTime.UtcNow - cached.FetchedAtUtc <= CalendarCacheTtl)
            {
                return new CalendarViewResult(cached.Events, cached.ETag, false, true, cached.FetchedAtUtc);
            }
        }

        var firstUri = BuildCalendarViewUri(normalizedFrom, normalizedTo);
        var events = new List<CalendarEventSummary>();
        string? etag = null;
        Uri? nextUri = firstUri;
        var pageCount = 0;
        var firstPage = true;

        while (nextUri is not null && pageCount < MaxCalendarPages && events.Count < MaxCalendarEvents)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Prefer"] = "outlook.timezone=\"UTC\"",
            };
            if (firstPage && cached?.ETag is { Length: > 0 } cachedEtag)
            {
                headers["If-None-Match"] = cachedEtag;
            }

            var response = await SendWithRetryAsync(nextUri, accessToken, headers, cancellationToken)
                .ConfigureAwait(false);

            if (firstPage && response.IsNotModified)
            {
                if (cached is null)
                {
                    throw new MicrosoftGraphException(
                        MicrosoftGraphErrorKind.Unknown,
                        304,
                        "Microsoft Graph reported the calendar was unchanged but no cached copy exists.");
                }

                var refreshed = cached with { FetchedAtUtc = DateTime.UtcNow };
                lock (_cacheGate)
                {
                    _calendarCache[cacheKey] = refreshed;
                }

                return new CalendarViewResult(refreshed.Events, refreshed.ETag, true, true, refreshed.FetchedAtUtc);
            }

            EnsureSuccess(response, ErrorDomain);
            if (firstPage) etag = response.ETag;

            var page = DecodeCalendarPage(response.Body);
            events.AddRange(page.Events);
            nextUri = page.NextLink is { Length: > 0 } link && Uri.TryCreate(link, UriKind.Absolute, out var parsed)
                ? parsed
                : null;

            firstPage = false;
            pageCount++;
        }

        var distinct = events
            .GroupBy(static item => item.Id, StringComparer.Ordinal)
            .Select(static group => group.First())
            .OrderBy(static item => item.StartDate)
            .ToArray();

        var entry = new CalendarCacheEntry(distinct, etag, DateTime.UtcNow);
        if (useCache)
        {
            lock (_cacheGate)
            {
                if (_calendarCache.Count > 32) _calendarCache.Clear();
                _calendarCache[cacheKey] = entry;
            }
        }

        return new CalendarViewResult(distinct, etag, false, false, entry.FetchedAtUtc);
    }

    /// <summary>Drops every cached calendar and presence response.</summary>
    public void InvalidateCache()
    {
        lock (_cacheGate)
        {
            _calendarCache.Clear();
            _presenceCache.Clear();
        }
    }

    /// <summary>Decodes one calendarView page (kept public for parity with the macOS decoder tests).</summary>
    public static IReadOnlyList<CalendarEventSummary> DecodeCalendarEvents(string json) =>
        DecodeCalendarPage(json).Events;

    /// <summary>Decodes a Graph presence payload; missing fields fall back to the Swift defaults.</summary>
    public static TeamsPresenceSnapshot DecodePresence(string json, DateTime? fetchedAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new MicrosoftGraphException(
                MicrosoftGraphErrorKind.InvalidPayload,
                -1,
                "Microsoft Graph returned an empty presence response.");
        }

        try
        {
            var dto = JsonSerializer.Deserialize<PresenceDto>(json, SukunJson.Options);
            return new TeamsPresenceSnapshot(
                dto?.Availability is { Length: > 0 } availability ? availability : "AvailabilityUnknown",
                dto?.Activity is { Length: > 0 } activity ? activity : "ActivityUnknown",
                NormalizeUtc(fetchedAtUtc ?? DateTime.UtcNow));
        }
        catch (JsonException ex)
        {
            throw new MicrosoftGraphException(
                MicrosoftGraphErrorKind.InvalidPayload,
                -1,
                "Microsoft Graph returned a malformed presence response.",
                innerException: ex);
        }
    }

    private static CalendarPage DecodeCalendarPage(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new MicrosoftGraphException(
                MicrosoftGraphErrorKind.InvalidPayload,
                -1,
                "Microsoft Graph returned an empty calendar response.");
        }

        EventPageDto? page;
        try
        {
            page = JsonSerializer.Deserialize<EventPageDto>(json, SukunJson.Options);
        }
        catch (JsonException ex)
        {
            throw new MicrosoftGraphException(
                MicrosoftGraphErrorKind.InvalidPayload,
                -1,
                "Microsoft Graph returned a malformed calendar response.",
                innerException: ex);
        }

        var events = new List<CalendarEventSummary>();
        if (page?.Value is { Count: > 0 } items)
        {
            foreach (var item in items)
            {
                var mapped = MapEvent(item);
                if (mapped is not null) events.Add(mapped);
            }
        }

        return new CalendarPage(events, page?.NextLink);
    }

    private static CalendarEventSummary? MapEvent(EventDto item)
    {
        if (item.IsCancelled == true) return null;

        var showAs = (item.ShowAs ?? "busy").Trim().ToLowerInvariant();
        if (showAs == "free") return null;

        var parser = SharedIso8601Parser.Shared;
        if (!parser.TryParseFlexibleTimestamp(item.Start?.DateTime, assumeUtcWhenZoneOmitted: true, out var startDate) ||
            !parser.TryParseFlexibleTimestamp(item.End?.DateTime, assumeUtcWhenZoneOmitted: true, out var endDate))
        {
            return null;
        }

        if (endDate < startDate) endDate = startDate;
        var isAllDay = item.IsAllDay ?? false;
        var title = string.IsNullOrWhiteSpace(item.Subject) ? DefaultEventTitle : item.Subject.Trim();
        var duration = endDate - startDate;
        var attendeeCount = CountAttendees(item);

        var (classification, load) = CalendarClassificationRules.Classify(
            title,
            attendeeCount,
            duration,
            isTransparent: false,
            isAllDay: isAllDay);

        // Graph marks out-of-office blocks with showAs=oof: busy, but personal rather than a meeting.
        if (showAs == "oof")
        {
            classification = EventClassification.PersonalOrAway;
            load = EventLoad.Light;
        }

        return new CalendarEventSummary
        {
            Id = $"m365:{item.Id}",
            Title = title,
            StartDate = startDate,
            EndDate = endDate,
            IsAllDay = isAllDay,
            IsBusy = true,
            Source = CalendarSource.MicrosoftOutlook,
            Classification = classification,
            Load = load,
        };
    }

    private static int CountAttendees(EventDto item)
    {
        var invitees = item.Attendees?.Count ?? 0;
        if (invitees == 0) return 0;

        // The organizer is not part of Graph's attendees array; +1 restores the real headcount so a
        // single invitee is correctly recognized as a two-person meeting.
        return invitees + 1;
    }

    private Uri BuildCalendarViewUri(DateTime fromUtc, DateTime toUtc)
    {
        var parser = SharedIso8601Parser.Shared;
        var query =
            $"startDateTime={Uri.EscapeDataString(parser.FormatInternetDateTime(fromUtc))}" +
            $"&endDateTime={Uri.EscapeDataString(parser.FormatInternetDateTime(toUtc))}" +
            $"&$select={Uri.EscapeDataString(EventSelect)}" +
            "&$top=30";
        return new Uri($"{GraphBaseUrl}/me/calendarView?{query}");
    }

    private async Task<AuthorizedHttpResult> SendWithRetryAsync(
        Uri url,
        string accessToken,
        IReadOnlyDictionary<string, string>? extraHeaders,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);

        TimeSpan? retryAfter = null;
        Exception? lastNetworkError = null;

        for (var attempt = 0; attempt <= MaxRetryAttempts; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(ComputeDelay(attempt, retryAfter), cancellationToken).ConfigureAwait(false);
            }

            retryAfter = null;
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (extraHeaders is not null)
            {
                foreach (var header in extraHeaders)
                {
                    request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(RequestTimeout);

            try
            {
                var result = await AuthorizedHttpClient
                    .SendRawAsync(request, accessToken, _httpClient, timeoutSource.Token)
                    .ConfigureAwait(false);

                if (IsRetryable(result.StatusCode) && attempt < MaxRetryAttempts)
                {
                    retryAfter = result.RetryAfter;
                    continue;
                }

                return result;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastNetworkError = new TimeoutException($"Microsoft Graph did not respond within {RequestTimeout.TotalSeconds:0} seconds.");
            }
            catch (HttpRequestException ex)
            {
                lastNetworkError = ex;
            }
        }

        throw new MicrosoftGraphException(
            MicrosoftGraphErrorKind.Network,
            -1,
            $"Microsoft Graph could not be reached: {lastNetworkError?.Message ?? "unknown network error"}",
            innerException: lastNetworkError);
    }

    private static TimeSpan ComputeDelay(int attempt, TimeSpan? retryAfter)
    {
        var delay = retryAfter ?? TimeSpan.FromSeconds(Math.Pow(2, Math.Min(attempt, 5)));
        if (delay < TimeSpan.Zero) delay = TimeSpan.Zero;
        if (delay > TimeSpan.FromSeconds(30)) delay = TimeSpan.FromSeconds(30);
        return delay + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 250));
    }

    private static bool IsRetryable(int statusCode) =>
        statusCode is 429 or 500 or 502 or 503 or 504;

    private static void EnsureSuccess(AuthorizedHttpResult response, string domain)
    {
        if (response.IsSuccess) return;

        var body = response.Body.Length > MaxErrorBodyLength
            ? response.Body[..MaxErrorBodyLength] + "…"
            : response.Body;
        var kind = response.StatusCode switch
        {
            401 or 403 => MicrosoftGraphErrorKind.Unauthorized,
            404 => MicrosoftGraphErrorKind.NotFound,
            429 => MicrosoftGraphErrorKind.Throttled,
            >= 500 => MicrosoftGraphErrorKind.ServerError,
            _ => MicrosoftGraphErrorKind.Unknown,
        };

        throw new MicrosoftGraphException(
            kind,
            response.StatusCode,
            $"{domain} API error ({response.StatusCode}): {body}",
            response.RetryAfter);
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };

    private static string TokenFingerprint(string accessToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(accessToken ?? string.Empty));
        return Convert.ToHexString(hash, 0, 8);
    }

    private sealed record CalendarCacheEntry(IReadOnlyList<CalendarEventSummary> Events, string? ETag, DateTime FetchedAtUtc);

    private sealed record PresenceCacheEntry(TeamsPresenceSnapshot Snapshot)
    {
        public DateTime FetchedAtUtc { get; init; } = Snapshot.FetchedAt;
    }

    private sealed record CalendarPage(IReadOnlyList<CalendarEventSummary> Events, string? NextLink);

    // MARK: - Graph DTOs

    private sealed class DateTimeZoneDto
    {
        [JsonPropertyName("dateTime")]
        public string? DateTime { get; init; }

        [JsonPropertyName("timeZone")]
        public string? TimeZone { get; init; }
    }

    private sealed class EmailAddressDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; init; }

        [JsonPropertyName("address")]
        public string? Address { get; init; }
    }

    private sealed class AttendeeDto
    {
        [JsonPropertyName("emailAddress")]
        public EmailAddressDto? EmailAddress { get; init; }

        [JsonPropertyName("type")]
        public string? Type { get; init; }
    }

    private sealed class EventDto
    {
        [JsonPropertyName("id")]
        public string Id { get; init; } = string.Empty;

        [JsonPropertyName("subject")]
        public string? Subject { get; init; }

        [JsonPropertyName("start")]
        public DateTimeZoneDto? Start { get; init; }

        [JsonPropertyName("end")]
        public DateTimeZoneDto? End { get; init; }

        [JsonPropertyName("isAllDay")]
        public bool? IsAllDay { get; init; }

        [JsonPropertyName("showAs")]
        public string? ShowAs { get; init; }

        [JsonPropertyName("isCancelled")]
        public bool? IsCancelled { get; init; }

        [JsonPropertyName("attendees")]
        public List<AttendeeDto>? Attendees { get; init; }

        [JsonPropertyName("organizer")]
        public AttendeeDto? Organizer { get; init; }
    }

    private sealed class EventPageDto
    {
        [JsonPropertyName("value")]
        public List<EventDto>? Value { get; init; }

        [JsonPropertyName("@odata.nextLink")]
        public string? NextLink { get; init; }

        [JsonPropertyName("@odata.deltaLink")]
        public string? DeltaLink { get; init; }
    }

    private sealed class PresenceDto
    {
        [JsonPropertyName("availability")]
        public string? Availability { get; init; }

        [JsonPropertyName("activity")]
        public string? Activity { get; init; }
    }
}
