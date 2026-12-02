using System.Diagnostics;
using System.Text;
using Microsoft.Win32;
using Sukun.Core;

namespace Sukun.App.Services;

/// <summary>One raw platform reading used to build a <see cref="SignalSnapshot"/>.</summary>
public sealed record SensorReading
{
    public double IdleSeconds { get; init; }
    public bool ScreenLocked { get; init; }
    public bool MicrophoneActive { get; init; }
    public bool CameraActive { get; init; }
    public bool FullScreenPresentation { get; init; }
    public bool FocusModeActive { get; init; }
    public bool TeamsRunning { get; init; }
    public string? ForegroundApp { get; init; }
    public string? ForegroundTitle { get; init; }
    public WorkAppCategory FrontmostCategory { get; init; } = WorkAppCategory.Other;
    public double? SecondsSinceAppSwitch { get; init; }
    public bool IsPresentationApp { get; init; }
}

/// <summary>
/// Reads Windows context signals with plain Win32 + registry APIs (no third-party packages):
/// HID idle time, session lock, microphone/camera capture, full-screen presentations,
/// Do-Not-Disturb / presentation mode, foreground app category, and Teams presence hints.
/// Polling is rate-limited per signal so a 1 Hz UI timer stays cheap.
/// </summary>
public sealed class WindowsSensorService : IDisposable
{
    private static readonly Dictionary<string, WorkAppCategory> ProcessCategories =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // Coding & writing
            ["code"] = WorkAppCategory.CodingAndWriting,
            ["code - insiders"] = WorkAppCategory.CodingAndWriting,
            ["cursor"] = WorkAppCategory.CodingAndWriting,
            ["devenv"] = WorkAppCategory.CodingAndWriting,
            ["rider64"] = WorkAppCategory.CodingAndWriting,
            ["idea64"] = WorkAppCategory.CodingAndWriting,
            ["pycharm64"] = WorkAppCategory.CodingAndWriting,
            ["webstorm64"] = WorkAppCategory.CodingAndWriting,
            ["goland64"] = WorkAppCategory.CodingAndWriting,
            ["clion64"] = WorkAppCategory.CodingAndWriting,
            ["studio64"] = WorkAppCategory.CodingAndWriting,
            ["sublime_text"] = WorkAppCategory.CodingAndWriting,
            ["notepad++"] = WorkAppCategory.CodingAndWriting,
            ["windowsterminal"] = WorkAppCategory.CodingAndWriting,
            ["wt"] = WorkAppCategory.CodingAndWriting,
            ["powershell"] = WorkAppCategory.CodingAndWriting,
            ["pwsh"] = WorkAppCategory.CodingAndWriting,
            ["cmd"] = WorkAppCategory.CodingAndWriting,
            ["conhost"] = WorkAppCategory.CodingAndWriting,
            ["obsidian"] = WorkAppCategory.CodingAndWriting,
            ["notion"] = WorkAppCategory.CodingAndWriting,
            ["typora"] = WorkAppCategory.CodingAndWriting,
            ["winword"] = WorkAppCategory.CodingAndWriting,
            ["notepad"] = WorkAppCategory.CodingAndWriting,
            ["vim"] = WorkAppCategory.CodingAndWriting,
            ["nvim"] = WorkAppCategory.CodingAndWriting,
            ["emacs"] = WorkAppCategory.CodingAndWriting,

            // Calls & messaging
            ["teams"] = WorkAppCategory.VideoOrComms,
            ["ms-teams"] = WorkAppCategory.VideoOrComms,
            ["msteams"] = WorkAppCategory.VideoOrComms,
            ["outlook"] = WorkAppCategory.VideoOrComms,
            ["zoom"] = WorkAppCategory.VideoOrComms,
            ["zoomwebviewhost"] = WorkAppCategory.VideoOrComms,
            ["slack"] = WorkAppCategory.VideoOrComms,
            ["discord"] = WorkAppCategory.VideoOrComms,
            ["webex"] = WorkAppCategory.VideoOrComms,
            ["webexmta"] = WorkAppCategory.VideoOrComms,
            ["skype"] = WorkAppCategory.VideoOrComms,
            ["whatsapp"] = WorkAppCategory.VideoOrComms,
            ["telegram"] = WorkAppCategory.VideoOrComms,
            ["signal"] = WorkAppCategory.VideoOrComms,
            ["thunderbird"] = WorkAppCategory.VideoOrComms,

            // Design & slides
            ["figma"] = WorkAppCategory.DesignOrCreative,
            ["photoshop"] = WorkAppCategory.DesignOrCreative,
            ["illustrator"] = WorkAppCategory.DesignOrCreative,
            ["indesign"] = WorkAppCategory.DesignOrCreative,
            ["aftereffects"] = WorkAppCategory.DesignOrCreative,
            ["premiere pro"] = WorkAppCategory.DesignOrCreative,
            ["blender"] = WorkAppCategory.DesignOrCreative,
            ["powerpnt"] = WorkAppCategory.DesignOrCreative,
            ["acrobat"] = WorkAppCategory.DesignOrCreative,
            ["inkscape"] = WorkAppCategory.DesignOrCreative,
            ["krita"] = WorkAppCategory.DesignOrCreative,

            // Reading & browsing
            ["chrome"] = WorkAppCategory.ReadingOrBrowsing,
            ["msedge"] = WorkAppCategory.ReadingOrBrowsing,
            ["firefox"] = WorkAppCategory.ReadingOrBrowsing,
            ["brave"] = WorkAppCategory.ReadingOrBrowsing,
            ["vivaldi"] = WorkAppCategory.ReadingOrBrowsing,
            ["opera"] = WorkAppCategory.ReadingOrBrowsing,
            ["arc"] = WorkAppCategory.ReadingOrBrowsing,
            ["excel"] = WorkAppCategory.ReadingOrBrowsing,
        };

    private static readonly HashSet<string> PresentationProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "powerpnt", "keynote", "impress", "zoom", "teams", "ms-teams", "webexmta", "wlmedia",
    };

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private SensorReading _lastReading = new();
    private double _lastProcessScanAt = -1;
    private double _lastRegistryScanAt = -1;
    private double _lastDesktopCheckAt = -1;
    private bool _micActive;
    private bool _cameraActive;
    private bool _screenLocked;
    private bool _teamsRunning;
    private (string Name, string Title, WorkAppCategory Category) _lastForeground;
    private double _lastAppSwitchAt;

    public WindowsSensorService()
    {
        _lastAppSwitchAt = -20;
    }

    public double IdleSeconds
    {
        get
        {
            var info = new NativeMethods.LASTINPUTINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.LASTINPUTINFO>() };
            if (!NativeMethods.GetLastInputInfo(ref info)) return 0;
            var tick = NativeMethods.GetTickCount();
            var elapsed = unchecked(tick - info.dwTime);
            // Guard against 32-bit tick wraparound (49.7 days).
            if (elapsed > int.MaxValue) elapsed = 0;
            return elapsed / 1000.0;
        }
    }

    public SensorReading Poll()
    {
        var now = _clock.Elapsed.TotalSeconds;

        if (now - _lastProcessScanAt > 4 || _lastProcessScanAt < 0)
        {
            _lastProcessScanAt = now;
            ScanProcesses();
        }

        if (now - _lastRegistryScanAt > 3 || _lastRegistryScanAt < 0)
        {
            _lastRegistryScanAt = now;
            _micActive = IsCapabilityInUse("microphone");
            _cameraActive = IsCapabilityInUse("webcam");
        }

        if (now - _lastDesktopCheckAt > 2 || _lastDesktopCheckAt < 0)
        {
            _lastDesktopCheckAt = now;
            _screenLocked = IsInputDesktopLocked();
        }

        var (app, title, category, isPresentationApp) = ReadForeground();
        if (!string.Equals(app, _lastForeground.Name, StringComparison.Ordinal)
            && now - _lastAppSwitchAt > 0.5)
        {
            _lastAppSwitchAt = now;
        }

        var (fullScreen, focusMode) = ReadNotificationState();

        _lastReading = new SensorReading
        {
            IdleSeconds = IdleSeconds,
            ScreenLocked = _screenLocked,
            MicrophoneActive = _micActive,
            CameraActive = _cameraActive,
            FullScreenPresentation = fullScreen || (isPresentationApp && IsForegroundFullScreen()),
            FocusModeActive = focusMode,
            TeamsRunning = _teamsRunning,
            ForegroundApp = app,
            ForegroundTitle = title,
            FrontmostCategory = category,
            SecondsSinceAppSwitch = _lastAppSwitchAt < 0 ? null : now - _lastAppSwitchAt,
            IsPresentationApp = isPresentationApp,
        };
        return _lastReading;
    }

    public SensorReading LastReading => _lastReading;

    private void ScanProcesses()
    {
        _teamsRunning = false;
        try
        {
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    var name = process.ProcessName;
                    if (name.Equals("LogonUI", StringComparison.OrdinalIgnoreCase)) _screenLocked = true;
                    if (name.Equals("Teams", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("ms-teams", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("msteams", StringComparison.OrdinalIgnoreCase))
                    {
                        _teamsRunning = true;
                    }
                }
                catch
                {
                    // Process detail access can be denied for elevated processes.
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch
        {
            // Enumeration failure leaves the previous value.
        }
    }

    private (string? Name, string? Title, WorkAppCategory Category, bool IsPresentationApp) ReadForeground()
    {
        var handle = NativeMethods.GetForegroundWindow();
        if (handle == IntPtr.Zero)
        {
            return (_lastForeground.Name, _lastForeground.Title, _lastForeground.Category, false);
        }

        var title = new StringBuilder(512);
        NativeMethods.GetWindowTextW(handle, title, title.Capacity);

        NativeMethods.GetWindowThreadProcessId(handle, out var processId);
        if (processId == 0) return (_lastForeground.Name, title.ToString(), WorkAppCategory.Other, false);

        try
        {
            using var process = Process.GetProcessById((int)processId);
            var name = process.ProcessName;
            var category = ProcessCategories.GetValueOrDefault(name, WorkAppCategory.Other);
            var isPresentation = PresentationProcesses.Contains(name)
                || title.ToString().Contains("Slide Show", StringComparison.OrdinalIgnoreCase)
                || title.ToString().Contains("Presenting", StringComparison.OrdinalIgnoreCase);
            _lastForeground = (name, title.ToString(), category);
            return (name, title.ToString(), category, isPresentation);
        }
        catch
        {
            return (_lastForeground.Name, title.ToString(), _lastForeground.Category, false);
        }
    }

    private bool IsForegroundFullScreen()
    {
        var handle = NativeMethods.GetForegroundWindow();
        if (handle == IntPtr.Zero) return false;
        if (!NativeMethods.GetWindowRect(handle, out var rect)) return false;

        var monitor = NativeMethods.MonitorFromWindow(handle, 2); // MONITOR_DEFAULTTONEAREST
        if (monitor == IntPtr.Zero) return false;
        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfoW(monitor, ref info)) return false;

        var coversMonitor =
            Math.Abs(rect.Left - info.rcMonitor.Left) <= 2
            && Math.Abs(rect.Top - info.rcMonitor.Top) <= 2
            && Math.Abs(rect.Width - (info.rcMonitor.Right - info.rcMonitor.Left)) <= 2
            && Math.Abs(rect.Height - (info.rcMonitor.Bottom - info.rcMonitor.Top)) <= 2;
        if (!coversMonitor) return false;

        var style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_STYLE).ToInt64();
        var hasCaption = (style & NativeMethods.WS_CAPTION) != 0;
        return !hasCaption;
    }

    private static (bool FullScreenPresentation, bool FocusMode) ReadNotificationState()
    {
        try
        {
            if (NativeMethods.SHQueryUserNotificationState(out var state) != 0)
            {
                return (false, false);
            }

            // QUNS_BUSY is also returned for ordinary busy/interactive states (and was observed
            // while a normal full-screen editor was focused). Treating it as a presentation
            // guard suppressed every stretch nudge. Only real D3D full-screen/presentation modes
            // block the HUD; foreground full-screen app detection is handled separately.
            var presentation = state is NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_RUNNING_D3D_FULL_SCREEN
                or NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_PRESENTATION_MODE;

            var focus = state == NativeMethods.QUERY_USER_NOTIFICATION_STATE.QUNS_QUIET_TIME
                        || ToastsDisabled();

            return (presentation, focus);
        }
        catch
        {
            return (false, false);
        }
    }

    private static bool ToastsDisabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Notifications\Settings");
            var value = key?.GetValue("NOC_GLOBAL_SETTING_TOASTS_ENABLED");
            return value is int enabled && enabled == 0;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsInputDesktopLocked()
    {
        var desktop = NativeMethods.OpenInputDesktop(0, false, NativeMethods.DESKTOP_SWITCHDESKTOP);
        if (desktop == IntPtr.Zero) return true;
        NativeMethods.CloseDesktop(desktop);
        return false;
    }

    /// <summary>
    /// Reads the Windows capability consent store, which exposes the last capture start/stop
    /// timestamps for microphone and webcam users. A start without a stop means capture is live.
    /// </summary>
    private static bool IsCapabilityInUse(string capability)
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(
                $@"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\{capability}");
            if (root is null) return false;

            foreach (var name in root.GetSubKeyNames())
            {
                if (name.Equals("NonPackaged", StringComparison.OrdinalIgnoreCase))
                {
                    using var nonPackaged = root.OpenSubKey(name);
                    if (nonPackaged is null) continue;
                    foreach (var app in nonPackaged.GetSubKeyNames())
                    {
                        using var appKey = nonPackaged.OpenSubKey(app);
                        if (appKey is not null && IsActive(appKey)) return true;
                    }
                }
                else
                {
                    using var appKey = root.OpenSubKey(name);
                    if (appKey is not null && IsActive(appKey)) return true;
                }
            }
        }
        catch
        {
            // Registry access is best-effort; never fail the tick loop.
        }
        return false;

        static bool IsActive(RegistryKey key)
        {
            var start = ReadTimestamp(key, "LastUsedTimeStart");
            var stop = ReadTimestamp(key, "LastUsedTimeStop");
            return start > 0 && stop == 0;
        }
    }

    private static long ReadTimestamp(RegistryKey key, string name)
    {
        var value = key.GetValue(name);
        return value switch
        {
            long l => l,
            int i => i,
            byte[] bytes when bytes.Length == 8 => BitConverter.ToInt64(bytes, 0),
            _ => 0,
        };
    }

    public void Dispose()
    {
        // No persistent handles are held between polls.
    }
}
