using System.Drawing;
using System.Drawing.Drawing2D;

namespace DualSenseApp.Ui
{
    /// <summary>
    /// Per-theme animated background: ambient glow, particles and animated
    /// borders. Coordinates are logical pixels; time is driven by real elapsed
    /// time so speed does not depend on the frame rate.
    /// </summary>
    internal sealed class EffectLayer
    {
        private struct Particle
        {
            public float X, Y, VX, VY, Size, Life, MaxLife, Rot, VRot, Phase;
            public int Kind;
        }

        private readonly List<Particle> _particles = new();
        private readonly Random _rng = new();
        private readonly int _width;
        private readonly int _height;
        private Theme? _theme;
        private float _time;
        private float _spawnAccumulator;
        private float _shootTimer = 4f;

        public EffectLayer(int width, int height)
        {
            _width = width;
            _height = height;
        }

        public float Time => _time;

        public void SetTheme(Theme theme)
        {
            if (_theme == theme)
                return;
            _theme = theme;
            _particles.Clear();
            // Pre-fill so the screen is not empty right after switching.
            for (int i = 0; i < TargetCount(theme.Effect); i++)
                _particles.Add(Spawn(theme.Effect, initial: true));
        }

        private static int TargetCount(ThemeEffect e) => e switch
        {
            ThemeEffect.Rain => 120,
            ThemeEffect.Embers => 110,
            ThemeEffect.Snow => 140,
            ThemeEffect.Petals => 55,
            ThemeEffect.Stars => 160,
            _ => 50
        };

        public void Update(float dt)
        {
            if (_theme == null)
                return;
            dt = Math.Min(dt, 0.1f);
            _time += dt;
            var effect = _theme.Effect;

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life += dt;
                switch (effect)
                {
                    case ThemeEffect.Embers:
                        p.VX += MathF.Sin(_time * 2.2f + p.Phase) * 18f * dt;
                        break;
                    case ThemeEffect.Snow:
                    case ThemeEffect.Petals:
                        p.VX = MathF.Sin(_time * 0.9f + p.Phase) * (effect == ThemeEffect.Petals ? 30f : 14f);
                        break;
                }
                p.X += p.VX * dt;
                p.Y += p.VY * dt;
                p.Rot += p.VRot * dt;

                bool dead = p.Life > p.MaxLife || p.Y < -40 || p.Y > _height + 40 || p.X < -60 || p.X > _width + 60;
                if (dead)
                    _particles.RemoveAt(i);
                else
                    _particles[i] = p;
            }

            int target = TargetCount(effect);
            _spawnAccumulator += dt * target / 2.5f;
            while (_particles.Count < target && _spawnAccumulator >= 1f)
            {
                _particles.Add(Spawn(effect, initial: false));
                _spawnAccumulator -= 1f;
            }
            if (_particles.Count >= target)
                _spawnAccumulator = 0;

            if (effect == ThemeEffect.Stars)
            {
                _shootTimer -= dt;
                if (_shootTimer <= 0)
                {
                    _particles.Add(new Particle
                    {
                        Kind = 9,
                        X = R(100, _width),
                        Y = R(-10, _height * 0.35f),
                        VX = -R(520, 760),
                        VY = R(160, 260),
                        MaxLife = 1.1f,
                        Size = R(60, 110)
                    });
                    _shootTimer = 1.8f + (float)_rng.NextDouble() * 3f;
                }
            }
        }

        private float R(float min, float max) => min + (float)_rng.NextDouble() * (max - min);

        private Particle Spawn(ThemeEffect effect, bool initial)
        {
            var p = new Particle { Phase = R(0, MathF.Tau), Rot = R(0, 360) };
            switch (effect)
            {
                case ThemeEffect.Rain:
                    bool petal = _rng.NextDouble() < 0.18;
                    p.Kind = petal ? 1 : 0;
                    p.X = R(-40, _width + 40);
                    p.Y = initial ? R(0, _height) : R(-60, -10);
                    p.VY = petal ? R(28, 50) : R(420, 640);
                    p.VX = petal ? R(-20, 20) : -p.VY * 0.08f;
                    p.Size = petal ? R(6, 11) : R(18, 36);
                    p.VRot = R(-60, 60);
                    p.MaxLife = 30;
                    break;
                case ThemeEffect.Embers:
                    p.X = R(0, _width);
                    p.Y = initial ? R(_height * 0.2f, _height) : _height + R(0, 20);
                    p.VY = -R(40, 120);
                    p.VX = R(-12, 12);
                    p.Size = R(1.8f, 4.4f);
                    p.MaxLife = R(4, 9);
                    if (initial) p.Life = R(0, p.MaxLife * 0.6f);
                    break;
                case ThemeEffect.Snow:
                    p.Kind = _rng.NextDouble() < 0.12 ? 1 : 0; // 1 = crystal
                    p.X = R(0, _width);
                    p.Y = initial ? R(0, _height) : R(-30, -5);
                    p.VY = p.Kind == 1 ? R(22, 38) : R(26, 70);
                    p.Size = p.Kind == 1 ? R(7, 13) : R(1.5f, 3.6f);
                    p.VRot = R(-30, 30);
                    p.MaxLife = 60;
                    break;
                case ThemeEffect.Petals:
                    p.X = R(-20, _width);
                    p.Y = initial ? R(0, _height) : R(-30, -5);
                    p.VY = R(30, 60);
                    p.Size = R(7, 13);
                    p.VRot = R(-90, 90);
                    p.MaxLife = 60;
                    break;
                case ThemeEffect.Stars:
                    p.X = R(0, _width);
                    p.Y = R(0, _height);
                    p.Size = R(0.8f, 2.4f);
                    p.MaxLife = 1e9f;
                    break;
            }
            return p;
        }

        // ── Drawing ───────────────────────────────────────────────────────

        /// <summary>Background fill plus the theme's ambient glow.</summary>
        public void DrawBackground(Graphics g, Theme t, bool animated)
        {
            using (var bg = new SolidBrush(t.Background))
                g.FillRectangle(bg, -2, -2, _width + 4, _height + 4);

            float pulse = animated ? 0.5f + 0.5f * MathF.Sin(_time * 0.8f) : 0.5f;
            switch (t.Effect)
            {
                case ThemeEffect.Embers:
                {
                    float flicker = animated ? 0.75f + 0.25f * Noise(_time * 3f) : 0.8f;
                    Glow(g, new RectangleF(-200, _height - 260, _width + 400, 520), t.Glow, (int)(70 * flicker));
                    break;
                }
                case ThemeEffect.Snow:
                    Glow(g, new RectangleF(-200, -300, _width + 400, 520), t.Glow, (int)(40 + 14 * pulse));
                    break;
                case ThemeEffect.Rain:
                    // Moon-like glow in the top right, as on the site's banner.
                    Glow(g, new RectangleF(_width - 520, -300, 760, 620), t.Glow, (int)(48 + 10 * pulse));
                    break;
                default:
                    Glow(g, new RectangleF(_width - 600, -320, 900, 640), t.Glow, (int)(34 + 10 * pulse));
                    break;
            }
        }

        /// <summary>Cheap per-frame ambience on top of the cached background.</summary>
        public void DrawAmbient(Graphics g, Theme t)
        {
            if (t.Effect == ThemeEffect.Embers)
            {
                // Flickering heat at the bottom of the window.
                float flicker = 0.6f + 0.4f * Noise(_time * 3.2f);
                var band = new RectangleF(0, _height - 220, _width, 222);
                using var heat = new LinearGradientBrush(band, Color.Transparent, Theme.WithAlpha(t.Accent, (int)(46 * flicker)), 90f);
                g.FillRectangle(heat, band);
            }
            else if (t.Effect == ThemeEffect.Snow)
            {
                // Slow aurora-like shimmer at the top.
                float k = 0.5f + 0.5f * MathF.Sin(_time * 0.6f);
                var band = new RectangleF(0, 0, _width, 180);
                using var shimmer = new LinearGradientBrush(band, Theme.WithAlpha(t.Accent2, (int)(18 + 16 * k)), Color.Transparent, 90f);
                g.FillRectangle(shimmer, band);
            }
        }

        private static void Glow(Graphics g, RectangleF r, Color color, int alpha)
        {
            using var path = new GraphicsPath();
            path.AddEllipse(r);
            using var brush = new PathGradientBrush(path)
            {
                CenterColor = Theme.WithAlpha(color, alpha),
                SurroundColors = new[] { Theme.WithAlpha(color, 0) }
            };
            g.FillEllipse(brush, r);
        }

        private static float Noise(float x)
            => 0.5f + 0.25f * MathF.Sin(x * 1.7f) + 0.15f * MathF.Sin(x * 3.9f + 1.3f) + 0.1f * MathF.Sin(x * 7.3f + 2.1f);

        public void DrawParticles(Graphics g, Theme t)
        {
            switch (t.Effect)
            {
                case ThemeEffect.Rain: DrawRain(g, t); break;
                case ThemeEffect.Embers: DrawEmbers(g, t); break;
                case ThemeEffect.Snow: DrawSnow(g, t); break;
                case ThemeEffect.Petals: DrawPetals(g, t); break;
                case ThemeEffect.Stars: DrawStars(g, t); break;
            }
        }

        private void DrawRain(Graphics g, Theme t)
        {
            using var pen = new Pen(Theme.WithAlpha(Theme.Mix(t.Accent, Color.White, 0.2f), 135), 1.4f);
            foreach (var p in _particles)
            {
                if (p.Kind == 0)
                {
                    float len = p.Size;
                    g.DrawLine(pen, p.X, p.Y, p.X + p.VX / p.VY * len, p.Y + len);
                }
                else
                {
                    DrawPetal(g, p, Theme.WithAlpha(Theme.Mix(t.Accent, Color.White, 0.25f), 210));
                }
            }
        }

        private void DrawEmbers(Graphics g, Theme t)
        {
            foreach (var p in _particles)
            {
                float life = p.Life / p.MaxLife;
                float fade = life < 0.1f ? life / 0.1f : 1f - (life - 0.1f) / 0.9f;
                float flicker = 0.7f + 0.3f * MathF.Sin(_time * 14f + p.Phase * 5f);
                // White-yellow when young, orange, then deep red as it cools.
                Color c = life < 0.35f
                    ? Theme.Mix(Color.FromArgb(255, 236, 150), t.Accent2, life / 0.35f)
                    : Theme.Mix(t.Accent2, Color.FromArgb(200, 30, 10), (life - 0.35f) / 0.65f);
                int a = (int)(230 * fade * flicker);
                Gfx.Dot(g, new PointF(p.X, p.Y), p.Size * 3.6f, Theme.WithAlpha(c, a / 5));
                Gfx.Dot(g, new PointF(p.X, p.Y), p.Size, Theme.WithAlpha(c, a));
            }
        }

        private void DrawSnow(Graphics g, Theme t)
        {
            Color flake = Theme.Mix(t.Accent2, Color.White, 0.6f);
            using var pen = new Pen(Theme.WithAlpha(flake, 220), 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            foreach (var p in _particles)
            {
                if (p.Kind == 0)
                {
                    Gfx.Dot(g, new PointF(p.X, p.Y), p.Size, Theme.WithAlpha(flake, Math.Min(255, (int)(130 + p.Size * 35))));
                    continue;
                }
                // Six-armed ice crystal.
                for (int arm = 0; arm < 6; arm++)
                {
                    float ang = (p.Rot + arm * 60) * MathF.PI / 180f;
                    float ex = p.X + MathF.Cos(ang) * p.Size, ey = p.Y + MathF.Sin(ang) * p.Size;
                    g.DrawLine(pen, p.X, p.Y, ex, ey);
                    float mx = p.X + MathF.Cos(ang) * p.Size * 0.55f, my = p.Y + MathF.Sin(ang) * p.Size * 0.55f;
                    float b1 = ang + 0.7f, b2 = ang - 0.7f, bl = p.Size * 0.3f;
                    g.DrawLine(pen, mx, my, mx + MathF.Cos(b1) * bl, my + MathF.Sin(b1) * bl);
                    g.DrawLine(pen, mx, my, mx + MathF.Cos(b2) * bl, my + MathF.Sin(b2) * bl);
                }
            }
        }

        private void DrawPetals(Graphics g, Theme t)
        {
            foreach (var p in _particles)
            {
                Color c = Theme.Mix(t.Accent, t.Accent2, 0.5f + 0.5f * MathF.Sin(p.Phase));
                DrawPetal(g, p, Theme.WithAlpha(c, 225));
            }
        }

        private static void DrawPetal(Graphics g, Particle p, Color color)
        {
            var state = g.Save();
            g.TranslateTransform(p.X, p.Y);
            g.RotateTransform(p.Rot);
            // Squash on one axis to fake the petal turning in 3D.
            float flip = 0.35f + 0.65f * MathF.Abs(MathF.Sin(p.Rot * MathF.PI / 180f * 1.3f));
            g.ScaleTransform(1f, flip);
            using var path = new GraphicsPath();
            path.AddBezier(-p.Size, 0, -p.Size * 0.4f, -p.Size * 0.7f, p.Size * 0.6f, -p.Size * 0.6f, p.Size, 0);
            path.AddBezier(p.Size, 0, p.Size * 0.6f, p.Size * 0.6f, -p.Size * 0.4f, p.Size * 0.7f, -p.Size, 0);
            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
            g.Restore(state);
        }

        private void DrawStars(Graphics g, Theme t)
        {
            foreach (var p in _particles)
            {
                if (p.Kind == 9)
                {
                    float life = p.Life / p.MaxLife;
                    int a = (int)(200 * MathF.Sin(life * MathF.PI));
                    float len = p.Size;
                    float nx = p.VX / MathF.Sqrt(p.VX * p.VX + p.VY * p.VY), ny = p.VY / MathF.Sqrt(p.VX * p.VX + p.VY * p.VY);
                    using var brush = new LinearGradientBrush(new PointF(p.X, p.Y), new PointF(p.X - nx * len, p.Y - ny * len),
                        Theme.WithAlpha(Color.White, a), Theme.WithAlpha(t.Accent2, 0));
                    using var pen = new Pen(brush, 1.6f);
                    g.DrawLine(pen, p.X, p.Y, p.X - nx * len, p.Y - ny * len);
                    continue;
                }
                float tw = 0.35f + 0.65f * (0.5f + 0.5f * MathF.Sin(_time * (1.2f + p.Size) + p.Phase));
                Gfx.Dot(g, new PointF(p.X, p.Y), p.Size, Theme.WithAlpha(p.Phase > 5 ? t.Accent2 : Color.White, (int)(210 * tw)));
            }
        }

        /// <summary>
        /// Animated borders: a soft base line plus a moving highlight whose look
        /// depends on the theme (flickering fire, icy sheen, electric crawl…).
        /// </summary>
        public void DrawBorders(Graphics g, Theme t, IEnumerable<(RectangleF Rect, float Radius)> shapes, bool animated)
        {
            float time = animated ? _time : 0f;
            var bounds = new RectangleF(0, 0, _width, _height);

            foreach (var (rect, radius) in shapes)
            {
                using var path = Gfx.RoundRect(RectangleF.Inflate(rect, -0.5f, -0.5f), radius);
                if (!animated)
                {
                    using var plain = new Pen(t.Border, 1f);
                    g.DrawPath(plain, path);
                    continue;
                }

                // Highlight band sweeping diagonally across the window.
                float period = t.Effect switch
                {
                    ThemeEffect.Embers => 2.2f,
                    ThemeEffect.Snow => 3.8f,
                    _ => 4f
                };
                float phase = (time / period) % 1f;
                float span = _width + _height;
                float offset = -span * 0.5f + phase * span * 2f;

                using var brush = new LinearGradientBrush(
                    new PointF(offset - 260, 0), new PointF(offset + 260, _height * 0.6f),
                    Color.Transparent, Color.Transparent);
                Color hi = t.Effect switch
                {
                    ThemeEffect.Embers => Theme.Mix(t.Accent2, Color.FromArgb(255, 240, 180), 0.4f),
                    ThemeEffect.Snow => Color.FromArgb(235, 250, 255),
                    _ => Theme.Mix(t.Accent, Color.White, 0.35f)
                };
                int hiAlpha = t.Effect == ThemeEffect.Embers && animated
                    ? (int)(150 + 90 * Noise(time * 4f + rect.X * 0.01f))
                    : 255;
                brush.InterpolationColors = new ColorBlend
                {
                    Colors = new[]
                    {
                        Theme.WithAlpha(t.Accent, 110),
                        Theme.WithAlpha(t.Accent, 110),
                        Theme.WithAlpha(hi, Math.Clamp(hiAlpha, 0, 255)),
                        Theme.WithAlpha(t.Accent, 110),
                        Theme.WithAlpha(t.Accent, 110)
                    },
                    Positions = new[] { 0f, 0.3f, 0.5f, 0.7f, 1f }
                };
                brush.WrapMode = WrapMode.TileFlipX;

                // Neutral base so the border is visible everywhere.
                using (var basePen = new Pen(Theme.WithAlpha(t.Border, 255), 1f))
                    g.DrawPath(basePen, path);
                // Soft glow that travels with the highlight, then the crisp line.
                using (var glowBrush = new LinearGradientBrush(
                    new PointF(offset - 260, 0), new PointF(offset + 260, _height * 0.6f),
                    Color.Transparent, Color.Transparent))
                {
                    glowBrush.InterpolationColors = new ColorBlend
                    {
                        Colors = new[]
                        {
                            Theme.WithAlpha(hi, 0), Theme.WithAlpha(hi, 0), Theme.WithAlpha(hi, 90),
                            Theme.WithAlpha(hi, 0), Theme.WithAlpha(hi, 0)
                        },
                        Positions = new[] { 0f, 0.36f, 0.5f, 0.64f, 1f }
                    };
                    glowBrush.WrapMode = WrapMode.TileFlipX;
                    using var glow = new Pen(glowBrush, 5f);
                    g.DrawPath(glow, path);
                }
                using (var pen = new Pen(brush, 1.6f))
                    g.DrawPath(pen, path);
            }
        }
    }
}
