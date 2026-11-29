using System.Windows;
using System.Windows.Controls;
using Sukun.App.ViewModels;
using Sukun.Core;
using Sukun.Core.Localization;
using Sukun.Core.Audio;

namespace Sukun.App.Views.Pages;

public partial class SoundPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private bool _uiReady;
    private bool _loading;

    public SoundPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;

        RefreshLocalizedOptions();
        LoadFromPreferences();
        _uiReady = true;
    }

    private void RefreshLocalizedOptions()
    {
        var themeIndex = ThemeBox.SelectedIndex;
        var cadenceIndex = CadenceBox.SelectedIndex;
        ThemeBox.Items.Clear();
        CadenceBox.Items.Clear();
        foreach (var theme in Enum.GetValues<SoundTheme>()) ThemeBox.Items.Add(theme.DisplayName());
        foreach (var cadence in Enum.GetValues<BreathCadence>()) CadenceBox.Items.Add(cadence.DisplayName());
        ThemeBox.SelectedIndex = themeIndex;
        CadenceBox.SelectedIndex = cadenceIndex;
    }

    public void OnNavigatedTo()
    {
        RefreshLocalizedOptions();
        LoadFromPreferences();
    }

    private void LoadFromPreferences()
    {
        _loading = true;
        try
        {
            var preferences = _host.Preferences;
            SoundSwitch.IsChecked = preferences.SoundEnabled;
            ThemeBox.SelectedIndex = Array.IndexOf(Enum.GetValues<SoundTheme>(), preferences.SoundTheme);
            VolumeSlider.Value = preferences.SoundVolume;
            VolumeLabel.Text = preferences.SoundVolume.ToString("P0", Loc.Culture);
            MuteSwitch.IsChecked = preferences.MuteSoundsInCallsOrFocus;
            CadenceBox.SelectedIndex = Array.IndexOf(Enum.GetValues<BreathCadence>(), preferences.BreathCadence);
            CalmSwitch.IsChecked = preferences.CalmTimerMode;
            VoiceSwitch.IsChecked = preferences.VoiceCoachEnabled;
            AdaptSwitch.IsChecked = preferences.AdaptToBehavior;
            AdaptSummary.Text = _host.Engine.AdaptationProfile.InsightSummary()
                                ?? Loc.T("sound.adaptEmpty");
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _loading) return;
        Apply();
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (VolumeLabel is not null) VolumeLabel.Text = VolumeSlider.Value.ToString("P0", Loc.Culture);
        if (!_uiReady || _loading) return;
        Apply();
    }

    private void Apply()
    {
        var preferences = _host.Preferences;
        preferences.SoundEnabled = SoundSwitch.IsChecked == true;
        preferences.SoundTheme = Enum.GetValues<SoundTheme>()[
            Math.Clamp(ThemeBox.SelectedIndex, 0, Enum.GetValues<SoundTheme>().Length - 1)];
        preferences.SoundVolume = VolumeSlider.Value;
        preferences.MuteSoundsInCallsOrFocus = MuteSwitch.IsChecked == true;
        preferences.BreathCadence = Enum.GetValues<BreathCadence>()[
            Math.Clamp(CadenceBox.SelectedIndex, 0, Enum.GetValues<BreathCadence>().Length - 1)];
        preferences.CalmTimerMode = CalmSwitch.IsChecked == true;
        preferences.VoiceCoachEnabled = VoiceSwitch.IsChecked == true;
        preferences.AdaptToBehavior = AdaptSwitch.IsChecked == true;
        _host.ApplyPreferences(preferences);
    }

    private void OnPreviewClick(object sender, RoutedEventArgs e)
    {
        Apply();
        _host.Sound.Play(SoundCueKind.StretchStart, _host.Preferences, false, ignoreCallFocusSuppression: true);
    }

    private void OnPreviewStretchHudClick(object sender, RoutedEventArgs e) =>
        _host.PreviewBreakHud(BreakKind.MicroStretch);

    private void OnPreviewEyeHudClick(object sender, RoutedEventArgs e) =>
        _host.PreviewBreakHud(BreakKind.EyeReset2020);

    private void OnPreviewPrayerHudClick(object sender, RoutedEventArgs e) =>
        _host.PreviewPrayerHud();
}
