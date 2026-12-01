using System.Windows;
using SkiaSharp;
using SkiaSharp.Skottie;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using Sukun.App.Services;

namespace Sukun.App.Controls;

/// <summary>
/// Renders a shared Lottie exercise asset with SkiaSharp. The overlay's phase
/// clock drives normalized progress, so the animation stays synchronized with
/// the exercise rather than free-running.
/// </summary>
public sealed class LottieExerciseAnimation : SKElement
{
    private static readonly Dictionary<string, Animation?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static readonly DependencyProperty ExerciseIdProperty = DependencyProperty.Register(
        nameof(ExerciseId), typeof(string), typeof(LottieExerciseAnimation),
        new FrameworkPropertyMetadata(string.Empty, OnExerciseChanged));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(LottieExerciseAnimation),
        new FrameworkPropertyMetadata(0.0, OnProgressChanged));

    public static readonly DependencyProperty IsPausedProperty = DependencyProperty.Register(
        nameof(IsPaused), typeof(bool), typeof(LottieExerciseAnimation),
        new FrameworkPropertyMetadata(false));

    private Animation? _animation;

    public LottieExerciseAnimation()
    {
        IsHitTestVisible = false;
        PaintSurface += OnPaintSurface;
        Loaded += (_, _) => LoadAnimation();
    }

    public string ExerciseId
    {
        get => (string)GetValue(ExerciseIdProperty);
        set => SetValue(ExerciseIdProperty, value);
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

    private static void OnExerciseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((LottieExerciseAnimation)d).LoadAnimation();
    }

    private static void OnProgressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((LottieExerciseAnimation)d).InvalidateVisual();
    }

    private void LoadAnimation()
    {
        var id = ExerciseId?.Trim() ?? string.Empty;
        if (id.Length == 0)
        {
            _animation = null;
            return;
        }

        if (!Cache.TryGetValue(id, out var animation))
        {
            var path = Path.Combine(AppContext.BaseDirectory, "motion", id + ".json");
            try
            {
                animation = File.Exists(path) ? Animation.Create(path) : null;
            }
            catch
            {
                animation = null;
            }
            Cache[id] = animation;
        }
        _animation = animation;
        InvalidateVisual();
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        if (_animation is null) return;

        var progress = Math.Clamp(Progress, 0, 1);
        if (!Motion.Enabled) progress = 0.55;
        _animation.Seek(progress);
        _animation.Render(canvas, new SKRect(0, 0, e.Info.Width, e.Info.Height));
    }
}
