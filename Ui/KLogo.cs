using System.Drawing;
using System.Drawing.Drawing2D;

namespace DualSenseApp.Ui
{
    /// <summary>
    /// The "K" brand mark, drawn as vectors in a 512×512 design space.
    /// Animated: the three strokes slide in (intro), then a light sheen sweeps
    /// across the mark every few seconds.
    /// </summary>
    internal static class KLogo
    {
        public const int IntroMs = 950;
        public const int SheenPeriodMs = 6500;
        public const int SheenMs = 1000;

        // Same geometry as Tools/Make-Icon.ps1.
        private static readonly PointF[] Light = { new(148, 114), new(222, 114), new(193, 247), new(110, 338) };
        private static readonly PointF[] Main = { new(343, 114), new(432, 114), new(155, 398), new(81, 398) };
        private static readonly PointF[] Leg = { new(275, 295), new(324, 241), new(410, 398), new(320, 398) };

        public static readonly Color Background = Color.FromArgb(11, 10, 16);

        public static bool IsAnimating(long elapsedMs)
        {
            if (elapsedMs < IntroMs + 50)
                return true;
            long phase = (elapsedMs - IntroMs) % SheenPeriodMs;
            return phase < SheenMs + 50;
        }

        public static void Draw(Graphics g, RectangleF r, Theme t, long elapsedMs)
        {
            var state = g.Save();
            try
            {
                using var bgPath = Gfx.RoundRect(r, r.Width * 0.22f);
                using (var bg = new SolidBrush(Theme.Mix(Background, t.Accent, 0.05f)))
                    g.FillPath(bg, bgPath);
                using (var rim = new Pen(Theme.WithAlpha(t.Accent, 60), Math.Max(1f, r.Width / 64f)))
                    g.DrawPath(rim, bgPath);
                g.SetClip(bgPath, CombineMode.Intersect);

                float s = r.Width / 512f;
                g.TranslateTransform(r.X, r.Y);
                g.ScaleTransform(s, s);

                Color main = t.Accent;
                Color light = Theme.Mix(t.Accent, Color.White, 0.42f);
                Color leg = Theme.Mix(t.Accent, Color.White, 0.92f);

                // Intro: each stroke eases in with a small stagger.
                float pMain = Ease(elapsedMs / 520f);
                float pLight = Ease((elapsedMs - 180) / 520f);
                float pLeg = Ease((elapsedMs - 360) / 560f);

                Piece(g, Main, main, pMain, -90, 90);   // slides up-right along its axis
                Piece(g, Light, light, pLight, 0, -70); // drops in from above
                Piece(g, Leg, leg, pLeg, 60, 80);       // rises from bottom-right

                // Sheen across the finished mark.
                if (elapsedMs > IntroMs)
                {
                    long phase = (elapsedMs - IntroMs) % SheenPeriodMs;
                    if (phase < SheenMs)
                        Sheen(g, phase / (float)SheenMs);
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static void Piece(Graphics g, PointF[] poly, Color color, float p, float fromDx, float fromDy)
        {
            if (p <= 0f)
                return;
            float dx = fromDx * (1 - p), dy = fromDy * (1 - p);
            var pts = poly.Select(pt => new PointF(pt.X + dx, pt.Y + dy)).ToArray();
            using var brush = new SolidBrush(Color.FromArgb((int)(255 * Math.Clamp(p * 1.4f, 0f, 1f)), color));
            g.FillPolygon(brush, pts);
        }

        private static void Sheen(Graphics g, float p)
        {
            using var mark = new GraphicsPath();
            mark.AddPolygon(Light);
            mark.AddPolygon(Main);
            mark.AddPolygon(Leg);
            var state = g.Save();
            g.SetClip(mark, CombineMode.Intersect);

            float x = -160 + p * 800;
            var band = new[] { new PointF(x, 60), new PointF(x + 70, 60), new PointF(x - 120, 460), new PointF(x - 190, 460) };
            float alpha = MathF.Sin(p * MathF.PI); // fade in and out
            using var brush = new SolidBrush(Color.FromArgb((int)(110 * alpha), Color.White));
            g.FillPolygon(brush, band);
            g.Restore(state);
        }

        private static float Ease(float x)
        {
            x = Math.Clamp(x, 0f, 1f);
            return 1 - MathF.Pow(1 - x, 3);
        }
    }

    /// <summary>Clickable animated logo: hovering or clicking replays the intro.</summary>
    internal sealed class LogoWidget : Widget
    {
        private long _start = Environment.TickCount64;
        private bool _wasHovered;

        public long Elapsed => Environment.TickCount64 - _start;
        public bool IsAnimating => KLogo.IsAnimating(Elapsed);

        public void Replay() => _start = Environment.TickCount64;

        public override void Paint(Graphics g, Theme t)
        {
            if (Hovered && !_wasHovered && Elapsed > KLogo.IntroMs)
                Replay();
            _wasHovered = Hovered;
            KLogo.Draw(g, Bounds, t, Elapsed);
        }

        public override void MouseUp(Point p, bool inside)
        {
            if (inside)
                Replay();
        }
    }
}
