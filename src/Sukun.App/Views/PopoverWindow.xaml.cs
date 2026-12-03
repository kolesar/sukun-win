using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Animation;
using Sukun.App.Services;
using Sukun.App.ViewModels;

namespace Sukun.App.Views;

public partial class PopoverWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly WindowManager _manager;

    public PopoverWindow(MainViewModel viewModel, WindowManager manager)
    {
        InitializeComponent();
        Snooze15Button.Name = "Snooze15Button";
        AutomationProperties.SetAutomationId(Snooze15Button, "Snooze15Button");
        _viewModel = viewModel;
        _manager = manager;
        DataContext = viewModel;
        Deactivated += (_, _) => HidePopover();
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == System.Windows.Input.Key.Escape) HidePopover();
        };
    }

    public void HidePopover()
    {
        if (!Motion.Enabled)
        {
            Hide();
            Opacity = 1;
            _manager.NotifyPopoverHidden();
            return;
        }

        var fade = Motion.Fade(1, 0, 110);
        fade.Completed += (_, _) =>
        {
            Hide();
            Opacity = 1;
            _manager.NotifyPopoverHidden();
        };
        BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (Motion.Enabled)
        {
            Opacity = 0;
            BeginAnimation(OpacityProperty, Motion.Fade(0, 1, 140));
        }
        else
        {
            Opacity = 1;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => HidePopover();

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        HidePopover();
        _manager.ShowDashboard("general");
    }

    private void OnQuitClick(object sender, RoutedEventArgs e) => _manager.RequestExit();
}
