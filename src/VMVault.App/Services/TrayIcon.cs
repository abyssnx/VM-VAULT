using System.IO;
using WinForms = System.Windows.Forms;

namespace VMVault.App.Services;

/// <summary>Notification-area icon with quick lock. WinForms NotifyIcon is the supported way to do this from WPF.</summary>
public sealed class TrayIcon : IDisposable
{
    readonly WinForms.NotifyIcon _icon;

    public TrayIcon(Action open, Action lockVault, Action exit)
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Abrir VM Vault", null, (_, _) => open());
        menu.Items.Add("Bloquear bóveda", null, (_, _) => lockVault());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Salir", null, (_, _) => exit());

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "vmvault.ico");
        _icon = new WinForms.NotifyIcon
        {
            Text = "VM Vault",
            Icon = File.Exists(iconPath) ? new System.Drawing.Icon(iconPath, 16, 16) : System.Drawing.SystemIcons.Shield,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) open(); };
    }

    public void Notify(string text) => _icon.ShowBalloonTip(3000, "VM Vault", text, WinForms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
