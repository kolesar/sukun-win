using System.Windows;
using System.Windows.Media.Animation;
using Sukun.Core.Prayer;

namespace Sukun.App.Views;

public partial class PrayerHudWindow : Window
{
    private readonly WindowManager _manager;

    public PrayerHudWindow(PrayerHudModel model, WindowManager manager)
    {
        InitializeComponent();
        _manager = manager;
        DataContext = new PrayerHudBinding(model);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Services.WindowEffects.MakeNonActivating(this);
    }

    public void ShowAnimated()
    {
        Opacity = 0;
        Show();
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    public void HideAnimated()
    {
        var animation = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(140));
        animation.Completed += (_, _) => Hide();
        BeginAnimation(OpacityProperty, animation);
    }

    private void OnMarkPrayedClick(object sender, RoutedEventArgs e) => _manager.MarkPendingPrayerPrayed();

    private void OnSnoozeClick(object sender, RoutedEventArgs e) => _manager.SnoozePrayer(15);

    private void OnDismissClick(object sender, RoutedEventArgs e) => _manager.DismissPrayerHud();
}

/// <summary>Flat binding surface for the prayer HUD.</summary>
public sealed class PrayerHudBinding
{
    public PrayerHudBinding(PrayerHudModel model)
    {
        Headline = model.Event.Headline;
        Detail = model.Event.Detail;
        WindowText = model.WindowText;
        CountdownText = model.CountdownText;
        WindowProgress = model.WindowProgress;
    }

    public string Headline { get; }
    public string Detail { get; }
    public string WindowText { get; }
    public string CountdownText { get; }
    public double WindowProgress { get; }
}
