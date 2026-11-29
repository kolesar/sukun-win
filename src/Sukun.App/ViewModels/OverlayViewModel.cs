using System.Diagnostics;
using System.Windows.Threading;
using Sukun.App.UI;
using Sukun.Core;
using Sukun.Core.Audio;
using Sukun.Core.Localization;
using Sukun.Core.Prayer;

namespace Sukun.App.ViewModels;

public sealed class OverlayPhaseViewModel
{
    public string Id { get; init; } = string.Empty;
    public string Headline { get; init; } = string.Empty;
    public string Cue { get; init; } = string.Empty;
    public ExerciseSide Side { get; init; }
}

/// <summary>Drives the full-screen Tier-2 break overlay: phases, pacing, and breath animation.</summary>
public sealed class OverlayViewModel : ObservableObject, IDisposable
{
    private readonly AppHost _host;
    private readonly BreakRequest _request;
    private readonly IReadOnlyList<ExercisePhase> _phases;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly DispatcherTimer _breathTimer;

    private int _phaseIndex;
    private double _phaseElapsed;
    private double _overallElapsed;
    private bool _isPaused;
    private bool _finished;
    private string _phaseHeadline = string.Empty;
    private string _phaseCue = string.Empty;
    private string _sideBadge = string.Empty;
    private bool _hasSideBadge;
    private string _phaseCounter = string.Empty;
    private string _currentPhaseId = string.Empty;
    private string _phaseRemainingText = string.Empty;
    private double _phaseProgress;
    private double _overallProgress;
    private double _breathScale = 0.86;
    private string _breathLabel = string.Empty;
    private bool _showDhikr;
    private string _pausedLabel = "Pause";
    private readonly Sukun.Core.Prayer.DhikrItem? _dhikr;

    public OverlayViewModel(AppHost host, BreakRequest request)
    {
        _host = host;
        _request = request;
        _phases = request.Exercise.ResolvedPhases(request.Exercise.DurationSeconds).ToList();

        if (host.Preferences.Prayer.ShowDhikrInStretchOverlay)
        {
            _dhikr = host.NextDhikr();
            _showDhikr = _dhikr is not null;
        }

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(200) };
        _timer.Tick += (_, _) => Advance();

        _breathTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _breathTimer.Tick += (_, _) => UpdateBreath();

        ShowPhase(0);
        Localizer.Instance.LanguageChanged += OnLanguageChanged;
        RemainingText = TimeText.Countdown(TimeSpan.FromSeconds(_phases.Sum(p => p.DurationSeconds)));
        _timer.Start();
        _breathTimer.Start();
    }

    public event EventHandler? Completed;
    public event EventHandler? Skipped;

    public BreakRequest Request => _request;
    public Exercise Exercise => _request.Exercise;
    public string ExerciseName => ContentText.ExerciseName(Exercise);
    public string Emoji => Exercise.Emoji;
    public string RegionText => Exercise.BodyRegion.DisplayName();
    public string EvidenceTag => Exercise.EvidenceTag;
    public string Eyebrow => Exercise.BreakKind == BreakKind.WalkingBreak
        ? Loc.T("hud.eyebrowWalk")
        : Exercise.BreakKind == BreakKind.EyeReset2020
            ? Loc.T("hud.eyebrowEye")
            : Loc.T("hud.eyebrowMicro");
    public string DurationText => TimeText.Countdown(TimeSpan.FromSeconds(Exercise.DurationSeconds));

    public string PhaseHeadline { get => _phaseHeadline; private set => Set(ref _phaseHeadline, value); }
    public string PhaseCue { get => _phaseCue; private set => Set(ref _phaseCue, value); }
    public string SideBadge { get => _sideBadge; private set => Set(ref _sideBadge, value); }
    public bool HasSideBadge { get => _hasSideBadge; private set => Set(ref _hasSideBadge, value); }
    public string PhaseCounter { get => _phaseCounter; private set => Set(ref _phaseCounter, value); }
    public string CurrentPhaseId { get => _currentPhaseId; private set => Set(ref _currentPhaseId, value); }
    public string PhaseRemainingText { get => _phaseRemainingText; private set => Set(ref _phaseRemainingText, value); }
    public double PhaseProgress { get => _phaseProgress; private set => Set(ref _phaseProgress, value); }
    public double OverallProgress { get => _overallProgress; private set => Set(ref _overallProgress, value); }
    public double BreathScale { get => _breathScale; private set => Set(ref _breathScale, value); }
    public string BreathLabel { get => _breathLabel; private set => Set(ref _breathLabel, value); }
    public bool IsPaused { get => _isPaused; private set => Set(ref _isPaused, value); }
    public string PausedLabel { get => _pausedLabel; private set => Set(ref _pausedLabel, value); }
    public bool ShowDhikr { get => _showDhikr; private set => Set(ref _showDhikr, value); }
    public bool DhikrEnabled => _host.Preferences.Prayer.ShowDhikrInStretchOverlay;
    public string DhikrArabic => _dhikr?.Arabic ?? string.Empty;
    public string DhikrTransliteration => _dhikr?.Transliteration ?? string.Empty;
    public string DhikrMeaning => _dhikr?.Translation(Loc.Current.Code) ?? string.Empty;
    public string DhikrBreathCue => _dhikr is null ? string.Empty : Loc.T("breathStage.exhale");
    public bool ShowDhikrTransliteration => _dhikr is not null && DhikrPresentation.ShowTransliteration(Loc.Current.Code);
    public bool ShowDhikrMeaning => _dhikr is not null && DhikrPresentation.ShowMeaning(Loc.Current.Code);
    public bool ShowDhikrBreathCue => _dhikr is not null && DhikrPresentation.ShowGuidance(Loc.Current.Code);
    public string RemainingText { get; private set; } = string.Empty;

    public IReadOnlyList<OverlayPhaseViewModel> Phases =>
        _phases.Select(p => new OverlayPhaseViewModel
        {
            Id = p.Id,
            Headline = p.Headline,
            Cue = p.Cue,
            Side = p.Side,
        }).ToList();

    public string NextHint => _phaseIndex + 1 < _phases.Count
        ? Loc.T("overlay.next", ContentText.PhaseHeadline(Exercise, _phases[_phaseIndex + 1]))
        : Loc.T("overlay.finishing");

    public int CurrentPhaseIndex => _phaseIndex;
    public bool HasExerciseMotion => true;

    public void TogglePause()
    {
        IsPaused = !IsPaused;
        PausedLabel = IsPaused ? "Resume" : "Pause";
        if (IsPaused)
        {
            _clock.Stop();
        }
        else
        {
            _clock.Start();
        }
        Raise(nameof(RemainingText));
    }

    public void ToggleDhikr()
    {
        if (!DhikrEnabled || _dhikr is null) return;
        ShowDhikr = !ShowDhikr;
    }

    public void Skip()
    {
        if (_finished) return;
        _finished = true;
        Dispose();
        Skipped?.Invoke(this, EventArgs.Empty);
    }

    private void ShowPhase(int index)
    {
        if (index >= _phases.Count)
        {
            Finish();
            return;
        }

        _phaseIndex = index;
        _phaseElapsed = 0;
        var phase = _phases[index];
        PhaseHeadline = ContentText.PhaseHeadline(Exercise, phase);
        PhaseCue = ContentText.PhaseCue(Exercise, phase);
        SideBadge = phase.Side.BadgeLabel() ?? string.Empty;
        HasSideBadge = SideBadge.Length > 0;
        PhaseCounter = $"{index + 1} / {_phases.Count}";
        CurrentPhaseId = phase.Id;
        PhaseProgress = 0;
        PhaseRemainingText = TimeText.Countdown(TimeSpan.FromSeconds(Math.Max(1, phase.DurationSeconds)));

        if (index > 0)
        {
            _host.Sound.Play(SoundCueKind.PhaseSwitch, _host.Preferences, false);
        }
        if (!string.IsNullOrWhiteSpace(phase.SpeechCue))
        {
            _host.Sound.SpeakCue(phase.SpeechCue, _host.Preferences, false);
        }
        Raise(nameof(NextHint));
        Raise(nameof(CurrentPhaseIndex));
    }

    private void Advance()
    {
        if (_finished) return;

        var dt = 0.2;
        if (!IsPaused)
        {
            _phaseElapsed += dt;
            _overallElapsed += dt;
        }

        var phase = _phases[_phaseIndex];
        var duration = Math.Max(1, phase.DurationSeconds);
        PhaseProgress = Math.Clamp(_phaseElapsed / duration, 0, 1);
        PhaseRemainingText = TimeText.Countdown(TimeSpan.FromSeconds(Math.Max(0, duration - _phaseElapsed)));
        var total = Math.Max(1, _phases.Sum(p => p.DurationSeconds));
        OverallProgress = Math.Clamp(_overallElapsed / total, 0, 1);
        RemainingText = TimeText.Countdown(TimeSpan.FromSeconds(Math.Max(0, total - _overallElapsed)));
        Raise(nameof(RemainingText));

        if (_phaseElapsed >= duration)
        {
            ShowPhase(_phaseIndex + 1);
        }
    }

    private void UpdateBreath()
    {
        var cadence = _host.Preferences.BreathCadence;
        var sample = cadence.Sample(TimeSpan.FromSeconds(_clock.Elapsed.TotalSeconds));
        BreathScale = 0.80 + sample.Openness * 0.22;
        BreathLabel = sample.Stage.Label();
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        Dispose();
        Completed?.Invoke(this, EventArgs.Empty);
    }

    private void OnLanguageChanged(object? sender, LanguageInfo language)
    {
        Raise(nameof(DhikrMeaning));
        Raise(nameof(DhikrBreathCue));
        Raise(nameof(ShowDhikrTransliteration));
        Raise(nameof(ShowDhikrMeaning));
        Raise(nameof(ShowDhikrBreathCue));
    }

    public void Dispose()
    {
        Localizer.Instance.LanguageChanged -= OnLanguageChanged;
        _timer.Stop();
        _breathTimer.Stop();
        _clock.Stop();
    }
}
