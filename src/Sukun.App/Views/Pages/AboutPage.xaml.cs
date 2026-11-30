using System.Windows;
using System.Windows.Controls;
using Sukun.App.Services;
using Sukun.App.ViewModels;
using Sukun.Core;
using Sukun.Core.Localization;
using Sukun.Core.Updates;

namespace Sukun.App.Views.Pages;

public partial class AboutPage : UserControl, IDashboardPage
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private UpdateCheckResult? _lastCheck;

    public AboutPage(AppHost host, MainViewModel viewModel)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;
        RefreshFacts();
        AutoUpdateSwitch.IsChecked = _host.Preferences.AutoCheckForUpdates;
        RefreshUpdateStatus();
    }

    private void RefreshUpdateStatus()
    {
        var current = _host.Updates.CurrentVersion;
        var available = _host.AvailableUpdate;
        if (available is null)
        {
            UpdateStatusText.Text = Loc.T("about.updateIdle", current.ToString());
            InstallUpdateButton.Visibility = Visibility.Collapsed;
            UpdateNotesText.Visibility = Visibility.Collapsed;
            return;
        }

        _lastCheck = UpdateCheckResult.Available(current, available);
        UpdateStatusText.Text = Loc.T("about.updateAvailable", available.DisplayVersion, current.ToString());
        InstallUpdateButton.Visibility = Visibility.Visible;
        UpdateNotesText.Text = Truncate(available.ReleaseNotes, 1200);
        UpdateNotesText.Visibility = string.IsNullOrWhiteSpace(UpdateNotesText.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateErrorText.Text = string.Empty;
        UpdateStatusText.Text = Loc.T("about.updateChecking");
        try
        {
            var result = await _host.CheckForUpdatesAsync();
            _lastCheck = result;
            if (result.Update is not null)
            {
                _lastCheck = result;
                RefreshUpdateStatus();
            }
            else
            {
                UpdateStatusText.Text = Loc.T("about.updateUpToDate", result.CurrentVersion.ToString());
                InstallUpdateButton.Visibility = Visibility.Collapsed;
                UpdateNotesText.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception exception)
        {
            UpdateErrorText.Text = Loc.T("about.updateFailed", exception.Message);
            UpdateStatusText.Text = Loc.T("about.updateIdle", _host.Updates.CurrentVersion.ToString());
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private async void OnInstallUpdateClick(object sender, RoutedEventArgs e)
    {
        var update = _lastCheck?.Update ?? _host.AvailableUpdate;
        if (update is null) return;

        InstallUpdateButton.IsEnabled = false;
        CheckUpdatesButton.IsEnabled = false;
        UpdateErrorText.Text = string.Empty;
        var progress = new Progress<double>(value =>
        {
            UpdateStatusText.Text = Loc.T("about.updateDownloading", (int)Math.Round(value * 100));
        });

        try
        {
            var path = await _host.Updates.DownloadAsync(update, progress);
            UpdateStatusText.Text = Loc.T("about.updateVerifying");
            WindowsUpdateService.LaunchInstaller(path);
            UpdateStatusText.Text = Loc.T("about.updateInstalling");
            Application.Current.Shutdown();
        }
        catch (Exception exception)
        {
            UpdateErrorText.Text = Loc.T("about.updateFailed", exception.Message);
            InstallUpdateButton.IsEnabled = true;
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void OnReleaseNotesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            WindowsUpdateService.OpenUrl(_lastCheck?.Update?.ReleaseUrl ?? _host.Updates.ReleasesPageUrl);
        }
        catch (Exception exception)
        {
            UpdateErrorText.Text = Loc.T("about.updateFailed", exception.Message);
        }
    }

    private void OnAutoUpdateChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _host.Preferences.AutoCheckForUpdates = AutoUpdateSwitch.IsChecked == true;
        _host.Save();
    }

    private static string Truncate(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max].TrimEnd() + "…";
    }
    private void RefreshFacts()
    {
        FactList.ItemsSource = HealthFactLibrary.Facts
            .Select(fact => new
            {
                Category = ContentText.FactCategory(fact),
                Text = ContentText.FactText(fact),
                Source = fact.Source,
            })
            .ToList();
    }

    public void OnNavigatedTo()
    {
        RefreshFacts();
        RefreshUpdateStatus();
    }
}
