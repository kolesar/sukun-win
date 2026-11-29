using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sukun.Core.Integrations;

// MARK: - RFC 5545 model

/// <summary>RFC 5545 recurrence frequencies supported by the Sukun expander.</summary>
public enum IcsFrequency
{
    /// <summary>Every N seconds.</summary>
    Secondly,
    /// <summary>Every N minutes.</summary>
    Minutely,
    /// <summary>Every N hours.</summary>
    Hourly,
    /// <summary>Every N days.</summary>
    Daily,
    /// <summary>Every N weeks (week starts on <see cref="IcsRecurrenceRule.WeekStart"/>).</summary>
    Weekly,
    /// <summary>Every N months.</summary>
    Monthly,
    /// <summary>Every N years.</summary>
    Yearly,
}

/// <summary>A <c>BYDAY</c> entry: an optional ordinal (for example -1 for "last") and a weekday.</summary>
public readonly record struct IcsByDay(int? Ordinal, DayOfWeek Day);

/// <summary>
/// The subset of an RFC 5545 <c>RRULE</c> that Sukun understands: FREQ, INTERVAL, COUNT, UNTIL, BYDAY
/// (including ordinals), BYMONTHDAY (including negatives), BYMONTH, BYSETPOS and WKST.
/// </summary>
public sealed record IcsRecurrenceRule
{
    /// <summary>Base frequency.</summary>
    public IcsFrequency Frequency { get; init; } = IcsFrequency.Daily;

    /// <summary>Period multiplier (1 = every period).</summary>
    public int Interval { get; init; } = 1;

    /// <summary>Maximum number of occurrences, when the rule is bounded by count.</summary>
    public int? Count { get; init; }

    /// <summary>Inclusive last occurrence instant, when the rule is bounded by date.</summary>
    public IcsTemporal? Until { get; init; }

    /// <summary>Weekday selectors (with optional ordinals for MONTHLY/YEARLY rules).</summary>
    public IReadOnlyList<IcsByDay> ByDay { get; init; } = Array.Empty<IcsByDay>();

    /// <summary>Month-day selectors; negative values count back from the end of the month.</summary>
    public IReadOnlyList<int> ByMonthDay { get; init; } = Array.Empty<int>();

    /// <summary>Month selectors (1-12).</summary>
    public IReadOnlyList<int> ByMonth { get; init; } = Array.Empty<int>();

    /// <summary>Positions applied to each period's candidate set (1-based; negative counts from the end).</summary>
    public IReadOnlyList<int> BySetPosition { get; init; } = Array.Empty<int>();

    /// <summary>First day of the week used by WEEKLY rules (defaults to Monday).</summary>
    public DayOfWeek WeekStart { get; init; } = DayOfWeek.Monday;
}

/// <summary>
/// An RFC 5545 date or date-time value together with the zone needed to turn it into a UTC instant.
/// Wall-clock values are kept so recurrences stay correct across DST transitions.
/// </summary>
public readonly record struct IcsTemporal(DateTime WallClock, bool IsAllDay, TimeZoneInfo? Zone, bool IsUtc = false)
{
    /// <summary>The zone used for conversion; UTC when none was resolved.</summary>
    public TimeZoneInfo EffectiveZone => Zone ?? TimeZoneInfo.Utc;

    /// <summary>Converts this value to an absolute <see cref="DateTimeKind.Utc"/> instant.</summary>
    public DateTime ToUtc()
    {
        if (IsUtc) return DateTime.SpecifyKind(WallClock, DateTimeKind.Utc);
        return IcsTimeZones.ToUtc(WallClock, EffectiveZone);
    }

    /// <summary>Creates a UTC date-time value.</summary>
    public static IcsTemporal FromUtc(DateTime utc) =>
        new(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified), false, TimeZoneInfo.Utc, true);

    /// <summary>Creates a wall-clock value in a zone.</summary>
    public static IcsTemporal FromWallClock(DateTime wallClock, TimeZoneInfo zone, bool isAllDay = false) =>
        new(DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified), isAllDay, zone, false);
}

/// <summary>A parsed VEVENT.</summary>
public sealed record IcsEvent
{
    /// <summary>The globally unique event identifier (<c>UID</c>); may be empty in malformed feeds.</summary>
    public string Uid { get; init; } = string.Empty;

    /// <summary>The event summary/title.</summary>
    public string? Summary { get; init; }

    /// <summary>Optional description.</summary>
    public string? Description { get; init; }

    /// <summary>Optional location.</summary>
    public string? Location { get; init; }

    /// <summary>Raw <c>STATUS</c> (CONFIRMED, TENTATIVE, CANCELLED).</summary>
    public string? Status { get; init; }

    /// <summary>Raw <c>TRANSP</c> (OPAQUE or TRANSPARENT).</summary>
    public string? Transparency { get; init; }

    /// <summary>Optional iCalendar sequence number.</summary>
    public int? Sequence { get; init; }

    /// <summary>Optional last-modified instant.</summary>
    public DateTime? LastModifiedUtc { get; init; }

    /// <summary>Optional organizer address.</summary>
    public string? Organizer { get; init; }

    /// <summary>Attendee addresses from <c>ATTENDEE</c> lines.</summary>
    public IReadOnlyList<string> Attendees { get; init; } = Array.Empty<string>();

    /// <summary>Event start.</summary>
    public required IcsTemporal Start { get; init; }

    /// <summary>Event end (<c>DTEND</c>), when present.</summary>
    public IcsTemporal? End { get; init; }

    /// <summary>Event duration (<c>DURATION</c>), when present.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Recurrence rule (<c>RRULE</c>), when present.</summary>
    public IcsRecurrenceRule? RecurrenceRule { get; init; }

    /// <summary>Additional recurrence instants (<c>RDATE</c>).</summary>
    public IReadOnlyList<IcsTemporal> RecurrenceDates { get; init; } = Array.Empty<IcsTemporal>();

    /// <summary>Excluded recurrence instants (<c>EXDATE</c>).</summary>
    public IReadOnlyList<IcsTemporal> ExceptionDates { get; init; } = Array.Empty<IcsTemporal>();

    /// <summary>Original instance of a modified recurrence (<c>RECURRENCE-ID</c>).</summary>
    public IcsTemporal? RecurrenceId { get; init; }

    /// <summary>True when the event is cancelled and must be ignored.</summary>
    public bool IsCancelled => Status is { } status &&
                               status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when <c>TRANSP:TRANSPARENT</c> (free / does not block time).</summary>
    public bool IsTransparent => Transparency is { } transparency &&
                                 transparency.Equals("TRANSPARENT", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for all-day events (<c>VALUE=DATE</c>).</summary>
    public bool IsAllDay => Start.IsAllDay;

    /// <summary>
    /// Headcount used for classification: attendee lines, or the organizer alone when no attendee
    /// list is published.
    /// </summary>
    public int AttendeeCount => Math.Max(
        Attendees.Count,
        string.IsNullOrWhiteSpace(Organizer) ? 0 : 1);

    /// <summary>
    /// Nominal duration of one occurrence. All-day durations are whole calendar days; timed durations
    /// are the DTEND/DTSTART difference and stay constant across recurrence instances.
    /// </summary>
    public TimeSpan NominalDuration()
    {
        if (End is { } end)
        {
            if (IsAllDay)
            {
                var days = (end.WallClock.Date - Start.WallClock.Date).TotalDays;
                return TimeSpan.FromDays(days > 0 ? days : 1);
            }

            var duration = end.ToUtc() - Start.ToUtc();
            return duration > TimeSpan.Zero ? duration : TimeSpan.Zero;
        }

        if (Duration is { } explicitDuration && explicitDuration > TimeSpan.Zero) return explicitDuration;
        return IsAllDay ? TimeSpan.FromDays(1) : TimeSpan.Zero;
    }
}

/// <summary>A parsed iCalendar feed.</summary>
public sealed record IcsDocument(
    IReadOnlyList<IcsEvent> Events,
    string? CalendarName,
    string? TimeZoneId,
    IReadOnlyList<string> Warnings)
{
    /// <summary>An empty document.</summary>
    public static IcsDocument Empty { get; } = new(Array.Empty<IcsEvent>(), null, null, Array.Empty<string>());
}

/// <summary>One expanded occurrence of an <see cref="IcsEvent"/>, as absolute UTC instants.</summary>
public readonly record struct IcsOccurrence(DateTime StartUtc, DateTime EndUtc, bool IsAllDay);

// MARK: - Time zone resolution

/// <summary>
/// Resolves ICS <c>TZID</c> values (IANA and Windows ids) through <see cref="TimeZoneInfo"/> and converts
/// wall-clock values to UTC with the same DST-gap rules used by the prayer scheduler.
/// </summary>
public static class IcsTimeZones
{
    /// <summary>Converts a wall-clock value in a zone to a UTC instant.</summary>
    public static DateTime ToUtc(DateTime wallClock, TimeZoneInfo zone)
    {
        var wall = DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(wall))
        {
            // Spring-forward gap: move into the first valid instant after the gap.
            wall = wall.AddHours(1);
        }

        var offset = zone.IsAmbiguousTime(wall)
            ? zone.GetAmbiguousTimeOffsets(wall).Max()
            : zone.GetUtcOffset(wall);
        return DateTime.SpecifyKind(wall - offset, DateTimeKind.Utc);
    }

    /// <summary>Converts a UTC instant to a zone's wall clock.</summary>
    public static DateTime FromUtc(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

    /// <summary>
    /// Resolves an ICS TZID. Accepts IANA ids (<c>Europe/Berlin</c>), Windows ids
    /// (<c>W. Europe Standard Time</c>), <c>UTC</c>/<c>GMT</c> aliases, quoted values and Mozilla-style
    /// prefixed ids such as <c>/mozilla.org/20050126_1/Europe/Berlin</c>.
    /// </summary>
    public static bool TryResolve(string? tzid, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        var trimmed = (tzid ?? string.Empty).Trim().Trim('"');
        if (trimmed.Length == 0) return false;

        if (trimmed.Equals("UTC", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("GMT", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("Z", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("UT", StringComparison.OrdinalIgnoreCase))
        {
            zone = TimeZoneInfo.Utc;
            return true;
        }

        if (TryFind(trimmed, out zone)) return true;

        var candidate = trimmed;
        if (candidate.StartsWith('/'))
        {
            var segments = candidate.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2)
            {
                candidate = segments[^2] + "/" + segments[^1];
                if (TryFind(candidate, out zone)) return true;
            }

            candidate = segments.LastOrDefault() ?? candidate;
            if (TryFind(candidate, out zone)) return true;
        }

        return false;
    }

    /// <summary>Resolves a TZID or returns <paramref name="fallback"/> (local time by default).</summary>
    public static TimeZoneInfo ResolveOrDefault(string? tzid, TimeZoneInfo? fallback = null) =>
        TryResolve(tzid, out var zone) ? zone : fallback ?? TimeZoneInfo.Local;

    private static bool TryFind(string id, out TimeZoneInfo zone)
    {
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            // Fall through to the IANA/Windows conversion helpers.
        }

        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId) && !string.IsNullOrEmpty(windowsId))
        {
            try
            {
                zone = TimeZoneInfo.FindSystemTimeZoneById(windowsId);
                return true;
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // Fall through to the Windows -> IANA direction.
            }
        }

        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var ianaId) && !string.IsNullOrEmpty(ianaId))
        {
            try
            {
                zone = TimeZoneInfo.FindSystemTimeZoneById(ianaId);
                return true;
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                // Unknown zone.
            }
        }

        zone = TimeZoneInfo.Utc;
        return false;
    }
}

// MARK: - Parser

/// <summary>
/// RFC 5545 iCalendar parser covering line unfolding, parameters (quoted values), text unescaping,
/// DTSTART/DTEND/DURATION, <c>VALUE=DATE</c> all-day events, TZID resolution, UID, SUMMARY, STATUS,
/// TRANSP, RRULE, RDATE, EXDATE and RECURRENCE-ID. VTIMEZONE/VALARM/VTODO blocks are skipped.
/// </summary>
public static class IcsParser
{
    /// <summary>Parses an iCalendar feed.</summary>
    /// <param name="icsText">Raw feed text (CRLF or LF line endings).</param>
    /// <param name="defaultTimeZone">
    /// Zone used for floating date-times and all-day dates when the feed has no <c>X-WR-TIMEZONE</c>.
    /// Defaults to the machine's local zone.
    /// </param>
    public static IcsDocument Parse(string icsText, TimeZoneInfo? defaultTimeZone = null)
    {
        if (string.IsNullOrWhiteSpace(icsText)) return IcsDocument.Empty;

        var lines = UnfoldLines(icsText);
        var warnings = new List<string>();
        var events = new List<IcsEvent>();
        string? calendarName = null;
        string? calendarTimeZoneId = null;
        TimeZoneInfo? calendarZone = null;

        var inEvent = false;
        var alarmDepth = 0;
        List<IcsPropertyValue>? current = null;
        var parsedAnyCalendar = false;

        void Flush()
        {
            if (current is null) return;
            var parsed = BuildEvent(current, calendarZone ?? defaultTimeZone ?? TimeZoneInfo.Local, warnings);
            if (parsed is not null) events.Add(parsed);
            current = null;
        }

        foreach (var line in lines)
        {
            if (line.Length == 0) continue;

            var property = ParseProperty(line);
            if (property is null) continue;

            switch (property.Name)
            {
                case "BEGIN":
                    parsedAnyCalendar = true;
                    if (property.Value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase) && !inEvent)
                    {
                        inEvent = true;
                        alarmDepth = 0;
                        current = new List<IcsPropertyValue>();
                    }
                    else if (property.Value.Equals("VALARM", StringComparison.OrdinalIgnoreCase))
                    {
                        alarmDepth++;
                    }

                    continue;

                case "END":
                    if (property.Value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase) && inEvent)
                    {
                        Flush();
                        inEvent = false;
                        alarmDepth = 0;
                    }
                    else if (property.Value.Equals("VALARM", StringComparison.OrdinalIgnoreCase) && alarmDepth > 0)
                    {
                        alarmDepth--;
                    }

                    continue;
            }

            if (inEvent)
            {
                if (alarmDepth > 0) continue;
                current?.Add(property);
                continue;
            }

            if (property.Name is "X-WR-CALNAME" or "NAME")
            {
                calendarName ??= UnescapeText(property.Value);
            }
            else if (property.Name == "X-WR-TIMEZONE" && calendarTimeZoneId is null)
            {
                var tzid = UnescapeText(property.Value).Trim();
                calendarTimeZoneId = tzid;
                if (IcsTimeZones.TryResolve(tzid, out var resolved))
                {
                    calendarZone = resolved;
                }
                else
                {
                    warnings.Add($"Unknown calendar time zone '{tzid}'; floating times use the local zone.");
                }
            }
        }

        // Tolerate feeds that omit END:VEVENT.
        if (inEvent) Flush();
        if (!parsedAnyCalendar) return IcsDocument.Empty;

        return new IcsDocument(events, calendarName, calendarTimeZoneId, warnings);
    }

    /// <summary>
    /// Unfolds RFC 5545 content lines: a CRLF followed by a space or tab continues the previous line,
    /// and exactly one leading whitespace character is removed from the continuation.
    /// </summary>
    public static IReadOnlyList<string> UnfoldLines(string icsText)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(icsText)) return result;

        var normalized = icsText.Replace("\r\n", "\n").Replace('\r', '\n');
        foreach (var raw in normalized.Split('\n'))
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t') && result.Count > 0)
            {
                result[^1] += raw[1..];
            }
            else
            {
                result.Add(raw);
            }
        }

        return result;
    }

    /// <summary>Parses an iCalendar DURATION value (for example <c>PT45M</c>, <c>P1D</c>, <c>P2W</c>).</summary>
    public static bool TryParseDuration(string? raw, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var match = DurationPattern.Match(raw.Trim());
        if (!match.Success) return false;
        if (match.Groups[1].Value == "-") return false;

        var weeks = ParseComponent(match.Groups[2].Value);
        var days = ParseComponent(match.Groups[3].Value);
        var hours = ParseComponent(match.Groups[4].Value);
        var minutes = ParseComponent(match.Groups[5].Value);
        var seconds = ParseComponent(match.Groups[6].Value);

        if (weeks == 0 && days == 0 && hours == 0 && minutes == 0 && seconds == 0) return false;

        duration = TimeSpan.FromDays(weeks * 7 + days)
            .Add(TimeSpan.FromHours(hours))
            .Add(TimeSpan.FromMinutes(minutes))
            .Add(TimeSpan.FromSeconds(seconds));
        return true;

        static int ParseComponent(string value) =>
            value.Length == 0 ? 0 : int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    /// <summary>Parses an RFC 5545 text value, handling <c>\\n</c>, <c>\\,</c>, <c>\\;</c> and <c>\\\\</c>.</summary>
    public static string UnescapeText(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return string.Empty;

        var builder = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (c != '\\' || i + 1 >= raw.Length)
            {
                builder.Append(c);
                continue;
            }

            i++;
            switch (raw[i])
            {
                case 'n' or 'N':
                    builder.Append('\n');
                    break;
                case ',':
                    builder.Append(',');
                    break;
                case ';':
                    builder.Append(';');
                    break;
                case '\\':
                    builder.Append('\\');
                    break;
                default:
                    builder.Append(raw[i]);
                    break;
            }
        }

        return builder.ToString();
    }

    private static IcsEvent? BuildEvent(List<IcsPropertyValue> properties, TimeZoneInfo defaultZone, List<string> warnings)
    {
        var zone = defaultZone;

        IcsPropertyValue? startProperty = null;
        foreach (var property in properties)
        {
            if (property.Name != "DTSTART") continue;
            startProperty = property;
            break;
        }

        if (startProperty is null) return null;

        var startTzid = startProperty.Parameters.GetValueOrDefault("TZID");
        if (!string.IsNullOrWhiteSpace(startTzid))
        {
            if (IcsTimeZones.TryResolve(startTzid, out var resolved))
            {
                zone = resolved;
            }
            else
            {
                warnings.Add($"Unknown event time zone '{startTzid}'; the event falls back to the calendar time zone.");
            }
        }

        if (!TryParseTemporal(startProperty, zone, out var start)) return null;

        var result = new IcsEvent { Start = start };
        var eventZone = start.IsAllDay ? zone : start.EffectiveZone;

        foreach (var property in properties)
        {
            switch (property.Name)
            {
                case "UID":
                    result = result with { Uid = UnescapeText(property.Value).Trim() };
                    break;

                case "SUMMARY":
                    result = result with { Summary = UnescapeText(property.Value).Trim() };
                    break;

                case "DESCRIPTION":
                    result = result with { Description = UnescapeText(property.Value) };
                    break;

                case "LOCATION":
                    result = result with { Location = UnescapeText(property.Value).Trim() };
                    break;

                case "STATUS":
                    result = result with { Status = property.Value.Trim() };
                    break;

                case "TRANSP":
                    result = result with { Transparency = property.Value.Trim() };
                    break;

                case "SEQUENCE":
                    result = int.TryParse(property.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence)
                        ? result with { Sequence = sequence }
                        : result;
                    break;

                case "LAST-MODIFIED":
                    if (TryParseTemporal(property, eventZone, out var lastModified))
                    {
                        result = result with { LastModifiedUtc = lastModified.ToUtc() };
                    }

                    break;

                case "ORGANIZER":
                {
                    var address = ResolveAddress(property);
                    if (!string.IsNullOrEmpty(address)) result = result with { Organizer = address };
                    break;
                }

                case "ATTENDEE":
                {
                    var address = ResolveAddress(property);
                    if (!string.IsNullOrEmpty(address))
                    {
                        var attendees = new List<string>(result.Attendees) { address };
                        result = result with { Attendees = attendees };
                    }

                    break;
                }

                case "DTEND":
                    if (TryParseTemporal(property, eventZone, out var end)) result = result with { End = end };
                    break;

                case "DURATION":
                    if (TryParseDuration(property.Value, out var duration)) result = result with { Duration = duration };
                    break;

                case "RRULE":
                {
                    var rule = ParseRecurrenceRule(property.Value, eventZone, warnings);
                    if (rule is not null) result = result with { RecurrenceRule = rule };
                    break;
                }

                case "RDATE":
                {
                    var extra = ParseTemporalList(property, eventZone, warnings);
                    if (extra.Count > 0) result = result with { RecurrenceDates = Combine(result.RecurrenceDates, extra) };
                    break;
                }

                case "EXDATE":
                {
                    var excluded = ParseTemporalList(property, eventZone, warnings);
                    if (excluded.Count > 0) result = result with { ExceptionDates = Combine(result.ExceptionDates, excluded) };
                    break;
                }

                case "RECURRENCE-ID":
                    if (TryParseTemporal(property, eventZone, out var recurrenceId))
                    {
                        result = result with { RecurrenceId = recurrenceId };
                    }

                    break;
            }
        }

        // A TZID-less DTSTART with an explicit zone on DTEND must not silently shift the event.
        return result;
    }

    private static IReadOnlyList<IcsTemporal> Combine(IReadOnlyList<IcsTemporal> existing, List<IcsTemporal> extra)
    {
        var combined = new List<IcsTemporal>(existing.Count + extra.Count);
        combined.AddRange(existing);
        combined.AddRange(extra);
        return combined;
    }

    private static List<IcsTemporal> ParseTemporalList(IcsPropertyValue property, TimeZoneInfo defaultZone, List<string> warnings)
    {
        var values = new List<IcsTemporal>();
        foreach (var raw in property.Value.Split(','))
        {
            var item = raw.Trim();
            if (item.Length == 0) continue;

            // RDATE;VALUE=PERIOD carries "start/end" or "start/duration": keep the start.
            var slash = item.IndexOf('/');
            if (slash > 0) item = item[..slash];

            var synthetic = new IcsPropertyValue(property.Name, property.Parameters, item);
            if (TryParseTemporal(synthetic, defaultZone, out var temporal))
            {
                values.Add(temporal);
            }
            else
            {
                warnings.Add($"Could not parse a {property.Name} value.");
            }
        }

        return values;
    }

    private static string? ResolveAddress(IcsPropertyValue property)
    {
        var value = UnescapeText(property.Value).Trim();
        if (value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) value = value[7..];
        if (value.Length > 0) return value;

        var commonName = property.Parameters.GetValueOrDefault("CN");
        return string.IsNullOrWhiteSpace(commonName) ? null : UnescapeText(commonName).Trim();
    }

    /// <summary>Parses an RRULE value into the supported rule subset.</summary>
    public static IcsRecurrenceRule? ParseRecurrenceRule(string? raw, TimeZoneInfo defaultZone, List<string>? warnings = null)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var rule = new IcsRecurrenceRule();
        var sawFrequency = false;
        var byDay = new List<IcsByDay>();
        var byMonthDay = new List<int>();
        var byMonth = new List<int>();
        var bySetPosition = new List<int>();
        int? count = null;
        IcsTemporal? until = null;

        foreach (var part in raw.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var key = part[..separator].Trim().ToUpperInvariant();
            var value = part[(separator + 1)..].Trim();

            switch (key)
            {
                case "FREQ":
                    if (TryParseFrequency(value, out var frequency))
                    {
                        rule = rule with { Frequency = frequency };
                        sawFrequency = true;
                    }
                    else
                    {
                        warnings?.Add($"Unsupported RRULE frequency '{value}'.");
                        return null;
                    }

                    break;

                case "INTERVAL":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var interval) && interval > 0)
                    {
                        rule = rule with { Interval = interval };
                    }

                    break;

                case "COUNT":
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCount) && parsedCount > 0)
                    {
                        count = parsedCount;
                    }

                    break;

                case "UNTIL":
                    if (TryParseTemporal(new IcsPropertyValue("UNTIL", new Dictionary<string, string>(), value), defaultZone, out var parsedUntil))
                    {
                        until = parsedUntil;
                    }
                    else
                    {
                        warnings?.Add("Could not parse RRULE UNTIL.");
                    }

                    break;

                case "BYDAY":
                    foreach (var token in value.Split(','))
                    {
                        if (TryParseByDay(token, out var byDayValue)) byDay.Add(byDayValue);
                    }

                    break;

                case "BYMONTHDAY":
                    foreach (var token in value.Split(','))
                    {
                        if (int.TryParse(token.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var day) && day != 0)
                        {
                            byMonthDay.Add(day);
                        }
                    }

                    break;

                case "BYMONTH":
                    foreach (var token in value.Split(','))
                    {
                        if (int.TryParse(token.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var month) && month is >= 1 and <= 12)
                        {
                            byMonth.Add(month);
                        }
                    }

                    break;

                case "BYSETPOS":
                    foreach (var token in value.Split(','))
                    {
                        if (int.TryParse(token.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var position) && position != 0)
                        {
                            bySetPosition.Add(position);
                        }
                    }

                    break;

                case "WKST":
                    if (TryParseWeekday(value.Trim(), out var weekStart)) rule = rule with { WeekStart = weekStart };
                    break;

                // BYHOUR/BYMINUTE/BYSECOND/BYYEARDAY/BYWEEKNO are intentionally unsupported.
            }
        }

        if (!sawFrequency) return null;

        return rule with
        {
            Count = count,
            Until = until,
            ByDay = byDay,
            ByMonthDay = byMonthDay,
            ByMonth = byMonth,
            BySetPosition = bySetPosition,
        };
    }

    /// <summary>Parses a two-letter weekday code (SU, MO, TU, WE, TH, FR, SA).</summary>
    public static bool TryParseWeekday(string? code, out DayOfWeek day)
    {
        day = code?.Trim().ToUpperInvariant() switch
        {
            "SU" => DayOfWeek.Sunday,
            "MO" => DayOfWeek.Monday,
            "TU" => DayOfWeek.Tuesday,
            "WE" => DayOfWeek.Wednesday,
            "TH" => DayOfWeek.Thursday,
            "FR" => DayOfWeek.Friday,
            "SA" => DayOfWeek.Saturday,
            _ => (DayOfWeek)(-1),
        };
        return (int)day >= 0;
    }

    /// <summary>Parses a BYDAY token, including ordinal prefixes such as <c>-1FR</c> or <c>2SU</c>.</summary>
    public static bool TryParseByDay(string? token, out IcsByDay byDay)
    {
        byDay = default;
        var trimmed = (token ?? string.Empty).Trim().ToUpperInvariant();
        if (trimmed.Length < 2) return false;

        var dayPart = trimmed[^2..];
        var ordinalPart = trimmed[..^2];
        int? ordinal = null;

        if (ordinalPart.Length > 0)
        {
            if (!int.TryParse(ordinalPart, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed) || parsed == 0)
            {
                return false;
            }

            ordinal = parsed;
        }

        if (!TryParseWeekday(dayPart, out var day)) return false;
        byDay = new IcsByDay(ordinal, day);
        return true;
    }

    private static bool TryParseFrequency(string? raw, out IcsFrequency frequency)
    {
        frequency = raw?.Trim().ToUpperInvariant() switch
        {
            "SECONDLY" => IcsFrequency.Secondly,
            "MINUTELY" => IcsFrequency.Minutely,
            "HOURLY" => IcsFrequency.Hourly,
            "DAILY" => IcsFrequency.Daily,
            "WEEKLY" => IcsFrequency.Weekly,
            "MONTHLY" => IcsFrequency.Monthly,
            "YEARLY" => IcsFrequency.Yearly,
            _ => (IcsFrequency)(-1),
        };
        return (int)frequency >= 0;
    }

    /// <summary>Parses a DATE or DATE-TIME value, honoring <c>VALUE=DATE</c>, <c>TZID</c> and the <c>Z</c> suffix.</summary>
    public static bool TryParseTemporal(IcsPropertyValue property, TimeZoneInfo defaultZone, out IcsTemporal temporal)
    {
        temporal = default;
        var raw = property.Value.Trim();
        if (raw.Length == 0) return false;

        var isDateParam = property.Parameters.TryGetValue("VALUE", out var valueKind) &&
                          valueKind.Equals("DATE", StringComparison.OrdinalIgnoreCase);
        var isUtc = !isDateParam && (raw.EndsWith('Z') || raw.EndsWith('z'));
        var dateOnly = isDateParam || IsDateOnlyLiteral(raw);

        if (dateOnly)
        {
            if (!TryParseDateValue(raw, out var date)) return false;
            temporal = new IcsTemporal(date, true, defaultZone, false);
            return true;
        }

        var zone = defaultZone;
        var tzid = property.Parameters.GetValueOrDefault("TZID");
        if (!string.IsNullOrWhiteSpace(tzid) && IcsTimeZones.TryResolve(tzid, out var resolved))
        {
            zone = resolved;
        }
        else if (isUtc)
        {
            zone = TimeZoneInfo.Utc;
        }

        if (!TryParseDateTimeValue(raw, out var wallClock)) return false;
        temporal = new IcsTemporal(wallClock, false, zone, isUtc);
        return true;
    }

    /// <summary>True when a value looks like a bare <c>YYYYMMDD</c> date.</summary>
    public static bool IsDateOnlyLiteral(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();
        return value.Length == 8 && value.All(char.IsAsciiDigit);
    }

    /// <summary>Parses <c>YYYYMMDD</c> or an extended ISO date.</summary>
    public static bool TryParseDateValue(string? raw, out DateTime date)
    {
        date = default;
        var value = (raw ?? string.Empty).Trim();
        if (value.Length == 0) return false;

        if (value.Length == 8)
        {
            return DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        return DateTime.TryParseExact(
            value,
            new[] { "yyyy-MM-dd", "yyyyMMdd" },
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);
    }

    /// <summary>Parses compact (<c>20260115T090000</c>) or extended ISO date-times.</summary>
    public static bool TryParseDateTimeValue(string? raw, out DateTime value)
    {
        value = default;
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0) return false;

        // Some feeds emit a bare date where a date-time is expected.
        if (text.Length == 8 && text.All(char.IsAsciiDigit))
        {
            return TryParseDateValue(text, out value);
        }

        var stripped = text.EndsWith('Z') || text.EndsWith('z') ? text[..^1] : text;
        var formats = new[]
        {
            "yyyyMMdd'T'HHmmss",
            "yyyyMMdd'T'HHmm",
            "yyyyMMdd'T'HHmmss.FFFFFFF",
            "yyyy-MM-dd'T'HH:mm:ss",
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd'T'HH:mm",
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
        };
        if (DateTime.TryParseExact(stripped, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
        {
            value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
            return true;
        }

        return DateTime.TryParse(
            stripped,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out value) && (value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified)).Year > 1;
    }

    // MARK: property lexing

    private static readonly Regex DurationPattern = new(
        @"^([+-])?P(?:(\d+)W)?(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Parses <c>NAME;PARAM=VAL:"quoted,value":VALUE</c> into its parts.</summary>
    private static IcsPropertyValue? ParseProperty(string line)
    {
        var colon = FindUnquoted(line, ':');
        if (colon <= 0) return null;

        var head = line[..colon];
        var value = line[(colon + 1)..];
        var segments = SplitUnquoted(head, ';');
        if (segments.Count == 0) return null;

        var name = segments[0].Trim().ToUpperInvariant();
        if (name.Length == 0) return null;

        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i < segments.Count; i++)
        {
            var parameter = segments[i];
            var equals = parameter.IndexOf('=');
            if (equals <= 0) continue;
            var parameterName = parameter[..equals].Trim();
            var parameterValue = parameter[(equals + 1)..].Trim().Trim('"');
            if (parameterName.Length > 0) parameters[parameterName] = parameterValue;
        }

        return new IcsPropertyValue(name, parameters, value);
    }

    private static int FindUnquoted(string text, char target)
    {
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"') inQuotes = !inQuotes;
            else if (c == target && !inQuotes) return i;
        }

        return -1;
    }

    private static List<string> SplitUnquoted(string text, char separator)
    {
        var segments = new List<string>();
        var builder = new StringBuilder(text.Length);
        var inQuotes = false;

        foreach (var c in text)
        {
            if (c == '"') inQuotes = !inQuotes;
            if (c == separator && !inQuotes)
            {
                segments.Add(builder.ToString());
                builder.Clear();
                continue;
            }

            builder.Append(c);
        }

        segments.Add(builder.ToString());
        return segments;
    }
}

/// <summary>An RFC 5545 property name, parameters and raw value.</summary>
public sealed record IcsPropertyValue(
    string Name,
    IReadOnlyDictionary<string, string> Parameters,
    string Value);

// MARK: - Expansion

/// <summary>
/// Expands RFC 5545 recurrence rules into concrete occurrences for a requested UTC window.
/// Supports FREQ (SECONDLY..YEARLY), INTERVAL, COUNT, UNTIL, BYDAY (with ordinals), BYMONTHDAY
/// (including negatives), BYMONTH, BYSETPOS, WKST, RDATE and EXDATE.
/// </summary>
public static class IcsExpander
{
    /// <summary>Hard upper bound on occurrences generated for a single event.</summary>
    public const int DefaultMaxOccurrences = 2000;

    private const int MaxSteps = 20000;

    /// <summary>
    /// Expands one event into occurrences overlapping <c>[fromUtc, toUtc)</c>. Recurrence iterates in the
    /// event's wall-clock time and converts each candidate to UTC, so DST transitions keep the local
    /// start time (09:00 stays 09:00 across spring/fall changes).
    /// </summary>
    public static IReadOnlyList<IcsOccurrence> Expand(
        IcsEvent evt,
        DateTime fromUtc,
        DateTime toUtc,
        int maxOccurrences = DefaultMaxOccurrences)
    {
        ArgumentNullException.ThrowIfNull(evt);

        var from = NormalizeUtc(fromUtc);
        var to = NormalizeUtc(toUtc);
        if (to <= from) return Array.Empty<IcsOccurrence>();

        var duration = evt.NominalDuration();
        var durationDays = duration.TotalDays > 0 ? Math.Max(1, (int)Math.Round(duration.TotalDays)) : 1;

        var excludedUtc = new HashSet<long>();
        var excludedWall = new HashSet<long>();
        foreach (var exception in evt.ExceptionDates)
        {
            excludedUtc.Add(exception.ToUtc().Ticks);
            excludedWall.Add(exception.WallClock.Ticks);
        }

        var candidates = new List<IcsTemporal> { evt.Start };
        if (evt.RecurrenceRule is { } rule)
        {
            foreach (var wallClock in GenerateRuleStarts(evt, rule, from, to, duration, maxOccurrences))
            {
                candidates.Add(new IcsTemporal(
                    DateTime.SpecifyKind(wallClock, DateTimeKind.Unspecified),
                    evt.Start.IsAllDay,
                    evt.Start.EffectiveZone,
                    evt.Start.IsUtc));
            }
        }

        candidates.AddRange(evt.RecurrenceDates);

        var results = new List<IcsOccurrence>();
        var seen = new HashSet<long>();
        foreach (var candidate in candidates)
        {
            if (results.Count >= maxOccurrences) break;

            var startUtc = candidate.ToUtc();
            if (excludedUtc.Contains(startUtc.Ticks) || excludedWall.Contains(candidate.WallClock.Ticks)) continue;

            DateTime endUtc;
            if (candidate.IsAllDay || evt.IsAllDay)
            {
                endUtc = IcsTimeZones.ToUtc(candidate.WallClock.Date.AddDays(durationDays), candidate.EffectiveZone);
            }
            else
            {
                endUtc = startUtc + duration;
            }

            if (endUtc <= from || startUtc >= to) continue;
            if (!seen.Add(startUtc.Ticks)) continue;

            results.Add(new IcsOccurrence(startUtc, endUtc, candidate.IsAllDay || evt.IsAllDay));
        }

        results.Sort(static (left, right) => left.StartUtc.CompareTo(right.StartUtc));
        return results;
    }

    private static List<DateTime> GenerateRuleStarts(
        IcsEvent evt,
        IcsRecurrenceRule rule,
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        TimeSpan duration,
        int maxOccurrences)
    {
        var start = DateTime.SpecifyKind(evt.Start.WallClock, DateTimeKind.Unspecified);
        var zone = evt.Start.EffectiveZone;
        var interval = Math.Max(1, rule.Interval);
        var countLimit = rule.Count is > 0 ? rule.Count.Value : int.MaxValue;
        var untilUtc = ResolveUntil(rule);

        var windowEndLocal = IcsTimeZones.FromUtc(windowEndUtc, zone) + duration + TimeSpan.FromDays(2);
        var results = new List<DateTime>();
        var seen = new HashSet<long>();

        void Add(DateTime wallClock)
        {
            if (results.Count >= countLimit || results.Count >= maxOccurrences) return;
            if (wallClock < start) return;
            if (!seen.Add(wallClock.Ticks)) return;
            if (untilUtc is { } limit && IcsTimeZones.ToUtc(wallClock, zone) > limit)
            {
                seen.Remove(wallClock.Ticks);
                return;
            }

            results.Add(wallClock);
        }

        // COUNT rules must be counted from DTSTART; unbounded rules can jump straight to the window.
        var firstStep = rule.Count is null ? ComputeFirstStep(rule, start, zone, windowStartUtc, duration) : 0L;

        for (var step = firstStep; step < firstStep + MaxSteps; step++)
        {
            if (results.Count >= countLimit || results.Count >= maxOccurrences) break;

            List<DateTime> candidates;
            DateTime anchor;
            try
            {
                anchor = PeriodAnchor(rule, start, step * interval);
                candidates = GeneratePeriod(rule, start, step * interval, zone, anchor);
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }

            if (candidates.Count > 0)
            {
                candidates.Sort();
                candidates = ApplySetPositions(candidates, rule.BySetPosition);
                foreach (var candidate in candidates)
                {
                    Add(candidate);
                    if (results.Count >= countLimit || results.Count >= maxOccurrences) break;
                }
            }

            var furthest = candidates.Count > 0 ? candidates[^1] : anchor;
            if (furthest > windowEndLocal) break;
            if (untilUtc is not null && IcsTimeZones.ToUtc(anchor, zone) > untilUtc.Value + TimeSpan.FromDays(2)) break;
        }

        return results;
    }

    private static DateTime? ResolveUntil(IcsRecurrenceRule rule)
    {
        if (rule.Until is not { } until) return null;
        if (!until.IsAllDay) return until.ToUtc();
        // A DATE UNTIL is inclusive of the whole day.
        return IcsTimeZones.ToUtc(until.WallClock.Date.AddDays(1), until.EffectiveZone);
    }

    private static long ComputeFirstStep(
        IcsRecurrenceRule rule,
        DateTime start,
        TimeZoneInfo zone,
        DateTime windowStartUtc,
        TimeSpan duration)
    {
        // Skip periods that end before the requested window: a daily event from 2015 must not cost
        // thousands of iterations on every refresh.
        var from = IcsTimeZones.FromUtc(windowStartUtc, zone) - duration;
        if (from <= start) return 0;

        var interval = Math.Max(1, rule.Interval);
        long steps = rule.Frequency switch
        {
            IcsFrequency.Daily => (long)((from.Date - start.Date).TotalDays / interval),
            IcsFrequency.Weekly => (long)((StartOfWeek(from.Date, rule.WeekStart) - StartOfWeek(start.Date, rule.WeekStart)).TotalDays / 7 / interval),
            IcsFrequency.Monthly => ((from.Year - start.Year) * 12L + (from.Month - start.Month)) / interval,
            IcsFrequency.Yearly => (from.Year - start.Year) / interval,
            IcsFrequency.Hourly => (long)((from - start).TotalHours / interval),
            IcsFrequency.Minutely => (long)((from - start).TotalMinutes / interval),
            IcsFrequency.Secondly => (long)((from - start).TotalSeconds / interval),
            _ => 0,
        };

        // Go one period back so a candidate that starts before the window still overlaps it.
        return Math.Max(0, steps - 1);
    }

    private static DateTime PeriodAnchor(IcsRecurrenceRule rule, DateTime start, long periods) => rule.Frequency switch
    {
        IcsFrequency.Daily => start.Date.AddDays(periods),
        IcsFrequency.Weekly => StartOfWeek(start.Date, rule.WeekStart).AddDays(periods * 7),
        IcsFrequency.Monthly => new DateTime(start.Year, start.Month, 1).AddMonths(ClampToInt(periods)),
        IcsFrequency.Yearly => new DateTime(start.Year, 1, 1).AddYears(ClampToInt(periods)),
        IcsFrequency.Hourly => start.AddHours(periods),
        IcsFrequency.Minutely => start.AddMinutes(periods),
        IcsFrequency.Secondly => start.AddSeconds(periods),
        _ => start.Date.AddDays(periods),
    };

    private static int ClampToInt(long value) =>
        (int)Math.Clamp(value, int.MinValue / 2, int.MaxValue / 2);

    private static List<DateTime> GeneratePeriod(
        IcsRecurrenceRule rule,
        DateTime start,
        long periods,
        TimeZoneInfo zone,
        DateTime anchor)
    {
        var timeOfDay = start.TimeOfDay;
        var candidates = new List<DateTime>();

        switch (rule.Frequency)
        {
            case IcsFrequency.Secondly:
            case IcsFrequency.Minutely:
            case IcsFrequency.Hourly:
            {
                var candidate = anchor;
                if (MatchesDateFilters(rule, candidate)) candidates.Add(candidate);
                break;
            }

            case IcsFrequency.Daily:
            {
                var date = start.Date.AddDays(periods);
                if (MatchesDateFilters(rule, date)) candidates.Add(date + timeOfDay);
                break;
            }

            case IcsFrequency.Weekly:
            {
                var weekStart = StartOfWeek(start.Date, rule.WeekStart).AddDays(periods * 7);
                var days = rule.ByDay.Count > 0
                    ? rule.ByDay.Where(static day => day.Ordinal is null).Select(static day => day.Day).Distinct().ToArray()
                    : new[] { start.DayOfWeek };

                foreach (var day in days)
                {
                    var offset = ((int)day - (int)rule.WeekStart + 7) % 7;
                    var date = weekStart.AddDays(offset);
                    if (rule.ByMonth.Count > 0 && !rule.ByMonth.Contains(date.Month)) continue;
                    if (rule.ByMonthDay.Count > 0 && !MatchesMonthDay(rule.ByMonthDay, date)) continue;
                    candidates.Add(date + timeOfDay);
                }

                break;
            }

            case IcsFrequency.Monthly:
            {
                var monthAnchor = new DateTime(start.Year, start.Month, 1).AddMonths(ClampToInt(periods));
                if (rule.ByMonth.Count > 0 && !rule.ByMonth.Contains(monthAnchor.Month)) break;

                if (rule.ByDay.Count > 0)
                {
                    foreach (var byDay in rule.ByDay)
                    {
                        if (byDay.Ordinal is { } ordinal)
                        {
                            if (NthWeekdayOfMonth(monthAnchor.Year, monthAnchor.Month, byDay.Day, ordinal) is { } date)
                            {
                                candidates.Add(date + timeOfDay);
                            }
                        }
                        else
                        {
                            foreach (var date in AllWeekdaysOfMonth(monthAnchor.Year, monthAnchor.Month, byDay.Day))
                            {
                                candidates.Add(date + timeOfDay);
                            }
                        }
                    }
                }
                else if (rule.ByMonthDay.Count > 0)
                {
                    foreach (var day in rule.ByMonthDay)
                    {
                        if (DayOfMonth(monthAnchor.Year, monthAnchor.Month, day) is { } date)
                        {
                            candidates.Add(date + timeOfDay);
                        }
                    }
                }
                else if (start.Day <= DateTime.DaysInMonth(monthAnchor.Year, monthAnchor.Month))
                {
                    candidates.Add(new DateTime(monthAnchor.Year, monthAnchor.Month, start.Day) + timeOfDay);
                }

                if (rule.ByMonthDay.Count > 0 && rule.ByDay.Count > 0)
                {
                    candidates.RemoveAll(date => !MatchesWeekdayFilter(rule.ByDay, date.DayOfWeek));
                }

                break;
            }

            case IcsFrequency.Yearly:
            {
                var year = start.Year + ClampToInt(periods);
                if (rule.ByMonth.Count > 0)
                {
                    foreach (var month in rule.ByMonth)
                    {
                        if (month is < 1 or > 12) continue;
                        AddYearlyMonthCandidates(candidates, rule, start, year, month, timeOfDay);
                    }
                }
                else if (rule.ByDay.Count > 0 && rule.ByDay.Any(static day => day.Ordinal is not null))
                {
                    foreach (var byDay in rule.ByDay)
                    {
                        if (byDay.Ordinal is not { } ordinal) continue;
                        if (NthWeekdayOfYear(year, byDay.Day, ordinal) is { } date) candidates.Add(date + timeOfDay);
                    }
                }
                else if (rule.ByMonthDay.Count > 0)
                {
                    foreach (var day in rule.ByMonthDay)
                    {
                        if (DayOfMonth(year, start.Month, day) is { } date) candidates.Add(date + timeOfDay);
                    }
                }
                else if (rule.ByDay.Count > 0)
                {
                    foreach (var byDay in rule.ByDay)
                    {
                        foreach (var date in AllWeekdaysOfYear(year, byDay.Day)) candidates.Add(date + timeOfDay);
                    }
                }
                else if (start.Month <= 12 && start.Day <= DateTime.DaysInMonth(year, start.Month))
                {
                    candidates.Add(new DateTime(year, start.Month, start.Day) + timeOfDay);
                }

                break;
            }
        }

        // Keep the candidate set free of duplicates within a period.
        candidates.Sort();
        var distinct = new List<DateTime>(candidates.Count);
        foreach (var candidate in candidates)
        {
            if (distinct.Count == 0 || distinct[^1] != candidate) distinct.Add(candidate);
        }

        return distinct;
    }

    private static void AddYearlyMonthCandidates(
        List<DateTime> candidates,
        IcsRecurrenceRule rule,
        DateTime start,
        int year,
        int month,
        TimeSpan timeOfDay)
    {
        if (rule.ByDay.Count > 0)
        {
            foreach (var byDay in rule.ByDay)
            {
                if (byDay.Ordinal is { } ordinal)
                {
                    if (NthWeekdayOfMonth(year, month, byDay.Day, ordinal) is { } date) candidates.Add(date + timeOfDay);
                }
                else
                {
                    foreach (var date in AllWeekdaysOfMonth(year, month, byDay.Day)) candidates.Add(date + timeOfDay);
                }
            }
        }
        else if (rule.ByMonthDay.Count > 0)
        {
            foreach (var day in rule.ByMonthDay)
            {
                if (DayOfMonth(year, month, day) is { } date) candidates.Add(date + timeOfDay);
            }
        }
        else if (start.Day <= DateTime.DaysInMonth(year, month))
        {
            candidates.Add(new DateTime(year, month, start.Day) + timeOfDay);
        }
    }

    private static List<DateTime> ApplySetPositions(List<DateTime> sorted, IReadOnlyList<int> positions)
    {
        if (positions.Count == 0) return sorted;

        var selected = new List<DateTime>();
        foreach (var position in positions)
        {
            if (position == 0) continue;
            var index = position > 0 ? position - 1 : sorted.Count + position;
            if (index >= 0 && index < sorted.Count) selected.Add(sorted[index]);
        }

        selected.Sort();
        return selected;
    }

    private static bool MatchesDateFilters(IcsRecurrenceRule rule, DateTime date)
    {
        if (rule.ByMonth.Count > 0 && !rule.ByMonth.Contains(date.Month)) return false;
        if (rule.ByMonthDay.Count > 0 && !MatchesMonthDay(rule.ByMonthDay, date)) return false;
        return MatchesWeekdayFilter(rule.ByDay, date.DayOfWeek);
    }

    private static bool MatchesWeekdayFilter(IReadOnlyList<IcsByDay> byDay, DayOfWeek day) =>
        byDay.Count == 0 || byDay.Any(entry => entry.Ordinal is null && entry.Day == day);

    private static bool MatchesMonthDay(IReadOnlyList<int> monthDays, DateTime date)
    {
        var daysInMonth = DateTime.DaysInMonth(date.Year, date.Month);
        foreach (var day in monthDays)
        {
            var actual = day > 0 ? day : daysInMonth + day + 1;
            if (actual == date.Day) return true;
        }

        return false;
    }

    private static DateTime StartOfWeek(DateTime date, DayOfWeek firstDay)
    {
        var diff = ((int)date.DayOfWeek - (int)firstDay + 7) % 7;
        return date.Date.AddDays(-diff);
    }

    private static DateTime? NthWeekdayOfMonth(int year, int month, DayOfWeek day, int ordinal)
    {
        var daysInMonth = DateTime.DaysInMonth(year, month);
        if (ordinal > 0)
        {
            var first = new DateTime(year, month, 1);
            var offset = ((int)day - (int)first.DayOfWeek + 7) % 7;
            var date = first.AddDays(offset + (ordinal - 1) * 7);
            return date.Month == month ? date : null;
        }

        if (ordinal < 0)
        {
            var last = new DateTime(year, month, daysInMonth);
            var offset = ((int)last.DayOfWeek - (int)day + 7) % 7;
            var date = last.AddDays(-offset + (ordinal + 1) * 7);
            return date.Month == month ? date : null;
        }

        return null;
    }

    private static DateTime? NthWeekdayOfYear(int year, DayOfWeek day, int ordinal)
    {
        if (ordinal > 0)
        {
            var first = new DateTime(year, 1, 1);
            var offset = ((int)day - (int)first.DayOfWeek + 7) % 7;
            var date = first.AddDays(offset + (ordinal - 1) * 7);
            return date.Year == year ? date : null;
        }

        if (ordinal < 0)
        {
            var last = new DateTime(year, 12, 31);
            var offset = ((int)last.DayOfWeek - (int)day + 7) % 7;
            var date = last.AddDays(-offset + (ordinal + 1) * 7);
            return date.Year == year ? date : null;
        }

        return null;
    }

    private static IEnumerable<DateTime> AllWeekdaysOfMonth(int year, int month, DayOfWeek day)
    {
        var date = new DateTime(year, month, 1);
        var offset = ((int)day - (int)date.DayOfWeek + 7) % 7;
        date = date.AddDays(offset);
        while (date.Month == month && date.Year == year)
        {
            yield return date;
            date = date.AddDays(7);
        }
    }

    private static IEnumerable<DateTime> AllWeekdaysOfYear(int year, DayOfWeek day)
    {
        var date = new DateTime(year, 1, 1);
        var offset = ((int)day - (int)date.DayOfWeek + 7) % 7;
        date = date.AddDays(offset);
        while (date.Year == year)
        {
            yield return date;
            date = date.AddDays(7);
        }
    }

    private static DateTime? DayOfMonth(int year, int month, int day)
    {
        var daysInMonth = DateTime.DaysInMonth(year, month);
        var actual = day > 0 ? day : daysInMonth + day + 1;
        if (actual < 1 || actual > daysInMonth) return null;
        return new DateTime(year, month, actual);
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}

// MARK: - Subscription provider

/// <summary>The outcome of refreshing one calendar subscription.</summary>
public sealed record IcsRefreshResult
{
    /// <summary>True when the feed was fetched (or confirmed unchanged with a 304).</summary>
    public bool Succeeded { get; init; }

    /// <summary>True when the server answered <c>304 Not Modified</c>.</summary>
    public bool NotModified { get; init; }

    /// <summary>True when the returned document came from the on-disk cache.</summary>
    public bool FromCache { get; init; }

    /// <summary>Non-fatal failure text (never contains credentials or full feed URLs).</summary>
    public string? Error { get; init; }

    /// <summary>ETag to persist for the next conditional request.</summary>
    public string? ETag { get; init; }

    /// <summary>Last-Modified header to persist for the next conditional request.</summary>
    public string? LastModified { get; init; }

    /// <summary>Instant of this refresh attempt (UTC).</summary>
    public DateTime FetchedAtUtc { get; init; }

    /// <summary>Raw feed text, when available.</summary>
    public string? IcsText { get; init; }

    /// <summary>The parsed feed, when parsing succeeded.</summary>
    public IcsDocument? Document { get; init; }

    /// <summary>Stable id of the subscription that was refreshed.</summary>
    public string? SubscriptionId { get; init; }

    /// <summary>Number of VEVENTs in the parsed document.</summary>
    public int EventCount => Document?.Events.Count ?? 0;

    /// <summary>True when at least one event was parsed.</summary>
    public bool HasEvents => EventCount > 0;

    /// <summary>Creates a failure result.</summary>
    public static IcsRefreshResult Failure(string error, DateTime? fetchedAtUtc = null) => new()
    {
        Succeeded = false,
        Error = error,
        FetchedAtUtc = fetchedAtUtc ?? DateTime.UtcNow,
    };
}

/// <summary>
/// The Windows calendar bridge: fetches, caches and expands ICS subscriptions. Supports
/// <c>webcal://</c>, <c>https://</c>, <c>http://</c>, <c>file://</c> and local file paths, refreshes with
/// conditional GET (<c>If-None-Match</c>/<c>If-Modified-Since</c>) and always falls back to the last good
/// cached copy when a feed is unreachable. Instances are thread-safe.
/// </summary>
public sealed class IcsCalendarProvider : IDisposable
{
    /// <summary>Accept header advertising iCalendar support.</summary>
    public const string DefaultAcceptHeader = "text/calendar, text/plain;q=0.9, */*;q=0.1";

    /// <summary>Feeds larger than this many characters are rejected instead of parsed.</summary>
    public const int MaxFeedCharacters = 16 * 1024 * 1024;

    private readonly HttpClient _httpClient;
    private readonly string _cacheDirectory;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);
    private bool _disposed;

    /// <summary>
    /// Creates the provider.
    /// </summary>
    /// <param name="httpClient">Optional HTTP client (tests); defaults to the shared Sukun client.</param>
    /// <param name="cacheDirectory">Optional cache directory; defaults to <c>%LOCALAPPDATA%\Sukun\ics-cache</c>.</param>
    public IcsCalendarProvider(HttpClient? httpClient = null, string? cacheDirectory = null)
    {
        _httpClient = httpClient ?? IntegrationsHttpClient.Shared;
        _cacheDirectory = cacheDirectory ?? DefaultCacheDirectory;
        TryCreateDirectory();
    }

    /// <summary>Default on-disk cache directory for downloaded feeds.</summary>
    public static string DefaultCacheDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Sukun",
        "ics-cache");

    /// <summary>Directory holding the cached feeds and their metadata.</summary>
    public string CacheDirectory => _cacheDirectory;

    /// <summary>
    /// Zone used for floating date-times and all-day dates when the feed has no
    /// <c>X-WR-TIMEZONE</c>. Null means the machine's local zone.
    /// </summary>
    public TimeZoneInfo? DefaultTimeZone { get; init; }

    /// <summary>Per-request timeout for feed downloads (default 25 seconds).</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(25);

    /// <summary>
    /// Refreshes one subscription and returns its parsed document, updating the subscription's cache
    /// metadata (<see cref="IcsSubscriptionPreference.ETag"/>, <c>LastModified</c>, <c>LastFetchedUtc</c>,
    /// <c>LastError</c>) in place. Network and IO failures never throw; they are reported in the result.
    /// </summary>
    public async Task<IcsRefreshResult> RefreshAsync(
        IcsSubscriptionPreference subscription,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        ThrowIfDisposed();
        subscription.Normalize();

        if (!subscription.IsUsable)
        {
            return IcsRefreshResult.Failure("The calendar subscription has no URL.");
        }

        var gate = _gates.GetOrAdd(subscription.StableKey, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RefreshCoreAsync(subscription, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Refreshes a subscription and expands its events into the requested UTC window.
    /// Returns an empty list when the feed cannot be read or contains no matching events.
    /// </summary>
    public async Task<IReadOnlyList<CalendarEventSummary>> FetchEventsAsync(
        IcsSubscriptionPreference subscription,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        var refresh = await RefreshAsync(subscription, cancellationToken).ConfigureAwait(false);
        if (refresh.Document is null) return Array.Empty<CalendarEventSummary>();
        return ParseEvents(refresh.Document, fromUtc, toUtc);
    }

    /// <summary>Fetches and expands every enabled subscription in parallel (failures are isolated).</summary>
    public async Task<IReadOnlyList<CalendarEventSummary>> FetchAllAsync(
        IntegrationPreferences preferences,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ThrowIfDisposed();

        var subscriptions = preferences.EnabledSubscriptions.ToArray();
        if (subscriptions.Length == 0) return Array.Empty<CalendarEventSummary>();

        var tasks = subscriptions
            .Select(subscription => FetchSafeAsync(subscription, fromUtc, toUtc, cancellationToken))
            .ToArray();
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.SelectMany(static items => items).ToArray();
    }

    /// <summary>Drops the cached copy and conditional-request metadata for a subscription.</summary>
    public void InvalidateCache(IcsSubscriptionPreference subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var key = subscription.StableKey;
        TryDelete(CachePathFor(key));
        TryDelete(MetadataPathFor(key));
        subscription.ETag = null;
        subscription.LastModified = null;
        subscription.LastFetchedUtc = null;
        subscription.LastError = null;
    }

    /// <summary>
    /// Marks a subscription as refreshed without touching the disk caches: used when a subscription is
    /// disabled but its metadata must be cleared.
    /// </summary>
    public void ResetRefreshState(IcsSubscriptionPreference subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        subscription.LastError = null;
        subscription.LastFetchedUtc = null;
    }

    /// <summary>Expands a parsed document into classified <see cref="CalendarEventSummary"/> values.</summary>
    public static IReadOnlyList<CalendarEventSummary> ParseEvents(
        IcsDocument document,
        DateTime fromUtc,
        DateTime toUtc)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Modified instances (RECURRENCE-ID) replace the occurrence they point at, so the master series
        // must not also emit the original slot.
        var replacedInstances = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
        foreach (var candidate in document.Events)
        {
            if (candidate.RecurrenceId is not { } recurrenceId) continue;
            var uid = string.IsNullOrWhiteSpace(candidate.Uid) ? FallbackUid(candidate) : candidate.Uid.Trim();
            if (!replacedInstances.TryGetValue(uid, out var slots))
            {
                slots = new HashSet<long>();
                replacedInstances[uid] = slots;
            }

            slots.Add(recurrenceId.ToUtc().Ticks);
        }

        var results = new List<CalendarEventSummary>();
        foreach (var icsEvent in document.Events)
        {
            if (icsEvent.IsCancelled) continue;

            var uid = string.IsNullOrWhiteSpace(icsEvent.Uid) ? FallbackUid(icsEvent) : icsEvent.Uid.Trim();
            var uidKey = IcsSubscriptionPreference.ShortHash(uid);
            var busy = !icsEvent.IsTransparent;
            replacedInstances.TryGetValue(uid, out var replacedSlots);

            foreach (var occurrence in IcsExpander.Expand(icsEvent, fromUtc, toUtc))
            {
                if (replacedSlots is not null && replacedSlots.Contains(occurrence.StartUtc.Ticks)) continue;

                var title = string.IsNullOrWhiteSpace(icsEvent.Summary) ? "Calendar Event" : icsEvent.Summary.Trim();
                var duration = occurrence.EndUtc - occurrence.StartUtc;
                var (classification, load) = CalendarClassificationRules.Classify(
                    title,
                    icsEvent.AttendeeCount,
                    duration,
                    icsEvent.IsTransparent,
                    occurrence.IsAllDay);

                results.Add(new CalendarEventSummary
                {
                    Id = $"ics:{uidKey}:{occurrence.StartUtc:yyyyMMdd'T'HHmmss'Z'}",
                    Title = title,
                    StartDate = occurrence.StartUtc,
                    EndDate = occurrence.EndUtc,
                    IsAllDay = occurrence.IsAllDay,
                    IsBusy = busy && !occurrence.IsAllDay,
                    Source = CalendarSource.IcsSubscription,
                    Classification = classification,
                    Load = load,
                });
            }
        }

        return results
            .OrderBy(static item => item.StartDate)
            .ThenBy(static item => item.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>Parses raw feed text and expands it into classified summaries.</summary>
    public static IReadOnlyList<CalendarEventSummary> ParseEvents(
        string icsText,
        DateTime fromUtc,
        DateTime toUtc,
        TimeZoneInfo? defaultTimeZone = null) =>
        ParseEvents(IcsParser.Parse(icsText, defaultTimeZone), fromUtc, toUtc);

    /// <summary>
    /// Normalizes a feed URL: trims whitespace and upgrades <c>webcal://</c> to <c>https://</c>.
    /// </summary>
    public static string NormalizeFeedUrl(string? url)
    {
        var trimmed = (url ?? string.Empty).Trim();
        if (trimmed.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
        {
            return "https://" + trimmed["webcal://".Length..];
        }

        if (trimmed.StartsWith("webcals://", StringComparison.OrdinalIgnoreCase))
        {
            return "https://" + trimmed["webcals://".Length..];
        }

        return trimmed;
    }

    /// <summary>True when a URL is a fetchable feed or a readable local file.</summary>
    public static bool IsSupportedUrl(string? url)
    {
        var normalized = NormalizeFeedUrl(url);
        if (normalized.Length == 0) return false;
        if (TryBuildHttpUri(normalized, out _)) return true;
        return TryResolveLocalPath(normalized, out _);
    }

    /// <summary>
    /// Resolves a local feed reference (<c>file://</c>, an absolute path, or an existing relative path).
    /// HTTP(S) and webcal URLs return false.
    /// </summary>
    public static bool TryResolveLocalPath(string? url, out string path)
    {
        path = string.Empty;
        var normalized = NormalizeFeedUrl(url);
        if (normalized.Length == 0) return false;
        if (normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (normalized.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(normalized, UriKind.Absolute, out var fileUri)) return false;
            var localPath = fileUri.LocalPath;
            if (localPath.Length == 0) return false;
            path = localPath;
            return File.Exists(path);
        }

        var candidate = normalized;
        if (candidate.StartsWith("~/", StringComparison.Ordinal))
        {
            candidate = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), candidate[2..]);
        }

        try
        {
            if (!File.Exists(candidate)) return false;
            path = Path.GetFullPath(candidate);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private async Task<IcsRefreshResult> RefreshCoreAsync(
        IcsSubscriptionPreference subscription,
        CancellationToken cancellationToken)
    {
        var key = subscription.StableKey;
        var metadata = ReadMetadata(key);
        var etag = subscription.ETag ?? metadata?.ETag;
        var lastModified = subscription.LastModified ?? metadata?.LastModified;
        var fetchedAt = DateTime.UtcNow;

        // Conditional requests are only safe when the cached copy they would revalidate still exists.
        string? cachedFeed = null;
        if (!string.IsNullOrEmpty(etag) || !string.IsNullOrEmpty(lastModified))
        {
            cachedFeed = ReadCachedFeed(key);
            if (cachedFeed is null)
            {
                etag = null;
                lastModified = null;
            }
        }

        string? text = null;
        string? error = null;
        var succeeded = false;
        var notModified = false;
        var newEtag = etag;
        var newLastModified = lastModified;

        if (TryResolveLocalPath(subscription.Url, out var localPath))
        {
            try
            {
                var content = await File.ReadAllTextAsync(localPath, cancellationToken).ConfigureAwait(false);
                if (content.Length > MaxFeedCharacters)
                {
                    error = "The calendar file is too large to import.";
                }
                else
                {
                    var fileEtag = "W/\"" + IcsSubscriptionPreference.ShortHash(content) + "\"";
                    newLastModified = File.GetLastWriteTimeUtc(localPath).ToString("R", CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(etag) && string.Equals(etag, fileEtag, StringComparison.Ordinal))
                    {
                        notModified = true;
                        succeeded = true;
                    }
                    else
                    {
                        text = content;
                        newEtag = fileEtag;
                        succeeded = true;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                error = "The local calendar file could not be read.";
            }
        }
        else if (TryBuildHttpUri(subscription.Url, out var uri))
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.Accept.Clear();
                request.Headers.Accept.ParseAdd(DefaultAcceptHeader);
                if (!string.IsNullOrEmpty(etag))
                {
                    request.Headers.TryAddWithoutValidation("If-None-Match", etag);
                }

                if (!string.IsNullOrEmpty(lastModified))
                {
                    request.Headers.TryAddWithoutValidation("If-Modified-Since", lastModified);
                }

                using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutSource.CancelAfter(RequestTimeout);
                using var response = await _httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token)
                    .ConfigureAwait(false);

                var status = (int)response.StatusCode;
                if (status == 304)
                {
                    notModified = true;
                    succeeded = true;
                    newEtag = response.Headers.ETag?.ToString() ?? etag;
                    newLastModified = response.Content.Headers.LastModified?.ToString("R", CultureInfo.InvariantCulture) ?? lastModified;
                }
                else if (status is >= 200 and < 300)
                {
                    if (response.Content.Headers.ContentLength is > MaxFeedCharacters)
                    {
                        error = "The calendar feed is too large to import.";
                    }
                    else
                    {
                        var content = await response.Content.ReadAsStringAsync(timeoutSource.Token).ConfigureAwait(false);
                        if (content.Length > MaxFeedCharacters)
                        {
                            error = "The calendar feed is too large to import.";
                        }
                        else
                        {
                            text = content;
                            succeeded = true;
                            newEtag = response.Headers.ETag?.ToString() ?? etag;
                            newLastModified = response.Content.Headers.LastModified?.ToString("R", CultureInfo.InvariantCulture) ?? lastModified;
                        }
                    }
                }
                else
                {
                    error = $"The calendar feed returned HTTP {status}.";
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                error = "The calendar feed request timed out.";
            }
            catch (HttpRequestException)
            {
                error = "The calendar feed could not be reached.";
            }
        }
        else
        {
            error = "Unsupported calendar URL. Use webcal://, https://, http://, file:// or a local file path.";
        }

        if (notModified && text is null)
        {
            text = cachedFeed ?? ReadCachedFeed(key);
        }
        else if (!succeeded && text is null)
        {
            text = ReadCachedFeed(key);
        }

        IcsDocument? document = null;
        if (text is not null)
        {
            try
            {
                document = IcsParser.Parse(text, DefaultTimeZone ?? TimeZoneInfo.Local);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException or InvalidOperationException)
            {
                error = "The calendar feed could not be parsed.";
            }
        }

        if (succeeded && text is not null && !notModified)
        {
            WriteCachedFeed(key, text);
        }

        if (succeeded || notModified)
        {
            subscription.ETag = newEtag;
            subscription.LastModified = newLastModified;
            subscription.LastFetchedUtc = fetchedAt;
            subscription.LastError = null;
            WriteMetadata(key, new IcsCacheMetadata
            {
                Url = subscription.Url,
                ETag = newEtag,
                LastModified = newLastModified,
                FetchedAtUtc = fetchedAt,
                Name = subscription.DisplayName,
            });
        }
        else
        {
            subscription.LastError = error;
        }

        return new IcsRefreshResult
        {
            Succeeded = succeeded,
            NotModified = notModified,
            FromCache = text is not null && (notModified || !succeeded),
            Error = error,
            ETag = newEtag,
            LastModified = newLastModified,
            FetchedAtUtc = fetchedAt,
            IcsText = text,
            Document = document,
            SubscriptionId = subscription.Id,
        };
    }

    private async Task<IReadOnlyList<CalendarEventSummary>> FetchSafeAsync(
        IcsSubscriptionPreference subscription,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            return await FetchEventsAsync(subscription, fromUtc, toUtc, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidOperationException or ArgumentException or JsonException or NotSupportedException)
        {
            subscription.LastError = ex.Message;
            return Array.Empty<CalendarEventSummary>();
        }
    }

    private static string FallbackUid(IcsEvent icsEvent) =>
        $"no-uid:{icsEvent.Start.ToUtc().Ticks}:{icsEvent.Summary}";

    private static bool TryBuildHttpUri(string? url, out Uri uri)
    {
        uri = null!;
        var normalized = NormalizeFeedUrl(url);
        if (normalized.Length == 0) return false;
        if (!normalized.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !normalized.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var parsed) || parsed is null) return false;
        if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps) return false;
        uri = parsed;
        return true;
    }

    private string CachePathFor(string key) => Path.Combine(_cacheDirectory, key + ".ics");

    private string MetadataPathFor(string key) => Path.Combine(_cacheDirectory, key + ".meta.json");

    private string? ReadCachedFeed(string key)
    {
        try
        {
            var path = CachePathFor(key);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private void WriteCachedFeed(string key, string text)
    {
        TryCreateDirectory();
        WriteAtomically(CachePathFor(key), text);
    }

    private void WriteMetadata(string key, IcsCacheMetadata metadata)
    {
        TryCreateDirectory();
        try
        {
            WriteAtomically(MetadataPathFor(key), JsonSerializer.Serialize(metadata, SukunJson.Options));
        }
        catch (JsonException)
        {
            // Cache metadata is best effort only.
        }
    }

    private IcsCacheMetadata? ReadMetadata(string key)
    {
        try
        {
            var path = MetadataPathFor(key);
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            return string.IsNullOrWhiteSpace(json)
                ? null
                : JsonSerializer.Deserialize<IcsCacheMetadata>(json, SukunJson.Options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static void WriteAtomically(string path, string content)
    {
        try
        {
            var tempPath = path + ".tmp";
            File.WriteAllText(tempPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // The feed still works for this session; the cache is an optimization.
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Best effort only.
        }
    }

    private void TryCreateDirectory()
    {
        try
        {
            Directory.CreateDirectory(_cacheDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Retried lazily on the next write.
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var gate in _gates.Values)
        {
            gate.Dispose();
        }

        _gates.Clear();
    }

    private sealed class IcsCacheMetadata
    {
        public string? Url { get; set; }
        public string? ETag { get; set; }
        public string? LastModified { get; set; }
        public DateTime FetchedAtUtc { get; set; }
        public string? Name { get; set; }
    }
}
