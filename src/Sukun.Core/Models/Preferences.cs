using Sukun.Core.Prayer;

namespace Sukun.Core;

/// <summary>
/// Complete user configuration. Every field carries the same default as the macOS app so
/// partially written JSON documents load without losing settings.
/// </summary>
public sealed class ErgonomicPreferences
{
    public bool IsEnabled { get; set; } = true;
    public bool WeekdaysOnly { get; set; } = true;
    public bool RespectWorkHours { get; set; } = true;
    public int StartHour { get; set; } = 8;
    public int EndHour { get; set; } = 18;

    /// <summary>Evidence-based musculoskeletal &amp; cardiometabolic default: 30 minutes active sitting.</summary>
    public int MicroBreakIntervalMinutes { get; set; } = 30;
    /// <summary>Minimum hold / break duration in seconds.</summary>
    public int MinHoldSeconds { get; set; } = 30;
    /// <summary>20-20-20 visual hygiene interval (minutes of active screen work).</summary>
    public bool EyeResetEnabled { get; set; } = true;
    public int EyeResetIntervalMinutes { get; set; } = 20;
    /// <summary>Hard continuous sitting cap (Stanford EHS / OSHA): 120 minutes.</summary>
    public int MaxContinuousSittingMinutes { get; set; } = 120;

    /// <summary>Natural away credit: stepping away for this long resets the active micro-break timer.</summary>
    public int AwayCreditSeconds { get; set; } = 150;
    /// <summary>Long away threshold (45 min) starts a fresh work session.</summary>
    public int SessionResetAwaySeconds { get; set; } = 2700;

    /// <summary>Tier-1 soft floating HUD before optional escalation to full-screen overlay.</summary>
    public bool NudgeBeforeFullScreen { get; set; } = true;
    public int NudgeAutoEscalateSeconds { get; set; } = 25;
    public bool AutoEscalateToFullScreen { get; set; }

    /// <summary>Flow protection: wait for a short input pause before showing a nudge, up to max deferral.</summary>
    public int WaitForInputLullSeconds { get; set; } = 5;
    public int MaxFlowDeferralSeconds { get; set; } = 180;

    public bool SoundEnabled { get; set; } = true;
    public double SoundVolume { get; set; } = 0.55;
    public SoundTheme SoundTheme { get; set; } = SoundTheme.GentleChime;
    public bool MuteSoundsInCallsOrFocus { get; set; } = true;
    public bool VoiceCoachEnabled { get; set; }

    public BreathCadence BreathCadence { get; set; } = BreathCadence.Resonance446;
    public bool CalmTimerMode { get; set; }

    public bool DetectHardwareCalls { get; set; } = true;
    public bool DetectFocusMode { get; set; } = true;
    /// <summary>Legacy JSON flag. ICS feeds are now always read when present; no UI toggle.</summary>
    public bool UseWindowsCalendar { get; set; }
    public bool UseMicrosoft365 { get; set; }
    public string MsClientId { get; set; } = string.Empty;
    public string MsTenantId { get; set; } = "common";

    public bool ProactivePreMeetingBreaks { get; set; } = true;
    public bool AdaptToBehavior { get; set; } = true;
    public bool UseFrontmostAppContext { get; set; } = true;

    /// <summary>Optional coaching provider (local Ollama / OpenAI-compatible / deterministic).</summary>
    public bool UseOnDeviceCoach { get; set; } = true;
    public string CoachProviderId { get; set; } = "auto";
    public string CoachEndpoint { get; set; } = "http://127.0.0.1:11434/v1";
    /// <summary>One-time migration marker for the old deterministic-by-default coach.</summary>
    public int CoachProviderMigrationVersion { get; set; }
    public string CoachModel { get; set; } = "llama3.2";
    public string CoachApiKey { get; set; } = string.Empty;
    public string UserErgonomicNote { get; set; } = string.Empty;

    public PrayerPreferences Prayer { get; set; } = new();

    /// <summary>UI theme: "system", "dark", or "light".</summary>
    public string AppTheme { get; set; } = "system";

    /// <summary>Interface language code, or "system" to follow Windows.</summary>
    public string AppLanguage { get; set; } = "system";

    /// <summary>Quietly check GitHub Releases once per day.</summary>
    public bool AutoCheckForUpdates { get; set; } = true;
    public string SkippedUpdateVersion { get; set; } = string.Empty;

    public bool HasCompletedOnboarding { get; set; }

    public ErgonomicPreferences Clone() => new()
    {
        IsEnabled = IsEnabled,
        WeekdaysOnly = WeekdaysOnly,
        RespectWorkHours = RespectWorkHours,
        StartHour = StartHour,
        EndHour = EndHour,
        MicroBreakIntervalMinutes = MicroBreakIntervalMinutes,
        MinHoldSeconds = MinHoldSeconds,
        EyeResetEnabled = EyeResetEnabled,
        EyeResetIntervalMinutes = EyeResetIntervalMinutes,
        MaxContinuousSittingMinutes = MaxContinuousSittingMinutes,
        AwayCreditSeconds = AwayCreditSeconds,
        SessionResetAwaySeconds = SessionResetAwaySeconds,
        NudgeBeforeFullScreen = NudgeBeforeFullScreen,
        NudgeAutoEscalateSeconds = NudgeAutoEscalateSeconds,
        AutoEscalateToFullScreen = AutoEscalateToFullScreen,
        WaitForInputLullSeconds = WaitForInputLullSeconds,
        MaxFlowDeferralSeconds = MaxFlowDeferralSeconds,
        SoundEnabled = SoundEnabled,
        SoundVolume = SoundVolume,
        SoundTheme = SoundTheme,
        MuteSoundsInCallsOrFocus = MuteSoundsInCallsOrFocus,
        VoiceCoachEnabled = VoiceCoachEnabled,
        BreathCadence = BreathCadence,
        CalmTimerMode = CalmTimerMode,
        DetectHardwareCalls = DetectHardwareCalls,
        DetectFocusMode = DetectFocusMode,
        UseWindowsCalendar = UseWindowsCalendar,
        UseMicrosoft365 = UseMicrosoft365,
        MsClientId = MsClientId,
        MsTenantId = MsTenantId,
        ProactivePreMeetingBreaks = ProactivePreMeetingBreaks,
        AdaptToBehavior = AdaptToBehavior,
        UseFrontmostAppContext = UseFrontmostAppContext,
        UseOnDeviceCoach = UseOnDeviceCoach,
        CoachProviderId = CoachProviderId,
        CoachProviderMigrationVersion = CoachProviderMigrationVersion,
        CoachEndpoint = CoachEndpoint,
        CoachModel = CoachModel,
        CoachApiKey = CoachApiKey,
        UserErgonomicNote = UserErgonomicNote,
        Prayer = Prayer.Clone(),
        AppTheme = AppTheme,
        AppLanguage = AppLanguage,
        AutoCheckForUpdates = AutoCheckForUpdates,
        SkippedUpdateVersion = SkippedUpdateVersion,
        HasCompletedOnboarding = HasCompletedOnboarding,
    };

    /// <summary>Clamps values coming from hand-edited JSON into supported ranges.</summary>
    public void Normalize()
    {
        StartHour = Math.Clamp(StartHour, 0, 23);
        EndHour = Math.Clamp(EndHour, 1, 24);
        if (EndHour <= StartHour) EndHour = Math.Min(24, StartHour + 1);
        MicroBreakIntervalMinutes = Math.Clamp(MicroBreakIntervalMinutes, 5, 180);
        MinHoldSeconds = Math.Clamp(MinHoldSeconds, 10, 300);
        EyeResetIntervalMinutes = Math.Clamp(EyeResetIntervalMinutes, 5, 120);
        MaxContinuousSittingMinutes = Math.Clamp(MaxContinuousSittingMinutes, 30, 240);
        AwayCreditSeconds = Math.Clamp(AwayCreditSeconds, 30, 900);
        SessionResetAwaySeconds = Math.Clamp(SessionResetAwaySeconds, 600, 14400);
        NudgeAutoEscalateSeconds = Math.Clamp(NudgeAutoEscalateSeconds, 5, 180);
        WaitForInputLullSeconds = Math.Clamp(WaitForInputLullSeconds, 1, 60);
        MaxFlowDeferralSeconds = Math.Clamp(MaxFlowDeferralSeconds, 15, 900);
        SoundVolume = Math.Clamp(SoundVolume, 0, 1);
        if (CoachProviderMigrationVersion < 1)
        {
            // Older builds defaulted to the rule-based coach. Make one honest migration to
            // automatic local-model discovery; a later explicit "deterministic" choice is kept.
            if (string.IsNullOrWhiteSpace(CoachProviderId)
                || string.Equals(CoachProviderId, "deterministic", StringComparison.OrdinalIgnoreCase))
            {
                CoachProviderId = "auto";
            }
            CoachProviderMigrationVersion = 1;
        }
        if (AppTheme is not ("system" or "dark" or "light")) AppTheme = "system";
        if (!string.Equals(AppLanguage, "system", StringComparison.OrdinalIgnoreCase)
            && !Localization.AppLanguages.IsSupported(AppLanguage))
        {
            AppLanguage = "system";
        }
        Prayer?.Normalize();
    }
}

/// <summary>Root document persisted to <c>%LOCALAPPDATA%\Sukun\sukun-state.json</c>.</summary>
public sealed class SukunState
{
    public ErgonomicPreferences Preferences { get; set; } = new();
    public DailyErgonomicStats Stats { get; set; } = new();
    public ErgonomicHistory History { get; set; } = new();
    public AdaptationProfile Adaptation { get; set; } = new();
    /// <summary>ICS subscriptions and Microsoft 365 connection metadata.</summary>
    public Integrations.IntegrationPreferences Integrations { get; set; } = new();
    /// <summary>Last seven scheduled calendar events fetched from any calendar bridge.</summary>
    public List<string> CompletedPrayersToday { get; set; } = new();
    /// <summary>Recently shown Dhikr ids, oldest first (rotation memory).</summary>
    public List<string> RecentDhikrIds { get; set; } = new();
    public string ManualPauseUntilIso { get; set; } = string.Empty;
}
