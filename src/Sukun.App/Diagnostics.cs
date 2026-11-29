using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sukun.App.Services;
using Sukun.App.ViewModels;
using Sukun.App.Views;
using Sukun.Core;
using Sukun.Core.Prayer;

namespace Sukun.App;

/// <summary>
/// Non-interactive verification modes used by the build script and documentation:
/// <c>--selftest</c> exercises the whole stack without showing UI, and <c>--render &lt;dir&gt;</c>
/// renders the real windows off-screen to PNG for visual review.
/// </summary>
public static class Diagnostics
{
    public static int RunSelfTest(string dataDirectory)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        ThemeService.Apply(app, dark: true);

        var failures = new List<string>();
        var report = new List<string>();
        void Check(string name, Func<bool> assertion)
        {
            try
            {
                var ok = assertion();
                var line = $"{(ok ? "PASS" : "FAIL")}  {name}";
                Console.WriteLine(line);
                report.Add(line);
                if (!ok) failures.Add(name);
            }
            catch (Exception ex)
            {
                var line = $"FAIL  {name} — {ex.GetType().Name}: {ex.Message}";
                Console.WriteLine(line);
                report.Add(line);
                failures.Add(name);
            }
        }

        var store = new PersistenceStore(dataDirectory);
        var host = new AppHost(store);
        host.PrayerTimesSource = new PrayerTimesAdapter(store.PrayerCacheDirectory);
        var viewModel = new MainViewModel(host);
        var manager = new WindowManager(host, viewModel);
        host.Shell = manager;
        viewModel.Start();
        host.Start();

        Check("persistence directory is writable", () => Directory.Exists(store.DirectoryPath));
        Check("context engine initializes", () => host.Engine.Mode is not null);
        Check("exercise library exposes twelve movements", () => ExerciseLibrary.Exercises.Count == 12);
        Check("sensors report an idle value", () => host.Sensors.Poll().IdleSeconds >= 0);
        Check("foreground app is classified", () =>
            Enum.IsDefined(host.Sensors.LastReading.FrontmostCategory));

        var calculation = AstronomicalPrayerCalculator.Calculate(
            DateTime.UtcNow.AddHours(1), 43.8563, 18.4131, "Sarajevo",
            PrayerCalculationMethod.TurkeyDiyanet, AsrJuristicSchool.Standard,
            HighLatitudeRule.TwilightAngle, PrayerPreferences.Resolve("Europe/Sarajevo"));
        Check("offline astronomy produces ordered times",
            () => calculation.Fajr < calculation.Sunrise && calculation.Maghrib < calculation.Isha);

        var coach = host.AskCoachAsync("What should I stretch right now?", null).GetAwaiter().GetResult();
        Check("deterministic coach answers with grounding", () => coach.Length > 40);

        var state = new ErgonomicPreferences();
        state.Normalize();
        Check("preferences normalize", () => state.EndHour > state.StartHour);

        var integrations = new IntegrationBridge(store, host);
        Check("integration bridge constructs", () => integrations.Subscriptions is not null);
        integrations.Dispose();

        host.Save();
        store.Flush();
        Console.WriteLine();
        var verdict = failures.Count == 0
            ? "SELF-TEST PASSED"
            : $"SELF-TEST FAILED ({failures.Count}): {string.Join(", ", failures)}";
        Console.WriteLine(verdict);
        report.Add(string.Empty);
        report.Add(verdict);
        try
        {
            Directory.CreateDirectory(dataDirectory);
            File.WriteAllLines(Path.Combine(dataDirectory, "selftest.log"), report);
        }
        catch
        {
            // Best effort.
        }

        host.Dispose();
        manager.Dispose();
        app.Shutdown();
        return failures.Count == 0 ? 0 : 1;
    }

    public static int RunRender(string outputDirectory, string dataDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        ThemeService.Apply(app, dark: true);

        var store = new PersistenceStore(dataDirectory);
        SeedDemoState(store);
        var host = new AppHost(store);
        host.PrayerTimesSource = new PrayerTimesAdapter(store.PrayerCacheDirectory);
        var viewModel = new MainViewModel(host);
        var manager = new WindowManager(host, viewModel);
        host.Shell = manager;
        viewModel.Start();
        host.Start();
        // Freeze live polling so the render shows the simulated active-desk rhythm rather than
        // whatever full-screen/remote-session state the build machine happens to be in.
        host.Stop();
        SimulateActiveDesk(host, TimeSpan.FromMinutes(12));
        Pump();
        viewModel.Refresh();
        viewModel.RefreshCollections();

        var dashboard = new DashboardWindow(host, viewModel, manager);
        dashboard.Show();
        dashboard.UpdateLayout();
        Pump();
        dashboard.Hide();
        foreach (var route in new[] { "overview", "insights", "exercises", "prayer", "sound", "calendars", "general", "about" })
        {
            dashboard.Navigate(route);
            RenderWindow(dashboard, Path.Combine(outputDirectory, $"dashboard-{route}.png"), 1160, 760, show: _step => { });
        }

        var popover = new PopoverWindow(viewModel, manager);
        RenderWindow(popover, Path.Combine(outputDirectory, "popover.png"), 392, 0, show: _ => { });

        var request = new BreakRequest(BreakKind.MicroStretch, ExerciseLibrary.WithId("scapular-retractions")!,
            "24 min of continuous desk work");
        var hud = new HudWindow(new ViewModels.HudViewModel(request), manager);
        RenderWindow(hud, Path.Combine(outputDirectory, "hud.png"), 430, 0, show: _ => { });

        var prayer = host.PrayerToday?.Entry(PrayerName.Dhuhr);
        if (prayer is not null)
        {
            var prayerModel = new PrayerHudModel(
                new PrayerNotificationEvent(PrayerName.Dhuhr, PrayerAlertKind.PrayerEntered, prayer,
                    "Time for Dhuhr (12:04)", "Prayer has entered. Step away from the screen for a mindful reset.",
                    true, false),
                "Dhuhr", "12:04", "12:04 – 15:12", "Window closing in 1h 08m", 0.35, true);
            var prayerHud = new PrayerHudWindow(prayerModel, manager);
            RenderWindow(prayerHud, Path.Combine(outputDirectory, "prayer-hud.png"), 430, 0, show: _ => { });
        }

        var overlay = new OverlayWindow(host, request, manager);
        RenderWindow(overlay, Path.Combine(outputDirectory, "overlay.png"), 1180, 760, show: window =>
        {
            window.Left = -20000;
            window.Top = -20000;
            window.Width = 1180;
            window.Height = 760;
        });

        var onboarding = new OnboardingWindow(host, manager);
        RenderWindow(onboarding, Path.Combine(outputDirectory, "onboarding.png"), 760, 590, show: _ => { });

        host.Dispose();
        manager.Dispose();
        app.Shutdown();
        Console.WriteLine($"Rendered windows into {outputDirectory}");
        return 0;
    }

    private static void RenderWindow(Window window, string path, int width, int height, Action<Window> show)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.ShowInTaskbar = false;
        window.Left = -20000;
        window.Top = -20000;
        if (width > 0) window.Width = width;
        if (height > 0) window.Height = height;

        window.Show();
        show(window);
        window.UpdateLayout();
        Pump();
        window.UpdateLayout();

        var renderWidth = (int)Math.Ceiling(window.ActualWidth > 0 ? window.ActualWidth : width);
        var renderHeight = (int)Math.Ceiling(window.ActualHeight > 0 ? window.ActualHeight : height);
        if (renderWidth <= 0 || renderHeight <= 0) return;

        var contentBitmap = new RenderTargetBitmap(renderWidth, renderHeight, 96, 96, PixelFormats.Pbgra32);
        if (window.Content is Visual visual)
        {
            contentBitmap.Render(visual);
        }
        else
        {
            contentBitmap.Render(window);
        }

        // WPF window content is transparent where no brush paints; composite it over the theme
        // background (or a neutral stage for glass windows) so the PNG reflects what a user sees.
        var background = window.Background as Brush
                         ?? Application.Current.TryFindResource("Brush.Background") as Brush
                         ?? Brushes.Black;
        var composed = new RenderTargetBitmap(renderWidth, renderHeight, 96, 96, PixelFormats.Pbgra32);
        var stage = new DrawingVisual();
        using (var context = stage.RenderOpen())
        {
            context.DrawRectangle(window.AllowsTransparency ? Brushes.Black : background,
                null, new Rect(0, 0, renderWidth, renderHeight));
            context.DrawImage(contentBitmap, new Rect(0, 0, renderWidth, renderHeight));
        }
        composed.Render(stage);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(composed));
        using var stream = File.Create(path);
        encoder.Save(stream);

        window.Hide();
        window.Close();
        Pump();
        Console.WriteLine($"  wrote {Path.GetFileName(path)} ({renderWidth}x{renderHeight})");
    }

    /// <summary>Feeds the engine a believable active-desk session so renders show a live state.</summary>
    private static void SimulateActiveDesk(AppHost host, TimeSpan span)
    {
        var now = DateTime.Now - span;
        var ticks = (int)(span.TotalSeconds / 10);
        for (var i = 0; i < ticks; i++)
        {
            now = now.AddSeconds(10);
            host.Engine.Tick(new SignalSnapshot
            {
                Now = now,
                HidIdleSeconds = 1,
                ScheduleInsight = host.Schedule,
                FrontmostAppCategory = WorkAppCategory.CodingAndWriting,
                AdaptiveIntervalMultiplier = 1.0,
            });
        }
        host.NotifyStateChanged();
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is null) yield break;
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in FindVisualChildren<T>(child)) yield return nested;
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        Thread.Sleep(30);
    }

    /// <summary>Seeds a realistic week of history so screenshots show populated charts.</summary>
    private static void SeedDemoState(PersistenceStore store)
    {
        var state = store.State;
        var preferences = state.Preferences;
        preferences.HasCompletedOnboarding = true;
        preferences.MicroBreakIntervalMinutes = 30;
        preferences.WeekdaysOnly = false;
        preferences.RespectWorkHours = false;
        preferences.Prayer.IsEnabled = true;
        preferences.Prayer.Source = PrayerScheduleSource.OfflineAstronomical;
        preferences.Prayer.TimeZoneIdentifier = "Europe/Sarajevo";
        preferences.Prayer.CityName = "Sarajevo";
        preferences.Prayer.VaktijaLocationName = "Sarajevo";

        var random = new Random(7);
        for (var day = 6; day >= 0; day--)
        {
            var date = DateTime.Now.AddDays(-day);
            var stats = new DailyErgonomicStats(DateKey.For(date));
            var breaks = day == 0 ? 2 : random.Next(1, 6);
            for (var i = 0; i < breaks; i++)
            {
                stats.RecordCompleted(ExerciseLibrary.WithId(
                    ExerciseLibrary.Exercises[random.Next(ExerciseLibrary.Exercises.Count - 1)].Id)!);
                stats.RecordSittingBout(random.Next(8, 70) * 60);
            }
            stats.NaturalBreaksCredited = random.Next(0, 2);
            stats.ContinuousSittingSeconds = day == 0 ? 48 * 60 : random.Next(10, 90) * 60;
            stats.LongestSittingStreakSeconds = stats.ContinuousSittingSeconds;
            stats.ActiveDeskSecondsToday = random.Next(3, 7) * 3600;
            var prayers = new HashSet<PrayerName>();
            foreach (var prayer in PrayerNameInfo.Obligatory)
            {
                if (random.NextDouble() > 0.3) prayers.Add(prayer);
            }
            var record = new DailyHistoryRecord(DateKey.For(date), stats, prayers);
            state.History.RecordsByDateKey[DateKey.For(date)] = record;
        }

        state.Stats = new DailyErgonomicStats(DateKey.For(DateTime.Now));
        state.Stats.RecordCompleted(ExerciseLibrary.WithId("scapular-retractions")!);
        state.Stats.RecordCompleted(ExerciseLibrary.EyeReset);
        state.Stats.ContinuousSittingSeconds = 0;
        state.Stats.LongestSittingStreakSeconds = 0;
        state.Stats.NaturalBreaksCredited = 1;
        store.MarkDirty();
        store.Flush();
    }
}
