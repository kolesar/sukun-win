namespace Sukun.Core;

/// <summary>
/// Deterministic, evidence-based state machine that converts signals into calm nudges.
/// The logic is a direct port of the macOS engine so behaviour stays identical across platforms.
/// </summary>
public sealed class ContextEngine
{
    private DateTime? _lastTick;
    private DateTime? _awayStartedAt;
    private double _awayAccumulatedSeconds;
    private bool _naturalBreakCreditedThisAway;
    private bool _wasDeferredInMeeting;
    private DateTime? _flowDeferralStartedAt;
    private (BreakKind Kind, DateTime StartedAt, string Reason)? _pendingNudge;
    private double _lastAdaptiveMultiplier = 1.0;
    private string? _lastPreMarathonKey;
    private double _currentMeetingSeconds;
    private int _lastCompletedMeetingMinutes;
    private DateTime? _lastMeetingEndedAt;

    public ContextEngine(
        ErgonomicPreferences? preferences = null,
        DailyErgonomicStats? stats = null,
        AdaptationProfile? adaptationProfile = null)
    {
        Preferences = preferences ?? new ErgonomicPreferences();
        Stats = stats ?? new DailyErgonomicStats();
        AdaptationProfile = adaptationProfile ?? new AdaptationProfile();
    }

    public ErgonomicPreferences Preferences { get; set; }
    public AdaptationProfile AdaptationProfile { get; set; }
    public ActivityMode Mode { get; private set; } = ActivityMode.OffDutyFor(OffDutyReason.WaitingForFirstActivity);
    public DailyErgonomicStats Stats { get; private set; }
    public ScheduleInsight LastScheduleInsight { get; private set; } = ScheduleInsight.Empty;
    public WorkAppCategory LastWorkCategory { get; private set; } = WorkAppCategory.Other;
    public EventLoad LastEventLoad { get; private set; } = EventLoad.Standard;

    public bool HasDetectedWorkStart { get; private set; }
    public DateTime? WorkSessionStart { get; private set; }
    public double ActivePostureSeconds { get; private set; }
    public double ActiveEyeSeconds { get; private set; }
    public DateTime? SnoozedUntil { get; private set; }

    /// <summary>Invoked right before a new calendar day resets stats, allowing persistence of the previous day.</summary>
    public Action<DailyErgonomicStats>? OnDayRollover { get; set; }

    public double EffectivePostureIntervalSeconds
    {
        get
        {
            var baseSeconds = Preferences.MicroBreakIntervalMinutes * 60.0;
            if (!Preferences.AdaptToBehavior) return baseSeconds;
            var scaled = baseSeconds * _lastAdaptiveMultiplier;
            const double minAllowed = 10 * 60;
            var maxAllowed = Math.Max(minAllowed, Preferences.MaxContinuousSittingMinutes * 60.0 * 0.85);
            return Math.Clamp(scaled, minAllowed, maxAllowed);
        }
    }

    public double SecondsUntilNextBreak
    {
        get
        {
            var postureRemaining = Math.Max(0, EffectivePostureIntervalSeconds - ActivePostureSeconds);
            if (!Preferences.EyeResetEnabled) return postureRemaining;
            var eyeRemaining = Math.Max(0, Preferences.EyeResetIntervalMinutes * 60.0 - ActiveEyeSeconds);
            return Math.Min(postureRemaining, eyeRemaining);
        }
    }

    public double SecondsUntilNextStretch => Math.Max(0, EffectivePostureIntervalSeconds - ActivePostureSeconds);

    public BreakKind? CurrentPendingNudgeKind => _pendingNudge?.Kind;

    public ContextAction Tick(SignalSnapshot snapshot)
    {
        var now = snapshot.Now;
        RolloverDayIfNeeded(now);
        LastScheduleInsight = snapshot.ScheduleInsight;
        LastWorkCategory = snapshot.FrontmostAppCategory;
        LastEventLoad = snapshot.ScheduleInsight.ActiveMeetingLoad ?? snapshot.ScheduleInsight.UpcomingMaxLoad;

        if (Preferences.AdaptToBehavior)
        {
            var profileMultiplier = AdaptationProfile.ContextualIntervalMultiplier(
                now.Hour, LastWorkCategory, LastEventLoad);
            var candidate = Math.Abs(snapshot.AdaptiveIntervalMultiplier - 1.0) > 1e-9
                ? snapshot.AdaptiveIntervalMultiplier
                : profileMultiplier;
            _lastAdaptiveMultiplier = Math.Clamp(candidate, 0.85, 1.45);
        }
        else
        {
            _lastAdaptiveMultiplier = 1.0;
        }

        var rawDelta = _lastTick is null ? 0 : (now - _lastTick.Value).TotalSeconds;
        // Clamp dt so sleep/suspend never fast-forwards sedentary counters.
        var dt = Math.Clamp(rawDelta, 0, 10);
        _lastTick = now;

        if (snapshot.IsBreakOverlayVisible)
        {
            Mode = ActivityMode.InBreak(_pendingNudge?.Kind ?? BreakKind.MicroStretch);
            return ContextAction.None;
        }

        // 1. Schedule & enablement guards
        if (!Preferences.IsEnabled) return TransitionOffDuty(OffDutyReason.PausedByUser);
        if (Preferences.WeekdaysOnly && (now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday))
        {
            return TransitionOffDuty(OffDutyReason.Weekend);
        }
        if (Preferences.RespectWorkHours && (now.Hour < Preferences.StartHour || now.Hour >= Preferences.EndHour))
        {
            return TransitionOffDuty(OffDutyReason.OutsideWorkHours);
        }

        // 2. Detect workday start on first active input
        if (!HasDetectedWorkStart)
        {
            if (!snapshot.IsScreenLockedOrAsleep && snapshot.HidIdleSeconds < 30)
            {
                HasDetectedWorkStart = true;
                WorkSessionStart = now;
            }
            else
            {
                Mode = ActivityMode.OffDutyFor(OffDutyReason.WaitingForFirstActivity);
                return ContextAction.None;
            }
        }

        // 3. Evaluate meeting / call / presentation / focus guards
        var blockReasons = ActiveBlockReasons(snapshot);
        var hasActiveCallOrMeeting = blockReasons.Count > 0;

        // 4. Away detection (locked/asleep, or idle >= 90s while not in a passive meeting)
        const double awayIdleThreshold = 90;
        var isAway = snapshot.IsScreenLockedOrAsleep
            || (!hasActiveCallOrMeeting && snapshot.HidIdleSeconds >= awayIdleThreshold);

        if (isAway)
        {
            if (_awayStartedAt is null)
            {
                _awayStartedAt = now;
                _awayAccumulatedSeconds = snapshot.IsScreenLockedOrAsleep ? 0 : snapshot.HidIdleSeconds;
                _naturalBreakCreditedThisAway = false;
            }
            else
            {
                _awayAccumulatedSeconds += dt;
            }

            if (!_naturalBreakCreditedThisAway && _awayAccumulatedSeconds >= Preferences.AwayCreditSeconds)
            {
                _naturalBreakCreditedThisAway = true;
                Stats.NaturalBreaksCredited += 1;
                FinishCurrentSittingBout();
                ActivePostureSeconds = 0;
                ActiveEyeSeconds = 0;
                _flowDeferralStartedAt = null;
                SnoozedUntil = null;
            }

            if (_awayAccumulatedSeconds >= Preferences.SessionResetAwaySeconds)
            {
                HasDetectedWorkStart = false;
                WorkSessionStart = null;
            }

            var hadPending = _pendingNudge is not null;
            _pendingNudge = null;
            Mode = ActivityMode.AwayFrom(_awayStartedAt ?? now, _naturalBreakCreditedThisAway);
            return hadPending ? ContextAction.DismissPrompts("Stepped away from desk") : ContextAction.None;
        }

        _awayStartedAt = null;
        _awayAccumulatedSeconds = 0;
        _naturalBreakCreditedThisAway = false;

        // 5. While in a meeting/call/focus, accumulate sitting time silently without interrupting
        if (hasActiveCallOrMeeting)
        {
            Stats.ActiveDeskSecondsToday += dt;
            Stats.ContinuousSittingSeconds += dt;
            Stats.LongestSittingStreakSeconds = Math.Max(Stats.LongestSittingStreakSeconds, Stats.ContinuousSittingSeconds);
            ActivePostureSeconds += dt;
            ActiveEyeSeconds += dt;

            var isRealMeetingOrCall = blockReasons.Any(reason =>
                reason.Kind is not MeetingBlockKind.ManualPause and not MeetingBlockKind.FocusModeActive);
            if (isRealMeetingOrCall)
            {
                _currentMeetingSeconds += dt;
                Stats.RecordHourlyTick(now.Hour, dt, isDeepFocus: false, isMeeting: true);
            }
            else if (!blockReasons.Any(reason => reason.Kind == MeetingBlockKind.ManualPause))
            {
                var isDeep = snapshot.FrontmostAppCategory is WorkAppCategory.CodingAndWriting
                    or WorkAppCategory.DesignOrCreative;
                Stats.RecordHourlyTick(now.Hour, dt, isDeep, isMeeting: false);
            }

            _wasDeferredInMeeting = blockReasons.Any(r => r.Kind != MeetingBlockKind.ManualPause);
            _flowDeferralStartedAt = null;

            var hadPending = _pendingNudge is not null;
            _pendingNudge = null;
            Mode = ActivityMode.Deferred(blockReasons);
            return hadPending ? ContextAction.DismissPrompts("Meeting or Focus started") : ContextAction.None;
        }

        if (_currentMeetingSeconds > 0) FinalizeCompletedMeetingSession(now);

        // 6. Active desk time
        Stats.ActiveDeskSecondsToday += dt;
        Stats.ContinuousSittingSeconds += dt;
        Stats.LongestSittingStreakSeconds = Math.Max(Stats.LongestSittingStreakSeconds, Stats.ContinuousSittingSeconds);
        ActivePostureSeconds += dt;
        ActiveEyeSeconds += dt;
        var isDeepFocusCategory = snapshot.FrontmostAppCategory is WorkAppCategory.CodingAndWriting
            or WorkAppCategory.DesignOrCreative;
        Stats.RecordHourlyTick(now.Hour, dt, isDeepFocusCategory, isMeeting: false);
        if (Preferences.UseFrontmostAppContext)
        {
            AdaptationProfile.RecordActiveWork(snapshot.FrontmostAppCategory, dt, Stats.DateKey);
        }

        // 7. Handle an existing pending Tier-1 nudge
        if (_pendingNudge is (BreakKind pendingKind, DateTime pendingStartedAt, string pendingReason))
        {
            Mode = ActivityMode.Nudge(pendingKind, pendingStartedAt);
            if (pendingKind == BreakKind.EyeReset2020)
            {
                // Soft eye prompt dismisses gracefully after 25s without locking the screen
                if ((now - pendingStartedAt).TotalSeconds >= 25)
                {
                    _pendingNudge = null;
                    ActiveEyeSeconds = 0;
                    Mode = ActivityMode.Working();
                    return ContextAction.DismissPrompts("Eye reset window ended");
                }
                return ContextAction.None;
            }

            if (Preferences.AutoEscalateToFullScreen
                && (now - pendingStartedAt).TotalSeconds >= Preferences.NudgeAutoEscalateSeconds)
            {
                _pendingNudge = null;
                Mode = ActivityMode.InBreak(pendingKind);
                return ContextAction.EscalateToFullScreen(pendingKind, pendingReason);
            }
            return ContextAction.None;
        }

        // 8. Check snooze or imminent meeting courtesy (within 2 minutes)
        if (SnoozedUntil is DateTime snoozedUntil && now < snoozedUntil)
        {
            Mode = ActivityMode.Working();
            return ContextAction.None;
        }
        var meetingStartsVerySoon = snapshot.UpcomingCalendarEvents.Any(e =>
            e.Classification == EventClassification.Meeting && e.StartsSoon(120, now));
        if (meetingStartsVerySoon)
        {
            Mode = ActivityMode.Working();
            return ContextAction.None;
        }

        // 9. Determine whether a break is due
        var postureInterval = EffectivePostureIntervalSeconds;
        var sittingCap = Preferences.MaxContinuousSittingMinutes * 60.0;
        var eyeInterval = Preferences.EyeResetIntervalMinutes * 60.0;

        (BreakKind Kind, string Reason)? dueBreak = null;

        var marathonKey = snapshot.ScheduleInsight.NextMeetingTitle is string nextTitle
            ? $"{nextTitle}:{snapshot.ScheduleInsight.UpcomingMarathonMinutes}"
            : null;

        if (Stats.ContinuousSittingSeconds >= sittingCap)
        {
            dueBreak = (BreakKind.WalkingBreak, Localization.Loc.T("reason.sittingCap"));
        }
        else if (_wasDeferredInMeeting && ActivePostureSeconds >= postureInterval * 0.7)
        {
            dueBreak = (BreakKind.MicroStretch, Localization.Loc.T("reason.afterMeeting"));
        }
        else if (Preferences.ProactivePreMeetingBreaks
                 && snapshot.ScheduleInsight.IsMeetingMarathonImminent
                 && ActivePostureSeconds >= postureInterval * 0.6
                 && marathonKey != _lastPreMarathonKey)
        {
            _lastPreMarathonKey = marathonKey;
            dueBreak = (BreakKind.MicroStretch,
                $"Quick reset before your {snapshot.ScheduleInsight.UpcomingMarathonMinutes}m meeting block");
        }
        else if (ActivePostureSeconds >= postureInterval)
        {
            var mins = (int)(ActivePostureSeconds / 60);
            dueBreak = (BreakKind.MicroStretch, Localization.Loc.T("reason.posture", mins));
        }
        else if (Preferences.EyeResetEnabled && ActiveEyeSeconds >= eyeInterval)
        {
            dueBreak = (BreakKind.EyeReset2020, Localization.Loc.T("reason.eyeReset"));
        }

        _wasDeferredInMeeting = false;

        if (dueBreak is not (BreakKind dueKind, string dueReason))
        {
            _flowDeferralStartedAt = null;
            Mode = ActivityMode.Working();
            return ContextAction.None;
        }

        // 10. Flow / breakpoint protection (Iqbal & Bailey: task switches and input lulls minimize resumption lag)
        var isNaturalAppSwitchBreakpoint =
            snapshot.SecondsSinceAppSwitch is double sinceSwitch && sinceSwitch <= 4.0 && snapshot.HidIdleSeconds >= 1.5;

        var effectiveMaxDeferral = snapshot.ScheduleInsight.IsHighCognitiveLoadContext
            ? Math.Min(300, Preferences.MaxFlowDeferralSeconds * 1.5)
            : snapshot.IsInPeakFocusWindow
                ? Math.Min(270, Preferences.MaxFlowDeferralSeconds * 1.35)
                : Preferences.MaxFlowDeferralSeconds;

        if (!isNaturalAppSwitchBreakpoint && snapshot.HidIdleSeconds < Preferences.WaitForInputLullSeconds)
        {
            _flowDeferralStartedAt ??= now;
            var deferredFor = (now - _flowDeferralStartedAt.Value).TotalSeconds;
            if (deferredFor < effectiveMaxDeferral)
            {
                Mode = ActivityMode.Waiting();
                return ContextAction.None;
            }
        }

        _flowDeferralStartedAt = null;

        if (dueKind == BreakKind.EyeReset2020)
        {
            _pendingNudge = (BreakKind.EyeReset2020, now, dueReason);
            Mode = ActivityMode.Nudge(BreakKind.EyeReset2020, now);
            return ContextAction.ShowEyeResetNudge(dueReason);
        }

        if (Preferences.NudgeBeforeFullScreen)
        {
            _pendingNudge = (dueKind, now, dueReason);
            Mode = ActivityMode.Nudge(dueKind, now);
            return ContextAction.ShowNudge(dueKind, dueReason);
        }

        Mode = ActivityMode.InBreak(dueKind);
        return ContextAction.EscalateToFullScreen(dueKind, dueReason);
    }

    public void StartBreak(BreakKind kind)
    {
        _pendingNudge = null;
        _flowDeferralStartedAt = null;
        Mode = ActivityMode.InBreak(kind);
    }

    public void Snooze(int minutes, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        _pendingNudge = null;
        _flowDeferralStartedAt = null;
        SnoozedUntil = now.AddMinutes(minutes);
        if (Preferences.AdaptToBehavior)
        {
            AdaptationProfile.RecordContextualOutcome(
                BreakOutcomeKind.Snoozed, null, null, now.Hour, LastWorkCategory, LastEventLoad);
        }
        Mode = ActivityMode.Working();
    }

    public void MarkBreakCompleted(Exercise exercise, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        RolloverDayIfNeeded(now);
        _pendingNudge = null;
        _flowDeferralStartedAt = null;
        SnoozedUntil = null;
        Stats.RecordCompleted(exercise);
        _currentMeetingSeconds = 0;
        _lastCompletedMeetingMinutes = 0;
        _lastMeetingEndedAt = null;

        if (Preferences.AdaptToBehavior && exercise.BreakKind != BreakKind.EyeReset2020)
        {
            AdaptationProfile.RecordContextualOutcome(
                BreakOutcomeKind.Completed, exercise.Id, exercise.BodyRegion, now.Hour, LastWorkCategory, LastEventLoad);
        }

        switch (exercise.BreakKind)
        {
            case BreakKind.EyeReset2020:
                ActiveEyeSeconds = 0;
                break;
            case BreakKind.MicroStretch:
                ActivePostureSeconds = 0;
                ActiveEyeSeconds = 0;
                if (exercise.RequiresStanding) FinishCurrentSittingBout();
                break;
            case BreakKind.WalkingBreak:
                ActivePostureSeconds = 0;
                ActiveEyeSeconds = 0;
                FinishCurrentSittingBout();
                break;
        }

        Mode = ActivityMode.Working();
    }

    public void MarkBreakSkipped(BreakKind kind, Exercise? exercise = null, DateTime? at = null)
    {
        var now = at ?? DateTime.Now;
        _pendingNudge = null;
        _flowDeferralStartedAt = null;
        SnoozedUntil = null;
        Stats.BreaksSkipped += 1;
        if (Preferences.AdaptToBehavior && kind != BreakKind.EyeReset2020)
        {
            AdaptationProfile.RecordContextualOutcome(
                BreakOutcomeKind.Skipped, exercise?.Id, exercise?.BodyRegion, now.Hour, LastWorkCategory, LastEventLoad);
        }

        if (kind == BreakKind.EyeReset2020)
        {
            ActiveEyeSeconds = 0;
        }
        else
        {
            ActivePostureSeconds = 0;
            ActiveEyeSeconds = 0;
        }

        Mode = ActivityMode.Working();
    }

    public void RecordExerciseSwapped(Exercise exercise, DateTime? at = null)
    {
        if (!Preferences.AdaptToBehavior) return;
        var now = at ?? DateTime.Now;
        AdaptationProfile.RecordContextualOutcome(
            BreakOutcomeKind.SwappedAnother, exercise.Id, exercise.BodyRegion, now.Hour, LastWorkCategory, LastEventLoad);
    }

    /// <summary>Recent meeting/call duration if it ended within the last 10 minutes.</summary>
    public int RecentCompletedMeetingMinutes(DateTime now)
    {
        if (_lastMeetingEndedAt is not DateTime endedAt) return 0;
        return (now - endedAt).TotalSeconds <= 600 ? _lastCompletedMeetingMinutes : 0;
    }

    /// <summary>Merges today's calendar digest into the local stats without disturbing live timers.</summary>
    public void ApplyCalendarMeetingDigest(DailyMeetingDigest digest, DateTime? now = null)
    {
        RolloverDayIfNeeded(now ?? DateTime.Now);
        Stats.ApplyCalendarMeetingDigest(digest);
    }

    /// <summary>Clears today's counters and timing state for an explicit user reset.</summary>
    public void ResetTodayStats(DateTime? now = null)
    {
        Stats = new DailyErgonomicStats(DateKey.For(now ?? DateTime.Now));
        ResetTimers();
    }

    private void FinalizeCompletedMeetingSession(DateTime endedAt)
    {
        var durationSeconds = _currentMeetingSeconds;
        _currentMeetingSeconds = 0;
        if (durationSeconds >= 180) Stats.LiveCallSessionsCount += 1;
        var minutes = (int)Math.Round(durationSeconds / 60.0);
        if (minutes >= 15)
        {
            _lastCompletedMeetingMinutes = minutes;
            _lastMeetingEndedAt = endedAt;
        }
    }
    public void ResetTimers()
    {
        _pendingNudge = null;
        _flowDeferralStartedAt = null;
        SnoozedUntil = null;
        ActivePostureSeconds = 0;
        ActiveEyeSeconds = 0;
        Mode = HasDetectedWorkStart
            ? ActivityMode.Working()
            : ActivityMode.OffDutyFor(OffDutyReason.WaitingForFirstActivity);
    }

    /// <summary>Replaces the live stats object (used by persistence restore).</summary>
    public void RestoreStats(DailyErgonomicStats stats)
    {
        Stats = stats;
        _lastTick = null;
        ActivePostureSeconds = 0;
        ActiveEyeSeconds = 0;
    }

    public void RestoreWorkSession(bool detected, DateTime? start)
    {
        HasDetectedWorkStart = detected;
        WorkSessionStart = start;
        if (!detected)
        {
            Mode = ActivityMode.OffDutyFor(OffDutyReason.WaitingForFirstActivity);
        }
    }

    private void FinishCurrentSittingBout()
    {
        Stats.RecordSittingBout(Stats.ContinuousSittingSeconds);
        Stats.ContinuousSittingSeconds = 0;
    }

    private ContextAction TransitionOffDuty(OffDutyReason reason)
    {
        var hadPending = _pendingNudge is not null;
        _pendingNudge = null;
        _flowDeferralStartedAt = null;
        Mode = ActivityMode.OffDutyFor(reason);
        return hadPending ? ContextAction.DismissPrompts(Mode.StatusTitle) : ContextAction.None;
    }

    private List<MeetingBlockReason> ActiveBlockReasons(SignalSnapshot snapshot)
    {
        var reasons = new List<MeetingBlockReason>();
        if (snapshot.ManualPauseUntil is DateTime pauseUntil && snapshot.Now < pauseUntil)
        {
            reasons.Add(new MeetingBlockReason(MeetingBlockKind.ManualPause));
        }

        if (Preferences.DetectHardwareCalls)
        {
            if (snapshot.IsMicrophoneActive)
            {
                reasons.Add(new MeetingBlockReason(
                    snapshot.IsTeamsRunning ? MeetingBlockKind.TeamsCallRunning : MeetingBlockKind.MicrophoneActive));
            }
            if (snapshot.IsCameraActive)
            {
                reasons.Add(new MeetingBlockReason(MeetingBlockKind.CameraActive));
            }
        }

        if (snapshot.IsFullScreenPresentation)
        {
            reasons.Add(new MeetingBlockReason(MeetingBlockKind.FullScreenPresentation));
        }
        if (Preferences.DetectFocusMode && snapshot.IsFocusModeActive)
        {
            reasons.Add(new MeetingBlockReason(MeetingBlockKind.FocusModeActive));
        }
        if (snapshot.TeamsPresence is { IsInCallOrBusy: true } presence)
        {
            reasons.Add(new MeetingBlockReason(MeetingBlockKind.TeamsPresenceBusy, presence.Activity));
        }

        foreach (var calendarEvent in snapshot.ActiveCalendarEvents)
        {
            if (!calendarEvent.IsActiveAt(snapshot.Now)) continue;
            if (calendarEvent.Classification == EventClassification.PersonalOrAway) continue;
            reasons.Add(calendarEvent.Source switch
            {
                CalendarSource.MicrosoftOutlook => new MeetingBlockReason(MeetingBlockKind.OutlookCalendarMeeting, calendarEvent.Title),
                CalendarSource.GoogleCalendar => new MeetingBlockReason(MeetingBlockKind.GoogleCalendarMeeting, calendarEvent.Title),
                _ => new MeetingBlockReason(MeetingBlockKind.WindowsCalendarMeeting, calendarEvent.Title),
            });
        }

        return reasons;
    }

    private void RolloverDayIfNeeded(DateTime now)
    {
        var todayKey = DateKey.For(now);
        if (Stats.DateKey == todayKey) return;

        if (Stats.ContinuousSittingSeconds > 0) FinishCurrentSittingBout();
        var finalizedPreviousDay = Stats;
        OnDayRollover?.Invoke(finalizedPreviousDay);

        Stats = new DailyErgonomicStats(todayKey);
        AdaptationProfile.RolloverDayIfNeeded(todayKey);
        HasDetectedWorkStart = false;
        WorkSessionStart = null;
        ActivePostureSeconds = 0;
        ActiveEyeSeconds = 0;
        _awayStartedAt = null;
        _awayAccumulatedSeconds = 0;
        _pendingNudge = null;
        _flowDeferralStartedAt = null;
        _currentMeetingSeconds = 0;
        _lastCompletedMeetingMinutes = 0;
        _lastMeetingEndedAt = null;
        SnoozedUntil = null;
        _lastPreMarathonKey = null;
    }
}

public static class ScheduleAnalyzer
{
    /// <summary>Analyzes active and upcoming meetings within the next 4 hours for gaps, load and marathons.</summary>
    public static ScheduleInsight Analyze(
        IReadOnlyList<CalendarEventSummary> activeEvents,
        IReadOnlyList<CalendarEventSummary> upcomingEvents,
        DateTime now)
    {
        var upcomingMeetings = upcomingEvents
            .Where(e => !e.IsAllDay && e.IsBusy && e.Classification == EventClassification.Meeting && e.StartDate > now)
            .OrderBy(e => e.StartDate)
            .ToList();

        var activeMeetings = activeEvents
            .Where(e => !e.IsAllDay && e.IsBusy && e.Classification == EventClassification.Meeting && e.IsActiveAt(now))
            .OrderBy(e => e.StartDate)
            .ToList();

        var activeFocusBlocks = activeEvents
            .Where(e => !e.IsAllDay && e.IsBusy && e.Classification == EventClassification.FocusBlock && e.IsActiveAt(now))
            .ToList();

        var activeLoad = HighestLoad(activeMeetings.Concat(activeFocusBlocks).ToList());
        var upcomingLoad = HighestLoad(upcomingMeetings) ?? EventLoad.Standard;

        if (upcomingMeetings.Count == 0)
        {
            if (activeMeetings.Count > 0)
            {
                var current = activeMeetings[0];
                var remaining = Math.Max(1, (int)Math.Ceiling((current.EndDate - now).TotalMinutes));
                return new ScheduleInsight
                {
                    UpcomingMarathonMinutes = remaining,
                    SummaryBanner = $"In meeting: {current.Title} (~{remaining}m left)",
                    ActiveMeetingLoad = activeLoad,
                    UpcomingMaxLoad = upcomingLoad,
                };
            }

            if (activeLoad is not null)
            {
                return new ScheduleInsight
                {
                    ActiveMeetingLoad = activeLoad,
                    UpcomingMaxLoad = upcomingLoad,
                };
            }

            return ScheduleInsight.Empty;
        }

        var next = upcomingMeetings[0];
        var minutesUntil = Math.Max(0, (int)Math.Floor((next.StartDate - now).TotalMinutes));

        // Merge back-to-back upcoming meetings separated by <= 5 minutes
        var chainEnd = next.EndDate;
        foreach (var calendarEvent in upcomingMeetings.Skip(1))
        {
            var gapSeconds = (calendarEvent.StartDate - chainEnd).TotalSeconds;
            if (gapSeconds <= 300)
            {
                if (calendarEvent.EndDate > chainEnd) chainEnd = calendarEvent.EndDate;
            }
            else
            {
                break;
            }
        }
        var marathonMinutes = Math.Max(0, (int)Math.Round((chainEnd - next.StartDate).TotalMinutes, MidpointRounding.AwayFromZero));

        // Pre-meeting marathon window: >= 75 min contiguous block starting in 3..12 minutes
        var isMarathonImminent = activeMeetings.Count == 0
                                 && marathonMinutes >= 75
                                 && minutesUntil is >= 3 and <= 12;

        var gapMinutes = activeMeetings.Count == 0 && minutesUntil <= 15 ? minutesUntil : (int?)null;

        string banner;
        if (activeMeetings.Count > 0)
        {
            var current = activeMeetings[0];
            var remaining = Math.Max(1, (int)Math.Ceiling((current.EndDate - now).TotalMinutes));
            banner = $"In meeting: {current.Title} (~{remaining}m left) · next: {next.Title}";
        }
        else if (isMarathonImminent)
        {
            banner = $"{marathonMinutes}m meeting block in {minutesUntil}m · great window to stretch first";
        }
        else if (minutesUntil <= 60)
        {
            banner = $"Next: {next.Title} in {minutesUntil}m";
        }
        else
        {
            var hours = minutesUntil / 60;
            var mins = minutesUntil % 60;
            var timeText = mins > 0 ? $"{hours}h {mins}m" : $"{hours}h";
            banner = $"Clear for {timeText} · next: {next.Title}";
        }

        return new ScheduleInsight
        {
            NextMeetingTitle = next.Title,
            MinutesUntilNextMeeting = minutesUntil,
            UpcomingMarathonMinutes = marathonMinutes,
            IsMeetingMarathonImminent = isMarathonImminent,
            AvailableGapMinutes = gapMinutes,
            MeetingsAheadCount = upcomingMeetings.Count,
            SummaryBanner = banner,
            ActiveMeetingLoad = activeLoad,
            UpcomingMaxLoad = upcomingLoad,
        };
    }

    private static EventLoad? HighestLoad(IReadOnlyList<CalendarEventSummary> events)
    {
        if (events.Count == 0) return null;
        if (events.Any(e => e.Load == EventLoad.HighFocus)) return EventLoad.HighFocus;
        if (events.Any(e => e.Load == EventLoad.Standard)) return EventLoad.Standard;
        return EventLoad.Light;
    }
}
