using System.Windows;
using AtelierDofus.App.ViewModels;
using AtelierDofus.Core.Storage;
using Forms = System.Windows.Forms;

namespace AtelierDofus.App.Views;

public sealed class TrayIcon : IDisposable
{
    private const string NoticeSetting = "avis-zone-de-notification";

    private readonly Forms.NotifyIcon icon;

    public TrayIcon(ShellViewModel shell, MainWindow window, SettingsStore settings, Action quit)
    {
        var watch = new Forms.ToolStripMenuItem("Surveiller l’hôtel de vente") { CheckOnClick = true };
        watch.CheckedChanged += (_, _) => shell.IsWatching = watch.Checked;
        var hunts = new Forms.ToolStripMenuItem("Suivre les chasses au trésor") { CheckOnClick = true };
        hunts.CheckedChanged += (_, _) => shell.IsFollowingHunts = hunts.Checked;
        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, _) => (watch.Checked, hunts.Checked) = (shell.IsWatching, shell.IsFollowingHunts);
        menu.Items.Add("Ouvrir Atelier Dofus", null, (_, _) => window.BringToFront());
        menu.Items.Add(watch);
        menu.Items.Add(hunts);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => quit());
        (watch.Checked, hunts.Checked) = (shell.IsWatching, shell.IsFollowingHunts);

        using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/atelier.ico")).Stream;
        icon = new() { Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize), Text = "Atelier Dofus", ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (_, click) =>
        {
            if (click.Button == Forms.MouseButtons.Left) window.BringToFront();
        };
        window.HiddenToTray += () =>
        {
            if (settings.ReadFlag(NoticeSetting, fallback: false)) return;
            settings.Write(NoticeSetting, bool.TrueString);
            icon.ShowBalloonTip(5000, "Atelier Dofus reste ouvert", "Il continue près de l’horloge. Clic droit sur son icône pour quitter.", Forms.ToolTipIcon.None);
        };
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}
