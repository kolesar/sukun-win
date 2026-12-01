using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Threading;
using Sukun.App.UI;
using Sukun.Core;
using Sukun.Core.Localization;
using Sukun.Core.Prayer;

namespace Sukun.App.ViewModels;

public sealed class PrayerRowViewModel : ObservableObject
{
    private bool _isCompleted;
    private bool _isNext;

    public PrayerRowViewModel(PrayerName prayer, string timeText)
    {
        Prayer = prayer;
        TimeText = timeText;
    }

    public PrayerName Prayer { get; }
    public string Name => Prayer.DisplayName();
    public string Glyph => Prayer.Glyph();
    public string TimeText { get; }

    public bool IsCompleted
    {
        get => _isCompleted;
        set => Set(ref _isCompleted, value);
    }

    public bool IsNext
    {
        get => _isNext;
        set => Set(ref _isNext, value);
    }
}

public sealed class TrendPoint
{
    public string Label { get; init; } = string.Empty;
    public double Value { get; init; }
}

public sealed class MainViewModel : ObservableObject
{
    private readonly AppHost _host;
    private readonly DispatcherTimer _collectionTimer;
    private DateTime _lastCollectionRefresh = DateTime.MinValue;

    private string _statusTitle = string.Empty;
    private string _statusSubtitle = string.Empty;
    private string _countdown = "—";
    private string _countdownLabel = string.Empty;
    private double _countdownProgress;
    private string _sittingText = "0m seated";
    private double _sittingProgress;
    private string _sittingCapText = "2h cap";
    private string _todaySummary = string.Empty;
    private string _adaptiveNote = string.Empty;
    private bool _isPaused;
    private string _pauseText = string.Empty;
    private bool _isEnabled = true;
    private string _scheduleBanner = string.Empty;
    private bool _hasScheduleBanner;

    private bool _prayerEnabled;
    private string _prayerTitle = string.Empty;
    private string _prayerTime = string.Empty;
    private string _prayerCountdown = string.Empty;
    private string _prayerWindow = string.Empty;
    private double _prayerProgress;
    private string _prayerLocation = string.Empty;
    private string _prayerHint = string.Empty;

    private string _activeDaysText = string.Empty;
    private string _averageBreaksText = string.Empty;
    private string _sittingQualityText = string.Empty;
    private string _favoriteRegionsText = string.Empty;
    private string _rhythmMeetingsText = "—";
    private string _rhythmPeakText = "—";
    private string _rhythmReceptiveText = "—";
    private string _rhythmFocusText = "—";
    private string _adaptiveWhyText = string.Empty;

    public MainViewModel(AppHost host)
    {
        _host = host;
        _collectionTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
        _collectionTimer.Tick += (_, _) => RefreshCollections();

        TakeBreakCommand = new RelayCommand(() => _host.TakeBreakNow());
        StrokeBreakCommand = new RelayCommand(() => _host.TakeBreakNow(BreakKind.MicroStretch));
        WalkBreakCommand = new RelayCommand(() => _host.TakeBreakNow(BreakKind.WalkingBreak));
        EyeBreakCommand = new RelayCommand(() => _host.TakeBreakNow(BreakKind.EyeReset2020));
        Snooze5Command = new RelayCommand(() => _host.Snooze(5));
        Snooze15Command = new RelayCommand(() => _host.Snooze(15));
        SkipCommand = new RelayCommand(() => _host.SkipBreak());
        SwapCommand = new RelayCommand(() => _host.SwapExercise());
        Pause30Command = new RelayCommand(() => _host.PauseFor(TimeSpan.FromMinutes(30)));
        Pause60Command = new RelayCommand(() => _host.PauseFor(TimeSpan.FromMinutes(60)));
        ResumeCommand = new RelayCommand(() => _host.Resume());
        ToggleEnabledCommand = new RelayCommand(() => SetEnabled(!_host.Preferences.IsEnabled));
        TogglePauseCommand = new RelayCommand(() =>
        {
            if (_host.IsPaused) _host.Resume();
            else _host.PauseFor(TimeSpan.FromMinutes(45));
        });
        MarkNextPrayedCommand = new RelayCommand(() =>
        {
            var next = _host.PrayerStatus.NextPrayer;
            if (next is not null) _host.MarkPrayer(next.Prayer, prayed: true);
        });
        MarkPrayedCommand = new RelayCommand(parameter =>
        {
            if (parameter is PrayerRowViewModel row) _host.MarkPrayer(row.Prayer, prayed: !row.IsCompleted);
        });
        OpenDashboardCommand = new RelayCommand(() => _host.Shell?.ShowDashboard("overview"));
        OpenInsightsCommand = new RelayCommand(() => _host.Shell?.ShowDashboard("insights"));
        OpenExercisesCommand = new RelayCommand(() => _host.Shell?.ShowDashboard("exercises"));
        OpenPrayerCommand = new RelayCommand(() => _host.Shell?.ShowDashboard("prayer"));
        OpenSettingsCommand = new RelayCommand(() => _host.Shell?.ShowDashboard("general"));
        RefreshCollections();
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            RefreshCollections();
            RefreshPrayerRows(forceRebuild: true);
        };
    }

    public void Start() => _collectionTimer.Start();

    public PrayerRowsCollection PrayerRows { get; } = new();
    public ObservableCollection<TrendPoint> WeeklyTrend { get; private set; } = new();
    public ObservableCollection<TrendPoint> MonthlyTrend { get; private set; } = new();
    public ObservableCollection<TrendPoint> HourlyTrend { get; private set; } = new();
    public ObservableCollection<TrendPoint> PrayerTrend { get; private set; } = new();
    public ObservableCollection<TrendPoint> RegionTrend { get; private set; } = new();
    public ObservableCollection<string> LearnedNotes { get; } = new();

    // Commands
    public ICommand TakeBreakCommand { get; }
    public ICommand StrokeBreakCommand { get; }
    public ICommand WalkBreakCommand { get; }
    public ICommand EyeBreakCommand { get; }
    public ICommand Snooze5Command { get; }
    public ICommand Snooze15Command { get; }
    public ICommand SkipCommand { get; }
    public ICommand SwapCommand { get; }
    public ICommand Pause30Command { get; }
    public ICommand Pause60Command { get; }
    public ICommand ResumeCommand { get; }
    public ICommand ToggleEnabledCommand { get; }
    public ICommand TogglePauseCommand { get; }
    public ICommand MarkNextPrayedCommand { get; }
    public ICommand MarkPrayedCommand { get; }
    public ICommand OpenDashboardCommand { get; }
    public ICommand OpenInsightsCommand { get; }
    public ICommand OpenExercisesCommand { get; }
    public ICommand OpenPrayerCommand { get; }
    public ICommand OpenSettingsCommand { get; }

    // Live status
    public string StatusTitle { get => _statusTitle; private set => Set(ref _statusTitle, value); }
    public string StatusSubtitle { get => _statusSubtitle; private set => Set(ref _statusSubtitle, value); }
    public string Countdown { get => _countdown; private set => Set(ref _countdown, value); }
    public string CountdownLabel { get => _countdownLabel; private set => Set(ref _countdownLabel, value); }
    public double CountdownProgress { get => _countdownProgress; private set => Set(ref _countdownProgress, value); }
    public string SittingText { get => _sittingText; private set => Set(ref _sittingText, value); }
    public double SittingProgress { get => _sittingProgress; private set => Set(ref _sittingProgress, value); }
    public string SittingCapText { get => _sittingCapText; private set => Set(ref _sittingCapText, value); }
    public string TodaySummary { get => _todaySummary; private set => Set(ref _todaySummary, value); }
    public string AdaptiveNote { get => _adaptiveNote; private set => Set(ref _adaptiveNote, value); }
    public bool IsPaused { get => _isPaused; private set => Set(ref _isPaused, value); }
    public string PauseText { get => _pauseText; private set => Set(ref _pauseText, value); }
    public bool IsEnabled { get => _isEnabled; private set => Set(ref _isEnabled, value); }
    public string ScheduleBanner { get => _scheduleBanner; private set => Set(ref _scheduleBanner, value); }
    public bool HasScheduleBanner { get => _hasScheduleBanner; private set => Set(ref _hasScheduleBanner, value); }

    // Prayer
    public bool PrayerEnabled { get => _prayerEnabled; private set => Set(ref _prayerEnabled, value); }
    public string PrayerTitle { get => _prayerTitle; private set => Set(ref _prayerTitle, value); }
    public string PrayerTime { get => _prayerTime; private set => Set(ref _prayerTime, value); }
    public string PrayerCountdown { get => _prayerCountdown; private set => Set(ref _prayerCountdown, value); }
    public string PrayerWindow { get => _prayerWindow; private set => Set(ref _prayerWindow, value); }
    public double PrayerProgress { get => _prayerProgress; private set => Set(ref _prayerProgress, value); }
    public string PrayerLocation { get => _prayerLocation; private set => Set(ref _prayerLocation, value); }
    public string PrayerHint { get => _prayerHint; private set => Set(ref _prayerHint, value); }

    // Insights summaries
    public string ActiveDaysText { get => _activeDaysText; private set => Set(ref _activeDaysText, value); }
    public string MonthlyActiveText { get; private set; } = string.Empty;
    public string PrayerRhythmText { get; private set; } = string.Empty;
    public string AverageBreaksText { get => _averageBreaksText; private set => Set(ref _averageBreaksText, value); }
    public string SittingQualityText { get => _sittingQualityText; private set => Set(ref _sittingQualityText, value); }
    public string FavoriteRegionsText { get => _favoriteRegionsText; private set => Set(ref _favoriteRegionsText, value); }
    public string RhythmMeetingsText { get => _rhythmMeetingsText; private set => Set(ref _rhythmMeetingsText, value); }
    public string RhythmPeakText { get => _rhythmPeakText; private set => Set(ref _rhythmPeakText, value); }
    public string RhythmReceptiveText { get => _rhythmReceptiveText; private set => Set(ref _rhythmReceptiveText, value); }
    public string RhythmFocusText { get => _rhythmFocusText; private set => Set(ref _rhythmFocusText, value); }
    public string AdaptiveWhyText { get => _adaptiveWhyText; private set => Set(ref _adaptiveWhyText, value); }
    public ObservableCollection<TrendPoint> RhythmTrend { get; private set; } = new();

    public string ShortBoutsText { get; private set; } = "0";
    public string MediumBoutsText { get; private set; } = "0";
    public string LongBoutsText { get; private set; } = "0";
    public double ShortBoutsRatio { get; private set; }
    public double MediumBoutsRatio { get; private set; }
    public double LongBoutsRatio { get; private set; }

    public string AppVersion
    {
        get
        {
            var version = typeof(MainViewModel).Assembly.GetName().Version;
            var display = version is null
                ? string.Empty
                : $"{version.Major}.{version.Minor}.{version.Build}";
            // Keep the localized product label, but never let its embedded version go stale.
            return System.Text.RegularExpressions.Regex.Replace(T("app.version"), @"\d+\.\d+\.\d+", display);
        }
    }

    private static string T(string key, params object?[] args) => Loc.T(key, args);
    public AppHost Host => _host;

    public string BreaksTodayText => _host.Stats.TotalCompletedBreaks.ToString();
    public string NaturalTodayText => _host.Stats.NaturalBreaksCredited.ToString();
    public string LongestSitText => TimeText.Duration(TimeSpan.FromSeconds(_host.Stats.LongestSittingStreakSeconds));
    public string EyeTodayText => _host.Stats.EyeResetsCompleted.ToString();
    public string WalkTodayText => _host.Stats.WalkingBreaksCompleted.ToString();
    public string StretchTodayText => _host.Stats.StretchesCompleted.ToString();

    public string DailyFactText => ContentText.FactText(_fact);
    public string DailyFactCategory => _fact.Category;
    public string DailyFactSource => _fact.Source;

    private static readonly HealthFact _fact = PickFact();

    private static HealthFact PickFact()
    {
        var facts = HealthFactLibrary.Facts;
        var index = Math.Abs(DateTime.Now.DayOfYear * 7 + DateTime.Now.Hour) % facts.Count;
        return facts[index];
    }

    public void Refresh()
    {
        var now = DateTime.Now;
        var engine = _host.Engine;
        var stats = engine.Stats;

        StatusTitle = engine.Mode.StatusTitle;
        IsEnabled = _host.Preferences.IsEnabled;
        IsPaused = _host.IsPaused;
        PauseText = _host.ManualPauseUntil is DateTime until && until > now
            ? T("popover.pausedUntil", until.ToString("HH:mm", Loc.Culture))
            : string.Empty;

        var sitting = TimeSpan.FromSeconds(stats.ContinuousSittingSeconds);
        SittingText = T("popover.seated", TimeText.Duration(sitting));
        var capSeconds = Math.Max(1, _host.Preferences.MaxContinuousSittingMinutes * 60);
        SittingProgress = Math.Clamp(stats.ContinuousSittingSeconds / capSeconds, 0, 1);
        SittingCapText = T("popover.hardCap", (_host.Preferences.MaxContinuousSittingMinutes / 60.0).ToString("0.#", Loc.Culture));

        StatusSubtitle = BuildStatusSubtitle();

        if (engine.Mode.State is ActivityState.Working or ActivityState.WaitingForTypingLull or ActivityState.NudgePending)
        {
            var remaining = TimeSpan.FromSeconds(Math.Max(0, engine.SecondsUntilNextBreak));
            Countdown = TimeText.Countdown(remaining);
            CountdownLabel = T("status.untilNextReset");
            var interval = Math.Max(1, Math.Min(
                engine.EffectivePostureIntervalSeconds,
                _host.Preferences.EyeResetEnabled ? _host.Preferences.EyeResetIntervalMinutes * 60.0 : double.MaxValue));
            CountdownProgress = Math.Clamp(1 - remaining.TotalSeconds / interval, 0, 1);
        }
        else
        {
            Countdown = engine.Mode.State == ActivityState.InBreak ? "…" : "—";
            CountdownLabel = engine.Mode.State switch
            {
                ActivityState.InBreak => T("status.breakInProgress"),
                ActivityState.Away => T("status.awayFromDesk"),
                ActivityState.DeferredInMeeting => T("status.meetingDetected"),
                ActivityState.OffDuty => T("status.notScheduledNow"),
                _ => T("status.untilNextReset"),
            };
            CountdownProgress = engine.Mode.State == ActivityState.InBreak ? 1 : 0;
        }

        TodaySummary = stats.TotalCompletedBreaks == 0
            ? T("popover.noBreaksYet")
            : T("popover.breakSummary", stats.TotalCompletedBreaks, stats.NaturalBreaksCredited);

        var insight = _host.Preferences.AdaptToBehavior
            ? engine.AdaptationProfile.InsightSummary()
            : null;
        AdaptiveNote = insight ?? string.Empty;

        ScheduleBanner = _host.Schedule.SummaryBanner ?? string.Empty;
        HasScheduleBanner = ScheduleBanner.Length > 0;

        RefreshPrayer(now);
        RefreshWorkRhythm();

        RaiseAll(nameof(BreaksTodayText), nameof(NaturalTodayText), nameof(LongestSitText),
            nameof(EyeTodayText), nameof(WalkTodayText), nameof(StretchTodayText),
            nameof(DailyFactText), nameof(DailyFactCategory), nameof(DailyFactSource));

        if ((now - _lastCollectionRefresh).TotalSeconds >= 5)
        {
            RefreshCollections();
        }
    }

    private string BuildStatusSubtitle()
    {
        var parts = new List<string>();
        if (_host.LastSnapshot.FrontmostAppName is { Length: > 0 } app)
        {
            parts.Add(_host.LastSnapshot.FrontmostAppCategory.DisplayName());
            _ = app;
        }
        if (_host.LastSnapshot.IsMicrophoneActive) parts.Add(T("popover.micLive"));
        if (_host.LastSnapshot.IsCameraActive) parts.Add(T("popover.cameraLive"));
        if (_host.LastSnapshot.IsFocusModeActive) parts.Add(T("popover.focusLive"));
        if (parts.Count == 0) parts.Add(T("popover.quietlyWatching"));
        return string.Join(" · ", parts);
    }

    private void RefreshPrayer(DateTime now)
    {
        var preferences = _host.Preferences.Prayer;
        PrayerEnabled = preferences.IsEnabled;
        if (!preferences.IsEnabled)
        {
            PrayerTitle = T("popover.prayerOff");
            PrayerTime = string.Empty;
            PrayerCountdown = string.Empty;
            PrayerWindow = string.Empty;
            PrayerProgress = 0;
            PrayerHint = T("popover.enablePrayer");
            PrayerLocation = string.Empty;
            return;
        }

        var timeZone = preferences.EffectiveTimeZone;
        PrayerLocation = preferences.ActiveLocationLabel + " · " + preferences.Source.ShortLabel();
        var status = _host.PrayerStatus;
        if (status.NextPrayer is { } next)
        {
            var start = Sukun.Core.Prayer.PrayerTime.FromUtc(next.EffectiveTime, timeZone);
            PrayerTitle = next.Prayer.DisplayName();
            PrayerTime = start.ToString("HH:mm");
            PrayerCountdown = status.TimeUntilNextPrayer is { } until
                ? T("popover.inCountdown", FormatCountdown(until))
                : string.Empty;
            PrayerWindow = $"{start:HH:mm} – {Sukun.Core.Prayer.PrayerTime.FromUtc(next.WindowEnd, timeZone):HH:mm}";
            PrayerProgress = status.CurrentWindow is { } current
                ? Math.Clamp((now.ToUniversalTime() - current.OfficialStart).TotalSeconds /
                             Math.Max(1, (current.WindowEnd - current.OfficialStart).TotalSeconds), 0, 1)
                : 0;
            PrayerHint = next.IsCustomized
                ? T("popover.customRule", Sukun.Core.Prayer.PrayerTime.FromUtc(next.OfficialStart, timeZone).ToString("HH:mm", Loc.Culture))
                : T("popover.officialTimes", preferences.Source.ShortLabel());
        }
        else
        {
            PrayerTitle = T("popover.noSchedule");
            PrayerTime = string.Empty;
            PrayerCountdown = string.Empty;
            PrayerWindow = string.Empty;
            PrayerHint = T("popover.fetching");
            PrayerProgress = 0;
        }
    }

    private void RefreshWorkRhythm()
    {
        var summary = _host.WorkRhythm7d;
        RhythmMeetingsText = summary.TrackedWorkDays == 0
            ? T("insights.rhythmNoData")
            : T("insights.rhythmMeetings", summary.TotalMeetings, summary.TotalMeetingMinutes);
        RhythmPeakText = summary.PeakFocusWindow?.FormattedRange ?? "—";
        RhythmReceptiveText = summary.MostReceptiveBreakWindow?.FormattedRange ?? "—";
        RhythmFocusText = T("insights.rhythmFocusShare", summary.FocusSharePercent);
        AdaptiveWhyText = _host.AdaptiveGuidance.HeadlineReason
                          ?? (_host.AdaptiveGuidance.ActivePlanBadges.Count > 0
                              ? string.Join(" · ", _host.AdaptiveGuidance.ActivePlanBadges)
                              : T("insights.rhythmStandard"));

        var points = new ObservableCollection<TrendPoint>();
        foreach (var point in summary.HourlyPoints)
        {
            points.Add(new TrendPoint
            {
                Label = point.Hour % 2 == 0 ? $"{point.Hour:00}" : string.Empty,
                Value = point.TotalAvgMinutes,
            });
        }
        RhythmTrend = points;
        Raise(nameof(RhythmTrend));
    }
    public void RefreshCollections()
    {
        _lastCollectionRefresh = DateTime.Now;
        var history = _host.History;
        var records = history.RecentRecords(7);

        var weekly = new ObservableCollection<TrendPoint>();
        foreach (var record in records)
        {
            weekly.Add(new TrendPoint
            {
                Label = DayLabel(record.DateKey),
                Value = record.Stats.TotalCompletedBreaks,
            });
        }
        WeeklyTrend = weekly;
        Raise(nameof(WeeklyTrend));

        var activeDays = history.ActiveMovementDays(7);
        ActiveDaysText = T("overview.daysOfWindow", activeDays, 7);
        var average = records.Average(r => r.Stats.TotalCompletedBreaks);
        AverageBreaksText = T("overview.perDay", average.ToString("0.0", Loc.Culture));

        var monthly = new ObservableCollection<TrendPoint>();
        var monthRecords = history.RecentRecords(30);
        for (var i = 0; i < monthRecords.Count; i++)
        {
            var record = monthRecords[i];
            var label = i % 5 == 0 || i == monthRecords.Count - 1
                ? DateTime.TryParse(record.DateKey, out var date) ? date.Day.ToString(Loc.Culture) : string.Empty
                : string.Empty;
            monthly.Add(new TrendPoint
            {
                Label = label,
                Value = record.Stats.TotalCompletedBreaks,
            });
        }
        MonthlyTrend = monthly;
        Raise(nameof(MonthlyTrend));
        MonthlyActiveText = T("overview.daysOfWindow", history.ActiveMovementDays(30), 30);

        var hourly = new ObservableCollection<TrendPoint>();
        var pacing = _host.Engine.AdaptationProfile.HourlyPacingAdjustments();
        if (pacing.Count > 0)
        {
            foreach (var entry in pacing)
            {
                hourly.Add(new TrendPoint { Label = $"{entry.Hour:00}", Value = entry.Acceptance * 100 });
            }
        }
        else
        {
            for (var hour = 8; hour <= 18; hour++)
            {
                hourly.Add(new TrendPoint { Label = $"{hour:00}", Value = 0 });
            }
        }
        HourlyTrend = hourly;
        Raise(nameof(HourlyTrend));

        var bouts = history.SittingBoutTotals(7);
        var longBouts = bouts[SittingBoutBucket.Over60m];
        var shortBouts = bouts[SittingBoutBucket.Under30m];
        SittingQualityText = longBouts == 0
            ? T("overview.sittingQualityClear")
            : T("overview.sittingQualityMixed", shortBouts, longBouts);
        if (bouts.Values.Sum() == 0) SittingQualityText = T("common.collecting");

        ShortBoutsText = shortBouts.ToString();
        MediumBoutsText = bouts[SittingBoutBucket.Between30And60m].ToString();
        LongBoutsText = longBouts.ToString();
        var boutTotal = Math.Max(1, bouts.Values.Sum());
        ShortBoutsRatio = shortBouts / (double)boutTotal;
        MediumBoutsRatio = bouts[SittingBoutBucket.Between30And60m] / (double)boutTotal;
        LongBoutsRatio = longBouts / (double)boutTotal;
        RaiseAll(nameof(ShortBoutsText), nameof(MediumBoutsText), nameof(LongBoutsText),
            nameof(ShortBoutsRatio), nameof(MediumBoutsRatio), nameof(LongBoutsRatio));

        var regionTrend = new ObservableCollection<TrendPoint>();
        var regions = history.RegionBreakdown(7);
        foreach (var (region, count) in regions.OrderByDescending(kvp => kvp.Value).Take(6))
        {
            regionTrend.Add(new TrendPoint { Label = region.DisplayName(), Value = count });
        }
        RegionTrend = regionTrend;
        Raise(nameof(RegionTrend));
        FavoriteRegionsText = regions.Count == 0
            ? "Not enough data yet"
            : string.Join(" · ", regions.OrderByDescending(kvp => kvp.Value).Take(3)
                .Select(kvp => $"{kvp.Key.DisplayName()} {kvp.Value}"));

        LearnedNotes.Clear();
        var profile = _host.Engine.AdaptationProfile;
        foreach (var insight in profile.ContextualInsights(4))
        {
            var regionsText = insight.TopRegions.Count > 0
                ? " · " + string.Join(" & ", insight.TopRegions.Select(r => r.DisplayName()))
                : string.Empty;
            LearnedNotes.Add(T("insights.learnedContext",
                insight.ContextLabel,
                insight.AcceptanceRate.ToString("P0", Loc.Culture),
                insight.PacingMultiplier.ToString("0.00", Loc.Culture),
                regionsText));
        }
        foreach (var entry in profile.HourlyPacingAdjustments().Where(e => e.Samples >= 3).Take(4))
        {
            LearnedNotes.Add(T("insights.learnedHour",
                entry.Hour, entry.Acceptance.ToString("P0", Loc.Culture), entry.Multiplier.ToString("0.00", Loc.Culture)));
        }
        if (LearnedNotes.Count == 0)
        {
            LearnedNotes.Add(T("insights.learnedEmpty"));
        }
        Raise(nameof(MonthlyActiveText));

        var prayerTrend = new ObservableCollection<TrendPoint>();
        foreach (var record in records)
        {
            prayerTrend.Add(new TrendPoint
            {
                Label = DayLabel(record.DateKey),
                Value = record.CompletedPrayers.Count,
            });
        }
        PrayerTrend = prayerTrend;
        Raise(nameof(PrayerTrend));
        var prayedTotal = records.Sum(r => r.CompletedPrayers.Count);
        PrayerRhythmText = prayedTotal == 0
            ? T("insights.prayerNone")
            : T("insights.prayerWeek", prayedTotal, records.Count * 5);
        Raise(nameof(PrayerRhythmText));
    }

    public void RefreshPrayerRows(bool forceRebuild = false)
    {
        var status = _host.PrayerStatus;
        var timeZone = _host.Preferences.Prayer.EffectiveTimeZone;
        var today = _host.PrayerStatus.CurrentWindow?.Prayer;
        var next = status.NextPrayer?.Prayer;
        var rows = new List<PrayerRowViewModel>();

        foreach (var prayer in PrayerNameInfo.Obligatory)
        {
            var entry = _host.PrayerToday?.Entry(prayer);
            var timeText = entry is null ? "--:--" : Sukun.Core.Prayer.PrayerTime.FromUtc(entry.EffectiveTime, timeZone).ToString("HH:mm");
            rows.Add(new PrayerRowViewModel(prayer, timeText)
            {
                IsCompleted = status.CompletedPrayersToday.Contains(prayer),
                IsNext = prayer == next || prayer == today,
            });
        }

        PrayerRows.ReplaceAll(rows, forceRebuild);
    }

    public void SetEnabled(bool enabled)
    {
        var preferences = _host.Preferences;
        preferences.IsEnabled = enabled;
        _host.ApplyPreferences(preferences);
    }

    private static string DayLabel(string dateKey)
    {
        return DateTime.TryParse(dateKey, out var date)
            ? date.ToString("ddd", Loc.Culture)
            : dateKey;
    }

    private static string FormatCountdown(TimeSpan value)
    {
        if (value < TimeSpan.Zero) value = TimeSpan.Zero;
        if (value.TotalHours >= 1) return TimeText.Duration(value);
        return T("duration.minutesSeconds", value.Minutes, value.Seconds);
    }
}

/// <summary>Observable list that updates in place to avoid UI churn.</summary>
public sealed class PrayerRowsCollection : ObservableCollection<PrayerRowViewModel>
{
    public void ReplaceAll(IEnumerable<PrayerRowViewModel> rows, bool forceRebuild = false)
    {
        var list = rows.ToList();
        if (!forceRebuild && Count == list.Count &&
            this.Zip(list).All(pair =>
                pair.First.Prayer == pair.Second.Prayer &&
                pair.First.Name == pair.Second.Name &&
                pair.First.TimeText == pair.Second.TimeText))
        {
            for (var i = 0; i < Count; i++)
            {
                this[i].IsCompleted = list[i].IsCompleted;
                this[i].IsNext = list[i].IsNext;
            }
            return;
        }

        Clear();
        foreach (var row in list) Add(row);
    }
}
