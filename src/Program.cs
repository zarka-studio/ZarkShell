using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

[assembly: AssemblyTitle("ZarkaShell")]
[assembly: AssemblyDescription("Floating Taskbar, Interactive Wallpaper Dashboard & Theme Studio by Zarka Studio")]
[assembly: AssemblyCompany("Zarka Studio")]
[assembly: AssemblyProduct("ZarkaShell")]
[assembly: AssemblyCopyright("Copyright © Zarka Studio")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace AuraBar
{
    public static class Log
    {
        private static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell", "error.log");

        public static void Error(string where, Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                // keep log small
                var fi = new FileInfo(LogPath);
                if (fi.Exists && fi.Length > 256 * 1024) File.Delete(LogPath);
                File.AppendAllText(LogPath, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}: {2}\r\n", DateTime.Now, where, ex));
            }
            catch { }
        }
    }

    public static class Program
    {
        private static Mutex _mutex;
        private static MainBarWindow _mainWin;

        [STAThread]
        public static void Main()
        {
            bool createdNew;
            _mutex = new Mutex(false, "Local\\ZarkaShell_SingleInstance_Mutex", out createdNew);
            bool acquired = false;
            try
            {
                acquired = _mutex.WaitOne(0, false);
            }
            catch (AbandonedMutexException)
            {
                // Previous instance crashed hard without releasing the mutex — recover cleanly!
                acquired = true;
            }
            if (!acquired)
            {
                try { _mutex.Dispose(); } catch { }
                return;
            }

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Log.Error("UnhandledException", e.ExceptionObject as Exception);
                NativeMethods.UnregisterAppBar();
                NativeMethods.SetNativeTaskbarVisible(true);
                NativeMethods.RestoreOriginalWorkArea();
            };

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // A bug in one click handler / timer must not kill the whole bar.
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Error("DispatcherUnhandledException", e.Exception);
                e.Handled = true;
            };

            app.Exit += (s, e) =>
            {
                if (_mainWin != null) _mainWin.CleanupAndRestore();
                NativeMethods.UnregisterAppBar();
                NativeMethods.SetNativeTaskbarVisible(true);
                NativeMethods.RestoreOriginalWorkArea();
                if (_mutex != null) { try { _mutex.ReleaseMutex(); _mutex.Dispose(); } catch { } }
            };

            _mainWin = new MainBarWindow();
            app.Run(_mainWin);
        }
    }
}
