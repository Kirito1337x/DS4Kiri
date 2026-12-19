using System.Drawing;
using System.Drawing.Drawing2D;

namespace DualSenseApp.Ui
{
    /// <summary>
    /// Lightweight owner-drawn control. Bounds are in logical (96 DPI) pixels;
    /// MainForm converts mouse coordinates and applies the DPI scale when painting.
    /// </summary>
    internal abstract class Widget
    {
        public Rectangle Bounds;
        public Func<bool>? VisibleWhen;
        public Func<bool>? EnabledWhen;
        public string? Tooltip;
        public Func<string?>? TooltipWhen;
        public bool Hovered;
        public bool Pressed;
        protected float Hover; // 0..1 animated

        public bool Visible => VisibleWhen?.Invoke() ?? true;
        public bool Enabled => EnabledWhen?.Invoke() ?? true;
        public string? CurrentTooltip => TooltipWhen?.Invoke() ?? Tooltip;
        public virtual Cursor Cursor => Enabled ? Cursors.Hand : Cursors.Default;

        public abstract void Paint(Graphics g, Theme t);

        public virtual bool HitTest(Point p) => Bounds.Contains(p);
        public virtual void MouseDown(Point p) { }
        public virtual void MouseDrag(Point p) { }
        public virtual void MouseUp(Point p, bool inside) { }

        /// <summary>Advances hover animation; returns true while it is still moving.</summary>
        public bool Animate()
        {
            float target = Hovered && Enabled ? 1f : 0f;
            if (Math.Abs(Hover - target) < 0.01f)
            {
                Hover = target;
                return false;
            }
            Hover += (target - Hover) * 0.35f;
            return true;
        }
    }

    internal enum ButtonStyle
    {
        Primary,
        Secondary,
        Subtle,
        Danger,
        WindowClose
    }

    internal sealed class ButtonWidget : Widget
    {
        public Func<string> Text = () => "";
        public string? Icon;
        public Action<Graphics, RectangleF, Color>? DrawIcon;
        public Color? IconColor;
        public ButtonStyle Style = ButtonStyle.Secondary;
        public Func<ButtonStyle>? StyleWhen;
        public Func<string>? IconWhen;
        public Action? Click;
        public float Radius = 8;
        public float FontSize = 13;
        public float IconSize = 14;

        public override void Paint(Graphics g, Theme t)
        {
            if (StyleWhen != null) Style = StyleWhen();
            if (IconWhen != null) Icon = IconWhen();
            bool enabled = Enabled;
            Color fill, fillHover, fore;
            switch (Style)
            {
                case ButtonStyle.Primary:
                    fill = t.Accent; fillHover = t.AccentHover; fore = t.OnAccent;
                    break;
                case ButtonStyle.Subtle:
                    fill = Color.Transparent; fillHover = t.Control; fore = t.TextDim;
                    break;
                case ButtonStyle.WindowClose:
                    fill = Color.Transparent; fillHover = Color.FromArgb(232, 17, 35); fore = t.TextDim;
                    break;
                case ButtonStyle.Danger:
                    fill = Theme.WithAlpha(Theme.Danger, 30); fillHover = Theme.WithAlpha(Theme.Danger, 60); fore = Theme.Danger;
                    break;
                default:
                    fill = t.Control; fillHover = t.ControlHover; fore = t.Text;
                    break;
            }
            if (!enabled)
            {
                fill = Style == ButtonStyle.Subtle ? Color.Transparent : Theme.WithAlpha(t.Control, 140);
                fillHover = fill;
                fore = t.TextMuted;
            }

            // Pill-shaped like the buttons on kirito1337.org.
            float radius = Style is ButtonStyle.Primary or ButtonStyle.Secondary or ButtonStyle.Danger ? Bounds.Height / 2f : Radius;
            Color bg = Blend(fill, fillHover, Hover);
            if (Pressed && enabled)
                bg = Theme.WithAlpha(bg, Math.Max(0, bg.A - 40));
            if (Style == ButtonStyle.Primary && enabled)
            {
                using var path = Gfx.RoundRect(Bounds, radius);
                using var grad = new System.Drawing.Drawing2D.LinearGradientBrush(Bounds,
                    Theme.Mix(bg, Color.White, 0.12f), Theme.Mix(bg, t.Accent2, 0.35f), 0f);
                g.FillPath(grad, path);
            }
            else if (bg.A > 0)
                Gfx.FillRound(g, Bounds, radius, bg);
            if (Style == ButtonStyle.Secondary && enabled)
                Gfx.StrokeRound(g, Bounds, radius, Theme.WithAlpha(Color.White, 24));

            if ((Style == ButtonStyle.Subtle || Style == ButtonStyle.WindowClose) && Hover > 0 && enabled)
                fore = Blend(fore, Style == ButtonStyle.WindowClose ? Color.White : t.Text, Hover);

            string text = Text();
            bool hasIcon = Icon != null || DrawIcon != null;
            Font font = Gfx.Semibold(FontSize);
            float textW = string.IsNullOrEmpty(text) ? 0 : Gfx.Measure(g, text, font);
            float gap = hasIcon && textW > 0 ? 8 : 0;
            float iconW = hasIcon ? IconSize : 0;
            float total = iconW + gap + textW;
            float x = Bounds.X + (Bounds.Width - total) / 2f;
            float cy = Bounds.Y + Bounds.Height / 2f;

            if (hasIcon)
            {
                var iconRect = new RectangleF(x, cy - IconSize / 2f, IconSize, IconSize);
                Color ic = enabled ? IconColor ?? fore : t.TextMuted;
                if (DrawIcon != null)
                    DrawIcon(g, iconRect, ic);
                else
                    Gfx.Glyph(g, Icon!, IconSize, ic, RectangleF.Inflate(iconRect, 2, 2));
            }
            if (textW > 0)
                Gfx.Text(g, text, font, fore, new RectangleF(x + iconW + gap, Bounds.Y, textW + 2, Bounds.Height));
        }

        public override void MouseUp(Point p, bool inside)
        {
            if (inside && Enabled)
                Click?.Invoke();
        }

        public static Color Blend(Color a, Color b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    internal sealed class NavWidget : Widget
    {
        public string Icon = "";
        public string Text = "";
        public Func<bool> Selected = () => false;
        public Action? Click;

        public override void Paint(Graphics g, Theme t)
        {
            bool selected = Selected();
            Color bg = selected ? t.Control : ButtonWidget.Blend(Color.Transparent, Theme.WithAlpha(t.Control, 160), Hover);
            if (bg.A > 0)
                Gfx.FillRound(g, Bounds, 8, bg);
            if (selected)
                Gfx.FillRound(g, new RectangleF(Bounds.X, Bounds.Y + 11, 3, Bounds.Height - 22), 1.5f, t.Accent);

            Color fore = selected ? t.Text : ButtonWidget.Blend(t.TextDim, t.Text, Hover);
            Gfx.Glyph(g, Icon, 16, selected ? t.Accent : fore, new RectangleF(Bounds.X + 14, Bounds.Y, 22, Bounds.Height));
            Gfx.Text(g, Text, selected ? Gfx.Semibold(14) : Gfx.Font(14), fore,
                new RectangleF(Bounds.X + 46, Bounds.Y, Bounds.Width - 50, Bounds.Height));
        }

        public override void MouseUp(Point p, bool inside)
        {
            if (inside)
                Click?.Invoke();
        }
    }

    /// <summary>A label row with an on/off switch on the right. The whole row is clickable.</summary>
    internal sealed class ToggleWidget : Widget
    {
        public string Label = "";
        public string? Description;
        public Func<bool> Get = () => false;
        public Action<bool>? Set;
        private float _knob = -1;

        public override void Paint(Graphics g, Theme t)
        {
            bool on = Get();
            bool enabled = Enabled;
            float target = on ? 1f : 0f;
            if (_knob < 0) _knob = target;
            _knob += (target - _knob) * 0.45f;
            if (Math.Abs(_knob - target) < 0.02f) _knob = target;

            Color labelColor = enabled ? t.Text : t.TextMuted;
            if (Description == null)
            {
                Gfx.Text(g, Label, Gfx.Font(14), labelColor, new RectangleF(Bounds.X, Bounds.Y, Bounds.Width - 60, Bounds.Height));
            }
            else
            {
                Gfx.Text(g, Label, Gfx.Font(14), labelColor, new RectangleF(Bounds.X, Bounds.Y + 2, Bounds.Width - 60, 20));
                Gfx.Text(g, Description, Gfx.Font(12), t.TextMuted, new RectangleF(Bounds.X, Bounds.Y + 22, Bounds.Width - 60, 18));
            }

            var track = new RectangleF(Bounds.Right - 44, Bounds.Y + Bounds.Height / 2f - 11, 44, 22);
            Color trackOff = ButtonWidget.Blend(t.Control, t.ControlHover, Hover);
            Color trackOn = ButtonWidget.Blend(t.Accent, t.AccentHover, Hover);
            Color trackColor = ButtonWidget.Blend(trackOff, trackOn, _knob);
            if (!enabled) trackColor = Theme.WithAlpha(trackColor, 110);
            Gfx.FillRound(g, track, 11, trackColor);
            if (_knob < 0.5f)
                Gfx.StrokeRound(g, track, 11, Theme.WithAlpha(t.TextMuted, (int)(160 * (1 - _knob * 2))));

            float knobSize = 14 + 2 * _knob;
            float kx = track.X + 4 + (track.Width - 8 - knobSize) * _knob;
            Color knobColor = ButtonWidget.Blend(t.TextDim, t.OnAccent, _knob);
            using var brush = new SolidBrush(enabled ? knobColor : t.TextMuted);
            g.FillEllipse(brush, kx, track.Y + (track.Height - knobSize) / 2f, knobSize, knobSize);
        }

        public bool IsAnimating => _knob >= 0 && Math.Abs(_knob - (Get() ? 1f : 0f)) > 0.001f;

        public override void MouseUp(Point p, bool inside)
        {
            if (inside && Enabled)
                Set?.Invoke(!Get());
        }
    }

    internal sealed class SliderWidget : Widget
    {
        public string Label = "";
        public string Suffix = "%";
        public int Min;
        public int Max = 100;
        public Func<int> Get = () => 0;
        public Action<int>? Set;
        public Action? Committed;
        public int? DefaultValue;

        private RectangleF Track => new(Bounds.X + 2, Bounds.Bottom - 16, Bounds.Width - 4, 4);

        public override void Paint(Graphics g, Theme t)
        {
            int value = Math.Clamp(Get(), Min, Max);
            Gfx.Text(g, Label, Gfx.Font(14), t.Text, new RectangleF(Bounds.X, Bounds.Y, Bounds.Width - 70, 22));
            Gfx.Text(g, $"{value}{Suffix}", Gfx.Semibold(14), Pressed ? t.Accent : t.TextDim,
                new RectangleF(Bounds.Right - 80, Bounds.Y, 80, 22), Gfx.Right);

            var track = Track;
            float ratio = Max == Min ? 0 : (value - Min) / (float)(Max - Min);
            Gfx.FillRound(g, track, 2, t.Control);
            if (DefaultValue is int def && def > Min && def < Max)
            {
                float dx = track.X + track.Width * (def - Min) / (Max - Min);
                using var tick = new SolidBrush(t.TextMuted);
                g.FillRectangle(tick, dx - 0.75f, track.Y - 4, 1.5f, track.Height + 8);
            }
            if (ratio > 0)
                Gfx.FillRound(g, new RectangleF(track.X, track.Y, track.Width * ratio, track.Height), 2, t.Accent);

            float kx = track.X + track.Width * ratio;
            float ky = track.Y + track.Height / 2f;
            float outer = 9 + Hover * 1.5f;
            Gfx.Dot(g, new PointF(kx, ky), outer, t.Control);
            using (var pen = new Pen(Theme.WithAlpha(Color.White, 25), 1f))
                g.DrawEllipse(pen, kx - outer, ky - outer, outer * 2, outer * 2);
            Gfx.Dot(g, new PointF(kx, ky), Pressed ? 4.5f : 5f + Hover, t.Accent);
        }

        public override void MouseDown(Point p) => SetFromX(p.X);
        public override void MouseDrag(Point p) => SetFromX(p.X);

        public override void MouseUp(Point p, bool inside) => Committed?.Invoke();

        private void SetFromX(int x)
        {
            var track = Track;
            float ratio = Math.Clamp((x - track.X) / track.Width, 0f, 1f);
            int value = (int)Math.Round(Min + ratio * (Max - Min));
            if (value != Get())
                Set?.Invoke(value);
        }
    }

    /// <summary>Row of mutually exclusive options (like a radio group).</summary>
    internal sealed class SegmentedWidget : Widget
    {
        public string[] Options = Array.Empty<string>();
        public Func<int> Get = () => 0;
        public Action<int>? Set;
        private int _hoverIndex = -1;
        private float _pos = -1;

        public override void Paint(Graphics g, Theme t)
        {
            bool enabled = Enabled;
            Gfx.FillRound(g, Bounds, 8, t.Background);
            Gfx.StrokeRound(g, Bounds, 8, t.Border);
            if (Options.Length == 0)
                return;

            float segW = (Bounds.Width - 6) / (float)Options.Length;
            int selected = Math.Clamp(Get(), 0, Options.Length - 1);
            if (_pos < 0) _pos = selected;
            _pos += (selected - _pos) * 0.4f;
            if (Math.Abs(_pos - selected) < 0.01f) _pos = selected;

            var pill = new RectangleF(Bounds.X + 3 + segW * _pos, Bounds.Y + 3, segW, Bounds.Height - 6);
            Gfx.FillRound(g, pill, 6, enabled ? t.Accent : t.Control);

            for (int i = 0; i < Options.Length; i++)
            {
                var r = new RectangleF(Bounds.X + 3 + segW * i, Bounds.Y + 3, segW, Bounds.Height - 6);
                if (i == _hoverIndex && i != selected && enabled)
                    Gfx.FillRound(g, r, 6, Theme.WithAlpha(t.Control, (int)(200 * Hover)));
                Color fore = !enabled ? t.TextMuted
                    : i == selected ? t.OnAccent
                    : i == _hoverIndex ? t.Text : t.TextDim;
                Gfx.Text(g, Options[i], i == selected ? Gfx.Semibold(13) : Gfx.Font(13), fore, r, Gfx.Center);
            }
        }

        public bool IsAnimating => _pos >= 0 && Math.Abs(_pos - Get()) > 0.001f;

        public void TrackHover(Point p)
        {
            _hoverIndex = Bounds.Contains(p) && Options.Length > 0
                ? Math.Clamp((int)((p.X - Bounds.X - 3) / ((Bounds.Width - 6) / (float)Options.Length)), 0, Options.Length - 1)
                : -1;
        }

        public override void MouseUp(Point p, bool inside)
        {
            if (!inside || !Enabled || Options.Length == 0)
                return;
            TrackHover(p);
            if (_hoverIndex >= 0 && _hoverIndex != Get())
                Set?.Invoke(_hoverIndex);
        }
    }

    /// <summary>Round color swatch (theme picker).</summary>
    internal sealed class SwatchWidget : Widget
    {
        public Color Color;
        public Color? Color2;
        public Func<bool> Selected = () => false;
        public Action? Click;

        public override void Paint(Graphics g, Theme t)
        {
            float cx = Bounds.X + Bounds.Width / 2f, cy = Bounds.Y + Bounds.Height / 2f;
            float r = Bounds.Width / 2f - 4 + Hover;
            if (Selected())
            {
                using var ring = new Pen(t.Text, 2f);
                g.DrawEllipse(ring, cx - r - 3, cy - r - 3, (r + 3) * 2, (r + 3) * 2);
            }
            if (Color2 is { } c2)
            {
                var box = new RectangleF(cx - r, cy - r, r * 2, r * 2);
                using var grad = new System.Drawing.Drawing2D.LinearGradientBrush(box, Color, c2, 45f);
                g.FillEllipse(grad, box);
            }
            else
                Gfx.Dot(g, new PointF(cx, cy), r, Color);
        }

        public override void MouseUp(Point p, bool inside)
        {
            if (inside)
                Click?.Invoke();
        }
    }
}

namespace DualSenseApp.Ui
{
    /// <summary>Closed state of a drop-down list; MainForm shows the open list as a popup.</summary>
    internal sealed class DropdownWidget : Widget
    {
        public Func<string> Text = () => "";
        public Func<IReadOnlyList<string>> Items = () => Array.Empty<string>();
        public Func<int> SelectedIndex = () => -1;
        public Action<int>? Select;
        public Action<DropdownWidget>? Open;
        public bool IsOpen;

        public override void Paint(Graphics g, Theme t)
        {
            Color bg = ButtonWidget.Blend(t.Control, t.ControlHover, IsOpen ? 1f : Hover);
            Gfx.FillRound(g, Bounds, 10, bg);
            Gfx.StrokeRound(g, Bounds, 10, IsOpen ? t.Accent : Theme.WithAlpha(Color.White, 16));
            Gfx.Text(g, Text(), Gfx.Semibold(14), t.Text,
                new RectangleF(Bounds.X + 14, Bounds.Y, Bounds.Width - 44, Bounds.Height));
            Gfx.Glyph(g, Gfx.IconChevronDown, 11, t.TextDim,
                new RectangleF(Bounds.Right - 32, Bounds.Y, 22, Bounds.Height));
        }

        public override void MouseUp(Point p, bool inside)
        {
            if (inside)
                Open?.Invoke(this);
        }
    }
}
