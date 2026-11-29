namespace Sukun.Core.Integrations;

/// <summary>
/// Calendar-specific refinements layered on top of the single deterministic
/// <see cref="CalendarEventClassifier"/> owned by the coach module. The shared classifier owns the
/// title/attendee/duration heuristics; this layer adds the integration signals that only the calendar
/// providers can see: <c>TRANSP:TRANSPARENT</c>, <c>VALUE=DATE</c> all-day blocks, short blocks, and
/// the "single-attendee busy block" focus-block rule from the macOS EventKit bridge.
/// </summary>
public static class CalendarClassificationRules
{
    /// <summary>A busy, single-attendee block of at least this length is treated as a focus block.</summary>
    public static TimeSpan SingleAttendeeFocusBlockThreshold { get; } = TimeSpan.FromMinutes(45);

    /// <summary>Busy events shorter than this are treated as light load regardless of wording.</summary>
    public static TimeSpan ShortEventThreshold { get; } = TimeSpan.FromMinutes(20);

    /// <summary>
    /// Classifies a calendar event and scores its cognitive load.
    /// </summary>
    /// <param name="title">Event summary.</param>
    /// <param name="attendeeCount">Headcount including the organizer (0 when unknown).</param>
    /// <param name="duration">Wall-clock block length.</param>
    /// <param name="isTransparent">True for <c>TRANSP:TRANSPARENT</c> / <c>showAs:free</c> blocks.</param>
    /// <param name="isAllDay">True for <c>VALUE=DATE</c> all-day events.</param>
    public static (EventClassification Classification, EventLoad Load) Classify(
        string? title,
        int attendeeCount,
        TimeSpan duration,
        bool isTransparent = false,
        bool isAllDay = false)
    {
        if (isTransparent)
        {
            return (EventClassification.PersonalOrAway, EventLoad.Light);
        }

        var minutes = duration > TimeSpan.Zero ? (int)Math.Round(duration.TotalMinutes) : 0;
        var result = CalendarEventClassifier.Classify(title, Math.Max(0, attendeeCount), minutes);
        var classification = result.Classification;
        var load = result.Load;

        if (isAllDay)
        {
            return (classification, EventLoad.Light);
        }

        if (classification == EventClassification.Meeting && attendeeCount <= 1)
        {
            var normalized = CalendarEventClassifier.Normalize(title);
            if (duration >= SingleAttendeeFocusBlockThreshold || ContainsWholePhrase(normalized, "block"))
            {
                classification = EventClassification.FocusBlock;
            }
        }

        if (duration > TimeSpan.Zero && duration < ShortEventThreshold)
        {
            load = EventLoad.Light;
        }

        return (classification, load);
    }

    /// <summary>Returns the higher of two loads (HighFocus &gt; Standard &gt; Light).</summary>
    public static EventLoad MaxLoad(EventLoad left, EventLoad right) =>
        LoadRank(left) >= LoadRank(right) ? left : right;

    /// <summary>Numeric rank used to roll several events up into one load value.</summary>
    public static int LoadRank(EventLoad load) => load switch
    {
        EventLoad.HighFocus => 2,
        EventLoad.Standard => 1,
        _ => 0,
    };

    private static bool ContainsWholePhrase(string normalizedText, string phrase)
    {
        if (normalizedText.Length == 0) return false;
        return $" {normalizedText} ".Contains($" {phrase} ", StringComparison.Ordinal);
    }
}

/// <summary>
/// Immutable snapshot of the calendar for one point in time: the busy blocks happening now, the busy
/// blocks starting within the horizon, every merged event, and rolled-up cognitive load.
/// </summary>
public sealed record CalendarAggregate
{
    /// <summary>Busy, non-all-day events that contain <see cref="GeneratedAtUtc"/>.</summary>
    public IReadOnlyList<CalendarEventSummary> Active { get; init; } = Array.Empty<CalendarEventSummary>();

    /// <summary>Busy, non-all-day events starting within the upcoming horizon, sorted by start.</summary>
    public IReadOnlyList<CalendarEventSummary> Upcoming { get; init; } = Array.Empty<CalendarEventSummary>();

    /// <summary>Every merged event (including all-day and transparent blocks), sorted by start.</summary>
    public IReadOnlyList<CalendarEventSummary> All { get; init; } = Array.Empty<CalendarEventSummary>();

    /// <summary>Maximum load across <see cref="Active"/> (Standard when nothing is active).</summary>
    public EventLoad ActiveLoad { get; init; } = EventLoad.Standard;

    /// <summary>Maximum load across <see cref="Upcoming"/> (Standard when nothing is upcoming).</summary>
    public EventLoad UpcomingMaxLoad { get; init; } = EventLoad.Standard;

    /// <summary>Instant this snapshot was produced.</summary>
    public DateTime GeneratedAtUtc { get; init; }

    /// <summary>Non-fatal issues (feed failures, missing sign-in) suitable for a settings screen.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    /// <summary>True when a busy event is happening right now.</summary>
    public bool IsInMeeting => Active.Count > 0;

    /// <summary>The next busy event, or null.</summary>
    public CalendarEventSummary? NextEvent => Upcoming.Count > 0 ? Upcoming[0] : null;

    /// <summary>Minutes until the next busy event (0 when one is active, null when none is upcoming).</summary>
    public int? MinutesUntilNextEvent
    {
        get
        {
            if (Active.Count > 0) return 0;
            if (Upcoming.Count == 0) return null;
            var delta = Upcoming[0].StartDate - GeneratedAtUtc;
            return delta <= TimeSpan.Zero ? 0 : (int)Math.Ceiling(delta.TotalMinutes);
        }
    }

    /// <summary>An empty snapshot for the given instant.</summary>
    public static CalendarAggregate Empty(DateTime nowUtc) => new()
    {
        GeneratedAtUtc = NormalizeUtc(nowUtc),
    };

    internal static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}

/// <summary>
/// Merges ICS-subscription events and Microsoft Graph events into the active/upcoming lists the
/// deterministic context engine consumes. Duplicates are collapsed by UID + start (and, across
/// sources, by normalized title + minute-rounded block), with Graph preferred as the richer source.
/// All results are immutable and safe to hand to a UI timer thread.
/// </summary>
public sealed class CalendarAggregator : IDisposable
{
    private readonly IcsCalendarProvider _icsProvider;
    private readonly MicrosoftGraphService _graphService;
    private readonly MicrosoftGraphAuth? _graphAuth;
    private readonly bool _ownsIcsProvider;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private bool _disposed;

    /// <summary>
    /// Creates the aggregator. Unsupplied collaborators are created with their default configuration.
    /// </summary>
    /// <param name="icsProvider">ICS subscription bridge; defaults to a provider over the standard cache directory.</param>
    /// <param name="graphService">Graph client; defaults to a client over the shared HttpClient.</param>
    /// <param name="graphAuth">OAuth service used when Microsoft 365 is enabled; null disables Graph fetching.</param>
    public CalendarAggregator(
        IcsCalendarProvider? icsProvider = null,
        MicrosoftGraphService? graphService = null,
        MicrosoftGraphAuth? graphAuth = null)
    {
        _icsProvider = icsProvider ?? new IcsCalendarProvider();
        _graphService = graphService ?? new MicrosoftGraphService();
        _graphAuth = graphAuth;
        _ownsIcsProvider = icsProvider is null;
    }

    /// <summary>How far ahead upcoming events are collected (default 6 hours).</summary>
    public TimeSpan UpcomingHorizon { get; init; } = TimeSpan.FromHours(6);

    /// <summary>How far back the fetch window reaches so still-active long events are included.</summary>
    public TimeSpan ActiveLookback { get; init; } = TimeSpan.FromHours(4);

    /// <summary>
    /// Refreshes every configured source and returns a merged snapshot. Failures are recorded in
    /// <see cref="CalendarAggregate.Warnings"/> instead of throwing, so one broken feed never hides the
    /// rest of the calendar. Cancellation is honoured and nothing blocks the calling thread.
    /// </summary>
    public async Task<CalendarAggregate> RefreshAsync(
        IntegrationPreferences integrations,
        ErgonomicPreferences preferences,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(integrations);
        ArgumentNullException.ThrowIfNull(preferences);
        ThrowIfDisposed();

        var now = CalendarAggregate.NormalizeUtc(nowUtc);
        var from = now - ActiveLookback;
        var to = now + UpcomingHorizon + TimeSpan.FromHours(1);
        var warnings = new List<string>();
        IReadOnlyList<CalendarEventSummary> icsEvents = Array.Empty<CalendarEventSummary>();
        IReadOnlyList<CalendarEventSummary> graphEvents = Array.Empty<CalendarEventSummary>();

        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            integrations.Normalize();

            if (integrations.EnabledSubscriptions.Any())
            {
                icsEvents = await _icsProvider.FetchAllAsync(integrations, from, to, cancellationToken)
                    .ConfigureAwait(false);

                foreach (var subscription in integrations.EnabledSubscriptions)
                {
                    if (!string.IsNullOrWhiteSpace(subscription.LastError))
                    {
                        warnings.Add($"{subscription.DisplayName}: {subscription.LastError}");
                    }
                }
            }

            if (preferences.UseMicrosoft365)
            {
                graphEvents = await FetchGraphEventsAsync(integrations, preferences, from, to, warnings, cancellationToken)
                    .ConfigureAwait(false);
            }

            return Build(Merge(icsEvents, graphEvents), now, UpcomingHorizon, warnings);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    /// <summary>
    /// Collapses duplicate events across sources. The primary identity is the provider UID plus the
    /// occurrence start; a secondary cross-source pass catches the same event published under different
    /// ids (for example an Outlook meeting also exposed through a published ICS feed).
    /// </summary>
    public static IReadOnlyList<CalendarEventSummary> Merge(params IEnumerable<CalendarEventSummary>[] sources)
    {
        if (sources is null || sources.Length == 0) return Array.Empty<CalendarEventSummary>();

        var byIdentity = new Dictionary<string, CalendarEventSummary>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            if (source is null) continue;
            foreach (var item in source)
            {
                if (item is null) continue;
                var key = DedupeKey(item);
                byIdentity[key] = byIdentity.TryGetValue(key, out var existing)
                    ? Prefer(existing, item)
                    : item;
            }
        }

        var ordered = byIdentity.Values
            .OrderBy(static item => item.StartDate)
            .ThenBy(static item => item.EndDate)
            .ThenBy(static item => item.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var result = new List<CalendarEventSummary>(ordered.Count);
        var looseIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in ordered)
        {
            var looseKey = LooseDedupeKey(item);
            if (looseIndex.TryGetValue(looseKey, out var index) && result[index].Source != item.Source)
            {
                result[index] = Prefer(result[index], item);
                continue;
            }

            looseIndex[looseKey] = result.Count;
            result.Add(item);
        }

        return result;
    }

    /// <summary>
    /// Produces the active/upcoming snapshot from already-merged events. Never returns mutable state.
    /// </summary>
    public static CalendarAggregate Build(
        IEnumerable<CalendarEventSummary> events,
        DateTime nowUtc,
        TimeSpan upcomingHorizon,
        IReadOnlyList<string>? warnings = null)
    {
        var now = CalendarAggregate.NormalizeUtc(nowUtc);
        var horizon = upcomingHorizon > TimeSpan.Zero ? upcomingHorizon : TimeSpan.Zero;
        var all = (events ?? Array.Empty<CalendarEventSummary>())
            .Where(static item => item is not null)
            .OrderBy(static item => item.StartDate)
            .ThenBy(static item => item.EndDate)
            .ToArray();

        var active = all
            .Where(item => item.IsBusy && !item.IsAllDay && item.IsActiveAt(now))
            .ToArray();
        var upcoming = all
            .Where(item => item.IsBusy && !item.IsAllDay && item.StartDate > now && item.StartDate <= now + horizon)
            .ToArray();

        var activeLoad = active.Length == 0 ? EventLoad.Standard : active.Max(static item => item.Load);
        var upcomingLoad = upcoming.Length == 0 ? EventLoad.Standard : upcoming.Max(static item => item.Load);

        return new CalendarAggregate
        {
            Active = active,
            Upcoming = upcoming,
            All = all,
            ActiveLoad = activeLoad,
            UpcomingMaxLoad = upcomingLoad,
            GeneratedAtUtc = now,
            Warnings = warnings ?? Array.Empty<string>(),
        };
    }

    /// <summary>Stable primary dedupe key: provider identity + occurrence start.</summary>
    public static string DedupeKey(CalendarEventSummary item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var id = item.Id ?? string.Empty;

        if (id.StartsWith("ics:", StringComparison.Ordinal))
        {
            // Format: ics:{uidHash}:{start}. The hash keeps raw UIDs (often email addresses) out of ids.
            var parts = id.Split(':');
            if (parts.Length == 3) return $"ics:{parts[1]}:{parts[2]}";
        }

        if (id.StartsWith("m365:", StringComparison.Ordinal))
        {
            return $"m365:{id[5..]}:{item.StartDate.Ticks}";
        }

        return $"id:{id}:{item.StartDate.Ticks}";
    }

    private async Task<IReadOnlyList<CalendarEventSummary>> FetchGraphEventsAsync(
        IntegrationPreferences integrations,
        ErgonomicPreferences preferences,
        DateTime from,
        DateTime to,
        List<string> warnings,
        CancellationToken cancellationToken)
    {
        if (_graphAuth is null)
        {
            warnings.Add("Microsoft 365 is enabled but no sign-in service is configured.");
            return Array.Empty<CalendarEventSummary>();
        }

        string? accessToken;
        try
        {
            accessToken = await _graphAuth
                .ValidAccessTokenAsync(preferences.MsClientId, preferences.MsTenantId, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (MicrosoftAuthException error)
        {
            integrations.MicrosoftGraph.MarkSyncFailed(error.Message);
            warnings.Add($"Microsoft 365 sign-in: {error.Message}");
            return Array.Empty<CalendarEventSummary>();
        }

        if (string.IsNullOrEmpty(accessToken))
        {
            warnings.Add("Microsoft 365 is enabled but not signed in.");
            return Array.Empty<CalendarEventSummary>();
        }

        try
        {
            var events = await _graphService
                .FetchCalendarViewAsync(accessToken, from, to, cancellationToken)
                .ConfigureAwait(false);
            integrations.MicrosoftGraph.MarkSynced(DateTime.UtcNow);
            return events;
        }
        catch (MicrosoftGraphException error)
        {
            integrations.MicrosoftGraph.MarkSyncFailed(error.Message);
            warnings.Add($"Microsoft 365 calendar: {error.Message}");
            return Array.Empty<CalendarEventSummary>();
        }
    }

    private static CalendarEventSummary Prefer(CalendarEventSummary left, CalendarEventSummary right)
    {
        var primary = SourceRank(left.Source) <= SourceRank(right.Source) ? left : right;
        var secondary = ReferenceEquals(primary, left) ? right : left;

        return primary with
        {
            Title = string.IsNullOrWhiteSpace(primary.Title) ? secondary.Title : primary.Title,
            IsBusy = primary.IsBusy || secondary.IsBusy,
            Load = CalendarClassificationRules.MaxLoad(primary.Load, secondary.Load),
        };
    }

    private static int SourceRank(CalendarSource source) => source switch
    {
        CalendarSource.MicrosoftOutlook => 0,
        CalendarSource.GoogleCalendar => 1,
        CalendarSource.IcsSubscription => 2,
        _ => 3,
    };

    private static string LooseDedupeKey(CalendarEventSummary item)
    {
        var title = CalendarEventClassifier.Normalize(item.Title);
        var start = RoundToMinute(item.StartDate);
        var end = RoundToMinute(item.EndDate);
        return $"{title}|{start}|{end}";
    }

    private static long RoundToMinute(DateTime value)
    {
        var utc = CalendarAggregate.NormalizeUtc(value);
        return utc.Ticks - utc.Ticks % TimeSpan.TicksPerMinute;
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _refreshGate.Dispose();
        if (_ownsIcsProvider) _icsProvider.Dispose();
    }
}
