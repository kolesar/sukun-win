using System.Windows.Threading;
using Sukun.App.Services;
using Sukun.Core;
using Sukun.Core.Audio;
using Sukun.Core.Localization;
using Sukun.Core.Prayer;
using Sukun.Core.Updates;

namespace Sukun.App;

/// <summary>A pluggable source of raw prayer times (network providers or the offline calculator).</summary>
public interface IPrayerTimesSource
{
    string Name { get; }

    /// <summary>Fetches the raw times for one civil date, expressed as UTC instants.</summary>
    Task<RawDailyPrayerTimes?> GetDayAsync(DateTime localDate, PrayerPreferences preferences, CancellationToken cancellationToken);
}

/// <summary>A pluggable calendar bridge (ICS subscriptions, Microsoft Graph, local files).</summary>
public interface ICalendarSource
{
    string Name { get; }
    Task<IReadOnlyList<CalendarEventSummary>> GetEventsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);
}

/// <summary>Bridges the UI to the calendar/OAuth integration layer implemented in Sukun.Core.Integrations.</summary>
public interface IIntegrationBridge
{
    bool IsMicrosoftConnected { get; }
    IReadOnlyList<(string Name, string Url)> Subscriptions { get; }
    Task<bool> ConnectMicrosoftAsync();
    void AddSubscription(string name, string url);
    ICalendarSource? CalendarSource { get; }
}

/// <summary>
/// Composition root and 1 Hz scheduler. Owns the context engine, prayer engine, sensors,
/// audio, and the persisted state; the UI observes <see cref="StateChanged"/> and implements
/// <see cref="IAppShell"/> for presentation.
/// </summary>
public sealed class AppHost : IDisposable
{
    private readonly PersistenceStore _store;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _calendarTimer;
    private readonly DispatcherTimer _prayerTimer;
    private readonly object _calendarGate = new();
    private IReadOnlyList<CalendarEventSummary> _calendarEvents = Array.Empty<CalendarEventSummary>();
    private DateTime _lastCalendarFetch = DateTime.MinValue;
    private DateTime _lastPrayerRefresh = DateTime.MinValue;
    private DateTime _lastSave = DateTime.MinValue;
    private SignalSnapshot _lastSnapshot;
    private BreakRequest? _pendingBreak;
    private PrayerNotificationEvent? _pendingPrayer;
    private DateTime? _manualPauseUntil;
    private bool _overlayVisible;
    private bool _prayerHudVisible;
    private bool _tickInProgress;
    private PrayerRuntime _prayer;
    private BreakRequest? _activeBreak;

    public AppHost(PersistenceStore store)
    {
        _store = store;
        var state = store.State;
        Preferences = state.Preferences;
        History = state.History;

        Engine = new ContextEngine(Preferences, state.Stats, state.Adaptation);
        PrayerEngine = new PrayerScheduleEngine();
        Sensors = new WindowsSensorService();
        Sound = new SoundCueService();
        Coach = new BreakCoachService(CoachModelFactory.Create(Preferences));
        _prayer = new PrayerRuntime();
        _lastSnapshot = new SignalSnapshot();

        Engine.OnDayRollover = previous =>
        {
            History.Upsert(previous, PrayerEngine.CompletedPrayersToday);
            Save();
        };

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Tick();

        _calendarTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(10) };
        _calendarTimer.Tick += async (_, _) => await RefreshCalendarAsync();

        _prayerTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(30) };
        _prayerTimer.Tick += async (_, _) => await RefreshPrayerAsync(force: false);

        RestorePrayerCompletion();
    }

    public ErgonomicPreferences Preferences { get; private set; }
    public PersistenceStore Store => _store;
    public ErgonomicHistory History { get; }
    public ContextEngine Engine { get; }
    public PrayerScheduleEngine PrayerEngine { get; }
    public WindowsSensorService Sensors { get; }
    public SoundCueService Sound { get; }
    public BreakCoachService Coach { get; }
    public IAppShell? Shell { get; set; }
    public ICalendarSource? CalendarSource { get; set; }
    public IPrayerTimesSource? PrayerTimesSource { get; set; }
    public PrayerTimesService? PrayerService => (PrayerTimesSource as PrayerTimesAdapter)?.Service;
    public IIntegrationBridge? Integrations { get; set; }

    public Task<bool> ConnectMicrosoftAsync() => Integrations?.ConnectMicrosoftAsync() ?? Task.FromResult(false);

    public void AddCalendarSubscription(string name, string url)
    {
        Integrations?.AddSubscription(name, url);
        CalendarSource = Integrations?.CalendarSource ?? CalendarSource;
        // Adding a feed is an explicit opt-in to calendar-aware quiet periods.
        Preferences.UseWindowsCalendar = true;
        Save();
        _ = RefreshCalendarAsync();
        StateChanged?.Invoke();
    }

    public SignalSnapshot LastSnapshot => _lastSnapshot;
    public DailyErgonomicStats Stats => Engine.Stats;
    public PrayerStatusSnapshot PrayerStatus { get; private set; } = PrayerStatusSnapshot.Empty;
    public DailyPrayerSchedule? PrayerToday => _prayer.Today;
    public ScheduleInsight Schedule { get; private set; } = ScheduleInsight.Empty;
    public AdaptiveBreakGuidance AdaptiveGuidance { get; private set; } = new();
    public WorkRhythmSummary WorkRhythm7d { get; private set; } = WorkRhythmSummary.Empty;
    public WindowsUpdateService Updates { get; } = new();
    public AvailableUpdate? AvailableUpdate { get; private set; }
    public BreakRequest? PendingBreak => _pendingBreak;
    public bool IsPaused => _manualPauseUntil is DateTime until && DateTime.Now < until;
    public DateTime? ManualPauseUntil => _manualPauseUntil;
    public bool OverlayVisible => _overlayVisible;
    public DateOnly? CachedPrayerDate { get; private set; }

    public event Action? StateChanged;
    public event Action<BreakRequest>? OverlayRequested;

    // MARK: - Lifecycle

    public void Start()
    {
        _timer.Start();
        _calendarTimer.Start();
        _prayerTimer.Start();
        _ = RefreshCalendarAsync();
        _ = RefreshPrayerAsync(force: true);
        _ = AutoCheckForUpdatesAsync();
        Tick();
    }

    /// <summary>Checks GitHub Releases and returns the normalized result for the About page.</summary>
    public async Task<UpdateCheckResult> CheckForUpdatesAsync()
    {
        var result = await Updates.CheckAsync();
        AvailableUpdate = result.Update;
        if (result.Update is not null) StateChanged?.Invoke();
        return result;
    }

    private async Task AutoCheckForUpdatesAsync()
    {
        if (!Preferences.AutoCheckForUpdates) return;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            if (!Preferences.AutoCheckForUpdates) return;
            var result = await Updates.CheckAsync();
            AvailableUpdate = result.Update;
            if (result.Update is not null) StateChanged?.Invoke();
        }
        catch
        {
            // Updates are best-effort; offline use is fully supported.
        }
    }
    public void Stop()
    {
        _timer.Stop();
        _calendarTimer.Stop();
        _prayerTimer.Stop();
        Sound.StopSpeaking();
    }

    // MARK: - Tick

    private void Tick()
    {
        if (_tickInProgress) return;
        _tickInProgress = true;
        try
        {
            var reading = Sensors.Poll();
            var now = DateTime.Now;
            var (activeEvents, upcomingEvents) = PartitionEvents(now);
            Schedule = ScheduleAnalyzer.Analyze(activeEvents, upcomingEvents, now);

            var liveHistory = History;
            liveHistory.Upsert(Stats, PrayerEngine.CompletedPrayersToday);
            WorkRhythm7d = WorkRhythmAnalyzer.Analyze(liveHistory, Engine.AdaptationProfile, 7, now);
            AdaptiveGuidance = AdaptiveBreakPolicy.Evaluate(
                now,
                reading.FrontmostCategory,
                Schedule,
                Engine.AdaptationProfile,
                WorkRhythm7d,
                (int)(Stats.ContinuousSittingSeconds / 60),
                Engine.RecentCompletedMeetingMinutes(now));

            var snapshot = new SignalSnapshot
            {
                Now = now,
                HidIdleSeconds = reading.IdleSeconds,
                IsScreenLockedOrAsleep = reading.ScreenLocked,
                IsMicrophoneActive = reading.MicrophoneActive,
                IsCameraActive = reading.CameraActive,
                IsFullScreenPresentation = reading.FullScreenPresentation,
                IsFocusModeActive = reading.FocusModeActive && Preferences.DetectFocusMode,
                IsTeamsRunning = reading.TeamsRunning,
                ActiveCalendarEvents = activeEvents,
                UpcomingCalendarEvents = upcomingEvents,
                ManualPauseUntil = _manualPauseUntil,
                IsBreakOverlayVisible = _overlayVisible,
                FrontmostAppCategory = reading.FrontmostCategory,
                FrontmostAppName = reading.ForegroundApp,
                ScheduleInsight = Schedule,
                AdaptiveIntervalMultiplier = Preferences.AdaptToBehavior ? AdaptiveGuidance.PacingMultiplier : 1.0,
                IsInPeakFocusWindow = Preferences.AdaptToBehavior && AdaptiveGuidance.IsPeakFocusProtectionActive,
                SecondsSinceAppSwitch = reading.SecondsSinceAppSwitch,
            };
            _lastSnapshot = snapshot;

            var action = Engine.Tick(snapshot);
            HandleAction(action);

            EvaluatePrayer(now, snapshot);
            UpdatePrayerStatus(now);

            if ((now - _lastSave).TotalSeconds > 30)
            {
                Save();
                _lastSave = now;
            }

            StateChanged?.Invoke();
        }
        finally
        {
            _tickInProgress = false;
        }
    }

    private void HandleAction(ContextAction action)
    {
        switch (action.Kind)
        {
            case ContextActionKind.ShowNudge:
                ShowBreakHud(action.BreakKind, action.Reason);
                break;
            case ContextActionKind.ShowEyeResetNudge:
                ShowBreakHud(BreakKind.EyeReset2020, action.Reason);
                break;
            case ContextActionKind.EscalateToFullScreen:
                if (_pendingBreak is null || _pendingBreak.Kind != action.BreakKind)
                {
                    _pendingBreak = CreateBreakRequest(action.BreakKind, action.Reason);
                }
                Shell?.HideBreakHud();
                StartOverlay(_pendingBreak);
                Sound.Play(SoundCueKind.StretchStart, Preferences, IsSoundSuppressed(), ignoreCallFocusSuppression: true);
                break;
            case ContextActionKind.DismissPrompts:
                Shell?.HideBreakHud();
                _pendingBreak = null;
                break;
        }
    }

    private void EvaluatePrayer(DateTime nowLocal, SignalSnapshot snapshot)
    {
        if (!Preferences.Prayer.IsEnabled) return;
        if (!_prayer.IsReady) return;

        var nowUtc = DateTime.UtcNow;
        var eventAlert = PrayerEngine.EvaluateAlert(
            nowUtc, snapshot, _prayer.Today, _prayer.Tomorrow, Preferences.Prayer, _prayer.Yesterday);

        if (eventAlert is null) return;
        if (_prayerHudVisible && _pendingPrayer?.Prayer == eventAlert.Prayer
            && _pendingPrayer.AlertKind == eventAlert.AlertKind)
        {
            return;
        }

        _pendingPrayer = eventAlert;
        var entry = eventAlert.Entry;
        var timeZone = Preferences.Prayer.EffectiveTimeZone;
        var startText = PrayerTime.FromUtc(entry.EffectiveTime, timeZone).ToString("HH:mm");
        var windowText = $"{startText} – {PrayerTime.FromUtc(entry.WindowEnd, timeZone):HH:mm}";
        var total = Math.Max(1, (entry.WindowEnd - entry.EffectiveTime).TotalSeconds);
        var elapsed = Math.Clamp((nowUtc - entry.EffectiveTime).TotalSeconds, 0, total);
        var countdown = entry.EffectiveTime > nowUtc
            ? eventAlert.Headline
            : Loc.T("prayerHud.left", TimeText.Countdown(entry.WindowEnd - nowUtc));

        var model = new PrayerHudModel(
            eventAlert,
            eventAlert.Prayer.DisplayName(),
            startText,
            windowText,
            countdown,
            elapsed / total,
            true);

        _prayerHudVisible = true;
        Shell?.ShowPrayerHud(model);
        if (eventAlert.ShouldPlaySound)
        {
            Sound.Play(
                eventAlert.AlertKind == PrayerAlertKind.PrePrayer ? SoundCueKind.PrayerPreReminder : SoundCueKind.PrayerEntered,
                Preferences,
                isSuppressedByContext: false,
                ignoreCallFocusSuppression: true);
        }
    }

    private void ShowBreakHud(BreakKind kind, string reason)
    {
        if (_overlayVisible) return;
        if (_pendingBreak is null || _pendingBreak.Kind != kind)
        {
            _pendingBreak = CreateBreakRequest(kind, reason);
        }
        Shell?.ShowBreakHud(_pendingBreak);
        var cue = kind == BreakKind.EyeReset2020 ? SoundCueKind.EyeReset : SoundCueKind.Nudge;
        Sound.Play(cue, Preferences, IsSoundSuppressed());
    }

    private BreakRequest CreateBreakRequest(BreakKind kind, string reason)
    {
        var exercise = ResolveExercise(kind);
        return new BreakRequest(kind, exercise, reason);
    }

    public Exercise ResolveExercise(BreakKind kind, bool preferSeated = false, int? maxDurationSeconds = null)
    {
        var now = DateTime.Now;
        var contextRegions = Preferences.AdaptToBehavior
            ? Engine.AdaptationProfile.ContextualPreferredRegions(
                now.Hour, Engine.LastWorkCategory, Engine.LastEventLoad)
            : Array.Empty<BodyRegion>();

        var preferred = AdaptiveGuidance.PriorityRegions.Count > 0
            ? AdaptiveGuidance.PriorityRegions.Concat(contextRegions).Distinct().ToList()
            : contextRegions.Count > 0
                ? contextRegions
                : Engine.LastWorkCategory.PreferredRegions();

        var avoided = Preferences.AdaptToBehavior
            ? Engine.AdaptationProfile.AvoidedExerciseIds()
            : new HashSet<string>();

        var sittingMinutes = (int)(Stats.ContinuousSittingSeconds / 60);
        var seated = preferSeated || Schedule.ShouldPreferShortSeatedBreak;

        return ExerciseLibrary.Select(
            kind,
            Stats.RecentExerciseIds,
            Stats.RecentRegions,
            sittingMinutes,
            preferSeated: seated,
            preferredRegions: preferred,
            avoidedIds: avoided,
            maxDurationSeconds: maxDurationSeconds ?? (Schedule.ShouldPreferShortSeatedBreak ? 40 : null),
            preferStanding: AdaptiveGuidance.PreferStanding);
    }

    // MARK: - User actions

    public void TakeBreakNow(BreakKind? kind = null)
    {
        var resolved = kind ?? (Stats.ContinuousSittingSeconds >= Preferences.MaxContinuousSittingMinutes * 60
            ? BreakKind.WalkingBreak
            : BreakKind.MicroStretch);
        _pendingBreak = CreateBreakRequest(resolved, Loc.T("reason.requested"));
        _prayerHudVisible = false;
        Shell?.HidePrayerHud();
        Shell?.HideBreakHud();
        Engine.StartBreak(resolved);
        StartOverlay(_pendingBreak);
        Sound.Play(SoundCueKind.StretchStart, Preferences, IsSoundSuppressed(), ignoreCallFocusSuppression: true);
    }

    /// <summary>Shows the real Tier-1 break HUD on demand (used by the Sound &amp; Pacing previews).</summary>
    public void PreviewBreakHud(BreakKind kind)
    {
        var request = CreateBreakRequest(kind, kind == BreakKind.EyeReset2020
            ? "Preview · 20-20-20 visual reset"
            : "Preview from Sound & Pacing");
        _pendingBreak = request;
        Shell?.ShowBreakHud(request);
        Sound.Play(kind == BreakKind.EyeReset2020 ? SoundCueKind.EyeReset : SoundCueKind.Nudge,
            Preferences, false, ignoreCallFocusSuppression: true);
    }

    /// <summary>Shows the real prayer HUD for the next scheduled prayer (or a representative sample).</summary>
    public void PreviewPrayerHud()
    {
        var timeZone = Preferences.Prayer.EffectiveTimeZone;
        var entry = _prayer.Today?.ObligatoryEntries.FirstOrDefault(e => e.EffectiveTime > DateTime.UtcNow)
                    ?? _prayer.Today?.ObligatoryEntries.FirstOrDefault()
                    ?? new ResolvedPrayerEntry(
                        PrayerName.Dhuhr,
                        DateTime.UtcNow.AddMinutes(10),
                        DateTime.UtcNow.AddMinutes(10),
                        DateTime.UtcNow.AddHours(2),
                        PrayerCustomRule.Standard(),
                        false,
                        false);

        var alert = new PrayerNotificationEvent(
            entry.Prayer,
            PrayerAlertKind.PrayerEntered,
            entry,
            Loc.T("prayerAlert.enteredHeadline", entry.Prayer.DisplayName(),
                PrayerTime.FromUtc(entry.EffectiveTime, timeZone).ToString("HH:mm", Loc.Culture)),
            Loc.T("prayerAlert.entered"),
            true,
            false);

        var model = new PrayerHudModel(
            alert,
            entry.Prayer.DisplayName(),
            PrayerTime.FromUtc(entry.EffectiveTime, timeZone).ToString("HH:mm"),
            $"{PrayerTime.FromUtc(entry.EffectiveTime, timeZone):HH:mm} – {PrayerTime.FromUtc(entry.WindowEnd, timeZone):HH:mm}",
            Loc.T("prayerHud.previewWindow", TimeText.Duration(entry.WindowEnd - entry.EffectiveTime)),
            0.35,
            true);

        _pendingPrayer = alert;
        _prayerHudVisible = true;
        Shell?.ShowPrayerHud(model);
        Sound.Play(SoundCueKind.PrayerEntered, Preferences, false, ignoreCallFocusSuppression: true);
    }

    public void StartPendingBreak()
    {
        if (_pendingBreak is null) return;
        Shell?.HideBreakHud();
        StartOverlay(_pendingBreak);
        Sound.Play(SoundCueKind.StretchStart, Preferences, IsSoundSuppressed(), ignoreCallFocusSuppression: true);
    }

    /// <summary>Starts a specific exercise immediately (library previews and explicit choices).</summary>
    public void StartExerciseNow(Exercise exercise, string? reason = null)
    {
        _pendingBreak = new BreakRequest(exercise.BreakKind, exercise, reason ?? Loc.T("reason.library"));
        _prayerHudVisible = false;
        Shell?.HidePrayerHud();
        Shell?.HideBreakHud();
        Engine.StartBreak(exercise.BreakKind);
        StartOverlay(_pendingBreak);
        Sound.Play(SoundCueKind.StretchStart, Preferences, IsSoundSuppressed(), ignoreCallFocusSuppression: true);
    }

    private void StartOverlay(BreakRequest request)
    {
        _overlayVisible = true;
        _activeBreak = request;
        OverlayRequested?.Invoke(request);
        Shell?.ShowOverlay(request);
        StateChanged?.Invoke();
    }

    public void CompleteBreak()
    {
        var request = _activeBreak ?? _pendingBreak;
        _overlayVisible = false;
        _activeBreak = null;
        _pendingBreak = null;
        Shell?.HideOverlay();

        if (request is not null)
        {
            Engine.MarkBreakCompleted(request.Exercise);
            History.Upsert(Stats, PrayerEngine.CompletedPrayersToday);
            Sound.Play(SoundCueKind.StretchComplete, Preferences, IsSoundSuppressed(), ignoreCallFocusSuppression: true);
            Shell?.ShowBalloon(Loc.T("tray.breakCompleteTitle"),
                Loc.T("tray.breakCompleteBody",
                    ContentText.ExerciseName(request.Exercise),
                    request.Exercise.BodyRegion.DisplayName()));
        }

        Save();
        StateChanged?.Invoke();
    }

    public void SkipBreak()
    {
        var request = _activeBreak ?? _pendingBreak;
        _overlayVisible = false;
        _activeBreak = null;
        _pendingBreak = null;
        Shell?.HideOverlay();
        if (request is not null)
        {
            var engineKind = request.Kind == BreakKind.EyeReset2020 ? BreakKind.EyeReset2020 : request.Kind;
            Engine.MarkBreakSkipped(engineKind, request.Exercise);
        }
        Save();
        StateChanged?.Invoke();
    }

    public void Snooze(int minutes)
    {
        Engine.Snooze(minutes);
        Shell?.HideBreakHud();
        _pendingBreak = null;
        Save();
        StateChanged?.Invoke();
    }

    public void DismissBreakHud()
    {
        Shell?.HideBreakHud();
        _pendingBreak = null;
        StateChanged?.Invoke();
    }

    public void SwapExercise()
    {
        if (_pendingBreak is null) return;
        var excluded = new HashSet<string> { _pendingBreak.Exercise.Id };
        Engine.RecordExerciseSwapped(_pendingBreak.Exercise);
        var next = ExerciseLibrary.SelectAlternative(_pendingBreak.Exercise.Id, excluded,
            Schedule.ShouldPreferShortSeatedBreak);
        _pendingBreak = new BreakRequest(_pendingBreak.Kind, next, _pendingBreak.Reason);
        Shell?.ShowBreakHud(_pendingBreak);
        StateChanged?.Invoke();
    }

    public void PauseFor(TimeSpan duration)
    {
        _manualPauseUntil = DateTime.Now.Add(duration);
        Shell?.HideBreakHud();
        _pendingBreak = null;
        Save();
        StateChanged?.Invoke();
    }

    public void Resume()
    {
        _manualPauseUntil = null;
        Engine.ResetTimers();
        Save();
        StateChanged?.Invoke();
    }

    public void MarkPrayer(PrayerName prayer, bool prayed)
    {
        var nowUtc = DateTime.UtcNow;
        if (prayed) PrayerEngine.MarkPrayerCompleted(prayer, nowUtc);
        else PrayerEngine.TogglePrayerCompleted(prayer, nowUtc);

        var dateKey = DateKey.For(PrayerTime.FromUtc(nowUtc, Preferences.Prayer.EffectiveTimeZone));
        History.UpdateCompletedPrayers(PrayerEngine.CompletedPrayersToday, dateKey);
        Save();
        StateChanged?.Invoke();
    }

    /// <summary>Selects the next Dhikr for the stretch overlay and records it for rotation memory.</summary>
    public DhikrItem? NextDhikr()
    {
        if (!Preferences.Prayer.ShowDhikrInStretchOverlay) return null;
        var recent = _store.State.RecentDhikrIds;
        var item = DhikrLibrary.SelectDhikr(Preferences.Prayer.DhikrRotationMode, recent);
        if (item is null) return null;
        recent.Add(item.Id);
        if (recent.Count > 64) recent.RemoveRange(0, recent.Count - 64);
        _store.MarkDirty();
        return item;
    }
    public void SnoozePrayerHud(int minutes)
    {
        if (_pendingPrayer is null) return;
        PrayerEngine.SnoozePrayer(_pendingPrayer.Prayer, minutes, DateTime.UtcNow);
        _prayerHudVisible = false;
        _pendingPrayer = null;
        Shell?.HidePrayerHud();
        StateChanged?.Invoke();
    }

    public void DismissPrayerHud()
    {
        _prayerHudVisible = false;
        _pendingPrayer = null;
        Shell?.HidePrayerHud();
        StateChanged?.Invoke();
    }

    public void MarkPendingPrayerPrayed()
    {
        if (_pendingPrayer is null) return;
        MarkPrayer(_pendingPrayer.Prayer, prayed: true);
        _prayerHudVisible = false;
        _pendingPrayer = null;
        Shell?.HidePrayerHud();
        Sound.Play(SoundCueKind.StretchComplete, Preferences, false, ignoreCallFocusSuppression: true);
    }

    // MARK: - Settings plumbing

    /// <summary>Replaces preferences after the settings UI edits them, then re-arms derived state.</summary>
    public void ApplyPreferences(ErgonomicPreferences preferences, bool refreshPrayer = true)
    {
        preferences.Normalize();
        Preferences = preferences;
        Engine.Preferences = preferences;
        Coach.SetModel(CoachModelFactory.Create(preferences));
        _prayer.Reset();
        if (refreshPrayer) _ = RefreshPrayerAsync(force: true);
        Save();
        StateChanged?.Invoke();
    }

    // MARK: - Coach

    /// <summary>Builds the grounded live context the coach uses for chat, tools, and fallbacks.</summary>
    public CoachLiveContext BuildCoachContext() => new()
    {
        Now = DateTime.Now,
        Mode = Engine.Mode,
        WorkCategory = Engine.LastWorkCategory,
        FrontmostAppName = _lastSnapshot.FrontmostAppName,
        Schedule = Schedule,
        Stats = Stats,
        Guidance = AdaptiveGuidance,
        Rhythm = WorkRhythm7d,
        History = History,
        Adaptation = Engine.AdaptationProfile,
        Prayer = PrayerStatus,
        PrayerSchedule = _prayer.Today,
        UserNote = Preferences.UserErgonomicNote,
    };

    public bool CoachAiEnabled => Preferences.UseOnDeviceCoach
                                  && !CoachModelFactory.IsDeterministic(Preferences.CoachProviderId);

    public Task<string> AskCoachAsync(string question, Action<string>? onDelta, CancellationToken cancellationToken = default)
    {
        var context = BuildCoachContext();
        var handlers = CoachActionHandlers.FromContext(context, new CoachSink(this));
        return Coach.AskCoachStreamingAsync(question, CoachAiEnabled, handlers, onDelta, context, cancellationToken);
    }

    private sealed class CoachSink : ICoachActionSink
    {
        private readonly AppHost _host;
        public CoachSink(AppHost host) => _host = host;

        public Task<string> UpdateFocusNoteAsync(string note, CancellationToken cancellationToken = default)
        {
            _host.Preferences.UserErgonomicNote = note ?? string.Empty;
            _host.Save();
            return Task.FromResult(string.IsNullOrWhiteSpace(note)
                ? Loc.T("coach.noteCleared")
                : Loc.T("coach.noteSaved", note));
        }

        public Task<string> PauseBreaksAsync(int minutes, CancellationToken cancellationToken = default)
        {
            var clamped = Math.Clamp(minutes, 1, 480);
            _host.PauseFor(TimeSpan.FromMinutes(clamped));
            return Task.FromResult(Loc.T("coach.pauseConfirm", clamped));
        }

        public Task<string> StartStretchAsync(BodyRegion region, CancellationToken cancellationToken = default)
        {
            var exercise = ExerciseLibrary.Select(
                BreakKind.MicroStretch,
                Array.Empty<string>(),
                Array.Empty<BodyRegion>(),
                (int)(_host.Stats.ContinuousSittingSeconds / 60),
                preferSeated: true,
                preferredRegions: new[] { region });
            if (exercise is null)
            {
                return Task.FromResult(Loc.T("coach.noExercise", region.DisplayName()));
            }

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is not null)
            {
                dispatcher.BeginInvoke(new Action(() => _host.StartExerciseNow(exercise, Loc.T("reason.coach"))));
            }
            return Task.FromResult(CoachSummaries.StretchRequest(region, exercise));
        }
    }

    public void SetTheme(string preference)
    {
        Preferences.AppTheme = preference is "dark" or "light" ? preference : "system";
        ThemeService.Apply(System.Windows.Application.Current, Preferences.AppTheme);
        Save();
        StateChanged?.Invoke();
    }

    public void SetLanguage(string? code)
    {
        Preferences.AppLanguage = string.IsNullOrWhiteSpace(code) ? "system" : code;
        Localization.LocalizationService.Apply(Preferences.AppLanguage);
        Save();
        StateChanged?.Invoke();
    }

    public void Save()
    {
        var state = new SukunState
        {
            Preferences = Preferences,
            Stats = Stats,
            History = History,
            Adaptation = Engine.AdaptationProfile,
            Integrations = _store.State.Integrations,
            CompletedPrayersToday = PrayerEngine.CompletedPrayersToday.Select(p => p.ToRaw()).ToList(),
            ManualPauseUntilIso = _manualPauseUntil?.ToUniversalTime().ToString("O") ?? string.Empty,
        };
        _store.Save(state);
    }

    // MARK: - Prayer refresh

    public async Task RefreshPrayerAsync(bool force)
    {
        if (Preferences.Prayer is not { IsEnabled: true }) return;
        if (!force && (DateTime.Now - _lastPrayerRefresh).TotalMinutes < 30) return;
        var source = PrayerTimesSource;
        if (source is null) return;

        _lastPrayerRefresh = DateTime.Now;
        try
        {
            var timeZone = Preferences.Prayer.EffectiveTimeZone;
            var todayLocal = PrayerTime.FromUtc(DateTime.UtcNow, timeZone).Date;
            var schedules = await _prayer.RefreshAsync(todayLocal, Preferences.Prayer, source, force);
            if (schedules is null) return;
            CachedPrayerDate = DateOnly.FromDateTime(todayLocal);
            PrayerEngine.ResetAlertsForScheduleChange();
            UpdatePrayerStatus(DateTime.Now);
            StateChanged?.Invoke();
        }
        catch
        {
            // Prayer providers are best-effort; cached schedule (if any) remains usable.
        }
    }

    private void UpdatePrayerStatus(DateTime nowLocal)
    {
        if (!Preferences.Prayer.IsEnabled)
        {
            PrayerStatus = PrayerStatusSnapshot.Empty;
            return;
        }
        PrayerStatus = PrayerEngine.StatusSnapshot(
            DateTime.UtcNow, _prayer.Today, _prayer.Tomorrow, _prayer.Yesterday, Preferences.Prayer);
    }

    private void RestorePrayerCompletion()
    {
        var dateKey = _store.State.Stats.DateKey;
        var completed = History.CompletedPrayersFor(dateKey);
        if (_store.State.CompletedPrayersToday.Count > 0)
        {
            completed = _store.State.CompletedPrayersToday
                .Select(RawEnum.ParseRaw<PrayerName>)
                .ToHashSet();
        }
        PrayerEngine.RestoreCompletedPrayers(completed, dateKey);
    }

    // MARK: - Calendar refresh

    public async Task RefreshCalendarAsync()
    {
        var source = CalendarSource;
        if (source is null) return;
        if ((DateTime.UtcNow - _lastCalendarFetch).TotalMinutes < 5) return;
        _lastCalendarFetch = DateTime.UtcNow;
        try
        {
            var events = await source.GetEventsAsync(
                DateTime.UtcNow.AddHours(-2), DateTime.UtcNow.AddHours(24), CancellationToken.None);
            lock (_calendarGate)
            {
                _calendarEvents = events;
            }
            Engine.ApplyCalendarMeetingDigest(
                WorkRhythmAnalyzer.MakeDailyMeetingDigest(events, DateTime.Now));
            StateChanged?.Invoke();
        }
        catch
        {
            // Keep the previous event list.
        }
    }

    private (IReadOnlyList<CalendarEventSummary> Active, IReadOnlyList<CalendarEventSummary> Upcoming) PartitionEvents(DateTime now)
    {
        List<CalendarEventSummary> events;
        lock (_calendarGate) events = _calendarEvents.ToList();

        var active = events.Where(e => e.IsActiveAt(now)).ToList();
        var upcoming = events
            .Where(e => e.StartDate > now && e.StartDate <= now.AddHours(4))
            .OrderBy(e => e.StartDate)
            .ToList();
        return (active, upcoming);
    }

    private bool IsSoundSuppressed()
    {
        return _lastSnapshot.IsMicrophoneActive
               || _lastSnapshot.IsCameraActive
               || _lastSnapshot.IsFullScreenPresentation
               || _lastSnapshot.IsFocusModeActive;
    }

    public void NotifyStateChanged() => StateChanged?.Invoke();

    public void Dispose()
    {
        Stop();
        Save();
        _store.Flush();
        Sound.Dispose();
        Sensors.Dispose();
        Updates.Dispose();
    }
}

/// <summary>Caches the resolved prayer schedules for yesterday, today, and tomorrow.</summary>
public sealed class PrayerRuntime
{
    public DailyPrayerSchedule? Today { get; private set; }
    public DailyPrayerSchedule? Tomorrow { get; private set; }
    public DailyPrayerSchedule? Yesterday { get; private set; }
    private DateOnly? _date;
    private string _fingerprint = string.Empty;
    private readonly PrayerScheduleEngine _resolver = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsReady => Today is not null;

    public void Reset()
    {
        Today = null;
        Tomorrow = null;
        Yesterday = null;
        _date = null;
        _fingerprint = string.Empty;
    }

    public async Task<DailyPrayerSchedule?> RefreshAsync(
        DateTime todayLocalDate,
        PrayerPreferences preferences,
        IPrayerTimesSource source,
        bool force)
    {
        var date = DateOnly.FromDateTime(todayLocalDate);
        var fingerprint = string.Join("|",
            preferences.Source.ToRaw(),
            preferences.ActiveLocationLabel,
            preferences.Latitude.ToString("0.0000"),
            preferences.Longitude.ToString("0.0000"),
            preferences.TimeZoneIdentifier,
            preferences.CalculationMethod.ToRaw(),
            preferences.AsrSchool.ToRaw(),
            preferences.HighLatitudeRule.ToRaw(),
            preferences.CustomRulesByRawKey.Count);

        if (!force && Today is not null && _date == date && _fingerprint == fingerprint) return Today;
        await _gate.WaitAsync();

        try
        {
            var yesterdayTask = source.GetDayAsync(todayLocalDate.AddDays(-1), preferences, CancellationToken.None);
            var todayTask = source.GetDayAsync(todayLocalDate, preferences, CancellationToken.None);
            var tomorrowTask = source.GetDayAsync(todayLocalDate.AddDays(1), preferences, CancellationToken.None);
            await Task.WhenAll(yesterdayTask, todayTask, tomorrowTask);

            var rawYesterday = yesterdayTask.Result;
            var rawToday = todayTask.Result;
            var rawTomorrow = tomorrowTask.Result;
            if (rawToday is null) return Today;

            Yesterday = rawYesterday is null
                ? null
                : _resolver.ResolveDailySchedule(rawYesterday, preferences, rawToday);
            Today = _resolver.ResolveDailySchedule(rawToday, preferences, rawTomorrow);
            Tomorrow = rawTomorrow is null
                ? null
                : _resolver.ResolveDailySchedule(rawTomorrow, preferences);
            _date = date;
            _fingerprint = fingerprint;
            return Today;
        }
        finally
        {
            _gate.Release();
        }
    }
}
