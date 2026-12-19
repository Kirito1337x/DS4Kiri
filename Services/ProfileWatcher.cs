using System.Diagnostics;
using DualSenseApp.Config;
using DualSenseApp.Native;

namespace DualSenseApp.Services
{
    /// <summary>
    /// Switches to a profile when a matching process comes to the foreground and
    /// back to the previously selected profile when it leaves.
    /// It only reacts when the foreground process changes, so a profile the user
    /// picks by hand while a game is open is not overridden every scan.
    /// </summary>
    public sealed class ProfileWatcher : IDisposable
    {
        private readonly AppConfig _config;
        private readonly System.Windows.Forms.Timer _timer = new();
        private string _lastProcess = "";
        private string? _autoProfile;
        private string? _profileBeforeAuto;

        public event Action<PadProfile>? ProfileApplied;

        public ProfileWatcher(AppConfig config)
        {
            _config = config;
            _timer.Interval = 1500;
            _timer.Tick += (_, _) => Scan();
        }

        public void Start() => _timer.Start();
        public void Stop() => _timer.Stop();

        public void Scan()
        {
            string? process = GetForegroundProcessName();
            if (process == null)
                return; // our own window: keep the current profile
            if (string.Equals(process, _lastProcess, StringComparison.OrdinalIgnoreCase))
                return;
            _lastProcess = process;

            _config.EnsureProfiles();
            PadProfile? matched = null;
            if (!string.IsNullOrEmpty(process))
            {
                matched = _config.Profiles.FirstOrDefault(p =>
                    p.ProcessNames.Any(n =>
                        string.Equals(System.IO.Path.GetFileName(n), process, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(n, process, StringComparison.OrdinalIgnoreCase)));
            }

            if (matched != null)
            {
                if (string.Equals(_config.ActiveProfileName, matched.Name, StringComparison.OrdinalIgnoreCase))
                    return;
                _profileBeforeAuto ??= _config.ActiveProfileName;
                _config.ActiveProfileName = matched.Name;
                _autoProfile = matched.Name;
                ProfileApplied?.Invoke(matched);
                return;
            }

            if (_autoProfile == null)
                return;

            // Only restore if the user did not switch profile by hand meanwhile.
            bool stillAuto = string.Equals(_config.ActiveProfileName, _autoProfile, StringComparison.OrdinalIgnoreCase);
            string? restore = _profileBeforeAuto;
            _autoProfile = null;
            _profileBeforeAuto = null;
            if (!stillAuto)
                return;

            var fallback = _config.Profiles.FirstOrDefault(p =>
                               string.Equals(p.Name, restore, StringComparison.OrdinalIgnoreCase))
                           ?? _config.Profiles[0];
            _config.ActiveProfileName = fallback.Name;
            ProfileApplied?.Invoke(fallback);
        }

        private static string? GetForegroundProcessName()
        {
            try
            {
                IntPtr hwnd = NativeMethods.GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                    return "";
                NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == Environment.ProcessId)
                    return null;
                if (pid == 0)
                    return "";
                using var proc = Process.GetProcessById((int)pid);
                return proc.ProcessName + ".exe";
            }
            catch
            {
                return "";
            }
        }

        public void Dispose()
        {
            _timer.Stop();
            _timer.Dispose();
        }
    }
}
