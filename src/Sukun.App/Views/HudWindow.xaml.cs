using System.Windows;
using System.Windows.Media.Animation;
using Sukun.App.Services;
using Sukun.App.ViewModels;

namespace Sukun.App.Views;

public partial class HudWindow : Window
{
    private readonly WindowManager _manager;

    public HudWindow(HudViewModel viewModel, WindowManager manager)
    {
        InitializeComponent();
        _manager = manager;
        DataContext = viewModel;
        Frame.ExpandedChanged += (_, _) => ApplyWidth();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Sukun.App.Services.WindowEffects.MakeNonActivating(this);
    }

    public void ShowAnimated()
    {
        if (!Motion.Enabled)
        {
            Opacity = 1;
            Show();
            return;
        }

        Opacity = 0;
        Show();
        BeginAnimation(OpacityProperty, Motion.Fade(0, 1, 220));

        // A Window does not support RenderTransform; animate the content root instead.
        if (Content is FrameworkElement root)
        {
            var transform = new System.Windows.Media.TranslateTransform(0, 10);
            root.RenderTransform = transform;
            transform.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, Motion.Slide(10, 0, 240));
        }
    }

    public void HideAnimated()
    {
        if (!Motion.Enabled)
        {
            Hide();
            return;
        }

        var animation = Motion.Fade(Opacity, 0, 150);
        animation.Completed += (_, _) => Hide();
        BeginAnimation(OpacityProperty, animation);
    }

    private void OnStartClick(object sender, RoutedEventArgs e) => _manager.StartPendingBreak();

    private void OnSnooze5Click(object sender, RoutedEventArgs e) => _manager.SnoozeBreak(5);

    private void OnSkipClick(object sender, RoutedEventArgs e) => _manager.SkipPendingBreak();

    private void OnCollapseClick(object sender, RoutedEventArgs e) => Frame.Collapse();

    private void OnDismissClick(object sender, RoutedEventArgs e) => _manager.DismissBreakHud();

    private void ApplyWidth()
    {
        Width = Frame.IsExpanded ? 430 : 100;
        UpdateLayout();
        _manager.RepositionBreakHud();
    }

    private void OnSwapClick(object sender, RoutedEventArgs e) => _manager.SwapExercise();
}
