using System.Windows;
using System.Windows.Media;
using Sukun.App.Services;

namespace Sukun.App.Controls;

/// <summary>
/// Calm, schematic movement guide for the break overlay. The figure is deliberately abstract
/// rather than a photo or a medical illustration: it shows the direction and timing of the phase
/// (head glide, ear-to-shoulder tilt, shoulder retraction, chest opening, wrist glide, thoracic
/// twist, hip hinge, heel raise, gait) without visual clutter. It obeys the app's reduced-motion
/// preference and redraws at display refresh rate while the phase progresses.
/// </summary>
public sealed class ExerciseAnimation : FrameworkElement
{
    public static readonly DependencyProperty ExerciseIdProperty = DependencyProperty.Register(
        nameof(ExerciseId), typeof(string), typeof(ExerciseAnimation),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PhaseIdProperty = DependencyProperty.Register(
        nameof(PhaseId), typeof(string), typeof(ExerciseAnimation),
        new FrameworkPropertyMetadata(string.Empty, OnPhaseChanged));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(ExerciseAnimation),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsPausedProperty = DependencyProperty.Register(
        nameof(IsPaused), typeof(bool), typeof(ExerciseAnimation),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private double _shownProgress;
    private string _lastPhase = string.Empty;
    private bool _hooked;

    public ExerciseAnimation()
    {
        Loaded += (_, _) => Hook();
        Unloaded += (_, _) => Unhook();
        IsVisibleChanged += (_, args) =>
        {
            if ((bool)args.NewValue) Hook();
            else Unhook();
        };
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

    private static void OnPhaseChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ExerciseAnimation)d;
        if (!string.Equals(control._lastPhase, control.PhaseId, StringComparison.Ordinal))
        {
            control._lastPhase = control.PhaseId ?? string.Empty;
            control._shownProgress = 0;
            control.InvalidateVisual();
        }
    }

    private void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        CompositionTarget.Rendering += OnRendering;
    }

    private void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!IsVisible || ActualWidth <= 1 || ActualHeight <= 1) return;
        var target = Math.Clamp(Progress, 0, 1);
        if (!Motion.Enabled)
        {
            if (Math.Abs(_shownProgress - target) > 0.001)
            {
                _shownProgress = target;
                InvalidateVisual();
            }
            return;
        }

        // Display-rate easing makes the 5 Hz phase clock look continuous and calm.
        var delta = target - _shownProgress;
        if (Math.Abs(delta) < 0.0015) return;
        _shownProgress += delta * 0.14;
        if (Math.Abs(target - _shownProgress) < 0.0015) _shownProgress = target;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 340 : availableSize.Width;
        var height = double.IsInfinity(availableSize.Height) ? 170 : availableSize.Height;
        return new Size(Math.Max(220, width), Math.Max(140, height));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        if (width < 2 || height < 2) return;

        var figure = Res("Brush.TextPrimary", Colors.White);
        var secondary = Res("Brush.TextSecondary", Colors.Gray);
        var accent = Res("Brush.Accent", Colors.Teal);
        var warm = Res("Brush.Warm", Colors.Goldenrod);
        var track = Res("Brush.ChartTrack", Colors.DimGray);
        var p = Math.Clamp(_shownProgress, 0, 1);
        var phase = PhaseId ?? string.Empty;
        var exercise = ExerciseId ?? string.Empty;

        var scene = new Scene(width, height);
        DrawStage(dc, scene, track, secondary, accent);
        switch (Family(exercise))
        {
            case MotionFamily.Eye:
                DrawEyeScene(dc, scene, p, phase, figure, accent, secondary);
                break;
            case MotionFamily.Neck:
                DrawNeckScene(dc, scene, p, phase, exercise, figure, accent, secondary, warm);
                break;
            case MotionFamily.UpperBody:
                DrawUpperBodyScene(dc, scene, p, phase, exercise, figure, accent, warm);
                break;
            case MotionFamily.Wrist:
                DrawWristScene(dc, scene, p, phase, figure, accent, secondary);
                break;
            case MotionFamily.Twist:
                DrawTwistScene(dc, scene, p, phase, figure, accent, secondary);
                break;
            case MotionFamily.Walk:
                DrawWalkScene(dc, scene, p, phase, figure, accent, secondary);
                break;
            default:
                DrawStandingScene(dc, scene, p, phase, exercise, figure, accent, secondary);
                break;
        }

        if (IsPaused)
        {
            var pen = new Pen(accent, Math.Max(2, scene.Unit * 0.012));
            var mid = scene.P(0.5, 0.94);
            dc.DrawLine(pen, scene.P(0.46, 0.94), scene.P(0.54, 0.94));
        }
    }

    private static void DrawStage(DrawingContext dc, Scene s, Brush track, Brush secondary, Brush accent)
    {
        var pen = new Pen(track, Math.Max(1, s.Unit * 0.008));
        var accentColor = (accent as SolidColorBrush)?.Color ?? Colors.Teal;
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(18, accentColor.R, accentColor.G, accentColor.B)),
            null, s.P(0.50, 0.50), s.Unit * 0.26, s.Unit * 0.20);
        dc.DrawLine(pen, s.P(0.08, 0.86), s.P(0.92, 0.86));
        // A quiet desk edge keeps seated poses readable.
        dc.DrawLine(pen, s.P(0.66, 0.62), s.P(0.94, 0.62));
        var dot = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128));
        dc.DrawEllipse(dot, null, s.P(0.18, 0.18), s.Unit * 0.018, s.Unit * 0.018);
        dc.DrawEllipse(dot, null, s.P(0.82, 0.78), s.Unit * 0.012, s.Unit * 0.012);
    }

    private static void DrawEyeScene(DrawingContext dc, Scene s, double p, string phase,
        Brush figure, Brush accent, Brush secondary)
    {
        var center = s.P(0.42, 0.50);
        var rx = s.Unit * 0.20;
        var ry = s.Unit * 0.12;
        var face = new Pen(figure, s.Thick);
        dc.DrawEllipse(null, face, center, rx, ry);
        var pupilY = phase == "eye-gaze" ? -s.Unit * 0.02 * (1 - p) : 0;
        var blink = phase == "eye-blink" ? Math.Sin(Math.Clamp(p, 0, 1) * Math.PI) : 0;
        var eyePen = new Pen(accent, Math.Max(2, s.Unit * 0.025));
        foreach (var dx in new[] { -0.07, 0.07 })
        {
            var eye = s.P(0.42 + dx, 0.49);
            if (blink > 0.5)
            {
                dc.DrawLine(eyePen, new Point(eye.X - rx * 0.18, eye.Y), new Point(eye.X + rx * 0.18, eye.Y));
            }
            else
            {
                dc.DrawEllipse(accent, null, new Point(eye.X, eye.Y + pupilY), s.Unit * 0.022, s.Unit * 0.022);
            }
        }

        var target = s.P(0.82, 0.40);
        dc.DrawEllipse(accent, null, target, s.Unit * 0.025, s.Unit * 0.025);
        var arrowPen = new Pen(accent, Math.Max(1.5, s.Unit * 0.012))
        {
            DashStyle = new DashStyle(new double[] { 3, 3 }, 0),
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        dc.DrawLine(arrowPen, s.P(0.58, 0.46), s.P(0.76, 0.41));
        DrawArrowHead(dc, s.P(0.76, 0.41), s.P(0.70, 0.41), accent, s);
        dc.DrawText(Text("20 ft / 6 m", s.Unit * 0.075, secondary), s.P(0.70, 0.10));
    }

    private static void DrawNeckScene(DrawingContext dc, Scene s, double p, string phase, string exercise,
        Brush figure, Brush accent, Brush secondary, Brush warm)
    {
        var lateral = exercise.Contains("lateral", StringComparison.Ordinal);
        var seated = s.P(0.48, 0.70);
        var shoulder = s.P(0.48, 0.56);
        var neck = s.P(0.48, 0.43);
        var tilt = 0.0;
        var shift = 0.0;
        if (lateral)
        {
            if (phase == "neck-right") tilt = -22 * p;
            else if (phase == "neck-left") tilt = 22 * p;
            else tilt = 0;
        }
        else
        {
            shift = phase.EndsWith("-out", StringComparison.Ordinal)
                ? s.Unit * 0.055 * (1 - p)
                : s.Unit * 0.055 * p;
        }

        var head = s.P(0.48, 0.27);
        head.X += shift;
        DrawSeatedFigure(dc, s, figure, shoulder, seated, head, neck, tilt);
        if (lateral)
        {
            var dir = phase == "neck-left" ? 1 : -1;
            var arrowPen = new Pen(accent, s.Thick * 0.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(arrowPen, s.P(0.48 - dir * 0.03, 0.16), s.P(0.48 + dir * 0.13, 0.20));
            DrawArrowHead(dc, s.P(0.48 + dir * 0.13, 0.20), s.P(0.48 + dir * 0.06, 0.18), accent, s);
        }
        else
        {
            var dir = phase.EndsWith("-out", StringComparison.Ordinal) ? 1 : -1;
            var arrowPen = new Pen(warm, s.Thick * 0.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(arrowPen, s.P(0.56, 0.30), s.P(0.58 + dir * 0.09, 0.30));
            DrawArrowHead(dc, s.P(0.58 + dir * 0.09, 0.30), s.P(0.58 + dir * 0.035, 0.30), warm, s);
        }
    }

    private static void DrawSeatedFigure(DrawingContext dc, Scene s, Brush figure, Point shoulder, Point hip,
        Point head, Point neck, double headTilt)
    {
        var pen = new Pen(figure, s.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.DrawLine(pen, hip, shoulder);
        dc.DrawLine(pen, shoulder, neck);

        var tiltRadians = headTilt * Math.PI / 180;
        var headCenter = headTilt == 0
            ? new Point(head.X, head.Y)
            : new Point(neck.X + Math.Sin(tiltRadians) * s.Unit * 0.18,
                neck.Y - Math.Cos(tiltRadians) * s.Unit * 0.18);
        dc.DrawLine(new Pen(figure, s.Thick * 0.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
            neck, headCenter);
        dc.DrawEllipse(null, pen, headCenter, s.Unit * 0.075, s.Unit * 0.075);

        // Shoulders, relaxed arms, and a readable seated base.
        var leftShoulder = new Point(shoulder.X - s.Unit * 0.11, shoulder.Y);
        var rightShoulder = new Point(shoulder.X + s.Unit * 0.11, shoulder.Y);
        dc.DrawLine(pen, leftShoulder, rightShoulder);
        DrawLimb(dc, pen, leftShoulder, new Point(leftShoulder.X - s.Unit * 0.02, shoulder.Y + s.Unit * 0.18));
        DrawLimb(dc, pen, rightShoulder, new Point(rightShoulder.X + s.Unit * 0.02, shoulder.Y + s.Unit * 0.18));

        var seatPen = new Pen(figure, s.Thick * 0.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var knee = new Point(hip.X - s.Unit * 0.16, hip.Y + s.Unit * 0.14);
        var foot = new Point(knee.X, hip.Y + s.Unit * 0.24);
        DrawLimb(dc, seatPen, hip, knee);
        DrawLimb(dc, seatPen, knee, foot);
        dc.DrawLine(seatPen, new Point(hip.X - s.Unit * 0.22, hip.Y + s.Unit * 0.10),
            new Point(hip.X + s.Unit * 0.08, hip.Y + s.Unit * 0.10));
    }
    private static void DrawUpperBodyScene(DrawingContext dc, Scene s, double p, string phase, string exercise,
        Brush figure, Brush accent, Brush warm)
    {
        var pen = new Pen(figure, s.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var hip = s.P(0.45, 0.72);
        var shoulder = s.P(0.45, 0.43);
        var head = s.P(0.45, 0.20);
        dc.DrawLine(pen, hip, shoulder);
        dc.DrawLine(pen, shoulder, new Point(head.X, head.Y + s.Unit * 0.12));
        dc.DrawEllipse(null, pen, head, s.Unit * 0.075, s.Unit * 0.075);
        var squeeze = exercise.Contains("scapular", StringComparison.Ordinal)
            ? (phase.Contains("rel", StringComparison.Ordinal) ? 1 - p : p)
            : phase.Contains("open", StringComparison.Ordinal) || phase.Contains("breath", StringComparison.Ordinal) ? p : 0;
        var shoulderSpread = s.Unit * (0.10 + 0.025 * squeeze);
        var left = new Point(shoulder.X - shoulderSpread, shoulder.Y);
        var right = new Point(shoulder.X + shoulderSpread, shoulder.Y);
        dc.DrawLine(pen, left, right);
        var elbowY = shoulder.Y + s.Unit * 0.14;
        var elbowLeft = new Point(left.X + s.Unit * 0.055, elbowY);
        var elbowRight = new Point(right.X - s.Unit * 0.055, elbowY);
        DrawLimb(dc, pen, left, elbowLeft);
        DrawLimb(dc, pen, right, elbowRight);
        if (exercise.Contains("scapular", StringComparison.Ordinal))
        {
            var handY = shoulder.Y + s.Unit * 0.13;
            DrawLimb(dc, new Pen(figure, s.Thick * 0.85) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                elbowLeft, new Point(elbowLeft.X + s.Unit * 0.15, handY));
            DrawLimb(dc, new Pen(figure, s.Thick * 0.85) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                elbowRight, new Point(elbowRight.X - s.Unit * 0.15, handY));
            DrawDirectionArrow(dc, s, new Point(left.X - s.Unit * 0.12, shoulder.Y), new Point(left.X - s.Unit * 0.02, shoulder.Y), accent);
            DrawDirectionArrow(dc, s, new Point(right.X + s.Unit * 0.12, shoulder.Y), new Point(right.X + s.Unit * 0.02, shoulder.Y), accent);
        }
        else
        {
            // Hands behind the back / on the hips, chest open.
            DrawLimb(dc, new Pen(figure, s.Thick * 0.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                elbowLeft, new Point(s.P(0.38, 0.56).X, s.P(0.38, 0.56).Y));
            DrawLimb(dc, new Pen(figure, s.Thick * 0.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                elbowRight, new Point(s.P(0.52, 0.56).X, s.P(0.52, 0.56).Y));
            var chest = s.P(0.45, 0.48);
            var warmColor = (warm as SolidColorBrush)?.Color ?? Colors.Goldenrod;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(30 + 70 * p), warmColor.R,
                warmColor.G, warmColor.B)), null, chest, s.Unit * 0.10, s.Unit * 0.08);
        }
    }

    private static void DrawWristScene(DrawingContext dc, Scene s, double p, string phase, Brush figure, Brush accent, Brush secondary)
    {
        var pen = new Pen(figure, s.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var hip = s.P(0.34, 0.72);
        var shoulder = s.P(0.34, 0.45);
        var head = s.P(0.34, 0.28);
        dc.DrawLine(pen, hip, shoulder);
        dc.DrawLine(pen, shoulder, head);
        dc.DrawEllipse(null, pen, head, s.Unit * 0.07, s.Unit * 0.07);
        var leftShoulder = s.P(0.24, 0.46);
        var rightShoulder = s.P(0.44, 0.46);
        dc.DrawLine(pen, leftShoulder, rightShoulder);
        DrawLimb(dc, new Pen(figure, s.Thick * 0.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
            leftShoulder, s.P(0.20, 0.64));
        var elbow = s.P(0.47, 0.56);
        var wrist = s.P(0.62, 0.56);
        var side = phase == "wrist-left" ? -1 : 1;
        var reach = phase == "wrist-open" ? 0 : p;
        var hand = new Point(wrist.X + s.Unit * (0.12 + 0.03 * reach) * side, wrist.Y - s.Unit * 0.05 * reach);
        DrawLimb(dc, pen, rightShoulder, elbow);
        DrawLimb(dc, new Pen(figure, s.Thick * 0.75) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
            elbow, wrist);
        dc.DrawLine(new Pen(figure, s.Thick * 0.75) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, wrist, hand);
        for (var i = 0; i < 4; i++)
        {
            var angle = -0.65 + i * 0.32;
            var finger = new Point(hand.X + Math.Cos(angle) * s.Unit * (0.07 + 0.015 * p),
                hand.Y + Math.Sin(angle) * s.Unit * (0.07 + 0.015 * p));
            dc.DrawLine(new Pen(accent, Math.Max(1.5, s.Unit * 0.012)), hand, finger);
        }

        // Desk edge and a seated leg make the wrist gesture read as a desk exercise.
        dc.DrawLine(new Pen(secondary, Math.Max(1, s.Unit * 0.008)), s.P(0.48, 0.64), s.P(0.92, 0.64));
        var knee = s.P(0.30, 0.82);
        DrawLimb(dc, new Pen(figure, s.Thick * 0.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, hip, knee);
        DrawDirectionArrow(dc, s, s.P(0.62, 0.74), s.P(0.75, 0.74), accent);
    }
    private static void DrawTwistScene(DrawingContext dc, Scene s, double p, string phase, Brush figure, Brush accent, Brush secondary)
    {
        var pen = new Pen(figure, s.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var hip = s.P(0.45, 0.74);
        var shoulder = s.P(0.45, 0.42);
        dc.DrawLine(pen, hip, shoulder);
        var turn = phase == "twist-left" ? -1 : phase == "twist-right" ? 1 : 0;
        var head = s.P(0.45 + turn * 0.05 * p, 0.22);
        dc.DrawLine(pen, shoulder, head);
        dc.DrawEllipse(null, pen, head, s.Unit * 0.075, s.Unit * 0.075);
        var spread = s.Unit * (0.11 + 0.025 * p);
        var left = new Point(shoulder.X - spread + turn * s.Unit * 0.025 * p, shoulder.Y);
        var right = new Point(shoulder.X + spread + turn * s.Unit * 0.045 * p, shoulder.Y);
        dc.DrawLine(pen, left, right);
        DrawLimb(dc, pen, left, new Point(left.X - s.Unit * 0.06, shoulder.Y + s.Unit * 0.17));
        DrawLimb(dc, pen, right, new Point(right.X + s.Unit * 0.02, shoulder.Y + s.Unit * 0.18));
        DrawArcArrow(dc, s, new Point(0.45, 0.40), s.Unit * 0.16, turn);
    }

    private static void DrawWalkScene(DrawingContext dc, Scene s, double p, string phase, Brush figure, Brush accent, Brush secondary)
    {
        var cycle = phase == "walk-pace" ? p * 2 * Math.PI : p * Math.PI * 0.5;
        var bob = Math.Sin(cycle * 2) * s.Unit * 0.012;
        var hip = new Point(s.P(0.45, 0.62).X, s.P(0.45, 0.62).Y + bob);
        var shoulder = new Point(hip.X, hip.Y - s.Unit * 0.24);
        var pen = new Pen(figure, s.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, hip, shoulder);
        dc.DrawEllipse(null, pen, new Point(shoulder.X, shoulder.Y - s.Unit * 0.14), s.Unit * 0.07, s.Unit * 0.07);
        var stride = Math.Sin(cycle) * s.Unit * 0.11;
        DrawLimb(dc, pen, hip, new Point(hip.X + stride, hip.Y + s.Unit * 0.16));
        DrawLimb(dc, pen, hip, new Point(hip.X - stride, hip.Y + s.Unit * 0.16));
        DrawLimb(dc, pen, shoulder, new Point(shoulder.X - stride * 0.7, shoulder.Y + s.Unit * 0.14));
        DrawLimb(dc, pen, shoulder, new Point(shoulder.X + stride * 0.7, shoulder.Y + s.Unit * 0.14));
    }

    private static void DrawStandingScene(DrawingContext dc, Scene s, double p, string phase, string exercise,
        Brush figure, Brush accent, Brush secondary)
    {
        var pen = new Pen(figure, s.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var lean = exercise.Contains("lumbar", StringComparison.Ordinal)
            ? (phase == "lumbar-rest" ? (1 - p) : phase.Contains("arc", StringComparison.Ordinal) ? p : 0) * 12
            : 0;
        var hip = s.P(0.44, 0.67);
        var shoulder = new Point(hip.X + Math.Sin(lean * Math.PI / 180) * s.Unit * 0.20, hip.Y - Math.Cos(lean * Math.PI / 180) * s.Unit * 0.22);
        var head = new Point(shoulder.X + Math.Sin(lean * Math.PI / 180) * s.Unit * 0.13, shoulder.Y - s.Unit * 0.13);
        dc.DrawLine(pen, hip, shoulder);
        dc.DrawLine(pen, shoulder, head);
        dc.DrawEllipse(null, pen, head, s.Unit * 0.068, s.Unit * 0.068);
        var stance = s.Unit * 0.11;
        DrawLimb(dc, pen, hip, new Point(hip.X - stance, hip.Y + s.Unit * 0.18));
        DrawLimb(dc, pen, hip, new Point(hip.X + stance, hip.Y + s.Unit * 0.18));
        DrawLimb(dc, pen, shoulder, new Point(shoulder.X - s.Unit * 0.10, shoulder.Y + s.Unit * 0.14));
        DrawLimb(dc, pen, shoulder, new Point(shoulder.X + s.Unit * 0.10, shoulder.Y + s.Unit * 0.14));

        if (exercise.Contains("calf", StringComparison.Ordinal))
        {
            var lift = phase.Contains("up", StringComparison.Ordinal) ? p : 1 - p;
            var heel = new Point(s.P(0.55, 0.85).X, s.P(0.55, 0.85).Y - s.Unit * 0.03 * lift);
            DrawLimb(dc, pen, s.P(0.55, 0.72), heel);
            DrawDirectionArrow(dc, s, s.P(0.62, 0.78), s.P(0.62, 0.70), accent);
            return;
        }

        if (exercise.Contains("lumbar", StringComparison.Ordinal))
        {
            var hands = new Point(hip.X + s.Unit * 0.04, hip.Y - s.Unit * 0.02);
            DrawLimb(dc, pen, shoulder, hands);
            DrawArcArrow(dc, s, new Point(0.40, 0.52), s.Unit * 0.18, 1);
            return;
        }

        var side = phase.Contains("left", StringComparison.Ordinal) ? -1 : 1;
        var reach = phase.Contains("setup", StringComparison.Ordinal) ? 0 : p;
        var activeLeg = new Point(hip.X + side * (stance + s.Unit * 0.11 * reach), hip.Y + s.Unit * 0.18);
        DrawLimb(dc, new Pen(accent, s.Thick * 0.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
            hip, activeLeg);
        DrawDirectionArrow(dc, s, s.P(0.60, 0.70), s.P(0.60 + side * 0.10, 0.70), accent);
        var label = exercise.Contains("quad", StringComparison.Ordinal)
            ? "heel toward glute"
            : exercise.Contains("fig4", StringComparison.Ordinal)
                ? "ankle over knee, hinge"
                : "split stance, shift forward";
    }

    private static void DrawLimb(DrawingContext dc, Pen pen, Point from, Point to)
    {
        dc.DrawLine(pen, from, to);
    }

    private static void DrawDirectionArrow(DrawingContext dc, Scene s, Point from, Point to, Brush brush)
    {
        var pen = new Pen(brush, Math.Max(1.5, s.Unit * 0.012))
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        dc.DrawLine(pen, from, to);
        DrawArrowHead(dc, to, from, brush, s);
    }

    private static void DrawArrowHead(DrawingContext dc, Point tip, Point from, Brush brush, Scene s)
    {
        var angle = Math.Atan2(tip.Y - from.Y, tip.X - from.X);
        var length = s.Unit * 0.04;
        var left = new Point(tip.X - Math.Cos(angle - 0.5) * length, tip.Y - Math.Sin(angle - 0.5) * length);
        var right = new Point(tip.X - Math.Cos(angle + 0.5) * length, tip.Y - Math.Sin(angle + 0.5) * length);
        var pen = new Pen(brush, Math.Max(1.5, s.Unit * 0.012)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(pen, tip, left);
        dc.DrawLine(pen, tip, right);
    }

    private static void DrawArcArrow(DrawingContext dc, Scene s, Point center, double radius, int direction)
    {
        // Approximate a calm rotation cue with a dotted arc and an arrow head.
        var pen = new Pen(Res("Brush.Accent", Colors.Teal), Math.Max(1.5, s.Unit * 0.01))
        {
            DashStyle = new DashStyle(new double[] { 2, 4 }, 0),
        };
        var start = -0.8 * direction;
        var end = 0.9 * direction;
        var points = new List<Point>();
        for (var i = 0; i <= 10; i++)
        {
            var angle = start + (end - start) * i / 10.0 - Math.PI / 2;
            points.Add(new Point(s.P(center.X, center.Y).X + Math.Cos(angle) * radius * s.Unit,
                s.P(center.X, center.Y).Y + Math.Sin(angle) * radius * s.Unit));
        }
        for (var i = 1; i < points.Count; i++) dc.DrawLine(pen, points[i - 1], points[i]);
    }

    private static FormattedText Text(string value, double size, Brush brush)
    {
        return new FormattedText(value, System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, 1.0);
    }

    private static Brush Res(string key, Color fallback)
    {
        return Application.Current?.TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);
    }

    private enum MotionFamily { Eye, Neck, UpperBody, Wrist, Twist, Walk, Standing }

    private static MotionFamily Family(string exerciseId)
    {
        if (exerciseId.StartsWith("eye", StringComparison.OrdinalIgnoreCase)) return MotionFamily.Eye;
        if (exerciseId.StartsWith("chin", StringComparison.OrdinalIgnoreCase)
            || exerciseId.StartsWith("lateral-neck", StringComparison.OrdinalIgnoreCase)
            || exerciseId.StartsWith("neck", StringComparison.OrdinalIgnoreCase)) return MotionFamily.Neck;
        if (exerciseId.StartsWith("scapular", StringComparison.OrdinalIgnoreCase)
            || exerciseId.StartsWith("thoracic-chest", StringComparison.OrdinalIgnoreCase)) return MotionFamily.UpperBody;
        if (exerciseId.StartsWith("wrist", StringComparison.OrdinalIgnoreCase)) return MotionFamily.Wrist;
        if (exerciseId.StartsWith("seated-thoracic", StringComparison.OrdinalIgnoreCase)) return MotionFamily.Twist;
        if (exerciseId.StartsWith("circulation", StringComparison.OrdinalIgnoreCase)) return MotionFamily.Walk;
        return MotionFamily.Standing;
    }

    private sealed class Scene
    {
        public Scene(double width, double height)
        {
            Width = width;
            Height = height;
            Unit = Math.Min(width, height * 1.6);
            Thick = Math.Max(3, Unit * 0.034);
        }

        public double Width { get; }
        public double Height { get; }
        public double Unit { get; }
        public double Thick { get; }
        public Point P(double x, double y) => new(x * Width, y * Height);
    }
}
