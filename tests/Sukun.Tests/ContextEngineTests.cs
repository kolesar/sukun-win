using Sukun.Core;

namespace Sukun.Tests;

public static class ContextEngineTests
{
    private static readonly DateTime Day = DateTime.Now.Date;

    private static ErgonomicPreferences Preferences(Action<ErgonomicPreferences>? configure = null)
    {
        var preferences = new ErgonomicPreferences
        {
            WeekdaysOnly = false,
            RespectWorkHours = false,
            AdaptToBehavior = false,
            EyeResetEnabled = false,
            NudgeBeforeFullScreen = true,
            AutoEscalateToFullScreen = false,
            WaitForInputLullSeconds = 5,
            MaxFlowDeferralSeconds = 30,
        };
        configure?.Invoke(preferences);
        return preferences;
    }

    private static SignalSnapshot Snapshot(DateTime now, double idle = 5, bool mic = false,
        bool camera = false, bool focus = false, bool fullscreen = false, DateTime? pauseUntil = null) => new()
    {
        Now = now,
        HidIdleSeconds = idle,
        IsMicrophoneActive = mic,
        IsCameraActive = camera,
        IsFocusModeActive = focus,
        IsFullScreenPresentation = fullscreen,
        ManualPauseUntil = pauseUntil,
        ScheduleInsight = ScheduleInsight.Empty,
        AdaptiveIntervalMultiplier = 1.0,
    };

    private static ContextAction Advance(ContextEngine engine, ref DateTime now, int seconds,
        Func<DateTime, SignalSnapshot>? snapshotFactory = null, int step = 10)
    {
        var firstAction = ContextAction.None;
        var remaining = seconds;
        while (remaining > 0)
        {
            var delta = Math.Min(step, remaining);
            now = now.AddSeconds(delta);
            var action = engine.Tick(snapshotFactory?.Invoke(now) ?? Snapshot(now));
            if (firstAction.Kind == ContextActionKind.None && action.Kind != ContextActionKind.None)
            {
                firstAction = action;
            }
            remaining -= delta;
        }
        return firstAction;
    }

    [Test]
    public static void First_Tick_Establishes_Work_Start()
    {
        var engine = new ContextEngine(Preferences(), new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(9);
        var action = engine.Tick(Snapshot(now));
        Assert.Equal(ContextActionKind.None, action.Kind);
        Assert.True(engine.HasDetectedWorkStart);
        Assert.Equal(ActivityState.Working, engine.Mode.State);
    }

    [Test]
    public static void Weekend_Is_Off_Duty()
    {
        var saturday = Day.AddDays(((int)DayOfWeek.Saturday - (int)Day.DayOfWeek + 7) % 7);
        var engine = new ContextEngine(
            Preferences(p => p.WeekdaysOnly = true),
            new DailyErgonomicStats(DateKey.For(saturday)));
        var action = engine.Tick(Snapshot(saturday.AddHours(10)));
        Assert.Equal(ContextActionKind.None, action.Kind);
        Assert.Equal(ActivityState.OffDuty, engine.Mode.State);
        Assert.Equal(OffDutyReason.Weekend, engine.Mode.OffDuty);
    }

    [Test]
    public static void Outside_Work_Hours_Is_Off_Duty()
    {
        var engine = new ContextEngine(
            Preferences(p => { p.RespectWorkHours = true; p.StartHour = 9; p.EndHour = 17; }),
            new DailyErgonomicStats(DateKey.For(Day)));
        engine.Tick(Snapshot(Day.AddHours(7)));
        Assert.Equal(OffDutyReason.OutsideWorkHours, engine.Mode.OffDuty);
    }

    [Test]
    public static void Micro_Break_Is_Offered_After_The_Interval()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));

        var action = Advance(engine, ref now, 320);
        Assert.Equal(ContextActionKind.ShowNudge, action.Kind);
        Assert.Equal(BreakKind.MicroStretch, action.BreakKind);
        Assert.Equal(ActivityState.NudgePending, engine.Mode.State);
    }

    [Test]
    public static void Eye_Reset_Fires_Before_The_Posture_Interval()
    {
        var engine = new ContextEngine(
            Preferences(p =>
            {
                p.EyeResetEnabled = true;
                p.EyeResetIntervalMinutes = 5;
                p.MicroBreakIntervalMinutes = 30;
            }),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));

        var action = Advance(engine, ref now, 320);
        Assert.Equal(ContextActionKind.ShowEyeResetNudge, action.Kind);
        Assert.Equal(BreakKind.EyeReset2020, action.BreakKind);
    }

    [Test]
    public static void Eye_Reset_Prompt_Dismisses_Itself()
    {
        var engine = new ContextEngine(
            Preferences(p => { p.EyeResetEnabled = true; p.EyeResetIntervalMinutes = 5; p.MicroBreakIntervalMinutes = 60; }),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        Advance(engine, ref now, 320);
        Assert.Equal(BreakKind.EyeReset2020, engine.CurrentPendingNudgeKind);

        var action = Advance(engine, ref now, 30);
        Assert.Equal(ContextActionKind.DismissPrompts, action.Kind);
        Assert.Equal(ActivityState.Working, engine.Mode.State);
    }

    [Test]
    public static void Meeting_Defers_Without_Interrupting()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));

        var action = Advance(engine, ref now, 600, t => Snapshot(t, mic: true));
        Assert.Equal(ContextActionKind.None, action.Kind);
        Assert.Equal(ActivityState.DeferredInMeeting, engine.Mode.State);
        Assert.True(engine.Stats.ContinuousSittingSeconds >= 300, "sitting time still accumulates");
    }

    [Test]
    public static void Flow_Deferral_Waits_Then_Insists()
    {
        var engine = new ContextEngine(
            Preferences(p => { p.MicroBreakIntervalMinutes = 5; p.MaxFlowDeferralSeconds = 20; }),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));

        // Active typing (idle < lull threshold) keeps deferring.
        Advance(engine, ref now, 310, t => Snapshot(t, idle: 0));
        Assert.Equal(ActivityState.WaitingForTypingLull, engine.Mode.State);

        var action = Advance(engine, ref now, 40, t => Snapshot(t, idle: 0));
        Assert.Equal(ContextActionKind.ShowNudge, action.Kind);
    }

    [Test]
    public static void Auto_Escalation_Requests_The_Full_Screen_Overlay()
    {
        var engine = new ContextEngine(
            Preferences(p =>
            {
                p.MicroBreakIntervalMinutes = 5;
                p.AutoEscalateToFullScreen = true;
                p.NudgeAutoEscalateSeconds = 20;
            }),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        Advance(engine, ref now, 305);
        Assert.Equal(ActivityState.NudgePending, engine.Mode.State);

        var action = Advance(engine, ref now, 30);
        Assert.Equal(ContextActionKind.EscalateToFullScreen, action.Kind);
        Assert.Equal(BreakKind.MicroStretch, action.BreakKind);
    }

    [Test]
    public static void Away_Time_Credits_A_Natural_Break_And_Resets_Timers()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        Advance(engine, ref now, 200);

        var action = engine.Tick(Snapshot(now.AddSeconds(1), idle: 200));
        Assert.Equal(ActivityState.Away, engine.Mode.State);
        Assert.Equal(1, engine.Stats.NaturalBreaksCredited);
        Assert.Equal(0, engine.ActivePostureSeconds);
        Assert.Equal(ContextActionKind.None, action.Kind);
    }

    [Test]
    public static void Stepping_Away_Dismisses_A_Pending_Nudge()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        Advance(engine, ref now, 320);
        Assert.NotNull(engine.CurrentPendingNudgeKind);

        var action = engine.Tick(Snapshot(now.AddSeconds(1), idle: 200));
        Assert.Equal(ContextActionKind.DismissPrompts, action.Kind);
    }

    [Test]
    public static void Long_Away_Starts_A_Fresh_Work_Session()
    {
        var engine = new ContextEngine(
            Preferences(p => p.SessionResetAwaySeconds = 600),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        Assert.True(engine.HasDetectedWorkStart);

        engine.Tick(Snapshot(now.AddSeconds(5), idle: 1000));
        Assert.False(engine.HasDetectedWorkStart);
        Assert.Equal(null, engine.WorkSessionStart);
    }

    [Test]
    public static void Continuous_Sitting_Cap_Forces_A_Walking_Break()
    {
        var engine = new ContextEngine(
            Preferences(p =>
            {
                p.MicroBreakIntervalMinutes = 180;
                p.MaxContinuousSittingMinutes = 30;
                p.EyeResetEnabled = false;
            }),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));

        var action = Advance(engine, ref now, 1900);
        Assert.Equal(ContextActionKind.ShowNudge, action.Kind);
        Assert.Equal(BreakKind.WalkingBreak, action.BreakKind);
    }

    [Test]
    public static void Snooze_Suppresses_Nudges_Until_It_Expires()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        engine.Snooze(5, now);

        var action = Advance(engine, ref now, 120);
        Assert.Equal(ContextActionKind.None, action.Kind);

        action = Advance(engine, ref now, 200);
        Assert.Equal(ContextActionKind.ShowNudge, action.Kind);
    }

    [Test]
    public static void Manual_Pause_Counts_As_A_Meeting_Block()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        var action = Advance(engine, ref now, 320, t => Snapshot(t, pauseUntil: t.AddMinutes(30)));
        Assert.Equal(ContextActionKind.None, action.Kind);
        Assert.Equal(ActivityState.DeferredInMeeting, engine.Mode.State);
        Assert.Equal(MeetingBlockKind.ManualPause, engine.Mode.MeetingReasons[0].Kind);
    }

    [Test]
    public static void Completing_A_Break_Resets_Timers_And_Records_Stats()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        Advance(engine, ref now, 320);

        var exercise = ExerciseLibrary.WithId("chin-tucks")!;
        engine.MarkBreakCompleted(exercise, now);
        Assert.Equal(0, engine.ActivePostureSeconds);
        Assert.Equal(1, engine.Stats.StretchesCompleted);
        Assert.Equal(ActivityState.Working, engine.Mode.State);
    }

    [Test]
    public static void Skipping_A_Break_Is_Recorded_Without_Guilt_State()
    {
        var engine = new ContextEngine(Preferences(), new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        engine.MarkBreakSkipped(BreakKind.MicroStretch, ExerciseLibrary.WithId("chin-tucks"), now);
        Assert.Equal(1, engine.Stats.BreaksSkipped);
        Assert.Equal(ActivityState.Working, engine.Mode.State);
    }

    [Test]
    public static void Day_Rollover_Finalizes_Yesterday_And_Resets()
    {
        var yesterday = Day.AddDays(-1);
        var stats = new DailyErgonomicStats(DateKey.For(yesterday));
        var engine = new ContextEngine(Preferences(), stats);
        DailyErgonomicStats? finalized = null;
        engine.OnDayRollover = previous => finalized = previous;

        var now = Day.AddHours(9);
        engine.Tick(Snapshot(now));

        Assert.NotNull(finalized);
        Assert.Equal(DateKey.For(yesterday), finalized!.DateKey);
        Assert.Equal(DateKey.For(Day), engine.Stats.DateKey);
    }

    [Test]
    public static void Adaptive_Pacing_Clamps_Within_Bounds()
    {
        var profile = new AdaptationProfile();
        for (var i = 0; i < 6; i++)
        {
            profile.RecordOutcome(BreakOutcomeKind.Snoozed, null, null, 9);
        }
        var engine = new ContextEngine(
            Preferences(p => { p.MicroBreakIntervalMinutes = 30; p.AdaptToBehavior = true; }),
            new DailyErgonomicStats(DateKey.For(Day)),
            profile);
        var now = Day.AddHours(9);
        engine.Tick(Snapshot(now));
        Assert.Between(600, 30 * 60 * 1.45, engine.EffectivePostureIntervalSeconds);
    }

    [Test]
    public static void Overlay_Visibility_Pauses_All_Transitions()
    {
        var engine = new ContextEngine(
            Preferences(p => p.MicroBreakIntervalMinutes = 5),
            new DailyErgonomicStats(DateKey.For(Day)));
        var now = Day.AddHours(10);
        engine.Tick(Snapshot(now));
        Advance(engine, ref now, 320);

        var snapshot = Snapshot(now.AddSeconds(1)) with { IsBreakOverlayVisible = true };
        var action = engine.Tick(snapshot);
        Assert.Equal(ContextActionKind.None, action.Kind);
        Assert.Equal(ActivityState.InBreak, engine.Mode.State);
    }

    [Test]
    public static void Schedule_Analyzer_Detects_A_Marathon_Block()
    {
        var now = Day.AddHours(10);
        var events = new List<CalendarEventSummary>
        {
            new() { Title = "Workshop", StartDate = now.AddMinutes(6), EndDate = now.AddMinutes(66), IsBusy = true },
            new() { Title = "Review", StartDate = now.AddMinutes(66), EndDate = now.AddMinutes(126), IsBusy = true },
        };
        var insight = ScheduleAnalyzer.Analyze(Array.Empty<CalendarEventSummary>(), events, now);
        Assert.Equal("Workshop", insight.NextMeetingTitle);
        Assert.Equal(6, insight.MinutesUntilNextMeeting);
        Assert.Equal(120, insight.UpcomingMarathonMinutes);
        Assert.True(insight.IsMeetingMarathonImminent);
        Assert.NotNull(insight.SummaryBanner);
    }

    [Test]
    public static void Schedule_Analyzer_Prefers_Seated_Breaks_In_Short_Gaps()
    {
        var now = Day.AddHours(10);
        var events = new List<CalendarEventSummary>
        {
            new() { Title = "Quick sync", StartDate = now.AddMinutes(4), EndDate = now.AddMinutes(34) },
        };
        var insight = ScheduleAnalyzer.Analyze(Array.Empty<CalendarEventSummary>(), events, now);
        Assert.True(insight.ShouldPreferShortSeatedBreak);
    }
}
