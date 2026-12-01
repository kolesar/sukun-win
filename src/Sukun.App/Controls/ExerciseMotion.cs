using System.Windows;
using System.Windows.Controls;

namespace Sukun.App.Controls;

/// <summary>
/// Chooses the shared Lottie asset when one exists, otherwise keeps the native
/// vector fallback. All thirteen current exercises have a Lottie asset.
/// </summary>
public sealed class ExerciseMotion : Grid
{
    public static readonly DependencyProperty ExerciseIdProperty = DependencyProperty.Register(
        nameof(ExerciseId), typeof(string), typeof(ExerciseMotion),
        new FrameworkPropertyMetadata(string.Empty, OnExerciseChanged));

    public static readonly DependencyProperty PhaseIdProperty = DependencyProperty.Register(
        nameof(PhaseId), typeof(string), typeof(ExerciseMotion),
        new FrameworkPropertyMetadata(string.Empty, OnPhaseChanged));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(ExerciseMotion),
        new FrameworkPropertyMetadata(0.0, OnProgressChanged));

    public static readonly DependencyProperty IsPausedProperty = DependencyProperty.Register(
        nameof(IsPaused), typeof(bool), typeof(ExerciseMotion),
        new FrameworkPropertyMetadata(false, OnPausedChanged));

    private readonly ExerciseAnimation _fallback;
    private readonly LottieExerciseAnimation _lottie;

    public ExerciseMotion()
    {
        ClipToBounds = true;
        _fallback = new ExerciseAnimation();
        _lottie = new LottieExerciseAnimation { Visibility = Visibility.Collapsed };
        Children.Add(_fallback);
        Children.Add(_lottie);
        Loaded += (_, _) => UpdateSource();
    }

    public string ExerciseId
    {
        get => (string)GetValue(ExerciseIdProperty);
        set => SetValue(ExerciseIdProperty, value);
    }

    public string PhaseId
    {
        get => (string)GetValue(PhaseIdProperty);
        set => SetValue(PhaseIdProperty, value);
    }

    public double Progress
    {
        get => (double)GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public bool IsPaused
    {
        get => (bool)GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    private static void OnExerciseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ExerciseMotion)d).UpdateSource();

    private static void OnPhaseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ExerciseMotion)d).UpdateSource();

    private static void OnProgressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ExerciseMotion)d).UpdateProgress();

    private static void OnPausedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ExerciseMotion)d).UpdateProgress();

    private void UpdateSource()
    {
        var id = ExerciseId?.Trim() ?? string.Empty;
        var hasLottie = id.Length > 0
                        && File.Exists(Path.Combine(AppContext.BaseDirectory, "motion", id + ".json"));
        _lottie.Visibility = hasLottie ? Visibility.Visible : Visibility.Collapsed;
        _fallback.Visibility = hasLottie ? Visibility.Collapsed : Visibility.Visible;
        _lottie.ExerciseId = id;
        _fallback.ExerciseId = id;
        _fallback.PhaseId = PhaseId;
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        _lottie.Progress = Progress;
        _lottie.IsPaused = IsPaused;
        _fallback.Progress = Progress;
        _fallback.IsPaused = IsPaused;
    }
}
