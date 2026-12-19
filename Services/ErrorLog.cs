using DualSenseApp.Config;

namespace DualSenseApp.Services
{
    /// <summary>Appends unexpected errors to error.log next to config.json.</summary>
    public static class ErrorLog
    {
        private static readonly object Gate = new();
        public static string Path => System.IO.Path.Combine(ConfigStore.Directory, "error.log");

        public static void Write(string context, Exception ex)
        {
            try
            {
                lock (Gate)
                {
                    var info = new FileInfo(Path);
                    if (info.Exists && info.Length > 512 * 1024)
                        info.Delete();
                    File.AppendAllText(Path,
                        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
                }
            }
            catch { }
        }
    }
}
