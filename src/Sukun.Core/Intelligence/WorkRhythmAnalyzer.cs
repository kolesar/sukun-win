namespace Sukun.Core;

/// <summary>A contiguous clock-hour window, e.g. 09:00–11:00 (<see cref="EndHourExclusive"/> = 11).</summary>
public sealed class HourWindow
{
    public int StartHour { get; }
    public int EndHourExclusive { get; }

    public HourWindow(int startHour, int endHourExclusive)
    {
        StartHour = Math.Clamp(startHour, 0, 23);
        EndHourExclusive = Math.Clamp(endHourExclusive, StartHour + 1, 24);
    }

    public bool Contains(int hour) => hour >= StartHour && hour < EndHourExclusive;

    public string FormattedRange =>
        $"{StartHour:00}:00–{(EndHourExclusive == 24 ? 0 : EndHourExclusive):00}:00";
}

/// <summary>Aggregated per-hour desk rhythm used by Insights and the adaptive break policy.</summary>
public sealed record HourlyRhythmPoint(
    int Hour,
    double AvgActiveMinutes,
    double AvgDeepFocusMinutes,
    double AvgMeetingMinutes,
    double? AcceptanceRate = null,
    int BreakSamples = 0)
{
    public double AvgGeneralDeskMinutes => Math.Max(0, AvgActiveMinutes - AvgDeepFocusMinutes);
    public double TotalAvgMinutes => AvgActiveMinutes + AvgMeetingMinutes;
}

/// <summary>Pure, local-only summary of meeting patterns, daily rhythm, peak focus, and break receptivity.</summary>
public sealed class WorkRhythmSummary
{
    public int WindowDays { get; init; } = 7;
    public int TrackedWorkDays { get; init; }
    public int TotalMeetings { get; init; }
    public double AverageMeetingsPerWorkDay { get; init; }
    public int TotalMeetingMinutes { get; init; }
    public int AverageMeetingMinutesPerWorkDay { get; init; }
    public int TotalBackToBackChains { get; init; }
    public IReadOnlyDictionary<TimeOfDayBucket, int> MeetingsByPeriod { get; init; } =
        new Dictionary<TimeOfDayBucket, int>();
    public TimeOfDayBucket? HeaviestMeetingPeriod { get; init; }
    public IReadOnlyList<HourlyRhythmPoint> HourlyPoints { get; init; } = Array.Empty<HourlyRhythmPoint>();
    public HourWindow? PeakFocusWindow { get; init; }
    public HourWindow? MostReceptiveBreakWindow { get; init; }
    public int ActiveWorkStartHour { get; init; } = 8;
    public int ActiveWorkEndHour { get; init; } = 18;
    public int FocusSharePercent { get; init; }

    public bool HasMeetingData => TotalMeetings > 0 || TotalMeetingMinutes > 0;
    public bool HasHourlyActivityData => HourlyPoints.Any(p => p.TotalAvgMinutes >= 2.0);

    public static WorkRhythmSummary Empty { get; } = new()
    {
        WindowDays = 7,
        HourlyPoints = Enumerable.Range(0, 24)
            .Select(hour => new HourlyRhythmPoint(hour, 0, 0, 0))
            .ToList(),
    };
}

/// <summary>
/// Pure analytics engine turning local calendar events and rolling ergonomic history into
/// meeting and focus rhythm insights. No network, titles, or keystrokes leave the machine.
/// </summary>
public static class WorkRhythmAnalyzer
{
    private static readonly TimeOfDayBucket[] BucketOrder =
    {
        TimeOfDayBucket.Morning, TimeOfDayBucket.Midday, TimeOfDayBucket.Afternoon, TimeOfDayBucket.Evening,
    };

    /// <summary>
    /// Summarizes one calendar day's busy meetings. Duplicate events and overlapping
    /// double-bookings are merged so they do not inflate meeting minutes.
    /// </summary>
    public static DailyMeetingDigest MakeDailyMeetingDigest(IEnumerable<CalendarEventSummary> events, DateTime day)
    {
        var startOfDay = day.Date;
        var endOfDay = startOfDay.AddDays(1);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var seenSignatures = new HashSet<string>(StringComparer.Ordinal);

        var filtered = events
            .Where(e => !e.IsAllDay
                        && e.IsBusy
                        && e.Classification == EventClassification.Meeting
                        && e.EndDate > startOfDay
                        && e.StartDate < endOfDay
                        && e.EndDate > e.StartDate)
            .Where(e =>
            {
                if (!seenIds.Add(e.Id)) return false;
                var signature = $"{e.StartDate.Ticks}|{e.EndDate.Ticks}|{e.Title.Trim().ToLowerInvariant()}";
                return seenSignatures.Add(signature);
            })
            .OrderBy(e => e.StartDate)
            .ToList();

        if (filtered.Count == 0) return DailyMeetingDigest.Empty;

        var meetingsByPeriod = new Dictionary<string, int>(StringComparer.Ordinal);
        var clipped = new List<(DateTime Start, DateTime End)>();
        var backToBackChains = 0;
        DateTime? previousEnd = null;

        foreach (var calendarEvent in filtered)
        {
            var clampedStart = calendarEvent.StartDate < startOfDay ? startOfDay : calendarEvent.StartDate;
            var clampedEnd = calendarEvent.EndDate > endOfDay ? endOfDay : calendarEvent.EndDate;
            if (clampedEnd <= clampedStart) continue;

            var bucket = TimeOfDayBucketInfo.FromHour(clampedStart.Hour);
            var raw = bucket.ToRaw();
            meetingsByPeriod[raw] = meetingsByPeriod.GetValueOrDefault(raw) + 1;

            if (previousEnd is DateTime prevEnd)
            {
                var gap = (clampedStart - prevEnd).TotalSeconds;
                if (gap >= 0 && gap <= 300) backToBackChains += 1;
                if (clampedEnd > prevEnd) previousEnd = clampedEnd;
            }
            else
            {
                previousEnd = clampedEnd;
            }

            clipped.Add((clampedStart, clampedEnd));
        }

        var merged = MergeIntervals(clipped);
        var totalMinutes = 0;
        var minutesByHour = new Dictionary<int, int>();
        foreach (var (intervalStart, intervalEnd) in merged)
        {
            totalMinutes += (int)Math.Round((intervalEnd - intervalStart).TotalMinutes);
            var cursor = intervalStart;
            while (cursor < intervalEnd)
            {
                var hour = cursor.Hour;
                var hourFloor = new DateTime(cursor.Year, cursor.Month, cursor.Day, hour, 0, 0, cursor.Kind);
                var nextHour = hourFloor.AddHours(1);
                var sliceEnd = intervalEnd < nextHour ? intervalEnd : nextHour;
                var sliceMinutes = (int)Math.Round((sliceEnd - cursor).TotalMinutes);
                if (sliceMinutes > 0)
                {
                    minutesByHour[hour] = Math.Min(60, minutesByHour.GetValueOrDefault(hour) + sliceMinutes);
                }
                if (sliceEnd <= cursor) break;
                cursor = sliceEnd;
            }
        }

        return new DailyMeetingDigest
        {
            MeetingCount = filtered.Count,
            MeetingMinutes = totalMinutes,
            BackToBackChains = backToBackChains,
            MeetingsByPeriod = meetingsByPeriod,
            MeetingMinutesByHour = minutesByHour,
        };
    }

    /// <summary>Aggregates local rhythm and meeting metrics across the last <paramref name="windowDays"/> days.</summary>
    public static WorkRhythmSummary Analyze(
        ErgonomicHistory history,
        AdaptationProfile adaptationProfile,
        int windowDays = 7,
        DateTime? endingAt = null)
    {
        var records = history.RecentRecords(windowDays, endingAt);
        if (records.Count == 0) return WorkRhythmSummary.Empty;

        var trackedWorkDays = 0;
        var totalMeetings = 0;
        var totalMeetingMinutes = 0;
        var totalBackToBack = 0;
        var periodTotals = BucketOrder.ToDictionary(bucket => bucket, _ => 0);
        var hourActiveSeconds = new double[24];
        var hourDeepFocusSeconds = new double[24];
        var hourMeetingSeconds = new double[24];
        var totalActiveSeconds = 0.0;
        var totalDeepSeconds = 0.0;

        foreach (var record in records)
        {
            var stats = record.Stats;
            var hourlyTotal = stats.HourlyBuckets.Values.Sum(bucket => bucket.TotalSeconds);
            var dayTotal = Math.Max(stats.ActiveDeskSecondsToday, hourlyTotal);
            if (dayTotal >= 900 || stats.EffectiveMeetingCount > 0 || stats.TotalCompletedBreaks > 0)
            {
                trackedWorkDays += 1;
            }

            totalMeetings += stats.EffectiveMeetingCount;
            totalMeetingMinutes += stats.EffectiveMeetingMinutes;
            totalBackToBack += stats.BackToBackMeetingChains;

            if (stats.MeetingsByPeriod.Count > 0)
            {
                foreach (var bucket in BucketOrder)
                {
                    periodTotals[bucket] += stats.MeetingsByPeriod.GetValueOrDefault(bucket.ToRaw());
                }
            }
            else if (stats.EffectiveMeetingCount > 0)
            {
                foreach (var (hour, bucket) in stats.HourlyBuckets)
                {
                    if (bucket.MeetingSeconds >= 180)
                    {
                        periodTotals[TimeOfDayBucketInfo.FromHour(hour)] += 1;
                    }
                }
            }

            foreach (var (hour, bucket) in stats.HourlyBuckets)
            {
                if (hour is < 0 or > 23) continue;
                hourActiveSeconds[hour] += bucket.ActiveSeconds;
                hourDeepFocusSeconds[hour] += bucket.DeepFocusSeconds;
                hourMeetingSeconds[hour] += bucket.MeetingSeconds;
                totalActiveSeconds += bucket.ActiveSeconds;
                totalDeepSeconds += bucket.DeepFocusSeconds;
            }
        }

        var divisor = Math.Max(1, trackedWorkDays);
        var hourlyPoints = new List<HourlyRhythmPoint>(24);
        for (var hour = 0; hour < 24; hour++)
        {
            adaptationProfile.HourlyStats.TryGetValue(hour, out var adaptation);
            var samples = adaptation?.TotalSamples ?? 0;
            hourlyPoints.Add(new HourlyRhythmPoint(
                hour,
                hourActiveSeconds[hour] / 60.0 / divisor,
                hourDeepFocusSeconds[hour] / 60.0 / divisor,
                hourMeetingSeconds[hour] / 60.0 / divisor,
                samples >= 2 ? adaptation!.EmaAcceptance : null,
                samples));
        }

        var heaviestPeriod = BucketOrder
            .Where(bucket => periodTotals[bucket] > 0)
            .OrderByDescending(bucket => periodTotals[bucket])
            .ThenBy(bucket => Array.IndexOf(BucketOrder, bucket))
            .Cast<TimeOfDayBucket?>()
            .FirstOrDefault();

        var peakFocusWindow = DetectPeakFocusWindow(hourlyPoints);
        var receptiveWindow = DetectMostReceptiveBreakWindow(adaptationProfile);
        var range = ComputeDisplayHourRange(hourlyPoints);
        var focusShare = totalActiveSeconds >= 60
            ? (int)Math.Round(totalDeepSeconds / totalActiveSeconds * 100.0)
            : 0;

        return new WorkRhythmSummary
        {
            WindowDays = windowDays,
            TrackedWorkDays = trackedWorkDays,
            TotalMeetings = totalMeetings,
            AverageMeetingsPerWorkDay = totalMeetings / (double)divisor,
            TotalMeetingMinutes = totalMeetingMinutes,
            AverageMeetingMinutesPerWorkDay = (int)Math.Round(totalMeetingMinutes / (double)divisor),
            TotalBackToBackChains = totalBackToBack,
            MeetingsByPeriod = periodTotals,
            HeaviestMeetingPeriod = heaviestPeriod,
            HourlyPoints = hourlyPoints,
            PeakFocusWindow = peakFocusWindow,
            MostReceptiveBreakWindow = receptiveWindow,
            ActiveWorkStartHour = range.Start,
            ActiveWorkEndHour = range.End,
            FocusSharePercent = Math.Clamp(focusShare, 0, 100),
        };
    }

    private static List<(DateTime Start, DateTime End)> MergeIntervals(List<(DateTime Start, DateTime End)> intervals)
    {
        var sorted = intervals.OrderBy(interval => interval.Start).ToList();
        var merged = new List<(DateTime Start, DateTime End)>();
        foreach (var interval in sorted)
        {
            if (merged.Count > 0 && interval.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Max(merged[^1].End, interval.End));
            }
            else
            {
                merged.Add(interval);
            }
        }
        return merged;
    }

    private static DateTime Max(DateTime left, DateTime right) => left >= right ? left : right;

    private static HourWindow? DetectPeakFocusWindow(IReadOnlyList<HourlyRhythmPoint> points)
    {
        if (points.Count != 24) return null;
        var bestStart = -1;
        var bestScore = 0.0;
        for (var start = 6; start <= 21; start++)
        {
            var first = points[start];
            var second = points[start + 1];
            var combinedActive = first.AvgActiveMinutes + second.AvgActiveMinutes;
            if (combinedActive < 20.0) continue;

            var score = (first.AvgDeepFocusMinutes + second.AvgDeepFocusMinutes) * 2.0
                        + (first.AvgGeneralDeskMinutes + second.AvgGeneralDeskMinutes) * 0.6
                        - (first.AvgMeetingMinutes + second.AvgMeetingMinutes) * 0.5;
            if (score > bestScore)
            {
                bestScore = score;
                bestStart = start;
            }
        }

        return bestStart >= 0 && bestScore >= 12.0 ? new HourWindow(bestStart, bestStart + 2) : null;
    }

    private static HourWindow? DetectMostReceptiveBreakWindow(AdaptationProfile profile)
    {
        var bestStart = -1;
        var bestScore = 0.0;
        for (var start = 6; start <= 21; start++)
        {
            profile.HourlyStats.TryGetValue(start, out var first);
            profile.HourlyStats.TryGetValue(start + 1, out var second);
            var samples = (first?.TotalSamples ?? 0) + (second?.TotalSamples ?? 0);
            if (samples < 3) continue;

            var firstWeight = first?.TotalSamples ?? 0;
            var secondWeight = second?.TotalSamples ?? 0;
            var weightedAcceptance = ((first?.EmaAcceptance ?? 0) * firstWeight
                                      + (second?.EmaAcceptance ?? 0) * secondWeight)
                                     / Math.Max(1.0, firstWeight + secondWeight);
            if (weightedAcceptance > bestScore)
            {
                bestScore = weightedAcceptance;
                bestStart = start;
            }
        }

        return bestStart >= 0 && bestScore >= 0.65 ? new HourWindow(bestStart, bestStart + 2) : null;
    }

    private static (int Start, int End) ComputeDisplayHourRange(IReadOnlyList<HourlyRhythmPoint> points)
    {
        var activeHours = points.Where(point => point.TotalAvgMinutes >= 2.0).Select(point => point.Hour).ToList();
        if (activeHours.Count == 0) return (8, 18);
        var first = activeHours.Min();
        var last = activeHours.Max();
        var lower = Math.Max(6, Math.Min(8, first));
        var upper = Math.Min(22, Math.Max(18, last));
        return (lower, Math.Max(lower + 6, upper));
    }
}
