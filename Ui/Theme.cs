using System.Drawing;

namespace DualSenseApp.Ui
{
    /// <summary>Animated background effect that belongs to a theme.</summary>
    public enum ThemeEffect
    {
        Rain,     // Kirito: soft rain streaks and drifting petals, like kirito1337.org
        Embers,   // Inferno: rising fire sparks and a warm glow
        Snow,     // Glacier: falling snow and ice crystals
        Petals,   // Sakura: falling cherry petals
        Stars     // Midnight: twinkling stars and shooting stars
    }

    /// <summary>
    /// Dark color scheme with its own animated effect. The first theme follows
    /// the kirito1337.org palette and is the default.
    /// </summary>
    public sealed class Theme
    {
        public string Name { get; private init; } = "";
        public string EffectName { get; private init; } = "";
        public ThemeEffect Effect { get; private init; }
        public Color Accent { get; private init; }
        public Color Accent2 { get; private init; }
        public Color AccentHover { get; private init; }
        public Color OnAccent { get; private init; }
        public Color Background { get; private init; }
        public Color Glow { get; private init; }
        public Color Sidebar { get; private init; }
        public Color Surface { get; private init; }
        public Color SurfaceHover { get; private init; }
        public Color Control { get; private init; }
        public Color ControlHover { get; private init; }
        public Color Border { get; private init; }
        public Color Text { get; private init; }
        public Color TextDim { get; private init; }
        public Color TextMuted { get; private init; }

        public static readonly Color Success = Color.FromArgb(76, 195, 138);
        public static readonly Color Warning = Color.FromArgb(232, 176, 74);
        public static readonly Color Danger = Color.FromArgb(255, 99, 105);

        /// <summary>Card fill, slightly see-through so the effect shows behind it.</summary>
        public Color CardFill => WithAlpha(Surface, 208);

        private static Theme Make(string name, string effectName, ThemeEffect effect, Color accent, Color accent2,
            Color background, Color glow, Color? onAccent = null)
        {
            return new Theme
            {
                Name = name,
                EffectName = effectName,
                Effect = effect,
                Accent = accent,
                Accent2 = accent2,
                AccentHover = Mix(accent, Color.White, 0.16f),
                OnAccent = onAccent ?? (Luminance(accent) > 0.55f ? Mix(background, Color.Black, 0.3f) : Color.White),
                Background = background,
                Glow = glow,
                Sidebar = Mix(background, Color.Black, 0.25f),
                Surface = Mix(background, Color.White, 0.045f),
                SurfaceHover = Mix(background, Color.White, 0.07f),
                Control = Mix(Mix(background, Color.White, 0.10f), accent, 0.06f),
                ControlHover = Mix(Mix(background, Color.White, 0.15f), accent, 0.08f),
                Border = Mix(Mix(background, Color.White, 0.11f), accent, 0.05f),
                Text = Color.FromArgb(249, 248, 255),
                TextDim = Color.FromArgb(196, 192, 210),
                TextMuted = Color.FromArgb(146, 144, 158),
            };
        }

        public static readonly Theme[] All =
        {
            // kirito1337.org: #0a090f background, #bb97ff accent, #c7a6ff → #af84ff gradient.
            Make("Kirito", "Night rain", ThemeEffect.Rain,
                Color.FromArgb(187, 151, 255), Color.FromArgb(175, 132, 255),
                Color.FromArgb(10, 9, 15), Color.FromArgb(120, 80, 220), Color.FromArgb(23, 12, 41)),
            Make("Inferno", "Fire embers", ThemeEffect.Embers,
                Color.FromArgb(255, 98, 46), Color.FromArgb(255, 176, 56),
                Color.FromArgb(13, 8, 7), Color.FromArgb(255, 70, 20)),
            Make("Glacier", "Snow & ice", ThemeEffect.Snow,
                Color.FromArgb(96, 186, 255), Color.FromArgb(178, 232, 255),
                Color.FromArgb(6, 10, 16), Color.FromArgb(60, 150, 255), Color.FromArgb(6, 18, 34)),
            Make("Sakura", "Cherry petals", ThemeEffect.Petals,
                Color.FromArgb(255, 118, 176), Color.FromArgb(255, 172, 206),
                Color.FromArgb(14, 8, 12), Color.FromArgb(255, 80, 150)),
            Make("Midnight", "Starfield", ThemeEffect.Stars,
                Color.FromArgb(214, 218, 236), Color.FromArgb(140, 160, 255),
                Color.FromArgb(7, 8, 13), Color.FromArgb(90, 110, 200), Color.FromArgb(14, 16, 26)),
        };

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return Color.FromArgb(
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static Color WithAlpha(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c.R, c.G, c.B);

        public static float Luminance(Color c) => (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f;
    }
}
