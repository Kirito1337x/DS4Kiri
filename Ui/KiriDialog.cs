using System.Drawing;
using DualSenseApp.Native;

namespace DualSenseApp.Ui
{
    /// <summary>Small themed dialog: asks for a name, or asks to confirm an action.</summary>
    public sealed class KiriDialog : Form
    {
        private const int W = 420;

        private readonly Theme _theme;
        private readonly string _title;
        private readonly string _message;
        private readonly string _okText;
        private readonly bool _danger;
        private readonly Func<string, string?>? _hint;
        private readonly TextBox? _input;
        private readonly float _s;
        private readonly int _h;
        private readonly Rectangle _inputBox;
        private readonly Rectangle _okButton;
        private readonly Rectangle _cancelButton;
        private readonly Rectangle _closeButton = new(W - 46, 8, 36, 36);
        private int _hover; // 1 ok, 2 cancel, 3 close

        public string Value => _input?.Text.Trim() ?? "";

        private KiriDialog(Theme theme, string title, string message, string okText, bool danger,
            string? initialText, Func<string, string?>? hint)
        {
            _theme = theme;
            _title = title;
            _message = message;
            _okText = okText;
            _danger = danger;
            _hint = hint;
            bool hasInput = initialText != null;
            _h = hasInput ? 236 : 196;
            _inputBox = new Rectangle(24, 98, W - 48, 42);
            _okButton = new Rectangle(W - 24 - 120, _h - 24 - 40, 120, 40);
            _cancelButton = new Rectangle(_okButton.X - 10 - 104, _okButton.Y, 104, 40);

            Text = title;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = theme.Surface;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _s = Math.Max(1f, DeviceDpi / 96f);
            ClientSize = new Size(S(W), S(_h));

            if (hasInput)
            {
                _input = new TextBox
                {
                    BorderStyle = BorderStyle.None,
                    BackColor = Theme.Mix(theme.Background, theme.Surface, 0.4f),
                    ForeColor = theme.Text,
                    Font = new Font(Gfx.Get(Gfx.Weight.SemiBold, 16f * _s), FontStyle.Regular),
                    Location = new Point(S(_inputBox.X + 14), S(_inputBox.Y + 10)),
                    Size = new Size(S(_inputBox.Width - 28), S(24)),
                    MaxLength = 32,
                    Text = initialText
                };
                _input.TextChanged += (_, _) => Invalidate();
                Controls.Add(_input);
            }
        }

        /// <summary>Asks for a name. Returns null when cancelled.</summary>
        public static string? AskName(IWin32Window owner, Theme theme, string title, string message,
            string initial, string okText, Func<string, string?>? hint = null)
        {
            using var dlg = new KiriDialog(theme, title, message, okText, false, initial, hint);
            return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.Value : null;
        }

        public static bool Confirm(IWin32Window owner, Theme theme, string title, string message, string okText, bool danger = true)
        {
            using var dlg = new KiriDialog(theme, title, message, okText, danger, null, null);
            return dlg.ShowDialog(owner) == DialogResult.OK;
        }

        private int S(int v) => (int)Math.Round(v * _s);
        private Point ToLogical(Point p) => new((int)(p.X / _s), (int)(p.Y / _s));
        private bool CanAccept => _input == null || _input.Text.Trim().Length > 0;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (Environment.OSVersion.Version.Build >= 22000)
            {
                try
                {
                    int round = 2;
                    NativeMethods.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
                    Color b = _theme.Accent;
                    int colorRef = b.R | (b.G << 8) | (b.B << 16);
                    NativeMethods.DwmSetWindowAttribute(Handle, 34, ref colorRef, sizeof(int));
                }
                catch { }
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_input != null)
            {
                _input.Focus();
                _input.SelectAll();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Gfx.Setup(g);
            g.ScaleTransform(_s, _s);
            var t = _theme;

            using (var bg = new SolidBrush(t.Surface))
                g.FillRectangle(bg, -1, -1, W + 2, _h + 2);
            using (var border = new Pen(t.Border, 1f))
                g.DrawRectangle(border, 0, 0, W - 1, _h - 1);

            Gfx.Text(g, _title, Gfx.Semibold(19, display: true), t.Text, new RectangleF(24, 16, W - 90, 30));
            if (_hover == 3)
                Gfx.FillRound(g, _closeButton, 8, t.Control);
            Gfx.Glyph(g, Gfx.IconClose, 11, _hover == 3 ? t.Text : t.TextDim, _closeButton);

            Gfx.Text(g, _message, Gfx.Font(14), t.TextDim, new RectangleF(24, 54, W - 48, 44), Gfx.Wrap);

            if (_input != null)
            {
                Color fill = Theme.Mix(t.Background, t.Surface, 0.4f);
                Gfx.FillRound(g, _inputBox, 10, fill);
                Gfx.StrokeRound(g, _inputBox, 10, ContainsFocus ? t.Accent : t.Border);
                string? hint = _hint?.Invoke(_input.Text.Trim());
                if (!string.IsNullOrEmpty(hint))
                    Gfx.Text(g, hint, Gfx.Font(13), Theme.Warning, new RectangleF(24, _inputBox.Bottom + 6, W - 48, 18));
            }

            // Cancel.
            Gfx.FillRound(g, _cancelButton, _cancelButton.Height / 2f, _hover == 2 ? t.ControlHover : t.Control);
            Gfx.Text(g, "Cancel", Gfx.Semibold(14), t.Text, _cancelButton, Gfx.Center);

            // OK.
            bool enabled = CanAccept;
            Color okFill = _danger ? Theme.Danger : t.Accent;
            Color okFore = _danger ? Color.White : t.OnAccent;
            if (!enabled)
            {
                okFill = Theme.WithAlpha(t.Control, 160);
                okFore = t.TextMuted;
            }
            else if (_hover == 1)
            {
                okFill = Theme.Mix(okFill, Color.White, 0.14f);
            }
            Gfx.FillRound(g, _okButton, _okButton.Height / 2f, okFill);
            Gfx.Text(g, _okText, Gfx.Semibold(14), okFore, _okButton, Gfx.Center);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = ToLogical(e.Location);
            int hover = _okButton.Contains(p) ? 1 : _cancelButton.Contains(p) ? 2 : _closeButton.Contains(p) ? 3 : 0;
            if (hover != _hover)
            {
                _hover = hover;
                Cursor = hover != 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = 0;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
                return;
            Point p = ToLogical(e.Location);
            if (_okButton.Contains(p))
                Accept();
            else if (_cancelButton.Contains(p) || _closeButton.Contains(p))
                DialogResult = DialogResult.Cancel;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            // Drag the dialog by its empty area.
            Point p = ToLogical(e.Location);
            if (e.Button == MouseButtons.Left && p.Y < 50 && !_closeButton.Contains(p))
            {
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(Handle, 0xA1, 2, 0);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter)
            {
                Accept();
                return true;
            }
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Accept()
        {
            if (CanAccept)
                DialogResult = DialogResult.OK;
        }
    }
}
