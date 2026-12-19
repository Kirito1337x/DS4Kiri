using System.Text.Json;
using System.Text.Json.Serialization;
using DualSenseApp.Ui;

namespace DualSenseApp.Config
{
    public static class ConfigStore
    {
        private const string FileName = "config.json";
        private static readonly object SaveLock = new();

        /// <summary>
        /// Folder that holds config.json and the error log.
        /// Portable mode (a config.json next to the exe, or a writable app folder) keeps
        /// everything beside the exe; otherwise %APPDATA%\DS4Kiri is used, so the app
        /// also works when it is installed in a read-only folder like Program Files.
        /// </summary>
        public static readonly string Directory = ResolveDirectory();

        public static readonly string Path = System.IO.Path.Combine(Directory, FileName);

        private static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() }
        };

        public static AppConfig Load()
        {
            if (File.Exists(Path))
            {
                try
                {
                    var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Path), Options)
                              ?? new AppConfig();
                    Normalize(cfg);
                    return cfg;
                }
                catch
                {
                    // Keep the broken file instead of silently overwriting the user's profiles.
                    try { File.Copy(Path, Path + ".bad", overwrite: true); } catch { }
                }
            }

            var fresh = new AppConfig();
            fresh.EnsureProfiles();
            return fresh;
        }

        public static void Save(AppConfig config)
        {
            lock (SaveLock)
            {
                try
                {
                    string tmp = Path + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(config, Options));
                    File.Move(tmp, Path, overwrite: true);
                }
                catch { }
            }
        }

        private static void Normalize(AppConfig cfg)
        {
            cfg.EnsureProfiles();
            if (cfg.ConfigVersion < AppConfig.CurrentVersion)
            {
                // The theme list changed in v2: start from the kirito1337.org theme.
                cfg.ThemeIndex = 0;
                cfg.ConfigVersion = AppConfig.CurrentVersion;
            }
            cfg.ThemeIndex = Math.Clamp(cfg.ThemeIndex, 0, Theme.All.Length - 1);

            // Legacy global deadzone: move it into the default profile.
            if (cfg.DeadzonePercent is >= 0)
            {
                var def = cfg.Profiles.FirstOrDefault(p =>
                              string.Equals(p.Name, "Default", StringComparison.OrdinalIgnoreCase))
                          ?? cfg.Profiles[0];
                def.DeadzonePercent = cfg.DeadzonePercent.Value;
                cfg.DeadzonePercent = null;
            }

            foreach (var p in cfg.Profiles)
            {
                p.ProcessNames ??= new List<string>();
                p.ButtonRemapping ??= new ButtonRemapping();
                p.Macro ??= new MacroConfig();
                if (p.LegacyUniversalMode)
                {
                    p.XboxMode = true; // Universal mode is now part of Xbox 360 mode
                    p.LegacyUniversalMode = false;
                }
                p.DeadzonePercent = Math.Clamp(p.DeadzonePercent, 0, 25);
                p.StickSensitivityL = Math.Clamp(p.StickSensitivityL, 10, 150);
                p.StickSensitivityR = Math.Clamp(p.StickSensitivityR, 10, 150);
                p.VibrationIntensity = Math.Clamp(p.VibrationIntensity, 0, 150);
                if (string.IsNullOrWhiteSpace(p.Name))
                    p.Name = "Profile";
                p.Name = p.Name.Trim();
            }

            // Profile names are used as keys: drop duplicates.
            cfg.Profiles = cfg.Profiles
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .Select(grp => grp.First())
                .ToList();
            if (cfg.FindProfile(cfg.ActiveProfileName ?? "") == null)
                cfg.ActiveProfileName = cfg.Profiles[0].Name;

            cfg.Hotkeys ??= new HotkeyConfig();
        }

        private static string ResolveDirectory()
        {
            string appDir = AppContext.BaseDirectory;
            if (File.Exists(System.IO.Path.Combine(appDir, FileName)) || IsWritable(appDir))
                return appDir;

            string roaming = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DS4Kiri");
            try { System.IO.Directory.CreateDirectory(roaming); } catch { }
            return roaming;
        }

        private static bool IsWritable(string dir)
        {
            try
            {
                string probe = System.IO.Path.Combine(dir, ".ds4kiri-write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
