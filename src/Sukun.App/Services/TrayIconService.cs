using System.Drawing;
using Forms = System.Windows.Forms;
using Sukun.Core.Localization;

namespace Sukun.App.Services;

/// <summary>
/// Owns the notification-area icon. Both left and right clicks open the same calm popover,
/// mirroring the macOS menu-bar interaction, so no dated native context menu is needed.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private Icon _bitmapIcon;
    private TrayIconState _state = TrayIconState.Idle;

    public TrayIconService(Action onActivate, Action onSettings, Action onExit)
    {
        _bitmapIcon = TrayArt.CreateIcon(32, TrayIconState.Idle);
        _menu = new Forms.ContextMenuStrip();
        _menu.Items.Add(Loc.T("app.name"), null, (_, _) => onActivate());
        _menu.Items.Add(Loc.T("nav.general"), null, (_, _) => onSettings());
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(Loc.T("common.quit"), null, (_, _) => onExit());

        _icon = new Forms.NotifyIcon
        {
            Icon = _bitmapIcon,
            Visible = true,
            Text = Loc.T("app.trayTooltip"),
            ContextMenuStrip = _menu,
        };

        _icon.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                onActivate();
            }
        };
        _icon.DoubleClick += (_, _) => onActivate();

        ExitRequested = onExit;
    }

    public Action ExitRequested { get; }

    public void SetState(TrayIconState state)
    {
        if (state == _state) return;
        var icon = TrayArt.CreateIcon(32, state);
        _icon.Icon = icon;
        _bitmapIcon.Dispose();
        _bitmapIcon = icon;
        _state = state;
    }

    public void SetTooltip(string text)
    {
        // NotifyIcon caps tooltips at 63 characters.
        _icon.Text = text.Length <= 63 ? text : text[..60] + "…";
    }

    public void ShowBalloon(string title, string message)
    {
        try
        {
            _icon.ShowBalloonTip(4000, title, message, Forms.ToolTipIcon.None);
        }
        catch
        {
            // Balloon tips are best-effort.
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _bitmapIcon.Dispose();
    }
}
