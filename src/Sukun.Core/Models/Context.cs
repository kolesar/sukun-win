namespace Sukun.Core;

public enum OffDutyReason
{
    [RawValue("pausedByUser")] PausedByUser,
    [RawValue("outsideWorkHours")] OutsideWorkHours,
    [RawValue("weekend")] Weekend,
    [RawValue("waitingForFirstActivity")] WaitingForFirstActivity,
}

public enum MeetingBlockKind
{
    [RawValue("microphoneActive")] MicrophoneActive,
    [RawValue("cameraActive")] CameraActive,
    [RawValue("fullScreenPresentation")] FullScreenPresentation,
    [RawValue("focusModeActive")] FocusModeActive,
    [RawValue("teamsCallRunning")] TeamsCallRunning,
    [RawValue("teamsPresenceBusy")] TeamsPresenceBusy,
    [RawValue("windowsCalendarMeeting")] WindowsCalendarMeeting,
    [RawValue("outlookCalendarMeeting")] OutlookCalendarMeeting,
    [RawValue("googleCalendarMeeting")] GoogleCalendarMeeting,
    [RawValue("manualPause")] ManualPause,
}

/// <summary>A reason prompting is suppressed, optionally carrying a meeting title or Teams activity.</summary>
public sealed record MeetingBlockReason(MeetingBlockKind Kind, string? Detail = null)
{
    public string DisplayLabel => Kind switch
    {
        MeetingBlockKind.TeamsPresenceBusy => Localization.Loc.T("block.teamsPresenceBusy", Detail),
        MeetingBlockKind.WindowsCalendarMeeting => Localization.Loc.T("block.windowsCalendarMeeting", Detail),
        MeetingBlockKind.OutlookCalendarMeeting => Localization.Loc.T("block.outlookCalendarMeeting", Detail),
        MeetingBlockKind.GoogleCalendarMeeting => Localization.Loc.T("block.googleCalendarMeeting", Detail),
        _ => Localization.Loc.T($"block.{Kind.ToRaw()}"),
    };

    public override string ToString() => DisplayLabel;
}

public enum ActivityState
{
    [RawValue("offDuty")] OffDuty,
    [RawValue("working")] Working,
    [RawValue("away")] Away,
    [RawValue("deferredInMeeting")] DeferredInMeeting,
    [RawValue("waitingForTypingLull")] WaitingForTypingLull,
    [RawValue("nudgePending")] NudgePending,
    [RawValue("inBreak")] InBreak,
}

/// <summary>The deterministic context state machine's current mode.</summary>
public sealed record ActivityMode
{
    public ActivityState State { get; init; } = ActivityState.OffDuty;
    public OffDutyReason OffDuty { get; init; } = OffDutyReason.WaitingForFirstActivity;
    public DateTime AwaySince { get; init; }
    public bool NaturalBreakCredited { get; init; }
    public IReadOnlyList<MeetingBlockReason> MeetingReasons { get; init; } = Array.Empty<MeetingBlockReason>();
    public BreakKind PendingKind { get; init; }
    public DateTime PendingStartedAt { get; init; }
    public BreakKind BreakKind { get; init; }

    public static ActivityMode OffDutyFor(OffDutyReason reason) => new() { State = ActivityState.OffDuty, OffDuty = reason };
    public static ActivityMode Working() => new() { State = ActivityState.Working };
    public static ActivityMode AwayFrom(DateTime since, bool credited) =>
        new() { State = ActivityState.Away, AwaySince = since, NaturalBreakCredited = credited, BreakKind = BreakKind.MicroStretch };
    public static ActivityMode Deferred(IReadOnlyList<MeetingBlockReason> reasons) =>
        new() { State = ActivityState.DeferredInMeeting, MeetingReasons = reasons };
    public static ActivityMode Waiting() => new() { State = ActivityState.WaitingForTypingLull };
    public static ActivityMode Nudge(BreakKind kind, DateTime startedAt) =>
        new() { State = ActivityState.NudgePending, PendingKind = kind, PendingStartedAt = startedAt };
    public static ActivityMode InBreak(BreakKind kind) => new() { State = ActivityState.InBreak, BreakKind = kind };

    public string StatusTitle => State switch
    {
        ActivityState.OffDuty => OffDuty switch
        {
            OffDutyReason.PausedByUser => Localization.Loc.T("status.remindersPaused"),
            OffDutyReason.OutsideWorkHours => Localization.Loc.T("status.outsideWorkHours"),
            OffDutyReason.Weekend => Localization.Loc.T("status.weekend"),
            _ => Localization.Loc.T("status.waitingForWorkStart"),
        },
        ActivityState.Working => Localization.Loc.T("status.activeAtDesk"),
        ActivityState.Away => NaturalBreakCredited
            ? Localization.Loc.T("status.awayCredited")
            : Localization.Loc.T("status.steppedAway"),
        ActivityState.DeferredInMeeting => MeetingReasons.Count > 0
            ? Localization.Loc.T("status.pausedReason", MeetingReasons[0].DisplayLabel)
            : Localization.Loc.T("status.pausedInMeeting"),
        ActivityState.WaitingForTypingLull => Localization.Loc.T("status.breakDueWaiting"),
        ActivityState.NudgePending => Localization.Loc.T("status.nudgeReady", PendingKind.Title()),
        ActivityState.InBreak => Localization.Loc.T("status.inBreak", BreakKind.Title()),
        _ => Localization.Loc.T("status.activeAtDesk"),
    };
}

public enum CalendarSource
{
    [RawValue("appleEventKit")] WindowsCalendar,
    [RawValue("microsoftOutlook")] MicrosoftOutlook,
    [RawValue("googleCalendar")] GoogleCalendar,
    [RawValue("icsSubscription")] IcsSubscription,
}

public enum EventClassification
{
    [RawValue("meeting")] Meeting,
    [RawValue("focusBlock")] FocusBlock,
    [RawValue("personalOrAway")] PersonalOrAway,
}

public enum EventLoad
{
    [RawValue("light")] Light,
    [RawValue("standard")] Standard,
    [RawValue("highFocus")] HighFocus,
}

public sealed record CalendarEventSummary
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Title { get; init; } = string.Empty;
    public DateTime StartDate { get; init; }
    public DateTime EndDate { get; init; }
    public bool IsAllDay { get; init; }
    public bool IsBusy { get; init; } = true;
    public CalendarSource Source { get; init; } = CalendarSource.WindowsCalendar;
    public EventClassification Classification { get; init; } = EventClassification.Meeting;
    public EventLoad Load { get; init; } = EventLoad.Standard;
    /// <summary>Source UID (iCalendar UID or Graph event id) used for exact de-duplication.</summary>
    public string? Uid { get; init; }
    /// <summary>Attendee count when the source exposes it; improves meeting-load scoring.</summary>
    public int AttendeeCount { get; init; }
    /// <summary>True when the calendar marks the block as free (TRANSP:TRANSPARENT / showAs=free).</summary>
    public bool IsTransparent { get; init; }

    public bool IsActiveAt(DateTime date) => !IsAllDay && IsBusy && StartDate <= date && EndDate > date;

    public bool StartsSoon(double seconds, DateTime date) =>
        !IsAllDay && IsBusy && StartDate > date && (StartDate - date).TotalSeconds <= seconds;
}

public sealed record TeamsPresenceSnapshot(string Availability, string Activity, DateTime FetchedAt)
{
    private static readonly HashSet<string> BusyActivities = new(StringComparer.OrdinalIgnoreCase)
    {
        "InACall", "InAMeeting", "InAConferenceCall", "Presenting", "UrgentInterruptionsOnly",
    };

    private static readonly HashSet<string> BusyAvailability = new(StringComparer.OrdinalIgnoreCase)
    {
        "Busy", "DoNotDisturb",
    };

    public bool IsInCallOrBusy =>
        BusyActivities.Contains(Activity)
        || (BusyAvailability.Contains(Availability) && !string.Equals(Activity, "Available", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Everything the deterministic engine needs to decide what to do this tick.</summary>
public sealed record SignalSnapshot
{
    public DateTime Now { get; init; } = DateTime.Now;
    public double HidIdleSeconds { get; init; }
    public bool IsScreenLockedOrAsleep { get; init; }
    public bool IsMicrophoneActive { get; init; }
    public bool IsCameraActive { get; init; }
    public bool IsFullScreenPresentation { get; init; }
    public bool IsFocusModeActive { get; init; }
    public bool IsTeamsRunning { get; init; }
    public IReadOnlyList<CalendarEventSummary> ActiveCalendarEvents { get; init; } = Array.Empty<CalendarEventSummary>();
    public IReadOnlyList<CalendarEventSummary> UpcomingCalendarEvents { get; init; } = Array.Empty<CalendarEventSummary>();
    public TeamsPresenceSnapshot? TeamsPresence { get; init; }
    public DateTime? ManualPauseUntil { get; init; }
    public bool IsBreakOverlayVisible { get; init; }
    public WorkAppCategory FrontmostAppCategory { get; init; } = WorkAppCategory.Other;
    public string? FrontmostAppName { get; init; }
    public ScheduleInsight ScheduleInsight { get; init; } = ScheduleInsight.Empty;
    public double AdaptiveIntervalMultiplier { get; init; } = 1.0;
    /// <summary>Seconds since the user last switched foreground apps (a natural task breakpoint).</summary>
    public double? SecondsSinceAppSwitch { get; init; }

    /// <summary>True when the current hour falls inside the learned peak focus window.</summary>
    public bool IsInPeakFocusWindow { get; init; }
}

public enum WorkAppCategory
{
    [RawValue("codingAndWriting")] CodingAndWriting,
    [RawValue("videoOrComms")] VideoOrComms,
    [RawValue("designOrCreative")] DesignOrCreative,
    [RawValue("readingOrBrowsing")] ReadingOrBrowsing,
    [RawValue("other")] Other,
}

public static class WorkAppCategoryInfo
{
    public static string DisplayName(this WorkAppCategory category) =>
        Localization.Loc.T($"workCategory.{category.ToRaw()}");

    public static IReadOnlyList<BodyRegion> PreferredRegions(this WorkAppCategory category) => category switch
    {
        WorkAppCategory.CodingAndWriting => new[] { BodyRegion.Wrists, BodyRegion.Neck, BodyRegion.Chest, BodyRegion.Spine },
        WorkAppCategory.VideoOrComms => new[] { BodyRegion.Chest, BodyRegion.Shoulders, BodyRegion.Neck, BodyRegion.Hips },
        WorkAppCategory.DesignOrCreative => new[] { BodyRegion.Shoulders, BodyRegion.Wrists, BodyRegion.Neck, BodyRegion.Spine },
        WorkAppCategory.ReadingOrBrowsing => new[] { BodyRegion.Hips, BodyRegion.Legs, BodyRegion.Calves, BodyRegion.Spine },
        _ => new[] { BodyRegion.Neck, BodyRegion.Shoulders, BodyRegion.Spine, BodyRegion.Hips },
    };

    public static string CoachHint(this WorkAppCategory category) => category switch
    {
        WorkAppCategory.CodingAndWriting => "Focused keyboard/mouse work — prioritize wrists, neck, and thoracic extension.",
        WorkAppCategory.VideoOrComms => "Screen calls and messaging — prioritize chest opening, shoulder release, and standing.",
        WorkAppCategory.DesignOrCreative => "Precision pointer work — prioritize shoulders, wrists, and cervical alignment.",
        WorkAppCategory.ReadingOrBrowsing => "Sustained visual focus — prioritize hip mobility, legs, and posture reset.",
        _ => "Balanced full-body desk mobility.",
    };
}

public sealed record WorkContextSnapshot(WorkAppCategory Category, string? AppName, string? ProcessName);

public sealed record ScheduleInsight
{
    public string? NextMeetingTitle { get; init; }
    public int? MinutesUntilNextMeeting { get; init; }
    public int UpcomingMarathonMinutes { get; init; }
    public bool IsMeetingMarathonImminent { get; init; }
    public int? AvailableGapMinutes { get; init; }
    public int MeetingsAheadCount { get; init; }
    public string? SummaryBanner { get; init; }
    public EventLoad? ActiveMeetingLoad { get; init; }
    public EventLoad UpcomingMaxLoad { get; init; } = EventLoad.Standard;

    public static ScheduleInsight Empty { get; } = new() { UpcomingMaxLoad = EventLoad.Standard };

    /// <summary>True when a meeting starts in 2..6 minutes, so only a quick seated stretch makes sense.</summary>
    public bool ShouldPreferShortSeatedBreak => AvailableGapMinutes is int gap && gap >= 2 && gap <= 6;

    /// <summary>True when either an active or upcoming block is high cognitive focus.</summary>
    public bool IsHighCognitiveLoadContext => ActiveMeetingLoad == EventLoad.HighFocus || UpcomingMaxLoad == EventLoad.HighFocus;
}

public enum ContextActionKind
{
    [RawValue("none")] None,
    [RawValue("showNudge")] ShowNudge,
    [RawValue("showEyeResetNudge")] ShowEyeResetNudge,
    [RawValue("escalateToFullScreen")] EscalateToFullScreen,
    [RawValue("dismissPrompts")] DismissPrompts,
}

public sealed record ContextAction
{
    public ContextActionKind Kind { get; init; } = ContextActionKind.None;
    public BreakKind BreakKind { get; init; }
    public string Reason { get; init; } = string.Empty;

    public static ContextAction None { get; } = new();
    public static ContextAction ShowNudge(BreakKind kind, string reason) =>
        new() { Kind = ContextActionKind.ShowNudge, BreakKind = kind, Reason = reason };
    public static ContextAction ShowEyeResetNudge(string reason) =>
        new() { Kind = ContextActionKind.ShowEyeResetNudge, BreakKind = BreakKind.EyeReset2020, Reason = reason };
    public static ContextAction EscalateToFullScreen(BreakKind kind, string reason) =>
        new() { Kind = ContextActionKind.EscalateToFullScreen, BreakKind = kind, Reason = reason };
    public static ContextAction DismissPrompts(string reason) =>
        new() { Kind = ContextActionKind.DismissPrompts, Reason = reason };
}
