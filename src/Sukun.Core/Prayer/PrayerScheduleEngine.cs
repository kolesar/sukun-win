using Sukun.Core.Localization;
namespace Sukun.Core.Prayer;

/// <summary>
/// Converts between absolute instants (UTC) and a location's civil clock.
/// All prayer times inside Sukun are absolute `DateTimeKind.Utc` instants; display formatting
/// converts them through the active location's <see cref="TimeZoneInfo"/>.
/// </summary>
public static class PrayerTime
{
    public static DateTime ToUtc(DateTime localWallClock, TimeZoneInfo timeZone)
    {
        var wall = DateTime.SpecifyKind(localWallClock, DateTimeKind.Unspecified);
        if (timeZone.IsInvalidTime(wall))
        {
            // Spring-forward gap: shift into the first valid instant after the gap.
            wall = wall.AddHours(1);
        }
        var offset = timeZone.IsAmbiguousTime(wall)
            ? timeZone.GetAmbiguousTimeOffsets(wall).Max()
            : timeZone.GetUtcOffset(wall);
        return DateTime.SpecifyKind(wall - offset, DateTimeKind.Utc);
    }

    public static DateTime FromUtc(DateTime utc, TimeZoneInfo timeZone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), timeZone);

    public static DateTime LocalToday(DateTime utc, TimeZoneInfo timeZone) => FromUtc(utc, timeZone).Date;

    public static DateTime StartOfDayUtc(DateTime utc, TimeZoneInfo timeZone) =>
        ToUtc(LocalToday(utc, timeZone), timeZone);

    /// <summary>Civil time-of-day on the same local date as <paramref name="utcReference"/>, as UTC.</summary>
    public static DateTime OnLocalDay(DateTime utcReference, int hour, int minute, TimeZoneInfo timeZone)
    {
        var day = LocalToday(utcReference, timeZone);
        return ToUtc(day.AddHours(hour).AddMinutes(minute), timeZone);
    }

    public static DateTime OnLocalDay(DateTime utcReference, TimeSpan timeOfDay, TimeZoneInfo timeZone) =>
        OnLocalDay(utcReference, (int)timeOfDay.TotalHours, timeOfDay.Minutes, timeZone);

    public static bool IsDaylightSavingTime(DateTime utc, TimeZoneInfo timeZone) =>
        timeZone.IsDaylightSavingTime(FromUtc(utc, timeZone));

    public static DateTime? ParseIsoUtc(string? value) =>
        DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
            out var parsed)
            ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
            : null;
}

/// <summary>
/// Deterministic engine that resolves custom prayer rules (seasonal Dhuhr, sunrise-relative Fajr),
/// tracks prayer windows, and delivers smart, context-aware prayer notifications.
/// </summary>
public sealed class PrayerScheduleEngine
{
    private readonly HashSet<PrayerName> _completedPrayersToday = new();
    private string _completedDateKey = string.Empty;
    private readonly HashSet<string> _firedAlertKeys = new();
    private readonly Dictionary<string, DateTime> _typingDeferralStartedAt = new();
    private readonly Dictionary<PrayerName, DateTime> _snoozedPrayerUntil = new();

    public IReadOnlySet<PrayerName> CompletedPrayersToday => _completedPrayersToday;
    public string CompletedDateKey => _completedDateKey;

    public void RestoreCompletedPrayers(IEnumerable<PrayerName> prayers, string dateKey)
    {
        if (string.IsNullOrEmpty(dateKey)) return;
        _completedDateKey = dateKey;
        _completedPrayersToday.Clear();
        foreach (var prayer in prayers) _completedPrayersToday.Add(prayer);
    }

    // MARK: - Schedule resolution

    /// <summary>Applies user custom rules onto raw times while honoring valid prayer window bounds.</summary>
    public DailyPrayerSchedule ResolveDailySchedule(
        RawDailyPrayerTimes raw,
        PrayerPreferences preferences,
        RawDailyPrayerTimes? tomorrowRaw = null)
    {
        var timeZone = preferences.EffectiveTimeZone;
        var isDst = PrayerTime.IsDaylightSavingTime(raw.Dhuhr, timeZone);
        var nextDayFajr = tomorrowRaw?.Fajr ?? raw.Fajr.AddHours(24);

        var windowEnds = new Dictionary<PrayerName, DateTime>
        {
            [PrayerName.Fajr] = raw.Sunrise,
            [PrayerName.Sunrise] = raw.Dhuhr,
            [PrayerName.Dhuhr] = raw.Asr,
            [PrayerName.Asr] = raw.Maghrib,
            [PrayerName.Maghrib] = raw.Isha,
            [PrayerName.Isha] = nextDayFajr,
        };

        var entries = new List<ResolvedPrayerEntry>();
        foreach (var prayer in PrayerNameInfo.All)
        {
            var official = raw.Time(prayer);
            var windowEnd = windowEnds.TryGetValue(prayer, out var end) ? end : official.AddHours(1);
            var rule = preferences.CustomRule(prayer);

            var effective = official;
            var wasClamped = false;

            switch (rule.Mode)
            {
                case PrayerRuleMode.Standard:
                    effective = official;
                    break;

                case PrayerRuleMode.SeasonalFixed:
                {
                    var hour = isDst ? rule.SummerHour : rule.WinterHour;
                    var minute = isDst ? rule.SummerMinute : rule.WinterMinute;
                    var candidate = PrayerTime.OnLocalDay(raw.Dhuhr, hour, minute, timeZone);
                    if (rule.ClampToEarliestValid && candidate < official)
                    {
                        // Never trigger a prayer reminder before its valid astronomical start
                        effective = official;
                        wasClamped = true;
                    }
                    else if (candidate >= windowEnd)
                    {
                        effective = windowEnd.AddMinutes(-1);
                        wasClamped = true;
                    }
                    else
                    {
                        effective = candidate;
                    }
                    break;
                }

                case PrayerRuleMode.BeforeSunrise:
                {
                    if (prayer == PrayerName.Fajr)
                    {
                        var candidate = raw.Sunrise.AddMinutes(-rule.MinutesBeforeSunrise);
                        if (rule.ClampToEarliestValid && candidate < official)
                        {
                            effective = official;
                            wasClamped = true;
                        }
                        else if (candidate >= raw.Sunrise)
                        {
                            effective = raw.Sunrise.AddMinutes(-1);
                            wasClamped = true;
                        }
                        else
                        {
                            effective = candidate;
                        }
                    }
                    else
                    {
                        effective = official;
                    }
                    break;
                }

                case PrayerRuleMode.OffsetMinutes:
                {
                    var candidate = official.AddMinutes(rule.OffsetMinutes);
                    if (rule.OffsetMinutes >= 0 && candidate >= windowEnd)
                    {
                        effective = windowEnd.AddMinutes(-1);
                        wasClamped = true;
                    }
                    else if (rule.OffsetMinutes < 0)
                    {
                        // Explicit negative offsets allow earlier personal reminders without silent clamping.
                        var minBound = PrayerTime.StartOfDayUtc(raw.Dhuhr, timeZone);
                        if (candidate < minBound)
                        {
                            effective = minBound;
                            wasClamped = true;
                        }
                        else
                        {
                            effective = candidate;
                        }
                    }
                    else
                    {
                        effective = candidate;
                    }
                    break;
                }
            }

            entries.Add(new ResolvedPrayerEntry(
                prayer,
                official,
                effective,
                windowEnd,
                rule,
                wasClamped,
                isDst));
        }

        return new DailyPrayerSchedule(raw.DateKey, raw.LocationLabel, raw.Source, entries);
    }

    // MARK: - Live status snapshot

    public PrayerStatusSnapshot StatusSnapshot(
        DateTime nowUtc,
        DailyPrayerSchedule? today,
        DailyPrayerSchedule? tomorrow,
        DailyPrayerSchedule? yesterday = null,
        PrayerPreferences? preferences = null)
    {
        RolloverDayIfNeeded(nowUtc, today?.DateKey, preferences?.EffectiveTimeZone);
        if (today is null) return PrayerStatusSnapshot.Empty;

        var obligatory = today.ObligatoryEntries;

        // Between midnight and today's Fajr, carry over the overnight Isha window cleanly.
        var currentWindow = obligatory.FirstOrDefault(e => nowUtc >= e.OfficialStart && nowUtc < e.WindowEnd);
        currentWindow ??= OvernightIshaEntry(nowUtc, today, yesterday);

        var windowProgress = 0.0;
        TimeSpan? timeRemaining = null;
        if (currentWindow is not null)
        {
            var total = Math.Max(1, (currentWindow.WindowEnd - currentWindow.OfficialStart).TotalSeconds);
            var elapsed = Math.Max(0, (nowUtc - currentWindow.OfficialStart).TotalSeconds);
            windowProgress = Math.Min(1.0, elapsed / total);
            timeRemaining = currentWindow.WindowEnd - nowUtc;
            if (timeRemaining < TimeSpan.Zero) timeRemaining = TimeSpan.Zero;
        }

        var nextEntry = obligatory.FirstOrDefault(e => e.EffectiveTime > nowUtc)
                        ?? tomorrow?.ObligatoryEntries.FirstOrDefault();
        var timeUntilNext = nextEntry is null ? (TimeSpan?)null : Max(TimeSpan.Zero, nextEntry.EffectiveTime - nowUtc);

        return new PrayerStatusSnapshot
        {
            CurrentWindow = currentWindow,
            NextPrayer = nextEntry,
            TimeUntilNextPrayer = timeUntilNext,
            TimeRemainingInCurrentWindow = timeRemaining,
            CurrentWindowProgress = windowProgress,
            CompletedPrayersToday = _completedPrayersToday.ToHashSet(),
            LocationLabel = today.LocationLabel,
            Source = today.Source,
        };
    }

    // MARK: - Smart adaptive notification evaluation

    /// <summary>
    /// Decides whether a prayer alert fires now, honoring typing-lull breakpoints, meeting quiet mode,
    /// and urgent window-closing escalation. Returns null when nothing should be shown.
    /// </summary>
    public PrayerNotificationEvent? EvaluateAlert(
        DateTime nowUtc,
        SignalSnapshot snapshot,
        DailyPrayerSchedule? today,
        DailyPrayerSchedule? tomorrow,
        PrayerPreferences preferences,
        DailyPrayerSchedule? yesterday = null,
        int waitForInputLullSeconds = 5)
    {
        if (!preferences.IsEnabled || today is null) return null;
        RolloverDayIfNeeded(nowUtc, today.DateKey, preferences.EffectiveTimeZone);

        var isBusyInMeetingOrFocus = IsUserInBusyContext(snapshot);

        // 1. Snoozed prayers whose timer elapsed
        foreach (var (prayer, snoozeUntil) in _snoozedPrayerUntil.ToList())
        {
            if (nowUtc < snoozeUntil) continue;
            _snoozedPrayerUntil.Remove(prayer);
            if (_completedPrayersToday.Contains(prayer)) continue;
            var entry = today.Entry(prayer);
            if (entry is null) continue;
            return MakeEvent(
                entry,
                nowUtc >= entry.EffectiveTime ? PrayerAlertKind.PrayerEntered : PrayerAlertKind.PrePrayer,
                nowUtc, isBusyInMeetingOrFocus, preferences);
        }

        // 2. Urgent closing window
        var urgentSeconds = Math.Max(5, preferences.UrgentWindowEndingMinutes) * 60.0;
        if (OvernightIshaEntry(nowUtc, today, yesterday) is { } overnight)
        {
            var remaining = (overnight.WindowEnd - nowUtc).TotalSeconds;
            if (remaining > 0 && remaining <= urgentSeconds)
            {
                var overnightDateKey = yesterday?.DateKey ?? $"{today.DateKey}-overnight";
                var key = AlertKey(overnightDateKey, PrayerName.Isha, PrayerAlertKind.WindowClosingUrgent);
                if (_firedAlertKeys.Add(key))
                {
                    return MakeEvent(overnight, PrayerAlertKind.WindowClosingUrgent, nowUtc, isBusyInMeetingOrFocus, preferences);
                }
            }
        }

        foreach (var entry in today.ObligatoryEntries)
        {
            if (_completedPrayersToday.Contains(entry.Prayer)) continue;
            var remaining = (entry.WindowEnd - nowUtc).TotalSeconds;
            if (remaining > 0 && remaining <= urgentSeconds && nowUtc >= entry.EffectiveTime)
            {
                var key = AlertKey(today.DateKey, entry.Prayer, PrayerAlertKind.WindowClosingUrgent);
                if (_firedAlertKeys.Add(key))
                {
                    return MakeEvent(entry, PrayerAlertKind.WindowClosingUrgent, nowUtc, isBusyInMeetingOrFocus, preferences);
                }
            }
        }

        // 3. Prayer time arrival (within a 3-minute catch-up window)
        foreach (var entry in today.ObligatoryEntries)
        {
            if (_completedPrayersToday.Contains(entry.Prayer)) continue;
            var sinceEffective = (nowUtc - entry.EffectiveTime).TotalSeconds;
            if (sinceEffective is >= 0 and <= 180)
            {
                var key = AlertKey(today.DateKey, entry.Prayer, PrayerAlertKind.PrayerEntered);
                if (!_firedAlertKeys.Contains(key))
                {
                    if (ShouldDeferForTypingLull(key, nowUtc, snapshot, preferences,
                            waitForInputLullSeconds, 45, isBusyInMeetingOrFocus))
                    {
                        return null;
                    }
                    _firedAlertKeys.Add(key);
                    return MakeEvent(entry, PrayerAlertKind.PrayerEntered, nowUtc, isBusyInMeetingOrFocus, preferences);
                }
            }
        }

        // 4. Pre-prayer reminder
        if (preferences.PrePrayerReminderMinutes > 0)
        {
            var leadSeconds = preferences.PrePrayerReminderMinutes * 60.0;
            var candidates = today.ObligatoryEntries
                .Select(e => (Entry: e, IsTomorrow: false, DateKey: today.DateKey))
                .ToList();
            if (tomorrow?.ObligatoryEntries.FirstOrDefault() is { } tomorrowFirst)
            {
                candidates.Add((tomorrowFirst, true, tomorrow.DateKey));
            }

            foreach (var candidate in candidates)
            {
                var entry = candidate.Entry;
                if (!candidate.IsTomorrow && _completedPrayersToday.Contains(entry.Prayer)) continue;

                var untilEffective = (entry.EffectiveTime - nowUtc).TotalSeconds;
                if (untilEffective > 60 && untilEffective <= leadSeconds)
                {
                    var key = AlertKey(candidate.DateKey, entry.Prayer, PrayerAlertKind.PrePrayer);
                    if (!_firedAlertKeys.Contains(key))
                    {
                        if (ShouldDeferForTypingLull(key, nowUtc, snapshot, preferences,
                                waitForInputLullSeconds, 90, isBusyInMeetingOrFocus))
                        {
                            return null;
                        }
                        _firedAlertKeys.Add(key);
                        return MakeEvent(entry, PrayerAlertKind.PrePrayer, nowUtc, isBusyInMeetingOrFocus, preferences);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>True when an upcoming prayer is imminent enough that a stretch prompt should yield.</summary>
    public bool ShouldDeferStretchForImminentPrayer(
        DateTime nowUtc,
        DailyPrayerSchedule? today,
        DailyPrayerSchedule? tomorrow,
        PrayerPreferences preferences)
    {
        if (!preferences.IsEnabled || preferences.DeferStretchMinutesBeforePrayer <= 0) return false;
        RolloverDayIfNeeded(nowUtc, today?.DateKey, preferences.EffectiveTimeZone);
        if (today is null) return false;

        var nextToday = today.ObligatoryEntries.FirstOrDefault(e => e.EffectiveTime > nowUtc);
        if (nextToday is not null)
        {
            if (_completedPrayersToday.Contains(nextToday.Prayer)) return false;
            var until = Max(TimeSpan.Zero, nextToday.EffectiveTime - nowUtc);
            return until.TotalSeconds <= preferences.DeferStretchMinutesBeforePrayer * 60.0;
        }

        // The next prayer belongs to tomorrow's schedule — never suppress using today's completed set.
        if (tomorrow?.ObligatoryEntries.FirstOrDefault() is { } tomorrowNext)
        {
            var until = Max(TimeSpan.Zero, tomorrowNext.EffectiveTime - nowUtc);
            return until.TotalSeconds <= preferences.DeferStretchMinutesBeforePrayer * 60.0;
        }

        return false;
    }

    // MARK: - User actions

    public void MarkPrayerCompleted(PrayerName prayer, DateTime? nowUtc = null, string? dateKey = null)
    {
        RolloverDayIfNeeded(nowUtc ?? DateTime.UtcNow, dateKey);
        _completedPrayersToday.Add(prayer);
        _snoozedPrayerUntil.Remove(prayer);
    }

    public void TogglePrayerCompleted(PrayerName prayer, DateTime? nowUtc = null, string? dateKey = null)
    {
        RolloverDayIfNeeded(nowUtc ?? DateTime.UtcNow, dateKey);
        if (!_completedPrayersToday.Remove(prayer))
        {
            _completedPrayersToday.Add(prayer);
            _snoozedPrayerUntil.Remove(prayer);
        }
    }

    public void SnoozePrayer(PrayerName prayer, int minutes, DateTime? nowUtc = null)
    {
        var clamped = Math.Clamp(minutes, 1, 60);
        _snoozedPrayerUntil[prayer] = (nowUtc ?? DateTime.UtcNow).AddMinutes(clamped);
    }

    public void ResetAlertsForScheduleChange()
    {
        _firedAlertKeys.Clear();
        _typingDeferralStartedAt.Clear();
    }

    // MARK: - Helpers

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a >= b ? a : b;

    private ResolvedPrayerEntry? OvernightIshaEntry(
        DateTime nowUtc,
        DailyPrayerSchedule today,
        DailyPrayerSchedule? yesterday)
    {
        var todayFajr = today.Entry(PrayerName.Fajr);
        if (todayFajr is null || nowUtc >= todayFajr.OfficialStart) return null;

        if (yesterday?.Entry(PrayerName.Isha) is { } yesterdayIsha)
        {
            return yesterdayIsha with { WindowEnd = todayFajr.OfficialStart };
        }

        var estimatedStart = today.Entry(PrayerName.Isha)?.OfficialStart.AddHours(-24)
                             ?? todayFajr.OfficialStart.AddHours(-6);
        return new ResolvedPrayerEntry(
            PrayerName.Isha,
            estimatedStart,
            estimatedStart,
            todayFajr.OfficialStart,
            PrayerCustomRule.Standard(),
            false,
            todayFajr.IsDaylightSavingTime);
    }

    private static bool IsUserInBusyContext(SignalSnapshot snapshot)
    {
        if (snapshot.IsMicrophoneActive || snapshot.IsCameraActive
            || snapshot.IsFullScreenPresentation || snapshot.IsFocusModeActive)
        {
            return true;
        }
        if (snapshot.TeamsPresence?.IsInCallOrBusy == true) return true;
        return snapshot.ActiveCalendarEvents.Any(e =>
            e.IsActiveAt(snapshot.Now) && e.Classification != EventClassification.PersonalOrAway);
    }

    private bool ShouldDeferForTypingLull(
        string key,
        DateTime nowUtc,
        SignalSnapshot snapshot,
        PrayerPreferences preferences,
        int waitForInputLullSeconds,
        double maxDeferralSeconds,
        bool isBusy)
    {
        if (!preferences.SmartAdaptiveNotifications || isBusy) return false;
        var threshold = Math.Max(1, waitForInputLullSeconds);
        if (snapshot.HidIdleSeconds >= threshold)
        {
            _typingDeferralStartedAt.Remove(key);
            return false;
        }

        if (!_typingDeferralStartedAt.TryGetValue(key, out var startedAt))
        {
            startedAt = nowUtc;
            _typingDeferralStartedAt[key] = startedAt;
        }

        if ((nowUtc - startedAt).TotalSeconds >= maxDeferralSeconds)
        {
            _typingDeferralStartedAt.Remove(key);
            return false;
        }

        return true;
    }

    private PrayerNotificationEvent MakeEvent(
        ResolvedPrayerEntry entry,
        PrayerAlertKind alertKind,
        DateTime nowUtc,
        bool isBusy,
        PrayerPreferences preferences)
    {
        var timeZone = preferences.EffectiveTimeZone;
        var effectiveText = PrayerTime.FromUtc(entry.EffectiveTime, timeZone).ToString("HH:mm");
        var officialText = PrayerTime.FromUtc(entry.OfficialStart, timeZone).ToString("HH:mm");

        var quietInMeeting = preferences.SmartAdaptiveNotifications
                             && preferences.QuietDuringMeetingsUntilUrgent
                             && isBusy
                             && alertKind != PrayerAlertKind.WindowClosingUrgent;

        var shouldPlaySound = preferences.PlayPrayerChime && !quietInMeeting;

        string headline;
        string detail;

        switch (alertKind)
        {
            case PrayerAlertKind.PrePrayer:
            {
                var mins = Math.Max(1, (int)Math.Round((entry.EffectiveTime - nowUtc).TotalMinutes, MidpointRounding.AwayFromZero));
                headline = Loc.T("prayerAlert.preHeadline", entry.Prayer.DisplayName(), mins, effectiveText);
                detail = entry.IsCustomized
                    ? Loc.T("prayerAlert.preDetailCustom", officialText)
                    : Loc.T("prayerAlert.preDetailStandard");
                break;
            }

            case PrayerAlertKind.PrayerEntered:
                headline = Loc.T("prayerAlert.enteredHeadline", entry.Prayer.DisplayName(), effectiveText);
                if (entry.WasClampedToValidWindow)
                {
                    detail = Loc.T("prayerAlert.clamped", officialText);
                }
                else if (entry.IsCustomized)
                {
                    detail = Loc.T("prayerAlert.customEntered", officialText);
                }
                else
                {
                    detail = Loc.T("prayerAlert.entered");
                }
                break;

            default:
            {
                var minsLeft = Math.Max(1, (int)Math.Round((entry.WindowEnd - nowUtc).TotalMinutes, MidpointRounding.AwayFromZero));
                headline = Loc.T("prayerAlert.urgentHeadline", entry.Prayer.DisplayName(), minsLeft);
                detail = Loc.T("prayerAlert.urgentDetail");
                break;
            }
        }

        return new PrayerNotificationEvent(
            entry.Prayer, alertKind, entry, headline, detail, shouldPlaySound, quietInMeeting);
    }

    private static string AlertKey(string dateKey, PrayerName prayer, PrayerAlertKind kind) =>
        $"{dateKey}-{prayer.ToRaw()}-{kind.ToRaw()}";

    private void RolloverDayIfNeeded(DateTime nowUtc, string? dateKey, TimeZoneInfo? timeZone = null)
    {
        string key;
        if (!string.IsNullOrEmpty(dateKey))
        {
            key = dateKey;
        }
        else if (timeZone is not null)
        {
            key = DateKey.For(PrayerTime.FromUtc(nowUtc, timeZone));
        }
        else
        {
            key = DateKey.For(nowUtc);
        }

        if (_completedDateKey == key) return;
        _completedDateKey = key;
        _completedPrayersToday.Clear();
        _firedAlertKeys.Clear();
        _typingDeferralStartedAt.Clear();
        _snoozedPrayerUntil.Clear();
    }
}
