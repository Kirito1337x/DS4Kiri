using Microsoft.Win32;

namespace DualSenseApp.Services
{
    public static class StartupService
    {
        public const string MinimizedArg = "--minimized";

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "DS4Kiri";
        private const string LegacyValueName = "DualSenseApp";

        public static void Apply(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
                                ?? Registry.CurrentUser.CreateSubKey(RunKey);
                if (key == null)
                    return;

                if (key.GetValue(LegacyValueName) != null)
                    key.DeleteValue(LegacyValueName, throwOnMissingValue: false);

                if (enabled)
                {
                    string? exe = Environment.ProcessPath;
                    if (!string.IsNullOrEmpty(exe))
                        key.SetValue(ValueName, $"\"{exe}\" {MinimizedArg}");
                }
                else
                {
                    key.DeleteValue(ValueName, throwOnMissingValue: false);
                }
            }
            catch { }
        }

        /// <summary>True when the Run entry exists and points to this exe.</summary>
        public static bool IsRegisteredForThisExe()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                string? value = key?.GetValue(ValueName) as string;
                string? exe = Environment.ProcessPath;
                return value != null && exe != null &&
                       value.Contains(exe, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }
}
