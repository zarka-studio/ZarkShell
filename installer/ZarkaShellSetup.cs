using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

[assembly: AssemblyTitle("ZarkaShell Setup")]
[assembly: AssemblyDescription("Installer & Uninstaller for ZarkaShell by Zarka Studio")]
[assembly: AssemblyCompany("Zarka Studio")]
[assembly: AssemblyProduct("ZarkaShell")]
[assembly: AssemblyCopyright("Copyright © 2026 Zarka Studio")]
[assembly: AssemblyVersion("1.4.1.0")]
[assembly: AssemblyFileVersion("1.4.1.0")]

namespace ZarkaShellSetup
{
    public static class SetupProgram
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool uninstallMode = false;
            bool silentMode = false;
            bool installSilent = false;
            if (args != null)
            {
                foreach (var a in args)
                {
                    if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase))
                    {
                        uninstallMode = true;
                    }
                    else if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/silent", StringComparison.OrdinalIgnoreCase))
                    {
                        silentMode = true;
                    }
                    else if (string.Equals(a, "--install", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/install", StringComparison.OrdinalIgnoreCase))
                    {
                        installSilent = true;
                    }
                }
            }

            if (installSilent && !uninstallMode)
            {
                SetupWindow.RunSilentFullInstall();
                return;
            }
            if (silentMode && !uninstallMode)
            {
                SetupWindow.RunSilentUpgrade();
                return;
            }

            var app = new Application();
            app.Run(new SetupWindow(uninstallMode));
        }
    }

    public class SetupWindow : Window
    {
        private const string AppVersion = "1.4.1";
        private static readonly string InstallDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Zarka Studio", "ZarkaShell");
        private static readonly string LegacyInstallDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZarkaShell");
        private static readonly string AppDataDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell");
        private static readonly string StartMenuDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Zarka Studio");
        private static readonly string StartMenuLink = System.IO.Path.Combine(StartMenuDir, "ZarkaShell.lnk");
        private static readonly string LegacyStartMenuLink = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), "ZarkaShell.lnk");
        private static readonly string DesktopLink = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ZarkaShell.lnk");
        private const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZarkaShell";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string cls, string title);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string cls, string title);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int cmd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private readonly bool _uninstall;
        private TextBlock _statusTb;
        private ProgressBar _progress;
        private Button _primaryBtn;
        private Button _cancelBtn;
        private CheckBox _chkAutoStart;
        private CheckBox _chkDesktopIcon;
        private CheckBox _chkLaunchAfter;
        private CheckBox _chkDeleteUserData;
        private bool _busy;
        private bool _done;

        public SetupWindow(bool uninstallMode)
        {
            _uninstall = uninstallMode;
            Title = uninstallMode ? "Uninstall ZarkaShell — Zarka Studio" : "ZarkaShell Setup v" + AppVersion + " — Zarka Studio";
            Width = 480;
            Height = uninstallMode ? 330 : 418;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            var bgBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            bgBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF0E121D"), 0.0));
            bgBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FF090B12"), 1.0));
            bgBrush.Freeze();

            var root = new Border
            {
                Background = bgBrush,
                BorderBrush = BrushHex("#FF283248"),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(24, 20, 24, 22)
            };

            var outer = new DockPanel();

            // Draggable top title bar
            var topBar = new DockPanel { Margin = new Thickness(0, 0, 0, 18), Background = Brushes.Transparent };
            topBar.MouseLeftButtonDown += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); };

            var closeBtn = new Button
            {
                Content = "✕",
                Width = 28,
                Height = 28,
                Background = Brushes.Transparent,
                Foreground = BrushHex("#FF94A3B8"),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                FontSize = 13
            };
            closeBtn.Click += (s, e) => { if (!_busy) Close(); };
            DockPanel.SetDock(closeBtn, Dock.Right);
            topBar.Children.Add(closeBtn);

            // Brand header
            var brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var logoGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            logoGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#38BDF8"), 0.0));
            logoGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#8B5CF6"), 1.0));
            logoGrad.Freeze();
            var logoBadge = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(11),
                Background = logoGrad,
                Margin = new Thickness(0, 0, 13, 0),
                Child = new TextBlock
                {
                    Text = "Z",
                    FontSize = 22,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            var brandText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            brandText.Children.Add(new TextBlock
            {
                Text = uninstallMode ? "Uninstall ZarkaShell" : "ZarkaShell v" + AppVersion,
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = BrushHex("#FFF8FAFC")
            });
            brandText.Children.Add(new TextBlock
            {
                Text = "by Zarka Studio · Floating Taskbar & Wallpaper Dashboard",
                FontSize = 11.5,
                Foreground = BrushHex("#FF94A3B8")
            });
            brandRow.Children.Add(logoBadge);
            brandRow.Children.Add(brandText);
            topBar.Children.Add(brandRow);
            DockPanel.SetDock(topBar, Dock.Top);
            outer.Children.Add(topBar);

            // Footer buttons
            var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
            _primaryBtn = CreateStyledButton(uninstallMode ? "Uninstall Now" : "Install ZarkaShell",
                uninstallMode ? "#FFEF4444" : "#FF3B82F6", Brushes.White);
            _primaryBtn.Click += OnPrimaryClick;
            DockPanel.SetDock(_primaryBtn, Dock.Right);
            footer.Children.Add(_primaryBtn);

            _cancelBtn = CreateStyledButton("Cancel", "#FF1E2433", BrushHex("#FFCBD5E1"));
            _cancelBtn.Margin = new Thickness(0, 0, 10, 0);
            _cancelBtn.Click += (s, e) => { if (!_busy) Close(); };
            DockPanel.SetDock(_cancelBtn, Dock.Right);
            footer.Children.Add(_cancelBtn);

            footer.Children.Add(new TextBlock
            {
                Text = "MIT License · Zarka Studio",
                FontSize = 10.5,
                Foreground = BrushHex("#FF64748B"),
                VerticalAlignment = VerticalAlignment.Center
            });
            DockPanel.SetDock(footer, Dock.Bottom);
            outer.Children.Add(footer);

            // Body
            var body = new StackPanel();
            if (!uninstallMode)
            {
                var infoCard = new Border
                {
                    Background = BrushHex("#FF141926"),
                    BorderBrush = BrushHex("#FF232B3E"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 11, 14, 11),
                    Margin = new Thickness(0, 0, 0, 14)
                };
                var infoStack = new StackPanel();
                infoStack.Children.Add(new TextBlock
                {
                    Text = "INSTALL LOCATION (NO ADMIN REQUIRED)",
                    FontSize = 10,
                    FontWeight = FontWeights.Bold,
                    Foreground = BrushHex("#FF38BDF8"),
                    Margin = new Thickness(0, 0, 0, 3)
                });
                infoStack.Children.Add(new TextBlock
                {
                    Text = InstallDir,
                    FontSize = 12,
                    Foreground = BrushHex("#FFE2E8F0"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                infoStack.Children.Add(new TextBlock
                {
                    Text = "Lightweight (~660 KB), Multi-Monitor Floating Taskbar, Adaptive Wallpaper HUD, SMTC Media Card, Volume Mixer, and English / Indonesian UI.",
                    FontSize = 11,
                    Foreground = BrushHex("#FF94A3B8"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 5, 0, 0)
                });
                infoCard.Child = infoStack;
                body.Children.Add(infoCard);

                _chkAutoStart = MakeCheckBox("Launch automatically when Windows starts (Instant startup)", true);
                _chkDesktopIcon = MakeCheckBox("Create ZarkaShell shortcut on Desktop", true);
                _chkLaunchAfter = MakeCheckBox("Launch ZarkaShell after installation", true);
                body.Children.Add(_chkAutoStart);
                body.Children.Add(_chkDesktopIcon);
                body.Children.Add(_chkLaunchAfter);
            }
            else
            {
                var warnCard = new Border
                {
                    Background = BrushHex("#FF1C1418"),
                    BorderBrush = BrushHex("#FF4A2530"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 11, 14, 11),
                    Margin = new Thickness(0, 0, 0, 14),
                    Child = new TextBlock
                    {
                        Text = "Uninstalling ZarkaShell will stop the app, restore the native Windows taskbar, and cleanly remove all shortcuts and startup entries.",
                        FontSize = 12,
                        Foreground = BrushHex("#FFE2E8F0"),
                        TextWrapping = TextWrapping.Wrap
                    }
                };
                body.Children.Add(warnCard);
                _chkDeleteUserData = MakeCheckBox("Also remove settings, notes & custom wallpapers (%APPDATA%\\ZarkaShell)", false);
                body.Children.Add(_chkDeleteUserData);
            }

            _statusTb = new TextBlock
            {
                Text = uninstallMode ? "Ready to uninstall ZarkaShell." : "Ready to install ZarkaShell v" + AppVersion + ".",
                FontSize = 11.5,
                Foreground = BrushHex("#FFCBD5E1"),
                Margin = new Thickness(2, 14, 2, 6)
            };
            body.Children.Add(_statusTb);

            _progress = new ProgressBar
            {
                Height = 6,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Background = BrushHex("#FF1E2433"),
                Foreground = BrushHex(uninstallMode ? "#FFEF4444" : "#FF38BDF8"),
                BorderThickness = new Thickness(0)
            };
            body.Children.Add(_progress);

            outer.Children.Add(body);
            root.Child = outer;
            Content = root;

            Closing += (s, e) => { if (_busy) e.Cancel = true; };
            Closed += (s, e) =>
            {
                if (_uninstall && _done)
                    ScheduleSelfCleanup(InstallDir);
            };
        }

        private async void OnPrimaryClick(object sender, RoutedEventArgs e)
        {
            if (_done) { Close(); return; }
            if (_busy) return;
            _busy = true;
            _primaryBtn.IsEnabled = false;
            _cancelBtn.IsEnabled = false;

            if (_uninstall)
            {
                bool delData = _chkDeleteUserData != null && _chkDeleteUserData.IsChecked == true;
                await RunUninstallAsync(delData);
            }
            else
            {
                bool autoStart = _chkAutoStart != null && _chkAutoStart.IsChecked == true;
                bool deskIcon = _chkDesktopIcon != null && _chkDesktopIcon.IsChecked == true;
                bool launch = _chkLaunchAfter != null && _chkLaunchAfter.IsChecked == true;
                await RunInstallAsync(autoStart, deskIcon, launch);
            }
        }

        private void SetStep(string msg, double pct)
        {
            Dispatcher.Invoke(() =>
            {
                _statusTb.Text = msg;
                _progress.Value = pct;
            });
        }

        public static void RunSilentFullInstall()
        {
            try
            {
                StopRunningProcesses();
                CleanupLegacyInstallLocations();
                Directory.CreateDirectory(InstallDir);
                string targetExe = System.IO.Path.Combine(InstallDir, "ZarkaShell.exe");
                ExtractEmbeddedPayload("ZarkaShell.exe", targetExe);

                string selfPath = Assembly.GetExecutingAssembly().Location;
                string uninstExe = System.IO.Path.Combine(InstallDir, "Uninstall.exe");
                if (!string.Equals(System.IO.Path.GetFullPath(selfPath), System.IO.Path.GetFullPath(uninstExe), StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Copy(selfPath, uninstExe, true); } catch { }
                }

                CreateShortcut(StartMenuLink, targetExe, "ZarkaShell — Desktop & Wallpaper Dashboard by Zarka Studio");
                CreateShortcut(DesktopLink, targetExe, "ZarkaShell — Desktop & Wallpaper Dashboard by Zarka Studio");
                RegisterAddRemovePrograms(targetExe, uninstExe);
                RegisterAutoStart(targetExe);
                LaunchDetached(targetExe);
            }
            catch { }
        }

        public static void RunSilentUpgrade()
        {
            try
            {
                StopRunningProcesses();
                CleanupLegacyInstallLocations();
                Directory.CreateDirectory(InstallDir);
                string targetExe = System.IO.Path.Combine(InstallDir, "ZarkaShell.exe");
                ExtractEmbeddedPayload("ZarkaShell.exe", targetExe);

                string selfPath = Assembly.GetExecutingAssembly().Location;
                string uninstExe = System.IO.Path.Combine(InstallDir, "Uninstall.exe");
                if (!string.Equals(System.IO.Path.GetFullPath(selfPath), System.IO.Path.GetFullPath(uninstExe), StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Copy(selfPath, uninstExe, true); } catch { }
                }

                RegisterAddRemovePrograms(targetExe, uninstExe);
                CreateShortcut(StartMenuLink, targetExe, "ZarkaShell — Desktop & Wallpaper Dashboard by Zarka Studio");
                try
                {
                    using (var rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                    {
                        if (rk != null && (rk.GetValue("ZarkaShell") != null || rk.GetValue("AuraBar") != null))
                            RegisterAutoStart(targetExe);
                    }
                }
                catch { }
                LaunchDetached(targetExe);

                // Clean up temporary downloaded updater executable inside %APPDATA%\ZarkaShell\updates\
                string updatesRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppDataDir, "updates"));
                string fullSelf = System.IO.Path.GetFullPath(selfPath);
                if (fullSelf.StartsWith(updatesRoot + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    ScheduleTempFileDelete(fullSelf);
                }
            }
            catch { }
        }

        private static void ScheduleTempFileDelete(string filePath)
        {
            try
            {
                const string script =
                    "$p = [int]$env:ZARKASHELL_UNINST_PID;" +
                    "if ($p -gt 0) { Wait-Process -Id $p -Timeout 10 -ErrorAction SilentlyContinue };" +
                    "Start-Sleep -Milliseconds 300;" +
                    "$f = $env:ZARKASHELL_CLEANUP_FILE;" +
                    "if ($f -and (Test-Path -LiteralPath $f)) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }";
                string b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + b64)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                psi.EnvironmentVariables["ZARKASHELL_CLEANUP_FILE"] = filePath;
                psi.EnvironmentVariables["ZARKASHELL_UNINST_PID"] = Process.GetCurrentProcess().Id.ToString();
                psi.WorkingDirectory = System.IO.Path.GetTempPath();
                using (var p = Process.Start(psi)) { }
            }
            catch { }
        }

        private async Task RunInstallAsync(bool autoStart, bool desktopShortcut, bool launchAfter)
        {
            try
            {
                await Task.Run(() =>
                {
                    SetStep("Stopping running ZarkaShell instances...", 15);
                    StopRunningProcesses();
                    CleanupLegacyInstallLocations();

                    SetStep("Copying application files to " + InstallDir + "...", 40);
                    Directory.CreateDirectory(InstallDir);
                    string targetExe = System.IO.Path.Combine(InstallDir, "ZarkaShell.exe");
                    ExtractEmbeddedPayload("ZarkaShell.exe", targetExe);

                    // Copy self as Uninstall.exe (if not already running from Uninstall.exe)
                    string selfPath = Assembly.GetExecutingAssembly().Location;
                    string uninstExe = System.IO.Path.Combine(InstallDir, "Uninstall.exe");
                    if (!string.Equals(System.IO.Path.GetFullPath(selfPath), System.IO.Path.GetFullPath(uninstExe), StringComparison.OrdinalIgnoreCase))
                    {
                        File.Copy(selfPath, uninstExe, true);
                    }

                    SetStep("Creating Start Menu & Desktop shortcuts...", 65);
                    CreateShortcut(StartMenuLink, targetExe, "ZarkaShell — Desktop & Wallpaper Dashboard by Zarka Studio");
                    if (desktopShortcut)
                        CreateShortcut(DesktopLink, targetExe, "ZarkaShell — Desktop & Wallpaper Dashboard by Zarka Studio");

                    SetStep("Registering app in Windows Settings → Installed Apps...", 80);
                    RegisterAddRemovePrograms(targetExe, uninstExe);

                    if (autoStart)
                    {
                        SetStep("Configuring instant Windows startup...", 92);
                        RegisterAutoStart(targetExe);
                    }
                    else
                    {
                        RemoveAutoStart();
                    }

                    if (launchAfter)
                    {
                        SetStep("Launching ZarkaShell...", 98);
                        LaunchDetached(targetExe);
                    }
                });

                SetStep("✓ Installation complete! ZarkaShell is ready.", 100);
                _done = true;
                _busy = false;
                _primaryBtn.Content = "Finish";
                _primaryBtn.IsEnabled = true;
                _cancelBtn.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                _busy = false;
                _primaryBtn.IsEnabled = true;
                _cancelBtn.IsEnabled = true;
                SetStep("Installation failed: " + ex.Message, 0);
            }
        }

        private async Task RunUninstallAsync(bool deleteUserData)
        {
            try
            {
                await Task.Run(() =>
                {
                    SetStep("Stopping ZarkaShell & restoring Windows taskbar...", 25);
                    StopRunningProcesses();
                    try
                    {
                        IntPtr tray = FindWindow("Shell_TrayWnd", null);
                        if (tray != IntPtr.Zero) ShowWindow(tray, 5);
                        IntPtr sec = FindWindow("Shell_SecondaryTrayWnd", null);
                        if (sec != IntPtr.Zero) ShowWindow(sec, 5);
                        RestoreDesktopIconsIfHidden();
                    }
                    catch { }

                    SetStep("Removing Startup & Task Scheduler entries...", 50);
                    RemoveAutoStart();

                    SetStep("Removing shortcuts & app registration...", 75);
                    try { if (File.Exists(StartMenuLink)) File.Delete(StartMenuLink); } catch { }
                    try { if (File.Exists(LegacyStartMenuLink)) File.Delete(LegacyStartMenuLink); } catch { }
                    try { if (Directory.Exists(StartMenuDir) && Directory.GetFiles(StartMenuDir).Length == 0) Directory.Delete(StartMenuDir, false); } catch { }
                    try { if (File.Exists(DesktopLink)) File.Delete(DesktopLink); } catch { }
                    try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false); } catch { }

                    if (deleteUserData)
                    {
                        SetStep("Removing user settings & data...", 88);
                        try { if (Directory.Exists(AppDataDir)) Directory.Delete(AppDataDir, true); } catch { }
                    }

                    SetStep("Cleaning up installation folder...", 96);
                    string targetExe = System.IO.Path.Combine(InstallDir, "ZarkaShell.exe");
                    try { if (File.Exists(targetExe)) File.Delete(targetExe); } catch { }
                });

                SetStep("✓ ZarkaShell has been uninstalled from this PC.", 100);
                _done = true;
                _busy = false;
                _primaryBtn.Content = "Close";
                _primaryBtn.IsEnabled = true;
                _cancelBtn.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                _busy = false;
                _primaryBtn.IsEnabled = true;
                _cancelBtn.IsEnabled = true;
                SetStep("Uninstall failed: " + ex.Message, 0);
            }
        }

        private static void StopRunningProcesses()
        {
            foreach (string name in new[] { "ZarkaShell", "AuraBar" })
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try { p.CloseMainWindow(); } catch { }
                    finally { p.Dispose(); }
                }
            }
            System.Threading.Thread.Sleep(450);
            foreach (string name in new[] { "ZarkaShell", "AuraBar" })
            {
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.Kill();
                            p.WaitForExit(4000);
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            System.Threading.Thread.Sleep(150);
        }

        private static void ExtractEmbeddedPayload(string resourceName, string destPath)
        {
            var asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resourceName))
            {
                if (s == null)
                    throw new InvalidOperationException("Embedded payload " + resourceName + " was not found inside the installer.");
                using (var fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                {
                    s.CopyTo(fs);
                }
            }
        }

        private static void CleanupLegacyInstallLocations()
        {
            try { if (File.Exists(LegacyStartMenuLink)) File.Delete(LegacyStartMenuLink); } catch { }
            try
            {
                if (Directory.Exists(LegacyInstallDir) && !string.Equals(LegacyInstallDir, InstallDir, StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var f in new[] { "ZarkaShell.exe", "Uninstall.exe" })
                    {
                        string p = System.IO.Path.Combine(LegacyInstallDir, f);
                        if (File.Exists(p)) try { File.Delete(p); } catch { }
                    }
                    if (Directory.GetFiles(LegacyInstallDir).Length == 0 && Directory.GetDirectories(LegacyInstallDir).Length == 0)
                        Directory.Delete(LegacyInstallDir, false);
                }
            }
            catch { }
        }

        private static void LaunchDetached(string targetExe)
        {
            // Prefer launching via Task Scheduler logon task so ZarkaShell runs outside any parent Job Object
            try
            {
                var psiTask = new ProcessStartInfo("schtasks.exe", "/Run /TN \"ZarkaShell_InstantLogon\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using (var p = Process.Start(psiTask))
                {
                    if (p != null && p.WaitForExit(3000) && p.ExitCode == 0) return;
                }
            }
            catch { }

            try
            {
                using (var p = Process.Start(new ProcessStartInfo("explorer.exe", "\"" + targetExe + "\"") { UseShellExecute = true })) { }
            }
            catch
            {
                try { using (var p = Process.Start(new ProcessStartInfo(targetExe) { UseShellExecute = true })) { } } catch { }
            }
        }

        private static void CreateShortcut(string lnkPath, string targetExe, string desc)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                    if (sc != null)
                    {
                        try
                        {
                            var t = sc.GetType();
                            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
                            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { System.IO.Path.GetDirectoryName(targetExe) });
                            t.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
                            t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetExe + ",0" });
                            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                        }
                        finally { try { Marshal.FinalReleaseComObject(sc); } catch { } }
                    }
                }
                finally { try { Marshal.FinalReleaseComObject(shell); } catch { } }
            }
            catch { }
        }

        private static void RegisterAddRemovePrograms(string exePath, string uninstallExe)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
            {
                if (key == null) return;
                key.SetValue("DisplayName", "ZarkaShell");
                key.SetValue("DisplayVersion", AppVersion);
                key.SetValue("Publisher", "Zarka Studio");
                key.SetValue("DisplayIcon", exePath + ",0");
                key.SetValue("InstallLocation", InstallDir);
                key.SetValue("UninstallString", "\"" + uninstallExe + "\" --uninstall");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", 660, RegistryValueKind.DWord);
            }
        }

        private static void RegisterAutoStart(string exePath)
        {
            using (var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (runKey != null)
                {
                    runKey.DeleteValue("AuraBar", false);
                    runKey.SetValue("ZarkaShell", "\"" + exePath + "\"");
                }
            }
            try
            {
                using (var serKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize"))
                {
                    if (serKey != null) serKey.SetValue("StartupDelayInMSec", 0, RegistryValueKind.DWord);
                }
            }
            catch { }

            try
            {
                string userId = Environment.UserDomainName + "\\" + Environment.UserName;
                string xml =
                    "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(userId) + "</UserId></LogonTrigger></Triggers>\r\n" +
                    "  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(userId) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n" +
                    "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>\r\n" +
                    "  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exePath) + "</Command></Exec></Actions>\r\n" +
                    "</Task>";
                Directory.CreateDirectory(AppDataDir);
                string tmpXml = System.IO.Path.Combine(AppDataDir, "setup_task_" + Guid.NewGuid().ToString("N") + ".xml");
                File.WriteAllText(tmpXml, xml, Encoding.Unicode);
                try
                {
                    var psi = new ProcessStartInfo("schtasks.exe", "/Create /F /TN \"ZarkaShell_InstantLogon\" /XML \"" + tmpXml + "\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) { if (p != null) p.WaitForExit(4000); }
                }
                finally { try { File.Delete(tmpXml); } catch { } }
            }
            catch { }
        }

        private static void RemoveAutoStart()
        {
            try
            {
                using (var runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runKey != null)
                    {
                        runKey.DeleteValue("ZarkaShell", false);
                        runKey.DeleteValue("AuraBar", false);
                    }
                }
            }
            catch { }
            foreach (string tn in new[] { "ZarkaShell_InstantLogon", "AuraBar_InstantLogon" })
            {
                try
                {
                    var psi = new ProcessStartInfo("schtasks.exe", "/Delete /F /TN \"" + tn + "\"") { CreateNoWindow = true, UseShellExecute = false };
                    using (var p = Process.Start(psi)) { if (p != null) p.WaitForExit(3000); }
                }
                catch { }
            }
        }

        private static void RestoreDesktopIconsIfHidden()
        {
            try
            {
                IntPtr progman = FindWindow("Progman", null);
                IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (defView == IntPtr.Zero)
                {
                    IntPtr worker = IntPtr.Zero;
                    do
                    {
                        worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
                        if (worker != IntPtr.Zero)
                            defView = FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null);
                    } while (worker != IntPtr.Zero && defView == IntPtr.Zero);
                }
                if (defView != IntPtr.Zero)
                {
                    IntPtr listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
                    if (listView != IntPtr.Zero && !IsWindowVisible(listView))
                    {
                        PostMessage(defView, 0x0111, new IntPtr(0x7402), IntPtr.Zero);
                    }
                }
            }
            catch { }
        }

        private static void ScheduleSelfCleanup(string dir)
        {
            try
            {
                string fullDir = System.IO.Path.GetFullPath(dir);
                string expectedRoot = System.IO.Path.GetFullPath(InstallDir);
                if (!string.Equals(fullDir, expectedRoot, StringComparison.OrdinalIgnoreCase)) return;

                // Static PowerShell script passing path & PID ONLY via environment variables (0% cmd.exe/shell injection!)
                // Waits cleanly for Uninstall.exe to exit before removing InstallDir.
                const string script =
                    "$pidVal = [int]$env:ZARKASHELL_UNINST_PID;" +
                    "if ($pidVal -gt 0) { Wait-Process -Id $pidVal -Timeout 15 -ErrorAction SilentlyContinue };" +
                    "Start-Sleep -Milliseconds 350;" +
                    "$d = $env:ZARKASHELL_CLEANUP_DIR;" +
                    "if ($d -and $d.EndsWith('\\ZarkaShell') -and (Test-Path -LiteralPath $d)) {" +
                    "  Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue" +
                    "}";
                string b64 = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + b64)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = System.IO.Path.GetTempPath()
                };
                psi.EnvironmentVariables["ZARKASHELL_CLEANUP_DIR"] = fullDir;
                using (var cur = Process.GetCurrentProcess())
                {
                    psi.EnvironmentVariables["ZARKASHELL_UNINST_PID"] = cur.Id.ToString();
                }
                using (var p = Process.Start(psi)) { }
            }
            catch { }
        }

        private static SolidColorBrush BrushHex(string hex)
        {
            var b = (SolidColorBrush)(new BrushConverter().ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static CheckBox MakeCheckBox(string label, bool isChecked)
        {
            return new CheckBox
            {
                Content = label,
                IsChecked = isChecked,
                Foreground = BrushHex("#FFE2E8F0"),
                FontSize = 12,
                Margin = new Thickness(2, 0, 0, 8),
                Cursor = Cursors.Hand
            };
        }

        private static Button CreateStyledButton(string text, string bgHex, Brush fg)
        {
            var btn = new Button
            {
                Content = text,
                Background = BrushHex(bgHex),
                Foreground = fg,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(18, 8, 18, 8),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            return btn;
        }
    }
}
