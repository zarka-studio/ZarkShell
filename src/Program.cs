using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

[assembly: AssemblyTitle("ZarkaShell")]
[assembly: AssemblyDescription("Floating Taskbar, Interactive Wallpaper Dashboard & Theme Studio by Zarka Studio")]
[assembly: AssemblyCompany("Zarka Studio")]
[assembly: AssemblyProduct("ZarkaShell")]
[assembly: AssemblyCopyright("Copyright © Zarka Studio")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace AuraBar
{
    public static class Log
    {
        public static volatile bool Enabled = true;
        private static readonly object _logLock = new object();
        private static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell", "error.log");

        public static string LogDirectory { get { return Path.GetDirectoryName(LogPath); } }
        public static string ErrorLogPath { get { return LogPath; } }

        public static string BuildDiagnosticsReport(AppConfig cfg)
        {
            var sb = new StringBuilder();
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) ?? "";
            sb.AppendLine("=== ZarkaShell Diagnostics ===");
            sb.AppendLine("Version: v" + AppUpdater.GetCurrentVersionString() + " (" + (AppUpdater.IsInstalledMode() ? "Installed" : "Portable") + ")");
            sb.AppendLine("Timestamp: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture));
            sb.AppendLine("OS: " + Environment.OSVersion + " (64-bit OS: " + Environment.Is64BitOperatingSystem + ", 64-bit Proc: " + Environment.Is64BitProcess + ")");
            sb.AppendLine("Runtime: .NET " + Environment.Version + " | Culture: " + System.Globalization.CultureInfo.CurrentUICulture.Name);
            sb.AppendLine("RenderMode: " + RenderOptions.ProcessRenderMode);

            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "Process: WS={0:0.0} MB | Private={1:0.0} MB | Handles={2} | Threads={3}",
                        p.WorkingSet64 / (1024.0 * 1024.0), p.PrivateMemorySize64 / (1024.0 * 1024.0), p.HandleCount, p.Threads.Count));
                }
            }
            catch { }

            try
            {
                var screens = MonitorManager.GetAllScreens();
                sb.AppendLine("Displays (" + screens.Count + "):");
                for (int i = 0; i < screens.Count; i++)
                {
                    var s = screens[i];
                    sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "  [{0}] {1:0}x{2:0} DIP @ {3:0}% DPI{4}",
                        i, s.WidthDip, s.HeightDip, s.DpiScale * 100.0, s.IsPrimary ? " (Primary)" : ""));
                }
            }
            catch { }

            if (cfg != null)
            {
                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Config: Lang={0} | Theme={1} | Pos={2} | BarMon={3} | HudPreset={4} | HudScale={5}% | HudOpacity={6}% | HUD={7} | Prayer={8}",
                    cfg.Language, cfg.Theme, cfg.Position, cfg.BarMonitorMode, cfg.HudLayoutPreset,
                    cfg.HudScalePercent, cfg.HudOpacityPercent, cfg.ShowDesktopWidget, cfg.ShowPrayerTimes));
            }

            sb.AppendLine("--- Recent error.log (last 10 lines) ---");
            try
            {
                if (File.Exists(LogPath))
                {
                    var lines = File.ReadAllLines(LogPath, Encoding.UTF8);
                    int start = Math.Max(0, lines.Length - 10);
                    for (int i = start; i < lines.Length; i++)
                    {
                        string ln = lines[i];
                        if (!string.IsNullOrEmpty(userProfile))
                            ln = ln.Replace(userProfile, "%USERPROFILE%");
                        sb.AppendLine(ln);
                    }
                }
                else
                {
                    sb.AppendLine("No errors logged.");
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine("Could not read error.log: " + ex.Message);
            }

            return sb.ToString().TrimEnd();
        }

        public static void Error(string where, Exception ex)
        {
            if (!Enabled) return;
            try
            {
                lock (_logLock)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                    // Rotate log cleanly once it exceeds 256 KB so disk usage stays bounded without abrupt loss
                    var fi = new FileInfo(LogPath);
                    if (fi.Exists && fi.Length > 256 * 1024)
                    {
                        string oldPath = LogPath + ".old";
                        if (File.Exists(oldPath)) File.Delete(oldPath);
                        File.Move(LogPath, oldPath);
                    }
                    File.AppendAllText(LogPath, string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}: {2}\r\n", DateTime.Now, where, ex));
                }
            }
            catch { }
        }
    }

    public static class Program
    {
        private static Mutex _mutex;
        private static MainBarWindow _mainWin;

        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && string.Equals(args[0], "--clean-admin", StringComparison.OrdinalIgnoreCase))
            {
                Environment.ExitCode = JunkCleaner.RunElevatedCli(args);
                return;
            }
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
            int renderFaultCount = 0;
            DateTime lastRenderFaultUtc = DateTime.MinValue;
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Error("DispatcherUnhandledException", e.Exception);
                bool isRenderFault = IsRenderChannelException(e.Exception);
                if (isRenderFault)
                {
                    if ((DateTime.UtcNow - lastRenderFaultUtc).TotalSeconds > 15) renderFaultCount = 0;
                    lastRenderFaultUtc = DateTime.UtcNow;
                    renderFaultCount++;

                    try
                    {
                        if (RenderOptions.ProcessRenderMode != RenderMode.SoftwareOnly)
                            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
                        LiquidGlassRenderer.ReleaseWallpaperCache();
                        if (_mainWin != null) _mainWin.Dispatcher.BeginInvoke(new Action(() => _mainWin.RecoverFromRenderFault()));
                    }
                    catch { }

                    // If software fallback still repeats rapidly, restart cleanly instead of leaving frozen UI
                    if (renderFaultCount >= 4)
                    {
                        e.Handled = true;
                        try
                        {
                            string exe = Assembly.GetExecutingAssembly().Location;
                            if (_mainWin != null) _mainWin.CleanupAndRestore();
                            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                            {
                                using (var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })) { }
                            }
                            app.Shutdown();
                        }
                        catch { }
                        return;
                    }
                }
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

        private static bool IsRenderChannelException(Exception ex)
        {
            while (ex != null)
            {
                string msg = ex.Message ?? "";
                string stk = ex.StackTrace ?? "";
                if (ex is OutOfMemoryException && (stk.IndexOf("DUCE", StringComparison.OrdinalIgnoreCase) >= 0 || stk.IndexOf("SyncFlush", StringComparison.OrdinalIgnoreCase) >= 0 || msg.IndexOf("DUCE", StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
                var comEx = ex as COMException;
                if (comEx != null && ((uint)comEx.ErrorCode == 0x88980406 || (uint)comEx.ErrorCode == 0x8007000E))
                    return true;
                ex = ex.InnerException;
            }
            return false;
        }
    }
}
