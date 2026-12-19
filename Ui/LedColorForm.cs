using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using DualSenseApp.Native;

namespace DualSenseApp.Ui
{
    /// <summary>Light bar color picker (saturation/value field, hue strip, presets, hex input).</summary>
    public sealed class LedColorForm : Form
    {
        private const int W = 400;
        private const int H = 424;

        private static readonly Rectangle ColorField = new(20, 56, 360, 210);
        private static readonly Rectangle HueTrack = new(20, 282, 360, 14);
        private static readonly Rectangle CloseButton = new(W - 46, 8, 36, 36);
        private static readonly Rectangle HexBox = new(20, 368, 220, 36);
        private static readonly Rectangle DoneButton = new(W - 20 - 112, 368, 112, 36);

        private static readonly Color[] Presets =
        {
            Color.FromArgb(255, 40, 60), Color.FromArgb(255, 120, 0), Color.FromArgb(255, 210, 0),
            Color.FromArgb(40, 230, 90), Color.FromArgb(0, 220, 230), Color.FromArgb(30, 110, 255),
            Color.FromArgb(150, 70, 255), Color.FromArgb(255, 60, 170), Color.FromArgb(255, 255, 255)
        };

        private readonly Theme _theme;
        private readonly TextBox _hexInput;
        private readonly float _s;
        private Bitmap? _colorFieldBitmap;
        private Bitmap? _hueBitmap;
        private float _hue;
        private float _saturation;
        private float _value;
        private bool _updatingHexInput;
        private PickerDragTarget _dragTarget;
        private int _hoverTarget = -1; // -2 close, -3 done, 0.. preset

        public Color SelectedColor { get; private set; }
        public event Action<Color>? ColorChanged;

        public LedColorForm(Theme theme, Color initialColor)
        {
            _theme = theme;
            SelectedColor = initialColor;
            ColorToHsv(initialColor, out _hue, out _saturation, out _value);
            Text = "Light bar color";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = theme.Surface;
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _s = Math.Max(1f, DeviceDpi / 96f);
            ClientSize = new Size(S(W), S(H));

            _hexInput = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = theme.Background,
                ForeColor = theme.Text,
                Font = new Font(Gfx.Get(Gfx.Weight.Medium, 15f * _s), FontStyle.Regular),
                Location = new Point(S(HexBox.X + 44), S(HexBox.Y + 8)),
                Size = new Size(S(HexBox.Width - 56), S(22)),
                MaxLength = 7,
                Text = ToHex(initialColor)
            };
            _hexInput.TextChanged += OnHexInputChanged;
            _hexInput.Leave += (_, _) => SetHexInputText(ToHex(SelectedColor));
            Controls.Add(_hexInput);

            UpdateColorFieldBitmap();
            _hueBitmap = CreateHueBitmap(S(HueTrack.Width), S(HueTrack.Height));
        }

        private int S(int v) => (int)Math.Round(v * _s);
        private Point ToLogical(Point p) => new((int)(p.X / _s), (int)(p.Y / _s));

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
                }
                catch { }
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
                g.FillRectangle(bg, -1, -1, W + 2, H + 2);
            using (var border = new Pen(t.Border, 1f))
                g.DrawRectangle(border, 0, 0, W - 1, H - 1);

            Gfx.Text(g, "Light bar color", Gfx.Semibold(17, display: true), t.Text, new RectangleF(20, 14, 260, 28));
            if (_hoverTarget == -2)
                Gfx.FillRound(g, CloseButton, 8, t.Control);
            Gfx.Glyph(g, Gfx.IconClose, 11, _hoverTarget == -2 ? t.Text : t.TextDim, CloseButton);

            // Saturation / value field.
            using (var clip = Gfx.RoundRect(ColorField, 10))
            {
                var state = g.Save();
                g.SetClip(clip);
                if (_colorFieldBitmap != null)
                {
                    g.InterpolationMode = InterpolationMode.NearestNeighbor;
                    g.DrawImage(_colorFieldBitmap, ColorField);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                }
                g.Restore(state);
            }
            Point marker = GetColorMarker();
            using (var shadow = new Pen(Color.FromArgb(120, 0, 0, 0), 4f))
                g.DrawEllipse(shadow, marker.X - 8, marker.Y - 8, 16, 16);
            using (var ring = new Pen(Color.White, 2.5f))
                g.DrawEllipse(ring, marker.X - 8, marker.Y - 8, 16, 16);

            // Hue strip.
            using (var clip = Gfx.RoundRect(HueTrack, 7))
            {
                var state = g.Save();
                g.SetClip(clip);
                if (_hueBitmap != null)
                    g.DrawImage(_hueBitmap, HueTrack);
                g.Restore(state);
            }
            float hueX = HueTrack.Left + _hue / 360f * HueTrack.Width;
            float hy = HueTrack.Top + HueTrack.Height / 2f;
            Gfx.Dot(g, new PointF(hueX, hy), 10, Color.White);
            Gfx.Dot(g, new PointF(hueX, hy), 7, ColorFromHsv(_hue, 1, 1));

            // Presets.
            for (int i = 0; i < Presets.Length; i++)
            {
                var r = PresetRect(i);
                float grow = _hoverTarget == i ? 1.5f : 0f;
                var rr = RectangleF.Inflate(r, grow, grow);
                Gfx.Dot(g, new PointF(rr.X + rr.Width / 2f, rr.Y + rr.Height / 2f), rr.Width / 2f, Presets[i]);
                if (Presets[i].ToArgb() == SelectedColor.ToArgb())
                {
                    using var sel = new Pen(t.Text, 2f);
                    g.DrawEllipse(sel, r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6);
                }
            }

            // Hex input.
            Gfx.FillRound(g, HexBox, 8, t.Background);
            Gfx.StrokeRound(g, HexBox, 8, _hexInput.Focused ? t.Accent : t.Border);
            Gfx.Dot(g, new PointF(HexBox.X + 22, HexBox.Y + HexBox.Height / 2f), 9, SelectedColor);
            using (var ring = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
                g.DrawEllipse(ring, HexBox.X + 13, HexBox.Y + HexBox.Height / 2f - 9, 18, 18);

            // Done.
            Gfx.FillRound(g, DoneButton, 8, _hoverTarget == -3 ? t.AccentHover : t.Accent);
            Gfx.Text(g, "Done", Gfx.Semibold(13), t.OnAccent, DoneButton, Gfx.Center);
        }

        private static Rectangle PresetRect(int i)
        {
            const int size = 28;
            float gap = (360 - size * Presets.Length) / (float)(Presets.Length - 1);
            return new Rectangle(20 + (int)(i * (size + gap)), 318, size, size);
        }

        private int HitTarget(Point p)
        {
            if (CloseButton.Contains(p)) return -2;
            if (DoneButton.Contains(p)) return -3;
            for (int i = 0; i < Presets.Length; i++)
                if (Rectangle.Inflate(PresetRect(i), 3, 3).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            Point p = ToLogical(e.Location);

            int target = HitTarget(p);
            if (target is -2 or -3)
            {
                Close();
                return;
            }
            if (target >= 0)
            {
                ColorToHsv(Presets[target], out _hue, out _saturation, out _value);
                UpdateColorFieldBitmap();
                UpdateSelectedColor();
                return;
            }

            if (Rectangle.Inflate(ColorField, 4, 4).Contains(p))
            {
                _dragTarget = PickerDragTarget.ColorField;
                Capture = true;
                UpdateColorFromField(p);
            }
            else if (Rectangle.Inflate(HueTrack, 4, 8).Contains(p))
            {
                _dragTarget = PickerDragTarget.Hue;
                Capture = true;
                UpdateHueFromMouse(p.X);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = ToLogical(e.Location);
            if (e.Button == MouseButtons.Left)
            {
                if (_dragTarget == PickerDragTarget.ColorField)
                    UpdateColorFromField(p);
                else if (_dragTarget == PickerDragTarget.Hue)
                    UpdateHueFromMouse(p.X);
            }

            int hover = HitTarget(p);
            if (hover != _hoverTarget)
            {
                _hoverTarget = hover;
                Invalidate();
            }
            Cursor = hover != -1 || ColorField.Contains(p) || HueTrack.Contains(p) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoverTarget = -1;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragTarget = PickerDragTarget.None;
            Capture = false;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Enter)
            {
                Close();
                e.Handled = true;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _colorFieldBitmap?.Dispose();
                _hueBitmap?.Dispose();
                _hexInput.Font.Dispose();
            }
            base.Dispose(disposing);
        }

        private void UpdateColorFromField(Point point)
        {
            _saturation = Math.Clamp((point.X - ColorField.Left) / (float)(ColorField.Width - 1), 0f, 1f);
            _value = 1f - Math.Clamp((point.Y - ColorField.Top) / (float)(ColorField.Height - 1), 0f, 1f);
            UpdateSelectedColor();
            Invalidate();
        }

        private void UpdateHueFromMouse(int mouseX)
        {
            _hue = Math.Clamp((mouseX - HueTrack.Left) / (float)(HueTrack.Width - 1) * 360f, 0f, 360f);
            UpdateColorFieldBitmap();
            UpdateSelectedColor();
            Invalidate();
        }

        private void UpdateSelectedColor()
        {
            Color color = ColorFromHsv(_hue, _saturation, _value);
            if (color.ToArgb() == SelectedColor.ToArgb())
                return;

            SelectedColor = color;
            SetHexInputText(ToHex(color));
            Invalidate();
            ColorChanged?.Invoke(color);
        }

        private void OnHexInputChanged(object? sender, EventArgs e)
        {
            if (_updatingHexInput)
                return;

            string value = _hexInput.Text.Trim().TrimStart('#');
            if (value.Length != 6 ||
                !int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                return;

            Color color = Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            ColorToHsv(color, out _hue, out _saturation, out _value);
            UpdateColorFieldBitmap();
            UpdateSelectedColor();
        }

        private void SetHexInputText(string value)
        {
            _updatingHexInput = true;
            _hexInput.Text = value;
            _hexInput.SelectionStart = _hexInput.Text.Length;
            _updatingHexInput = false;
        }

        private void UpdateColorFieldBitmap()
        {
            _colorFieldBitmap?.Dispose();
            // Rendered at device resolution so the gradient stays crisp at any DPI.
            _colorFieldBitmap = CreateColorFieldBitmap(S(ColorField.Width), S(ColorField.Height), _hue);
        }

        private Point GetColorMarker()
        {
            return new Point(
                ColorField.Left + (int)Math.Round(_saturation * (ColorField.Width - 1)),
                ColorField.Top + (int)Math.Round((1f - _value) * (ColorField.Height - 1)));
        }

        private static Bitmap CreateColorFieldBitmap(int width, int height, float hue)
        {
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var bounds = new Rectangle(0, 0, width, height);
            BitmapData data = bitmap.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] pixels = new byte[Math.Abs(data.Stride) * height];
                Color hueColor = ColorFromHsv(hue, 1f, 1f);
                for (int y = 0; y < height; y++)
                {
                    float value = 1f - y / (float)(height - 1);
                    int row = y * data.Stride;
                    for (int x = 0; x < width; x++)
                    {
                        float saturation = x / (float)(width - 1);
                        int offset = row + x * 4;
                        pixels[offset] = (byte)Math.Clamp((int)Math.Round(value * (255f + (hueColor.B - 255f) * saturation)), 0, 255);
                        pixels[offset + 1] = (byte)Math.Clamp((int)Math.Round(value * (255f + (hueColor.G - 255f) * saturation)), 0, 255);
                        pixels[offset + 2] = (byte)Math.Clamp((int)Math.Round(value * (255f + (hueColor.R - 255f) * saturation)), 0, 255);
                        pixels[offset + 3] = 255;
                    }
                }
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
            return bitmap;
        }

        private static Bitmap CreateHueBitmap(int width, int height)
        {
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(bitmap);
            using var brush = new LinearGradientBrush(new Rectangle(0, 0, width, height), Color.Red, Color.Magenta, LinearGradientMode.Horizontal);
            brush.InterpolationColors = new ColorBlend
            {
                Positions = new[] { 0f, 1f / 6f, 2f / 6f, 3f / 6f, 4f / 6f, 5f / 6f, 1f },
                Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta, Color.Red }
            };
            g.FillRectangle(brush, 0, 0, width, height);
            return bitmap;
        }

        private static string ToHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        private static Color ColorFromHsv(float hue, float saturation, float value)
        {
            hue = (hue % 360f + 360f) % 360f;
            float chroma = value * saturation;
            float x = chroma * (1f - Math.Abs(hue / 60f % 2f - 1f));
            float match = value - chroma;
            (float r, float g, float b) = hue switch
            {
                < 60f => (chroma, x, 0f),
                < 120f => (x, chroma, 0f),
                < 180f => (0f, chroma, x),
                < 240f => (0f, x, chroma),
                < 300f => (x, 0f, chroma),
                _ => (chroma, 0f, x)
            };
            return Color.FromArgb(
                (int)Math.Round((r + match) * 255f),
                (int)Math.Round((g + match) * 255f),
                (int)Math.Round((b + match) * 255f));
        }

        private static void ColorToHsv(Color color, out float hue, out float saturation, out float value)
        {
            float r = color.R / 255f;
            float g = color.G / 255f;
            float b = color.B / 255f;
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            float delta = max - min;

            if (delta == 0f)
                hue = 0f;
            else if (max == r)
                hue = 60f * (((g - b) / delta) % 6f);
            else if (max == g)
                hue = 60f * ((b - r) / delta + 2f);
            else
                hue = 60f * ((r - g) / delta + 4f);

            if (hue < 0f)
                hue += 360f;
            saturation = max == 0f ? 0f : delta / max;
            value = max;
        }

        private enum PickerDragTarget
        {
            None,
            ColorField,
            Hue
        }
    }
}
