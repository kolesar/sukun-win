using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using Sukun.App.Services;
using Sukun.App.ViewModels;
using Sukun.App.Views;
using Sukun.Core;
using Sukun.Core.Localization;

namespace Sukun.App;

/// <summary>Owns every window, the tray icon, global shortcut, and presentation policy.</summary>
public sealed class WindowManager : IAppShell, IDisposable
{
    private const int HotkeyId = 0xB001;
    private readonly AppHost _host;
    private readonly MainViewModel _viewModel;
    private PopoverWindow? _popover;
    private HudWindow? _hud;
    private PrayerHudWindow? _prayerHud;
    private OverlayWindow? _overlay;
    private DashboardWindow? _dashboard;
    private OnboardingWindow? _onboarding;
    private TrayIconService? _tray;
    private HwndSource? _hotkeySource;
    private DateTime _lastTooltipUpdate = DateTime.MinValue;

    public WindowManager(AppHost host, MainViewModel viewModel)
    {
        _host = host;
        _viewModel = viewModel;
    }

    public bool IsPopoverVisible => _popover?.IsVisible == true;
    public bool IsDashboardVisible => _dashboard?.IsVisible == true;

    public void Initialize()
    {
        _tray = new TrayIconService(TogglePopover, () => ShowDashboard("general"), RequestExit);
        _host.StateChanged += OnStateChanged;
        ThemeService.ThemeChanged += OnThemeServiceChanged;
        InstallHotkey();
        OnThemeServiceChanged(ThemeService.IsDark);
        _tray.SetState(ComputeTrayState());
        _tray.ShowBalloon(Loc.T("app.name"), Loc.T("app.trayTooltip"));
    }

    private void OnStateChanged()
    {
        _viewModel.Refresh();
        _tray?.SetState(ComputeTrayState());
        if (DateTime.Now - _lastTooltipUpdate < TimeSpan.FromSeconds(5)) return;
        _lastTooltipUpdate = DateTime.Now;
        _tray?.SetTooltip(BuildTooltip());
    }

    private TrayIconState ComputeTrayState()
    {
        if (_host.IsPaused) return TrayIconState.Paused;
        if (_host.PendingBreak is not null) return TrayIconState.BreakDue;
        var mode = _host.Engine.Mode.State;
        if (mode is Core.ActivityState.NudgePending or Core.ActivityState.WaitingForTypingLull
            or Core.ActivityState.InBreak or Core.ActivityState.DeferredInMeeting)
        {
            return TrayIconState.BreakDue;
        }
        if (_host.Preferences.Prayer.IsEnabled && _host.PrayerStatus.NextPrayer is not null
            && _host.PrayerStatus.TimeUntilNextPrayer is { } until
            && until <= TimeSpan.FromMinutes(30))
        {
            return TrayIconState.Prayer;
        }
        return mode == Core.ActivityState.Working ? TrayIconState.Working : TrayIconState.Idle;
    }

    private string BuildTooltip()
    {
        var status = _host.Engine.Mode.StatusTitle;
        if (_host.Engine.Mode.State is Core.ActivityState.Working or Core.ActivityState.WaitingForTypingLull
            or Core.ActivityState.NudgePending)
        {
            var remaining = TimeSpan.FromSeconds(Math.Max(0, _host.Engine.SecondsUntilNextBreak));
            return Loc.T("tray.tooltipCountdown", status, TimeText.Countdown(remaining));
        }
        return Loc.T("tray.tooltipStatus", status);
    }

    // MARK: - IAppShell

    public void ShowPopover()
    {
        if (_popover is { IsVisible: true })
        {
            _popover.Activate();
            return;
        }

        _popover ??= new PopoverWindow(_viewModel, this);
        _viewModel.Refresh();
        _popover.Show();
        PositionBottomRight(_popover, 8);
        _popover.Activate();
        BringToFront(_popover);
    }

    public void HidePopover()
    {
        _popover?.Hide();
    }

    public void NotifyPopoverHidden()
    {
        // Hook for future focus restoration.
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashWindowInfo
    {
        public uint Size;
        public IntPtr Window;
        public uint Flags;
        public uint Count;
        public uint Timeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashWindowInfo info);

    /// <summary>Brings a freshly shown window above the foreground app even when Windows'
    /// foreground lock would otherwise leave it behind (for example a task launch).</summary>
    private static void BringToFront(Window window)
    {
        window.Activate();
        window.Focus();
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        ShowWindow(handle, 9 /* SW_RESTORE */);
        BringWindowToTop(handle);
        SetForegroundWindow(handle);
        var flash = new FlashWindowInfo
        {
            Size = (uint)Marshal.SizeOf<FlashWindowInfo>(),
            Window = handle,
            Flags = 0x00000003 | 0x0000000C, // FLASHW_ALL | FLASHW_TIMERNOFG
            Count = 3,
        };
        try { FlashWindowEx(ref flash); } catch { }
        // Foreground-lock can still leave a task-launched window behind another app.
        // Keep it above the desktop briefly so the user always sees that Sukun started.
        window.Topmost = true;
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(10),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            window.Topmost = false;
        };
        timer.Start();
    }
    private void TogglePopover()
    {
        if (_popover is { IsVisible: true }) _popover.HidePopover();
        else ShowPopover();
    }

    public void ShowDashboard(string route = "overview")
    {
        // A closed WPF Window cannot be shown again. Recreate it instead of throwing inside the
        // single-instance activation listener, which would make the shortcut appear to do nothing.
        if (_dashboard is null || !_dashboard.IsVisible)
        {
            var dashboard = new DashboardWindow(_host, _viewModel, this);
            dashboard.Closed += (_, _) =>
            {
                if (ReferenceEquals(_dashboard, dashboard)) _dashboard = null;
            };
            _dashboard = dashboard;
            _dashboard.Show();
        }
        _dashboard.Navigate(route);
        if (_dashboard.WindowState == WindowState.Minimized) _dashboard.WindowState = WindowState.Normal;
        _dashboard.Activate();
        _dashboard.Focus();
        BringToFront(_dashboard);
    }

    public void ShowOnboarding()
    {
        if (_onboarding is { IsVisible: true })
        {
            _onboarding.Activate();
            return;
        }
        var onboarding = new OnboardingWindow(_host, this);
        onboarding.Closed += (_, _) =>
        {
            if (ReferenceEquals(_onboarding, onboarding)) _onboarding = null;
        };
        _onboarding = onboarding;
        _onboarding.Show();
        _onboarding.Activate();
        BringToFront(_onboarding);
    }

    public void CompleteOnboarding(bool startEnabled)
    {
        _host.Preferences.HasCompletedOnboarding = true;
        _host.Preferences.IsEnabled = startEnabled;
        _host.ApplyPreferences(_host.Preferences);
        _onboarding?.Close();
        _onboarding = null;
        ShowPopover();
    }

    public void ShowBreakHud(BreakRequest request)
    {
        if (_overlay is not null) return;

        if (_hud is not null)
        {
            _hud.Close();
            _hud = null;
        }

        _hud = new HudWindow(new HudViewModel(request), this);
        _hud.ShowAnimated();
        PositionBottomRight(_hud, 12, _prayerHud is { IsVisible: true } ? _prayerHud.ActualHeight + 24 : 0);
    }

    public void HideBreakHud()
    {
        if (_hud is null) return;
        var hud = _hud;
        _hud = null;
        hud.HideAnimated();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(180),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            hud.Close();
        };
        timer.Start();
    }

    public void ShowPrayerHud(PrayerHudModel model)
    {
        if (_overlay is not null) return;
        if (_prayerHud is not null)
        {
            _prayerHud.Close();
            _prayerHud = null;
        }

        _prayerHud = new PrayerHudWindow(model, this);
        _prayerHud.ShowAnimated();
        PositionBottomRight(_prayerHud, 12);
    }

    public void HidePrayerHud()
    {
        if (_prayerHud is null) return;
        var hud = _prayerHud;
        _prayerHud = null;
        hud.HideAnimated();
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(180),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            hud.Close();
        };
        timer.Start();
    }

    public void RepositionBreakHud()
    {
        if (_hud is null) return;
        PositionBottomRight(_hud, 12, _prayerHud is { IsVisible: true } ? _prayerHud.ActualHeight + 24 : 0);
    }

    public void RepositionPrayerHud()
    {
        if (_prayerHud is { IsVisible: true }) PositionBottomRight(_prayerHud, 12);
    }
    public void ShowOverlay(BreakRequest request)
    {
        HideBreakHud();
        HidePrayerHud();
        _overlay?.Close();
        _overlay = new OverlayWindow(_host, request, this);
        _overlay.Show();
        _overlay.Activate();
    }

    public void HideOverlay()
    {
        if (_overlay is null) return;
        var overlay = _overlay;
        _overlay = null;
        overlay.CloseAnimated();
    }

    public void ShowBalloon(string title, string message)
    {
        _tray?.ShowBalloon(title, message);
    }

    public void ApplyTheme(bool dark) => _host.SetTheme(dark ? "dark" : "light");

    public void ToggleTheme() => _host.SetTheme(ThemeService.IsDark ? "light" : "dark");

    private void OnThemeServiceChanged(bool dark)
    {
        _dashboard?.OnThemeChanged(dark);
        foreach (Window window in Application.Current.Windows)
        {
            if (window is HudWindow || window is PrayerHudWindow || window is OverlayWindow || window is PopoverWindow) continue;
            try
            {
                WindowEffects.ApplyDarkTitleBar(window, dark && !ThemeService.IsHighContrast);
            }
            catch
            {
                // Window has no native handle yet; its Loaded path will apply it.
            }
        }
    }

    // MARK: - Break flow bridge

    public void StartPendingBreak() => _host.StartPendingBreak();

    public void SnoozeBreak(int minutes) => _host.Snooze(minutes);

    public void SkipPendingBreak() => _host.SkipBreak();

    public void DismissBreakHud() => _host.DismissBreakHud();

    public void SwapExercise() => _host.SwapExercise();

    public void CompleteBreak() => _host.CompleteBreak();

    public void SkipBreak() => _host.SkipBreak();

    public void MarkPendingPrayerPrayed() => _host.MarkPendingPrayerPrayed();

    public void SnoozePrayer(int minutes) => _host.SnoozePrayerHud(minutes);

    public void DismissPrayerHud() => _host.DismissPrayerHud();

    public void RequestExit()
    {
        try
        {
            _host.Save();
            _host.Shell = null;
        }
        finally
        {
            Application.Current.Shutdown();
        }
    }

    // MARK: - Placement

    private static void PositionBottomRight(Window window, double margin, double extraBottom = 0)
    {
        try
        {
            var screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
            var work = screen.WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(window);
            var scale = dpi.DpiScaleX <= 0 ? 1.0 : dpi.DpiScaleX;

            window.UpdateLayout();
            var width = window.ActualWidth > 0 ? window.ActualWidth : window.Width;
            var height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
            if (double.IsNaN(width) || width <= 0) width = 400;
            if (double.IsNaN(height) || height <= 0) height = 300;

            var leftPixels = work.Right - width * scale - margin * scale;
            var topPixels = work.Bottom - height * scale - margin * scale - extraBottom * scale;

            window.Left = leftPixels / scale + (screen.Bounds.Width - work.Width) * 0;
            window.Top = topPixels / scale;
        }
        catch
        {
            // Positioning is cosmetic; keep the default location on failure.
        }
    }

    private void InstallHotkey()
    {
        try
        {
            var parameters = new HwndSourceParameters("SukunHotkeySink")
            {
                Width = 0,
                Height = 0,
                WindowStyle = 0,
                ExtendedWindowStyle = 0x00000080, // WS_EX_TOOLWINDOW
            };
            _hotkeySource = new HwndSource(parameters);
            _hotkeySource.AddHook(HotkeyWndProc);

            const uint modAlt = 0x0001;
            const uint modControl = 0x0002;
            const uint vkB = 0x42;
            NativeMethods.RegisterHotKey(_hotkeySource.Handle, HotkeyId, modControl | modAlt, vkB);
        }
        catch
        {
            // A failed hotkey registration is non-fatal.
        }
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int wmHotkey = 0x0312;
        if (msg == wmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            if (_host.Engine.Mode.State == Core.ActivityState.InBreak) _host.SkipBreak();
            else _host.TakeBreakNow();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        _tray?.Dispose();
        _hotkeySource?.Dispose();
        _hud?.Close();
        _prayerHud?.Close();
        _overlay?.Close();
        _dashboard?.Close();
        _onboarding?.Close();
        _popover?.Close();
    }
}
