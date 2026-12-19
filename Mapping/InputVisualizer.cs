using System.Drawing;
using System.Drawing.Drawing2D;
using DualSenseApp.Hid;
using DualSenseApp.Ui;

namespace DualSenseApp.Mapping
{
    /// <summary>
    /// Draws a generic gamepad silhouette with live input. The pad is laid out in
    /// a 560×300 design space and scaled into the target rectangle; trigger bars
    /// sit on both sides.
    /// </summary>
    public static class InputVisualizer
    {
        private const float DesignW = 560f;
        private const float DesignH = 300f;
        private static readonly Lazy<GraphicsPath> Body = new(CreateBody);
        private static readonly Lazy<GraphicsPath> XboxBody = new(CreateXboxBody);

        private static readonly Color XboxA = Color.FromArgb(108, 196, 74);
        private static readonly Color XboxB = Color.FromArgb(238, 72, 72);
        private static readonly Color XboxX = Color.FromArgb(64, 148, 238);
        private static readonly Color XboxY = Color.FromArgb(244, 196, 48);

        public static void Draw(Graphics g, Rectangle area, PadState pad, Theme t, bool xbox = false)
        {
            float scale = Math.Min((area.Height) / DesignH, (area.Width - 240) / DesignW);
            float w = DesignW * scale, h = DesignH * scale;
            float ox = area.X + (area.Width - w) / 2f;
            float oy = area.Y + (area.Height - h) / 2f;

            // Trigger bars outside the silhouette.
            float barH = Math.Min(160, area.Height - 70);
            float barY = area.Y + (area.Height - barH) / 2f - 6;
            DrawTrigger(g, new RectangleF(area.X + 40, barY, 16, barH), xbox ? "LT" : "L2", pad.L2, t);
            DrawTrigger(g, new RectangleF(area.Right - 56, barY, 16, barH), xbox ? "RT" : "R2", pad.R2, t);
            DrawStickReadout(g, new RectangleF(area.X + 76, barY + barH / 2f - 22, 70, 44), pad.LX, pad.LY, t, left: true);
            DrawStickReadout(g, new RectangleF(area.Right - 146, barY + barH / 2f - 22, 70, 44), pad.RX, pad.RY, t, left: false);

            var state = g.Save();
            try
            {
                g.TranslateTransform(ox, oy);
                g.ScaleTransform(scale, scale);
                if (xbox)
                    DrawXboxPad(g, pad, t);
                else
                    DrawPad(g, pad, t);
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static void DrawPad(Graphics g, PadState pad, Theme t)
        {
            Color idle = Theme.Mix(t.Surface, Color.White, 0.10f);
            Color glyph = t.TextDim;

            // Bumpers behind the body.
            DrawShape(g, Gfx.RoundRect(new RectangleF(96, 14, 104, 30), 12), pad.L1, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(360, 14, 104, 30), 12), pad.R1, idle, t);
            Label(g, "L1", new RectangleF(96, 0, 104, 16), pad.L1, t);
            Label(g, "R1", new RectangleF(360, 0, 104, 16), pad.R1, t);

            // Body.
            using (var bodyBrush = new LinearGradientBrush(new RectangleF(0, 30, DesignW, 270),
                       Theme.Mix(t.Surface, Color.White, 0.06f), Theme.Mix(t.Surface, Color.Black, 0.15f), 90f))
                g.FillPath(bodyBrush, Body.Value);
            using (var bodyPen = new Pen(Theme.Mix(t.Border, Color.White, 0.08f), 1.6f))
                g.DrawPath(bodyPen, Body.Value);

            // Touchpad.
            var tp = new RectangleF(206, 48, 148, 80);
            using (var tpPath = Gfx.RoundRect(tp, 10))
            {
                using var tpBrush = new SolidBrush(pad.TouchpadClick ? Theme.WithAlpha(t.Accent, 90) : Theme.Mix(t.Surface, Color.Black, 0.2f));
                g.FillPath(tpBrush, tpPath);
                using var tpPen = new Pen(pad.TouchpadClick ? t.Accent : Theme.Mix(t.Border, Color.White, 0.05f), 1.4f);
                g.DrawPath(tpPen, tpPath);
            }
            DrawTouch(g, tp, pad.Touch1Active, pad.Touch1X, pad.Touch1Y, t.Accent);
            DrawTouch(g, tp, pad.Touch2Active, pad.Touch2X, pad.Touch2Y, Theme.Mix(t.Accent, Color.White, 0.5f));

            // Create / Options.
            DrawShape(g, Gfx.RoundRect(new RectangleF(180, 54, 12, 26), 6), pad.Create, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(368, 54, 12, 26), 6), pad.Options, idle, t);

            // D-pad.
            var c = new PointF(140, 122);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X - 11, c.Y - 40, 22, 30), 5), pad.DpadUp, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X - 11, c.Y + 10, 22, 30), 5), pad.DpadDown, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X - 40, c.Y - 11, 30, 22), 5), pad.DpadLeft, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X + 10, c.Y - 11, 30, 22), 5), pad.DpadRight, idle, t);

            // Face buttons.
            var f = new PointF(420, 122);
            const float spread = 31, radius = 15;
            DrawFace(g, new PointF(f.X, f.Y - spread), radius, FaceGlyph.Triangle, pad.Triangle, idle, glyph, t);
            DrawFace(g, new PointF(f.X + spread, f.Y), radius, FaceGlyph.Circle, pad.Circle, idle, glyph, t);
            DrawFace(g, new PointF(f.X, f.Y + spread), radius, FaceGlyph.Cross, pad.Cross, idle, glyph, t);
            DrawFace(g, new PointF(f.X - spread, f.Y), radius, FaceGlyph.Square, pad.Square, idle, glyph, t);

            // Sticks.
            DrawStick(g, new PointF(204, 192), pad.LX, pad.LY, pad.L3, idle, t);
            DrawStick(g, new PointF(356, 192), pad.RX, pad.RY, pad.R3, idle, t);

            // PS + mute.
            using (var ps = new GraphicsPath())
            {
                ps.AddEllipse(268, 160, 24, 24);
                DrawShape(g, ps, pad.Ps, idle, t);
            }
            DrawShape(g, Gfx.RoundRect(new RectangleF(266, 196, 28, 9), 4.5f), pad.Mute, idle, t);
        }

        private static void DrawShape(Graphics g, GraphicsPath path, bool pressed, Color idle, Theme t)
        {
            using (path)
            {
                using var brush = new SolidBrush(pressed ? t.Accent : idle);
                g.FillPath(brush, path);
                if (pressed)
                {
                    using var glow = new Pen(Theme.WithAlpha(t.Accent, 70), 5f);
                    g.DrawPath(glow, path);
                }
            }
        }

        private static void Label(Graphics g, string text, RectangleF r, bool pressed, Theme t)
            => Gfx.Text(g, text, Gfx.Semibold(11), pressed ? t.Accent : t.TextMuted, r, Gfx.Center);

        private enum FaceGlyph { Triangle, Circle, Cross, Square }

        private static void DrawFace(Graphics g, PointF c, float r, FaceGlyph kind, bool pressed, Color idle, Color glyph, Theme t)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(c.X - r, c.Y - r, r * 2, r * 2);
                DrawShape(g, (GraphicsPath)path.Clone(), pressed, idle, t);
            }

            using var pen = new Pen(pressed ? t.OnAccent : glyph, 2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            float s = r * 0.46f;
            switch (kind)
            {
                case FaceGlyph.Triangle:
                    g.DrawPolygon(pen, new[]
                    {
                        new PointF(c.X, c.Y - s), new PointF(c.X + s, c.Y + s * 0.75f), new PointF(c.X - s, c.Y + s * 0.75f)
                    });
                    break;
                case FaceGlyph.Circle:
                    g.DrawEllipse(pen, c.X - s, c.Y - s, s * 2, s * 2);
                    break;
                case FaceGlyph.Cross:
                    g.DrawLine(pen, c.X - s, c.Y - s, c.X + s, c.Y + s);
                    g.DrawLine(pen, c.X + s, c.Y - s, c.X - s, c.Y + s);
                    break;
                case FaceGlyph.Square:
                    g.DrawRectangle(pen, c.X - s * 0.85f, c.Y - s * 0.85f, s * 1.7f, s * 1.7f);
                    break;
            }
        }

        private static void DrawStick(Graphics g, PointF c, int rawX, int rawY, bool pressed, Color idle, Theme t)
        {
            const float well = 32, thumb = 19, travel = 13;
            using (var wellBrush = new SolidBrush(Theme.Mix(t.Surface, Color.Black, 0.35f)))
                g.FillEllipse(wellBrush, c.X - well, c.Y - well, well * 2, well * 2);
            using (var wellPen = new Pen(pressed ? t.Accent : Theme.Mix(t.Border, Color.White, 0.05f), pressed ? 2.4f : 1.4f))
                g.DrawEllipse(wellPen, c.X - well, c.Y - well, well * 2, well * 2);

            float nx = Math.Clamp((rawX - 128) / 127f, -1f, 1f);
            float ny = Math.Clamp((rawY - 128) / 127f, -1f, 1f);
            float mag = MathF.Sqrt(nx * nx + ny * ny);
            if (mag > 1f) { nx /= mag; ny /= mag; }
            var p = new PointF(c.X + nx * travel, c.Y + ny * travel);

            bool moved = mag > 0.12f;
            using (var thumbBrush = new SolidBrush(pressed ? t.Accent : Theme.Mix(idle, Color.White, 0.08f)))
                g.FillEllipse(thumbBrush, p.X - thumb, p.Y - thumb, thumb * 2, thumb * 2);
            using (var ring = new Pen(moved ? t.Accent : Theme.WithAlpha(Color.Black, 60), moved ? 2.2f : 1.2f))
                g.DrawEllipse(ring, p.X - thumb + 5, p.Y - thumb + 5, (thumb - 5) * 2, (thumb - 5) * 2);
        }

        private static void DrawTouch(Graphics g, RectangleF tp, bool active, int x, int y, Color color)
        {
            if (!active)
                return;
            float px = tp.X + Math.Clamp(x, 0, 1919) / 1919f * tp.Width;
            float py = tp.Y + Math.Clamp(y, 0, 1079) / 1079f * tp.Height;
            Gfx.Dot(g, new PointF(px, py), 9, Theme.WithAlpha(color, 60));
            Gfx.Dot(g, new PointF(px, py), 4.5f, color);
        }

        private static void DrawTrigger(Graphics g, RectangleF r, string label, int value, Theme t)
        {
            int v = Math.Clamp(value, 0, 255);
            Gfx.Text(g, label, Gfx.Semibold(12), v > 8 ? t.Accent : t.TextDim, new RectangleF(r.X - 20, r.Y - 24, r.Width + 40, 16), Gfx.Center);
            Gfx.FillRound(g, r, r.Width / 2f, t.Control);
            float fill = r.Height * v / 255f;
            if (fill > 1)
            {
                var fr = new RectangleF(r.X, r.Bottom - fill, r.Width, fill);
                using var path = Gfx.RoundRect(fr, Math.Min(r.Width / 2f, fill / 2f));
                using var brush = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2),
                    Theme.Mix(t.Accent, Color.White, 0.25f), t.Accent, 90f);
                g.FillPath(brush, path);
            }
            Gfx.Text(g, $"{v * 100 / 255}%", Gfx.Font(12), t.TextMuted, new RectangleF(r.X - 20, r.Bottom + 8, r.Width + 40, 16), Gfx.Center);
        }

        private static void DrawStickReadout(Graphics g, RectangleF r, int x, int y, Theme t, bool left)
        {
            var fmt = left ? Gfx.Left : Gfx.Right;
            Gfx.Text(g, left ? "LEFT" : "RIGHT", Gfx.Semibold(10), t.TextMuted, new RectangleF(r.X, r.Y, r.Width, 14), fmt);
            Gfx.Text(g, $"X {x,3}", Gfx.Font(12), t.TextDim, new RectangleF(r.X, r.Y + 15, r.Width, 15), fmt);
            Gfx.Text(g, $"Y {y,3}", Gfx.Font(12), t.TextDim, new RectangleF(r.X, r.Y + 30, r.Width, 15), fmt);
        }

        /// <summary>Xbox-style layout: offset sticks, colored A/B/X/Y, View/Menu and Guide.</summary>
        private static void DrawXboxPad(Graphics g, PadState pad, Theme t)
        {
            Color idle = Theme.Mix(t.Surface, Color.White, 0.10f);

            DrawShape(g, Gfx.RoundRect(new RectangleF(92, 18, 112, 28), 13), pad.L1, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(356, 18, 112, 28), 13), pad.R1, idle, t);
            Label(g, "LB", new RectangleF(92, 2, 112, 16), pad.L1, t);
            Label(g, "RB", new RectangleF(356, 2, 112, 16), pad.R1, t);

            using (var bodyBrush = new LinearGradientBrush(new RectangleF(0, 30, DesignW, 270),
                       Theme.Mix(t.Surface, Color.White, 0.06f), Theme.Mix(t.Surface, Color.Black, 0.15f), 90f))
                g.FillPath(bodyBrush, XboxBody.Value);
            using (var bodyPen = new Pen(Theme.Mix(t.Border, Color.White, 0.08f), 1.6f))
                g.DrawPath(bodyPen, XboxBody.Value);

            // Guide button with a soft ring.
            using (var guide = new GraphicsPath())
            {
                guide.AddEllipse(264, 52, 32, 32);
                DrawShape(g, guide, pad.Ps, idle, t);
            }
            using (var ring = new Pen(pad.Ps ? t.OnAccent : t.TextDim, 2f))
                g.DrawEllipse(ring, 272, 60, 16, 16);

            // View (left) and Menu (right).
            DrawRoundButton(g, new PointF(242, 122), 11, pad.Create, idle, t, menu: false);
            DrawRoundButton(g, new PointF(318, 122), 11, pad.Options, idle, t, menu: true);

            // Left stick high, D-pad low (offset layout).
            DrawStick(g, new PointF(146, 118), pad.LX, pad.LY, pad.L3, idle, t);
            var c = new PointF(214, 196);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X - 10, c.Y - 34, 20, 26), 4), pad.DpadUp, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X - 10, c.Y + 8, 20, 26), 4), pad.DpadDown, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X - 34, c.Y - 10, 26, 20), 4), pad.DpadLeft, idle, t);
            DrawShape(g, Gfx.RoundRect(new RectangleF(c.X + 8, c.Y - 10, 26, 20), 4), pad.DpadRight, idle, t);

            DrawStick(g, new PointF(346, 196), pad.RX, pad.RY, pad.R3, idle, t);

            var f = new PointF(418, 118);
            const float spread = 30, radius = 15;
            DrawLetter(g, new PointF(f.X, f.Y - spread), radius, "Y", XboxY, pad.Triangle, idle);
            DrawLetter(g, new PointF(f.X + spread, f.Y), radius, "B", XboxB, pad.Circle, idle);
            DrawLetter(g, new PointF(f.X, f.Y + spread), radius, "A", XboxA, pad.Cross, idle);
            DrawLetter(g, new PointF(f.X - spread, f.Y), radius, "X", XboxX, pad.Square, idle);
        }

        private static void DrawLetter(Graphics g, PointF c, float r, string letter, Color color, bool pressed, Color idle)
        {
            using (var brush = new SolidBrush(pressed ? color : idle))
                g.FillEllipse(brush, c.X - r, c.Y - r, r * 2, r * 2);
            if (pressed)
            {
                using var glow = new Pen(Theme.WithAlpha(color, 80), 5f);
                g.DrawEllipse(glow, c.X - r, c.Y - r, r * 2, r * 2);
            }
            Gfx.Text(g, letter, Gfx.Get(Gfx.Weight.ExtraBold, 15), pressed ? Color.FromArgb(20, 20, 24) : color,
                new RectangleF(c.X - r, c.Y - r + 1, r * 2, r * 2), Gfx.Center);
        }

        private static void DrawRoundButton(Graphics g, PointF c, float r, bool pressed, Color idle, Theme t, bool menu)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(c.X - r, c.Y - r, r * 2, r * 2);
                DrawShape(g, path, pressed, idle, t);
            }
            using var pen = new Pen(pressed ? t.OnAccent : t.TextDim, 1.4f);
            if (menu)
            {
                for (int i = -1; i <= 1; i++)
                    g.DrawLine(pen, c.X - 4.5f, c.Y + i * 3.2f, c.X + 4.5f, c.Y + i * 3.2f);
            }
            else
            {
                g.DrawRectangle(pen, c.X - 5, c.Y - 4, 6.5f, 5.5f);
                g.DrawRectangle(pen, c.X - 1.5f, c.Y - 1.5f, 6.5f, 5.5f);
            }
        }

        private static GraphicsPath CreateXboxBody()
        {
            PointF M(float x, float y) => new(DesignW - x, y);
            var p = new GraphicsPath();
            p.StartFigure();
            p.AddBezier(new PointF(280, 40), new PointF(250, 40), new PointF(230, 36), new PointF(196, 36));
            p.AddBezier(new PointF(196, 36), new PointF(136, 34), new PointF(86, 44), new PointF(66, 84));
            p.AddBezier(new PointF(66, 84), new PointF(46, 126), new PointF(24, 204), new PointF(34, 254));
            p.AddBezier(new PointF(34, 254), new PointF(44, 294), new PointF(98, 298), new PointF(122, 264));
            p.AddBezier(new PointF(122, 264), new PointF(144, 236), new PointF(176, 230), new PointF(220, 232));
            p.AddLine(220, 232, DesignW - 220, 232);
            p.AddBezier(M(220, 232), M(176, 230), M(144, 236), M(122, 264));
            p.AddBezier(M(122, 264), M(98, 298), M(44, 294), M(34, 254));
            p.AddBezier(M(34, 254), M(24, 204), M(46, 126), M(66, 84));
            p.AddBezier(M(66, 84), M(86, 44), M(136, 34), M(196, 36));
            p.AddBezier(M(196, 36), M(230, 36), M(250, 40), new PointF(280, 40));
            p.CloseFigure();
            return p;
        }

        /// <summary>Symmetric controller outline built from cubic curves (left half mirrored).</summary>
        private static GraphicsPath CreateBody()
        {
            PointF M(float x, float y) => new(DesignW - x, y);
            var p = new GraphicsPath();
            p.StartFigure();
            p.AddLine(280, 34, 168, 34);
            p.AddBezier(new PointF(168, 34), new PointF(120, 34), new PointF(78, 42), new PointF(62, 78));
            p.AddBezier(new PointF(62, 78), new PointF(44, 120), new PointF(22, 200), new PointF(28, 250));
            p.AddBezier(new PointF(28, 250), new PointF(34, 292), new PointF(86, 302), new PointF(112, 272));
            p.AddBezier(new PointF(112, 272), new PointF(132, 250), new PointF(150, 226), new PointF(186, 220));
            p.AddLine(186, 220, DesignW - 186, 220);
            p.AddBezier(M(186, 220), M(150, 226), M(132, 250), M(112, 272));
            p.AddBezier(M(112, 272), M(86, 302), M(34, 292), M(28, 250));
            p.AddBezier(M(28, 250), M(22, 200), M(44, 120), M(62, 78));
            p.AddBezier(M(62, 78), M(78, 42), M(120, 34), M(168, 34));
            p.CloseFigure();
            return p;
        }
    }
}
