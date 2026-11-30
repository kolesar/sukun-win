using Sukun.Core;

namespace Sukun.Tests;

public static class WorkRhythmAnalyzerTests
{
    private static DateTime At(int day, int hour, int minute = 0) =>
        new(2026, 11, day, hour, minute, 0, DateTimeKind.Utc);

    private static CalendarEventSummary Meeting(
        string id, string title, DateTime start, DateTime end, EventClassification classification = EventClassification.Meeting,
        bool allDay = false) => new()
    {
        Id = id,
        Title = title,
        StartDate = start,
        EndDate = end,
        IsAllDay = allDay,
        IsBusy = true,
        Classification = classification,
        Source = CalendarSource.MicrosoftOutlook,
    };

    [Test]
    public static void Meeting_Digest_Merges_Overlaps_And_Deduplicates()
    {
        var day = At(25, 12);
        var events = new[]
        {
            Meeting("m1", "Standup", At(25, 9), At(25, 9, 30)),
            Meeting("m1-outlook", "Standup", At(25, 9), At(25, 9, 30)),
            Meeting("m2", "Design Review", At(25, 9, 30), At(25, 10, 30)),
            Meeting("m3", "Sync A", At(25, 13), At(25, 13, 45)),
            Meeting("m4", "Sync B", At(25, 13, 15), At(25, 14)),
            Meeting("f1", "Deep Work", At(25, 15), At(25, 17), EventClassification.FocusBlock),
            Meeting("a1", "Holiday", At(25, 0), At(25, 23, 59), allDay: true),
        };

        var digest = WorkRhythmAnalyzer.MakeDailyMeetingDigest(events, day);

        Assert.Equal(4, digest.MeetingCount);
        Assert.Equal(150, digest.MeetingMinutes);
        Assert.Equal(1, digest.BackToBackChains);
        Assert.Equal(2, digest.MeetingsByPeriod[TimeOfDayBucket.Morning.ToRaw()]);
        Assert.Equal(2, digest.MeetingsByPeriod[TimeOfDayBucket.Midday.ToRaw()]);
        Assert.Equal(60, digest.MeetingMinutesByHour[9]);
        Assert.Equal(30, digest.MeetingMinutesByHour[10]);
        Assert.Equal(60, digest.MeetingMinutesByHour[13]);
    }

    [Test]
    public static void Rhythm_Detects_Peak_Focus_Meetings_And_Receptive_Window()
    {
        var history = new ErgonomicHistory();
        var reference = At(25, 17);
        for (var offset = 0; offset < 3; offset++)
        {
            var stats = new DailyErgonomicStats($"2026-11-{25 - offset:00}")
            {
                ActiveDeskSecondsToday = 6 * 3600,
            };
            stats.RecordHourlyTick(9, 3000, isDeepFocus: true, isMeeting: false);
            stats.RecordHourlyTick(10, 3000, isDeepFocus: true, isMeeting: false);
            stats.RecordHourlyTick(11, 1800, isDeepFocus: false, isMeeting: false);
            stats.ApplyCalendarMeetingDigest(new DailyMeetingDigest
            {
                MeetingCount = 3,
                MeetingMinutes = 120,
                BackToBackChains = 1,
                MeetingsByPeriod = new Dictionary<string, int>
                {
                    [TimeOfDayBucket.Morning.ToRaw()] = 1,
                    [TimeOfDayBucket.Afternoon.ToRaw()] = 2,
                },
                MeetingMinutesByHour = new Dictionary<int, int> { [15] = 60, [16] = 60 },
            });
            history.Upsert(stats);
        }

        var profile = new AdaptationProfile();
        for (var i = 0; i < 4; i++)
        {
            profile.RecordOutcome(BreakOutcomeKind.Completed, "chin-tucks", BodyRegion.Neck, 14);
        }

        var summary = WorkRhythmAnalyzer.Analyze(history, profile, 7, reference);

        Assert.Equal(3, summary.TrackedWorkDays);
        Assert.Equal(9, summary.TotalMeetings);
        Assert.Equal(3, summary.TotalBackToBackChains);
        Assert.Equal(TimeOfDayBucket.Afternoon, summary.HeaviestMeetingPeriod!.Value);
        Assert.Equal(9, summary.PeakFocusWindow!.StartHour);
        Assert.Equal(11, summary.PeakFocusWindow.EndHourExclusive);
        Assert.True(summary.MostReceptiveBreakWindow!.Contains(14));
        Assert.True(summary.FocusSharePercent > 70);
    }

    [Test]
    public static void Cached_Stats_With_Legacy_Json_Have_Zeroed_New_Fields()
    {
        var stats = new DailyErgonomicStats("2026-11-25");
        Assert.Empty(stats.HourlyBuckets);
        Assert.Equal(0, stats.CalendarMeetingCount);
        Assert.Equal(0, stats.EffectiveMeetingMinutes);
        Assert.Equal(0, stats.LiveCallSessionsCount);
    }
}

public static class AdaptiveBreakPolicyTests
{
    private static DateTime At(int hour, int minute = 0) =>
        new(2026, 11, 25, hour, minute, 0, DateTimeKind.Utc);

    [Test]
    public static void Post_Lunch_Window_Biases_Standing()
    {
        var guidance = AdaptiveBreakPolicy.Evaluate(
            At(13, 15),
            WorkAppCategory.ReadingOrBrowsing,
            ScheduleInsight.Empty,
            new AdaptationProfile(),
            null,
            continuousSittingMinutes: 30);

        Assert.True(guidance.PreferStanding);
        Assert.True(guidance.IsPostLunchMetabolicWindow);
        Assert.True(guidance.PriorityRegions.Contains(BodyRegion.Legs)
                    || guidance.PriorityRegions.Contains(BodyRegion.Hips));
    }

    [Test]
    public static void Short_Upcoming_Meeting_Prevents_Standing()
    {
        var insight = new ScheduleInsight { AvailableGapMinutes = 5 };
        var guidance = AdaptiveBreakPolicy.Evaluate(
            At(13, 15),
            WorkAppCategory.ReadingOrBrowsing,
            insight,
            new AdaptationProfile(),
            null,
            continuousSittingMinutes: 30);

        Assert.False(guidance.PreferStanding);
        Assert.True(insight.ShouldPreferShortSeatedBreak);
    }

    [Test]
    public static void Post_Meeting_Decompresses_Upper_Body()
    {
        var guidance = AdaptiveBreakPolicy.Evaluate(
            At(11, 5),
            WorkAppCategory.VideoOrComms,
            ScheduleInsight.Empty,
            new AdaptationProfile(),
            null,
            continuousSittingMinutes: 35,
            recentMeetingMinutes: 30);

        Assert.True(guidance.PreferDecompression);
        Assert.Equal(3, guidance.PriorityRegions.Count);
        Assert.Equal(BodyRegion.Neck, guidance.PriorityRegions[0]);
        Assert.Contains(guidance.HeadlineReason!, "30");
    }

    [Test]
    public static void Peak_Focus_Gently_Slows_Deep_Work()
    {
        var summary = new WorkRhythmSummary
        {
            WindowDays = 7,
            TrackedWorkDays = 5,
            TotalMeetings = 5,
            AverageMeetingsPerWorkDay = 1,
            TotalMeetingMinutes = 150,
            AverageMeetingMinutesPerWorkDay = 30,
            HourlyPoints = WorkRhythmSummary.Empty.HourlyPoints,
            PeakFocusWindow = new HourWindow(9, 11),
        };

        var inPeak = AdaptiveBreakPolicy.Evaluate(
            At(9, 30), WorkAppCategory.CodingAndWriting, ScheduleInsight.Empty,
            new AdaptationProfile(), summary, 25);
        var outside = AdaptiveBreakPolicy.Evaluate(
            At(14, 30), WorkAppCategory.CodingAndWriting, ScheduleInsight.Empty,
            new AdaptationProfile(), summary, 25);

        Assert.True(inPeak.IsPeakFocusProtectionActive);
        Assert.True(inPeak.PacingMultiplier > outside.PacingMultiplier);
        Assert.True(inPeak.PacingMultiplier <= 1.45);
    }
}

public static class ContextTelemetryTests
{
    private static DateTime At(int hour, int minute, int second = 0) =>
        new(2026, 11, 25, hour, minute, second, DateTimeKind.Utc);

    [Test]
    public static void Engine_Tracks_Hourly_Focus_And_Meeting_Completion()
    {
        var preferences = new ErgonomicPreferences
        {
            StartHour = 8,
            EndHour = 18,
            MicroBreakIntervalMinutes = 45,
            EyeResetEnabled = false,
        };
        var engine = new ContextEngine(preferences);
        var now = At(10, 0);

        engine.Tick(new SignalSnapshot { Now = now, HidIdleSeconds = 0, FrontmostAppCategory = WorkAppCategory.CodingAndWriting });
        for (var i = 0; i < 60; i++)
        {
            now = now.AddSeconds(5);
            engine.Tick(new SignalSnapshot { Now = now, HidIdleSeconds = 1, FrontmostAppCategory = WorkAppCategory.CodingAndWriting });
        }

        var bucket10 = engine.Stats.HourlyBuckets[10];
        Assert.True(bucket10.ActiveSeconds >= 295);
        Assert.True(bucket10.DeepFocusSeconds >= 295);

        for (var i = 0; i < 240; i++)
        {
            now = now.AddSeconds(5);
            engine.Tick(new SignalSnapshot
            {
                Now = now,
                HidIdleSeconds = 120,
                IsMicrophoneActive = true,
                IsTeamsRunning = true,
            });
        }

        now = now.AddSeconds(5);
        engine.Tick(new SignalSnapshot { Now = now, HidIdleSeconds = 0, FrontmostAppCategory = WorkAppCategory.CodingAndWriting });

        Assert.Equal(1, engine.Stats.LiveCallSessionsCount);
        Assert.True(engine.Stats.HourlyBuckets[10].MeetingSeconds >= 1190);
        Assert.Equal(20, engine.RecentCompletedMeetingMinutes(now));

        engine.MarkBreakCompleted(ExerciseLibrary.Exercises[0], now.AddSeconds(10));
        Assert.Equal(0, engine.RecentCompletedMeetingMinutes(now.AddSeconds(15)));
    }
}
