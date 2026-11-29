using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sukun.App.ViewModels;
using Sukun.Core;
using Sukun.Core.Localization;

namespace Sukun.App.Views.Pages;

public sealed class IcsSubscriptionView
{
    public string Name { get; init; } = string.Empty;
    public string Url { get; init; } = string.Empty;
}

public partial class CalendarsPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _timer;
    private bool _loading;
    private TextBlock? _micText;
    private TextBlock? _cameraText;
    private TextBlock? _focusText;
    private TextBlock? _screenText;
    private TextBlock? _teamsText;
    private TextBlock? _appText;
    private readonly List<(TextBlock Block, string Key)> _signalLabels = new();

    public CalendarsPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;

        (_micText, _) = AddSignal("calendars.signalMicrophone", "--");
        (_cameraText, _) = AddSignal("calendars.signalCamera", "--");
        (_focusText, _) = AddSignal("calendars.signalFocus", "--");
        (_screenText, _) = AddSignal("calendars.signalFullScreen", "--");
        (_teamsText, _) = AddSignal("calendars.signalTeams", "--");
        (_appText, _) = AddSignal("calendars.signalForeground", "--");

        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => RefreshSignals();
        Unloaded += (_, _) => _timer.Stop();
        Loaded += (_, _) => _timer.Start();

        Subscriptions = new ObservableCollection<IcsSubscriptionView>();
        SubscriptionList.ItemsSource = Subscriptions;
        LoadFromPreferences();
        LoadSubscriptions();
        Localizer.Instance.LanguageChanged += (_, _) =>
        {
            if (!IsLoaded) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                foreach (var (block, key) in _signalLabels) block.Text = Loc.T(key);
                RefreshSignals();
                LoadFromPreferences();
                LoadSubscriptions();
            }));
        };
    }

    public ObservableCollection<IcsSubscriptionView> Subscriptions { get; }

    public void OnNavigatedTo()
    {
        LoadFromPreferences();
        RefreshSignals();
        LoadSubscriptions();
    }

    private void LoadSubscriptions()
    {
        Subscriptions.Clear();
        foreach (var (name, url) in _host.Integrations?.Subscriptions ?? Array.Empty<(string, string)>())
        {
            Subscriptions.Add(new IcsSubscriptionView { Name = name, Url = url });
        }
    }

    private (TextBlock Value, StackPanel Panel) AddSignal(string labelKey, string initial)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 10) };
        var label = new TextBlock
        {
            Text = Loc.T(labelKey),
            FontSize = 10,
            Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextTertiary"),
        };
        _signalLabels.Add((label, labelKey));
        var value = new TextBlock
        {
            Text = initial,
            FontSize = 13,
            Margin = new Thickness(0, 3, 0, 0),
            Foreground = (System.Windows.Media.Brush)FindResource("Brush.TextPrimary"),
        };
        panel.Children.Add(label);
        panel.Children.Add(value);
        SignalGrid.Children.Add(panel);
        return (value, panel);
    }

    private void RefreshSignals()
    {
        var reading = _host.Sensors.LastReading;
        if (_micText is not null) _micText.Text = reading.MicrophoneActive ? Loc.T("calendars.valueLive") : Loc.T("calendars.valueIdle");
        if (_cameraText is not null) _cameraText.Text = reading.CameraActive ? Loc.T("calendars.valueLive") : Loc.T("calendars.valueIdle");
        if (_focusText is not null) _focusText.Text = reading.FocusModeActive ? Loc.T("calendars.valueOn") : Loc.T("calendars.valueOff");
        if (_screenText is not null) _screenText.Text = reading.FullScreenPresentation ? Loc.T("calendars.valuePresenting") : Loc.T("calendars.valueNo");
        if (_teamsText is not null) _teamsText.Text = reading.TeamsRunning ? Loc.T("calendars.valueRunning") : Loc.T("calendars.valueNotRunning");
        if (_appText is not null)
        {
            _appText.Text = reading.ForegroundApp is { Length: > 0 } app
                ? reading.FrontmostCategory.DisplayName()
                : Loc.T("calendars.valueUnknown");
        }
    }

    private void LoadFromPreferences()
    {
        _loading = true;
        try
        {
            var preferences = _host.Preferences;
            HardwareSwitch.IsChecked = preferences.DetectHardwareCalls;
            FocusSwitch.IsChecked = preferences.DetectFocusMode;
            FrontmostSwitch.IsChecked = preferences.UseFrontmostAppContext;
            GraphSwitch.IsChecked = preferences.UseMicrosoft365;
            ClientIdBox.Text = preferences.MsClientId;
            TenantBox.Text = preferences.MsTenantId;
            PreMeetingSwitch.IsChecked = preferences.ProactivePreMeetingBreaks;
            ConnectionStatus.Text = preferences.UseMicrosoft365
                ? Loc.T("calendars.configured")
                : Loc.T("calendars.notConnected");
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        Apply();
    }

    private void Apply()
    {
        var preferences = _host.Preferences;
        preferences.DetectHardwareCalls = HardwareSwitch.IsChecked == true;
        preferences.DetectFocusMode = FocusSwitch.IsChecked == true;
        preferences.UseFrontmostAppContext = FrontmostSwitch.IsChecked == true;
        preferences.UseMicrosoft365 = GraphSwitch.IsChecked == true;
        preferences.MsClientId = ClientIdBox.Text.Trim();
        preferences.MsTenantId = string.IsNullOrWhiteSpace(TenantBox.Text) ? "common" : TenantBox.Text.Trim();
        preferences.ProactivePreMeetingBreaks = PreMeetingSwitch.IsChecked == true;
        _host.ApplyPreferences(preferences);
    }

    private async void OnConnectClick(object sender, RoutedEventArgs e)
    {
        Apply();
        ConnectionStatus.Text = Loc.T("calendars.connecting");
        var connected = await _host.ConnectMicrosoftAsync();
        ConnectionStatus.Text = connected
            ? Loc.T("calendars.connected")
            : Loc.T("calendars.connectFailed");
    }

    private void OnAddIcsClick(object sender, RoutedEventArgs e)
    {
        var dialog = new IcsSubscriptionWindow { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        if (string.IsNullOrWhiteSpace(dialog.SubscriptionName) || string.IsNullOrWhiteSpace(dialog.SubscriptionUrl)) return;

        Subscriptions.Add(new IcsSubscriptionView
        {
            Name = dialog.SubscriptionName,
            Url = dialog.SubscriptionUrl,
        });
        _host.AddCalendarSubscription(dialog.SubscriptionName, dialog.SubscriptionUrl);
    }
}
