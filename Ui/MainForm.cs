using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using DualSenseApp.Config;
using DualSenseApp.Engine;
using DualSenseApp.Hid;
using DualSenseApp.Mapping;
using DualSenseApp.Native;
using DualSenseApp.Services;

namespace DualSenseApp.Ui
{
    public sealed class MainForm : Form
    {
        // Logical layout (96 DPI). Everything is drawn in these units and scaled.
        private const int W = 1060;
        private const int H = 700;
        private const int SidebarW = 224;
        private const int ContentX = 252;
        private const int ContentW = 780;
        private const int ContentRight = ContentX + ContentW;
        private const int TitleH = 56;
        private const int ColW = 378;
        private const int Col2X = ContentX + ColW + 24;

        private const string WebsiteUrl = "https://kirito1337.org/";
        private const string DiscordUrl = "https://discord.gg/4sgq9Y5BuY";
        private const string GitHubUrl = "https://github.com/Kirito1337x";
        private const string YouTubeUrl = "https://www.youtube.com/@Kirito1337x";

        private static readonly string[] PageTitles = { "Dashboard", "Controller settings", "Drivers & app" };
        private static readonly string[] ModeNames = { "PlayStation", "Xbox 360" };
        private static readonly string[] ModeDescriptions =
        {
            "No virtual pad: games see your controller exactly as it is.",
            "Shows up as an Xbox 360 pad through ViGEmBus. Also works with any other USB or Bluetooth gamepad."
        };
        private static readonly TouchpadMode[] TouchpadOrder = { TouchpadMode.Off, TouchpadMode.Button, TouchpadMode.Mouse };

        private readonly AppConfig _config;
        private readonly ControllerEngine _engine;
        private readonly ProfileWatcher _profiles;
        private readonly System.Windows.Forms.Timer _timer = new();
        private readonly TrayService _tray;
        private readonly LogoWidget _sidebarLogo = new() { Bounds = new Rectangle(18, 18, 42, 42) };
        private readonly LogoWidget _aboutLogo = new() { Bounds = new Rectangle(ContentX + 24, 516 + 24, 112, 112) };
        private readonly bool _isWindows11 = Environment.OSVersion.Version.Build >= 22000;

        private readonly List<Widget> _chrome = new();
        private readonly List<Widget> _sidebar = new();
        private readonly List<Widget>[] _pages = { new(), new(), new() };

        private HotkeyService? _hotkeys;
        private bool _reallyExit;
        private bool _startHidden;
        private float _scale = 1f;
        private int _page;
        private Widget? _hover;
        private Widget? _pressed;
        private long _hoverSince;
        private bool _tooltipShown;
        private PadState _pad = new();
        private int _padHash;
        private string _statusSignature = "";
        private bool _hidHideInstalled;
        private long _lastHidHideCheck;

        // Rendering: cached background + cached UI layer, composited with the animated effect every frame.
        private readonly EffectLayer _effects = new(W, H);
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly List<(RectangleF Rect, float Radius)> _cards = new();
        private long _lastEffectMs;
        private Bitmap? _background;
        private Theme? _backgroundTheme;
        private Bitmap? _uiLayer;
        private bool _uiDirty = true;

        // Open drop-down list (drawn above everything).
        private DropdownWidget? _openDropdown;
        private int _popupHover = -1;
        private bool _swallowMouseUp;

        public MainForm(bool startMinimized = false)
        {
            _config = ConfigStore.Load();
            _engine = new ControllerEngine(_config);
            _profiles = new ProfileWatcher(_config);
            _hidHideInstalled = HidHideService.Installed;

            Text = "DS4Kiri";
            Icon = LoadAppIcon();
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            _effects.SetTheme(CurrentTheme);
            BackColor = CurrentTheme.Background;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            UpdateScale();

            BuildChrome();
            BuildSidebar();
            BuildDashboard();
            BuildSettings();
            BuildSystem();

            _tray = new TrayService(this, Icon, CycleMode, CycleProfile, ExitApp);
            if (startMinimized)
            {
                if (_config.MinimizeToTray)
                    _startHidden = true;
                else
                    WindowState = FormWindowState.Minimized;
            }

            RefreshLightbar();
            _profiles.ProfileApplied += _ => ApplyActiveProfile();
            _profiles.Start();
            _engine.Start();
            _engine.ApplyHidHide();

            // The exe may have moved since "start with Windows" was turned on.
            if (_config.StartWithWindows && !StartupService.IsRegisteredForThisExe())
                StartupService.Apply(true);

            _timer.Interval = 16;
            _timer.Tick += (_, _) => Tick();
            _timer.Start();
            FormClosing += OnAppClosing;
            Deactivate += (_, _) => CloseDropdown();
        }

        private Theme CurrentTheme => Theme.All[Math.Clamp(_config.ThemeIndex, 0, Theme.All.Length - 1)];

        private IEnumerable<Widget> ActiveWidgets =>
            _chrome.Concat(_sidebar).Concat(_pages[_page]).Where(w => w.Visible);

        // ── Window plumbing ────────────────────────────────────────────────

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_MINIMIZEBOX = 0x00020000;
                const int WS_SYSMENU = 0x00080000;
                const int CS_DROPSHADOW = 0x00020000;
                var cp = base.CreateParams;
                cp.Style |= WS_MINIMIZEBOX | WS_SYSMENU; // taskbar click minimizes/restores
                cp.ClassStyle |= CS_DROPSHADOW;
                return cp;
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden)
            {
                _startHidden = false;
                if (!IsHandleCreated)
                    CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _hotkeys?.Dispose();
            _hotkeys = new HotkeyService(Handle);
            _hotkeys.Register(_config.Hotkeys);
            ApplyWindowFrame();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _hotkeys?.Dispose();
            _hotkeys = null;
            base.OnHandleDestroyed(e);
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            UpdateScale();
            Redraw();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape)
                CloseDropdown();
        }

        private void UpdateScale()
        {
            float dpi = DeviceDpi / 96f;
            Rectangle work = Screen.FromPoint(IsHandleCreated ? Bounds.Location : Cursor.Position).WorkingArea;
            float fit = Math.Min((work.Width - 24) / (float)W, (work.Height - 24) / (float)H);
            _scale = Math.Max(0.5f, Math.Min(dpi, fit));
            var size = new Size((int)Math.Round(W * _scale), (int)Math.Round(H * _scale));
            // Fixed-size window: lock min/max so Aero Snap or Win+Up cannot stretch it.
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;
            ClientSize = size;
            MinimumSize = Size;
            MaximumSize = Size;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                _sidebarLogo.Replay();
                _aboutLogo.Replay();
            }
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (WindowState == FormWindowState.Maximized)
                WindowState = FormWindowState.Normal;
        }

        private void ApplyWindowFrame()
        {
            if (!_isWindows11)
                return;
            try
            {
                int round = 2; // DWMWCP_ROUND
                NativeMethods.DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
                // With effects on, the app draws its own animated border instead (DWMWA_COLOR_NONE).
                Color b = CurrentTheme.Border;
                int colorRef = _config.EffectsEnabled ? unchecked((int)0xFFFFFFFE) : b.R | (b.G << 8) | (b.B << 16);
                NativeMethods.DwmSetWindowAttribute(Handle, 34, ref colorRef, sizeof(int));
            }
            catch { }
        }

        private Point ToLogical(Point p) => new((int)(p.X / _scale), (int)(p.Y / _scale));

        protected override void WndProc(ref Message m)
        {
            const int WM_NCHITTEST = 0x0084;
            const int HTCLIENT = 1;
            const int HTCAPTION = 2;

            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if (m.Result == (IntPtr)HTCLIENT)
                {
                    Point p = ToLogical(PointToClient(Cursor.Position));
                    if (_openDropdown != null)
                        return; // clicks close the list instead of dragging the window
                    bool overWidget = ActiveWidgets.Any(w => w.HitTest(p));
                    bool dragZone = p.X < SidebarW || p.Y < TitleH;
                    if (!overWidget && dragZone)
                        m.Result = (IntPtr)HTCAPTION;
                }
                return;
            }

            if (m.Msg == NativeMethods.WmHotkey)
            {
                int id = m.WParam.ToInt32();
                if (id == HotkeyService.IdToggleXbox) CycleMode();
                else if (id == HotkeyService.IdCycleProfile) CycleProfile();
            }
            else if (m.Msg == NativeMethods.WmShowInstance && NativeMethods.WmShowInstance != 0)
            {
                _tray.Restore();
            }

            base.WndProc(ref m);
        }

        // ── Building the UI ────────────────────────────────────────────────

        private void BuildChrome()
        {
            _chrome.Add(new ButtonWidget
            {
                Bounds = new Rectangle(W - 92, 0, 46, 36),
                Icon = Gfx.IconMinimize, IconSize = 10, Radius = 0,
                Style = ButtonStyle.Subtle, Tooltip = "Minimize",
                Click = () => WindowState = FormWindowState.Minimized
            });
            _chrome.Add(new ButtonWidget
            {
                Bounds = new Rectangle(W - 46, 0, 46, 36),
                Icon = Gfx.IconClose, IconSize = 10, Radius = 0,
                Style = ButtonStyle.WindowClose,
                TooltipWhen = () => _config.MinimizeToTray ? "Close to tray" : "Exit",
                Click = Close
            });
        }

        private void BuildSidebar()
        {
            _sidebar.Add(_sidebarLogo);
            string[] icons = { Gfx.IconHome, Gfx.IconSettings, Gfx.IconDrivers };
            for (int i = 0; i < PageTitles.Length; i++)
            {
                int index = i;
                _sidebar.Add(new NavWidget
                {
                    Bounds = new Rectangle(12, 96 + i * 44, SidebarW - 24, 40),
                    Icon = icons[i],
                    Text = i == 1 ? "Settings" : PageTitles[i],
                    Selected = () => _page == index,
                    Click = () => ShowPage(index)
                });
            }

            var links = new (string Tip, string Url, Action<Graphics, RectangleF, Color> Draw, Color? Color)[]
            {
                ("Website · kirito1337.org", WebsiteUrl, Gfx.DrawWebsite, null),
                ("Discord server", DiscordUrl, Gfx.DrawDiscord, Gfx.DiscordBlurple),
                ("GitHub", GitHubUrl, Gfx.DrawGitHub, null),
                ("YouTube", YouTubeUrl, Gfx.DrawYouTube, Color.White),
            };
            for (int i = 0; i < links.Length; i++)
            {
                var link = links[i];
                _sidebar.Add(new ButtonWidget
                {
                    Bounds = new Rectangle(16 + i * 48, H - 58, 40, 40),
                    DrawIcon = link.Draw,
                    IconColor = link.Color,
                    IconSize = 20,
                    Style = ButtonStyle.Subtle,
                    Tooltip = link.Tip,
                    Click = () => OpenLink(link.Url)
                });
            }
        }

        private Rectangle HeroCard => new(ContentX, 72, ContentW, 128);
        private Rectangle ModeCard => new(ContentX, 216, 500, 132);
        private Rectangle ProfileCard => new(ContentX + 516, 216, ContentW - 516, 132);
        private Rectangle LiveCard => new(ContentX, 364, ContentW, 312);

        private void BuildDashboard()
        {
            var page = _pages[0];
            var hero = HeroCard;
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(hero.Right - 24 - 140, hero.Y + 44, 140, 40),
                Text = () => _engine.IsPausedByUser ? "Connect" : "Disconnect",
                StyleWhen = () => _engine.IsPausedByUser ? ButtonStyle.Primary : ButtonStyle.Secondary,
                IconWhen = () => _engine.IsPausedByUser ? Gfx.IconPlug : Gfx.IconPause,
                Click = () =>
                {
                    if (_engine.IsPausedByUser) _engine.Connect();
                    else _engine.Disconnect();
                }
            });

            var mode = ModeCard;
            page.Add(new SegmentedWidget
            {
                Bounds = new Rectangle(mode.X + 20, mode.Bottom - 16 - 36, mode.Width - 40, 36),
                Options = ModeNames,
                Get = () => (int)_engine.Mode,
                Set = i => SetMode((OutputMode)i)
            });
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(mode.Right - 20 - 120, mode.Y + 14, 120, 28),
                Text = () => "Install driver",
                Icon = Gfx.IconWarning,
                IconColor = Theme.Warning,
                FontSize = 12, IconSize = 12,
                Style = ButtonStyle.Subtle,
                VisibleWhen = () => _engine.Mode != OutputMode.PlayStation && !_engine.VigemInstalled,
                Tooltip = "ViGEmBus is needed for this mode",
                Click = () => ShowPage(2)
            });

            var profile = ProfileCard;
            page.Add(ProfileDropdown(new Rectangle(profile.X + 20, profile.Y + 52, profile.Width - 40, 40)));
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(profile.Right - 20 - 30 - 6 - 30, profile.Y + 12, 30, 30),
                Icon = Gfx.IconSave, IconSize = 13, Style = ButtonStyle.Subtle,
                Tooltip = "Save profile as…",
                Click = SaveProfileAs
            });
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(profile.Right - 20 - 30, profile.Y + 12, 30, 30),
                Icon = Gfx.IconDelete, IconSize = 13, Style = ButtonStyle.Subtle,
                TooltipWhen = () => _config.Profiles.Count > 1 ? "Delete this profile" : "The last profile cannot be deleted",
                EnabledWhen = () => _config.Profiles.Count > 1,
                Click = DeleteActiveProfile
            });
        }

        private DropdownWidget ProfileDropdown(Rectangle bounds) => new()
        {
            Bounds = bounds,
            Text = () => _config.ActiveProfile.Name,
            Items = () => _config.Profiles.Select(p => p.Name).ToList(),
            SelectedIndex = ProfileIndex,
            Select = SelectProfile,
            Open = OpenDropdown,
            Tooltip = "Choose a profile"
        };

        private Rectangle SticksCard => new(ContentX, 72, ColW, 256);
        private Rectangle VibrationCard => new(ContentX, 344, ColW, 156);
        private Rectangle LightbarCard => new(ContentX, 516, ColW, 160);
        private Rectangle TriggersCard => new(Col2X, 72, ColW, 212);
        private Rectangle TouchpadCard => new(Col2X, 300, ColW, 200);
        private Rectangle ShortcutsCard => new(Col2X, 516, ColW, 160);

        private void BuildSettings()
        {
            var page = _pages[1];
            PadProfile P() => _config.ActiveProfile;

            // Profile picker in the title bar.
            page.Add(ProfileDropdown(new Rectangle(724, 12, 196, 34)));
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(926, 13, 32, 32),
                Icon = Gfx.IconSave, IconSize = 13, Style = ButtonStyle.Subtle,
                Tooltip = "Save profile as…", Click = SaveProfileAs
            });

            var sticks = SticksCard;
            page.Add(Slider(sticks, 52, "Left stick sensitivity", 10, 150, 100,
                () => P().StickSensitivityL, v => P().StickSensitivityL = v));
            page.Add(Slider(sticks, 116, "Right stick sensitivity", 10, 150, 100,
                () => P().StickSensitivityR, v => P().StickSensitivityR = v));
            page.Add(Slider(sticks, 180, "Deadzone", 0, 25, 6,
                () => P().DeadzonePercent, v => P().DeadzonePercent = v));

            var vib = VibrationCard;
            page.Add(new ToggleWidget
            {
                Bounds = new Rectangle(vib.X + 20, vib.Y + 46, vib.Width - 40, 34),
                Label = "Vibration",
                Get = () => P().VibrationEnabled,
                Set = v => { P().VibrationEnabled = v; Save(); }
            });
            var intensity = Slider(vib, 92, "Intensity", 0, 150, 100,
                () => P().VibrationIntensity, v => P().VibrationIntensity = v);
            intensity.EnabledWhen = () => P().VibrationEnabled;
            page.Add(intensity);

            var light = LightbarCard;
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(light.Right - 20 - 136, light.Y + 76, 136, 34),
                Text = () => "Choose color",
                Icon = Gfx.IconColor,
                Style = ButtonStyle.Primary,
                Click = ShowLedColorPicker
            });
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(light.Right - 20 - 136, light.Y + 116, 136, 30),
                Text = () => "Match accent",
                FontSize = 12,
                Style = ButtonStyle.Subtle,
                EnabledWhen = () => P().LightbarR >= 0,
                Tooltip = "Use the app's accent color for the light bar",
                Click = () =>
                {
                    P().LightbarR = P().LightbarG = P().LightbarB = -1;
                    RefreshLightbar();
                    Save();
                }
            });

            var trig = TriggersCard;
            string[] presets = Enum.GetNames<TriggerPreset>();
            page.Add(new SegmentedWidget
            {
                Bounds = new Rectangle(trig.X + 20, trig.Y + 72, trig.Width - 40, 34),
                Options = presets,
                Get = () => (int)P().TriggerPresetL,
                Set = i => { P().TriggerPresetL = (TriggerPreset)i; Save(); }
            });
            page.Add(new SegmentedWidget
            {
                Bounds = new Rectangle(trig.X + 20, trig.Y + 146, trig.Width - 40, 34),
                Options = presets,
                Get = () => (int)P().TriggerPresetR,
                Set = i => { P().TriggerPresetR = (TriggerPreset)i; Save(); }
            });

            var touch = TouchpadCard;
            page.Add(new SegmentedWidget
            {
                Bounds = new Rectangle(touch.X + 20, touch.Y + 72, touch.Width - 40, 34),
                Options = new[] { "Off", "Button", "Mouse" },
                Get = () => Math.Max(0, Array.IndexOf(TouchpadOrder, P().TouchpadMode)),
                Set = i => { P().TouchpadMode = TouchpadOrder[i]; Save(); }
            });
            page.Add(new SegmentedWidget
            {
                Bounds = new Rectangle(touch.X + 20, touch.Y + 146, touch.Width - 40, 34),
                Options = new[] { "Back / Select", "Guide / Home" },
                Get = () => (int)P().TouchpadClick,
                Set = i => { P().TouchpadClick = (TouchpadClick)i; Save(); },
                VisibleWhen = () => P().TouchpadMode == TouchpadMode.Button
            });
        }

        private SliderWidget Slider(Rectangle card, int y, string label, int min, int max, int def, Func<int> get, Action<int> set)
            => new()
            {
                Bounds = new Rectangle(card.X + 20, card.Y + y, card.Width - 40, 52),
                Label = label,
                Min = min,
                Max = max,
                DefaultValue = def,
                Get = get,
                Set = set,
                Committed = Save
            };

        private Rectangle VigemCard => new(ContentX, 72, ColW, 150);
        private Rectangle HidHideCard => new(ContentX, 238, ColW, 262);
        private Rectangle AppCard => new(Col2X, 72, ColW, 206);
        private Rectangle AppearanceCard => new(Col2X, 294, ColW, 206);
        private Rectangle AboutCard => new(ContentX, 516, ContentW, 160);

        private void BuildSystem()
        {
            var page = _pages[2];

            var vigem = VigemCard;
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(vigem.X + 20, vigem.Bottom - 20 - 36, 170, 36),
                Text = () => _engine.IsInstalling ? "Installing…" : "Install ViGEmBus",
                Icon = Gfx.IconDownload,
                Style = ButtonStyle.Primary,
                VisibleWhen = () => !_engine.VigemInstalled,
                EnabledWhen = () => !_engine.IsInstalling,
                Click = () => _ = InstallDriversAsync(vigem: true, hidHide: false)
            });
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(vigem.X + 200, vigem.Bottom - 20 - 36, 130, 36),
                Text = () => "Check again",
                Icon = Gfx.IconRefresh,
                Style = ButtonStyle.Secondary,
                VisibleWhen = () => !_engine.VigemInstalled,
                EnabledWhen = () => !_engine.IsInstalling,
                Click = () => _engine.TryInitVigem()
            });

            var hid = HidHideCard;
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(hid.X + 20, hid.Bottom - 20 - 36, 170, 36),
                Text = () => _engine.IsInstalling ? "Installing…" : "Install HidHide",
                Icon = Gfx.IconDownload,
                Style = ButtonStyle.Primary,
                VisibleWhen = () => !_hidHideInstalled,
                EnabledWhen = () => !_engine.IsInstalling,
                Click = () => _ = InstallDriversAsync(vigem: false, hidHide: true)
            });
            page.Add(new ToggleWidget
            {
                Bounds = new Rectangle(hid.X + 20, hid.Y + 112, hid.Width - 40, 44),
                Label = "Hide controller from games",
                Description = "Only in Xbox 360 mode",
                Get = () => _config.AutoHidHide,
                Set = v =>
                {
                    _config.AutoHidHide = v;
                    Save();
                    _engine.ApplyHidHide(forceAdmin: true);
                },
                VisibleWhen = () => _hidHideInstalled
            });
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(hid.X + 20, hid.Bottom - 20 - 34, 160, 34),
                Text = () => "Unhide all",
                Icon = Gfx.IconRefresh,
                FontSize = 12,
                Style = ButtonStyle.Secondary,
                Tooltip = "Turns hiding off and makes every controller visible again",
                VisibleWhen = () => _hidHideInstalled,
                Click = () =>
                {
                    _config.AutoHidHide = false;
                    Save();
                    HidHideService.ApplyAsync(false, null, forceAdminPrompt: true);
                }
            });

            var app = AppCard;
            page.Add(new ToggleWidget
            {
                Bounds = new Rectangle(app.X + 20, app.Y + 46, app.Width - 40, 44),
                Label = "Start with Windows",
                Description = "Starts quietly in the tray",
                Get = () => _config.StartWithWindows,
                Set = v =>
                {
                    _config.StartWithWindows = v;
                    StartupService.Apply(v);
                    Save();
                }
            });
            page.Add(new ToggleWidget
            {
                Bounds = new Rectangle(app.X + 20, app.Y + 98, app.Width - 40, 44),
                Label = "Close to tray",
                Description = "The close button keeps DS4Kiri running",
                Get = () => _config.MinimizeToTray,
                Set = v => { _config.MinimizeToTray = v; Save(); }
            });
            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(app.X + 14, app.Bottom - 16 - 32, 190, 32),
                Text = () => "Open settings folder",
                Icon = Gfx.IconFolder,
                FontSize = 12,
                Style = ButtonStyle.Subtle,
                Tooltip = ConfigStore.Directory,
                Click = () => OpenLink(ConfigStore.Directory)
            });

            page.Add(new ButtonWidget
            {
                Bounds = new Rectangle(app.Right - 20 - 128, app.Bottom - 16 - 32, 128, 32),
                Text = () => "Reset all",
                Icon = Gfx.IconReset,
                FontSize = 12,
                Style = ButtonStyle.Danger,
                Tooltip = "Restore every setting to its default",
                Click = ResetAll
            });

            var look = AppearanceCard;
            int count = Theme.All.Length;
            float gap = (look.Width - 40 - 40f * count) / (count - 1);
            for (int i = 0; i < count; i++)
            {
                int index = i;
                page.Add(new SwatchWidget
                {
                    Bounds = new Rectangle(look.X + 20 + (int)(i * (40 + gap)), look.Y + 50, 40, 40),
                    Color = Theme.All[i].Accent,
                    Color2 = Theme.All[i].Accent2,
                    Tooltip = $"{Theme.All[i].Name} · {Theme.All[i].EffectName}",
                    Selected = () => _config.ThemeIndex == index,
                    Click = () => SetTheme(index)
                });
            }
            page.Add(new ToggleWidget
            {
                Bounds = new Rectangle(look.X + 20, look.Bottom - 16 - 44, look.Width - 40, 44),
                Label = "Animated effects",
                Description = "Particles and animated borders",
                Get = () => _config.EffectsEnabled,
                Set = v =>
                {
                    _config.EffectsEnabled = v;
                    Save();
                    ApplyWindowFrame();
                    Redraw();
                }
            });

            page.Add(_aboutLogo);

            var about = AboutCard;
            var links = new (string Text, string Url, Action<Graphics, RectangleF, Color> Draw, Color? Color)[]
            {
                ("Website", WebsiteUrl, Gfx.DrawWebsite, null),
                ("Discord", DiscordUrl, Gfx.DrawDiscord, Gfx.DiscordBlurple),
                ("GitHub", GitHubUrl, Gfx.DrawGitHub, null),
                ("YouTube", YouTubeUrl, Gfx.DrawYouTube, Color.White),
            };
            for (int i = 0; i < links.Length; i++)
            {
                var link = links[i];
                page.Add(new ButtonWidget
                {
                    Bounds = new Rectangle(about.X + 156 + i * 148, about.Bottom - 24 - 38, 138, 38),
                    Text = () => link.Text,
                    DrawIcon = link.Draw,
                    IconColor = link.Color,
                    IconSize = 18,
                    Style = ButtonStyle.Secondary,
                    Tooltip = link.Url,
                    Click = () => OpenLink(link.Url)
                });
            }
        }

        // ── Painting ───────────────────────────────────────────────────────

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Everything is painted in OnPaint.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Size size = ClientSize;
            if (size.Width <= 0 || size.Height <= 0)
                return;
            Graphics g = e.Graphics;
            var t = CurrentTheme;
            bool fx = _config.EffectsEnabled;

            EnsureLayers(size, t);
            if (_uiDirty)
                RenderUiLayer(t, fx);

            // 1. Cached background (fill + ambient glow).
            g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighSpeed;
            g.DrawImageUnscaled(_background!, 0, 0);

            Gfx.Setup(g);
            var state = g.Save();
            g.ScaleTransform(_scale, _scale);

            // 2. Animated particles behind the (slightly see-through) UI.
            if (fx)
            {
                _effects.DrawAmbient(g, t);
                _effects.DrawParticles(g, t);
            }

            // 3. Cached UI layer.
            g.ResetTransform();
            g.DrawImageUnscaled(_uiLayer!, 0, 0);
            g.ScaleTransform(_scale, _scale);

            // 4. Borders (animated with effects on) and the window frame.
            var shapes = new List<(RectangleF, float)>(_cards);
            if (fx || !_isWindows11)
                shapes.Add((new RectangleF(0, 0, W, H), _isWindows11 ? 8 : 0));
            _effects.DrawBorders(g, t, shapes, fx);

            // 5. Overlays: open list and tooltip.
            PaintDropdownPopup(g, t);
            PaintTooltip(g, t);
            g.Restore(state);
        }

        private void EnsureLayers(Size size, Theme t)
        {
            if (_uiLayer == null || _uiLayer.Size != size)
            {
                _uiLayer?.Dispose();
                _background?.Dispose();
                _uiLayer = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                _background = null;
                _uiDirty = true;
            }
            if (_background == null || _backgroundTheme != t)
            {
                _background?.Dispose();
                _background = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var bg = Graphics.FromImage(_background);
                Gfx.Setup(bg);
                bg.ScaleTransform(_scale, _scale);
                _effects.DrawBackground(bg, t, animated: false);
                _backgroundTheme = t;
            }
        }

        private void RenderUiLayer(Theme t, bool fx)
        {
            using var g = Graphics.FromImage(_uiLayer!);
            g.Clear(Color.Transparent);
            Gfx.Setup(g);
            g.ScaleTransform(_scale, _scale);
            _cards.Clear();

            PaintSidebar(g, t, fx);
            Gfx.Text(g, PageTitles[_page], Gfx.Semibold(24, display: true), t.Text, new RectangleF(ContentX, 12, 440, 38));

            switch (_page)
            {
                case 0: PaintDashboard(g, t); break;
                case 1: PaintSettings(g, t); break;
                case 2: PaintSystem(g, t); break;
            }

            foreach (var w in ActiveWidgets)
                w.Paint(g, t);
            _uiDirty = false;
        }

        /// <summary>Marks the UI layer dirty and repaints.</summary>
        private void Redraw()
        {
            _uiDirty = true;
            Invalidate();
        }

        private void Card(Graphics g, Rectangle r)
        {
            var t = CurrentTheme;
            Gfx.FillRound(g, r, 16, _config.EffectsEnabled ? t.CardFill : t.Surface);
            _cards.Add((r, 16));
        }

        private RectangleF PopupRect()
        {
            if (_openDropdown == null)
                return RectangleF.Empty;
            var b = _openDropdown.Bounds;
            int n = Math.Max(1, _openDropdown.Items().Count);
            float h = n * PopupRowH + 12;
            float y = b.Bottom + 6;
            if (y + h > H - 8)
                y = b.Y - 6 - h;
            return new RectangleF(b.X, y, Math.Max(b.Width, 200), h);
        }

        private const int PopupRowH = 36;

        private int PopupIndexAt(Point p)
        {
            var r = PopupRect();
            if (_openDropdown == null || !r.Contains(p))
                return -1;
            int i = (int)((p.Y - r.Y - 6) / PopupRowH);
            return i >= 0 && i < _openDropdown.Items().Count ? i : -1;
        }

        private void PaintDropdownPopup(Graphics g, Theme t)
        {
            if (_openDropdown == null)
                return;
            var items = _openDropdown.Items();
            int selected = _openDropdown.SelectedIndex();
            var r = PopupRect();
            Gfx.FillRound(g, new RectangleF(r.X, r.Y + 6, r.Width, r.Height), 14, Theme.WithAlpha(Color.Black, 110));
            Gfx.FillRound(g, r, 14, Theme.Mix(t.Surface, t.Background, 0.2f));
            Gfx.StrokeRound(g, r, 14, Theme.WithAlpha(t.Accent, 110));
            for (int i = 0; i < items.Count; i++)
            {
                var row = new RectangleF(r.X + 6, r.Y + 6 + i * PopupRowH, r.Width - 12, PopupRowH - 2);
                if (i == _popupHover)
                    Gfx.FillRound(g, row, 9, t.ControlHover);
                bool isSelected = i == selected;
                Gfx.Text(g, items[i], Gfx.Semibold(14), isSelected ? t.Accent : t.Text,
                    new RectangleF(row.X + 12, row.Y, row.Width - 44, row.Height));
                if (isSelected)
                    Gfx.Glyph(g, Gfx.IconCheck, 12, t.Accent, new RectangleF(row.Right - 32, row.Y, 24, row.Height));
            }
        }

        private void PaintSidebar(Graphics g, Theme t, bool fx)
        {
            using (var sb = new SolidBrush(fx ? Theme.WithAlpha(t.Sidebar, 214) : t.Sidebar))
                g.FillRectangle(sb, 0, 0, SidebarW, H);
            using (var line = new Pen(t.Border, 1f))
                g.DrawLine(line, SidebarW - 0.5f, 0, SidebarW - 0.5f, H);

            // Brand, styled like "Kirito1337" on the website: second half in the accent color.
            Font brand = Gfx.Semibold(18, display: true);
            float ds4 = Gfx.Measure(g, "DS4", brand);
            Gfx.Text(g, "DS4", brand, t.Text, new RectangleF(72, 18, 140, 26));
            Gfx.Text(g, "Kiri", brand, t.Accent, new RectangleF(72 + ds4, 18, 100, 26));
            Gfx.Text(g, "by Kirito1337x", Gfx.Font(12), t.TextMuted, new RectangleF(72, 43, 140, 18));

            // Mini status.
            var card = new Rectangle(12, H - 140, SidebarW - 24, 66);
            Card(g, card);
            Gfx.Dot(g, new PointF(card.X + 18, card.Y + 22), 4.5f, StatusColor());
            Gfx.Text(g, _engine.IsConnected ? _engine.DeviceName : ShortStatus(), Gfx.Semibold(13), t.Text,
                new RectangleF(card.X + 30, card.Y + 12, card.Width - 40, 20));
            string sub = ModeNames[(int)_engine.Mode] + " mode";
            if (_engine.IsConnected && _pad.HasBattery)
                sub += $" · {_pad.BatteryPercent}%";
            Gfx.Text(g, sub, Gfx.Font(12), t.TextDim, new RectangleF(card.X + 14, card.Y + 38, card.Width - 24, 18));
        }

        private void PaintDashboard(Graphics g, Theme t)
        {
            // Hero: controller status.
            var hero = HeroCard;
            Card(g, hero);
            var iconBox = new RectangleF(hero.X + 24, hero.Y + 28, 72, 72);
            Gfx.FillRound(g, iconBox, 18, _engine.IsConnected ? Theme.WithAlpha(t.Accent, 40) : t.Control);
            Gfx.Glyph(g, Gfx.IconGamepad, 34, _engine.IsConnected ? t.Accent : t.TextMuted, iconBox);

            float tx = hero.X + 116;
            float textW = hero.Width - 116 - 24 - 140 - 24 - 150 - 16;
            Gfx.Text(g, _engine.DeviceName, Gfx.Semibold(21, display: true), t.Text, new RectangleF(tx, hero.Y + 26, textW, 30));
            Gfx.Dot(g, new PointF(tx + 5, hero.Y + 71), 4.5f, StatusColor());
            Gfx.Text(g, _engine.StatusText, Gfx.Font(14), t.Text, new RectangleF(tx + 16, hero.Y + 60, textW - 16, 22));
            Gfx.Text(g, _engine.DetailText, Gfx.Font(12), t.TextMuted, new RectangleF(tx, hero.Y + 86, textW, 18));

            // Battery.
            var bat = new RectangleF(hero.Right - 24 - 140 - 24 - 150, hero.Y + 28, 150, 72);
            bool hasBattery = _engine.IsConnected && _pad.HasBattery;
            Gfx.Text(g, "BATTERY", Gfx.Semibold(11), t.TextMuted, new RectangleF(bat.X, bat.Y, bat.Width, 14));
            string level = hasBattery ? $"{_pad.BatteryPercent}%" : "—";
            Gfx.Text(g, level, Gfx.Semibold(24, display: true), hasBattery ? t.Text : t.TextMuted, new RectangleF(bat.X, bat.Y + 16, bat.Width, 32));
            if (hasBattery && _pad.Charging)
            {
                float lw = Gfx.Measure(g, level, Gfx.Semibold(24, display: true));
                Gfx.Text(g, "Charging", Gfx.Font(12), Theme.Success, new RectangleF(bat.X + lw + 8, bat.Y + 26, 80, 18));
            }
            var barRect = new RectangleF(bat.X, bat.Bottom - 10, bat.Width, 6);
            Gfx.FillRound(g, barRect, 3, t.Control);
            if (hasBattery)
            {
                Color c = _pad.BatteryPercent <= 20 ? Theme.Danger : _pad.BatteryPercent <= 40 ? Theme.Warning : Theme.Success;
                Gfx.FillRound(g, new RectangleF(barRect.X, barRect.Y, Math.Max(6, barRect.Width * _pad.BatteryPercent / 100f), barRect.Height), 3, c);
            }

            // Output mode.
            var mode = ModeCard;
            Card(g, mode);
            Gfx.Text(g, "Output mode", Gfx.Semibold(15), t.Text, new RectangleF(mode.X + 20, mode.Y + 16, 240, 22));
            Gfx.Text(g, ModeDescriptions[(int)_engine.Mode], Gfx.Font(13), t.TextDim,
                new RectangleF(mode.X + 20, mode.Y + 42, mode.Width - 40, 38), Gfx.Wrap);
            if (_engine.Mode == OutputMode.Xbox360 && _engine.VirtualPadConnected)
                Badge(g, t, mode, "Virtual pad active", Theme.Success);

            // Profile.
            var profile = ProfileCard;
            Card(g, profile);
            Gfx.Text(g, "Profile", Gfx.Semibold(15), t.Text, new RectangleF(profile.X + 20, profile.Y + 16, 160, 22));
            Gfx.Text(g, $"{HotkeyText(_config.Hotkeys.CycleProfile)} to switch", Gfx.Font(12), t.TextMuted,
                new RectangleF(profile.X + 16, profile.Bottom - 32, profile.Width - 32, 18), Gfx.Center);

            // Live input.
            var live = LiveCard;
            Card(g, live);
            Gfx.Text(g, "Live input", Gfx.Semibold(15), t.Text, new RectangleF(live.X + 20, live.Y + 16, 200, 22));
            if (!_pad.Valid)
                Gfx.Text(g, "Waiting for input…", Gfx.Font(12), t.TextMuted, new RectangleF(live.Right - 220, live.Y + 18, 200, 18), Gfx.Right);
            else
                Gfx.Text(g, _pad.Bluetooth ? "Bluetooth" : "USB", Gfx.Font(12), t.TextMuted, new RectangleF(live.Right - 220, live.Y + 18, 200, 18), Gfx.Right);
            InputVisualizer.Draw(g, new Rectangle(live.X + 16, live.Y + 48, live.Width - 32, live.Height - 60), _pad, t,
                xbox: _engine.Mode == OutputMode.Xbox360);
        }

        private void PaintSettings(Graphics g, Theme t)
        {
            var p = _config.ActiveProfile;

            Gfx.Text(g, "Editing profile", Gfx.Font(12), t.TextMuted, new RectangleF(724 - 140, 12, 132, 34), Gfx.Right);

            CardWithTitle(g, t, SticksCard, "Sticks");
            CardWithTitle(g, t, VibrationCard, "Vibration");

            var light = LightbarCard;
            CardWithTitle(g, t, light, "Light bar");
            Gfx.Text(g, "Color of the controller's light bar.", Gfx.Font(13), t.TextDim, new RectangleF(light.X + 20, light.Y + 42, light.Width - 40, 18));
            Color lightbar = _config.ResolveLightbar(t.Accent);
            var sw = new RectangleF(light.X + 20, light.Y + 78, 64, 64);
            Gfx.FillRound(g, sw, 14, lightbar);
            Gfx.StrokeRound(g, sw, 14, Theme.WithAlpha(Color.White, 30));
            Gfx.Text(g, $"#{lightbar.R:X2}{lightbar.G:X2}{lightbar.B:X2}", Gfx.Semibold(15), t.Text, new RectangleF(sw.Right + 14, sw.Y + 10, 110, 22));
            Gfx.Text(g, p.LightbarR >= 0 ? "Custom color" : "Matches accent", Gfx.Font(12), t.TextMuted, new RectangleF(sw.Right + 14, sw.Y + 34, 110, 18));

            var trig = TriggersCard;
            CardWithTitle(g, t, trig, "Adaptive triggers");
            Gfx.Text(g, "DualSense only", Gfx.Font(12), t.TextMuted, new RectangleF(trig.Right - 140, trig.Y + 18, 120, 18), Gfx.Right);
            Gfx.Text(g, "L2", Gfx.Semibold(12), t.TextDim, new RectangleF(trig.X + 20, trig.Y + 50, 100, 18));
            Gfx.Text(g, "R2", Gfx.Semibold(12), t.TextDim, new RectangleF(trig.X + 20, trig.Y + 124, 100, 18));

            var touch = TouchpadCard;
            CardWithTitle(g, t, touch, "Touchpad");
            Gfx.Text(g, "Mode", Gfx.Semibold(12), t.TextDim, new RectangleF(touch.X + 20, touch.Y + 50, 200, 18));
            string touchHint = p.TouchpadMode switch
            {
                TouchpadMode.Button => "Click sends",
                TouchpadMode.Mouse => "Slide to move the cursor, press the pad to left-click.",
                _ => "The touchpad is ignored."
            };
            Gfx.Text(g, touchHint, p.TouchpadMode == TouchpadMode.Button ? Gfx.Semibold(12) : Gfx.Font(13),
                t.TextDim, new RectangleF(touch.X + 20, touch.Y + 124, touch.Width - 40, 18));

            var keys = ShortcutsCard;
            CardWithTitle(g, t, keys, "Shortcuts");
            ShortcutRow(g, t, keys, 52, "Next output mode", HotkeyText(_config.Hotkeys.ToggleXbox));
            ShortcutRow(g, t, keys, 90, "Next profile", HotkeyText(_config.Hotkeys.CycleProfile));
            Gfx.Text(g, "Work everywhere, even while a game is in focus.", Gfx.Font(12), t.TextMuted,
                new RectangleF(keys.X + 20, keys.Bottom - 34, keys.Width - 40, 18));
        }

        private void PaintSystem(Graphics g, Theme t)
        {
            var vigem = VigemCard;
            CardWithTitle(g, t, vigem, "ViGEmBus");
            Badge(g, t, vigem, _engine.VigemInstalled ? "Installed" : "Missing", _engine.VigemInstalled ? Theme.Success : Theme.Warning);
            Gfx.Text(g, "Driver that creates the virtual Xbox 360 controller. Needed for Xbox 360 mode.",
                Gfx.Font(13), t.TextDim, new RectangleF(vigem.X + 20, vigem.Y + 44, vigem.Width - 40, 40), Gfx.Wrap);
            if (_engine.VigemInstalled)
                Gfx.Text(g, _engine.VirtualPadConnected ? "Virtual pad connected" : "Ready · the virtual pad appears when a controller is linked",
                    Gfx.Font(12), t.TextMuted, new RectangleF(vigem.X + 20, vigem.Bottom - 40, vigem.Width - 40, 18));

            var hid = HidHideCard;
            CardWithTitle(g, t, hid, "HidHide (optional)");
            Badge(g, t, hid, _hidHideInstalled ? "Installed" : "Not installed", _hidHideInstalled ? Theme.Success : t.TextMuted);
            Gfx.Text(g, "Hides the PlayStation controller from games so they only see the virtual Xbox pad. Prevents double input.",
                Gfx.Font(13), t.TextDim, new RectangleF(hid.X + 20, hid.Y + 44, hid.Width - 40, 58), Gfx.Wrap);

            CardWithTitle(g, t, AppCard, "App");

            var look = AppearanceCard;
            CardWithTitle(g, t, look, "Theme");
            Gfx.Text(g, t.Name, Gfx.Semibold(15), t.Accent, new RectangleF(look.X + 20, look.Y + 100, 120, 22));
            Gfx.Text(g, t.EffectName + (_config.EffectsEnabled ? "" : " (off)"), Gfx.Font(13), t.TextDim,
                new RectangleF(look.X + 20 + Gfx.Measure(g, t.Name, Gfx.Semibold(15)) + 10, look.Y + 101, 220, 22));

            var about = AboutCard;
            Card(g, about);
            Gfx.Text(g, "DS4Kiri", Gfx.Semibold(22, display: true), t.Text, new RectangleF(about.X + 156, about.Y + 22, 200, 30));
            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
            Gfx.Text(g, $"v{version} · by Kirito1337x", Gfx.Font(13), t.TextDim, new RectangleF(about.X + 156, about.Y + 54, 300, 18));
            Gfx.Text(g, "PlayStation controllers on PC, made simple. Free and open source (MIT).", Gfx.Font(13), t.TextMuted,
                new RectangleF(about.X + 156, about.Y + 74, about.Width - 180, 18));
        }

        private void CardWithTitle(Graphics g, Theme t, Rectangle card, string title)
        {
            Card(g, card);
            Gfx.Text(g, title, Gfx.Semibold(15), t.Text, new RectangleF(card.X + 20, card.Y + 16, card.Width - 40, 22));
        }

        private static void Badge(Graphics g, Theme t, Rectangle card, string text, Color color)
        {
            Font f = Gfx.Semibold(12);
            float w = Gfx.Measure(g, text, f) + 24;
            var r = new RectangleF(card.Right - 20 - w, card.Y + 16, w, 22);
            Gfx.FillRound(g, r, 11, Theme.WithAlpha(color, 38));
            Gfx.Dot(g, new PointF(r.X + 11, r.Y + 11), 3, color);
            Gfx.Text(g, text, f, color, new RectangleF(r.X + 18, r.Y, w - 20, r.Height));
        }

        private static void ShortcutRow(Graphics g, Theme t, Rectangle card, int y, string label, string keys)
        {
            Gfx.Text(g, label, Gfx.Font(14), t.Text, new RectangleF(card.X + 20, card.Y + y, 160, 28));
            Font f = Gfx.Semibold(12);
            float x = card.Right - 20;
            foreach (string key in keys.Split(" + ").Reverse())
            {
                float w = Gfx.Measure(g, key, f) + 16;
                x -= w;
                var r = new RectangleF(x, card.Y + y + 2, w, 24);
                Gfx.FillRound(g, r, 6, t.Control);
                using (var pen = new Pen(Theme.WithAlpha(Color.Black, 90), 1f))
                    g.DrawLine(pen, r.X + 4, r.Bottom - 0.5f, r.Right - 4, r.Bottom - 0.5f);
                Gfx.Text(g, key, f, t.Text, r, Gfx.Center);
                x -= 6;
            }
        }

        private void PaintTooltip(Graphics g, Theme t)
        {
            if (!_tooltipShown || _hover == null || _pressed != null)
                return;
            string? tip = _hover.CurrentTooltip;
            if (string.IsNullOrEmpty(tip))
                return;

            Font f = Gfx.Font(12);
            float w = Gfx.Measure(g, tip, f) + 20;
            float h = 28;
            var b = _hover.Bounds;
            float x = Math.Clamp(b.X + b.Width / 2f - w / 2f, 6, W - w - 6);
            float y = b.Bottom + 6;
            if (y + h > H - 4)
                y = b.Y - h - 6;
            var r = new RectangleF(x, y, w, h);
            Gfx.FillRound(g, r, 6, Theme.Mix(t.Control, Color.Black, 0.1f));
            Gfx.StrokeRound(g, r, 6, t.Border);
            Gfx.Text(g, tip, f, t.Text, r, Gfx.Center);
        }

        private Color StatusColor()
        {
            if (_engine.IsConnected)
                return Theme.Success;
            if (_engine.IsPausedByUser)
                return CurrentTheme.TextMuted;
            return Theme.Warning;
        }

        private string ShortStatus()
        {
            if (_engine.IsPausedByUser) return "Disconnected";
            return "Searching…";
        }

        // ── Input ──────────────────────────────────────────────────────────

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = ToLogical(e.Location);
            if (_openDropdown != null)
            {
                int idx = PopupIndexAt(p);
                if (idx != _popupHover)
                {
                    _popupHover = idx;
                    Invalidate();
                }
                Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
                return;
            }
            if (_pressed != null)
            {
                _pressed.MouseDrag(p);
                Redraw();
                return;
            }

            Widget? hit = ActiveWidgets.LastOrDefault(w => w.HitTest(p));
            if (hit != _hover)
            {
                if (_hover != null) _hover.Hovered = false;
                _hover = hit;
                if (_hover != null) _hover.Hovered = true;
                _hoverSince = Environment.TickCount64;
                _tooltipShown = false;
                Redraw();
            }
            if (hit is SegmentedWidget seg)
            {
                seg.TrackHover(p);
                Redraw();
            }
            Cursor = hit?.Cursor ?? Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            Point p = ToLogical(e.Location);
            if (_openDropdown != null)
            {
                var dropdown = _openDropdown;
                int idx = PopupIndexAt(p);
                CloseDropdown();
                _swallowMouseUp = true;
                if (idx >= 0)
                    dropdown.Select?.Invoke(idx);
                return;
            }
            Widget? hit = ActiveWidgets.LastOrDefault(w => w.HitTest(p));
            if (hit == null || !hit.Enabled)
                return;
            _pressed = hit;
            hit.Pressed = true;
            _tooltipShown = false;
            Capture = true;
            hit.MouseDown(p);
            Redraw();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_swallowMouseUp)
            {
                _swallowMouseUp = false;
                return;
            }
            var w = _pressed;
            if (w == null)
                return;
            _pressed = null;
            Capture = false;
            w.Pressed = false;
            Point p = ToLogical(e.Location);
            w.MouseUp(p, w.HitTest(p));
            Redraw();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != null && _pressed == null)
            {
                _hover.Hovered = false;
                _hover = null;
                _tooltipShown = false;
                Redraw();
            }
        }

        // ── Periodic refresh ───────────────────────────────────────────────

        private void Tick()
        {
            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                UpdateTrayTooltip();
                return;
            }

            bool dirty = false;

            _pad = _engine.Snapshot();
            int hash = _pad.VisualHash();
            if (hash != _padHash)
            {
                _padHash = hash;
                dirty = true;
            }

            foreach (var w in ActiveWidgets)
            {
                dirty |= w.Animate();
                if (w is ToggleWidget { IsAnimating: true } || w is SegmentedWidget { IsAnimating: true } || w is LogoWidget { IsAnimating: true })
                    dirty = true;
            }

            dirty |= UpdateTrayTooltip();

            if (!_tooltipShown && _hover?.CurrentTooltip != null && _pressed == null &&
                Environment.TickCount64 - _hoverSince > 550)
            {
                _tooltipShown = true;
                dirty = true;
            }

            long now = Environment.TickCount64;
            if (now - _lastHidHideCheck > 2000)
            {
                _lastHidHideCheck = now;
                bool installed = HidHideService.Installed;
                if (installed != _hidHideInstalled)
                {
                    _hidHideInstalled = installed;
                    dirty = true;
                }
            }

            // ~30 fps for the particles; the UI layer is only re-rendered when something changed.
            bool frame = false;
            if (_config.EffectsEnabled)
            {
                long ms = _clock.ElapsedMilliseconds;
                if (ms - _lastEffectMs >= 33)
                {
                    _effects.Update((ms - _lastEffectMs) / 1000f);
                    _lastEffectMs = ms;
                    frame = true;
                }
            }

            if (dirty)
                Redraw();
            else if (frame)
                Invalidate();
        }

        /// <summary>Returns true when the visible engine status changed.</summary>
        private bool UpdateTrayTooltip()
        {
            string sig = string.Join("|", _engine.DeviceName, _engine.StatusText, _engine.DetailText,
                _engine.IsConnected, _engine.VigemInstalled, _engine.VirtualPadConnected, _engine.IsInstalling,
                _engine.IsPausedByUser, _engine.Mode);
            if (sig == _statusSignature)
                return false;
            _statusSignature = sig;
            string tip = _engine.IsConnected
                ? $"DS4Kiri · {_engine.DeviceName} · {ModeNames[(int)_engine.Mode]}"
                : $"DS4Kiri · {ShortStatus()}";
            _tray.SetTooltip(tip);
            return true;
        }

        // ── Actions ────────────────────────────────────────────────────────

        private void ShowPage(int index)
        {
            if (_page == index)
                return;
            CloseDropdown();
            if (_hover != null) _hover.Hovered = false;
            _hover = null;
            _page = index;
            Redraw();
        }

        private void SetMode(OutputMode mode)
        {
            _engine.Mode = mode;
            var p = _config.ActiveProfile;
            p.XboxMode = mode == OutputMode.Xbox360;
            Save();
            _engine.ApplyHidHide();
            Redraw();
        }

        private void CycleMode() => SetMode((OutputMode)(((int)_engine.Mode + 1) % 2));

        private void CycleProfile()
        {
            _config.NextProfile();
            ApplyActiveProfile();
        }

        private void PreviousProfile()
        {
            _config.PreviousProfile();
            ApplyActiveProfile();
        }

        private void ApplyActiveProfile()
        {
            var p = _config.ActiveProfile;
            _engine.Mode = p.XboxMode ? OutputMode.Xbox360 : OutputMode.PlayStation;
            RefreshLightbar();
            Save();
            _engine.ApplyHidHide();
            Redraw();
        }

        private void SetTheme(int index)
        {
            _config.ThemeIndex = index;
            ApplyTheme();
            Save();
        }

        private void ApplyTheme()
        {
            BackColor = CurrentTheme.Background;
            _effects.SetTheme(CurrentTheme);
            ApplyWindowFrame();
            RefreshLightbar();
            _sidebarLogo.Replay();
            Redraw();
        }

        private void OpenDropdown(DropdownWidget dropdown)
        {
            if (_hover != null) _hover.Hovered = false;
            _hover = null;
            _tooltipShown = false;
            _openDropdown = dropdown;
            dropdown.IsOpen = true;
            _popupHover = -1;
            Redraw();
        }

        private void CloseDropdown()
        {
            if (_openDropdown == null)
                return;
            _openDropdown.IsOpen = false;
            _openDropdown = null;
            _popupHover = -1;
            Redraw();
        }

        private void SelectProfile(int index)
        {
            if (index < 0 || index >= _config.Profiles.Count)
                return;
            _config.ActiveProfileName = _config.Profiles[index].Name;
            ApplyActiveProfile();
        }

        private void SaveProfileAs()
        {
            CloseDropdown();
            string current = _config.ActiveProfile.Name;
            string suggestion = string.Equals(current, "Default", StringComparison.OrdinalIgnoreCase)
                ? NextFreeProfileName()
                : current;
            string? name = KiriDialog.AskName(this, CurrentTheme, "Save profile",
                "Saves the current settings as a profile you can pick later. Give it a name:",
                suggestion, "Save",
                n => _config.FindProfile(n) != null ? "A profile with this name already exists: it will be updated." : null);
            if (name == null)
                return;
            if (name.Length == 0)
                name = "Default";
            _config.SaveProfileAs(name);
            ApplyActiveProfile();
        }

        private string NextFreeProfileName()
        {
            for (int i = 1; ; i++)
            {
                string name = $"Profile {i}";
                if (_config.FindProfile(name) == null)
                    return name;
            }
        }

        private void DeleteActiveProfile()
        {
            if (_config.Profiles.Count <= 1)
                return;
            string name = _config.ActiveProfile.Name;
            if (!KiriDialog.Confirm(this, CurrentTheme, "Delete profile",
                    $"Delete the profile \"{name}\"? This cannot be undone.", "Delete"))
                return;
            _config.DeleteProfile(name);
            ApplyActiveProfile();
        }

        private void ResetAll()
        {
            if (!KiriDialog.Confirm(this, CurrentTheme, "Reset everything",
                    "Restores every setting to its default: theme, profiles, shortcuts and app options. Saved profiles are deleted.",
                    "Reset all"))
                return;
            bool hadStartup = _config.StartWithWindows;
            _config.ResetToDefaults();
            if (hadStartup)
                StartupService.Apply(false);
            _hotkeys?.Register(_config.Hotkeys);
            ApplyTheme();
            ApplyActiveProfile();
        }

        private void RefreshLightbar()
        {
            var accent = CurrentTheme.Accent;
            _engine.LightbarFallback = accent;
            _engine.SetLightbarColor(_config.ResolveLightbar(accent));
        }

        private void ShowLedColorPicker()
        {
            using var picker = new LedColorForm(CurrentTheme, _config.ResolveLightbar(CurrentTheme.Accent));
            picker.ColorChanged += color =>
            {
                var profile = _config.ActiveProfile;
                profile.LightbarR = color.R;
                profile.LightbarG = color.G;
                profile.LightbarB = color.B;
                _engine.SetLightbarColor(color);
                Redraw();
            };
            picker.ShowDialog(this);
            Save();
        }

        private async Task InstallDriversAsync(bool vigem, bool hidHide)
        {
            try
            {
                await _engine.InstallDriversAsync(vigem, hidHide);
                _hidHideInstalled = HidHideService.Installed;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.GetBaseException().Message, "Driver installation failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            Redraw();
        }

        private void OpenLink(string target)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Unable to open", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Save() => ConfigStore.Save(_config);

        private int ProfileIndex() => Math.Max(0, _config.Profiles.FindIndex(p =>
            string.Equals(p.Name, _config.ActiveProfileName, StringComparison.OrdinalIgnoreCase)));

        private string HotkeyText(int key)
        {
            var parts = new List<string>();
            if (_config.Hotkeys.Ctrl) parts.Add("Ctrl");
            if (_config.Hotkeys.Shift) parts.Add("Shift");
            if (_config.Hotkeys.Alt) parts.Add("Alt");
            parts.Add(((Keys)key).ToString());
            return string.Join(" + ", parts);
        }

        private void ExitApp()
        {
            _reallyExit = true;
            Close();
        }

        private void OnAppClosing(object? sender, FormClosingEventArgs e)
        {
            if (!_reallyExit && _config.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                _tray.HideToTray();
                return;
            }

            _timer.Stop();
            _hotkeys?.Dispose();
            _profiles.Dispose();
            _engine.Stop();
            Save();
            HidHideService.Flush(3000);
            HidHideService.Apply(false, null);
            try { _tray.Dispose(); } catch { }
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                string? exe = Environment.ProcessPath;
                if (exe != null && Icon.ExtractAssociatedIcon(exe) is { } icon)
                    return icon;
            }
            catch { }
            return SystemIcons.Application;
        }
    }
}
