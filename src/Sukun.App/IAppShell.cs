using Sukun.Core;
using Sukun.Core.Prayer;

namespace Sukun.App;

/// <summary>A break the user has been invited to take, with its resolved exercise.</summary>
public sealed record BreakRequest(BreakKind Kind, Exercise Exercise, string Reason)
{
    public bool IsEyeReset => Kind == BreakKind.EyeReset2020;
    public int DurationSeconds => Exercise.DurationSeconds;
}

/// <summary>Everything the prayer HUD needs to render one alert.</summary>
public sealed record PrayerHudModel(
    PrayerNotificationEvent Event,
    string PrayerName,
    string StartTimeText,
    string WindowText,
    string CountdownText,
    double WindowProgress,
    bool IsActionable);

/// <summary>Abstraction the app host uses to present windows; implemented by the window manager.</summary>
public interface IAppShell
{
    void ShowPopover();
    void HidePopover();
    void ShowDashboard(string route = "overview");
    void ShowOnboarding();
    void ShowBreakHud(BreakRequest request);
    void HideBreakHud();
    void ShowPrayerHud(PrayerHudModel model);
    void HidePrayerHud();
    void ShowOverlay(BreakRequest request);
    void HideOverlay();
    void ShowBalloon(string title, string message);
    void ApplyTheme(bool dark);
    bool IsPopoverVisible { get; }
}
