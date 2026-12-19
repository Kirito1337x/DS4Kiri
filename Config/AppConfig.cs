using System.Drawing;
using System.Text.Json.Serialization;
using System.Windows.Forms;

namespace DualSenseApp.Config
{
    public enum OutputMode
    {
        PlayStation,
        Xbox360
    }

    public enum TouchpadMode
    {
        Off,
        Mouse,
        Button
    }

    public enum TouchpadClick
    {
        Back,
        Guide
    }

    public enum TriggerPreset
    {
        Off,
        Resist,
        Pulse,
        Rigid,
        Machine
    }

    public sealed class HotkeyConfig
    {
        public bool Ctrl { get; set; } = true;
        public bool Shift { get; set; } = true;
        public bool Alt { get; set; }
        public int ToggleXbox { get; set; } = (int)Keys.F9;
        public int CycleProfile { get; set; } = (int)Keys.F10;
    }

    public sealed class ButtonRemapping
    {
        // PS → Xbox Button Mapping
        public int SquareMap { get; set; } = 0;      // 0=X, 1=A, 2=B, 3=Y
        public int CrossMap { get; set; } = 1;
        public int CircleMap { get; set; } = 2;
        public int TriangleMap { get; set; } = 3;
        public int L1Map { get; set; } = 4;          // 4=LB
        public int R1Map { get; set; } = 5;          // 5=RB
        public int L3Map { get; set; } = 8;          // 8=LS, 9=RS
        public int R3Map { get; set; } = 9;
        public bool Enabled { get; set; } = false;
    }

    public sealed class MacroConfig
    {
        public bool TurboEnabled { get; set; } = false;
        public int TurboFrequency { get; set; } = 5;  // Press per sec (1-20)
        public string TurboButton { get; set; } = "";  // "Square", "Cross", etc
    }

    public sealed class PadProfile
    {
        public string Name { get; set; } = "Default";
        public List<string> ProcessNames { get; set; } = new();
        public int DeadzonePercent { get; set; } = 6;
        public int StickSensitivityL { get; set; } = 100;
        public int StickSensitivityR { get; set; } = 100;
        public int VibrationIntensity { get; set; } = 100;
        public bool VibrationEnabled { get; set; } = true;
        public int TriggerRangeL { get; set; } = 100; // 0-100%
        public int TriggerRangeR { get; set; } = 100;
        public bool XboxMode { get; set; } = true;
        // Legacy (v1 "Universal" mode, now part of Xbox 360 mode). Read only to migrate old configs.
        [JsonPropertyName("UniversalMode")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool LegacyUniversalMode { get; set; }
        public TouchpadMode TouchpadMode { get; set; } = TouchpadMode.Button;
        public TouchpadClick TouchpadClick { get; set; } = TouchpadClick.Back;
        public TriggerPreset TriggerPresetL { get; set; } = TriggerPreset.Off;
        public TriggerPreset TriggerPresetR { get; set; } = TriggerPreset.Off;
        public int LightbarR { get; set; } = -1;
        public int LightbarG { get; set; } = -1;
        public int LightbarB { get; set; } = -1;
        public ButtonRemapping ButtonRemapping { get; set; } = new();
        public MacroConfig Macro { get; set; } = new();

        public PadProfile Clone()
        {
            return new PadProfile
            {
                Name = Name,
                ProcessNames = new List<string>(ProcessNames),
                DeadzonePercent = DeadzonePercent,
                StickSensitivityL = StickSensitivityL,
                StickSensitivityR = StickSensitivityR,
                VibrationIntensity = VibrationIntensity,
                VibrationEnabled = VibrationEnabled,
                TriggerRangeL = TriggerRangeL,
                TriggerRangeR = TriggerRangeR,
                XboxMode = XboxMode,
                TouchpadMode = TouchpadMode,
                TouchpadClick = TouchpadClick,
                TriggerPresetL = TriggerPresetL,
                TriggerPresetR = TriggerPresetR,
                LightbarR = LightbarR,
                LightbarG = LightbarG,
                LightbarB = LightbarB,
                ButtonRemapping = new ButtonRemapping 
                { 
                    SquareMap = ButtonRemapping.SquareMap,
                    CrossMap = ButtonRemapping.CrossMap,
                    CircleMap = ButtonRemapping.CircleMap,
                    TriangleMap = ButtonRemapping.TriangleMap,
                    L1Map = ButtonRemapping.L1Map,
                    R1Map = ButtonRemapping.R1Map,
                    L3Map = ButtonRemapping.L3Map,
                    R3Map = ButtonRemapping.R3Map,
                    Enabled = ButtonRemapping.Enabled
                },
                Macro = new MacroConfig
                {
                    TurboEnabled = Macro.TurboEnabled,
                    TurboFrequency = Macro.TurboFrequency,
                    TurboButton = Macro.TurboButton
                }
            };
        }
    }

    public sealed class AppConfig
    {
        public const int CurrentVersion = 2;

        /// <summary>2 = v2.0 layout (new theme list, no Universal mode).</summary>
        public int ConfigVersion { get; set; }
        public int ThemeIndex { get; set; }
        public bool EffectsEnabled { get; set; } = true;
        public bool AutoHidHide { get; set; }
        public int? DeadzonePercent { get; set; }
        public bool StartWithWindows { get; set; }
        public bool MinimizeToTray { get; set; } = true;
        public string ActiveProfileName { get; set; } = "Default";
        public HotkeyConfig Hotkeys { get; set; } = new();
        public List<PadProfile> Profiles { get; set; } = new();

        [JsonIgnore]
        public PadProfile ActiveProfile
        {
            get
            {
                EnsureProfiles();
                return Profiles.FirstOrDefault(p =>
                    string.Equals(p.Name, ActiveProfileName, StringComparison.OrdinalIgnoreCase))
                    ?? Profiles[0];
            }
        }

        public void EnsureProfiles()
        {
            if (Profiles.Count == 0)
                Profiles.Add(new PadProfile { Name = "Default" });

            if (string.IsNullOrWhiteSpace(ActiveProfileName))
                ActiveProfileName = Profiles[0].Name;
        }

        public PadProfile NextProfile() => StepProfile(+1);

        public PadProfile PreviousProfile() => StepProfile(-1);

        private PadProfile StepProfile(int direction)
        {
            EnsureProfiles();
            int idx = Profiles.FindIndex(p =>
                string.Equals(p.Name, ActiveProfileName, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
                idx = 0;
            idx = ((idx + direction) % Profiles.Count + Profiles.Count) % Profiles.Count;
            ActiveProfileName = Profiles[idx].Name;
            return Profiles[idx];
        }

        /// <summary>Restores every setting to its default (single "Default" profile, kirito1337.org theme).</summary>
        public void ResetToDefaults()
        {
            var d = new AppConfig();
            ThemeIndex = d.ThemeIndex;
            EffectsEnabled = d.EffectsEnabled;
            AutoHidHide = d.AutoHidHide;
            DeadzonePercent = null;
            StartWithWindows = d.StartWithWindows;
            MinimizeToTray = d.MinimizeToTray;
            Hotkeys = new HotkeyConfig();
            Profiles = new List<PadProfile> { new() { Name = "Default" } };
            ActiveProfileName = "Default";
            ConfigVersion = CurrentVersion;
        }

        public PadProfile? FindProfile(string name) => Profiles.FirstOrDefault(p =>
            string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>Saves the active profile's settings under <paramref name="name"/> (overwrites a profile with that name) and makes it active.</summary>
        public PadProfile SaveProfileAs(string name)
        {
            name = name.Trim();
            var copy = ActiveProfile.Clone();
            copy.Name = name;
            // Copy-on-write: the controller thread may be reading the list.
            var list = new List<PadProfile>(Profiles);
            int existing = list.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                copy.ProcessNames = new List<string>(list[existing].ProcessNames);
                list[existing] = copy;
            }
            else
            {
                copy.ProcessNames = new List<string>();
                list.Add(copy);
            }
            Profiles = list;
            ActiveProfileName = name;
            return copy;
        }

        /// <summary>Deletes a profile; the last remaining one cannot be deleted.</summary>
        public bool DeleteProfile(string name)
        {
            if (Profiles.Count <= 1)
                return false;
            int idx = Profiles.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (idx < 0)
                return false;
            var list = new List<PadProfile>(Profiles);
            list.RemoveAt(idx);
            if (string.Equals(ActiveProfileName, name, StringComparison.OrdinalIgnoreCase))
                ActiveProfileName = list[Math.Min(idx, list.Count - 1)].Name;
            Profiles = list;
            return true;
        }

        public Color ResolveLightbar(Color themeColor)
        {
            var p = ActiveProfile;
            if (p.LightbarR < 0 || p.LightbarG < 0 || p.LightbarB < 0)
                return themeColor;
            return Color.FromArgb(
                Math.Clamp(p.LightbarR, 0, 255),
                Math.Clamp(p.LightbarG, 0, 255),
                Math.Clamp(p.LightbarB, 0, 255));
        }
    }
}
