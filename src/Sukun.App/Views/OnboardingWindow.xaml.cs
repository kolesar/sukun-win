using System.Windows;
using System.Windows.Controls;
using Sukun.Core;
using Sukun.Core.Localization;
using Sukun.Core.Prayer;

namespace Sukun.App.Views;

public partial class OnboardingWindow : Window
{
    private readonly AppHost _host;
    private readonly WindowManager _manager;
    private int _step;
    private bool _loading;

    public OnboardingWindow(AppHost host, WindowManager manager)
    {
        InitializeComponent();
        _host = host;
        _manager = manager;

        for (var hour = 0; hour <= 24; hour++)
        {
            StartBox.Items.Add($"{hour:00}:00");
            EndBox.Items.Add($"{hour:00}:00");
        }
        StartBox.SelectedIndex = 8;
        EndBox.SelectedIndex = 18;
        IntervalSlider.Value = 30;
        CapSlider.Value = 120;

        foreach (var source in Enum.GetValues<PrayerScheduleSource>()) ProviderBox.Items.Add(source.DisplayName());
        ProviderBox.SelectedIndex = 0;
        PrayerSwitch.IsChecked = false;
        _loading = true;
        BuildLanguageList();
        _loading = false;
        UpdateLabels();
        ShowStep(0);
    }

    private void BuildLanguageList()
    {
        var options = new List<LanguageOption> { new("system", Loc.T("common.system")) };
        options.AddRange(AppLanguages.All.Select(language => new LanguageOption(language.Code, language.Label)));
        var current = _host.Preferences.AppLanguage;
        LanguageBox.ItemsSource = options;
        LanguageBox.DisplayMemberPath = nameof(LanguageOption.Display);
        LanguageBox.SelectedItem = options.FirstOrDefault(o => o.Code == current) ?? options[0];
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageBox.SelectedItem is not LanguageOption option) return;
        if (string.Equals(option.Code, _host.Preferences.AppLanguage, StringComparison.OrdinalIgnoreCase)) return;
        _host.SetLanguage(option.Code);
        _loading = true;
        BuildLanguageList();
        _loading = false;
        var providerIndex = ProviderBox.SelectedIndex;
        ProviderBox.Items.Clear();
        foreach (var source in Enum.GetValues<PrayerScheduleSource>()) ProviderBox.Items.Add(source.DisplayName());
        ProviderBox.SelectedIndex = providerIndex;
        UpdateLabels();
        ShowStep(_step);
    }

    private sealed record LanguageOption(string Code, string Display);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Match the immersive title bar to the app theme instead of the system light chrome.
        Services.WindowEffects.ApplyDarkTitleBar(this, ThemeService.IsDark);
    }

    private void ShowStep(int step)
    {
        _step = Math.Clamp(step, 0, 2);
        StepOne.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        StepTwo.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepThree.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;

        var accent = (System.Windows.Media.Brush)FindResource("Brush.Accent");
        var border = (System.Windows.Media.Brush)FindResource("Brush.Border");
        DotOne.Fill = _step == 0 ? accent : border;
        DotTwo.Fill = _step == 1 ? accent : border;
        DotThree.Fill = _step == 2 ? accent : border;

        BackButton.Visibility = _step == 0 ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Content = Loc.T(_step == 2 ? "onboarding.start" : "common.continue");
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step < 2)
        {
            ShowStep(_step + 1);
            return;
        }

        var preferences = _host.Preferences;
        preferences.MicroBreakIntervalMinutes = (int)IntervalSlider.Value;
        preferences.MaxContinuousSittingMinutes = (int)CapSlider.Value;
        preferences.StartHour = Math.Max(0, StartBox.SelectedIndex);
        preferences.EndHour = Math.Max(1, EndBox.SelectedIndex);
        preferences.RespectWorkHours = true;
        preferences.WeekdaysOnly = true;
        preferences.EyeResetEnabled = true;

        var prayer = preferences.Prayer;
        prayer.IsEnabled = PrayerSwitch.IsChecked == true;
        prayer.Source = Enum.GetValues<PrayerScheduleSource>()[
            Math.Clamp(ProviderBox.SelectedIndex, 0, Enum.GetValues<PrayerScheduleSource>().Length - 1)];
        var city = CityBox.Text.Trim();
        if (city.Length > 0)
        {
            switch (prayer.Source)
            {
                case PrayerScheduleSource.VaktijaBa:
                    prayer.VaktijaLocationName = city;
                    break;
                case PrayerScheduleSource.VaktijaEu:
                    prayer.VaktijaEuLocationName = city;
                    break;
                default:
                    prayer.CityName = city;
                    break;
            }
        }

        _manager.CompleteOnboarding(startEnabled: true);
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => ShowStep(_step - 1);

    private void OnIntervalChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateLabels();

    private void OnCapChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateLabels();

    private void OnProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CityBox is null) return;
        CityBox.Text = ProviderBox.SelectedIndex switch
        {
            0 => "Sarajevo",
            1 => "Wien",
            _ => "Sarajevo",
        };
    }

    private void UpdateLabels()
    {
        if (IntervalLabel is not null) IntervalLabel.Text = Loc.T("common.minutesValue", (int)IntervalSlider.Value);
        if (CapLabel is not null) CapLabel.Text = Loc.T("common.minutesValue", (int)CapSlider.Value);
    }
}
