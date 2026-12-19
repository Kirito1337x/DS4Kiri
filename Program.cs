using DualSenseApp.Native;
using DualSenseApp.Services;
using DualSenseApp.Ui;

namespace DualSenseApp
{
    internal static class Program
    {
        private const string MutexName = @"Local\DS4Kiri.SingleInstance";

        [STAThread]
        private static void Main(string[] args)
        {
            // Two instances would fight over the same controller: bring the running one forward instead.
            using var mutex = new Mutex(initiallyOwned: true, MutexName, out bool firstInstance);
            if (!firstInstance)
            {
                NativeMethods.PostMessage(NativeMethods.HwndBroadcast, NativeMethods.WmShowInstance, IntPtr.Zero, IntPtr.Zero);
                return;
            }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => ReportCrash(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                    ErrorLog.Write("Unhandled exception", ex);
            };

            ApplicationConfiguration.Initialize();
            bool startMinimized = args.Any(a => string.Equals(a, StartupService.MinimizedArg, StringComparison.OrdinalIgnoreCase));
            Application.Run(new MainForm(startMinimized));
        }

        private static void ReportCrash(Exception ex)
        {
            ErrorLog.Write("UI exception", ex);
            MessageBox.Show(
                $"Something went wrong:\n\n{ex.GetBaseException().Message}\n\nDetails were saved to:\n{ErrorLog.Path}",
                "DS4Kiri",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }
}
