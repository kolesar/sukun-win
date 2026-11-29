using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Sukun.App.Services;
using Sukun.App.ViewModels;

namespace Sukun.App;

public static class Program
{
    private const string MutexName = @"Local\Sukun.Windows.SingleInstance.v2";
    private const string ActivateEventName = @"Local\Sukun.Windows.Activate.v2";

    [STAThread]
    public static int Main(string[] args)
    {
        var minimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)
                                      || a.Equals("--tray", StringComparison.OrdinalIgnoreCase));

        var dataDirectory = Environment.GetEnvironmentVariable("SUKUN_DATA_DIR")
                            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sukun");

        if (args.Contains("--selftest", StringComparer.OrdinalIgnoreCase))
        {
            return Diagnostics.RunSelfTest(dataDirectory);
        }

        var renderIndex = Array.FindIndex(args, a => a.Equals("--render", StringComparison.OrdinalIgnoreCase));
        if (renderIndex >= 0)
        {
            var output = renderIndex + 1 < args.Length && !args[renderIndex + 1].StartsWith("--")
                ? args[renderIndex + 1]
                : Path.Combine(dataDirectory, "screenshots");
            return Diagnostics.RunRender(output, dataDirectory);
        }

        var uiTestIndex = Array.FindIndex(args, a => a.Equals("--uitest", StringComparison.OrdinalIgnoreCase));
        if (uiTestIndex >= 0)
        {
            var output = uiTestIndex + 1 < args.Length && !args[uiTestIndex + 1].StartsWith("--")
                ? args[uiTestIndex + 1]
                : Path.Combine(dataDirectory, "uitest");
            return UiTest.Run(output, dataDirectory);
        }

        using var mutex = new Mutex(initiallyOwned: true, MutexName, out var isFirstInstance);
        var ownsMutex = isFirstInstance;
        if (!isFirstInstance)
        {
            // Ask the running instance to show its UI, then exit quietly. A stale instance from
            // a different integrity level can deny access to the named event; in that case fall
            // through and start a fresh visible instance instead of failing silently.
            try
            {
                if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var handle))
                {
                    using (handle) handle.Set();
                    return 0;
                }
            }
            catch (UnauthorizedAccessException)
            {
            }
            catch (WaitHandleCannotBeOpenedException)
            {
            }
        }

        var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        var store = new PersistenceStore(dataDirectory);
        Sukun.App.Localization.LocalizationService.Initialize(store.DirectoryPath);

        var app = new Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown,
        };
        Sukun.App.Localization.LocalizationService.Apply(store.State.Preferences.AppLanguage);

        ThemeService.Apply(app, store.State.Preferences.AppTheme);

        var host = new AppHost(store);
        host.PrayerTimesSource = new PrayerTimesAdapter(store.PrayerCacheDirectory);
        var integrations = new IntegrationBridge(store, host);
        host.Integrations = integrations;
        host.CalendarSource = integrations.CalendarSource;
        var viewModel = new MainViewModel(host);
        var windows = new WindowManager(host, viewModel);
        host.Shell = windows;
        viewModel.Start();

        windows.Initialize();
        host.Start();
        ThemeService.StartSystemWatcher(app, () => host.Preferences.AppTheme);

        if (!store.State.Preferences.HasCompletedOnboarding)
        {
            windows.ShowOnboarding();
        }
        else if (!minimized)
        {
            // Windows users expect a visible window on launch; the tray popover is transient
            // and can be hidden by Windows 11's notification-area overflow.
            windows.ShowDashboard("overview");
        }

        // Cross-process activation (second launch focuses the popover).
        var listener = new Thread(() =>
        {
            while (activateEvent.WaitOne())
            {
                app.Dispatcher.BeginInvoke(new Action(() => windows.ShowDashboard("overview")));
            }
        })
        {
            IsBackground = true,
            Name = "Sukun single-instance listener",
        };
        listener.Start();

        app.DispatcherUnhandledException += (_, e) =>
        {
            LogError(e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception) LogError(exception);
        };

        app.Exit += (_, _) =>
        {
            host.Dispose();
            windows.Dispose();
            activateEvent.Dispose();
            if (ownsMutex) mutex.ReleaseMutex();
        };

        return app.Run();
    }

    private static void LogError(Exception exception)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sukun", "logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "sukun.log"),
                $"[{DateTime.Now:O}] {exception.GetType().Name}: {exception.Message}{Environment.NewLine}{exception}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}

/// <summary>
/// Loads and swaps the light, dark, and high-contrast dictionaries at runtime. Follows the Windows
/// theme by default and reacts live to Settings changes; High Contrast always wins.
/// </summary>
public static class ThemeService
{
    private static readonly Uri DarkPalette = new("Themes/Palette.Dark.xaml", UriKind.Relative);
    private static readonly Uri LightPalette = new("Themes/Palette.Light.xaml", UriKind.Relative);
    private static readonly Uri HighContrastPalette = new("Themes/Palette.HighContrast.xaml", UriKind.Relative);
    private static bool _watching;

    public static bool IsDark { get; private set; } = true;
    public static bool IsHighContrast { get; private set; }

    /// <summary>Raised after the effective palette changes (system theme, High Contrast, or user choice).</summary>
    public static event Action<bool>? ThemeChanged;

    public static bool IsSystemDark()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            // If the value is unavailable, assume light: research on contrast polarity shows light
            // mode is the safer default for most users with normal or corrected vision.
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsSystemHighContrast => SystemParameters.HighContrast;

    public static void Apply(Application app, string? preference)
    {
        var normalized = preference is "dark" or "light" ? preference : "system";
        var highContrast = IsSystemHighContrast;
        var dark = normalized switch
        {
            "dark" => true,
            "light" => false,
            _ => IsSystemDark(),
        };
        ApplyCore(app, dark, highContrast);
    }

    /// <summary>Applies an explicit light/dark palette, still honoring Windows High Contrast.</summary>
    public static void Apply(Application app, bool dark) => ApplyCore(app, dark, IsSystemHighContrast);

    private static void ApplyCore(Application app, bool dark, bool highContrast)
    {
        IsDark = dark;
        IsHighContrast = highContrast;
        var source = highContrast ? HighContrastPalette : dark ? DarkPalette : LightPalette;
        var dictionaries = app.Resources.MergedDictionaries;
        if (dictionaries.Count == 0)
        {
            dictionaries.Add(new ResourceDictionary { Source = source });
            dictionaries.Add(new ResourceDictionary { Source = new Uri("Themes/Styles.xaml", UriKind.Relative) });
        }
        else
        {
            dictionaries[0] = new ResourceDictionary { Source = source };
        }

        foreach (Window window in app.Windows)
        {
            try
            {
                WindowEffects.ApplyDarkTitleBar(window, dark && !highContrast);
            }
            catch
            {
                // A window without a native handle yet is retried by its Loaded handler.
            }
        }

        ThemeChanged?.Invoke(IsDark);
    }

    /// <summary>
    /// Watches Windows personalization changes. Only the system-derived theme is refreshed; an
    /// explicit light/dark choice stays put. High Contrast changes always re-apply.
    /// </summary>
    public static void StartSystemWatcher(Application app, Func<string> preferenceProvider)
    {
        if (_watching) return;
        _watching = true;

        void Refresh()
        {
            var dispatcher = app.Dispatcher;
            if (dispatcher.CheckAccess()) Apply(app, preferenceProvider());
            else dispatcher.BeginInvoke(new Action(() => Apply(app, preferenceProvider())));
        }

        try
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category is Microsoft.Win32.UserPreferenceCategory.General
                    or Microsoft.Win32.UserPreferenceCategory.VisualStyle
                    or Microsoft.Win32.UserPreferenceCategory.Accessibility)
                {
                    Refresh();
                }
            };
        }
        catch
        {
            // SystemEvents can be unavailable in restricted sessions; startup theming still works.
        }

        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SystemParameters.HighContrast))
            {
                Refresh();
            }
        };
    }

    public static void Toggle(Application app) => Apply(app, !IsDark);

    public static Color Accent
    {
        get
        {
            var resource = Application.Current.TryFindResource("Color.Accent");
            return resource is Color color ? color : Color.FromRgb(0x5E, 0xEA, 0xD4);
        }
    }
}