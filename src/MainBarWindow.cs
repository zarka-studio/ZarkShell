using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraBar
{
    internal class DockIconSlot
    {
        public Border Wrapper;
        public ScaleTransform Scale;
        public TranslateTransform Translate;
        public TranslateTransform DragShift;
        public int PinnedIndex = -1;
        public double TargetScale = 1.0;
        public double TargetLift = 0.0;
        public string PreviewTitle;
        public string PreviewBadge;
        public List<string> PreviewLines;
        public IntPtr TargetWindowHwnd;
        public List<WindowInfo> TargetWindows;
        public ImageSource PreviewIcon;
    }

    public class MainBarWindow : Window
    {
        private AppConfig _cfg;
        private AuraTheme _theme;
        private readonly SystemMonitor _monitor = new SystemMonitor();
        private readonly DispatcherTimer _fastTimer;
        private readonly DispatcherTimer _metricsTimer;
        private readonly DispatcherTimer _eqTimer;

        private Border _dockShadowBackdrop;
        private Border _dockBorder;
        private Image _frostImage;
        private Border _tintLayer;
        private Border _sheenLine;
        private string _lastRefractSig = "";
        private bool _waveAnimating;
        private DispatcherTimer _previewDelayTimer;
        private Action _pendingPreviewAction;
        private Border _toastPill;
        private TextBlock _toastText;
        private DispatcherTimer _toastTimer;

        private StackPanel _centerDockHost;
        private StackPanel _dockAppsPanel;
        private readonly List<DockIconSlot> _dockSlots = new List<DockIconSlot>();
        private int _dragPinnedIndex = -1;
        private int _dragTargetIndex = -1;
        private double _dragStartX;
        private bool _isDraggingPinned;
        private DockIconSlot _dragSlot;
        private DockIconSlot _startSlot;
        private DockIconSlot _taskViewSlot;
        private HoverPreviewPopup _hoverPreview;
        private WindowPreviewPopup _livePreview;
        private DesktopWidgetWindow _desktopWidget;
        private string _lastWallpaperSig = "";

        // Inline Speakers Volume Widget
        private TextBlock _volPctText;
        private Border _volFillBar;
        private Border _volTrackBar;
        private TextBlock _volGlyph;
        private bool _draggingVol;

        // Quick Toggles, Volume Mixer & Clipboard
        private Border _wifiCircle;
        private TextBlock _wifiGlyph;
        private Border _volMixerCircle;
        private TextBlock _volMixerGlyph;
        private Border _togglesCircle;
        private Border _clipCircle;
        private Border _shelfCircle;
        private Border _shelfDot;
        private List<ClipboardEntry> _clipboardHistory = new List<ClipboardEntry>();
        private List<FileShelfItem> _fileShelfItems = new List<FileShelfItem>();
        private MediaStateInfo _lastMediaInfo;

        // Rich 2-Line Clock
        private TextBlock _clockMainText;
        private TextBlock _clockSecText;
        private TextBlock _clockDateText;

        // Dual-Bar CPU & RAM + Battery Widget
        private Border _statsPill;
        private Border _cpuFill;
        private TextBlock _cpuPctText;
        private Border _ramFill;
        private TextBlock _ramPctText;
        private TextBlock _batPctText;
        private TextBlock _batGlyph;

        // Vibrant Weather Card
        private Border _weatherCard;
        private TextBlock _weatherCondTb;
        private TextBlock _weatherCityTb;
        private TextBlock _weatherTempTb;

        // Vibrant Media / Focus Card (with Real Cover Art + Adaptive Color + Animated Mini Equalizer!)
        private Border _mediaCard;
        private Border _mediaThumbWrap;
        private Image _mediaThumbImg;
        private TextBlock _mediaTitleTb;
        private TextBlock _mediaSubTb;
        private TextBlock _playPauseGlyph;
        private Border _prevMediaBtn;
        private StackPanel _eqStack;
        private Border[] _eqBars;
        private readonly Random _eqRng = new Random();
        private bool _mediaCurrentlyPlaying;
        private bool _mediaShowingTrack;
        private int _mediaRefreshSeq;
        private Color? _lastMediaBgColor;

        // System Tray Peek & Update Notification state
        private bool _peekingTray;
        private DispatcherTimer _peekTimer;
        private Border _trayPeekBtn;
        private Border _updatePill;
        private TextBlock _updatePillText;
        private Border _gearBtn;
        private Border _gearUpdateDot;
        private string _autoPromptedUpdateVersion = "";
        private System.Windows.Forms.ToolStripMenuItem _trayUpdateMenuItem;
        private DispatcherTimer _updateRecurringTimer;
        private int _screenTimeSaveCounter;
        private int _metricsTickCount;
        private string _lastNotifiedPrayerKey = "";
        private int _lastBatteryPct = -1;
        private bool _lowBatWarned;
        private bool _fullBatWarned;
        private int _lastNativeTrayPx = -1;

        // Pomodoro & Stopwatch state
        private bool _timerRunning;
        private bool _isStopwatchMode;
        private bool _pomoBreakMode;
        private int _pomoSeconds = 25 * 60;
        private int _stopwatchSeconds = 0;

        private ImageSource _cachedWallpaperStrip;
        private bool _cachedWallpaperAtBottom;
        private string _lastWindowsSignature = "";
        private IntPtr _lastExternalFg = IntPtr.Zero;
        private bool _hiddenByFullscreen;
        private bool _dodgedHidden;
        private int _dodgeHideTicks;
        private DispatcherTimer _dodgeTimer;
        private System.Windows.Forms.NotifyIcon _trayIcon;
        private Window _activeFlyout;
        private Type _lastClosedFlyoutType;
        private DateTime _lastFlyoutClosedAt = DateTime.MinValue;
        private const int HOTKEY_SEARCH_ID = 9001;
        private NativeMethods.WinEventDelegate _winEventCb;
        private readonly List<IntPtr> _winEventHooks = new List<IntPtr>();
        private DispatcherTimer _winEventCoalesce;
        private readonly CultureInfo _idCulture = CultureInfo.GetCultureInfo("id-ID");
        private string _lastClockMain = "";
        private string _lastClockSec = "";
        private string _lastClockDate = "";
        private uint _wmTaskbarCreated;
        private HwndSource _hwndSource;
        private DisplayScreenInfo _barMonitor;
        private double _relLeftDip;
        private double _relTopDip;
        private readonly List<SecondaryBarWindow> _secondaryBars = new List<SecondaryBarWindow>();

        // Smart Automation runtime state
        private bool _autoBatterySaverActive;
        private bool _preAutoRefraction;
        private bool _autoGamingModeActive;
        private bool _autoWorkScheduleActive;

        private double DockHeight
        {
            get { return Math.Round(44.0 * (_cfg.DockSizePercent / 100.0)); }
        }

        public MainBarWindow()
        {
            _cfg = ConfigManager.Load();
            L.SetLanguage(_cfg.Language);
            _barMonitor = MonitorManager.ResolveBarPrimaryTarget(_cfg);
            WallpaperStudio.RefreshStudioWallpaperForCurrentScreen(_cfg);
            _lastWallpaperSig = LiquidGlassRenderer.GetCurrentWallpaperSignature();
            if (_cfg.AutoSyncWallpaperAccent)
            {
                double initDpi = _barMonitor.DpiScale > 0 ? _barMonitor.DpiScale : 1.0;
                var wc = LiquidGlassRenderer.ExtractWallpaperAccent(initDpi, initDpi);
                _cfg.AccentName = "Auto";
                _cfg.AccentHex = string.Format("#{0:X2}{1:X2}{2:X2}", wc.R, wc.G, wc.B);
            }
            _theme = AuraTheme.Get(_cfg.Theme, _cfg.AccentHex, _cfg.OpacityPercent);

            Title = "ZarkaShell";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = Brushes.Transparent;
            FontFamily = UiHelpers.UiFont;

            _hoverPreview = new HoverPreviewPopup();
            _livePreview = new WindowPreviewPopup(
                h => FocusOrRestoreWindow(h, false),
                h => NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero));
            _previewDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            _previewDelayTimer.Tick += (s, e) =>
            {
                _previewDelayTimer.Stop();
                var act = _pendingPreviewAction;
                _pendingPreviewAction = null;
                if (act != null && _activeFlyout == null) act();
            };

            RefreshWallpaperStripCache();
            BuildUi();
            PositionBar();
            SetupTrayIcon();

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                ex |= NativeMethods.WS_EX_TOOLWINDOW;
                ex &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex);

                _wmTaskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
                _hwndSource = HwndSource.FromHwnd(hwnd);
                if (_hwndSource != null) _hwndSource.AddHook(WndProcHook);

                NativeMethods.RegisterHotKey(hwnd, HOTKEY_SEARCH_ID, NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_SPACE);
                NativeMethods.AddClipboardFormatListener(hwnd);

                if (_cfg.KeepAwake) NativeMethods.SetKeepAwake(true);
                ApplyWorkAreaAndTaskbar();
                InstallWinEventHooks();
            };

            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            SystemEvents.SessionEnding += OnSessionEnding;
            Closed += (s, e) => CleanupAndRestore();

            _fastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _fastTimer.Tick += OnFastTick;
            _fastTimer.Start();

            _metricsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _metricsTimer.Tick += OnMetricsTick;
            _metricsTimer.Start();

            _eqTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _eqTimer.Tick += OnEqualizerTick;

            _dodgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
            _dodgeTimer.Tick += OnSmartDodgeTick;

            _clipboardHistory = ClipboardHistoryStore.Load();
            _fileShelfItems = FileShelfStore.Load();
            _monitor.UpdateMetrics();
            _monitor.RefreshWeatherIfNeeded(_cfg.WeatherCity);
            _monitor.RefreshPrayerTimesIfNeeded(_cfg.WeatherCity);
            UpdateClock();
            UpdateMetricsUi();
            UpdateWeatherUi();
            RefreshActiveWindows(true);
            RefreshMediaAsync();
            CaptureCurrentClipboardSilent();
            SyncDesktopWidget();
            SyncSecondaryBars();

            var trimTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            trimTimer.Tick += (s, e) =>
            {
                trimTimer.Stop();
                if (_cfg.AutoDayNightTheme) CheckAutoDayNightTheme();
                NativeMethods.TrimMemory();
            };
            trimTimer.Start();

            // Quiet background GitHub Releases update check 12s after boot, then every 4 hours
            var updStartupTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
            updStartupTimer.Tick += (s, e) =>
            {
                updStartupTimer.Stop();
                if (_cfg.AutoCheckUpdates) CheckUpdatesBackgroundAsync(false);
            };
            updStartupTimer.Start();

            _updateRecurringTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(4) };
            _updateRecurringTimer.Tick += (s, e) =>
            {
                if (_cfg.AutoCheckUpdates) CheckUpdatesBackgroundAsync(false);
            };
            _updateRecurringTimer.Start();
        }

        private DateTime _lastUpdateCheckUtc = DateTime.MinValue;
        private async void CheckUpdatesBackgroundAsync(bool manual)
        {
            if (!manual && (DateTime.UtcNow - _lastUpdateCheckUtc).TotalHours < 4) return;
            _lastUpdateCheckUtc = DateTime.UtcNow;
            try
            {
                if (manual) ShowToast(L.T("🔄 Mengecek pembaruan di GitHub...", "🔄 Checking GitHub for updates..."), 3.0);
                var res = await AppUpdater.CheckForUpdatesAsync();
                RefreshUpdateNotificationUi();
                if (!res.Success)
                {
                    if (manual) ShowToast("⚠ " + (res.ErrorMessage ?? L.T("Gagal mengecek pembaruan", "Failed to check updates")), 4.0);
                    return;
                }
                if (!res.HasUpdate)
                {
                    if (manual) ShowToast(L.T("✓ ZarkaShell sudah versi terbaru (v", "✓ ZarkaShell is up to date (v") + res.CurrentVersion + ")", 3.2);
                    return;
                }

                if (_cfg.AutoInstallUpdates && !manual && !_hiddenByFullscreen && _activeFlyout == null)
                {
                    ShowToast(L.T("⬇ Mengunduh ZarkaShell v", "⬇ Downloading ZarkaShell v") + res.LatestVersion + "...", 5.0);
                    var inst = await AppUpdater.DownloadAndInstallUpdateAsync(res, null);
                    if (inst.Started)
                    {
                        ShowToast(L.T("✨ Memasang ZarkaShell v", "✨ Installing ZarkaShell v") + res.LatestVersion + "...", 4.0);
                        ExitForUpdate();
                        return;
                    }
                }

                NotifyUpdateAvailable(res, manual);
            }
            catch { }
        }

        private void NotifyUpdateAvailable(UpdateCheckResult res, bool manual)
        {
            if (res == null || !res.HasUpdate) return;
            RefreshUpdateNotificationUi();

            ShowToast(L.T("✨ ZarkaShell v" + res.LatestVersion + " tersedia! Klik tombol Update di bar", "✨ ZarkaShell v" + res.LatestVersion + " is available! Click Update on the bar"), 5.5);

            // Native Windows System Notification (Action Center / Tray Balloon)
            try
            {
                if (_trayIcon != null && _trayIcon.Visible)
                {
                    _trayIcon.BalloonTipTitle = L.T("Pembaruan ZarkaShell v" + res.LatestVersion + " Tersedia!", "ZarkaShell v" + res.LatestVersion + " Update Available!");
                    _trayIcon.BalloonTipText = L.T("Klik notifikasi ini atau tombol Update di taskbar untuk memperbarui secara 1-klik.", "Click here or the Update button on the taskbar to update in 1 click.");
                    _trayIcon.BalloonTipIcon = System.Windows.Forms.ToolTipIcon.Info;
                    _trayIcon.ShowBalloonTip(8000);
                }
            }
            catch { }

            // Auto-open interactive Update Flyout once per newly discovered version (never interrupt fullscreen games)
            bool shouldPopFlyout = manual || (_autoPromptedUpdateVersion != res.LatestVersion && !_hiddenByFullscreen && _activeFlyout == null);
            if (shouldPopFlyout)
            {
                _autoPromptedUpdateVersion = res.LatestVersion;
                if (Visibility != Visibility.Visible && !_hiddenByFullscreen)
                    Visibility = Visibility.Visible;
                OpenUpdateFlyout();
            }
        }

        private void RefreshUpdateNotificationUi()
        {
            var res = AppUpdater.LatestResult;
            bool hasUpdate = res != null && res.HasUpdate;

            if (_updatePill != null)
            {
                _updatePill.Visibility = hasUpdate ? Visibility.Visible : Visibility.Collapsed;
                if (hasUpdate && _updatePillText != null)
                    _updatePillText.Text = "Update v" + res.LatestVersion;
            }
            if (_gearUpdateDot != null)
                _gearUpdateDot.Visibility = hasUpdate ? Visibility.Visible : Visibility.Collapsed;

            try
            {
                if (_trayUpdateMenuItem != null)
                {
                    _trayUpdateMenuItem.Text = hasUpdate
                        ? L.T("✨ Update ke v" + res.LatestVersion + " (Tersedia!)", "✨ Update to v" + res.LatestVersion + " (Available!)")
                        : L.T("Cek Pembaruan (v", "Check for Updates (v") + AppUpdater.GetCurrentVersionString() + ")";
                }
                if (_trayIcon != null)
                {
                    _trayIcon.Text = hasUpdate
                        ? L.T("ZarkaShell — Update v" + res.LatestVersion + " tersedia!", "ZarkaShell — Update v" + res.LatestVersion + " available!")
                        : "ZarkaShell — by Zarka Studio";
                }
            }
            catch { }
        }

        private void OpenUpdateFlyout()
        {
            var res = AppUpdater.LatestResult;
            if (res == null || !res.HasUpdate)
            {
                CheckUpdatesBackgroundAsync(true);
                return;
            }
            double anchorX = (_updatePill != null && _updatePill.Visibility == Visibility.Visible)
                ? GetAnchorX(_updatePill)
                : (_gearBtn != null ? GetAnchorX(_gearBtn) : Left + Width - 120);
            OpenFlyout(new UpdateAvailableFlyout(_theme, res, ExitForUpdate), anchorX);
        }

        public void ExitForUpdate()
        {
            // Keep user's desktop icon visibility preference intact since updated ZarkaShell relaunches immediately!
            CleanupAndRestore();
            Application.Current.Shutdown();
        }

        private void RefreshWallpaperStripCache()
        {
            if (_barMonitor == null) _barMonitor = MonitorManager.ResolveBarPrimaryTarget(_cfg);
            double sh = _barMonitor.HeightDip > 0 ? _barMonitor.HeightDip : 720;
            bool atBottom = (_cfg.Position == "Bottom");
            double ratio = (DockHeight + 12.0) / sh;
            _cachedWallpaperStrip = NativeMethods.LoadWallpaperStrip(atBottom, ratio, _barMonitor.BoundsPx.Width, _barMonitor.BoundsPx.Height);
            _cachedWallpaperAtBottom = atBottom;
        }

        private bool IsOwnShellWindow(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            try
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(h, out pid);
                return pid == (uint)Process.GetCurrentProcess().Id;
            }
            catch { return false; }
        }

        private IntPtr GetLiveExternalForeground()
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            if (fg != IntPtr.Zero && !IsOwnShellWindow(fg))
            {
                _lastExternalFg = fg;
                return fg;
            }
            return _lastExternalFg;
        }

        private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_ACTIVATE = 0x0006;
            const int WM_MOUSEACTIVATE = 0x0021;
            const int MA_NOACTIVATE = 3;
            const int WM_SYSCOMMAND = 0x0112;
            const int SC_MINIMIZE = 0xF020;

            if (msg == WM_MOUSEACTIVATE)
            {
                // Capture the real active external app right before the click, and avoid stealing foreground focus
                // when no flyout is open (just like native Shell_TrayWnd so click-to-minimize is 100% instant & accurate!).
                GetLiveExternalForeground();
                if (_activeFlyout == null && (_desktopWidget == null || !_desktopWidget.HasActiveFlyout))
                {
                    handled = true;
                    return (IntPtr)MA_NOACTIVATE;
                }
            }
            else if (msg == WM_ACTIVATE)
            {
                if ((wParam.ToInt64() & 0xFFFF) != 0 && lParam != IntPtr.Zero && !IsOwnShellWindow(lParam))
                {
                    _lastExternalFg = lParam;
                }
            }
            if (msg == WM_SYSCOMMAND && ((wParam.ToInt64() & 0xFFF0) == SC_MINIMIZE))
            {
                handled = true;
                return IntPtr.Zero;
            }
            const int WM_DISPLAYCHANGE = 0x007E;
            const int WM_DPICHANGED = 0x02E0;
            if (msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED)
            {
                OnDisplayChanged(this, EventArgs.Empty);
            }
            if (_wmTaskbarCreated != 0 && (uint)msg == _wmTaskbarCreated)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    PositionBar();
                    ApplyWorkAreaAndTaskbar();
                    if (_desktopWidget != null) _desktopWidget.ApplyTheme(_theme);
                }));
            }
            else if (msg == NativeMethods.WM_CLIPBOARDUPDATE)
            {
                Dispatcher.BeginInvoke(new Action(CaptureCurrentClipboardSilent));
            }
            else if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt64() == HOTKEY_SEARCH_ID)
            {
                handled = true;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_activeFlyout is CommandPaletteFlyout)
                    {
                        try { _activeFlyout.Close(); } catch { }
                        return;
                    }
                    var cursorMon = MonitorManager.GetScreenFromCursor();
                    SecondaryBarWindow matchSec = null;
                    for (int i = 0; i < _secondaryBars.Count; i++)
                    {
                        if (string.Equals(_secondaryBars[i].MonitorDeviceName, cursorMon.DeviceName, StringComparison.OrdinalIgnoreCase))
                        {
                            matchSec = _secondaryBars[i];
                            break;
                        }
                    }
                    if (matchSec != null)
                    {
                        matchSec.Visibility = Visibility.Visible;
                        OpenCommandPaletteOnBar(matchSec, matchSec.Left + matchSec.Width / 2.0);
                    }
                    else
                    {
                        Visibility = Visibility.Visible;
                        OpenCommandPalette(Left + Width / 2.0);
                    }
                }));
            }
            return IntPtr.Zero;
        }

        private static bool IsClipboardExcludedForPrivacy()
        {
            try
            {
                // Respect official Windows Clipboard Privacy formats used by Bitwarden, 1Password, KeePass, Chrome, etc.
                if (Clipboard.ContainsData("ExcludeClipboardContentFromMonitorProcessing"))
                    return true;

                if (Clipboard.ContainsData("CanIncludeInClipboardHistory"))
                {
                    object raw = Clipboard.GetData("CanIncludeInClipboardHistory");
                    var ms = raw as System.IO.MemoryStream;
                    if (ms != null && ms.Length >= 4)
                    {
                        byte[] b = ms.ToArray();
                        if (BitConverter.ToInt32(b, 0) == 0) return true;
                    }
                    else if (raw is byte[] && ((byte[])raw).Length >= 4)
                    {
                        if (BitConverter.ToInt32((byte[])raw, 0) == 0) return true;
                    }
                    else if (raw is int && (int)raw == 0)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private void CaptureCurrentClipboardSilent()
        {
            try
            {
                if (IsClipboardExcludedForPrivacy()) return;
                if (Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText();
                    ClipboardHistoryStore.AddText(_clipboardHistory, txt);
                }
                else if (Clipboard.ContainsImage())
                {
                    var bmp = Clipboard.GetImage();
                    if (bmp != null) ClipboardHistoryStore.AddImage(_clipboardHistory, bmp);
                }
            }
            catch { }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.Desktop)
            {
                Dispatcher.BeginInvoke(new Action(() => HandleWallpaperChanged(false)));
            }
        }

        private void HandleWallpaperChanged(bool showToast)
        {
            _lastWallpaperSig = LiquidGlassRenderer.GetCurrentWallpaperSignature();
            LiquidGlassRenderer.ReleaseWallpaperCache();
            RefreshWallpaperStripCache();

            if (_cfg.AutoSyncWallpaperAccent)
            {
                double dpi = GetDpiScale();
                var wc = LiquidGlassRenderer.ExtractWallpaperAccent(dpi, dpi);
                string hex = string.Format("#{0:X2}{1:X2}{2:X2}", wc.R, wc.G, wc.B);
                if (!string.Equals(_cfg.AccentHex, hex, StringComparison.OrdinalIgnoreCase))
                {
                    _cfg.AccentName = "Auto";
                    _cfg.AccentHex = hex;
                    ConfigManager.Save(_cfg);
                    ApplyAllSettings();
                    if (showToast) ShowToast("🎨 Tema & HUD diselaraskan dengan wallpaper baru");
                    return;
                }
            }

            if (_frostImage != null) _frostImage.Source = _cachedWallpaperStrip;
            UpdateFrostClip();
            if (_desktopWidget != null) _desktopWidget.ApplyTheme(_theme);
            if (showToast) ShowToast("🎨 HUD & Kaca diselaraskan dengan wallpaper baru");
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    PositionBar();
                    ApplyWorkAreaAndTaskbar();
                    _monitor.RefreshWeatherIfNeeded(_cfg.WeatherCity, true);
                    _monitor.RefreshPrayerTimesIfNeeded(_cfg.WeatherCity, true);
                }));
            }
        }

        private void OnDisplayChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _barMonitor = MonitorManager.ResolveBarPrimaryTarget(_cfg);
                WallpaperStudio.RefreshStudioWallpaperForCurrentScreen(_cfg);
                LiquidGlassRenderer.ReleaseWallpaperCache();
                RefreshWallpaperStripCache();
                PositionBar();
                ApplyWorkAreaAndTaskbar();
                UpdateFrostClip(true);
                SyncDesktopWidget();
                SyncSecondaryBars();
            }));
        }

        public void RecoverFromRenderFault()
        {
            try
            {
                _lastRefractSig = "";
                LiquidGlassRenderer.ReleaseWallpaperCache();
                RefreshWallpaperStripCache();
                UpdateFrostClip(true);
                for (int i = 0; i < _secondaryBars.Count; i++) _secondaryBars[i].RecoverFromRenderFault();
                if (_desktopWidget != null) _desktopWidget.ApplyTheme(_theme);
            }
            catch { }
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            CleanupAndRestore();
        }

        private double GetDpiScale()
        {
            return MonitorManager.GetWindowDpiScale(this, _barMonitor);
        }

        private int _lastDockIconCount = 0;

        private double ComputeSmartBarWidth(double sw)
        {
            // Smoothly size bar based on enabled widgets + open dock icons (no abrupt 78% -> 100% jump and no icon collisions!)
            double leftEst = _cfg.ShowSearchPill ? 286 : 178;
            if (_cfg.ShowSpeakers) leftEst += 112;

            double rightEst = 198; // clock + right actions capsule + show desktop sliver
            if (_cfg.ShowClockSeconds) rightEst += 18;
            if (_cfg.ShowStats) rightEst += 126;
            if (_cfg.ShowWeather) rightEst += 132;
            if (_cfg.ShowMedia) rightEst += 184;
            if (_updatePill != null && _updatePill.Visibility == Visibility.Visible) rightEst += 94;

            int baseSlots = 1 + (_cfg.ShowTaskView ? 1 : 0) + Math.Max(4, _lastDockIconCount);
            double centerEst = baseSlots * 39.0 + 32.0;

            double sideBalanced = Math.Max(leftEst, rightEst) * 2.0 + centerEst;
            double minComfortable = Math.Min(sw - 24, Math.Max(660, sw * 0.72));
            double desired = Math.Max(minComfortable, sideBalanced);
            return Math.Round(Math.Min(sw - 16, desired));
        }

        private void PositionBar()
        {
            _barMonitor = MonitorManager.ResolveBarPrimaryTarget(_cfg);
            double sw = _barMonitor.WidthDip;
            double sh = _barMonitor.HeightDip;
            double dpi = _barMonitor.DpiScale > 0 ? _barMonitor.DpiScale : 1.0;
            double dockH = DockHeight;
            double totalH = dockH + 28;

            double barW = ComputeSmartBarWidth(sw);
            Width = barW;
            Height = totalH;
            _relLeftDip = Math.Round((sw - barW) / 2.0);

            if (_cfg.Position == "Bottom")
            {
                double trayLift = 0;
                if (_peekingTray) trayLift = 50;
                else if (!_cfg.HideNativeTaskbar)
                {
                    int trayPx = NativeMethods.GetVisibleNativeTaskbarBottomPx(_barMonitor.BoundsPx);
                    if (trayPx > 0) trayLift = Math.Ceiling(trayPx / dpi);
                }
                _relTopDip = sh - totalH - trayLift;
            }
            else
            {
                _relTopDip = 1;
            }

            int physLeft = _barMonitor.BoundsPx.Left + (int)Math.Round(_relLeftDip * dpi);
            int physTop = _barMonitor.BoundsPx.Top + (int)Math.Round(_relTopDip * dpi);
            int physW = Math.Max(100, (int)Math.Round(barW * dpi));
            int physH = Math.Max(32, (int)Math.Round(totalH * dpi));
            MonitorManager.PlaceWindowPhysical(this, physLeft, physTop, physW, physH);
        }

        private void UpdateFrostClip(bool force = false)
        {
            if (_dockBorder == null || _frostImage == null) return;
            double w = Math.Max(100, _dockBorder.ActualWidth > 0 ? _dockBorder.ActualWidth : (Width - 8));
            double h = DockHeight;
            double radius = (h / 2.0) * (_cfg.CornerRadiusPercent / 100.0);

            if (_dockShadowBackdrop != null) _dockShadowBackdrop.CornerRadius = new CornerRadius(radius);

            // Solid / Matte / Developer / Neon themes skip blur & optical refraction completely -> razor-sharp & 0% blur GPU cost!
            if (!_theme.UseGlassBackdrop)
            {
                _lastRefractSig = "";
                _dockBorder.Background = _theme.BarBackground;
                _dockBorder.BorderBrush = _theme.BorderStroke;
                _dockBorder.BorderThickness = new Thickness(_theme.BorderWidth > 0 ? _theme.BorderWidth : 1.1);
                _frostImage.Visibility = Visibility.Collapsed;
                if (_tintLayer != null) _tintLayer.Visibility = Visibility.Collapsed;
                if (_sheenLine != null) _sheenLine.Visibility = (_theme.Id == "CyberNeon") ? Visibility.Visible : Visibility.Collapsed;
                return;
            }
            if (_sheenLine != null) _sheenLine.Visibility = Visibility.Visible;
            _dockBorder.BorderThickness = new Thickness(1.1);

            if (_cfg.EnableLiquidRefraction)
            {
                if (_barMonitor == null) _barMonitor = MonitorManager.ResolveBarPrimaryTarget(_cfg);
                double dpi = _barMonitor.DpiScale > 0 ? _barMonitor.DpiScale : GetDpiScale();
                double dockLeft = _relLeftDip + 4;
                double dockTop = (_cfg.Position == "Bottom") ? (_relTopDip + Height - h - 2) : (_relTopDip + 3);
                string sig = string.Format("{0}|{1:0}|{2:0}|{3:0}|{4:0}|{5:0}|{6}|{7}|{8}|{9}",
                    _barMonitor.DeviceName, dockLeft, dockTop, w, h, radius, _theme.Id, _cfg.AccentHex, _cfg.OpacityPercent, _lastWallpaperSig);
                if (!force && sig == _lastRefractSig) return;
                _lastRefractSig = sig;

                _dockBorder.Background = LiquidGlassRenderer.RenderBackdropBrush(
                    dockLeft, dockTop, w, h, radius, dpi, dpi, _theme, _cfg.OpacityPercent, _barMonitor.BoundsPx);
                _frostImage.Visibility = Visibility.Collapsed;
                if (_tintLayer != null) _tintLayer.Visibility = Visibility.Collapsed;
            }
            else
            {
                _lastRefractSig = "";
                _dockBorder.Background = Brushes.Transparent;
                _frostImage.Visibility = Visibility.Visible;
                _frostImage.Clip = new RectangleGeometry(new Rect(0, 0, w, h), radius, radius);
                if (_tintLayer != null)
                {
                    _tintLayer.Visibility = Visibility.Visible;
                    _tintLayer.CornerRadius = new CornerRadius(radius);
                }
            }
            if (_sheenLine != null) _sheenLine.Margin = new Thickness(Math.Max(10, radius), 0, Math.Max(10, radius), 0);
        }

        private void BuildUi()
        {
            double dockH = DockHeight;
            double radius = (dockH / 2.0) * (_cfg.CornerRadiusPercent / 100.0);
            bool atBottom = (_cfg.Position == "Bottom");

            if (_cachedWallpaperAtBottom != atBottom || _cachedWallpaperStrip == null)
                RefreshWallpaperStripCache();

            var outerGrid = new Grid { Background = Brushes.Transparent };

            // Floating Toast notification pill
            _toastText = UiHelpers.CreateText("", 11.5, Brushes.White, FontWeights.SemiBold);
            _toastPill = new Border
            {
                Background = _theme.Accent,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 3, 12, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = atBottom ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                Margin = new Thickness(0, 1, 0, 1),
                Visibility = Visibility.Collapsed,
                Child = _toastText,
                Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.35, Color = Colors.Black }
            };
            outerGrid.Children.Add(_toastPill);

            // Isolated Static Shadow Backdrop (cached as GPU bitmap so scaling icons NEVER re-rasterizes a 1500px DropShadow!)
            _dockShadowBackdrop = new Border
            {
                Height = dockH,
                VerticalAlignment = atBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
                Margin = new Thickness(4, atBottom ? 0 : 3, 4, atBottom ? 2 : 0),
                Background = AuraTheme.BrushFromHex("#22000000"),
                CornerRadius = new CornerRadius(radius),
                IsHitTestVisible = false,
                CacheMode = new BitmapCache(),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 14,
                    ShadowDepth = 3,
                    Opacity = 0.40,
                    Color = Colors.Black
                }
            };
            outerGrid.Children.Add(_dockShadowBackdrop);

            // Outer Pill Capsule Shell (NO DropShadowEffect on interactive container -> butter-smooth 60 FPS icon hover!)
            _dockBorder = new Border
            {
                Height = dockH,
                VerticalAlignment = atBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top,
                Margin = new Thickness(4, atBottom ? 0 : 3, 4, atBottom ? 2 : 0),
                Background = Brushes.Transparent,
                BorderBrush = _theme.BorderStroke,
                BorderThickness = new Thickness(_theme.BorderWidth > 0 ? _theme.BorderWidth : 1.1),
                CornerRadius = new CornerRadius(radius),
                AllowDrop = true
            };
            _dockBorder.SizeChanged += (s, e) => UpdateFrostClip();
            _dockBorder.DragEnter += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    _dockBorder.BorderBrush = _theme.Accent;
                    _dockBorder.BorderThickness = new Thickness(1.8);
                }
                else e.Effects = DragDropEffects.None;
            };
            _dockBorder.DragLeave += (s, e) =>
            {
                _dockBorder.BorderBrush = _theme.BorderStroke;
                _dockBorder.BorderThickness = new Thickness(1.1);
            };
            _dockBorder.Drop += (s, e) =>
            {
                _dockBorder.BorderBrush = _theme.BorderStroke;
                _dockBorder.BorderThickness = new Thickness(1.1);
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;
                int added = 0;
                string lastNice = "";
                foreach (var raw in files)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    string ext = System.IO.Path.GetExtension(raw).ToLowerInvariant();
                    if (ext != ".exe" && ext != ".lnk") continue;
                    string resolved = NativeMethods.ResolveShortcutTarget(raw);
                    if (string.IsNullOrEmpty(resolved) || !ConfigManager.IsSafeLocalOrWebTarget(resolved) || !System.IO.File.Exists(resolved)) continue;
                    string nice = System.IO.Path.GetFileNameWithoutExtension(raw);
                    if (!_cfg.PinnedApps.Any(p => string.Equals(p.Path, resolved, StringComparison.OrdinalIgnoreCase)))
                    {
                        _cfg.PinnedApps.Add(new PinnedAppItem { Name = nice, Path = resolved, Args = "" });
                        added++;
                        lastNice = nice;
                    }
                }
                if (added > 0)
                {
                    ConfigManager.Save(_cfg);
                    RefreshActiveWindows(true);
                    ShowToast(added == 1 ? ("📌 Di-pin ke Dock: " + lastNice) : ("📌 " + added + " aplikasi di-pin ke Dock"));
                }
            };

            var dockLayers = new Grid();

            // Layer 1: Real Frosted Blur Wallpaper Backdrop (clipped smoothly to full pill corners!)
            _frostImage = new Image
            {
                Source = _cachedWallpaperStrip,
                Stretch = Stretch.Fill,
                Opacity = _theme.IsDark ? 0.62 : 0.48,
                IsHitTestVisible = false,
                Effect = new BlurEffect { Radius = 24, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance }
            };
            RenderOptions.SetBitmapScalingMode(_frostImage, BitmapScalingMode.LowQuality);
            dockLayers.Children.Add(_frostImage);

            // Layer 2: Translucent Glass Tint (live adjustable via Opacity slider!)
            _tintLayer = new Border
            {
                Background = _theme.BarBackground,
                CornerRadius = new CornerRadius(radius),
                IsHitTestVisible = false
            };
            dockLayers.Children.Add(_tintLayer);

            // Layer 3: Subtle Top Specular Glass Sheen Line
            var sheenBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            sheenBrush.GradientStops.Add(new GradientStop(Colors.Transparent, 0.0));
            sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(_theme.IsDark ? (byte)110 : (byte)175, 255, 255, 255), 0.22));
            sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(_theme.IsDark ? (byte)140 : (byte)205, 255, 255, 255), 0.5));
            sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(_theme.IsDark ? (byte)110 : (byte)175, 255, 255, 255), 0.78));
            sheenBrush.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
            sheenBrush.Freeze();

            _sheenLine = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(Math.Max(10, radius), 0, Math.Max(10, radius), 0),
                Background = sheenBrush,
                IsHitTestVisible = false
            };
            dockLayers.Children.Add(_sheenLine);

            // Layer 4: Interactive Content Grid
            var barGrid = new Grid { Margin = new Thickness(9, 0, 9, 0) };
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            barGrid.MouseRightButtonUp += (s, e) =>
            {
                if (e.OriginalSource == barGrid || e.OriginalSource == _centerDockHost || e.OriginalSource == _dockAppsPanel)
                {
                    e.Handled = true;
                    var pt = e.GetPosition(this);
                    OpenSettingsFlyout(Left + pt.X);
                }
            };
            barGrid.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2 && (e.OriginalSource == barGrid || e.OriginalSource == _centerDockHost || e.OriginalSource == _dockAppsPanel))
                {
                    e.Handled = true;
                    NativeMethods.ToggleShowDesktop();
                }
            };

            // =========================================================================
            // LEFT ZONE: Smart Search + Wi-Fi + Quick Toggles + Clipboard + Speakers
            // =========================================================================
            var leftPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // 1. Smart Search Pill (optional via ShowSearchPill — Alt+Space always works!)
            if (_cfg.ShowSearchPill)
            {
                var searchContent = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var searchIcon = UiHelpers.CreateGlyph("\uE721", 12, _theme.Accent);
                searchIcon.Margin = new Thickness(0, 0, 6, 0);
                var searchHint = UiHelpers.CreateText(L.T("Cari aplikasi / perintah…", "Search apps / commands…"), 11.2, _theme.TextSecondary);
                searchContent.Children.Add(searchIcon);
                searchContent.Children.Add(searchHint);

                Border searchPill = null;
                searchPill = new Border
                {
                    Background = _theme.PillBg,
                    BorderBrush = _theme.BorderStroke,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(Math.Max(6, radius - 6)),
                    Height = Math.Max(28, dockH - 12),
                    Width = 148,
                    Padding = new Thickness(9, 0, 9, 0),
                    Margin = new Thickness(0, 0, 5, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Child = searchContent
                };
                AttachSimpleHoverPreview(searchPill, L.T("Pencarian Cepat", "Quick Search"), "Alt+Space", new List<string> { L.T("Cari aplikasi, hitung cepat, atau ketik perintah", "Search apps, calculate, or run commands") });
                searchPill.MouseEnter += (s, e) => { searchPill.BorderBrush = _theme.Accent; searchPill.Background = _theme.PillHoverBg; };
                searchPill.MouseLeave += (s, e) => { searchPill.BorderBrush = _theme.BorderStroke; searchPill.Background = _theme.PillBg; };
                searchPill.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    OpenCommandPalette(GetAnchorX(searchPill) + 90);
                };
                leftPanel.Children.Add(searchPill);
            }

            // 2. Unified Quick Toggles Sub-Pill Capsule (Search icon when compact + Wi-Fi + Quick Toggles + Clipboard!)
            var toggleGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            if (!_cfg.ShowSearchPill)
            {
                Border compactSearch = null;
                compactSearch = CreateCircleToggle(UiHelpers.CreateGlyph("\uE721", 11.8, _theme.Accent), () =>
                {
                    OpenCommandPalette(GetAnchorX(compactSearch) + 110);
                }, false);
                compactSearch.Width = 26; compactSearch.Height = 26; compactSearch.CornerRadius = new CornerRadius(13);
                compactSearch.Margin = new Thickness(1, 0, 1, 0);
                compactSearch.Background = Brushes.Transparent; compactSearch.BorderThickness = new Thickness(0);
                AttachSimpleHoverPreview(compactSearch, L.T("Pencarian Cepat", "Quick Search"), "Alt+Space", new List<string> { L.T("Cari aplikasi, file, kalkulator, dan perintah", "Search apps, files, calculator, and commands") });
                toggleGroup.Children.Add(compactSearch);
            }

            _wifiGlyph = UiHelpers.CreateGlyph("\uE701", 11.8, _theme.Accent);
            _wifiCircle = CreateCircleToggle(_wifiGlyph, () =>
            {
                OpenFlyout(new QuickTogglesFlyout(_theme, _cfg, _monitor, ApplyAllSettings, UpdateMetricsUi, TogglePeekSystemTray), GetAnchorX(_wifiCircle));
            }, true);
            _wifiCircle.Width = 26; _wifiCircle.Height = 26; _wifiCircle.CornerRadius = new CornerRadius(13);
            _wifiCircle.Margin = new Thickness(1, 0, 1, 0);
            AttachSimpleHoverPreview(_wifiCircle, L.T("Wi-Fi & Jaringan", "Wi-Fi & Network"), L.T("Kontrol", "Controls"), new List<string> { L.T("Klik untuk Wi-Fi, Bluetooth, dan kecerahan layar", "Click for Wi-Fi, Bluetooth, and brightness") });
            toggleGroup.Children.Add(_wifiCircle);

            _togglesCircle = CreateCircleToggle(UiHelpers.CreateGlyph("\uE9E9", 11.8, _theme.TextPrimary), () =>
            {
                OpenFlyout(new QuickTogglesFlyout(_theme, _cfg, _monitor, ApplyAllSettings, UpdateMetricsUi, TogglePeekSystemTray), GetAnchorX(_togglesCircle));
            }, false);
            _togglesCircle.Width = 26; _togglesCircle.Height = 26; _togglesCircle.CornerRadius = new CornerRadius(13);
            _togglesCircle.Margin = new Thickness(1, 0, 1, 0);
            _togglesCircle.Background = Brushes.Transparent; _togglesCircle.BorderThickness = new Thickness(0);
            AttachSimpleHoverPreview(_togglesCircle, L.T("Kontrol Cepat", "Quick Controls"), L.T("Pengaturan", "Controls"), new List<string> { L.T("Mikrofon, kecerahan, cahaya malam, dan hemat baterai", "Mic, brightness, night light, and battery saver") });
            toggleGroup.Children.Add(_togglesCircle);

            _volMixerGlyph = UiHelpers.CreateGlyph("\uE767", 11.8, _theme.TextPrimary);
            _volMixerCircle = CreateCircleToggle(_volMixerGlyph, () =>
            {
                OpenFlyout(new VolumeMixerFlyout(_theme, UpdateMetricsUi), GetAnchorX(_volMixerCircle));
            }, false);
            _volMixerCircle.Width = 26; _volMixerCircle.Height = 26; _volMixerCircle.CornerRadius = new CornerRadius(13);
            _volMixerCircle.Margin = new Thickness(1, 0, 1, 0);
            _volMixerCircle.Background = Brushes.Transparent; _volMixerCircle.BorderThickness = new Thickness(0);
            _volMixerCircle.MouseRightButtonUp += (s, e) => { e.Handled = true; AudioController.ToggleMute(); UpdateMetricsUi(); };
            _volMixerCircle.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; AudioController.ToggleMute(); UpdateMetricsUi(); } };
            _volMixerCircle.MouseWheel += (s, e) => { e.Handled = true; int nv = Math.Max(0, Math.Min(100, AudioController.GetVolumePercent() + (e.Delta > 0 ? 4 : -4))); AudioController.SetVolumePercent(nv); UpdateMetricsUi(); };
            AttachSimpleHoverPreview(_volMixerCircle, L.T("Mixer Volume", "Volume Mixer"), L.T("Klik / Scroll", "Click / Scroll"), new List<string> { L.T("Klik: volume per aplikasi · Scroll: utama · Kanan: bisukan", "Click: per-app volume · Scroll: master · Right: mute") });
            toggleGroup.Children.Add(_volMixerCircle);

            _clipCircle = CreateCircleToggle(UiHelpers.CreateGlyph("\uF0E3", 11.8, _theme.TextPrimary), () =>
            {
                OpenFlyout(new ClipboardHistoryFlyout(_theme, _clipboardHistory, ShowToast), GetAnchorX(_clipCircle));
            }, false);
            _clipCircle.Width = 26; _clipCircle.Height = 26; _clipCircle.CornerRadius = new CornerRadius(13);
            _clipCircle.Margin = new Thickness(1, 0, 1, 0);
            _clipCircle.Background = Brushes.Transparent; _clipCircle.BorderThickness = new Thickness(0);
            AttachSimpleHoverPreview(_clipCircle, L.T("Riwayat Clipboard", "Clipboard History"), L.T("Teks & Gambar", "Text & Images"), new List<string> { L.T("Cari, sematkan, atau salin ulang riwayat", "Search, pin, or re-copy history") });
            toggleGroup.Children.Add(_clipCircle);

            var shelfGrid = new Grid();
            shelfGrid.Children.Add(UiHelpers.CreateGlyph("\uE8F1", 11.8, _theme.TextPrimary));
            _shelfDot = new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = _theme.Accent,
                BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#FF141822") : Brushes.White,
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -1, -1, 0),
                Visibility = _fileShelfItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed
            };
            shelfGrid.Children.Add(_shelfDot);

            _shelfCircle = CreateCircleToggle(shelfGrid, () =>
            {
                OpenFlyout(new FileShelfFlyout(_theme, _fileShelfItems, ShowToast, () =>
                {
                    if (_shelfDot != null) _shelfDot.Visibility = _fileShelfItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }), GetAnchorX(_shelfCircle));
            }, _fileShelfItems.Count > 0);
            _shelfCircle.Width = 26; _shelfCircle.Height = 26; _shelfCircle.CornerRadius = new CornerRadius(13);
            _shelfCircle.Margin = new Thickness(1, 0, 1, 0);
            if (_fileShelfItems.Count == 0) { _shelfCircle.Background = Brushes.Transparent; _shelfCircle.BorderThickness = new Thickness(0); }
            _shelfCircle.AllowDrop = true;
            _shelfCircle.DragEnter += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effects = DragDropEffects.Copy;
                    _shelfCircle.Background = _theme.AccentSoft;
                }
                else e.Effects = DragDropEffects.None;
            };
            _shelfCircle.DragLeave += (s, e) =>
            {
                _shelfCircle.Background = _fileShelfItems.Count > 0 ? _theme.AccentSoft : Brushes.Transparent;
            };
            _shelfCircle.Drop += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    int added = FileShelfStore.AddPaths(_fileShelfItems, files);
                    _shelfCircle.Background = _fileShelfItems.Count > 0 ? _theme.AccentSoft : Brushes.Transparent;
                    if (added > 0)
                    {
                        if (_shelfDot != null) _shelfDot.Visibility = Visibility.Visible;
                        ShowToast("📥 " + added + " file masuk ke File Shelf");
                    }
                }
            };
            AttachSimpleHoverPreview(_shelfCircle, L.T("Rak File", "File Shelf"), _fileShelfItems.Count + L.T(" file", " files"), new List<string> { L.T("Seret file ke sini untuk simpan sementara", "Drop files here for temporary holding") });
            toggleGroup.Children.Add(_shelfCircle);

            var toggleCapsule = new Border
            {
                Background = _theme.PillBg,
                BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#1AFFFFFF") : AuraTheme.BrushFromHex("#38FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Math.Max(6, radius - 6)),
                Height = Math.Max(30, dockH - 12),
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = toggleGroup
            };
            leftPanel.Children.Add(toggleCapsule);

            // 3. Inline Speakers Volume Bar
            _volPctText = null; _volFillBar = null; _volTrackBar = null; _volGlyph = null;
            if (_cfg.ShowSpeakers)
            {
                var volStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 88 };
                var volTop = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                _volPctText = UiHelpers.CreateText("50%", 10, _theme.TextSecondary, FontWeights.SemiBold);
                DockPanel.SetDock(_volPctText, Dock.Right);
                volTop.Children.Add(_volPctText);

                var volTitleRow = new StackPanel { Orientation = Orientation.Horizontal };
                _volGlyph = UiHelpers.CreateGlyph("\uE767", 10.2, _theme.Accent);
                _volGlyph.Margin = new Thickness(0, 0, 4, 0);
                volTitleRow.Children.Add(_volGlyph);
                volTitleRow.Children.Add(UiHelpers.CreateText("Speakers", 10.2, _theme.TextPrimary, FontWeights.Medium));
                volTop.Children.Add(volTitleRow);
                volStack.Children.Add(volTop);

                _volFillBar = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = _theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 44 };
                _volTrackBar = new Border
                {
                    Height = 5,
                    CornerRadius = new CornerRadius(2.5),
                    Background = _theme.IsDark ? AuraTheme.BrushFromHex("#2EFFFFFF") : AuraTheme.BrushFromHex("#25000000"),
                    Child = _volFillBar
                };
                volStack.Children.Add(_volTrackBar);

                var volPill = new Border
                {
                    Background = _theme.PillBg,
                    BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#1AFFFFFF") : AuraTheme.BrushFromHex("#38FFFFFF"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(13),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(3, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Child = volStack
                };
                AttachSimpleHoverPreview(volPill, L.T("Volume Utama", "Master Volume"), L.T("Geser / Scroll", "Drag / Scroll"), new List<string> { L.T("Klik & geser atau scroll · Klik kanan: bisukan", "Click & drag or scroll · Right-click: mute") });
                volPill.MouseLeftButtonDown += (s, e) => { _draggingVol = true; volPill.CaptureMouse(); SetVolumeFromMouse(e.GetPosition(_volTrackBar).X); };
                volPill.MouseMove += (s, e) => { if (_draggingVol) SetVolumeFromMouse(e.GetPosition(_volTrackBar).X); };
                volPill.MouseLeftButtonUp += (s, e) => { if (_draggingVol) { _draggingVol = false; volPill.ReleaseMouseCapture(); } };
                volPill.MouseRightButtonUp += (s, e) => { e.Handled = true; AudioController.ToggleMute(); UpdateMetricsUi(); };
                volPill.MouseWheel += (s, e) => { e.Handled = true; AudioController.SetVolumePercent(AudioController.GetVolumePercent() + (e.Delta > 0 ? 4 : -4)); UpdateMetricsUi(); };
                leftPanel.Children.Add(volPill);
            }

            Grid.SetColumn(leftPanel, 0);
            barGrid.Children.Add(leftPanel);

            // =========================================================================
            // CENTER ZONE: Mac-Style Wave Magnifying App Dock (Zero Duplicates!)
            // =========================================================================
            _centerDockHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent
            };
            _centerDockHost.MouseMove += OnDockWaveMouseMove;
            _centerDockHost.MouseLeave += OnDockWaveMouseLeave;

            // Start 4-square glass icon
            var startGrid = new Grid { Width = 17, Height = 17 };
            startGrid.ColumnDefinitions.Add(new ColumnDefinition());
            startGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            startGrid.ColumnDefinitions.Add(new ColumnDefinition());
            startGrid.RowDefinitions.Add(new RowDefinition());
            startGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2) });
            startGrid.RowDefinitions.Add(new RowDefinition());
            var startTileColors = new[] { "#F8FAFC", "#E2E8F0", "#CBD5E1", "#94A3B8" };
            for (int i = 0; i < 4; i++)
            {
                var sq = new Border
                {
                    Background = _theme.IsDark ? AuraTheme.BrushFromHex(startTileColors[i]) : AuraTheme.BrushFromHex("#1E293B"),
                    CornerRadius = new CornerRadius(1.5)
                };
                Grid.SetRow(sq, (i / 2) * 2);
                Grid.SetColumn(sq, (i % 2) * 2);
                startGrid.Children.Add(sq);
            }
            _startSlot = CreateWaveIconSlot(startGrid, L.T("Menu Start", "Start Menu"), "Win", new List<string> { L.T("Klik: buka Start · Klik kanan: menu sistem", "Click: open Start · Right-click: system menu") }, false, false,
                () => NativeMethods.OpenStartMenu(),
                () =>
                {
                    var menu = new List<GlassMenuItem>
                    {
                        new GlassMenuItem { Glyph = "\uE9D9", Label = "Task Manager", OnClick = () => { try { Process.Start("taskmgr.exe"); } catch { } } },
                        new GlassMenuItem { Glyph = "\uE756", Label = "Terminal", OnClick = () => { try { Process.Start("wt.exe"); } catch { try { Process.Start("cmd.exe"); } catch { } } } },
                        new GlassMenuItem { Glyph = "\uE8B7", Label = "File Explorer", OnClick = () => { try { Process.Start("explorer.exe"); } catch { } } },
                        new GlassMenuItem { Glyph = "\uE713", Label = L.T("Pengaturan Windows", "Windows Settings"), OnClick = () => { try { Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true }); } catch { } } },
                        new GlassMenuItem { Glyph = "\uE790", Label = L.T("Pengaturan ZarkaShell", "ZarkaShell Settings"), OnClick = () => OpenSettingsFlyout(GetAnchorX(_startSlot.Wrapper)) },
                        new GlassMenuItem { Glyph = "\uE72E", Label = L.T("Kunci Layar (Win+L)", "Lock Screen (Win+L)"), OnClick = () => { try { NativeMethods.LockWorkStation(); } catch { } } },
                        new GlassMenuItem { Glyph = "\uE708", Label = L.T("Mode Tidur", "Sleep"), OnClick = () => { try { System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); } catch { } } },
                        new GlassMenuItem { Glyph = "\uE777", Label = L.T("Mulai Ulang", "Restart"), IsDanger = true, OnClick = () => {
                            if (MessageBox.Show(L.T("Mulai ulang komputer sekarang?", "Restart your computer now?"), L.T("Mulai Ulang — ZarkaShell", "Restart — ZarkaShell"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                                try { Process.Start("shutdown", "/r /t 0"); } catch { }
                        } },
                        new GlassMenuItem { Glyph = "\uE7E8", Label = L.T("Matikan PC", "Shut Down"), IsDanger = true, OnClick = () => {
                            if (MessageBox.Show(L.T("Matikan komputer sekarang?", "Shut down your computer now?"), L.T("Matikan PC — ZarkaShell", "Shut Down — ZarkaShell"), MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                                try { Process.Start("shutdown", "/s /t 0"); } catch { }
                        } }
                    };
                    OpenFlyout(new DarkGlassMenuFlyout(_theme, L.T("Menu Sistem", "System Menu"), menu), GetAnchorX(_startSlot.Wrapper));
                });
            _centerDockHost.Children.Add(_startSlot.Wrapper);

            // Task View icon (optional via ShowTaskView)
            _taskViewSlot = null;
            if (_cfg.ShowTaskView)
            {
                var tvCanvas = new Grid { Width = 19, Height = 19 };
                var backBox = new Border
                {
                    Width = 12,
                    Height = 11,
                    CornerRadius = new CornerRadius(2.4),
                    Background = _theme.IsDark ? AuraTheme.BrushFromHex("#5594A3B8") : AuraTheme.BrushFromHex("#55475569"),
                    BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#90CBD5E1") : AuraTheme.BrushFromHex("#90334155"),
                    BorderThickness = new Thickness(1.1),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 1.5, 1, 0)
                };
                var frontBox = new Border
                {
                    Width = 12.5,
                    Height = 11.5,
                    CornerRadius = new CornerRadius(2.5),
                    Background = _theme.IsDark ? AuraTheme.BrushFromHex("#E81E293B") : AuraTheme.BrushFromHex("#F0F8FAFC"),
                    BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#F8FAFC") : AuraTheme.BrushFromHex("#0F172A"),
                    BorderThickness = new Thickness(1.4),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(1, 0, 0, 1.5)
                };
                tvCanvas.Children.Add(backBox);
                tvCanvas.Children.Add(frontBox);

                _taskViewSlot = CreateWaveIconSlot(tvCanvas, L.T("Task View & Desktop", "Task View & Desktops"), "Win+Tab",
                    new List<string> { L.T("Klik: lihat jendela · Scroll: pindah desktop", "Click: view windows · Scroll: switch desktop"), L.T("Klik kanan: menu Virtual Desktop", "Right-click: Virtual Desktop menu") },
                    false, false,
                    () => NativeMethods.OpenTaskView(),
                    () =>
                    {
                        var menu = new List<GlassMenuItem>
                        {
                            new GlassMenuItem { Glyph = "\uE7C4", Label = L.T("Buka Task View (Win+Tab)", "Open Task View (Win+Tab)"), OnClick = () => NativeMethods.OpenTaskView() },
                            new GlassMenuItem { Glyph = "\uE76B", Label = L.T("Desktop Sebelumnya", "Previous Desktop"), OnClick = () => NativeMethods.SwitchVirtualDesktop(false) },
                            new GlassMenuItem { Glyph = "\uE76C", Label = L.T("Desktop Berikutnya", "Next Desktop"), OnClick = () => NativeMethods.SwitchVirtualDesktop(true) },
                            new GlassMenuItem { Glyph = "\uE710", Label = L.T("Buat Desktop Baru", "New Desktop"), OnClick = () => { NativeMethods.CreateVirtualDesktop(); ShowToast(L.T("Desktop baru dibuat", "New desktop created")); } },
                            new GlassMenuItem { Glyph = "\uE8BB", Label = L.T("Tutup Desktop Ini (Win+Ctrl+F4)", "Close This Desktop (Win+Ctrl+F4)"), IsDanger = true, OnClick = () => { NativeMethods.CloseVirtualDesktop(); } }
                        };
                        OpenFlyout(new DarkGlassMenuFlyout(_theme, "Task View", menu), GetAnchorX(_taskViewSlot.Wrapper));
                    });
                _taskViewSlot.Wrapper.MouseWheel += (s, e) =>
                {
                    e.Handled = true;
                    NativeMethods.SwitchVirtualDesktop(e.Delta < 0);
                };
                _centerDockHost.Children.Add(_taskViewSlot.Wrapper);
            }

            _dockAppsPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _centerDockHost.Children.Add(_dockAppsPanel);

            Grid.SetColumn(_centerDockHost, 1);
            barGrid.Children.Add(_centerDockHost);

            // =========================================================================
            // RIGHT ZONE: Clock (Calendar) + Dual-Bar CPU/RAM + Weather + Media + Bell + Gear
            // =========================================================================
            var rightPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            // 1. Rich 2-Line Clock -> Calendar & Agenda Flyout (proportionally scaled with DockHeight)
            _lastClockMain = ""; _lastClockSec = ""; _lastClockDate = "";
            double dockScale = Math.Max(0.82, Math.Min(1.08, dockH / 44.0));
            var clockStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            var timeRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _clockMainText = UiHelpers.CreateText("21:55", Math.Round(13.0 * dockScale, 1), _theme.TextPrimary, FontWeights.Bold);
            _clockSecText = UiHelpers.CreateText(":00", Math.Round(9.5 * dockScale, 1), _theme.TextSecondary, FontWeights.Medium);
            _clockSecText.VerticalAlignment = VerticalAlignment.Bottom;
            _clockSecText.Margin = new Thickness(1, 0, 0, 1.5);
            timeRow.Children.Add(_clockMainText);
            timeRow.Children.Add(_clockSecText);
            _clockDateText = UiHelpers.CreateText("Sab 12 Des", Math.Round(9.5 * dockScale, 1), _theme.TextSecondary);
            _clockDateText.HorizontalAlignment = HorizontalAlignment.Center;
            _clockDateText.Margin = new Thickness(0, -1, 0, 0);
            if (_theme.IsDark)
            {
                var txtShadow = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Opacity = 0.65, Color = Colors.Black };
                _clockMainText.Effect = txtShadow;
                _clockDateText.Effect = txtShadow;
            }
            clockStack.Children.Add(timeRow);
            clockStack.Children.Add(_clockDateText);

            Border clockPill = null;
            clockPill = UiHelpers.CreatePill(_theme, clockStack, null, () =>
            {
                OpenFlyout(new CalendarAgendaFlyout(_theme, _cfg), GetAnchorX(clockPill));
            }, () =>
            {
                var menu = new List<GlassMenuItem>
                {
                    new GlassMenuItem { Glyph = "\uE787", Label = L.T("Kalender & Agenda", "Calendar & Agenda"), OnClick = () => OpenFlyout(new CalendarAgendaFlyout(_theme, _cfg), GetAnchorX(clockPill)) },
                    new GlassMenuItem { Glyph = "\uE708", Label = L.T("Jadwal Sholat 5 Waktu", "Prayer Times"), OnClick = () => OpenFlyout(new PrayerTimesFlyout(_theme, _monitor, _cfg, () => _monitor.RefreshPrayerTimesIfNeeded(_cfg.WeatherCity, true)), GetAnchorX(clockPill)) },
                    new GlassMenuItem { Glyph = "\uE916", Label = L.T("Timer Fokus & Stopwatch", "Focus Timer & Stopwatch"), OnClick = () => OpenTimerFlyout(GetAnchorX(clockPill)) },
                    new GlassMenuItem { Glyph = "\uE823", Label = _cfg.ShowClockSeconds ? L.T("Sembunyikan Detik", "Hide Seconds") : L.T("Tampilkan Detik", "Show Seconds"), OnClick = () => { _cfg.ShowClockSeconds = !_cfg.ShowClockSeconds; ConfigManager.Save(_cfg); UpdateClock(); } },
                    new GlassMenuItem { Glyph = "\uE713", Label = L.T("Pengaturan ZarkaShell", "ZarkaShell Settings"), OnClick = () => OpenSettingsFlyout(GetAnchorX(clockPill)) }
                };
                OpenFlyout(new DarkGlassMenuFlyout(_theme, L.T("Jam & Jadwal", "Clock & Schedule"), menu), GetAnchorX(clockPill));
            }, null, new Thickness(10, 2, 10, 2), Math.Max(6, radius - 6));
            clockPill.MinHeight = Math.Max(30, dockH - 12);
            AttachSimpleHoverPreview(clockPill, L.T("Kalender & Jadwal", "Calendar & Schedule"), L.T("Klik / Kanan", "Click / Right"), new List<string> { L.T("Klik: kalender · Klik kanan: sholat, timer, detik", "Click: calendar · Right-click: prayers, timer, seconds") });
            rightPanel.Children.Add(clockPill);

            // 2. Dual-Bar CPU & RAM + Battery (MinWidth=28 prevents 100% clipping!)
            _statsPill = null; _cpuFill = null; _ramFill = null; _batGlyph = null; _batPctText = null;
            if (_cfg.ShowStats)
            {
                var dualGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
                dualGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                dualGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                dualGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var barsStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                var cpuRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3) };
                var cpuLbl = UiHelpers.CreateText("CPU", 9.2, _theme.TextSecondary, FontWeights.SemiBold); cpuLbl.Width = 23;
                _cpuFill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = _theme.Accent, HorizontalAlignment = HorizontalAlignment.Left, Width = 14 };
                var cpuTrack = new Border { Width = 32, Height = 4, CornerRadius = new CornerRadius(2), Background = AuraTheme.BrushFromHex("#2EFFFFFF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0), Child = _cpuFill };
                _cpuPctText = UiHelpers.CreateText("15%", 9.2, _theme.TextPrimary, FontWeights.SemiBold); _cpuPctText.MinWidth = 28; _cpuPctText.TextAlignment = TextAlignment.Right;
                cpuRow.Children.Add(cpuLbl); cpuRow.Children.Add(cpuTrack); cpuRow.Children.Add(_cpuPctText);

                var ramRow = new StackPanel { Orientation = Orientation.Horizontal };
                var ramLbl = UiHelpers.CreateText("RAM", 9.2, _theme.TextSecondary, FontWeights.SemiBold); ramLbl.Width = 23;
                _ramFill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = AuraTheme.BrushFromHex("#22C55E"), HorizontalAlignment = HorizontalAlignment.Left, Width = 24 };
                var ramTrack = new Border { Width = 32, Height = 4, CornerRadius = new CornerRadius(2), Background = AuraTheme.BrushFromHex("#2EFFFFFF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0), Child = _ramFill };
                _ramPctText = UiHelpers.CreateText("72%", 9.2, _theme.TextPrimary, FontWeights.SemiBold); _ramPctText.MinWidth = 28; _ramPctText.TextAlignment = TextAlignment.Right;
                ramRow.Children.Add(ramLbl); ramRow.Children.Add(ramTrack); ramRow.Children.Add(_ramPctText);

                barsStack.Children.Add(cpuRow);
                barsStack.Children.Add(ramRow);
                Grid.SetColumn(barsStack, 0);
                dualGrid.Children.Add(barsStack);

                var batStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 28 };
                _batGlyph = UiHelpers.CreateGlyph("\uEBAB", 11.2, AuraTheme.BrushFromHex("#38BDF8"));
                _batGlyph.HorizontalAlignment = HorizontalAlignment.Center;
                _batPctText = UiHelpers.CreateText("100%", 9.2, _theme.TextPrimary, FontWeights.SemiBold);
                _batPctText.HorizontalAlignment = HorizontalAlignment.Center;
                batStack.Children.Add(_batGlyph);
                batStack.Children.Add(_batPctText);
                Grid.SetColumn(batStack, 2);
                dualGrid.Children.Add(batStack);

                _statsPill = UiHelpers.CreatePill(_theme, dualGrid, null, () =>
                {
                    OpenFlyout(new SystemStatsFlyout(_theme, _monitor, _cfg, () => OpenJunkCleanerFlyout(GetAnchorX(_statsPill))), GetAnchorX(_statsPill));
                }, null, null, new Thickness(9, 2, 9, 2), Math.Max(6, radius - 6));
                _statsPill.MinHeight = Math.Max(30, dockH - 12);
                _statsPill.MouseEnter += (s, e) =>
                {
                    var st = TimeSpan.FromSeconds(_cfg.ScreenTimeSeconds);
                    var lines = new List<string> {
                        string.Format("RAM: {0:0.0} / {1:0.0} GB · {2}: {3}", _monitor.RamUsedGB, _monitor.RamTotalGB, L.T("Aktif", "Active"), L.FormatHoursMinutes((int)st.TotalHours, st.Minutes)),
                        string.Format("{0}: ↓ {1} · ↑ {2}", L.T("Jaringan", "Network"), SystemMonitor.FormatSpeed(_monitor.DownloadKBps), SystemMonitor.FormatSpeed(_monitor.UploadKBps))
                    };
                    _hoverPreview.ShowPreview(_theme, L.T("Monitor Sistem", "System Monitor"), L.T("Klik", "Click"), lines, GetAnchorX(_statsPill), this, _cfg.Position == "Top");
                };
                _statsPill.MouseLeave += (s, e) => _hoverPreview.HidePreview();
                rightPanel.Children.Add(_statsPill);
            }

            // 3. Vibrant Weather Card -> 3-Day Forecast & Change City Flyout!
            _weatherCard = null;
            if (_cfg.ShowWeather)
            {
                var wGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                wGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#38BDF8"), 0.0));
                wGrad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#2563EB"), 1.0));

                var wDock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                _weatherTempTb = UiHelpers.CreateText("29°", 15.5, Brushes.White, FontWeights.Bold);
                _weatherTempTb.Margin = new Thickness(6, 0, 0, 0);
                DockPanel.SetDock(_weatherTempTb, Dock.Right);
                wDock.Children.Add(_weatherTempTb);

                var wTextStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 78 };
                _weatherCondTb = UiHelpers.CreateText("Cerah", 9.8, Brushes.White, FontWeights.SemiBold);
                _weatherCondTb.TextTrimming = TextTrimming.CharacterEllipsis;
                _weatherCityTb = UiHelpers.CreateText("Lokal", 9.0, AuraTheme.BrushFromHex("#DBEAFE"));
                _weatherCityTb.TextTrimming = TextTrimming.CharacterEllipsis;
                wTextStack.Children.Add(_weatherCondTb);
                wTextStack.Children.Add(_weatherCityTb);
                wDock.Children.Add(wTextStack);

                _weatherCard = new Border
                {
                    Background = wGrad,
                    CornerRadius = new CornerRadius(13),
                    Height = Math.Max(30, dockH - 14),
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(2.5, 0, 2.5, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Child = wDock
                };
                _weatherCard.MouseEnter += (s, e) =>
                {
                    _weatherCard.Opacity = 0.92;
                    var w = _monitor.Weather;
                    _hoverPreview.ShowPreview(_theme, (w != null ? w.City : L.T("Cuaca", "Weather")), (w != null ? w.TempC : ""),
                        new List<string> { (w != null ? L.WeatherCondition(w.Condition) + " · " + w.HighLow : ""), L.T("Klik untuk prakiraan 3 hari & ganti kota", "Click for 3-day forecast & change city") },
                        GetAnchorX(_weatherCard), this, _cfg.Position == "Top");
                };
                _weatherCard.MouseLeave += (s, e) => { _weatherCard.Opacity = 1.0; _hoverPreview.HidePreview(); };
                _weatherCard.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    _hoverPreview.HidePreview();
                    OpenFlyout(new WeatherForecastFlyout(_theme, _cfg, _monitor, ShowToast, UpdateWeatherUi), GetAnchorX(_weatherCard));
                };
                rightPanel.Children.Add(_weatherCard);
            }

            // 4. Adaptive Media Card (Cover-Art Color + Clean Idle + Prev/Play/Next + Pomodoro/Stopwatch!)
            _mediaCard = null; _mediaThumbWrap = null; _mediaThumbImg = null; _mediaTitleTb = null; _eqBars = null; _eqStack = null; _prevMediaBtn = null; _lastMediaBgColor = null;
            if (_cfg.ShowMedia)
            {
                var mDock = new DockPanel { VerticalAlignment = VerticalAlignment.Center, Width = 164 };

                _mediaThumbImg = new Image { Width = 24, Height = 24, Stretch = Stretch.UniformToFill };
                RenderOptions.SetBitmapScalingMode(_mediaThumbImg, BitmapScalingMode.HighQuality);
                _mediaThumbWrap = new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(6),
                    Clip = new RectangleGeometry(new Rect(0, 0, 24, 24), 6, 6),
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed,
                    Child = _mediaThumbImg
                };
                DockPanel.SetDock(_mediaThumbWrap, Dock.Left);
                mDock.Children.Add(_mediaThumbWrap);

                var mCtrl = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };

                // 3-Bar Animated Mini Equalizer (hidden cleanly when NOT playing music!)
                _eqStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Height = 12, Margin = new Thickness(0, 0, 4, 5), Visibility = Visibility.Collapsed };
                _eqBars = new Border[3];
                for (int i = 0; i < 3; i++)
                {
                    _eqBars[i] = new Border
                    {
                        Width = 2.2,
                        Height = 4,
                        CornerRadius = new CornerRadius(1),
                        Background = AuraTheme.BrushFromHex("#FEF3C7"),
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(0.8, 0, 0.8, 0)
                    };
                    _eqStack.Children.Add(_eqBars[i]);
                }
                mCtrl.Children.Add(_eqStack);

                // Prev button (shown when media active)
                var prevIcon = UiHelpers.CreateGlyph("\uE892", 9.5, AuraTheme.BrushFromHex("#F1F5F9"));
                prevIcon.HorizontalAlignment = HorizontalAlignment.Center;
                _prevMediaBtn = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = Brushes.Transparent,
                    Margin = new Thickness(0, 0, 1, 0),
                    Cursor = Cursors.Hand,
                    Visibility = Visibility.Collapsed,
                    Child = new Grid { Children = { prevIcon } }
                };
                _prevMediaBtn.MouseEnter += (s, e) => _prevMediaBtn.Background = AuraTheme.BrushFromHex("#28FFFFFF");
                _prevMediaBtn.MouseLeave += (s, e) => _prevMediaBtn.Background = Brushes.Transparent;
                _prevMediaBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PREV_TRACK); };
                mCtrl.Children.Add(_prevMediaBtn);

                _playPauseGlyph = UiHelpers.CreateGlyph("\uE768", 10.5, Brushes.White);
                _playPauseGlyph.HorizontalAlignment = HorizontalAlignment.Center;
                var playBtn = new Border
                {
                    Width = 21,
                    Height = 21,
                    CornerRadius = new CornerRadius(10.5),
                    Background = AuraTheme.BrushFromHex("#35FFFFFF"),
                    Cursor = Cursors.Hand,
                    Child = new Grid { Children = { _playPauseGlyph } }
                };
                playBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PLAY_PAUSE);
                    RefreshMediaAsync();
                };

                var nextIcon = UiHelpers.CreateGlyph("\uE893", 9.5, AuraTheme.BrushFromHex("#F1F5F9"));
                nextIcon.HorizontalAlignment = HorizontalAlignment.Center;
                var nextBtn = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = Brushes.Transparent,
                    Margin = new Thickness(1, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Child = new Grid { Children = { nextIcon } }
                };
                nextBtn.MouseEnter += (s, e) => nextBtn.Background = AuraTheme.BrushFromHex("#28FFFFFF");
                nextBtn.MouseLeave += (s, e) => nextBtn.Background = Brushes.Transparent;
                nextBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_NEXT_TRACK); };

                mCtrl.Children.Add(playBtn);
                mCtrl.Children.Add(nextBtn);
                DockPanel.SetDock(mCtrl, Dock.Right);
                mDock.Children.Add(mCtrl);

                var mText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                _mediaTitleTb = UiHelpers.CreateText(L.T("Fokus · 25:00", "Focus · 25:00"), 10.2, Brushes.White, FontWeights.SemiBold);
                _mediaTitleTb.TextTrimming = TextTrimming.CharacterEllipsis;
                _mediaSubTb = UiHelpers.CreateText(L.T("Klik kanan: Timer", "Right-click: Timer"), 9.0, AuraTheme.BrushFromHex("#FDE68A"));
                _mediaSubTb.TextTrimming = TextTrimming.CharacterEllipsis;
                mText.Children.Add(_mediaTitleTb);
                mText.Children.Add(_mediaSubTb);
                mDock.Children.Add(mText);

                _mediaCard = new Border
                {
                    CornerRadius = new CornerRadius(13),
                    Height = Math.Max(30, dockH - 14),
                    Padding = new Thickness(7, 2, 6, 2),
                    Margin = new Thickness(2.5, 0, 3, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Child = mDock
                };
                ApplyMediaCardGradient(null);

                _mediaCard.MouseEnter += (s, e) =>
                {
                    _hoverPreview.ShowPreview(_theme, _mediaTitleTb.Text, _timerRunning ? L.T("Timer Aktif", "Timer Active") : (_mediaCurrentlyPlaying ? L.T("Diputar", "Playing") : L.T("Fokus", "Focus")),
                        new List<string> { _mediaSubTb.Text, L.T("Klik: Putar/Jeda · Klik kanan: Pomodoro & Stopwatch", "Click: Play/Pause · Right-click: Pomodoro & Stopwatch") },
                        GetAnchorX(_mediaCard), this, _cfg.Position == "Top");
                };
                _mediaCard.MouseLeave += (s, e) => _hoverPreview.HidePreview();
                _mediaCard.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    _hoverPreview.HidePreview();
                    if (_timerRunning || !_mediaShowingTrack)
                    {
                        OpenTimerFlyout(GetAnchorX(_mediaCard));
                    }
                    else
                    {
                        NativeMethods.SendMediaKey(NativeMethods.VK_MEDIA_PLAY_PAUSE);
                        RefreshMediaAsync();
                    }
                };
                _mediaCard.MouseRightButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    _hoverPreview.HidePreview();
                    OpenTimerFlyout(GetAnchorX(_mediaCard));
                };
                rightPanel.Children.Add(_mediaCard);
            }

            // 5. Update Available Pill (auto-shown when newer GitHub Release exists) + System Tray Peek (^) + Notification Bell + Settings Gear + Show Desktop Sliver
            var updPillRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var updGlyph = UiHelpers.CreateGlyph("\uE896", 10.5, Brushes.White);
            updGlyph.Margin = new Thickness(0, 0, 5, 0);
            _updatePillText = UiHelpers.CreateText("Update", 10.5, Brushes.White, FontWeights.Bold);
            updPillRow.Children.Add(updGlyph);
            updPillRow.Children.Add(_updatePillText);

            _updatePill = new Border
            {
                Background = _theme.Accent,
                BorderBrush = AuraTheme.BrushFromHex("#55FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 4, 9, 4),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                Child = updPillRow
            };
            _updatePill.MouseEnter += (s, e) =>
            {
                _updatePill.Opacity = 0.88;
                if (_activeFlyout != null) return;
                bool alreadyShowing = (_hoverPreview != null && _hoverPreview.IsVisible) || (_livePreview != null && _livePreview.IsVisible);
                ScheduleHoverPreview(() =>
                {
                    if (_livePreview != null) _livePreview.HideImmediate();
                    var r = AppUpdater.LatestResult;
                    string vNew = (r != null && !string.IsNullOrEmpty(r.LatestVersion)) ? ("v" + r.LatestVersion) : L.T("Baru", "New");
                    _hoverPreview.ShowPreview(_theme, L.T("Pembaruan ZarkaShell ", "ZarkaShell Update ") + vNew, L.T("1-Klik Update", "1-Click Update"),
                        new List<string> { L.T("Terpasang: v", "Installed: v") + AppUpdater.GetCurrentVersionString() + " → " + vNew, L.T("Klik untuk lihat perubahan & pasang otomatis", "Click to view changelog & auto-install") },
                        GetAnchorX(_updatePill), this, _cfg.Position == "Top");
                }, alreadyShowing);
            };
            _updatePill.MouseLeave += (s, e) =>
            {
                _updatePill.Opacity = 1.0;
                CancelPendingPreview();
                _hoverPreview.HidePreview();
            };
            _updatePill.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                CancelPendingPreview();
                _hoverPreview.HidePreview();
                OpenUpdateFlyout();
            };
            rightPanel.Children.Add(_updatePill);

            // Cohesive Right Actions Capsule (matches Left Zone toggleCapsule visual weight & symmetry!)
            var rightActionsGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _trayPeekBtn = CreateCircleToggle(UiHelpers.CreateGlyph("\uE70E", 11.2, _peekingTray ? _theme.Accent : _theme.TextPrimary), TogglePeekSystemTray, _peekingTray);
            _trayPeekBtn.Width = 26; _trayPeekBtn.Height = 26; _trayPeekBtn.CornerRadius = new CornerRadius(13);
            _trayPeekBtn.Margin = new Thickness(1, 0, 1, 0);
            if (!_peekingTray) { _trayPeekBtn.Background = Brushes.Transparent; _trayPeekBtn.BorderThickness = new Thickness(0); }
            AttachSimpleHoverPreview(_trayPeekBtn, L.T("Ikon Tray Bawaan", "System Tray"), "USB / VPN", new List<string> { L.T("Tampilkan taskbar Windows sementara (15 detik)", "Show Windows taskbar temporarily (15s)") });
            rightActionsGroup.Children.Add(_trayPeekBtn);

            var notifBtn = CreateCircleToggle(UiHelpers.CreateGlyph("\uEA8F", 11.2, _theme.TextPrimary), () => NativeMethods.OpenNotifications(), false);
            notifBtn.Width = 26; notifBtn.Height = 26; notifBtn.CornerRadius = new CornerRadius(13);
            notifBtn.Margin = new Thickness(1, 0, 1, 0);
            notifBtn.Background = Brushes.Transparent; notifBtn.BorderThickness = new Thickness(0);
            notifBtn.MouseRightButtonUp += (s, e) => { e.Handled = true; NativeMethods.OpenWindowsQuickSettings(); };
            AttachSimpleHoverPreview(notifBtn, L.T("Notifikasi", "Notifications"), "Win+N", new List<string> { L.T("Klik: notifikasi · Klik kanan: pengaturan cepat", "Click: notifications · Right-click: quick settings") });
            rightActionsGroup.Children.Add(notifBtn);

            var gearContent = new Grid();
            gearContent.Children.Add(UiHelpers.CreateGlyph("\uE713", 11.5, _theme.TextSecondary));
            _gearUpdateDot = new Border
            {
                Width = 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Background = _theme.Accent,
                BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#FF141822") : Brushes.White,
                BorderThickness = new Thickness(1.2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -1, -1, 0),
                Visibility = Visibility.Collapsed
            };
            gearContent.Children.Add(_gearUpdateDot);

            _gearBtn = CreateCircleToggle(gearContent, () => OpenSettingsFlyout(GetAnchorX(_gearBtn)), false);
            _gearBtn.Width = 26; _gearBtn.Height = 26; _gearBtn.CornerRadius = new CornerRadius(13);
            _gearBtn.Margin = new Thickness(1, 0, 1, 0);
            _gearBtn.Background = Brushes.Transparent; _gearBtn.BorderThickness = new Thickness(0);
            AttachSimpleHoverPreview(_gearBtn, L.T("Pengaturan", "Settings"), "ZarkaShell", new List<string> { L.T("Tema, wallpaper, tata letak, bahasa, dan pembaruan", "Themes, wallpaper, layout, language, and updates") });
            rightActionsGroup.Children.Add(_gearBtn);

            var rightActionsCapsule = new Border
            {
                Background = _theme.PillBg,
                BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#1AFFFFFF") : AuraTheme.BrushFromHex("#38FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Math.Max(6, radius - 6)),
                Height = Math.Max(30, dockH - 12),
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(2.5, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = rightActionsGroup
            };
            rightPanel.Children.Add(rightActionsCapsule);

            var showDesktopBtn = new Border
            {
                Width = 5,
                Height = 22,
                CornerRadius = new CornerRadius(2.5),
                Background = _theme.Separator,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            AttachSimpleHoverPreview(showDesktopBtn, L.T("Tampilkan Desktop", "Show Desktop"), "Win+D", null);
            showDesktopBtn.MouseEnter += (s, e) => showDesktopBtn.Background = _theme.Accent;
            showDesktopBtn.MouseLeave += (s, e) => showDesktopBtn.Background = _theme.Separator;
            showDesktopBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; NativeMethods.ToggleShowDesktop(); };
            rightPanel.Children.Add(showDesktopBtn);

            Grid.SetColumn(rightPanel, 2);
            barGrid.Children.Add(rightPanel);

            dockLayers.Children.Add(barGrid);
            string dockFrameStyle = ConfigManager.NormalizeCardFrameStyle(_cfg != null ? _cfg.CardFrameStyle : "None");
            if (dockFrameStyle != "None")
            {
                dockLayers.Children.Add(new OrnamentalFrameOverlay
                {
                    FrameStyle = dockFrameStyle,
                    AccentColor = _theme.AccentColor,
                    IsCapsule = true,
                    CornerRadius = radius,
                    IsLightSurface = !_theme.IsDark
                });
            }
            _dockBorder.Child = dockLayers;
            outerGrid.Children.Add(_dockBorder);
            Content = outerGrid;

            UpdateFrostClip();
            RefreshUpdateNotificationUi();
        }

        private void ScheduleHoverPreview(Action showAction, bool fastSwitch)
        {
            if (_previewDelayTimer == null) return;
            _previewDelayTimer.Stop();
            _pendingPreviewAction = showAction;
            _previewDelayTimer.Interval = TimeSpan.FromMilliseconds(fastSwitch ? 55 : 145);
            _previewDelayTimer.Start();
        }

        private void CancelPendingPreview()
        {
            if (_previewDelayTimer != null) _previewDelayTimer.Stop();
            _pendingPreviewAction = null;
        }

        private void AttachSimpleHoverPreview(FrameworkElement el, string title, string badge, List<string> lines)
        {
            el.MouseEnter += (s, e) =>
            {
                if (_activeFlyout != null) return;
                bool alreadyShowing = (_hoverPreview != null && _hoverPreview.IsVisible) || (_livePreview != null && _livePreview.IsVisible);
                ScheduleHoverPreview(() =>
                {
                    if (_livePreview != null) _livePreview.HideImmediate();
                    _hoverPreview.ShowPreview(_theme, title, badge, lines, GetAnchorX(el), this, _cfg.Position == "Top");
                }, alreadyShowing);
            };
            el.MouseLeave += (s, e) =>
            {
                CancelPendingPreview();
                _hoverPreview.HidePreview();
            };
        }

        private Border CreateCircleToggle(UIElement icon, Action onClick, bool accentActive)
        {
            var b = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = accentActive ? _theme.AccentSoft : _theme.PillBg,
                BorderBrush = accentActive ? _theme.Accent : (_theme.IsDark ? AuraTheme.BrushFromHex("#1AFFFFFF") : AuraTheme.BrushFromHex("#38FFFFFF")),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(1.8, 0, 1.8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = new Grid { Children = { icon } }
            };
            if (icon is FrameworkElement)
            {
                ((FrameworkElement)icon).HorizontalAlignment = HorizontalAlignment.Center;
                ((FrameworkElement)icon).VerticalAlignment = VerticalAlignment.Center;
            }
            Brush baseBg = b.Background;
            b.MouseEnter += (s, e) => b.Background = _theme.PillHoverBg;
            b.MouseLeave += (s, e) => b.Background = baseBg;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; _hoverPreview.HidePreview(); if (onClick != null) onClick(); };
            return b;
        }

        // True macOS 60 FPS Spring Wave Engine (Fitts's Law full-height hitbox + debounced Multi-Window GPU DWM Preview!)
        private DockIconSlot CreateWaveIconSlot(UIElement iconContent, string title, string badge, List<string> lines, bool isRunning, bool isActive, Action onClick, Action onRightClick = null, Action onMiddleClick = null, int countBadge = 0, IntPtr targetHwnd = default(IntPtr), ImageSource previewIcon = null, List<WindowInfo> targetWindows = null)
        {
            var grid = new Grid { Width = 36, Height = Math.Max(34, DockHeight - 4) };
            var scale = new ScaleTransform(1.0, 1.0);
            var translate = new TranslateTransform(0, 0);
            var tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(translate);

            var iconHost = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(8),
                Background = isActive ? _theme.AccentSoft : Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.85),
                RenderTransform = tg,
                Child = iconContent
            };
            grid.Children.Add(iconHost);

            if (countBadge >= 2)
            {
                var badgeCircle = new Border
                {
                    MinWidth = 14,
                    Height = 14,
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(3, 0, 3, 0),
                    Background = _theme.Accent,
                    BorderBrush = AuraTheme.BrushFromHex("#CC0E1118"),
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3, 0, 0),
                    IsHitTestVisible = false,
                    Child = new TextBlock
                    {
                        Text = countBadge > 9 ? "9+" : countBadge.ToString(),
                        FontFamily = UiHelpers.UiFont,
                        FontSize = 8.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                grid.Children.Add(badgeCircle);
            }

            if (isRunning)
            {
                grid.Children.Add(new Border
                {
                    Width = isActive ? 14 : 5,
                    Height = 3,
                    CornerRadius = new CornerRadius(1.5),
                    Background = isActive ? _theme.Accent : _theme.TextSecondary,
                    Opacity = isActive ? 1.0 : 0.72,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 2)
                });
            }

            var dragShift = new TranslateTransform(0, 0);
            var wrapper = new Border
            {
                Background = AuraTheme.BrushFromHex("#01000000"), // full-height Fitts's Law hitbox, zero dead zone!
                Margin = new Thickness(1.5, 0, 1.5, 0),
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = Cursors.Hand,
                RenderTransform = dragShift,
                Child = grid
            };

            var slot = new DockIconSlot
            {
                Wrapper = wrapper,
                Scale = scale,
                Translate = translate,
                DragShift = dragShift,
                PreviewTitle = title,
                PreviewBadge = badge,
                PreviewLines = lines,
                TargetWindowHwnd = targetHwnd,
                TargetWindows = targetWindows,
                PreviewIcon = previewIcon
            };

            wrapper.MouseEnter += (s, e) =>
            {
                if (_activeFlyout != null || _isDraggingPinned) return;
                bool alreadyShowing = (_hoverPreview != null && _hoverPreview.IsVisible) || (_livePreview != null && _livePreview.IsVisible);
                ScheduleHoverPreview(() =>
                {
                    if (_cfg.EnableLivePreviews && _livePreview != null && (slot.TargetWindows != null && slot.TargetWindows.Count > 0 || slot.TargetWindowHwnd != IntPtr.Zero))
                    {
                        _hoverPreview.HidePreview();
                        if (slot.TargetWindows != null && slot.TargetWindows.Count > 0)
                            _livePreview.ShowPreviews(slot.TargetWindows, wrapper, this, _cfg.Position == "Top", _theme);
                        else
                            _livePreview.ShowPreview(slot.TargetWindowHwnd, slot.PreviewTitle, slot.PreviewIcon, wrapper, this, _cfg.Position == "Top", _theme);
                    }
                    else
                    {
                        if (_livePreview != null) _livePreview.HideImmediate();
                        _hoverPreview.ShowPreview(_theme, slot.PreviewTitle, slot.PreviewBadge, slot.PreviewLines, GetAnchorX(wrapper), this, _cfg.Position == "Top");
                    }
                }, alreadyShowing);
            };
            wrapper.MouseLeave += (s, e) =>
            {
                CancelPendingPreview();
                _hoverPreview.HidePreview();
                if ((slot.TargetWindowHwnd != IntPtr.Zero || (slot.TargetWindows != null && slot.TargetWindows.Count > 0)) && _livePreview != null)
                    _livePreview.ScheduleHide();
            };
            wrapper.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            wrapper.MouseLeftButtonUp += (s, e) => { e.Handled = true; CancelPendingPreview(); _hoverPreview.HidePreview(); if (_livePreview != null) _livePreview.HideImmediate(); if (onClick != null) onClick(); };
            if (onRightClick != null)
            {
                wrapper.MouseRightButtonDown += (s, e) => { e.Handled = true; };
                wrapper.MouseRightButtonUp += (s, e) => { e.Handled = true; CancelPendingPreview(); _hoverPreview.HidePreview(); if (_livePreview != null) _livePreview.HideImmediate(); onRightClick(); };
            }
            if (onMiddleClick != null)
                wrapper.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; CancelPendingPreview(); _hoverPreview.HidePreview(); if (_livePreview != null) _livePreview.HideImmediate(); onMiddleClick(); } };

            return slot;
        }

        private void EnsureWaveSpringRunning()
        {
            if (!_waveAnimating)
            {
                _waveAnimating = true;
                CompositionTarget.Rendering += OnWaveSpringFrame;
            }
        }

        private void StopWaveSpring()
        {
            if (_waveAnimating)
            {
                _waveAnimating = false;
                CompositionTarget.Rendering -= OnWaveSpringFrame;
            }
        }

        private void OnWaveSpringFrame(object sender, EventArgs e)
        {
            bool anyMoving = false;
            const double lerp = 0.34; // crisp 60 FPS responsive spring

            if (_startSlot != null && StepSlotSpring(_startSlot, lerp)) anyMoving = true;
            if (_taskViewSlot != null && StepSlotSpring(_taskViewSlot, lerp)) anyMoving = true;
            for (int i = 0; i < _dockSlots.Count; i++)
            {
                if (StepSlotSpring(_dockSlots[i], lerp)) anyMoving = true;
            }

            if (!anyMoving) StopWaveSpring();
        }

        private static bool StepSlotSpring(DockIconSlot slot, double lerp)
        {
            double ds = slot.TargetScale - slot.Scale.ScaleX;
            double dy = slot.TargetLift - slot.Translate.Y;
            if (Math.Abs(ds) < 0.004 && Math.Abs(dy) < 0.08)
            {
                slot.Scale.ScaleX = slot.TargetScale;
                slot.Scale.ScaleY = slot.TargetScale;
                slot.Translate.Y = slot.TargetLift;
                return false;
            }
            double ns = slot.Scale.ScaleX + ds * lerp;
            slot.Scale.ScaleX = ns;
            slot.Scale.ScaleY = ns;
            slot.Translate.Y = slot.Translate.Y + dy * lerp;
            return true;
        }

        private void UpdateSlotWaveTarget(DockIconSlot slot, double mouseX, bool atBottom)
        {
            if (slot == null) return;
            try
            {
                var pt = slot.Wrapper.TransformToAncestor(_centerDockHost).Transform(new Point(slot.Wrapper.ActualWidth / 2.0, 0));
                double dist = Math.Abs(mouseX - pt.X);
                double factor = Math.Exp(-(dist * dist) / (2.0 * 34.0 * 34.0));
                slot.TargetScale = 1.0 + (0.34 * factor);
                slot.TargetLift = (atBottom ? -6.5 : 4.5) * factor;
                Panel.SetZIndex(slot.Wrapper, factor > 0.5 ? 10 : (factor > 0.2 ? 5 : 0));
            }
            catch { }
        }

        private void OnDockWaveMouseMove(object sender, MouseEventArgs e)
        {
            if (_centerDockHost == null || _isDraggingPinned) return;
            double mouseX = e.GetPosition(_centerDockHost).X;
            bool atBottom = (_cfg.Position == "Bottom");

            UpdateSlotWaveTarget(_startSlot, mouseX, atBottom);
            UpdateSlotWaveTarget(_taskViewSlot, mouseX, atBottom);
            for (int i = 0; i < _dockSlots.Count; i++)
                UpdateSlotWaveTarget(_dockSlots[i], mouseX, atBottom);

            EnsureWaveSpringRunning();
        }

        private void EndPinnedDragVisuals()
        {
            if (_dragSlot != null && _dragSlot.Wrapper != null)
            {
                if (_dragSlot.Wrapper.IsMouseCaptured) _dragSlot.Wrapper.ReleaseMouseCapture();
                _dragSlot.Wrapper.Opacity = 1.0;
                Panel.SetZIndex(_dragSlot.Wrapper, 0);
            }
            for (int i = 0; i < _dockSlots.Count; i++)
            {
                if (_dockSlots[i].DragShift != null)
                {
                    _dockSlots[i].DragShift.BeginAnimation(TranslateTransform.XProperty, null);
                    _dockSlots[i].DragShift.X = 0;
                }
            }
            _dragPinnedIndex = -1;
            _dragTargetIndex = -1;
            _isDraggingPinned = false;
            _dragSlot = null;
        }

        private void AttachPinnedDragReorder(DockIconSlot slot, int pinnedIdx)
        {
            slot.PinnedIndex = pinnedIdx;
            var w = slot.Wrapper;
            w.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (_dockAppsPanel == null) return;
                _dragPinnedIndex = pinnedIdx;
                _dragTargetIndex = pinnedIdx;
                _dragSlot = slot;
                _isDraggingPinned = false;
                _dragStartX = e.GetPosition(_dockAppsPanel).X;
            };
            w.PreviewMouseMove += (s, e) =>
            {
                if (_dragSlot != slot || _dragPinnedIndex < 0 || e.LeftButton != MouseButtonState.Pressed || _dockAppsPanel == null) return;
                double curX = e.GetPosition(_dockAppsPanel).X;
                double dx = curX - _dragStartX;
                if (!_isDraggingPinned && Math.Abs(dx) >= 7.0)
                {
                    _isDraggingPinned = true;
                    CancelPendingPreview();
                    _hoverPreview.HidePreview();
                    if (_livePreview != null) _livePreview.HideImmediate();
                    w.CaptureMouse();
                    w.Opacity = 0.78;
                    Panel.SetZIndex(w, 40);
                }
                if (_isDraggingPinned)
                {
                    if (slot.DragShift != null) slot.DragShift.X = dx;
                    var pinnedSlots = _dockSlots.Where(x => x.PinnedIndex >= 0).ToList();
                    double step = Math.Max(30.0, w.ActualWidth + 3.0);
                    int delta = (int)Math.Round(dx / step);
                    int target = Math.Max(0, Math.Min(pinnedSlots.Count - 1, _dragPinnedIndex + delta));
                    if (target != _dragTargetIndex)
                    {
                        _dragTargetIndex = target;
                        var dur = TimeSpan.FromMilliseconds(110);
                        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                        for (int i = 0; i < pinnedSlots.Count; i++)
                        {
                            var ps = pinnedSlots[i];
                            if (ps == slot || ps.DragShift == null) continue;
                            double shift = 0;
                            if (target > _dragPinnedIndex && ps.PinnedIndex > _dragPinnedIndex && ps.PinnedIndex <= target) shift = -step;
                            else if (target < _dragPinnedIndex && ps.PinnedIndex >= target && ps.PinnedIndex < _dragPinnedIndex) shift = step;
                            ps.DragShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(shift, dur) { EasingFunction = ease });
                        }
                    }
                }
            };
            w.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (_dragSlot != slot) return;
                if (_isDraggingPinned)
                {
                    e.Handled = true;
                    int from = _dragPinnedIndex;
                    int to = _dragTargetIndex;
                    EndPinnedDragVisuals();
                    if (from >= 0 && to >= 0 && from != to && _cfg.PinnedApps != null && from < _cfg.PinnedApps.Count && to < _cfg.PinnedApps.Count)
                    {
                        var moved = _cfg.PinnedApps[from];
                        _cfg.PinnedApps.RemoveAt(from);
                        _cfg.PinnedApps.Insert(to, moved);
                        ConfigManager.Save(_cfg);
                        RefreshActiveWindows(true);
                        ShowToast(L.T("Urutan Dock diperbarui", "Dock order updated"));
                    }
                }
                else
                {
                    _dragPinnedIndex = -1;
                    _dragTargetIndex = -1;
                    _dragSlot = null;
                }
            };
            w.LostMouseCapture += (s, e) =>
            {
                if (_dragSlot == slot && _isDraggingPinned) EndPinnedDragVisuals();
            };
        }

        private void OnDockWaveMouseLeave(object sender, MouseEventArgs e)
        {
            CancelPendingPreview();
            _hoverPreview.HidePreview();
            if (_livePreview != null) _livePreview.ScheduleHide();

            if (_startSlot != null) { _startSlot.TargetScale = 1.0; _startSlot.TargetLift = 0.0; Panel.SetZIndex(_startSlot.Wrapper, 0); }
            if (_taskViewSlot != null) { _taskViewSlot.TargetScale = 1.0; _taskViewSlot.TargetLift = 0.0; Panel.SetZIndex(_taskViewSlot.Wrapper, 0); }
            for (int i = 0; i < _dockSlots.Count; i++)
            {
                _dockSlots[i].TargetScale = 1.0;
                _dockSlots[i].TargetLift = 0.0;
                Panel.SetZIndex(_dockSlots[i].Wrapper, 0);
            }
            EnsureWaveSpringRunning();
        }

        private void OnEqualizerTick(object sender, EventArgs e)
        {
            if (_eqBars == null || !_mediaCurrentlyPlaying) return;
            for (int i = 0; i < _eqBars.Length; i++)
            {
                _eqBars[i].Height = _eqRng.Next(3, 12);
            }
        }

        private void SetVolumeFromMouse(double mouseX)
        {
            if (_volTrackBar == null) return;
            double w = _volTrackBar.ActualWidth;
            if (w <= 0) w = 88;
            int pct = (int)Math.Round(Math.Max(0, Math.Min(100, (mouseX / w) * 100.0)));
            AudioController.SetVolumePercent(pct);
            UpdateMetricsUi();
        }

        public void ShowToast(string message)
        {
            ShowToast(message, 2.4);
        }

        public void ShowToast(string message, double durationSeconds)
        {
            if (_autoGamingModeActive) return;
            if (_toastPill == null || _toastText == null) return;
            _toastText.Text = message;
            _toastPill.Background = _theme.Accent;
            _toastPill.Visibility = Visibility.Visible;

            if (_toastTimer != null) _toastTimer.Stop();
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(1.5, durationSeconds)) };
            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); _toastPill.Visibility = Visibility.Collapsed; };
            _toastTimer.Start();
        }

        internal static bool WindowMatchesPinned(WindowInfo w, PinnedAppItem p)
        {
            if (w == null || p == null) return false;
            string pPath = (p.Path ?? "").Trim();
            string wPath = (w.ExePath ?? "").Trim();
            if (!string.IsNullOrEmpty(pPath) && !string.IsNullOrEmpty(wPath) &&
                string.Equals(pPath, wPath, StringComparison.OrdinalIgnoreCase))
                return true;

            string pBase = System.IO.Path.GetFileNameWithoutExtension(pPath).ToLowerInvariant();
            string wProc = (w.ProcessName ?? "").ToLowerInvariant();
            if (string.IsNullOrEmpty(wProc)) return false;
            if (pBase == wProc) return true;
            if (pBase == "wt" && wProc == "windowsterminal") return true;
            return false;
        }

        private void FocusOrRestoreWindow(IntPtr targetHwnd, bool allowMinimize = true)
        {
            if (targetHwnd == IntPtr.Zero) return;
            IntPtr liveFg = GetLiveExternalForeground();
            bool wasMinimized = NativeMethods.IsIconic(targetHwnd);
            bool requestedMinimize = NativeMethods.ToggleWindowFocus(targetHwnd, liveFg, allowMinimize);

            if (requestedMinimize)
            {
                if (NativeMethods.IsWindowOrOwnedActive(targetHwnd, _lastExternalFg))
                    _lastExternalFg = IntPtr.Zero;

                // Fallback to ShowWindowAsync(SW_MINIMIZE) ONLY if a stubborn app ignored WM_SYSCOMMAND(SC_MINIMIZE),
                // then immediately refresh active indicator pill on the bar!
                var minVerify = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
                minVerify.Tick += (s, e) =>
                {
                    minVerify.Stop();
                    if (!NativeMethods.IsIconic(targetHwnd))
                        NativeMethods.ShowWindowAsync(targetHwnd, NativeMethods.SW_MINIMIZE);
                    RefreshActiveWindows(true);
                };
                minVerify.Start();
            }
            else
            {
                _lastExternalFg = targetHwnd;
                // If an elevated Admin game/app was strictly blocked by Windows UIPI from un-minimizing,
                // automatically open Task View (Win+Tab) after 180ms so the user is never stuck!
                var verifyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(wasMinimized ? 180 : 120) };
                verifyTimer.Tick += (s, e) =>
                {
                    verifyTimer.Stop();
                    if (wasMinimized && NativeMethods.IsIconic(targetHwnd))
                    {
                        ShowToast(L.T("🔒 Aplikasi berjalan sebagai Admin — membuka Task View", "🔒 App running as Admin — opening Task View"));
                        NativeMethods.OpenTaskView();
                    }
                    RefreshActiveWindows(true);
                };
                verifyTimer.Start();
            }
        }

        private void RefreshActiveWindows(bool force)
        {
            if (_dockAppsPanel == null) return;
            var hwnd = new WindowInteropHelper(this).Handle;
            IntPtr curFg = NativeMethods.GetForegroundWindow();
            if (curFg != IntPtr.Zero && !IsOwnShellWindow(curFg)) _lastExternalFg = curFg;
            var allWins = NativeMethods.GetOpenWindows(hwnd);
            for (int i = 0; i < _secondaryBars.Count; i++)
                _secondaryBars[i].UpdateWindows(allWins, force);

            bool filterPerMon = _cfg.PerMonitorWindowFilter &&
                                string.Equals(_cfg.BarMonitorMode, "All", StringComparison.OrdinalIgnoreCase) &&
                                _secondaryBars.Count > 0 &&
                                _barMonitor != null;
            var viewWins = filterPerMon
                ? allWins.Where(w => MonitorManager.IsPointOnMonitor(w.BoundsPx, _barMonitor) ||
                                     string.Equals(w.MonitorDeviceName, _barMonitor.DeviceName, StringComparison.OrdinalIgnoreCase)).ToList()
                : allWins;

            var pinnedList = _cfg.PinnedApps ?? new List<PinnedAppItem>();
            string pinSig = string.Join(",", pinnedList.Where(a => a != null).Select(a => (a.Name ?? "") + "|" + (a.Path ?? "")));
            string winSig = string.Join("|", viewWins.Select(w => w.Handle.ToInt64() + ":" + (w.IsActive ? "1" : "0") + ":" + (w.IsMinimized ? "m" : "n")));
            string combinedSig = pinSig + "||" + winSig;
            if (!force && combinedSig == _lastWindowsSignature) return;
            _lastWindowsSignature = combinedSig;

            _dockAppsPanel.Children.Clear();
            _dockSlots.Clear();
            var matchedHandles = new HashSet<IntPtr>();

            // 1. Unified Pinned Apps (with reorder Left/Right & dark-glass menu!)
            if (_cfg.ShowPinnedApps)
            {
                for (int idx = 0; idx < pinnedList.Count; idx++)
                {
                    int indexCopy = idx;
                    var appCopy = pinnedList[idx];
                    if (appCopy == null || string.IsNullOrWhiteSpace(appCopy.Path)) continue;
                    string appNameSafe = string.IsNullOrWhiteSpace(appCopy.Name) ? System.IO.Path.GetFileNameWithoutExtension(appCopy.Path) : appCopy.Name;
                    var matchingWins = viewWins.Where(w => WindowMatchesPinned(w, appCopy)).ToList();
                    foreach (var mw in matchingWins) matchedHandles.Add(mw.Handle);

                    bool isRunning = matchingWins.Count > 0;
                    bool isActive = matchingWins.Any(w => w.IsActive);

                    UIElement iconEl;
                    var imgSrc = NativeMethods.GetFileIcon(appCopy.Path);
                    if (imgSrc == null && matchingWins.Count > 0) imgSrc = matchingWins[0].Icon;
                    if (imgSrc != null)
                    {
                        iconEl = new Image { Source = imgSrc, Width = 20, Height = 20, Stretch = Stretch.Uniform };
                        RenderOptions.SetBitmapScalingMode(iconEl, BitmapScalingMode.HighQuality);
                    }
                    else
                    {
                        string fallbackGlyph = appNameSafe.IndexOf("Terminal", StringComparison.OrdinalIgnoreCase) >= 0 ? "\uE756" : "\uE737";
                        iconEl = UiHelpers.CreateGlyph(fallbackGlyph, 15.5, _theme.TextPrimary);
                        ((TextBlock)iconEl).HorizontalAlignment = HorizontalAlignment.Center;
                    }

                    string badge = isActive ? L.T("Aktif", "Active") : (isRunning ? matchingWins.Count + L.T(" Jendela", " Windows") : L.T("Disematkan", "Pinned"));
                    var previewLines = isRunning
                        ? matchingWins.Select(m => "• " + m.Title).Take(3).ToList()
                        : new List<string> { L.T("Klik: buka · Seret: ubah urutan · Kanan: opsi", "Click: open · Drag: reorder · Right: options") };

                    IntPtr previewHwnd = isRunning ? (matchingWins.FirstOrDefault(w => w.IsActive) ?? matchingWins[0]).Handle : IntPtr.Zero;
                    string previewHeader = isRunning ? (matchingWins.FirstOrDefault(w => w.IsActive) ?? matchingWins[0]).Title : appNameSafe;

                    DockIconSlot slot = null;
                    slot = CreateWaveIconSlot(iconEl, previewHeader, badge, previewLines, isRunning, isActive,
                        () =>
                        {
                            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                            if (!isRunning || shift)
                            {
                                try { Process.Start(new ProcessStartInfo(appCopy.Path, appCopy.Args ?? "") { UseShellExecute = true }); } catch { }
                            }
                            else
                            {
                                IntPtr liveFg = GetLiveExternalForeground();
                                var activeWin = matchingWins.FirstOrDefault(w => NativeMethods.IsWindowOrOwnedActive(w.Handle, liveFg));
                                if (matchingWins.Count == 1)
                                {
                                    FocusOrRestoreWindow(matchingWins[0].Handle, true);
                                }
                                else if (activeWin != null)
                                {
                                    // If another non-minimized window of this app exists, cycle to it; otherwise minimize the active one!
                                    int curIdx = matchingWins.IndexOf(activeWin);
                                    WindowInfo nextOther = null;
                                    for (int k = 1; k < matchingWins.Count; k++)
                                    {
                                        var cand = matchingWins[(curIdx + k) % matchingWins.Count];
                                        if (!NativeMethods.IsIconic(cand.Handle)) { nextOther = cand; break; }
                                    }
                                    if (nextOther != null) FocusOrRestoreWindow(nextOther.Handle, false);
                                    else FocusOrRestoreWindow(activeWin.Handle, true);
                                }
                                else
                                {
                                    var targetWin = matchingWins.FirstOrDefault(w => !NativeMethods.IsIconic(w.Handle)) ?? matchingWins[0];
                                    FocusOrRestoreWindow(targetWin.Handle, false);
                                }
                            }
                        },
                        () =>
                        {
                            var menu = new List<GlassMenuItem>();
                            menu.Add(new GlassMenuItem
                            {
                                Glyph = "\uE8A7",
                                Label = L.T("Buka Jendela Baru", "New Window"),
                                OnClick = () => { try { Process.Start(new ProcessStartInfo(appCopy.Path, appCopy.Args ?? "") { UseShellExecute = true }); } catch { } }
                            });
                            if (indexCopy > 0)
                            {
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE76B",
                                    Label = L.T("Geser ke Kiri", "Move Left"),
                                    OnClick = () =>
                                    {
                                        var tmp = _cfg.PinnedApps[indexCopy - 1];
                                        _cfg.PinnedApps[indexCopy - 1] = appCopy;
                                        _cfg.PinnedApps[indexCopy] = tmp;
                                        ConfigManager.Save(_cfg);
                                        RefreshActiveWindows(true);
                                    }
                                });
                            }
                            if (indexCopy < _cfg.PinnedApps.Count - 1)
                            {
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE76C",
                                    Label = L.T("Geser ke Kanan", "Move Right"),
                                    OnClick = () =>
                                    {
                                        var tmp = _cfg.PinnedApps[indexCopy + 1];
                                        _cfg.PinnedApps[indexCopy + 1] = appCopy;
                                        _cfg.PinnedApps[indexCopy] = tmp;
                                        ConfigManager.Save(_cfg);
                                        RefreshActiveWindows(true);
                                    }
                                });
                            }
                            if (isRunning)
                            {
                                var snapTarget = matchingWins.FirstOrDefault(w => w.IsActive) ?? matchingWins[0];
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90C",
                                    Label = L.T("Bagi Kiri (50%)", "Snap Left (50%)"),
                                    OnClick = () => NativeMethods.SnapWindow(snapTarget.Handle, "Left", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90D",
                                    Label = L.T("Bagi Kanan (50%)", "Snap Right (50%)"),
                                    OnClick = () => NativeMethods.SnapWindow(snapTarget.Handle, "Right", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE740",
                                    Label = L.T("Pusatkan Jendela", "Center Window"),
                                    OnClick = () => NativeMethods.SnapWindow(snapTarget.Handle, "Center", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE8BB",
                                    Label = L.T("Tutup Aplikasi", "Close App"),
                                    IsDanger = true,
                                    OnClick = () => { foreach (var mw in matchingWins) NativeMethods.PostMessage(mw.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); }
                                });
                            }
                            menu.Add(new GlassMenuItem
                            {
                                Glyph = "\uE77A",
                                Label = L.T("Lepas dari Dock", "Unpin from Dock"),
                                IsDanger = true,
                                OnClick = () =>
                                {
                                    _cfg.PinnedApps.Remove(appCopy);
                                    ConfigManager.Save(_cfg);
                                    RefreshActiveWindows(true);
                                    ShowToast(L.T("Dilepas dari Dock: ", "Unpinned from Dock: ") + appCopy.Name);
                                }
                            });
                            OpenFlyout(new DarkGlassMenuFlyout(_theme, appCopy.Name, menu), GetAnchorX(slot.Wrapper));
                        },
                        () =>
                        {
                            if (isRunning)
                            {
                                var targetWin = matchingWins.FirstOrDefault(w => w.IsActive) ?? matchingWins[0];
                                NativeMethods.PostMessage(targetWin.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                            }
                        },
                        matchingWins.Count,
                        previewHwnd,
                        imgSrc,
                        isRunning ? matchingWins : null);

                    AttachPinnedDragReorder(slot, indexCopy);
                    _dockSlots.Add(slot);
                    _dockAppsPanel.Children.Add(slot.Wrapper);
                }
            }

            // 2. Unpinned Running Apps (after clean separator, with Dark-Glass "Sematkan ke Dock" menu!)
            if (_cfg.ShowActiveWindows)
            {
                var unpinned = viewWins.Where(w => !matchedHandles.Contains(w.Handle)).Take(12).ToList();
                if (unpinned.Count > 0)
                {
                    if (_cfg.ShowPinnedApps && _cfg.PinnedApps.Count > 0)
                        _dockAppsPanel.Children.Add(UiHelpers.CreateSeparator(_theme));

                    foreach (var w in unpinned)
                    {
                        var winCopy = w;
                        UIElement iconEl;
                        if (w.Icon != null)
                        {
                            iconEl = new Image { Source = w.Icon, Width = 20, Height = 20, Opacity = w.IsMinimized ? 0.55 : 1.0, Stretch = Stretch.Uniform };
                            RenderOptions.SetBitmapScalingMode(iconEl, BitmapScalingMode.HighQuality);
                        }
                        else
                        {
                            iconEl = UiHelpers.CreateGlyph("\uE737", 14, _theme.TextSecondary);
                            ((TextBlock)iconEl).HorizontalAlignment = HorizontalAlignment.Center;
                        }

                        string titleName = string.IsNullOrEmpty(w.ProcessName) ? w.Title : w.ProcessName;
                        DockIconSlot slot = null;
                        slot = CreateWaveIconSlot(iconEl, w.Title, w.IsActive ? L.T("Aktif", "Active") : L.T("Berjalan", "Running"),
                            new List<string> { w.Title, L.T("Klik kanan: sematkan atau tutup", "Right-click: pin or close") }, true, w.IsActive,
                            () => FocusOrRestoreWindow(winCopy.Handle),
                            () =>
                            {
                                var menu = new List<GlassMenuItem>();
                                if (!string.IsNullOrEmpty(winCopy.ExePath) && System.IO.File.Exists(winCopy.ExePath))
                                {
                                    menu.Add(new GlassMenuItem
                                    {
                                        Glyph = "\uE718",
                                        Label = L.T("Sematkan ke Dock", "Pin to Dock"),
                                        OnClick = () =>
                                        {
                                            string nice = string.IsNullOrEmpty(winCopy.ProcessName)
                                                ? System.IO.Path.GetFileNameWithoutExtension(winCopy.ExePath)
                                                : winCopy.ProcessName;
                                            if (!_cfg.PinnedApps.Any(p => p != null && string.Equals(p.Path, winCopy.ExePath, StringComparison.OrdinalIgnoreCase)))
                                            {
                                                _cfg.PinnedApps.Add(new PinnedAppItem { Name = nice, Path = winCopy.ExePath, Args = "" });
                                                ConfigManager.Save(_cfg);
                                            }
                                            RefreshActiveWindows(true);
                                            ShowToast(L.T("Disematkan ke Dock: ", "Pinned to Dock: ") + nice);
                                        }
                                    });
                                }
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90C",
                                    Label = L.T("Bagi Kiri (50%)", "Snap Left (50%)"),
                                    OnClick = () => NativeMethods.SnapWindow(winCopy.Handle, "Left", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90D",
                                    Label = L.T("Bagi Kanan (50%)", "Snap Right (50%)"),
                                    OnClick = () => NativeMethods.SnapWindow(winCopy.Handle, "Right", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE740",
                                    Label = L.T("Pusatkan Jendela", "Center Window"),
                                    OnClick = () => NativeMethods.SnapWindow(winCopy.Handle, "Center", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE8BB",
                                    Label = L.T("Tutup Jendela", "Close Window"),
                                    IsDanger = true,
                                    OnClick = () => NativeMethods.PostMessage(winCopy.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero)
                                });
                                OpenFlyout(new DarkGlassMenuFlyout(_theme, titleName, menu), GetAnchorX(slot.Wrapper));
                            },
                            () => NativeMethods.PostMessage(winCopy.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero),
                            0,
                            winCopy.Handle,
                            w.Icon);

                        _dockSlots.Add(slot);
                        _dockAppsPanel.Children.Add(slot.Wrapper);
                    }
                }
            }

            // Smoothly adjust bar width and icon slot width so center icons never collide with Left/Right zones
            int curCount = _dockSlots.Count;
            if (curCount != _lastDockIconCount)
            {
                _lastDockIconCount = curCount;
                if (_barMonitor != null)
                {
                    double desiredW = ComputeSmartBarWidth(_barMonitor.WidthDip);
                    if (Math.Abs(Width - desiredW) > 12.0)
                    {
                        PositionBar();
                        UpdateFrostClip(true);
                    }
                }
            }
            if (curCount > 10)
            {
                double compactW = curCount >= 16 ? 30.0 : 33.0;
                for (int si = 0; si < _dockSlots.Count; si++)
                {
                    var g = _dockSlots[si].Wrapper.Child as Grid;
                    if (g != null) g.Width = compactW;
                }
            }
        }

        private string GetFormattedTimerText()
        {
            int secs = _isStopwatchMode ? _stopwatchSeconds : _pomoSeconds;
            int h = secs / 3600;
            int m = (secs % 3600) / 60;
            int s = secs % 60;
            return h > 0 ? string.Format("{0:00}:{1:00}:{2:00}", h, m, s) : string.Format("{0:00}:{1:00}", m, s);
        }

        private void UpdateTimerCardText()
        {
            if (_mediaTitleTb == null || _mediaSubTb == null) return;
            string modeLbl = _isStopwatchMode ? "Stopwatch" : (_pomoBreakMode ? L.T("Istirahat", "Break") : L.T("Fokus", "Focus"));
            _mediaTitleTb.Text = modeLbl + " · " + GetFormattedTimerText();
            _mediaSubTb.Text = _timerRunning ? L.T("Sedang berjalan...", "Running...") : L.T("Klik kanan: Timer", "Right-click: Timer");
            if (_mediaThumbWrap != null) _mediaThumbWrap.Visibility = Visibility.Collapsed;
        }

        private void ApplyMediaCardGradient(Color? dominant)
        {
            if (_mediaCard == null) return;
            var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            if (dominant.HasValue)
            {
                var c = dominant.Value;
                var cDark = Color.FromRgb((byte)(c.R * 0.45), (byte)(c.G * 0.45), (byte)(c.B * 0.45));
                var cMid = Color.FromRgb((byte)(c.R * 0.72), (byte)(c.G * 0.72), (byte)(c.B * 0.72));
                grad.GradientStops.Add(new GradientStop(c, 0.0));
                grad.GradientStops.Add(new GradientStop(cMid, 0.55));
                grad.GradientStops.Add(new GradientStop(cDark, 1.0));
            }
            else
            {
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#D97706"), 0.0));
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#B45309"), 0.55));
                grad.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#78350F"), 1.0));
            }
            grad.Freeze();
            _mediaCard.Background = grad;
        }

        private void TogglePeekSystemTray()
        {
            _peekingTray = !_peekingTray;
            if (_peekTimer != null) { _peekTimer.Stop(); _peekTimer = null; }

            if (_peekingTray)
            {
                NativeMethods.SetNativeTaskbarVisible(true);
                PositionBar();
                if (_trayPeekBtn != null)
                {
                    _trayPeekBtn.Background = _theme.AccentSoft;
                    _trayPeekBtn.BorderBrush = _theme.Accent;
                    _trayPeekBtn.BorderThickness = new Thickness(1);
                }
                ShowToast(L.T("Ikon tray Windows dibuka (otomatis tutup 15 dtk)", "Windows tray opened (auto-closes in 15s)"));
                _peekTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                _peekTimer.Tick += (s, e) =>
                {
                    if (_peekingTray) TogglePeekSystemTray();
                };
                _peekTimer.Start();
            }
            else
            {
                if (_cfg.HideNativeTaskbar) NativeMethods.SetNativeTaskbarVisible(false);
                PositionBar();
                if (_trayPeekBtn != null)
                {
                    _trayPeekBtn.Background = Brushes.Transparent;
                    _trayPeekBtn.BorderBrush = Brushes.Transparent;
                    _trayPeekBtn.BorderThickness = new Thickness(0);
                }
            }
        }

        private void OnFastTick(object sender, EventArgs e)
        {
            UpdateClock();

            // Persistent daily Screen Time tracker (rolls over at midnight, saves gently every 60s)
            string todayKey = DateTime.Today.ToString("yyyy-MM-dd");
            if (_cfg.ScreenTimeDate != todayKey)
            {
                _cfg.ScreenTimeDate = todayKey;
                _cfg.ScreenTimeSeconds = 0;
            }
            _cfg.ScreenTimeSeconds++;
            _screenTimeSaveCounter++;
            if (_screenTimeSaveCounter >= 60)
            {
                _screenTimeSaveCounter = 0;
                ConfigManager.Save(_cfg);
            }

            // Gentle once-per-prayer toast notification when a prayer time arrives
            if (_cfg.ShowPrayerTimes && _monitor.PrayerTimes != null && _monitor.PrayerTimes.Loaded && _monitor.PrayerTimes.Timings != null)
            {
                var nowTod = DateTime.Now.TimeOfDay;
                foreach (var kv in _monitor.PrayerTimes.Timings)
                {
                    double diffSec = (nowTod - kv.Value).TotalSeconds;
                    if (diffSec >= 0 && diffSec < 55)
                    {
                        string key = todayKey + "|" + kv.Key;
                        if (_lastNotifiedPrayerKey != key)
                        {
                            _lastNotifiedPrayerKey = key;
                            ShowToast(string.Format("🕌 Masuk waktu {0} ({1:00}:{2:00})", kv.Key, kv.Value.Hours, kv.Value.Minutes));
                        }
                        break;
                    }
                }
            }

            // Timed natural-language Todo reminders ("tugas ... jam HH:mm")
            if (_cfg.Todos != null)
            {
                string hmNow = DateTime.Now.ToString("HH:mm");
                bool changed = false;
                for (int ti = 0; ti < _cfg.Todos.Count; ti++)
                {
                    var td = _cfg.Todos[ti];
                    if (td == null || td.Done || td.Notified || string.IsNullOrEmpty(td.DueTime)) continue;
                    if (!string.IsNullOrEmpty(td.DateKey) && td.DateKey != todayKey) continue;
                    if (string.Equals(td.DueTime.Trim(), hmNow, StringComparison.Ordinal))
                    {
                        td.Notified = true;
                        changed = true;
                        ShowToast("⏰ Pengingat (" + td.DueTime + "): " + td.Text, 5.0);
                    }
                }
                if (changed) ConfigManager.Save(_cfg);
            }

            if (_timerRunning)
            {
                if (_isStopwatchMode)
                {
                    _stopwatchSeconds++;
                }
                else
                {
                    _pomoSeconds--;
                    if (_pomoSeconds <= 0)
                    {
                        _timerRunning = false;
                        _pomoBreakMode = !_pomoBreakMode;
                        _pomoSeconds = _pomoBreakMode ? (5 * 60) : (25 * 60);
                        ShowToast(_pomoBreakMode
                            ? L.T("🎉 Fokus selesai! Istirahat 5 menit.", "🎉 Focus complete! Take a 5-minute break.")
                            : L.T("⚡ Istirahat selesai! Siap fokus.", "⚡ Break over! Ready to focus."));
                    }
                }
                UpdateTimerCardText();
            }

            // Always keep native Windows taskbar suppressed unless user explicitly peeks System Tray!
            // (Prevents fullscreen games / UAC / Win-key from resurrecting the old taskbar.)
            if (_cfg.HideNativeTaskbar && !_peekingTray)
                NativeMethods.SetNativeTaskbarVisible(false);

            if (string.Equals(_cfg.BarMonitorMode, "FollowCursor", StringComparison.OrdinalIgnoreCase) && _activeFlyout == null)
            {
                var curMon = MonitorManager.GetScreenFromCursor();
                if (_barMonitor != null && !string.Equals(curMon.DeviceName, _barMonitor.DeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    _barMonitor = curMon;
                    RefreshWallpaperStripCache();
                    PositionBar();
                    ApplyWorkAreaAndTaskbar();
                    UpdateFrostClip(true);
                    if (_desktopWidget != null && string.Equals(_cfg.HudMonitorTarget, "FollowBar", StringComparison.OrdinalIgnoreCase))
                        SyncDesktopWidget();
                }
            }

            if (_cfg.AutoHideFullscreen)
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                bool isFs = NativeMethods.IsFullscreenAppActive(hwnd, _barMonitor != null ? (System.Drawing.Rectangle?)_barMonitor.BoundsPx : null);
                if (isFs && !_hiddenByFullscreen)
                {
                    _hiddenByFullscreen = true;
                    _hoverPreview.HidePreview();
                    if (_livePreview != null) _livePreview.HideImmediate();
                    Visibility = Visibility.Hidden;
                }
                else if (!isFs && _hiddenByFullscreen)
                {
                    _hiddenByFullscreen = false;
                    if (_cfg.HideNativeTaskbar && !_peekingTray) NativeMethods.SetNativeTaskbarVisible(false);
                    PositionBar();
                    if (!_dodgedHidden)
                    {
                        Visibility = Visibility.Visible;
                        Topmost = false;
                        Topmost = true;
                    }
                }
            }
            else if (_hiddenByFullscreen)
            {
                _hiddenByFullscreen = false;
                if (!_dodgedHidden) Visibility = Visibility.Visible;
            }

            for (int i = 0; i < _secondaryBars.Count; i++)
                _secondaryBars[i].SyncFastTick(_activeFlyout != null);

            if (Visibility == Visibility.Visible || _secondaryBars.Count > 0)
            {
                RefreshActiveWindows(false);
            }
        }

        private void OnMetricsTick(object sender, EventArgs e)
        {
            if (_cfg.HideNativeTaskbar && !_peekingTray)
                NativeMethods.SetNativeTaskbarVisible(false);

            // Auto-track native Windows taskbar visibility/auto-hide transitions so ZarkaShell NEVER overlaps Shell_TrayWnd!
            int curTrayPx = (!_cfg.HideNativeTaskbar && _cfg.Position == "Bottom")
                ? NativeMethods.GetVisibleNativeTaskbarBottomPx(_barMonitor != null ? (System.Drawing.Rectangle?)_barMonitor.BoundsPx : null)
                : 0;
            if (curTrayPx != _lastNativeTrayPx)
            {
                _lastNativeTrayPx = curTrayPx;
                PositionBar();
                UpdateFrostClip(true);
                if (_desktopWidget != null) _desktopWidget.ApplyTheme(_theme);
            }

            _metricsTickCount++;
            // Check wallpaper change every 4 seconds (lightweight mtime check)
            if (_metricsTickCount % 2 == 0)
            {
                string sig = LiquidGlassRenderer.GetCurrentWallpaperSignature();
                if (sig != _lastWallpaperSig)
                {
                    HandleWallpaperChanged(true);
                }
            }

            // Periodic gentle memory trim every 5 minutes if WorkingSet > 85 MB
            if (_metricsTickCount % 30 == 0 && _cfg.AutoDayNightTheme)
            {
                CheckAutoDayNightTheme();
            }
            if (_metricsTickCount >= 150)
            {
                _metricsTickCount = 0;
                if (_cfg.AutoCheckUpdates && !_autoGamingModeActive) CheckUpdatesBackgroundAsync(false);
                if (!_autoGamingModeActive)
                {
                    try
                    {
                        using (var curProc = Process.GetCurrentProcess())
                        {
                            if (curProc.WorkingSet64 > 85L * 1024L * 1024L)
                                NativeMethods.TrimMemory();
                        }
                    }
                    catch { }
                }
            }

            EvaluateSmartAutomation();

            // Adaptive telemetry cadence: conserve laptop battery (4s) vs full 2s on AC power
            var desiredMetricsInterval = (_monitor.HasBattery && !_monitor.IsCharging)
                ? TimeSpan.FromSeconds(4)
                : TimeSpan.FromSeconds(2);
            if (_metricsTimer != null && _metricsTimer.Interval != desiredMetricsInterval)
                _metricsTimer.Interval = desiredMetricsInterval;

            // Keep background metrics, Weather/Prayer sync, and Battery Guardian alive even when Smart-Dodged (only pause during fullscreen apps/games)
            if (_hiddenByFullscreen) return;

            _monitor.UpdateMetrics();
            _monitor.RefreshWeatherIfNeeded(_cfg.WeatherCity);
            _monitor.RefreshPrayerTimesIfNeeded(_cfg.WeatherCity);

            // Smart Battery Guardian (low <=20% unplugged alert + full 100% transition alert, zero startup spam)
            if (_monitor.HasBattery)
            {
                int pct = _monitor.BatteryPercent;
                bool chg = _monitor.IsCharging;
                if (!chg && pct <= 20 && !_lowBatWarned)
                {
                    _lowBatWarned = true;
                    ShowToast(L.T("🔋 Baterai lemah (" + pct + "%) — sambungkan charger", "🔋 Low battery (" + pct + "%) — plug in charger"));
                }
                else if (chg || pct > 25)
                {
                    _lowBatWarned = false;
                }

                if (chg && pct >= 100 && _lastBatteryPct >= 0 && _lastBatteryPct < 100 && !_fullBatWarned)
                {
                    _fullBatWarned = true;
                    ShowToast(L.T("⚡ Baterai penuh 100% — charger bisa dicabut agar awet", "⚡ Battery 100% full — you can unplug the charger"));
                }
                else if (!chg || pct < 96)
                {
                    _fullBatWarned = false;
                }
                _lastBatteryPct = pct;
            }

            if (Visibility != Visibility.Visible) return;

            UpdateMetricsUi();
            UpdateWeatherUi();
            if (_cfg.ShowMedia) RefreshMediaAsync();
        }

        private async void RefreshMediaAsync()
        {
            if (_mediaTitleTb == null) return;
            int seq = ++_mediaRefreshSeq;
            try
            {
                var info = await SystemMonitor.GetMediaStateAsync();
                _lastMediaInfo = info;
                if (seq != _mediaRefreshSeq || _mediaTitleTb == null) return;
                if (info.HasMedia && !_timerRunning)
                {
                    _mediaShowingTrack = true;
                    _mediaCurrentlyPlaying = info.IsPlaying;
                    _mediaTitleTb.Text = info.Title;
                    _mediaSubTb.Text = string.IsNullOrEmpty(info.Artist) ? (info.IsPlaying ? L.T("Sedang diputar", "Now playing") : L.T("Dijeda", "Paused")) : info.Artist;
                    _playPauseGlyph.Text = info.IsPlaying ? "\uE769" : "\uE768";
                    if (_prevMediaBtn != null) _prevMediaBtn.Visibility = Visibility.Visible;

                    if (info.DominantColor != _lastMediaBgColor)
                    {
                        _lastMediaBgColor = info.DominantColor;
                        ApplyMediaCardGradient(info.DominantColor);
                    }

                    if (_mediaThumbWrap != null && _mediaThumbImg != null)
                    {
                        if (info.Thumbnail != null)
                        {
                            _mediaThumbImg.Source = info.Thumbnail;
                            _mediaThumbWrap.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            _mediaThumbWrap.Visibility = Visibility.Collapsed;
                        }
                    }

                    if (_mediaCurrentlyPlaying)
                    {
                        if (_eqStack != null) _eqStack.Visibility = Visibility.Visible;
                        if (!_eqTimer.IsEnabled) _eqTimer.Start();
                    }
                    else
                    {
                        _eqTimer.Stop();
                        if (_eqStack != null) _eqStack.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    _mediaShowingTrack = false;
                    _mediaCurrentlyPlaying = false;
                    _eqTimer.Stop();
                    if (_eqStack != null) _eqStack.Visibility = Visibility.Collapsed;
                    if (_prevMediaBtn != null) _prevMediaBtn.Visibility = Visibility.Collapsed;
                    if (_lastMediaBgColor != null)
                    {
                        _lastMediaBgColor = null;
                        ApplyMediaCardGradient(null);
                    }
                    UpdateTimerCardText();
                    _playPauseGlyph.Text = _timerRunning ? "\uE769" : "\uE768";
                }
            }
            catch { }
        }

        private void UpdateClock()
        {
            if (_clockMainText == null) return;
            var now = DateTime.Now;
            string mainStr = now.ToString("HH:mm");
            string secStr = _cfg.ShowClockSeconds ? (":" + now.ToString("ss")) : "";
            string dateStr = now.ToString("ddd dd MMM", L.Culture);
            if (mainStr != _lastClockMain) { _lastClockMain = mainStr; _clockMainText.Text = mainStr; }
            if (secStr != _lastClockSec) { _lastClockSec = secStr; _clockSecText.Text = secStr; }
            var secVis = _cfg.ShowClockSeconds ? Visibility.Visible : Visibility.Collapsed;
            if (_clockSecText.Visibility != secVis) _clockSecText.Visibility = secVis;
            if (dateStr != _lastClockDate) { _lastClockDate = dateStr; _clockDateText.Text = dateStr; }
        }

        private void InstallWinEventHooks()
        {
            if (_winEventCb != null) return;
            try
            {
                _winEventCoalesce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
                _winEventCoalesce.Tick += (s, e) =>
                {
                    _winEventCoalesce.Stop();
                    if (_cleanedUp) return;
                    if (_cfg.AutoHideFullscreen)
                    {
                        var hwnd = new WindowInteropHelper(this).Handle;
                        bool isFs = NativeMethods.IsFullscreenAppActive(hwnd, _barMonitor != null ? (System.Drawing.Rectangle?)_barMonitor.BoundsPx : null);
                        if (isFs && !_hiddenByFullscreen)
                        {
                            _hiddenByFullscreen = true;
                            _hoverPreview.HidePreview();
                            if (_livePreview != null) _livePreview.HideImmediate();
                            Visibility = Visibility.Hidden;
                        }
                        else if (!isFs && _hiddenByFullscreen)
                        {
                            _hiddenByFullscreen = false;
                            if (!_dodgedHidden) Visibility = Visibility.Visible;
                        }
                    }
                    if (Visibility == Visibility.Visible || _secondaryBars.Count > 0)
                        RefreshActiveWindows(false);
                };

                _winEventCb = (hHook, evType, hwnd, idObj, idChild, tid, time) =>
                {
                    if (_cleanedUp || idObj != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_cleanedUp || _winEventCoalesce == null) return;
                        if (!_winEventCoalesce.IsEnabled) _winEventCoalesce.Start();
                    }));
                };

                uint flags = NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS;
                IntPtr h1 = NativeMethods.SetWinEventHook(NativeMethods.EVENT_SYSTEM_FOREGROUND, NativeMethods.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _winEventCb, 0, 0, flags);
                IntPtr h2 = NativeMethods.SetWinEventHook(NativeMethods.EVENT_SYSTEM_MINIMIZESTART, NativeMethods.EVENT_SYSTEM_MINIMIZEEND, IntPtr.Zero, _winEventCb, 0, 0, flags);
                foreach (var h in new[] { h1, h2 })
                {
                    if (h != IntPtr.Zero) _winEventHooks.Add(h);
                }
            }
            catch { }
        }

        private void UpdateWeatherUi()
        {
            if (_weatherCard == null || _monitor.Weather == null) return;
            var w = _monitor.Weather;
            _weatherTempTb.Text = w.TempC;
            _weatherCondTb.Text = w.Condition;
            _weatherCityTb.Text = w.City;
        }

        private void UpdateMetricsUi()
        {
            if (_volPctText != null && _volFillBar != null)
            {
                bool muted = AudioController.IsMuted();
                int vol = AudioController.GetVolumePercent();
                _volGlyph.Text = muted || vol == 0 ? "\uE74F" : (vol < 45 ? "\uE993" : "\uE767");
                _volPctText.Text = muted ? "Mute" : (vol + "%");
                _volFillBar.Width = muted ? 0 : (vol / 100.0) * 88.0;
            }

            if (_volMixerGlyph != null)
            {
                bool muted = AudioController.IsMuted();
                int vol = AudioController.GetVolumePercent();
                _volMixerGlyph.Text = muted || vol == 0 ? "\uE74F" : (vol < 45 ? "\uE993" : "\uE767");
                _volMixerGlyph.Foreground = muted ? AuraTheme.BrushFromHex("#F87171") : _theme.TextPrimary;
            }

            if (_wifiGlyph != null)
            {
                _wifiGlyph.Text = _monitor.IsOnline ? "\uE701" : "\uEB5E";
                _wifiGlyph.Foreground = _monitor.IsOnline ? _theme.Accent : AuraTheme.BrushFromHex("#F87171");
            }

            if (_cpuFill != null && _ramFill != null)
            {
                double cpu = Math.Max(0, Math.Min(100, _monitor.CpuPercent));
                double ram = Math.Max(0, Math.Min(100, _monitor.RamPercent));
                _cpuPctText.Text = string.Format("{0:0}%", cpu);
                _cpuFill.Width = Math.Max(3, (cpu / 100.0) * 32.0);
                _ramPctText.Text = string.Format("{0:0}%", ram);
                _ramFill.Width = Math.Max(3, (ram / 100.0) * 32.0);
                _ramFill.Background = ram >= 88 ? AuraTheme.BrushFromHex("#F87171")
                                    : ram >= 75 ? AuraTheme.BrushFromHex("#FBBF24")
                                    : AuraTheme.BrushFromHex("#22C55E");
            }

            if (_batGlyph != null && _batPctText != null)
            {
                if (_monitor.HasBattery)
                {
                    int b = _monitor.BatteryPercent;
                    _batPctText.Text = b + "%";
                    _batGlyph.Text = _monitor.IsCharging ? "\uEBAB" : (b <= 20 ? "\uE851" : "\uE83F");
                    _batGlyph.Foreground = _monitor.IsCharging ? AuraTheme.BrushFromHex("#38BDF8")
                                         : b <= 20 ? AuraTheme.BrushFromHex("#F87171")
                                         : AuraTheme.BrushFromHex("#22C55E");
                }
                else
                {
                    _batPctText.Text = "AC";
                    _batGlyph.Text = "\uE83F";
                }
            }
        }

        private double GetAnchorX(FrameworkElement el)
        {
            try
            {
                var pt = el.TransformToAncestor(this).Transform(new Point(el.ActualWidth / 2.0, 0));
                return Left + pt.X;
            }
            catch { return Left + Width / 2.0; }
        }

        private void OpenFlyout(GlassFlyoutBase flyout, double anchorX)
        {
            OpenFlyoutOnBar(this, flyout, anchorX);
        }

        private void OpenFlyoutOnBar(Window targetBar, GlassFlyoutBase flyout, double anchorX, bool? forceBarAtTop = null)
        {
            CancelPendingPreview();
            _hoverPreview.HidePreview();
            if (_livePreview != null) _livePreview.HideImmediate();
            Type incomingType = flyout.GetType();

            if (_lastClosedFlyoutType == incomingType && (DateTime.Now - _lastFlyoutClosedAt).TotalMilliseconds < 280)
            {
                _lastClosedFlyoutType = null;
                return;
            }

            if (_activeFlyout != null)
            {
                bool same = _activeFlyout.GetType() == incomingType;
                try { _activeFlyout.Close(); } catch { }
                _activeFlyout = null;
                if (same) return;
            }

            _activeFlyout = flyout;
            flyout.Closed += (s, e) =>
            {
                if (_activeFlyout == flyout)
                {
                    _activeFlyout = null;
                    _lastClosedFlyoutType = incomingType;
                    _lastFlyoutClosedAt = DateTime.Now;
                }
            };
            flyout.ShowNearAnchor(targetBar ?? this, anchorX, forceBarAtTop ?? (_cfg.Position == "Top"));
        }

        private void OpenJunkCleanerFlyout(double anchorX)
        {
            OpenFlyout(new JunkCleanerFlyout(_theme, ShowToast, () =>
            {
                _monitor.UpdateMetrics();
                UpdateMetricsUi();
                if (_desktopWidget != null) _desktopWidget.RefreshShortcutsExternal();
            }), anchorX);
        }

        private void OpenCommandPalette(double anchorX)
        {
            OpenCommandPaletteOnBar(this, anchorX);
        }

        private void OpenCommandPaletteOnBar(Window targetBar, double anchorX)
        {
            Window bar = targetBar ?? this;
            OpenFlyoutOnBar(bar, new CommandPaletteFlyout(_theme, _cfg, _monitor, ApplyAllSettings, ShowToast,
                () => OpenFlyoutOnBar(bar, new ClipboardHistoryFlyout(_theme, _clipboardHistory, ShowToast), bar.Left + 240),
                () => OpenFlyoutOnBar(bar, new TimerFocusFlyout(
                    _theme, GetFormattedTimerText, () => _timerRunning, () => _isStopwatchMode,
                    (secs, isBreak) => { _isStopwatchMode = false; _pomoBreakMode = isBreak; _pomoSeconds = secs; _timerRunning = false; UpdateTimerCardText(); },
                    () => { _timerRunning = !_timerRunning; UpdateTimerCardText(); },
                    () => { _timerRunning = false; if (_isStopwatchMode) _stopwatchSeconds = 0; else _pomoSeconds = _pomoBreakMode ? (5 * 60) : (25 * 60); UpdateTimerCardText(); },
                    (toStopwatch) => { _isStopwatchMode = toStopwatch; _timerRunning = false; UpdateTimerCardText(); }
                ), bar.Left + bar.Width - 220),
                TogglePeekSystemTray,
                () => OpenFlyoutOnBar(bar, new VolumeMixerFlyout(_theme, UpdateMetricsUi), bar.Left + 160),
                () => OpenFlyoutOnBar(bar, new PrayerTimesFlyout(_theme, _monitor, _cfg, () => _monitor.RefreshPrayerTimesIfNeeded(_cfg.WeatherCity, true)), bar.Left + bar.Width / 2.0),
                () => CheckUpdatesBackgroundAsync(true),
                () => OpenFlyoutOnBar(bar, new JunkCleanerFlyout(_theme, ShowToast, () => { _monitor.UpdateMetrics(); UpdateMetricsUi(); if (_desktopWidget != null) _desktopWidget.RefreshShortcutsExternal(); }), bar.Left + 260),
                () => OpenFlyoutOnBar(bar, new FileShelfFlyout(_theme, _fileShelfItems, ShowToast, () =>
                {
                    if (_shelfDot != null) _shelfDot.Visibility = _fileShelfItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                }), bar.Left + 240)), anchorX);
        }

        private void OpenTimerFlyout(double anchorX)
        {
            OpenFlyout(new TimerFocusFlyout(
                _theme,
                GetFormattedTimerText,
                () => _timerRunning,
                () => _isStopwatchMode,
                (secs, isBreak) => { _isStopwatchMode = false; _pomoBreakMode = isBreak; _pomoSeconds = secs; _timerRunning = false; UpdateTimerCardText(); },
                () => { _timerRunning = !_timerRunning; UpdateTimerCardText(); },
                () => { _timerRunning = false; if (_isStopwatchMode) _stopwatchSeconds = 0; else _pomoSeconds = _pomoBreakMode ? (5 * 60) : (25 * 60); UpdateTimerCardText(); },
                (toStopwatch) => { _isStopwatchMode = toStopwatch; _timerRunning = false; UpdateTimerCardText(); OpenTimerFlyout(anchorX); }
            ), anchorX);
        }

        private void ApplyLiveStyleOnly()
        {
            if (_dockBorder == null) return;
            _theme = AuraTheme.Get(_cfg.Theme, _cfg.AccentHex, _cfg.OpacityPercent);
            double radius = (DockHeight / 2.0) * (_cfg.CornerRadiusPercent / 100.0);
            _dockBorder.CornerRadius = new CornerRadius(radius);
            if (_tintLayer != null) _tintLayer.Background = _theme.BarBackground;
            UpdateFrostClip();
            for (int i = 0; i < _secondaryBars.Count; i++) _secondaryBars[i].ApplyLiveStyleOnly(_theme);
            if (_desktopWidget != null) _desktopWidget.UpdateTintOnly(_theme);
        }

        private void OpenSettingsFlyout(double anchorX)
        {
            OpenSettingsFlyoutOnBar(this, anchorX);
        }

        private void OpenSettingsFlyoutOnBar(Window targetBar, double anchorX)
        {
            OpenFlyoutOnBar(targetBar ?? this, new SettingsFlyout(_theme, _cfg, ApplyAllSettings, ApplyLiveStyleOnly, ExitApp, CheckAutoDayNightTheme, ExitForUpdate, RefreshUpdateNotificationUi, () =>
            {
                if (_desktopWidget != null) _desktopWidget.ResetPosition();
            }), anchorX);
        }

        private void OpenPowerMenuOnBar(Window targetBar, double anchorX)
        {
            var menu = new List<GlassMenuItem>
            {
                new GlassMenuItem { Glyph = "\uE9D9", Label = "Task Manager", OnClick = () => { try { Process.Start("taskmgr.exe"); } catch { } } },
                new GlassMenuItem { Glyph = "\uE756", Label = "Terminal", OnClick = () => { try { Process.Start("wt.exe"); } catch { try { Process.Start("cmd.exe"); } catch { } } } },
                new GlassMenuItem { Glyph = "\uE8B7", Label = "File Explorer", OnClick = () => { try { Process.Start("explorer.exe"); } catch { } } },
                new GlassMenuItem { Glyph = "\uE713", Label = L.T("Pengaturan Windows", "Windows Settings"), OnClick = () => { try { Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true }); } catch { } } },
                new GlassMenuItem { Glyph = "\uE790", Label = L.T("Pengaturan ZarkaShell", "ZarkaShell Settings"), OnClick = () => OpenSettingsFlyoutOnBar(targetBar, anchorX) },
                new GlassMenuItem { Glyph = "\uE72E", Label = L.T("Kunci Layar (Win+L)", "Lock Screen (Win+L)"), OnClick = () => { try { NativeMethods.LockWorkStation(); } catch { } } },
                new GlassMenuItem { Glyph = "\uE708", Label = L.T("Mode Tidur", "Sleep"), OnClick = () => { try { System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false); } catch { } } },
                new GlassMenuItem { Glyph = "\uE777", Label = L.T("Mulai Ulang", "Restart"), IsDanger = true, OnClick = () => {
                    if (MessageBox.Show(L.T("Mulai ulang komputer sekarang?", "Restart your computer now?"), L.T("Mulai Ulang — ZarkaShell", "Restart — ZarkaShell"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                        try { Process.Start("shutdown", "/r /t 0"); } catch { }
                } },
                new GlassMenuItem { Glyph = "\uE7E8", Label = L.T("Matikan PC", "Shut Down"), IsDanger = true, OnClick = () => {
                    if (MessageBox.Show(L.T("Matikan komputer sekarang?", "Shut down your computer now?"), L.T("Matikan PC — ZarkaShell", "Shut Down — ZarkaShell"), MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                        try { Process.Start("shutdown", "/s /t 0"); } catch { }
                } }
            };
            OpenFlyoutOnBar(targetBar ?? this, new DarkGlassMenuFlyout(_theme, L.T("Menu Sistem", "System Menu"), menu), anchorX);
        }

        private double GetMouseAnchorX()
        {
            try
            {
                double dpi = GetDpiScale();
                return System.Windows.Forms.Control.MousePosition.X / (dpi > 0 ? dpi : 1.0);
            }
            catch { return Left + Width / 2.0; }
        }

        private void SyncDesktopWidget()
        {
            try
            {
                if (_cfg.ShowDesktopWidget)
                {
                    if (_desktopWidget == null)
                    {
                        _desktopWidget = new DesktopWidgetWindow(
                            _theme,
                            _cfg,
                            _monitor,
                            () =>
                            {
                                _cfg.ShowDesktopWidget = false;
                                ConfigManager.Save(_cfg);
                                SyncDesktopWidget();
                                ShowToast(L.T("HUD Desktop disembunyikan (aktifkan di Pengaturan)", "Desktop HUD hidden (re-enable in Settings)"));
                            },
                            () => OpenFlyout(new WeatherForecastFlyout(_theme, _cfg, _monitor, ShowToast, UpdateWeatherUi), GetMouseAnchorX()),
                            () => OpenFlyout(new CalendarAgendaFlyout(_theme, _cfg), GetMouseAnchorX()),
                            () => OpenFlyout(new SystemStatsFlyout(_theme, _monitor, _cfg, () => OpenJunkCleanerFlyout(_statsPill != null ? GetAnchorX(_statsPill) : GetMouseAnchorX())), GetMouseAnchorX()),
                            () => OpenTimerFlyout(GetMouseAnchorX()),
                            GetFormattedTimerText,
                            () => _timerRunning,
                            () => { _timerRunning = !_timerRunning; UpdateTimerCardText(); },
                            msg => { RefreshActiveWindows(true); ShowToast(msg); },
                            msg => { _monitor.UpdateMetrics(); UpdateMetricsUi(); ShowToast(msg); },
                            msg => { ApplyAllSettings(); if (!string.IsNullOrEmpty(msg)) ShowToast(msg); });
                        _desktopWidget.SetOwnerBarHwnd(new WindowInteropHelper(this).Handle, _barMonitor);
                        _desktopWidget.Show();
                    }
                    else
                    {
                        _desktopWidget.SetOwnerBarHwnd(new WindowInteropHelper(this).Handle, _barMonitor);
                        _desktopWidget.ApplyTheme(_theme);
                        if (!_desktopWidget.IsVisible) _desktopWidget.Show();
                    }
                }
                else if (_desktopWidget != null)
                {
                    try { _desktopWidget.Close(); } catch { }
                    _desktopWidget = null;
                }
            }
            catch (Exception ex) { Log.Error("SyncDesktopWidget", ex); }
        }

        private bool _applyingAutoDayNight;
        private void CheckAutoDayNightTheme()
        {
            if (!_cfg.AutoDayNightTheme || _applyingAutoDayNight) return;
            _applyingAutoDayNight = true;
            try
            {
                int hr = DateTime.Now.Hour;
                bool isDay = (hr >= 6 && hr < 18);
                string targetTheme = isDay ? "WarmPaper" : "LiquidGlass";
                if (string.Equals(_cfg.Theme, targetTheme, StringComparison.OrdinalIgnoreCase)) return;

                _cfg.Theme = targetTheme;
                ConfigManager.Save(_cfg);
                ApplyAllSettings();
                ShowToast(isDay ? L.T("☀️ Auto Tema Siang: Warm Paper", "☀️ Auto Day Theme: Warm Paper") : L.T("🌙 Auto Tema Malam: Liquid Glass", "🌙 Auto Night Theme: Liquid Glass"));
            }
            catch { }
            finally { _applyingAutoDayNight = false; }
        }

        private void ApplyAllSettings()
        {
            L.SetLanguage(_cfg.Language);
            string curWallSig = LiquidGlassRenderer.GetCurrentWallpaperSignature();
            if (curWallSig != _lastWallpaperSig)
            {
                _lastWallpaperSig = curWallSig;
                _lastRefractSig = "";
                LiquidGlassRenderer.ReleaseWallpaperCache();
                RefreshWallpaperStripCache();
            }
            try
            {
                double dScale = GetDpiScale();
                var wSurf = LiquidGlassRenderer.AnalyzeRegion(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight, dScale, dScale);
                AuraTheme.IsLightWallpaperHint = wSurf.IsLightRegion;
            }
            catch { }
            _cfg.Theme = ConfigManager.NormalizeTheme(_cfg.Theme);
            _cfg.CardFrameStyle = ConfigManager.NormalizeCardFrameStyle(_cfg.CardFrameStyle);
            _theme = AuraTheme.Get(_cfg.Theme, _cfg.AccentHex, _cfg.OpacityPercent);
            _barMonitor = MonitorManager.ResolveBarPrimaryTarget(_cfg);
            BuildUi();
            PositionBar();
            ApplyWorkAreaAndTaskbar();
            UpdateClock();
            UpdateMetricsUi();
            UpdateWeatherUi();
            RefreshActiveWindows(true);
            RefreshMediaAsync();
            SyncDesktopWidget();
            SyncSecondaryBars();
            RebuildTrayMenu();
        }

        private void EvaluateSmartAutomation()
        {
            try
            {
                // 1. Auto Gaming Mode (triggered by fullscreen 3D/game window)
                bool wantGaming = _cfg.AutoGamingMode && _hiddenByFullscreen;
                if (wantGaming != _autoGamingModeActive)
                {
                    _autoGamingModeActive = wantGaming;
                }

                // 2. Auto Battery Saver (reduces GPU refraction & dims screen gently on low battery)
                bool lowBatCondition = _cfg.AutoBatterySaver && _monitor.HasBattery && !_monitor.IsCharging && _monitor.BatteryPercent <= _cfg.BatterySaverThreshold;
                bool restoreBatCondition = !_cfg.AutoBatterySaver || !_monitor.HasBattery || _monitor.IsCharging || _monitor.BatteryPercent >= _cfg.BatterySaverThreshold + 5;

                if (lowBatCondition && !_autoBatterySaverActive)
                {
                    _autoBatterySaverActive = true;
                    _preAutoRefraction = _cfg.EnableLiquidRefraction;
                    if (_cfg.EnableLiquidRefraction)
                    {
                        _cfg.EnableLiquidRefraction = false;
                        UpdateFrostClip(true);
                    }
                    if (_monitor.BrightnessPercent > 45)
                        _monitor.SetBrightness(45);
                    ShowToast(L.T("🔋 Hemat Baterai Otomatis aktif (≤ " + _cfg.BatterySaverThreshold + "%)", "🔋 Auto Battery Saver active (≤ " + _cfg.BatterySaverThreshold + "%)"));
                }
                else if (restoreBatCondition && _autoBatterySaverActive)
                {
                    _autoBatterySaverActive = false;
                    if (_preAutoRefraction && !_cfg.EnableLiquidRefraction)
                    {
                        _cfg.EnableLiquidRefraction = true;
                        UpdateFrostClip(true);
                    }
                    ShowToast(L.T("⚡ Daya pulih — Hemat Baterai Otomatis selesai", "⚡ Power restored — Auto Battery Saver off"));
                }

                // 3. Work Schedule Automation (Mon-Fri inside WorkStartHour..WorkEndHour)
                bool inWorkWindow = false;
                if (_cfg.WorkScheduleEnabled)
                {
                    var now = DateTime.Now;
                    bool isWeekday = now.DayOfWeek >= DayOfWeek.Monday && now.DayOfWeek <= DayOfWeek.Friday;
                    if (isWeekday)
                    {
                        int h = now.Hour;
                        int start = _cfg.WorkStartHour;
                        int end = _cfg.WorkEndHour;
                        inWorkWindow = (start <= end) ? (h >= start && h < end) : (h >= start || h < end);
                    }
                }

                if (inWorkWindow && !_autoWorkScheduleActive)
                {
                    _autoWorkScheduleActive = true;
                    if (_desktopWidget != null && _cfg.ShowHudAgenda)
                        _desktopWidget.SetActivePageExternal(1);
                    ShowToast(L.T("💼 Jadwal Kerja aktif — Agenda dibuka", "💼 Work Schedule active — Planner opened"));
                }
                else if (!inWorkWindow && _autoWorkScheduleActive)
                {
                    _autoWorkScheduleActive = false;
                    if (_desktopWidget != null)
                        _desktopWidget.SetActivePageExternal(Math.Max(0, Math.Min(2, _cfg.DefaultHudPage)));
                    ShowToast(L.T("🏠 Jam kerja selesai — kembali ke Beranda", "🏠 Work hours ended — back to Home"));
                }
            }
            catch { }
        }

        private void SyncSecondaryBars()
        {
            try
            {
                bool wantAll = string.Equals(_cfg.BarMonitorMode, "All", StringComparison.OrdinalIgnoreCase);
                var screens = MonitorManager.GetAllScreens();
                var secondaryTargets = new List<DisplayScreenInfo>();
                if (wantAll && screens.Count > 1 && _barMonitor != null)
                {
                    for (int i = 0; i < screens.Count; i++)
                    {
                        if (!string.Equals(screens[i].DeviceName, _barMonitor.DeviceName, StringComparison.OrdinalIgnoreCase))
                            secondaryTargets.Add(screens[i]);
                    }
                }

                // Close any removed or no-longer-needed secondary bars
                for (int i = _secondaryBars.Count - 1; i >= 0; i--)
                {
                    var sec = _secondaryBars[i];
                    var match = secondaryTargets.FirstOrDefault(m => string.Equals(m.DeviceName, sec.MonitorDeviceName, StringComparison.OrdinalIgnoreCase));
                    if (match == null)
                    {
                        sec.Cleanup();
                        _secondaryBars.RemoveAt(i);
                    }
                    else
                    {
                        sec.RebuildForThemeAndMonitor(match, _theme, _lastWallpaperSig);
                        secondaryTargets.Remove(match);
                    }
                }

                // Create missing secondary bars
                for (int i = 0; i < secondaryTargets.Count; i++)
                {
                    var mon = secondaryTargets[i];
                    var sec = new SecondaryBarWindow(
                        mon,
                        _cfg,
                        _theme,
                        (bar, ax) => OpenCommandPaletteOnBar(bar, ax),
                        (bar, ax) => OpenSettingsFlyoutOnBar(bar, ax),
                        (bar, ax) => OpenFlyoutOnBar(bar, new VolumeMixerFlyout(_theme, UpdateMetricsUi), ax),
                        (bar, ax) => OpenFlyoutOnBar(bar, new CalendarAgendaFlyout(_theme, _cfg), ax),
                        (bar, ax) => OpenPowerMenuOnBar(bar, ax),
                        (bar, flyout, ax) => OpenFlyoutOnBar(bar, flyout, ax),
                        (h, allowMin) => FocusOrRestoreWindow(h, allowMin),
                        ShowToast,
                        () => RefreshActiveWindows(true),
                        () => _activeFlyout != null);
                    _secondaryBars.Add(sec);
                    sec.Show();
                }

                if (_secondaryBars.Count > 0)
                    RefreshActiveWindows(true);
            }
            catch (Exception ex) { Log.Error("SyncSecondaryBars", ex); }
        }

        private void OnSmartDodgeTick(object sender, EventArgs e)
        {
            if (!_cfg.SmartDodgeBar || _hiddenByFullscreen) return;
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                var hudHwnd = _desktopWidget != null ? new WindowInteropHelper(_desktopWidget).Handle : IntPtr.Zero;
                bool atBottom = (_cfg.Position == "Bottom");
                if (_barMonitor == null) _barMonitor = MonitorManager.ResolveBarPrimaryTarget(_cfg);
                double dpi = _barMonitor.DpiScale > 0 ? _barMonitor.DpiScale : GetDpiScale();
                int barZonePx = (int)Math.Ceiling((DockHeight + 16) * dpi);

                var cur = System.Windows.Forms.Cursor.Position;
                bool inMonitorX = cur.X >= _barMonitor.BoundsPx.Left && cur.X <= _barMonitor.BoundsPx.Right;
                bool edgeTrigger = inMonitorX && (atBottom ? (cur.Y >= _barMonitor.BoundsPx.Bottom - 4) : (cur.Y <= _barMonitor.BoundsPx.Top + 3));
                bool insideBarBand = inMonitorX && (atBottom ? (cur.Y >= _barMonitor.BoundsPx.Bottom - barZonePx) : (cur.Y <= _barMonitor.BoundsPx.Top + barZonePx));

                bool keepVisible = (_activeFlyout != null)
                    || _peekingTray
                    || edgeTrigger
                    || (!_dodgedHidden && insideBarBand)
                    || !NativeMethods.IsWindowOverlappingBarEdge(hwnd, hudHwnd, atBottom, barZonePx, _barMonitor.BoundsPx);

                if (keepVisible)
                {
                    _dodgeHideTicks = 0;
                    if (_dodgedHidden)
                    {
                        _dodgedHidden = false;
                        Visibility = Visibility.Visible;
                        if (_dockBorder != null)
                        {
                            var tt = new TranslateTransform(0, atBottom ? 14 : -14);
                            _dockBorder.RenderTransform = tt;
                            _dockBorder.Opacity = 0.0;
                            var dur = TimeSpan.FromMilliseconds(150);
                            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(atBottom ? 14 : -14, 0, dur) { EasingFunction = ease });
                            _dockBorder.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease });
                        }
                    }
                }
                else if (!_dodgedHidden)
                {
                    _dodgeHideTicks++;
                    if (_dodgeHideTicks >= 3) // ~390ms gentle grace delay before dodging
                    {
                        _dodgedHidden = true;
                        CancelPendingPreview();
                        _hoverPreview.HidePreview();
                        if (_livePreview != null) _livePreview.HideImmediate();
                        Visibility = Visibility.Hidden;
                    }
                }
            }
            catch { }
        }

        private void ApplyWorkAreaAndTaskbar()
        {
            NativeMethods.SetNativeTaskbarVisible(!_cfg.HideNativeTaskbar);
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            if (_cfg.SmartDodgeBar)
            {
                NativeMethods.UnregisterAppBar();
                if (_dodgeTimer != null && !_dodgeTimer.IsEnabled) _dodgeTimer.Start();
            }
            else
            {
                if (_dodgeTimer != null && _dodgeTimer.IsEnabled) _dodgeTimer.Stop();
                _dodgeHideTicks = 0;
                if (_dodgedHidden)
                {
                    _dodgedHidden = false;
                    if (!_hiddenByFullscreen) Visibility = Visibility.Visible;
                }
                double dpi = GetDpiScale();
                bool atBottom = (_cfg.Position == "Bottom");
                // When Windows taskbar Auto-Hide is OFF, Explorer ALREADY reserves the 48 DIP bottom band even when visually hidden.
                // Do NOT stack a second AppBar on top of it (which would double-shrink WorkArea & destabilize maximized apps!).
                bool explorerAlreadyReservesBottom = atBottom && _cfg.HideNativeTaskbar && !NativeMethods.IsNativeTaskbarAutoHide();
                if (explorerAlreadyReservesBottom)
                {
                    NativeMethods.UnregisterAppBar();
                }
                else
                {
                    int reservedPx = (int)Math.Ceiling((DockHeight + 10) * dpi);
                    NativeMethods.RegisterAndReserveAppBar(hwnd, atBottom, reservedPx, _barMonitor != null ? (System.Drawing.Rectangle?)_barMonitor.BoundsPx : null);
                }
            }
            PositionBar();
            UpdateFrostClip();

            // Re-check once after 350ms in case Explorer is still sliding Shell_TrayWnd into place
            if (!_cfg.HideNativeTaskbar && _cfg.Position == "Bottom")
            {
                var settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                settle.Tick += (s, e) =>
                {
                    settle.Stop();
                    _lastNativeTrayPx = NativeMethods.GetVisibleNativeTaskbarBottomPx(_barMonitor != null ? (System.Drawing.Rectangle?)_barMonitor.BoundsPx : null);
                    PositionBar();
                    UpdateFrostClip(true);
                    if (_desktopWidget != null) _desktopWidget.ApplyTheme(_theme);
                };
                settle.Start();
            }
        }

        private void SetupTrayIcon()
        {
            try
            {
                System.Drawing.Icon appIcon = System.Drawing.SystemIcons.Application;
                try
                {
                    string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    if (!string.IsNullOrEmpty(exePath) && System.IO.File.Exists(exePath))
                    {
                        var extracted = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                        if (extracted != null) appIcon = extracted;
                    }
                }
                catch { }

                _trayIcon = new System.Windows.Forms.NotifyIcon
                {
                    Icon = appIcon,
                    Text = "ZarkaShell — by Zarka Studio",
                    Visible = true
                };

                RebuildTrayMenu();
                _trayIcon.BalloonTipClicked += (s, e) => Dispatcher.Invoke(() =>
                {
                    Visibility = Visibility.Visible;
                    OpenUpdateFlyout();
                });
                _trayIcon.DoubleClick += (s, e) => Dispatcher.Invoke(() => { Visibility = Visibility.Visible; Activate(); });
                RefreshUpdateNotificationUi();
            }
            catch { }
        }

        private void RebuildTrayMenu()
        {
            if (_trayIcon == null) return;
            try
            {
                var menu = new System.Windows.Forms.ContextMenuStrip();
                menu.Items.Add(L.T("Pencarian Cepat (Alt+Space)", "Quick Search (Alt+Space)"), null, (s, e) => Dispatcher.Invoke(() => { Visibility = Visibility.Visible; OpenCommandPalette(Left + 210); }));
                menu.Items.Add(L.T("Riwayat Clipboard", "Clipboard History"), null, (s, e) => Dispatcher.Invoke(() => { Visibility = Visibility.Visible; OpenFlyout(new ClipboardHistoryFlyout(_theme, _clipboardHistory, ShowToast), Left + 250); }));
                menu.Items.Add(L.T("Tampilkan / Sembunyikan Bar", "Show / Hide Bar"), null, (s, e) => Dispatcher.Invoke(() => { Visibility = (Visibility == Visibility.Visible) ? Visibility.Hidden : Visibility.Visible; }));
                menu.Items.Add(L.T("Tampilkan / Sembunyikan HUD Desktop", "Show / Hide Desktop HUD"), null, (s, e) => Dispatcher.Invoke(() =>
                {
                    _cfg.ShowDesktopWidget = !_cfg.ShowDesktopWidget;
                    ConfigManager.Save(_cfg);
                    SyncDesktopWidget();
                }));
                menu.Items.Add(L.T("Pindah Posisi (Atas / Bawah)", "Switch Position (Top / Bottom)"), null, (s, e) => Dispatcher.Invoke(() =>
                {
                    _cfg.Position = (_cfg.Position == "Top") ? "Bottom" : "Top";
                    ConfigManager.Save(_cfg);
                    ApplyAllSettings();
                }));
                menu.Items.Add(L.T("Pengaturan & Tema", "Settings & Themes"), null, (s, e) => Dispatcher.Invoke(() => { Visibility = Visibility.Visible; OpenSettingsFlyout(Left + Width - 180); }));
                _trayUpdateMenuItem = new System.Windows.Forms.ToolStripMenuItem(L.T("Cek Pembaruan (v", "Check for Updates (v") + AppUpdater.GetCurrentVersionString() + ")", null, (s, e) => Dispatcher.Invoke(() =>
                {
                    Visibility = Visibility.Visible;
                    var cur = AppUpdater.LatestResult;
                    if (cur != null && cur.HasUpdate) OpenUpdateFlyout();
                    else CheckUpdatesBackgroundAsync(true);
                }));
                menu.Items.Add(_trayUpdateMenuItem);
                menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                menu.Items.Add(L.T("Keluar ZarkaShell", "Exit ZarkaShell"), null, (s, e) => Dispatcher.Invoke(ExitApp));

                var oldMenu = _trayIcon.ContextMenuStrip;
                _trayIcon.ContextMenuStrip = menu;
                if (oldMenu != null) { try { oldMenu.Dispose(); } catch { } }
                RefreshUpdateNotificationUi();
            }
            catch { }
        }

        public void ExitApp()
        {
            // Restore native Windows desktop icons cleanly when user explicitly exits AuraBar
            try { NativeMethods.SetDesktopIconsVisible(true); } catch { }
            CleanupAndRestore();
            Application.Current.Shutdown();
        }

        private bool _cleanedUp;
        public void CleanupAndRestore()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;

            try { ConfigManager.Save(_cfg); } catch { }
            try { StopWaveSpring(); } catch { }
            try { CancelPendingPreview(); } catch { }
            try { if (_peekTimer != null) _peekTimer.Stop(); } catch { }
            try { _fastTimer.Stop(); } catch { }
            try { _metricsTimer.Stop(); } catch { }
            try { _eqTimer.Stop(); } catch { }
            try { if (_dodgeTimer != null) _dodgeTimer.Stop(); } catch { }
            try { if (_winEventCoalesce != null) _winEventCoalesce.Stop(); } catch { }
            try
            {
                for (int i = 0; i < _winEventHooks.Count; i++)
                    NativeMethods.UnhookWinEvent(_winEventHooks[i]);
                _winEventHooks.Clear();
            }
            catch { }
            try { if (_updateRecurringTimer != null) _updateRecurringTimer.Stop(); } catch { }
            try { if (_hoverPreview != null) _hoverPreview.Close(); } catch { }
            try { if (_livePreview != null) _livePreview.Close(); } catch { }
            try
            {
                for (int i = 0; i < _secondaryBars.Count; i++) _secondaryBars[i].Cleanup();
                _secondaryBars.Clear();
            }
            catch { }
            try { LiquidGlassRenderer.ReleaseWallpaperCache(); } catch { }
            try { if (_desktopWidget != null) { _desktopWidget.Close(); _desktopWidget = null; } } catch { }
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    NativeMethods.UnregisterHotKey(hwnd, HOTKEY_SEARCH_ID);
                    NativeMethods.RemoveClipboardFormatListener(hwnd);
                }
                if (_hwndSource != null) { _hwndSource.RemoveHook(WndProcHook); _hwndSource = null; }
            }
            catch { }
            try { AudioController.ResetAudioCache(); } catch { }
            try { SystemEvents.DisplaySettingsChanged -= OnDisplayChanged; } catch { }
            try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
            try { SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; } catch { }
            try { SystemEvents.SessionEnding -= OnSessionEnding; } catch { }
            try { NativeMethods.SetKeepAwake(false); } catch { }
            try { NativeMethods.UnregisterAppBar(); } catch { }
            try { NativeMethods.SetNativeTaskbarVisible(true); } catch { }
            try
            {
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
            }
            catch { }
        }
    }
}
