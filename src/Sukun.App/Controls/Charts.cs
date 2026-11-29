using System.Windows;
using System.Windows.Media;
using Sukun.App.Localization;
using Sukun.Core.Localization;

namespace Sukun.App.Controls;

/// <summary>Circular countdown / progress ring with rounded caps and a soft glow.</summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(7.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ProgressBrushProperty = DependencyProperty.Register(
        nameof(ProgressBrush), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GlowProperty = DependencyProperty.Register(
        nameof(Glow), typeof(bool), typeof(RingGauge),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush ProgressBrush
    {
        get => (Brush)GetValue(ProgressBrushProperty);
        set => SetValue(ProgressBrushProperty, value);
    }

    public bool Glow
    {
        get => (bool)GetValue(GlowProperty);
        set => SetValue(GlowProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;

        var thickness = Math.Max(1, Thickness);
        var radius = (size - thickness) / 2.0 - 1;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var value = Math.Clamp(Value, 0, 1);

        var trackPen = new Pen(TrackBrush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        drawingContext.DrawEllipse(null, trackPen, center, radius, radius);

        if (value <= 0.0005) return;

        if (value >= 0.9995)
        {
            var pen = new Pen(ProgressBrush, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            if (Glow)
            {
                var glowBrush = ProgressBrush.Clone();
                glowBrush.Opacity = 0.18;
                drawingContext.DrawEllipse(null, new Pen(glowBrush, thickness + 6), center, radius, radius);
            }
            drawingContext.DrawEllipse(null, pen, center, radius, radius);
            return;
        }

        var sweep = 360.0 * value;
        var startAngle = -90.0;
        var start = PointOnCircle(center, radius, startAngle);
        var end = PointOnCircle(center, radius, startAngle + sweep);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, isFilled: false, isClosed: false);
            context.ArcTo(end, new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, true);
        }
        geometry.Freeze();

        if (Glow)
        {
            var glowBrush = ProgressBrush.Clone();
            glowBrush.Opacity = 0.16;
            var glowPen = new Pen(glowBrush, thickness + 6)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
            };
            drawingContext.DrawGeometry(null, glowPen, geometry);
        }

        var progressPen = new Pen(ProgressBrush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        drawingContext.DrawGeometry(null, progressPen, geometry);
    }

    private static Point PointOnCircle(Point center, double radius, double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180.0;
        return new Point(center.X + radius * Math.Cos(radians), center.Y + radius * Math.Sin(radians));
    }
}

/// <summary>Slim horizontal meter used for the sitting cap and window progress.</summary>
public sealed class LinearMeter : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(LinearMeter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(LinearMeter),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ProgressBrushProperty = DependencyProperty.Register(
        nameof(ProgressBrush), typeof(Brush), typeof(LinearMeter),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public Brush ProgressBrush
    {
        get => (Brush)GetValue(ProgressBrushProperty);
        set => SetValue(ProgressBrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var height = ActualHeight <= 0 ? 4 : ActualHeight;
        var radius = height / 2;
        var width = ActualWidth;
        if (width <= 0) return;

        drawingContext.DrawRoundedRectangle(TrackBrush, null, new Rect(0, 0, width, height), radius, radius);

        var value = Math.Clamp(Value, 0, 1);
        var fillWidth = width * value;
        if (fillWidth <= 0.5) return;
        fillWidth = Math.Max(fillWidth, height);
        drawingContext.DrawRoundedRectangle(ProgressBrush, null,
            new Rect(0, 0, Math.Min(width, fillWidth), height), radius, radius);
    }
}

/// <summary>Vertical bar chart for 7/30-day rhythm insights.</summary>
public sealed class BarChart : FrameworkElement
{
    public BarChart()
    {
        // Keep the chart in an LTR coordinate system; RTL data order and label shaping are handled
        // explicitly in OnRender so the mirrored parent layout cannot flip the drawing twice.
        FlowDirection = FlowDirection.LeftToRight;
        Localizer.Instance.LanguageChanged += (_, _) => InvalidateVisual();
    }

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(BarChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LabelsProperty = DependencyProperty.Register(
        nameof(Labels), typeof(IReadOnlyList<string>), typeof(BarChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(BarChart),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(BarChart),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IReadOnlyList<string>? Labels
    {
        get => (IReadOnlyList<string>?)GetValue(LabelsProperty);
        set => SetValue(LabelsProperty, value);
    }

    public Brush BarBrush
    {
        get => (Brush)GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var values = Values;
        if (values is null || values.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;

        var labelHeight = Labels is { Count: > 0 } ? 22.0 : 0.0;
        var chartHeight = Math.Max(4, ActualHeight - labelHeight);
        var gap = Math.Max(4, ActualWidth * 0.018);
        var barWidth = Math.Max(2, (ActualWidth - gap * (values.Count - 1)) / values.Count);
        var max = Math.Max(1, values.Max());
        var rtl = Localizer.Instance.IsRightToLeft;
        var direction = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        for (var i = 0; i < values.Count; i++)
        {
            var index = rtl ? values.Count - 1 - i : i;
            var x = i * (barWidth + gap);
            drawingContext.DrawRoundedRectangle(TrackBrush, null,
                new Rect(x, 0, barWidth, chartHeight), barWidth / 3, barWidth / 3);

            var height = chartHeight * (values[index] / max);
            if (height > 0.5)
            {
                drawingContext.DrawRoundedRectangle(BarBrush, null,
                    new Rect(x, chartHeight - height, barWidth, height), barWidth / 3, barWidth / 3);
            }

            if (Labels is { Count: > 0 } labels && index < labels.Count)
            {
                var labelBrush = TryFindResource("Brush.TextTertiary") as Brush ?? TrackBrush;
                var text = new FormattedText(labels[index], Loc.Culture,
                    direction,
                    new Typeface(new FontFamily(LocalizationService.Current.UiFont), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12,
                    labelBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                drawingContext.DrawText(text, new Point(x + (barWidth - text.Width) / 2, chartHeight + 3));
            }
        }
    }
}
