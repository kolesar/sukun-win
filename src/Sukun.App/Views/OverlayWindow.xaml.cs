using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Sukun.App.Services;
using Sukun.App.ViewModels;

namespace Sukun.App.Views;

public partial class OverlayWindow : Window
{
    private readonly WindowManager _manager;
    private readonly OverlayViewModel _viewModel;

    public OverlayWindow(AppHost host, BreakRequest request, WindowManager manager)
    {
        InitializeComponent();
        _manager = manager;
        _viewModel = new OverlayViewModel(host, request);
        DataContext = _viewModel;

        _viewModel.Completed += (_, _) => _manager.CompleteBreak();
        _viewModel.Skipped += (_, _) => _manager.SkipBreak();

        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;

        PreviewKeyDown += OnPreviewKeyDown;
        Loaded += (_, _) =>
        {
            Activate();
            Focus();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (!Motion.Enabled)
        {
            Opacity = 1;
            return;
        }
        Opacity = 0;
        BeginAnimation(OpacityProperty, Motion.Fade(0, 1, 280));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                _viewModel.Skip();
                e.Handled = true;
                break;
            case Key.Space:
                _viewModel.TogglePause();
                e.Handled = true;
                break;
            case Key.D:
            case Key.Z:
                _viewModel.ToggleDhikr();
                e.Handled = true;
                break;
        }
    }

    public void CloseAnimated()
    {
        _viewModel.Dispose();
        if (!Motion.Enabled)
        {
            Close();
            return;
        }
        var animation = Motion.Fade(Opacity, 0, 220);
        animation.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, animation);
    }

    private void OnPauseClick(object sender, RoutedEventArgs e) => _viewModel.TogglePause();

    private void OnSkipClick(object sender, RoutedEventArgs e) => _viewModel.Skip();
}
