namespace Sukun.Core;

/// <summary>
/// Science-backed adaptive break guidance derived from the user's learned rhythm, current
/// meeting load, time of day, and sitting streak. All inputs stay local.
/// </summary>
public sealed class AdaptiveBreakGuidance
{
    /// <summary>Contextual pacing multiplier applied to the base micro-stretch interval (0.85...1.45).</summary>
    public double PacingMultiplier { get; init; } = 1.0;

    /// <summary>True during the user's learned peak focus window while doing deep work.</summary>
    public bool IsPeakFocusProtectionActive { get; init; }

    /// <summary>True during the post-lunch metabolic window or after a long unbroken sit.</summary>
    public bool PreferStanding { get; init; }

    /// <summary>True after a meeting/call or during high cognitive event load.</summary>
    public bool PreferDecompression { get; init; }

    /// <summary>True during the post-lunch cardiometabolic window specifically.</summary>
    public bool IsPostLunchMetabolicWindow { get; init; }

    /// <summary>Ordered body-region priorities for this moment; empty means use the normal work defaults.</summary>
    public IReadOnlyList<BodyRegion> PriorityRegions { get; init; } = Array.Empty<BodyRegion>();

    /// <summary>Short localized explanation for UI and coach prompts, when a contextual rule applies.</summary>
    public string? HeadlineReason { get; init; }

    /// <summary>Localized concise tags explaining why Sukun adapted.</summary>
    public IReadOnlyList<string> ActivePlanBadges { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Deterministic policy that combines the learned contextual bandit with ergonomic rules:
/// protect peak focus, bias standing after lunch/long sitting, and decompress after meetings.
/// </summary>
public static class AdaptiveBreakPolicy
{
    public static AdaptiveBreakGuidance Evaluate(
        DateTime now,
        WorkAppCategory workCategory,
        ScheduleInsight scheduleInsight,
        AdaptationProfile adaptationProfile,
        WorkRhythmSummary? rhythmSummary,
        int continuousSittingMinutes,
        int recentMeetingMinutes = 0)
    {
        var hour = now.Hour;
        var minuteOfDay = now.Hour * 60 + now.Minute;
        var activeLoad = scheduleInsight?.ActiveMeetingLoad ?? scheduleInsight?.UpcomingMaxLoad ?? EventLoad.Standard;
        var multiplier = adaptationProfile.ContextualIntervalMultiplier(hour, workCategory, activeLoad);

        var isDeepWork = workCategory is WorkAppCategory.CodingAndWriting or WorkAppCategory.DesignOrCreative;
        var inPeakWindow = rhythmSummary?.PeakFocusWindow?.Contains(hour) == true;
        var isPeakFocusProtection = inPeakWindow && isDeepWork;

        // 12:30–15:00 is the post-lunch cardiometabolic window.
        var isPostLunchWindow = minuteOfDay >= 750 && minuteOfDay < 900;
        var isAfternoonDip = hour is >= 13 and <= 15 && !inPeakWindow;

        if (isPeakFocusProtection)
        {
            multiplier = Math.Min(1.45, multiplier + 0.10);
        }
        else if (isAfternoonDip && multiplier > 1.0 && multiplier <= 1.12)
        {
            multiplier = 1.0;
        }
        multiplier = Math.Clamp(multiplier, 0.85, 1.45);

        var preferDecompression = recentMeetingMinutes >= 20 || scheduleInsight?.IsHighCognitiveLoadContext == true;
        var seatedConstrained = scheduleInsight?.ShouldPreferShortSeatedBreak == true;
        var preferStanding = !seatedConstrained
                             && ((isPostLunchWindow && continuousSittingMinutes >= 25)
                                 || continuousSittingMinutes >= 50);

        var priorityRegions = new List<BodyRegion>();
        string? headlineReason = null;
        var badges = new List<string>();
        var hasPeakBadge = false;

        if (preferDecompression)
        {
            priorityRegions.AddRange(new[] { BodyRegion.Neck, BodyRegion.Shoulders, BodyRegion.Chest });
            if (recentMeetingMinutes >= 20)
            {
                headlineReason = Localization.Loc.T("adaptive.reason.postMeeting", recentMeetingMinutes);
                badges.Add(Localization.Loc.T("adaptive.badge.postMeeting"));
            }
            else
            {
                headlineReason = Localization.Loc.T("adaptive.reason.highFocus");
                badges.Add(Localization.Loc.T("adaptive.badge.highFocus"));
            }
        }
        else if (isPostLunchWindow && preferStanding)
        {
            priorityRegions.AddRange(new[] { BodyRegion.Legs, BodyRegion.Hips, BodyRegion.Calves, BodyRegion.Spine });
            headlineReason = Localization.Loc.T("adaptive.reason.postLunch");
            badges.Add(Localization.Loc.T("adaptive.badge.postLunch"));
        }
        else if (isPeakFocusProtection)
        {
            priorityRegions.AddRange(new[] { BodyRegion.Wrists, BodyRegion.Neck, BodyRegion.Spine, BodyRegion.Shoulders });
            if (rhythmSummary?.PeakFocusWindow is { } peak)
            {
                badges.Add(Localization.Loc.T("adaptive.badge.peakFocus", peak.FormattedRange));
                hasPeakBadge = true;
            }
        }
        else if (isAfternoonDip)
        {
            priorityRegions.AddRange(new[] { BodyRegion.Spine, BodyRegion.Hips, BodyRegion.Legs, BodyRegion.Shoulders });
            badges.Add(Localization.Loc.T("adaptive.badge.afternoon"));
        }

        if (rhythmSummary?.PeakFocusWindow is { } peakWindow && !hasPeakBadge)
        {
            badges.Add(Localization.Loc.T("adaptive.badge.peakFocus", peakWindow.FormattedRange));
        }
        if (rhythmSummary?.HeaviestMeetingPeriod is { } heaviest)
        {
            badges.Add(Localization.Loc.T("adaptive.badge.heaviestCalls", heaviest.DisplayName()));
        }
        if (preferStanding && !badges.Contains(Localization.Loc.T("adaptive.badge.postLunch"), StringComparer.Ordinal))
        {
            badges.Add(Localization.Loc.T("adaptive.badge.standing"));
        }

        return new AdaptiveBreakGuidance
        {
            PacingMultiplier = multiplier,
            IsPeakFocusProtectionActive = isPeakFocusProtection,
            PreferStanding = preferStanding,
            PreferDecompression = preferDecompression,
            IsPostLunchMetabolicWindow = isPostLunchWindow && preferStanding,
            PriorityRegions = priorityRegions,
            HeadlineReason = headlineReason,
            ActivePlanBadges = badges,
        };
    }
}
