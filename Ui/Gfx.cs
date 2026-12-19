using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace DualSenseApp.Ui
{
    /// <summary>Drawing helpers shared by the owner-drawn UI (fonts, shapes, icons).</summary>
    internal static class Gfx
    {
        // Icon glyphs shared by Segoe Fluent Icons (Windows 11) and Segoe MDL2 Assets (Windows 10).
        public const string IconHome = "\uE80F";
        public const string IconSettings = "\uE713";
        public const string IconDrivers = "\uE964";
        public const string IconGamepad = "\uE7FC";
        public const string IconMinimize = "\uE921";
        public const string IconClose = "\uE8BB";
        public const string IconGlobe = "\uE774";
        public const string IconChevronLeft = "\uE76B";
        public const string IconChevronRight = "\uE76C";
        public const string IconCheck = "\uE73E";
        public const string IconWarning = "\uE7BA";
        public const string IconDownload = "\uE896";
        public const string IconRefresh = "\uE72C";
        public const string IconColor = "\uE790";
        public const string IconPlug = "\uE83E";
        public const string IconPause = "\uE769";
        public const string IconKeyboard = "\uE765";
        public const string IconFolder = "\uE838";
        public const string IconSave = "\uE74E";
        public const string IconDelete = "\uE74D";
        public const string IconChevronDown = "\uE70D";
        public const string IconReset = "\uE777";

        // Declared before the font fields below: static fields initialize in order.
        private static readonly Dictionary<string, string> FamilyCache = new();

        public static readonly string IconFamily = PickFamily("Segoe Fluent Icons", "Segoe MDL2 Assets");

        public enum Weight { Regular, Medium, SemiBold, Bold, ExtraBold }

        // Segoe UI Variable (Windows 11 system font, made for screens) with Segoe UI as the Windows 10 fallback.
        private static readonly string TextFamily = PickFamily("Segoe UI Variable Text", "Segoe UI");
        private static readonly string TextSemibold = PickFamily("Segoe UI Variable Text Semibold", "Segoe UI Semibold");
        private static readonly string DisplayFamily = PickFamily("Segoe UI Variable Display", "Segoe UI");
        private static readonly string DisplaySemibold = PickFamily("Segoe UI Variable Display Semib", "Segoe UI Semibold");
        private static readonly Dictionary<(Weight, bool, float), Font> FontCache = new();
        private static readonly Dictionary<(string, float), Font> SystemFontCache = new();

        public static readonly StringFormat Left = new(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces
        };

        public static readonly StringFormat Center = new(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };

        public static readonly StringFormat Right = new(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };

        public static readonly StringFormat Wrap = new(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Near,
            Trimming = StringTrimming.EllipsisWord
        };

        /// <summary>Body text. Sizes are logical pixels.</summary>
        public static Font Font(float px, FontStyle style = FontStyle.Regular, bool display = false)
            => Get(Weight.Regular, px, display);

        /// <summary>Labels and titles; <paramref name="display"/> uses the cut tuned for large headings.</summary>
        public static Font Semibold(float px, bool display = false)
            => Get(Weight.SemiBold, px, display);

        public static Font Get(Weight weight, float px, bool display = false)
        {
            // Nothing smaller than 13 px: small grey text on a dark background is hard to read.
            float size = MathF.Round(Math.Max(13f, px * 1.06f) * 2f) / 2f;
            var key = (weight, display, size);
            lock (FontCache)
            {
                if (FontCache.TryGetValue(key, out var cached))
                    return cached;
                string family = weight switch
                {
                    Weight.Regular or Weight.Medium => display ? DisplayFamily : TextFamily,
                    Weight.SemiBold => display ? DisplaySemibold : TextSemibold,
                    _ => display ? DisplayFamily : TextFamily
                };
                FontStyle style = weight >= Weight.Bold ? FontStyle.Bold : FontStyle.Regular;
                var font = new Font(family, size, style, GraphicsUnit.Pixel);
                FontCache[key] = font;
                return font;
            }
        }

        public static Font Icon(float px)
        {
            var key = (IconFamily, px);
            lock (SystemFontCache)
            {
                if (!SystemFontCache.TryGetValue(key, out var font))
                {
                    font = new Font(IconFamily, px, FontStyle.Regular, GraphicsUnit.Pixel);
                    SystemFontCache[key] = font;
                }
                return font;
            }
        }

        private static string PickFamily(string preferred, string fallback)
        {
            lock (FamilyCache)
            {
                string key = preferred + "|" + fallback;
                if (FamilyCache.TryGetValue(key, out var cached))
                    return cached;
                using var installed = new InstalledFontCollection();
                bool found = installed.Families.Any(f => string.Equals(f.Name, preferred, StringComparison.OrdinalIgnoreCase));
                string result = found ? preferred : fallback;
                FamilyCache[key] = result;
                return result;
            }
        }

        public static void Setup(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color fill)
        {
            using var path = RoundRect(r, radius);
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
        }

        public static void StrokeRound(Graphics g, RectangleF r, float radius, Color color, float width = 1f)
        {
            float inset = width / 2f;
            using var path = RoundRect(RectangleF.Inflate(r, -inset, -inset), radius);
            using var pen = new Pen(color, width);
            g.DrawPath(pen, path);
        }

        public static void Card(Graphics g, Rectangle r, Theme t)
        {
            FillRound(g, r, 12, t.Surface);
            StrokeRound(g, r, 12, t.Border);
        }

        public static void Text(Graphics g, string text, Font font, Color color, RectangleF r, StringFormat? format = null)
        {
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, r, format ?? Left);
        }

        public static void Text(Graphics g, string text, Font font, Color color, float x, float y)
        {
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, x, y, StringFormat.GenericTypographic);
        }

        public static float Measure(Graphics g, string text, Font font)
            => g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width;

        public static void Glyph(Graphics g, string glyph, float px, Color color, RectangleF r)
        {
            using var brush = new SolidBrush(color);
            g.DrawString(glyph, Icon(px), brush, r, Center);
        }

        public static void Dot(Graphics g, PointF c, float radius, Color color)
        {
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, c.X - radius, c.Y - radius, radius * 2, radius * 2);
        }

        // ── Brand marks ─────────────────────────────────────────────────────
        // Path data from Simple Icons (CC0), 24×24 view box.
        private const string GitHubPath =
            "M12 .297c-6.63 0-12 5.373-12 12 0 5.303 3.438 9.8 8.205 11.385.6.113.82-.258.82-.577 0-.285-.01-1.04-.015-2.04-3.338.724-4.042-1.61-4.042-1.61C4.422 18.07 3.633 17.7 3.633 17.7c-1.087-.744.084-.729.084-.729 1.205.084 1.838 1.236 1.838 1.236 1.07 1.835 2.809 1.305 3.495.998.108-.776.417-1.305.76-1.605-2.665-.3-5.466-1.332-5.466-5.93 0-1.31.465-2.38 1.235-3.22-.135-.303-.54-1.523.105-3.176 0 0 1.005-.322 3.3 1.23.96-.267 1.98-.399 3-.405 1.02.006 2.04.138 3 .405 2.28-1.552 3.285-1.23 3.285-1.23.645 1.653.24 2.873.12 3.176.765.84 1.23 1.91 1.23 3.22 0 4.61-2.805 5.625-5.475 5.92.42.36.81 1.096.81 2.22 0 1.606-.015 2.896-.015 3.286 0 .315.21.69.825.57C20.565 22.092 24 17.592 24 12.297c0-6.627-5.373-12-12-12";

        private const string DiscordPath =
            "M20.317 4.3698a19.7913 19.7913 0 00-4.8851-1.5152.0741.0741 0 00-.0785.0371c-.211.3753-.4447.8648-.6083 1.2495-1.8447-.2762-3.68-.2762-5.4868 0-.1636-.3933-.4058-.8742-.6177-1.2495a.077.077 0 00-.0785-.037 19.7363 19.7363 0 00-4.8852 1.515.0699.0699 0 00-.0321.0277C.5334 9.0458-.319 13.5799.0992 18.0578a.0824.0824 0 00.0312.0561c2.0528 1.5076 4.0413 2.4228 5.9929 3.0294a.0777.0777 0 00.0842-.0276c.4616-.6304.8731-1.2952 1.226-1.9942a.076.076 0 00-.0416-.1057c-.6528-.2476-1.2743-.5495-1.8722-.8923a.077.077 0 01-.0076-.1277c.1258-.0943.2517-.1923.3718-.2914a.0743.0743 0 01.0776-.0105c3.9278 1.7933 8.18 1.7933 12.0614 0a.0739.0739 0 01.0785.0095c.1202.099.246.1981.3728.2924a.077.077 0 01-.0066.1276 12.2986 12.2986 0 01-1.873.8914.0766.0766 0 00-.0407.1067c.3604.698.7719 1.3628 1.225 1.9932a.076.076 0 00.0842.0286c1.961-.6067 3.9495-1.5219 6.0023-3.0294a.077.077 0 00.0313-.0552c.5004-5.177-.8382-9.6739-3.5485-13.6604a.061.061 0 00-.0312-.0286zM8.02 15.3312c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9555-2.4189 2.157-2.4189 1.2108 0 2.1757 1.0952 2.1568 2.419 0 1.3332-.9555 2.4189-2.1569 2.4189zm7.9748 0c-1.1825 0-2.1569-1.0857-2.1569-2.419 0-1.3332.9554-2.4189 2.1569-2.4189 1.2108 0 2.1757 1.0952 2.1568 2.419 0 1.3332-.946 2.4189-2.1568 2.4189Z";

        private static readonly Lazy<GraphicsPath> GitHubMark = new(() => SvgPath.Parse(GitHubPath));
        private static readonly Lazy<GraphicsPath> DiscordMark = new(() => SvgPath.Parse(DiscordPath));

        public static readonly Color DiscordBlurple = Color.FromArgb(88, 101, 242);
        public static readonly Color YouTubeRed = Color.FromArgb(255, 0, 51);

        public static void DrawGitHub(Graphics g, RectangleF r, Color color) => DrawMark(g, GitHubMark.Value, r, color);

        public static void DrawDiscord(Graphics g, RectangleF r, Color color) => DrawMark(g, DiscordMark.Value, r, color);

        public static void DrawYouTube(Graphics g, RectangleF r, Color playColor)
        {
            float w = r.Width, h = r.Width * 0.7f;
            var body = new RectangleF(r.X, r.Y + (r.Height - h) / 2f, w, h);
            FillRound(g, body, h * 0.28f, YouTubeRed);
            float cx = body.X + w / 2f, cy = body.Y + h / 2f, s = h * 0.26f;
            using var brush = new SolidBrush(playColor);
            g.FillPolygon(brush, new[]
            {
                new PointF(cx - s * 0.75f, cy - s),
                new PointF(cx - s * 0.75f, cy + s),
                new PointF(cx + s * 1.05f, cy)
            });
        }

        public static void DrawWebsite(Graphics g, RectangleF r, Color color)
            => Glyph(g, IconGlobe, r.Height * 0.95f, color, r);

        private static void DrawMark(Graphics g, GraphicsPath mark, RectangleF r, Color color)
        {
            var state = g.Save();
            try
            {
                float s = Math.Min(r.Width, r.Height) / 24f;
                g.TranslateTransform(r.X + (r.Width - 24 * s) / 2f, r.Y + (r.Height - 24 * s) / 2f);
                g.ScaleTransform(s, s);
                using var brush = new SolidBrush(color);
                g.FillPath(brush, mark);
            }
            finally
            {
                g.Restore(state);
            }
        }
    }

    /// <summary>
    /// Minimal SVG path-data parser (M, L, H, V, C, S, Q, T, A, Z, absolute and
    /// relative). Arcs are approximated by straight segments, which is invisible
    /// for the tiny corner arcs found in icon paths.
    /// </summary>
    internal static class SvgPath
    {
        public static GraphicsPath Parse(string d)
        {
            var path = new GraphicsPath(FillMode.Alternate);
            var tokens = Tokenize(d);
            int i = 0;
            char cmd = 'M';
            PointF cur = PointF.Empty, start = PointF.Empty, lastCtrl = PointF.Empty;
            char prevCmd = ' ';

            float Num() => tokens[i++].Value;
            bool HasNum() => i < tokens.Count && !tokens[i].IsCommand;

            while (i < tokens.Count)
            {
                if (tokens[i].IsCommand)
                    cmd = tokens[i++].Command;
                bool rel = char.IsLower(cmd);
                PointF Abs(float x, float y) => rel ? new PointF(cur.X + x, cur.Y + y) : new PointF(x, y);

                switch (char.ToUpperInvariant(cmd))
                {
                    case 'M':
                    {
                        var p = Abs(Num(), Num());
                        path.StartFigure();
                        cur = start = p;
                        cmd = rel ? 'l' : 'L'; // following pairs are implicit line-tos
                        break;
                    }
                    case 'L':
                    {
                        var p = Abs(Num(), Num());
                        path.AddLine(cur, p);
                        cur = p;
                        break;
                    }
                    case 'H':
                    {
                        float x = Num();
                        var p = new PointF(rel ? cur.X + x : x, cur.Y);
                        path.AddLine(cur, p);
                        cur = p;
                        break;
                    }
                    case 'V':
                    {
                        float y = Num();
                        var p = new PointF(cur.X, rel ? cur.Y + y : y);
                        path.AddLine(cur, p);
                        cur = p;
                        break;
                    }
                    case 'C':
                    {
                        var c1 = Abs(Num(), Num());
                        var c2 = Abs(Num(), Num());
                        var p = Abs(Num(), Num());
                        path.AddBezier(cur, c1, c2, p);
                        lastCtrl = c2;
                        cur = p;
                        break;
                    }
                    case 'S':
                    {
                        var c1 = "CcSs".Contains(prevCmd)
                            ? new PointF(2 * cur.X - lastCtrl.X, 2 * cur.Y - lastCtrl.Y)
                            : cur;
                        var c2 = Abs(Num(), Num());
                        var p = Abs(Num(), Num());
                        path.AddBezier(cur, c1, c2, p);
                        lastCtrl = c2;
                        cur = p;
                        break;
                    }
                    case 'Q':
                    {
                        var q = Abs(Num(), Num());
                        var p = Abs(Num(), Num());
                        AddQuad(path, cur, q, p);
                        lastCtrl = q;
                        cur = p;
                        break;
                    }
                    case 'T':
                    {
                        var q = "QqTt".Contains(prevCmd)
                            ? new PointF(2 * cur.X - lastCtrl.X, 2 * cur.Y - lastCtrl.Y)
                            : cur;
                        var p = Abs(Num(), Num());
                        AddQuad(path, cur, q, p);
                        lastCtrl = q;
                        cur = p;
                        break;
                    }
                    case 'A':
                    {
                        Num(); Num(); Num(); // rx, ry, rotation
                        Num(); Num();        // large-arc and sweep flags (split by the tokenizer)
                        var p = Abs(Num(), Num());
                        path.AddLine(cur, p);
                        cur = p;
                        break;
                    }
                    case 'Z':
                        path.CloseFigure();
                        cur = start;
                        break;
                    default:
                        i++;
                        break;
                }
                prevCmd = cmd;

                if (char.ToUpperInvariant(cmd) == 'Z' && HasNum())
                    cmd = 'L';
            }
            return path;
        }

        private static void AddQuad(GraphicsPath path, PointF p0, PointF q, PointF p)
        {
            var c1 = new PointF(p0.X + 2f / 3f * (q.X - p0.X), p0.Y + 2f / 3f * (q.Y - p0.Y));
            var c2 = new PointF(p.X + 2f / 3f * (q.X - p.X), p.Y + 2f / 3f * (q.Y - p.Y));
            path.AddBezier(p0, c1, c2, p);
        }

        private readonly record struct Token(bool IsCommand, char Command, float Value);

        private static List<Token> Tokenize(string d)
        {
            var list = new List<Token>();
            int i = 0;
            int argIndex = 0; // position inside the current arc argument list
            char current = ' ';
            while (i < d.Length)
            {
                char c = d[i];
                if (char.IsLetter(c) && c != 'e' && c != 'E')
                {
                    list.Add(new Token(true, c, 0));
                    current = c;
                    argIndex = 0;
                    i++;
                    continue;
                }
                if (char.IsWhiteSpace(c) || c == ',')
                {
                    i++;
                    continue;
                }

                // Arc flags (4th and 5th arguments) are single characters '0' or '1'.
                if ((current == 'a' || current == 'A') && (argIndex % 7 == 3 || argIndex % 7 == 4) && (c == '0' || c == '1'))
                {
                    list.Add(new Token(false, ' ', c - '0'));
                    argIndex++;
                    i++;
                    continue;
                }

                int startIndex = i;
                if (c is '-' or '+')
                    i++;
                bool dot = false, exp = false;
                while (i < d.Length)
                {
                    char ch = d[i];
                    if (char.IsDigit(ch)) { i++; continue; }
                    if (ch == '.' && !dot && !exp) { dot = true; i++; continue; }
                    if ((ch == 'e' || ch == 'E') && !exp)
                    {
                        exp = true; i++;
                        if (i < d.Length && d[i] is '-' or '+') i++;
                        continue;
                    }
                    break;
                }
                if (i == startIndex)
                {
                    i++;
                    continue;
                }
                list.Add(new Token(false, ' ', float.Parse(d.AsSpan(startIndex, i - startIndex), NumberStyles.Float, CultureInfo.InvariantCulture)));
                argIndex++;
            }
            return list;
        }
    }
}
