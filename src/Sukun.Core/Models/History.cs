namespace Sukun.Core;

/// <summary>Sedentary bout buckets grounded in Diaz et al. (Annals of Internal Medicine 2017).</summary>
public enum SittingBoutBucket
{
    [RawValue("under30m")] Under30m,
    [RawValue("between30And60m")] Between30And60m,
    [RawValue("over60m")] Over60m,
}

public static class SittingBoutBucketInfo
{
    public static string DisplayName(this SittingBoutBucket bucket) => bucket switch
    {
        SittingBoutBucket.Under30m => "Under 30m",
        SittingBoutBucket.Between30And60m => "30–60m",
        SittingBoutBucket.Over60m => "60m+",
        _ => bucket.ToString(),
    };
}

/// <summary>Per-hour local-only activity telemetry (no titles, keystrokes, or cloud storage).</summary>
public sealed class HourlyActivityBucket
{
    /// <summary>Active non-meeting desk seconds during this clock hour.</summary>
    public double ActiveSeconds { get; set; }

    /// <summary>Subset of <see cref="ActiveSeconds"/> spent in deep cognitive work.</summary>
    public double DeepFocusSeconds { get; set; }

    /// <summary>Seconds spent in calls, calendar meetings, or presentations.</summary>
    public double MeetingSeconds { get; set; }

    public double TotalSeconds => ActiveSeconds + MeetingSeconds;
}

/// <summary>Summary of one calendar day's busy meetings computed locally from calendar events.</summary>
public sealed class DailyMeetingDigest
{
    public int MeetingCount { get; set; }
    public int MeetingMinutes { get; set; }
    public int BackToBackChains { get; set; }

    /// <summary>Meeting counts keyed by <see cref="TimeOfDayBucket"/> raw value.</summary>
    public Dictionary<string, int> MeetingsByPeriod { get; set; } = new();

    /// <summary>Scheduled meeting minutes per clock hour (0...23).</summary>
    public Dictionary<int, int> MeetingMinutesByHour { get; set; } = new();

    public static DailyMeetingDigest Empty => new();
}
public sealed class DailyErgonomicStats
{
    public string DateKey { get; set; } = Core.DateKey.For(DateTime.Now);
    public int StretchesCompleted { get; set; }
    public int EyeResetsCompleted { get; set; }
    public int WalkingBreaksCompleted { get; set; }
    public int NaturalBreaksCredited { get; set; }
    public int BreaksSkipped { get; set; }
    public double ActiveDeskSecondsToday { get; set; }
    public double ContinuousSittingSeconds { get; set; }
    public double LongestSittingStreakSeconds { get; set; }
    public List<string> RecentExerciseIds { get; set; } = new();
    public List<BodyRegion> RecentRegions { get; set; } = new();
    /// <summary>Completed sedentary bouts grouped by <see cref="SittingBoutBucket"/> raw value.</summary>
    public Dictionary<string, int> SittingBoutCounts { get; set; } = new();
    /// <summary>Completed stretches grouped by <see cref="BodyRegion"/> raw value.</summary>
    public Dictionary<string, int> RegionCounts { get; set; } = new();

    /// <summary>Per-hour local desk/focus/meeting rhythm keyed by clock hour 0...23.</summary>
    public Dictionary<int, HourlyActivityBucket> HourlyBuckets { get; set; } = new();

    /// <summary>Busy calendar meeting count for today.</summary>
    public int CalendarMeetingCount { get; set; }

    /// <summary>Total merged busy calendar meeting minutes today.</summary>
    public int CalendarMeetingMinutes { get; set; }

    /// <summary>Back-to-back calendar meeting transitions (gap <= 5 minutes) today.</summary>
    public int BackToBackMeetingChains { get; set; }

    /// <summary>Meeting counts grouped by <see cref="TimeOfDayBucket"/> raw value.</summary>
    public Dictionary<string, int> MeetingsByPeriod { get; set; } = new();

    /// <summary>Hardware/Teams live call sessions (>= 3 minutes) detected today.</summary>
    public int LiveCallSessionsCount { get; set; }

    public DailyErgonomicStats() { }

    public DailyErgonomicStats(string dateKey) => DateKey = dateKey;

    public void RecordCompleted(Exercise exercise)
    {
        switch (exercise.BreakKind)
        {
            case BreakKind.EyeReset2020:
                EyeResetsCompleted += 1;
                break;
            case BreakKind.MicroStretch:
                StretchesCompleted += 1;
                break;
            case BreakKind.WalkingBreak:
                WalkingBreaksCompleted += 1;
                StretchesCompleted += 1;
                break;
        }

        var regionKey = exercise.BodyRegion.ToRaw();
        RegionCounts[regionKey] = RegionCounts.GetValueOrDefault(regionKey) + 1;

        if (exercise.BreakKind != BreakKind.EyeReset2020)
        {
            RecentExerciseIds.Add(exercise.Id);
            if (RecentExerciseIds.Count > 12) RecentExerciseIds.RemoveAt(0);
            RecentRegions.Add(exercise.BodyRegion);
            if (RecentRegions.Count > 8) RecentRegions.RemoveAt(0);
        }
    }

    /// <summary>Records a finished sitting bout (>= 5 min) into the risk buckets.</summary>
    public void RecordSittingBout(double durationSeconds)
    {
        if (durationSeconds < 300) return;
        var minutes = durationSeconds / 60.0;
        var bucket = minutes < 30.0
            ? SittingBoutBucket.Under30m
            : minutes < 60.0
                ? SittingBoutBucket.Between30And60m
                : SittingBoutBucket.Over60m;
        var key = bucket.ToRaw();
        SittingBoutCounts[key] = SittingBoutCounts.GetValueOrDefault(key) + 1;
    }

    public int BoutCount(SittingBoutBucket bucket) => SittingBoutCounts.GetValueOrDefault(bucket.ToRaw());

    /// <summary>Accumulates local hourly activity, capped at 3600 seconds per bucket.</summary>
    public void RecordHourlyTick(int hour, double seconds, bool isDeepFocus, bool isMeeting)
    {
        if (seconds <= 0) return;
        var clampedHour = Math.Clamp(hour, 0, 23);
        if (!HourlyBuckets.TryGetValue(clampedHour, out var bucket))
        {
            bucket = new HourlyActivityBucket();
            HourlyBuckets[clampedHour] = bucket;
        }

        if (isMeeting)
        {
            bucket.MeetingSeconds = Math.Min(3600, bucket.MeetingSeconds + seconds);
        }
        else
        {
            bucket.ActiveSeconds = Math.Min(3600, bucket.ActiveSeconds + seconds);
            if (isDeepFocus)
            {
                bucket.DeepFocusSeconds = Math.Min(bucket.ActiveSeconds, bucket.DeepFocusSeconds + seconds);
            }
        }
    }

    /// <summary>Idempotently merges today's full-day calendar digest so morning meetings survive a midday launch.</summary>
    public void ApplyCalendarMeetingDigest(DailyMeetingDigest digest)
    {
        if (digest is null) return;
        CalendarMeetingCount = digest.MeetingCount;
        CalendarMeetingMinutes = digest.MeetingMinutes;
        BackToBackMeetingChains = digest.BackToBackChains;
        if (digest.MeetingsByPeriod.Count > 0 || digest.MeetingCount == 0)
        {
            MeetingsByPeriod = new Dictionary<string, int>(digest.MeetingsByPeriod);
        }

        foreach (var (hour, minutes) in digest.MeetingMinutesByHour)
        {
            if (minutes <= 0) continue;
            var clampedHour = Math.Clamp(hour, 0, 23);
            if (!HourlyBuckets.TryGetValue(clampedHour, out var bucket))
            {
                bucket = new HourlyActivityBucket();
                HourlyBuckets[clampedHour] = bucket;
            }
            bucket.MeetingSeconds = Math.Min(3600, Math.Max(bucket.MeetingSeconds, minutes * 60.0));
        }
    }

    public double TotalHourlyMeetingSeconds => HourlyBuckets.Values.Sum(b => b.MeetingSeconds);

    public double TotalHourlyDeepFocusSeconds => HourlyBuckets.Values.Sum(b => b.DeepFocusSeconds);

    public int EffectiveMeetingCount => Math.Max(CalendarMeetingCount, LiveCallSessionsCount);

    public int EffectiveMeetingMinutes => Math.Max(
        CalendarMeetingMinutes,
        (int)Math.Round(TotalHourlyMeetingSeconds / 60.0));
    public int TotalCompletedBreaks => StretchesCompleted + NaturalBreaksCredited;
}

/// <summary>Persisted snapshot of one calendar day's ergonomic rhythm and private prayer completions.</summary>
public sealed class DailyHistoryRecord
{
    public string DateKey { get; set; } = string.Empty;
    public DailyErgonomicStats Stats { get; set; } = new();
    public List<Prayer.PrayerName> CompletedPrayers { get; set; } = new();

    public DailyHistoryRecord() { }

    public DailyHistoryRecord(string dateKey, DailyErgonomicStats stats, IEnumerable<Prayer.PrayerName>? completedPrayers = null)
    {
        DateKey = dateKey;
        Stats = stats;
        CompletedPrayers = completedPrayers?.ToList() ?? new List<Prayer.PrayerName>();
    }
}

/// <summary>Rolling 30-day local-only wellness and private prayer history for anti-guilt trend insights.</summary>
public sealed class ErgonomicHistory
{
    public Dictionary<string, DailyHistoryRecord> RecordsByDateKey { get; set; } = new();

    public void Upsert(DailyErgonomicStats stats, IReadOnlyCollection<Prayer.PrayerName>? completedPrayers = null, int maxDays = 30)
    {
        var existingPrayers = RecordsByDateKey.TryGetValue(stats.DateKey, out var existing)
            ? existing.CompletedPrayers
            : new List<Prayer.PrayerName>();

        var resolved = completedPrayers is null
            ? existingPrayers
            : Prayer.PrayerNameInfo.Obligatory.Where(completedPrayers.Contains).ToList();

        RecordsByDateKey[stats.DateKey] = new DailyHistoryRecord(stats.DateKey, stats, resolved);
        Prune(maxDays);
    }

    public void UpdateCompletedPrayers(IReadOnlyCollection<Prayer.PrayerName> prayers, string dateKey, int maxDays = 30)
    {
        var ordered = Prayer.PrayerNameInfo.Obligatory.Where(prayers.Contains).ToList();
        if (RecordsByDateKey.TryGetValue(dateKey, out var existing))
        {
            existing.CompletedPrayers = ordered;
        }
        else
        {
            RecordsByDateKey[dateKey] = new DailyHistoryRecord(
                dateKey,
                new DailyErgonomicStats(dateKey),
                ordered);
        }
        Prune(maxDays);
    }

    public HashSet<Prayer.PrayerName> CompletedPrayersFor(string dateKey) =>
        RecordsByDateKey.TryGetValue(dateKey, out var record)
            ? record.CompletedPrayers.ToHashSet()
            : new HashSet<Prayer.PrayerName>();

    /// <summary>Records ordered chronologically (oldest to newest) for the last <paramref name="days"/> days.</summary>
    public IReadOnlyList<DailyHistoryRecord> RecentRecords(int days = 7, DateTime? endingAt = null)
    {
        if (days <= 0) return Array.Empty<DailyHistoryRecord>();
        var reference = (endingAt ?? DateTime.Now).Date;
        var list = new List<DailyHistoryRecord>(days);
        for (var offset = days - 1; offset >= 0; offset--)
        {
            var day = reference.AddDays(-offset);
            var key = DateKey.For(day);
            list.Add(RecordsByDateKey.TryGetValue(key, out var record)
                ? record
                : new DailyHistoryRecord(key, new DailyErgonomicStats(key)));
        }
        return list;
    }

    /// <summary>Anti-guilt rolling consistency: days in the window with at least one movement or natural break.</summary>
    public int ActiveMovementDays(int days = 7, DateTime? endingAt = null) =>
        RecentRecords(days, endingAt).Count(r => r.Stats.TotalCompletedBreaks > 0);

    public Dictionary<SittingBoutBucket, int> SittingBoutTotals(int days = 7, DateTime? endingAt = null)
    {
        var totals = new Dictionary<SittingBoutBucket, int>
        {
            [SittingBoutBucket.Under30m] = 0,
            [SittingBoutBucket.Between30And60m] = 0,
            [SittingBoutBucket.Over60m] = 0,
        };
        foreach (var record in RecentRecords(days, endingAt))
        {
            foreach (var bucket in Enum.GetValues<SittingBoutBucket>())
            {
                totals[bucket] += record.Stats.BoutCount(bucket);
            }
        }
        return totals;
    }

    public Dictionary<BodyRegion, int> RegionBreakdown(int days = 7, DateTime? endingAt = null)
    {
        var totals = new Dictionary<BodyRegion, int>();
        foreach (var record in RecentRecords(days, endingAt))
        {
            foreach (var (raw, count) in record.Stats.RegionCounts)
            {
                if (RawEnum.TryParseRaw(raw, out BodyRegion region))
                {
                    totals[region] = totals.GetValueOrDefault(region) + count;
                }
            }
        }
        return totals;
    }

    private void Prune(int maxDays)
    {
        if (RecordsByDateKey.Count <= maxDays) return;
        var sortedKeys = RecordsByDateKey.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        var overflow = sortedKeys.Count - maxDays;
        for (var i = 0; i < overflow; i++)
        {
            RecordsByDateKey.Remove(sortedKeys[i]);
        }
    }
}
