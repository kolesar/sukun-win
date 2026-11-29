using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Sukun.App.Localization;
using Sukun.App.Services;
using Sukun.App.ViewModels;
using Sukun.Core;
using Sukun.Core.Localization;

namespace Sukun.App.Views.Pages;

public partial class GeneralPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private bool _uiReady;
    private bool _loading;
    private bool _hourItemsReady;

    public GeneralPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;

        for (var hour = 0; hour <= 24; hour++)
        {
            StartHourBox.Items.Add($"{hour:00}:00");
            EndHourBox.Items.Add($"{hour:00}:00");
        }
        _hourItemsReady = true;

        RefreshLocalizedOptions();

        DataPathText.Text = host.Store.DirectoryPath;
        LoadFromPreferences();
        _uiReady = true;
    }

    private void RefreshLocalizedOptions()
    {
        var themeIndex = ThemeBox.SelectedIndex;
        var coachIndex = CoachProviderBox.SelectedIndex;
        ThemeBox.Items.Clear();
        ThemeBox.Items.Add(Loc.T("general.followSystem"));
        ThemeBox.Items.Add(Loc.T("general.dark"));
        ThemeBox.Items.Add(Loc.T("general.light"));
        CoachProviderBox.Items.Clear();
        CoachProviderBox.Items.Add(Loc.T("general.providerAuto"));
        CoachProviderBox.Items.Add(Loc.T("general.providerOllama"));
        CoachProviderBox.Items.Add(Loc.T("general.providerFoundry"));
        CoachProviderBox.Items.Add(Loc.T("general.providerOpenAICompatible"));
        CoachProviderBox.Items.Add(Loc.T("general.providerOpenAI"));
        CoachProviderBox.Items.Add(Loc.T("general.providerDeterministic"));
        ThemeBox.SelectedIndex = themeIndex;
        CoachProviderBox.SelectedIndex = coachIndex;
    }

    public void OnNavigatedTo()
    {
        RefreshLocalizedOptions();
        LoadFromPreferences();
        _ = RefreshCoachStatusAsync();
    }

    private void LoadFromPreferences()
    {
        _loading = true;
        try
        {
            var preferences = _host.Preferences;
            EnabledSwitch.IsChecked = preferences.IsEnabled;
            WeekdaysSwitch.IsChecked = preferences.WeekdaysOnly;
            WorkHoursSwitch.IsChecked = preferences.RespectWorkHours;
            StartHourBox.SelectedIndex = Math.Clamp(preferences.StartHour, 0, 24);
            EndHourBox.SelectedIndex = Math.Clamp(preferences.EndHour, 0, 24);
            IntervalSlider.Value = preferences.MicroBreakIntervalMinutes;
            SittingCapSlider.Value = preferences.MaxContinuousSittingMinutes;
            EyeSwitch.IsChecked = preferences.EyeResetEnabled;
            EyeSlider.Value = preferences.EyeResetIntervalMinutes;
            NudgeFirstSwitch.IsChecked = preferences.NudgeBeforeFullScreen;
            EscalateSlider.Value = preferences.NudgeAutoEscalateSeconds;
            AutoEscalateSwitch.IsChecked = preferences.AutoEscalateToFullScreen;
            AutostartSwitch.IsChecked = AutostartService.IsEnabled();
            BuildLanguageList();
            LanguageNote.Text = Loc.T("about.languageNote", LocalizationService.Current.Label);
            CoachSwitch.IsChecked = preferences.UseOnDeviceCoach;
            CoachProviderBox.SelectedIndex = preferences.CoachProviderId switch
            {
                "auto" or "automatic" => 0,
                "ollama" => 1,
                "foundry" => 2,
                "openai-compatible" => 3,
                "openai" => 4,
                _ => 5,
            };
            CoachEndpointBox.Text = preferences.CoachEndpoint;
            CoachModelBox.Text = preferences.CoachModel;
            CoachKeyBox.Text = preferences.CoachApiKey;
            CoachNoteBox.Text = preferences.UserErgonomicNote;
            ThemeBox.SelectedIndex = preferences.AppTheme switch
            {
                "dark" => 1,
                "light" => 2,
                _ => 0,
            };
            UpdateLabels();
        }
        finally
        {
            _loading = false;
        }
    }

    private void UpdateLabels()
    {
        if (IntervalLabel is not null && IntervalSlider is not null)
        {
            IntervalLabel.Text = Loc.T("common.minutesValue", (int)IntervalSlider.Value);
        }
        if (SittingCapLabel is not null && SittingCapSlider is not null)
        {
            SittingCapLabel.Text = Loc.T("common.minutesValue", (int)SittingCapSlider.Value);
        }
        if (EyeLabel is not null && EyeSlider is not null)
        {
            EyeLabel.Text = Loc.T("common.minutesValue", (int)EyeSlider.Value);
        }
        if (EscalateLabel is not null && EscalateSlider is not null)
        {
            EscalateLabel.Text = Loc.T("common.secondsValue", (int)EscalateSlider.Value);
        }
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateLabels();
        if (!_uiReady || _loading) return;
        ApplyFromControls();
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _loading || !_hourItemsReady) return;
        ApplyFromControls();
    }

    private void ApplyFromControls()
    {
        var preferences = _host.Preferences;
        preferences.IsEnabled = EnabledSwitch.IsChecked == true;
        preferences.WeekdaysOnly = WeekdaysSwitch.IsChecked == true;
        preferences.RespectWorkHours = WorkHoursSwitch.IsChecked == true;
        if (StartHourBox.SelectedIndex >= 0) preferences.StartHour = StartHourBox.SelectedIndex;
        if (EndHourBox.SelectedIndex >= 0) preferences.EndHour = EndHourBox.SelectedIndex;
        preferences.MicroBreakIntervalMinutes = (int)IntervalSlider.Value;
        preferences.MaxContinuousSittingMinutes = (int)SittingCapSlider.Value;
        preferences.EyeResetEnabled = EyeSwitch.IsChecked == true;
        preferences.EyeResetIntervalMinutes = (int)EyeSlider.Value;
        preferences.NudgeBeforeFullScreen = NudgeFirstSwitch.IsChecked == true;
        preferences.NudgeAutoEscalateSeconds = (int)EscalateSlider.Value;
        preferences.AutoEscalateToFullScreen = AutoEscalateSwitch.IsChecked == true;

        preferences.UseOnDeviceCoach = CoachSwitch.IsChecked == true;
        preferences.CoachProviderId = CoachProviderBox.SelectedIndex switch
        {
            0 => "auto",
            1 => "ollama",
            2 => "foundry",
            3 => "openai-compatible",
            4 => "openai",
            _ => "deterministic",
        };
        if (CoachEndpointBox.Text.Trim().Length > 0) preferences.CoachEndpoint = CoachEndpointBox.Text.Trim();
        if (CoachModelBox.Text.Trim().Length > 0) preferences.CoachModel = CoachModelBox.Text.Trim();
        preferences.CoachApiKey = CoachKeyBox.Text.Trim();
        preferences.UserErgonomicNote = CoachNoteBox.Text.Trim();

        _host.ApplyPreferences(preferences);
    }

    private void OnCoachProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || _loading) return;
        (CoachEndpointBox.Text, CoachModelBox.Text) = CoachProviderBox.SelectedIndex switch
        {
            0 => (CoachEndpointBox.Text, CoachModelBox.Text),
            1 => ("http://127.0.0.1:11434/v1", "llama3.2"),
            2 => ("http://127.0.0.1:52495/v1", "phi-4-mini"),
            3 => ("http://127.0.0.1:8080/v1", "local-model"),
            4 => ("https://api.openai.com/v1", "gpt-4o-mini"),
            _ => (CoachEndpointBox.Text, CoachModelBox.Text),
        };
        _ = RefreshCoachStatusAsync();
        ApplyFromControls();
    }

    private async Task RefreshCoachStatusAsync()
    {
        if (CoachAiStatus is null) return;
        if (!_host.Preferences.UseOnDeviceCoach || _host.Preferences.CoachProviderId == "deterministic")
        {
            CoachAiStatus.Text = Loc.T("general.aiGuided");
            return;
        }

        CoachAiStatus.Text = Loc.T("general.aiChecking");
        try
        {
            var availability = await _host.Coach.GetAvailabilityAsync();
            CoachAiStatus.Text = availability.IsAvailable
                ? Loc.T("general.aiReady", availability.Label)
                : Loc.T("general.aiMissing");
        }
        catch
        {
            CoachAiStatus.Text = Loc.T("general.aiMissing");
        }
    }

    private async void OnDetectAiClick(object sender, RoutedEventArgs e)
    {
        DetectAiButton.IsEnabled = false;
        CoachAiStatus.Text = Loc.T("general.aiChecking");
        try
        {
            var result = await CoachEndpointDiscovery.DiscoverAsync(
                preferredEndpoint: CoachEndpointBox.Text.Trim());
            if (result is null)
            {
                CoachAiStatus.Text = Loc.T("general.aiMissing");
                return;
            }

            CoachProviderBox.SelectedIndex = 0;
            CoachEndpointBox.Text = result.Endpoint;
            CoachModelBox.Text = result.Model;
            ApplyFromControls();
            CoachAiStatus.Text = Loc.T("general.aiReady", $"{result.DisplayName} · {result.Model}");
        }
        finally
        {
            DetectAiButton.IsEnabled = true;
        }
    }
    private void OnAutostartChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _loading) return;
        AutostartService.SetEnabled(AutostartSwitch.IsChecked == true);
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ThemeBox.SelectedIndex < 0) return;
        var theme = ThemeBox.SelectedIndex switch
        {
            1 => "dark",
            2 => "light",
            _ => "system",
        };
        _host.SetTheme(theme);
    }
    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || _loading || LanguageBox.SelectedItem is not LanguageOption option) return;
        if (string.Equals(option.Code, _host.Preferences.AppLanguage, StringComparison.OrdinalIgnoreCase)) return;
        _host.SetLanguage(option.Code);
        _loading = true;
        BuildLanguageList();
        LanguageNote.Text = Loc.T("about.languageNote", LocalizationService.Current.Label);
        UpdateLabels();
        _loading = false;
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

    private sealed record LanguageOption(string Code, string Display);

    private void OnOpenDataClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{_host.Store.DirectoryPath}\"",
                UseShellExecute = true,
            });
        }
        catch
        {
            // Explorer may be unavailable in locked-down environments.
        }
    }

    private void OnReplayOnboardingClick(object sender, RoutedEventArgs e)
    {
        _host.Preferences.HasCompletedOnboarding = false;
        _host.Save();
        _host.Shell?.ShowOnboarding();
    }

    private void OnResetTodayClick(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(Window.GetWindow(this)!,
            Loc.T("general.resetConfirmBody"), Loc.T("general.resetConfirmTitle"),
            MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (result != MessageBoxResult.OK) return;

        var stats = new DailyErgonomicStats(DateKey.For(DateTime.Now));
        _host.Engine.RestoreStats(stats);
        _host.Engine.ResetTimers();
        _host.Save();
        _host.NotifyStateChanged();
    }

    private void OnDeleteHistoryClick(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show(Window.GetWindow(this)!,
            Loc.T("general.deleteConfirmBody"), Loc.T("general.deleteConfirmTitle"),
            MessageBoxButton.OKCancel, MessageBoxWarning());
        if (result != MessageBoxResult.OK) return;

        _host.History.RecordsByDateKey.Clear();
        var stats = new DailyErgonomicStats(DateKey.For(DateTime.Now));
        _host.Engine.RestoreStats(stats);
        _host.Engine.AdaptationProfile.HourlyStats.Clear();
        _host.Engine.AdaptationProfile.ExerciseAffinity.Clear();
        _host.Engine.AdaptationProfile.RegionAffinity.Clear();
        _host.Engine.AdaptationProfile.ContextualPacingBandit.Clear();
        _host.Engine.AdaptationProfile.ContextualRegionBandit.Clear();
        _host.Save();
        _host.NotifyStateChanged();
    }

    private static MessageBoxImage MessageBoxWarning() => MessageBoxImage.Warning;
}
