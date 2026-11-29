using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using Sukun.App.ViewModels;
using Sukun.Core.Localization;
using Sukun.App.Views.Pages;

namespace Sukun.App.Views;

public sealed record NavItem(string Key, string Title, string Glyph);

public partial class DashboardWindow : Window
{
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private readonly WindowManager _manager;
    private readonly Dictionary<string, Func<FrameworkElement>> _factories = new();
    private readonly Dictionary<string, FrameworkElement> _pages = new();
    private static readonly Dictionary<string, (string TitleKey, string SubtitleKey)> HeaderKeys = new()
    {
        ["overview"] = ("nav.overview", "dashboard.subtitle.overview"),
        ["insights"] = ("nav.insights", "dashboard.subtitle.insights"),
        ["exercises"] = ("dashboard.title.exercises", "dashboard.subtitle.exercises"),
        ["prayer"] = ("nav.prayerFirst", "dashboard.subtitle.prayer"),
        ["sound"] = ("nav.soundPacing", "dashboard.subtitle.sound"),
        ["calendars"] = ("dashboard.title.calendars", "dashboard.subtitle.calendars"),
        ["general"] = ("nav.general", "dashboard.subtitle.general"),
        ["about"] = ("dashboard.title.about", "dashboard.subtitle.about"),
    };

    private static readonly (string Key, string NavKey, string Glyph)[] Navigation =
    {
        ("overview", "nav.overview", "\uE80F"),
        ("insights", "nav.insights", "\uE9D9"),
        ("exercises", "nav.exercises", "\uE95E"),
        ("prayer", "nav.prayerFirst", "\uE708"),
        ("sound", "nav.soundPacing", "\uE767"),
        ("calendars", "nav.calendars", "\uE787"),
        ("general", "nav.general", "\uE713"),
        ("about", "nav.about", "\uE946"),
    };

    private bool _rebuildingNavigation;

    public DashboardWindow(AppHost host, MainViewModel viewModel, WindowManager manager)
    {
        InitializeComponent();
        _host = host;
        _viewModel = viewModel;
        _manager = manager;
        DataContext = viewModel;
        TryApplyIcon();

        _factories["overview"] = () => new OverviewPage(host, viewModel);
        _factories["insights"] = () => new InsightsPage(host, viewModel);
        _factories["exercises"] = () => new ExerciseLibraryPage(host, viewModel);
        _factories["prayer"] = () => new PrayerPage(host, viewModel);
        _factories["sound"] = () => new SoundPage(host, viewModel);
        _factories["calendars"] = () => new CalendarsPage(host, viewModel);
        _factories["general"] = () => new GeneralPage(host, viewModel);
        _factories["about"] = () => new AboutPage(host, viewModel);

        BuildNavigation("overview");
        Localizer.Instance.LanguageChanged += (_, _) => ApplyLocalizedChrome();

        Closing += (_, args) =>
        {
            args.Cancel = true;
            Hide();
        };
    }

    private void TryApplyIcon()
    {
        try
        {
            Icon = new System.Windows.Media.Imaging.BitmapImage(
                new Uri("pack://application:,,,/Assets/sukun.ico", UriKind.Absolute));
        }
        catch
        {
            // The exe icon still identifies the app if resource loading fails.
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        OnThemeChanged(ThemeService.IsDark);
    }

    public void OnThemeChanged(bool dark)
    {
        Services.WindowEffects.ApplyDarkTitleBar(this, dark);
    }

    public void Navigate(string route)
    {
        if (!HeaderKeys.ContainsKey(route)) route = "overview";
        var (titleKey, subtitleKey) = HeaderKeys[route];
        PageTitleText.Text = Loc.T(titleKey);
        PageSubtitleText.Text = Loc.T(subtitleKey);
        CurrentRoute = route;

        if (!_pages.TryGetValue(route, out var page))
        {
            page = _factories[route]();
            page.DataContext = _viewModel;
            _pages[route] = page;
        }

        PageHost.Content = page;
        if (page is IDashboardPage dashboardPage) dashboardPage.OnNavigatedTo();
        FindScrollOwner(PageHost)?.ScrollToTop();

        foreach (var item in NavList.Items.OfType<NavItem>())
        {
            if (item.Key == route)
            {
                NavList.SelectedItem = item;
                break;
            }
        }
    }

    private static ScrollViewer? FindScrollOwner(DependencyObject start)
    {
        var current = VisualTreeHelper.GetParent(start);
        while (current is not null)
        {
            if (current is ScrollViewer viewer) return viewer;
            current = VisualTreeHelper.GetParent(current);
        }
        return null;
    }

    private void OnNavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_rebuildingNavigation) return;
        if (NavList.SelectedItem is NavItem item && item.Key != CurrentRoute)
        {
            Navigate(item.Key);
        }
    }

    private void BuildNavigation(string selectedRoute)
    {
        _rebuildingNavigation = true;
        var items = Navigation
            .Select(entry => new NavItem(entry.Key, Loc.T(entry.NavKey), entry.Glyph))
            .ToList();
        NavList.ItemsSource = items;
        NavList.SelectedItem = items.FirstOrDefault(item => item.Key == selectedRoute) ?? items[0];
        _rebuildingNavigation = false;
    }

    private void ApplyLocalizedChrome()
    {
        BuildNavigation(CurrentRoute);
        if (HeaderKeys.TryGetValue(CurrentRoute, out var keys))
        {
            PageTitleText.Text = Loc.T(keys.TitleKey);
            PageSubtitleText.Text = Loc.T(keys.SubtitleKey);
        }
    }

    public string CurrentRoute { get; private set; } = "overview";

    private void OnTakeBreakClick(object sender, RoutedEventArgs e) => _host.TakeBreakNow();

    private void OnPauseClick(object sender, RoutedEventArgs e) => _host.PauseFor(TimeSpan.FromMinutes(45));

    private void OnThemeToggleClick(object sender, RoutedEventArgs e) => _manager.ToggleTheme();
}

/// <summary>Optional contract for dashboard pages that need lifecycle hooks.</summary>
public interface IDashboardPage
{
    void OnNavigatedTo();
}
