using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sukun.Core.Localization;
using Sukun.Core.Prayer;

namespace Sukun.App.Views;

/// <summary>One selectable prayer location, with the mutation it applies to prayer preferences.</summary>
public sealed class LocationOption
{
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string SourceLabel { get; init; } = string.Empty;
    public Action<PrayerPreferences> Apply { get; init; } = _ => { };
}

public partial class LocationSearchWindow : Window
{
    private readonly PrayerTimesService _service;
    private readonly CancellationTokenSource _cancellation = new();
    private List<LocationOption> _results = new();

    public LocationSearchWindow(PrayerTimesService service)
    {
        InitializeComponent();
        _service = service;
        Loaded += (_, _) => QueryBox.Focus();
        Closed += (_, _) => _cancellation.Cancel();
    }

    public Action<PrayerPreferences>? SelectedApply { get; private set; }
    public string? SelectedTitle { get; private set; }

    private void OnQueryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = SearchAsync();
        }
    }

    private void OnSearchClick(object sender, RoutedEventArgs e) => _ = SearchAsync();

    private async Task SearchAsync()
    {
        var query = QueryBox.Text.Trim();
        if (query.Length < 2)
        {
            StatusText.Text = Loc.T("dialogs.locationTooShort");
            return;
        }

        SearchButton.IsEnabled = false;
        StatusText.Text = Loc.T("dialogs.locationSearching");
        StatusText.Visibility = Visibility.Visible;
        ResultList.ItemsSource = null;
        _results = new List<LocationOption>();

        try
        {
            var baTask = _service.FetchVaktijaLocationsAsync(_cancellation.Token);
            var euTask = _service.FetchVaktijaEuLocationsAsync(_cancellation.Token);
            var cityTask = _service.SearchCitiesAsync(query, _cancellation.Token);
            await Task.WhenAll(baTask, euTask, cityTask);

            var euLocations = euTask.Result;
            foreach (var location in VaktijaBaProvider.SearchLocations(baTask.Result, query, limit: 12))
            {
                var euMatch = euLocations.FirstOrDefault(candidate =>
                    CitySearch.Normalize(candidate.Name) == CitySearch.Normalize(location.Name));
                _results.Add(new LocationOption
                {
                    Title = location.Name,
                    Subtitle = Loc.T("dialogs.locationVaktijaId", location.Id),
                    SourceLabel = Loc.T("dialogs.locationBiH"),
                    Apply = preferences =>
                    {
                        preferences.Source = PrayerScheduleSource.VaktijaBa;
                        preferences.VaktijaLocationId = location.Id;
                        preferences.VaktijaLocationName = location.Name;
                        preferences.TimeZoneIdentifier = "Europe/Sarajevo";
                        preferences.CityName = location.Name;
                        preferences.CountryName = "Bosnia and Herzegovina";
                        if (BiHLocationCatalog.TryGetCoordinates(location.Name, out var latitude, out var longitude))
                        {
                            preferences.Latitude = latitude;
                            preferences.Longitude = longitude;
                        }
                        else if (euMatch is not null)
                        {
                            preferences.Latitude = euMatch.Latitude;
                            preferences.Longitude = euMatch.Longitude;
                        }
                    },
                });
            }

            foreach (var location in VaktijaEuProvider.SearchLocations(euTask.Result, query, limit: 15))
            {
                _results.Add(new LocationOption
                {
                    Title = location.DisplayLabel,
                    Subtitle = $"{location.DisplayCountryName} · {location.Slug}",
                    SourceLabel = Loc.T("dialogs.locationEurope"),
                    Apply = preferences =>
                    {
                        preferences.Source = PrayerScheduleSource.VaktijaEu;
                        preferences.VaktijaEuLocationId = location.Id;
                        preferences.VaktijaEuLocationSlug = location.Slug;
                        preferences.VaktijaEuLocationName = location.Name;
                        preferences.VaktijaEuCountryCode = location.CountryCode;
                        preferences.Latitude = location.Latitude;
                        preferences.Longitude = location.Longitude;
                        preferences.CityName = location.Name;
                        preferences.CountryName = location.DisplayCountryName;
                        preferences.TimeZoneIdentifier =
                            PrayerPreferences.DefaultTimeZoneIdentifierForEuCountry(location.CountryCode);
                    },
                });
            }

            foreach (var city in cityTask.Result.Take(20))
            {
                _results.Add(new LocationOption
                {
                    Title = city.DisplayLabel,
                    Subtitle = $"{city.Latitude:0.0000}, {city.Longitude:0.0000}",
                    SourceLabel = Loc.T("dialogs.locationGlobal"),
                    Apply = preferences =>
                    {
                        preferences.Source = PrayerScheduleSource.AlAdhan;
                        preferences.CityName = city.Name;
                        preferences.CountryName = city.Country;
                        preferences.Latitude = city.Latitude;
                        preferences.Longitude = city.Longitude;
                        if (!string.IsNullOrWhiteSpace(city.TimeZoneIdentifier))
                        {
                            preferences.TimeZoneIdentifier = city.TimeZoneIdentifier!;
                        }
                    },
                });
            }

            ResultList.ItemsSource = _results;
            StatusText.Text = _results.Count == 0
                ? Loc.T("dialogs.locationNoMatch")
                : Loc.T("dialogs.locationResults", _results.Count);
            StatusText.Visibility = _results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = Loc.T("dialogs.locationCancelled");
        }
        catch (Exception ex)
        {
            StatusText.Text = Loc.T("dialogs.searchFailed", ex.Message);
        }
        finally
        {
            SearchButton.IsEnabled = true;
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = ResultList.SelectedItem as LocationOption;
        UseButton.IsEnabled = selected is not null;
        SelectedText.Text = selected is null ? string.Empty : Loc.T("dialogs.locationSelected", selected.Title);
    }

    private void OnUse(object sender, RoutedEventArgs e)
    {
        if (ResultList.SelectedItem is not LocationOption option) return;
        SelectedApply = option.Apply;
        SelectedTitle = option.Title;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
