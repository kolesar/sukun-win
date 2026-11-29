using System.Windows;
using System.Windows.Media.Animation;

namespace Sukun.App.Services;

/// <summary>
/// Central motion policy. Fluent durations are used when the user allows animations; when Windows
/// "Show animations" is off (or High Contrast is on), every decorative transition is skipped and
/// the final state is applied immediately.
/// </summary>
public static class Motion
{
    public static bool Enabled => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

    public static TimeSpan Ms(double milliseconds) =>
        Enabled ? TimeSpan.FromMilliseconds(milliseconds) : TimeSpan.Zero;

    public static DoubleAnimation Fade(double from, double to, double milliseconds, bool easeOut = true)
    {
        var animation = new DoubleAnimation(from, to, Ms(milliseconds));
        if (easeOut && Enabled)
        {
            animation.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
        }
        return animation;
    }

    public static DoubleAnimation Slide(double from, double to, double milliseconds)
    {
        var animation = new DoubleAnimation(from, to, Ms(milliseconds));
        if (Enabled)
        {
            animation.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
        }
        return animation;
    }
}
