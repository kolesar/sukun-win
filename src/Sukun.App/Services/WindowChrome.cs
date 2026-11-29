using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Color = System.Drawing.Color;
using DColor = System.Windows.Media.Color;
using Pen = System.Drawing.Pen;

namespace Sukun.App.Services;

/// <summary>Applies Windows 11 acrylic / Mica backdrops and rounded corners where available.</summary>
public static class WindowEffects
{
    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_ENABLE_BLURBEHIND = 3;
    private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int Left;
        public int Right;
        public int Top;
        public int Bottom;
    }

    public static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    /// <summary>Enables a translucent blurred backdrop. Safe no-op if the OS refuses.</summary>
    public static void EnableAcrylic(Window window, bool dark, byte alpha = 0xCC)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        try
        {
            // Windows 11 22H2+ prefers DWM system backdrops; they composite cleanly with WPF.
            if (IsWindows11)
            {
                var backdrop = 3; // DWMSBT_TRANSIENTWINDOW (acrylic)
                if (NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE,
                        ref backdrop, sizeof(int)) == 0)
                {
                    var darkMode = dark ? 1 : 0;
                    NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE,
                        ref darkMode, sizeof(int));
                    var corner = NativeMethods.DWMWCP_ROUND;
                    NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                        ref corner, sizeof(int));
                    return;
                }
            }

            var tint = dark
                ? unchecked((int)0xCC1A1412) // ABGR tint
                : unchecked((int)0xCCF4F1EC);
            var policy = new AccentPolicy
            {
                AccentState = ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 2,
                GradientColor = tint,
            };
            var size = Marshal.SizeOf<AccentPolicy>();
            var pointer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(policy, pointer, false);
                var data = new WindowCompositionAttributeData
                {
                    Attribute = WCA_ACCENT_POLICY,
                    Data = pointer,
                    SizeOfData = size,
                };
                if (SetWindowCompositionAttribute(handle, ref data) == 0)
                {
                    policy.AccentState = ACCENT_ENABLE_BLURBEHIND;
                    Marshal.StructureToPtr(policy, pointer, false);
                    SetWindowCompositionAttribute(handle, ref data);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(pointer);
            }

            var corner2 = NativeMethods.DWMWCP_ROUND;
            NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE,
                ref corner2, sizeof(int));
        }
        catch
        {
            // Fall back to the translucent background defined in XAML.
        }
    }

    public static void ExtendFrame(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(handle, ref margins);
    }

    /// <summary>Marks a window as a non-activating tool window so it never steals focus.</summary>
    public static void MakeNonActivating(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(handle, NativeMethods.GWL_EXSTYLE,
            style | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
        window.ShowActivated = false;
    }

    /// <summary>Applies the dark/light immersive title bar used by the dashboard window.</summary>
    public static void ApplyDarkTitleBar(Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var value = dark ? 1 : 0;
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int));
        var corner = NativeMethods.DWMWCP_ROUND;
        NativeMethods.DwmSetWindowAttribute(handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
    }
}

public enum TrayIconState
{
    Idle,
    Working,
    BreakDue,
    Paused,
    Prayer,
}

/// <summary>Creates the tray icon bitmap at runtime, with a small state badge.</summary>
public static class TrayArt
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr handle);

    public static System.Drawing.Icon CreateIcon(int size, TrayIconState state)
    {
        using var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.Clear(Color.Transparent);

            var rect = new Rectangle(1, 1, size - 2, size - 2);
            using var path = RoundedRect(rect, size / 4f);
            using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(rect,
                Color.FromArgb(255, 45, 212, 191), Color.FromArgb(255, 11, 107, 99), 55f);
            graphics.FillPath(gradient, path);

            // Crescent: outer disc minus an offset disc, matching the app icon.
            float outer = size * 0.27f;
            float inner = size * 0.225f;
            float cx = size * 0.50f;
            float cy = size * 0.48f;
            using (var crescent = new GraphicsPath(FillMode.Alternate))
            {
                crescent.AddEllipse(cx - outer, cy - outer, outer * 2f, outer * 2f);
                crescent.AddEllipse(cx - inner + size * 0.115f, cy - inner - size * 0.03f, inner * 2f, inner * 2f);
                using var paper = new SolidBrush(Color.FromArgb(255, 247, 251, 250));
                graphics.FillPath(paper, crescent);
            }

            if (state != TrayIconState.Idle)
            {
                DrawBadge(graphics, size, state);
            }
        }

        var iconHandle = bitmap.GetHicon();
        try
        {
            using var copy = System.Drawing.Icon.FromHandle(iconHandle);
            return (System.Drawing.Icon)copy.Clone();
        }
        finally
        {
            DestroyIcon(iconHandle);
        }
    }

    private static void DrawBadge(Graphics graphics, int size, TrayIconState state)
    {
        var badge = Math.Max(7f, size * 0.34f);
        var x = size - badge - 1f;
        var y = size - badge - 1f;
        var fill = state switch
        {
            TrayIconState.BreakDue => Color.FromArgb(255, 242, 200, 121),
            TrayIconState.Prayer => Color.FromArgb(255, 242, 200, 121),
            TrayIconState.Paused => Color.FromArgb(255, 20, 24, 22),
            _ => Color.FromArgb(255, 94, 234, 212),
        };
        using (var outline = new SolidBrush(Color.FromArgb(235, 10, 16, 15)))
        {
            graphics.FillEllipse(outline, x - 1f, y - 1f, badge + 2f, badge + 2f);
        }
        using (var brush = new SolidBrush(fill))
        {
            graphics.FillEllipse(brush, x, y, badge, badge);
        }

        if (state == TrayIconState.Paused)
        {
            using var pen = new Pen(Color.FromArgb(255, 247, 251, 250), Math.Max(1.5f, badge * 0.16f));
            graphics.DrawLine(pen, x + badge * 0.36f, y + badge * 0.28f, x + badge * 0.36f, y + badge * 0.72f);
            graphics.DrawLine(pen, x + badge * 0.64f, y + badge * 0.28f, x + badge * 0.64f, y + badge * 0.72f);
        }
        else if (state == TrayIconState.BreakDue)
        {
            using var pen = new Pen(Color.FromArgb(255, 10, 16, 15), Math.Max(1f, badge * 0.12f));
            graphics.DrawLine(pen, x + badge * 0.5f, y + badge * 0.26f, x + badge * 0.5f, y + badge * 0.56f);
            graphics.FillEllipse(System.Drawing.Brushes.Black, x + badge * 0.42f, y + badge * 0.66f, badge * 0.18f, badge * 0.18f);
        }
        else if (state == TrayIconState.Prayer)
        {
            using var pen = new Pen(Color.FromArgb(255, 10, 16, 15), Math.Max(1f, badge * 0.11f));
            graphics.DrawArc(pen, x + badge * 0.25f, y + badge * 0.22f, badge * 0.55f, badge * 0.55f, 120, 220);
        }
        else if (state == TrayIconState.Working)
        {
            using var brush = new SolidBrush(Color.FromArgb(255, 10, 16, 15));
            graphics.FillEllipse(brush, x + badge * 0.35f, y + badge * 0.35f, badge * 0.3f, badge * 0.3f);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, float radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static DColor AccentColor => DColor.FromRgb(0x2D, 0xD4, 0xBF);
}