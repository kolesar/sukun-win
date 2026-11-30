using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sukun.App.ViewModels;
using Sukun.Core;
using Sukun.Core.Localization;
using Sukun.Core.Prayer;

namespace Sukun.App.Views.Pages;

public partial class PrayerPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private bool _uiReady;
    private bool _loading;
    private bool _locationRefreshInProgress;
    private IReadOnlyList<PrayerRuleMode> _customModes = Array.Empty<PrayerRuleMode>();

    public PrayerPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;

        RefreshLocalizedOptions();
        _uiReady = true;
        LoadFromPreferences();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => _host.StateChanged += OnHostStateChanged;

    private void OnUnloaded(object sender, RoutedEventArgs e) => _host.StateChanged -= OnHostStateChanged;

    private void OnHostStateChanged()
    {
        if (!IsLoaded || _locationRefreshInProgress) return;
        Dispatcher.BeginInvoke(new Action(RefreshPrayerSurface));
    }

    private void RefreshPrayerSurface()
    {
        _viewModel.RefreshPrayerRows();
        PrayerList.ItemsSource = _viewModel.PrayerRows;
        StatusText.Text = _host.PrayerToday is null
            ? Loc.T("common.noScheduleCached")
            : Loc.T("common.cachedFor", _host.PrayerToday.LocationLabel);
    }

    private void RefreshLocalizedOptions()
    {
        var wasLoading = _loading;
        _loading = true;
        try
        {
        var sourceIndex = SourceBox.SelectedIndex;
        var customPrayerIndex = CustomPrayerBox.SelectedIndex;
        var methodIndex = MethodBox.SelectedIndex;
        var schoolIndex = AsrBox.SelectedIndex;
        var ruleIndex = HighLatBox.SelectedIndex;
        var modeIndex = DhikrRotationBox.SelectedIndex;

        SourceBox.Items.Clear();
        MethodBox.Items.Clear();
        AsrBox.Items.Clear();
        HighLatBox.Items.Clear();
        DhikrRotationBox.Items.Clear();
        foreach (var source in Enum.GetValues<PrayerScheduleSource>()) SourceBox.Items.Add(source.DisplayName());
        CustomPrayerBox.Items.Clear();
        foreach (var prayer in PrayerNameInfo.Obligatory) CustomPrayerBox.Items.Add(prayer.DisplayName());
        CustomPrayerBox.SelectedIndex = customPrayerIndex >= 0
            ? Math.Min(customPrayerIndex, CustomPrayerBox.Items.Count - 1)
            : Math.Max(0, PrayerNameInfo.Obligatory.ToList().IndexOf(PrayerName.Dhuhr));
        foreach (var method in Enum.GetValues<PrayerCalculationMethod>()) MethodBox.Items.Add(method.DisplayName());
        foreach (var school in Enum.GetValues<AsrJuristicSchool>()) AsrBox.Items.Add(school.DisplayName());
        foreach (var rule in Enum.GetValues<HighLatitudeRule>()) HighLatBox.Items.Add(rule.DisplayName());
        foreach (var mode in Enum.GetValues<DhikrRotationMode>()) DhikrRotationBox.Items.Add(mode.DisplayName());

        SourceBox.SelectedIndex = sourceIndex;
        MethodBox.SelectedIndex = methodIndex;
        AsrBox.SelectedIndex = schoolIndex;
        HighLatBox.SelectedIndex = ruleIndex;
        DhikrRotationBox.SelectedIndex = modeIndex;
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    public void OnNavigatedTo()
    {
        RefreshLocalizedOptions();
        LoadFromPreferences();
        RefreshPrayerSurface();
        if (_host.PrayerToday is null) _ = _host.RefreshPrayerAsync(force: true);
    }

    private void LoadFromPreferences()
    {
        _loading = true;
        try
        {
            var preferences = _host.Preferences.Prayer;
            PrayerSwitch.IsChecked = preferences.IsEnabled;
            SourceBox.SelectedIndex = Array.IndexOf(Enum.GetValues<PrayerScheduleSource>(), preferences.Source);
            LocationNameBox.Text = preferences.ActiveLocationLabel;
            LocationIdBox.Text = preferences.Source switch
            {
                PrayerScheduleSource.VaktijaBa => preferences.VaktijaLocationId.ToString(CultureInfo.InvariantCulture),
                PrayerScheduleSource.VaktijaEu => preferences.VaktijaEuLocationId.ToString(CultureInfo.InvariantCulture),
                _ => string.Empty,
            };
            LatitudeBox.Text = preferences.Latitude.ToString("0.0000", CultureInfo.InvariantCulture);
            LongitudeBox.Text = preferences.Longitude.ToString("0.0000", CultureInfo.InvariantCulture);
            TimeZoneBox.Text = preferences.TimeZoneIdentifier;
            MethodBox.SelectedIndex = Array.IndexOf(Enum.GetValues<PrayerCalculationMethod>(), preferences.CalculationMethod);
            AsrBox.SelectedIndex = Array.IndexOf(Enum.GetValues<AsrJuristicSchool>(), preferences.AsrSchool);
            HighLatBox.SelectedIndex = Array.IndexOf(Enum.GetValues<HighLatitudeRule>(), preferences.HighLatitudeRule);
            PreReminderSlider.Value = preferences.PrePrayerReminderMinutes;
            UrgentSlider.Value = preferences.UrgentWindowEndingMinutes;
            DeferSlider.Value = preferences.DeferStretchMinutesBeforePrayer;
            AdaptiveSwitch.IsChecked = preferences.SmartAdaptiveNotifications;
            ChimeSwitch.IsChecked = preferences.PlayPrayerChime;
            DhikrSwitch.IsChecked = preferences.ShowDhikrInStretchOverlay;
            DhikrRotationBox.SelectedIndex = Array.IndexOf(Enum.GetValues<DhikrRotationMode>(), preferences.DhikrRotationMode);
            UpdateLabels();
            PrayerList.ItemsSource = _viewModel.PrayerRows;
            _viewModel.RefreshPrayerRows();
            LoadCustomRuleControls();
        }
        finally
        {
            _loading = false;
        }
    }

    private PrayerName SelectedCustomPrayer => PrayerNameInfo.Obligatory[
        Math.Clamp(CustomPrayerBox.SelectedIndex, 0, PrayerNameInfo.Obligatory.Count - 1)];

    private PrayerRuleMode SelectedCustomMode => _customModes.Count == 0
        ? PrayerRuleMode.Standard
        : _customModes[Math.Clamp(CustomModeBox.SelectedIndex, 0, _customModes.Count - 1)];

    private void LoadCustomRuleControls()
    {
        var wasLoading = _loading;
        _loading = true;
        try
        {
            var prayer = SelectedCustomPrayer;
            var rule = _host.Preferences.Prayer.CustomRule(prayer);
            _customModes = Enum.GetValues<PrayerRuleMode>()
                .Where(mode => prayer == PrayerName.Fajr || mode != PrayerRuleMode.BeforeSunrise)
                .ToList();
            CustomModeBox.Items.Clear();
            foreach (var mode in _customModes) CustomModeBox.Items.Add(mode.DisplayName());
            CustomModeBox.SelectedIndex = Math.Max(0, _customModes.ToList().IndexOf(rule.Mode));
            SummerTimeBox.Text = $"{rule.SummerHour:00}:{rule.SummerMinute:00}";
            WinterTimeBox.Text = $"{rule.WinterHour:00}:{rule.WinterMinute:00}";
            BeforeSunriseBox.Text = rule.MinutesBeforeSunrise.ToString(CultureInfo.InvariantCulture);
            OffsetBox.Text = rule.OffsetMinutes.ToString("+0;-0;0", CultureInfo.InvariantCulture);
            ClampSwitch.IsChecked = rule.ClampToEarliestValid;
            CustomError.Text = string.Empty;
            UpdateCustomPanels();
        }
        finally
        {
            _loading = wasLoading;
        }
    }

    private void UpdateCustomPanels()
    {
        var mode = SelectedCustomMode;
        SeasonalPanel.Visibility = mode == PrayerRuleMode.SeasonalFixed ? Visibility.Visible : Visibility.Collapsed;
        WinterHintText.Visibility = SeasonalPanel.Visibility;
        BeforeSunrisePanel.Visibility = mode == PrayerRuleMode.BeforeSunrise ? Visibility.Visible : Visibility.Collapsed;
        OffsetPanel.Visibility = mode == PrayerRuleMode.OffsetMinutes ? Visibility.Visible : Visibility.Collapsed;
        ClampPanel.Visibility = mode == PrayerRuleMode.Standard ? Visibility.Collapsed : Visibility.Visible;
        ClampSwitch.IsEnabled = mode != PrayerRuleMode.Standard;
        UpdateCustomSummary();
    }

    private void UpdateCustomSummary()
    {
        var rule = _host.Preferences.Prayer.CustomRule(SelectedCustomPrayer);
        var isDst = _host.Preferences.Prayer.EffectiveTimeZone.IsDaylightSavingTime(DateTimeOffset.Now);
        CustomSummary.Text = Loc.T("prayerPage.customActive", rule.ShortSummary(isDst));
    }

    private void OnCustomPrayerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || _loading || CustomPrayerBox.SelectedIndex < 0) return;
        LoadCustomRuleControls();
    }

    private void OnCustomModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || _loading) return;
        var prayer = SelectedCustomPrayer;
        var mode = SelectedCustomMode;
        if (mode == PrayerRuleMode.SeasonalFixed && prayer == PrayerName.Dhuhr
            && _host.Preferences.Prayer.CustomRule(prayer).Mode == PrayerRuleMode.Standard)
        {
            SummerTimeBox.Text = "13:30";
            WinterTimeBox.Text = "12:30";
        }
        else if (mode == PrayerRuleMode.BeforeSunrise && prayer == PrayerName.Fajr)
        {
            BeforeSunriseBox.Text = "30";
        }
        UpdateCustomPanels();
    }

    private void OnCustomTimeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        ApplyCustomRule();
        e.Handled = true;
    }

    private void OnCustomTimeLostFocus(object sender, RoutedEventArgs e) => ValidateCustomTimeBox(sender as TextBox);
    private void OnCustomMinutesLostFocus(object sender, RoutedEventArgs e) => ValidateCustomTimeBox(sender as TextBox);
    private void OnCustomOffsetLostFocus(object sender, RoutedEventArgs e) => ValidateCustomTimeBox(sender as TextBox);

    private void ValidateCustomTimeBox(TextBox? box)
    {
        if (box is null || string.IsNullOrWhiteSpace(box.Text)) return;
        var valid = box == OffsetBox
            ? int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var offset) && offset is >= -90 and <= 90
            : box == BeforeSunriseBox
                ? int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes) && minutes is >= 5 and <= 120
                : TryParseClock(box.Text, out _, out _);
        box.BorderBrush = valid ? null : (System.Windows.Media.Brush)FindResource("Brush.Danger");
    }

    private void OnCustomToggleChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _loading) return;
        UpdateCustomSummary();
    }

    private void OnApplyCustomRule(object sender, RoutedEventArgs e) => ApplyCustomRule();

    private void ApplyCustomRule()
    {
        if (!_uiReady || _loading) return;
        var prayer = SelectedCustomPrayer;
        var mode = SelectedCustomMode;
        var rule = _host.Preferences.Prayer.CustomRule(prayer).Clone();
        rule.Mode = mode;
        rule.ClampToEarliestValid = ClampSwitch.IsChecked == true;

        if (mode == PrayerRuleMode.SeasonalFixed)
        {
            if (!TryParseClock(SummerTimeBox.Text, out var summerHour, out var summerMinute)
                || !TryParseClock(WinterTimeBox.Text, out var winterHour, out var winterMinute))
            {
                CustomError.Text = Loc.T("prayerPage.customInvalidTime");
                return;
            }
            rule.SummerHour = summerHour;
            rule.SummerMinute = summerMinute;
            rule.WinterHour = winterHour;
            rule.WinterMinute = winterMinute;
        }
        else if (mode == PrayerRuleMode.BeforeSunrise)
        {
            if (!int.TryParse(BeforeSunriseBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes)
                || minutes is < 5 or > 120)
            {
                CustomError.Text = Loc.T("prayerPage.customInvalidMinutes");
                return;
            }
            rule.MinutesBeforeSunrise = minutes;
        }
        else if (mode == PrayerRuleMode.OffsetMinutes)
        {
            if (!int.TryParse(OffsetBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var offset)
                || offset is < -90 or > 90)
            {
                CustomError.Text = Loc.T("prayerPage.customInvalidOffset");
                return;
            }
            rule.OffsetMinutes = offset;
        }

        rule.Normalize();
        var preferences = _host.Preferences;
        preferences.Prayer.SetCustomRule(prayer, rule);
        _host.ApplyPreferences(preferences);
        LoadFromPreferences();
        RefreshPrayerSurface();
        CustomError.Text = string.Empty;
    }

    private void OnApplyPresetClick(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _loading || sender is not Button button) return;
        var preset = string.Equals(button.Tag as string, "bosnianJamaat", StringComparison.Ordinal)
            ? PrayerCustomRulePreset.BosnianJamaat
            : PrayerCustomRulePreset.StandardOfficial;
        var preferences = _host.Preferences;
        preferences.Prayer.ApplyPreset(preset);
        _host.ApplyPreferences(preferences);
        LoadFromPreferences();
        RefreshPrayerSurface();
    }

    private static bool TryParseClock(string? text, out int hour, out int minute)
    {
        hour = 0;
        minute = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Trim().Replace('.', ':').Replace('，', ':').Split(':');
        if (parts.Length != 2) return false;
        return int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hour)
               && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out minute)
               && hour is >= 0 and <= 23
               && minute is >= 0 and <= 59;
    }
    private void UpdateLabels()
    {
        if (PreReminderLabel is not null && PreReminderSlider is not null)
        {
            PreReminderLabel.Text = Loc.T("common.minutesValue", (int)PreReminderSlider.Value);
        }
        if (UrgentLabel is not null && UrgentSlider is not null)
        {
            UrgentLabel.Text = Loc.T("common.minutesValue", (int)UrgentSlider.Value);
        }
        if (DeferLabel is not null && DeferSlider is not null)
        {
            DeferLabel.Text = Loc.T("common.minutesValue", (int)DeferSlider.Value);
        }
    }

    private void OnComboChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_uiReady || _loading) return;
        var preferences = _host.Preferences;
        preferences.Prayer.IsEnabled = PrayerSwitch.IsChecked == true;
        preferences.Prayer.Source = Enum.GetValues<PrayerScheduleSource>()[
            Math.Clamp(SourceBox.SelectedIndex, 0, Enum.GetValues<PrayerScheduleSource>().Length - 1)];
        Apply(preferences);
        LoadFromPreferences();
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e)
    {
        if (!_uiReady || _loading) return;
        var preferences = _host.Preferences;
        Apply(preferences);
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateLabels();
        if (!_uiReady || _loading || PreReminderSlider is null || UrgentSlider is null || DeferSlider is null) return;
        var preferences = _host.Preferences;
        preferences.Prayer.PrePrayerReminderMinutes = (int)PreReminderSlider.Value;
        preferences.Prayer.UrgentWindowEndingMinutes = (int)UrgentSlider.Value;
        preferences.Prayer.DeferStretchMinutesBeforePrayer = (int)DeferSlider.Value;
        _host.ApplyPreferences(preferences);
    }

    private void Apply(ErgonomicPreferences preferences)
    {
        var prayer = preferences.Prayer;
        prayer.IsEnabled = PrayerSwitch.IsChecked == true;
        prayer.Source = Enum.GetValues<PrayerScheduleSource>()[
            Math.Clamp(SourceBox.SelectedIndex, 0, Enum.GetValues<PrayerScheduleSource>().Length - 1)];

        var locationName = LocationNameBox.Text.Trim();
        switch (prayer.Source)
        {
            case PrayerScheduleSource.VaktijaBa:
                if (locationName.Length > 0) prayer.VaktijaLocationName = locationName;
                if (int.TryParse(LocationIdBox.Text.Trim(), out var id)) prayer.VaktijaLocationId = id;
                break;
            case PrayerScheduleSource.VaktijaEu:
                if (locationName.Length > 0) prayer.VaktijaEuLocationName = locationName;
                if (int.TryParse(LocationIdBox.Text.Trim(), out var euId)) prayer.VaktijaEuLocationId = euId;
                break;
            default:
                if (locationName.Length > 0) prayer.CityName = locationName;
                if (double.TryParse(LatitudeBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lat))
                    prayer.Latitude = lat;
                if (double.TryParse(LongitudeBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var lon))
                    prayer.Longitude = lon;
                if (TimeZoneBox.Text.Trim().Length > 0) prayer.TimeZoneIdentifier = TimeZoneBox.Text.Trim();
                break;
        }

        prayer.CalculationMethod = Enum.GetValues<PrayerCalculationMethod>()[
            Math.Clamp(MethodBox.SelectedIndex, 0, Enum.GetValues<PrayerCalculationMethod>().Length - 1)];
        prayer.AsrSchool = Enum.GetValues<AsrJuristicSchool>()[
            Math.Clamp(AsrBox.SelectedIndex, 0, Enum.GetValues<AsrJuristicSchool>().Length - 1)];
        prayer.HighLatitudeRule = Enum.GetValues<HighLatitudeRule>()[
            Math.Clamp(HighLatBox.SelectedIndex, 0, Enum.GetValues<HighLatitudeRule>().Length - 1)];
        prayer.PrePrayerReminderMinutes = (int)PreReminderSlider.Value;
        prayer.UrgentWindowEndingMinutes = (int)UrgentSlider.Value;
        prayer.DeferStretchMinutesBeforePrayer = (int)DeferSlider.Value;
        prayer.SmartAdaptiveNotifications = AdaptiveSwitch.IsChecked == true;
        prayer.PlayPrayerChime = ChimeSwitch.IsChecked == true;
        prayer.ShowDhikrInStretchOverlay = DhikrSwitch.IsChecked == true;
        prayer.DhikrRotationMode = Enum.GetValues<DhikrRotationMode>()[
            Math.Clamp(DhikrRotationBox.SelectedIndex, 0, Enum.GetValues<DhikrRotationMode>().Length - 1)];

        _host.ApplyPreferences(preferences);
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        StatusText.Text = Loc.T("common.fetching");
        await _host.RefreshPrayerAsync(force: true);
        StatusText.Text = _host.PrayerToday is null
            ? Loc.T("common.fetchFailed")
            : Loc.T("common.updatedFor", _host.PrayerToday.LocationLabel);
        _viewModel.RefreshPrayerRows();
    }

    private async void OnFindLocationClick(object sender, RoutedEventArgs e)
    {
        var service = _host.PrayerService;
        if (service is null)
        {
            StatusText.Text = Loc.T("common.locationSearchUnavailable");
            return;
        }

        var dialog = new LocationSearchWindow(service) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true || dialog.SelectedApply is null) return;

        var selectedTitle = dialog.SelectedTitle ?? string.Empty;
        var preferences = _host.Preferences;
        _locationRefreshInProgress = true;
        try
        {
            dialog.SelectedApply(preferences.Prayer);
            _host.ApplyPreferences(preferences, refreshPrayer: false);
            LoadFromPreferences();
            StatusText.Text = Loc.T("common.locationSet", selectedTitle);

            await _host.RefreshPrayerAsync(force: true);
            _viewModel.Refresh();
            _viewModel.RefreshPrayerRows();
            PrayerList.ItemsSource = _viewModel.PrayerRows;
            StatusText.Text = _host.PrayerToday is null
                ? Loc.T("common.fetchFailed")
                : Loc.T("common.locationSet", selectedTitle);
        }
        catch (Exception exception)
        {
            StatusText.Text = Loc.T("dialogs.searchFailed", exception.Message);
        }
        finally
        {
            _locationRefreshInProgress = false;
        }
    }
}
