using System.Diagnostics;
using DualSenseApp.Hid;

namespace DualSenseApp.Services
{
    public static class HidHideService
    {
        public const string CliPath = @"C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe";

        private static readonly object Gate = new();
        private static Task _queue = Task.CompletedTask;

        public static bool Installed => File.Exists(CliPath);

        /// <summary>
        /// Queues the HidHide update on a background task so the UI and the
        /// controller polling loop never block on HidHideCLI (it can take seconds).
        /// Calls run one at a time, in order.
        /// </summary>
        public static void ApplyAsync(bool enableCloak, string? devicePath, bool forceAdminPrompt = false)
        {
            if (!Installed)
                return;
            lock (Gate)
                _queue = _queue.ContinueWith(_ => Apply(enableCloak, devicePath, forceAdminPrompt),
                    TaskScheduler.Default);
        }

        /// <summary>Waits for queued updates (used on exit).</summary>
        public static void Flush(int timeoutMs)
        {
            Task pending;
            lock (Gate)
                pending = _queue;
            try { pending.Wait(timeoutMs); } catch { }
        }

        public static void Apply(bool enableCloak, string? devicePath, bool forceAdminPrompt = false)
        {
            if (!Installed)
                return;

            try
            {
                string currentExe = Environment.ProcessPath ?? "";
                var parts = new List<string>();
                if (!string.IsNullOrEmpty(currentExe))
                    parts.Add($"\"{CliPath}\" --app-reg \"{currentExe}\"");

                string? instanceId = ToInstanceId(devicePath);
                if (!string.IsNullOrWhiteSpace(instanceId))
                {
                    parts.Add(enableCloak
                        ? $"\"{CliPath}\" --dev-hide \"{instanceId}\""
                        : $"\"{CliPath}\" --dev-unhide \"{instanceId}\"");
                }

                foreach (int pid in SonyPad.SonyPids)
                {
                    parts.Add(enableCloak
                        ? $"\"{CliPath}\" --dev-hide \"HID\\VID_054C&PID_{pid:X4}\""
                        : $"\"{CliPath}\" --dev-unhide \"HID\\VID_054C&PID_{pid:X4}\"");
                }

                parts.Add(enableCloak
                    ? $"\"{CliPath}\" --cloak-on"
                    : $"\"{CliPath}\" --cloak-off");

                string cmd = "/c \"" + string.Join(" & ", parts) + "\"";
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmd,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = true,
                    UseShellExecute = forceAdminPrompt,
                    Verb = forceAdminPrompt ? "runas" : ""
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(forceAdminPrompt ? 30000 : 4000);
            }
            catch { }
        }

        private static string? ToInstanceId(string? devicePath)
        {
            if (string.IsNullOrWhiteSpace(devicePath))
                return null;
            string id = devicePath;
            if (id.StartsWith(@"\\?\", StringComparison.Ordinal))
                id = id[4..];
            id = id.Replace('#', '\\');
            int guid = id.IndexOf('{');
            if (guid > 0)
                id = id[..guid].TrimEnd('\\');
            return id.ToUpperInvariant();
        }
    }
}
