using System.Drawing;
using System.Windows.Forms;

namespace DualSenseApp.Services
{
    public sealed class TrayService : IDisposable
    {
        private readonly NotifyIcon _icon;
        private readonly Form _form;
        private bool _hintShown;

        public TrayService(Form form, Icon icon, Action cycleMode, Action cycleProfile, Action exit)
        {
            _form = form;
            _icon = new NotifyIcon
            {
                Icon = icon,
                Text = "DS4Kiri",
                Visible = true,
                ContextMenuStrip = BuildMenu(cycleMode, cycleProfile, exit)
            };
            _icon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    Restore();
            };
        }

        public void SetTooltip(string text)
        {
            // NotifyIcon.Text is limited to 63 characters.
            _icon.Text = text.Length > 63 ? text[..63] : text;
        }

        public void Restore()
        {
            _form.Show();
            if (_form.WindowState == FormWindowState.Minimized)
                _form.WindowState = FormWindowState.Normal;
            _form.Activate();
        }

        public void HideToTray()
        {
            _form.Hide();
            if (!_hintShown)
            {
                _hintShown = true;
                _icon.ShowBalloonTip(2500, "DS4Kiri",
                    "Still running in the tray. Click the icon to open it again.", ToolTipIcon.None);
            }
        }

        private ContextMenuStrip BuildMenu(Action cycleMode, Action cycleProfile, Action exit)
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open DS4Kiri", null, (_, _) => Restore());
            menu.Items.Add("Next output mode", null, (_, _) => cycleMode());
            menu.Items.Add("Next profile", null, (_, _) => cycleProfile());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => exit());
            return menu;
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.ContextMenuStrip?.Dispose();
            _icon.Dispose();
        }
    }
}
