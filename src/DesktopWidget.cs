using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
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
    /// <summary>
    /// Full-Presence PhoneBox Obsidian Desktop Dashboard + Vertical Control Deck Rail.
    /// Page 0 (Home): Giant 108px clock + weather (left), large Hero Media/Volume/Focus card (right),
    ///                and 4-card tall live area sparkline strip (CPU, RAM, Network, Storage) below.
    /// Page 1 (Planner): Spacious interactive Agenda & Focus Pomodoro console.
    /// Page 2 (System): Wide 2x2 PhoneBox telemetry view (Processor, Memory & Disks, Network, Power/Session).
    /// Right Rail: Vertical 6-tile tactile Touch Control Deck with glow hover & right-click custom app binding.
    /// </summary>
    public class DesktopWidgetWindow : Window
    {
        private AuraTheme _theme;
        private readonly AppConfig _cfg;
        private readonly SystemMonitor _mon;
        private readonly Action _onHide;
        private readonly Action _onOpenWeather;
        private readonly Action _onOpenCalendar;
        private readonly Action _onOpenStats;
        private readonly Action _onOpenTimer;
        private readonly Func<string> _getTimerDisplay;
        private readonly Func<bool> _isTimerRunning;
        private readonly Action _onToggleTimer;
        private readonly Action<string> _onPinnedChanged;
        private readonly Action<string> _onJunkCleaned;
        private readonly Action<string> _onRefreshAll;

        private WallpaperSurfaceInfo _surface = new WallpaperSurfaceInfo { IsLightRegion = false };
        private int _activePage = 0; // 0 = Home, 1 = Planner, 2 = System
        private bool _draggingVol = false;
        private bool _peekingWallpaper = false;
        private readonly List<Border> _hudSurfaceCards = new List<Border>();

        // Adaptive PhoneBox surface palette
        private Brush _cardBg;
        private Brush _heroMediaBg;
        private Brush _cardBorder;
        private Brush _cardHoverBorder;
        private Brush _trackBg;
        private Brush _inkPrimary;
        private Brush _inkSecondary;
        private Brush _inkMuted;
        private Brush _inkDim;
        private Brush _inkAccent;
        private Brush _accentSoft;
        private DropShadowEffect _cardShadow;
        private DropShadowEffect _heroTextShadow;

        // Frozen semantic PhoneBox metric brushes (zero per-tick allocations!)
        private static readonly Color ColTeal = Color.FromRgb(94, 234, 212);     // CPU (crisp over dark/sunset)
        private static readonly Color ColViolet = Color.FromRgb(196, 181, 253);  // RAM (high-legibility lavender)
        private static readonly Color ColAmber = Color.FromRgb(252, 211, 77);    // Network
        private static readonly Color ColSky = Color.FromRgb(125, 211, 252);     // Storage / Info
        private static readonly Color ColEmerald = Color.FromRgb(52, 211, 153);  // Battery / Online
        private static readonly Color ColRose = Color.FromRgb(244, 114, 182);    // Media source tag
        private static readonly SolidColorBrush BrTeal = FrozenBrush(ColTeal);
        private static readonly SolidColorBrush BrViolet = FrozenBrush(ColViolet);
        private static readonly SolidColorBrush BrAmber = FrozenBrush(ColAmber);
        private static readonly SolidColorBrush BrSky = FrozenBrush(ColSky);
        private static readonly SolidColorBrush BrEmerald = FrozenBrush(ColEmerald);
        private static readonly SolidColorBrush BrRose = FrozenBrush(ColRose);
        private static readonly SolidColorBrush BrDanger = FrozenBrush(Color.FromRgb(248, 113, 113));

        // High-contrast jewel-tone variants for Light wallpapers (Soft Mist Light)
        private static readonly Color ColTealLight = Color.FromRgb(13, 148, 136);
        private static readonly Color ColVioletLight = Color.FromRgb(124, 58, 237);
        private static readonly Color ColAmberLight = Color.FromRgb(217, 119, 6);
        private static readonly Color ColSkyLight = Color.FromRgb(2, 132, 199);
        private static readonly Color ColRoseLight = Color.FromRgb(219, 39, 119);
        private static readonly SolidColorBrush BrTealLight = FrozenBrush(ColTealLight);
        private static readonly SolidColorBrush BrVioletLight = FrozenBrush(ColVioletLight);
        private static readonly SolidColorBrush BrAmberLight = FrozenBrush(ColAmberLight);
        private static readonly SolidColorBrush BrSkyLight = FrozenBrush(ColSkyLight);
        private static readonly SolidColorBrush BrRoseLight = FrozenBrush(ColRoseLight);

        private Color SemTeal { get { return _surface.IsLightRegion ? ColTealLight : ColTeal; } }
        private Color SemViolet { get { return _surface.IsLightRegion ? ColVioletLight : ColViolet; } }
        private Color SemAmber { get { return _surface.IsLightRegion ? ColAmberLight : ColAmber; } }
        private SolidColorBrush SemBrSky { get { return _surface.IsLightRegion ? BrSkyLight : BrSky; } }
        private SolidColorBrush SemBrRose { get { return _surface.IsLightRegion ? BrRoseLight : BrRose; } }

        private GlassFlyoutBase _activeHudFlyout;
        public bool HasActiveFlyout { get { return _activeHudFlyout != null; } }
        private string _lastWeatherIconSig = "";

        private void OpenHudFlyout(GlassFlyoutBase flyout, double left, double top)
        {
            if (_activeHudFlyout != null)
            {
                try { _activeHudFlyout.Close(); } catch { }
                _activeHudFlyout = null;
            }
            _activeHudFlyout = flyout;
            flyout.Closed += (s, e) => { if (_activeHudFlyout == flyout) _activeHudFlyout = null; };
            flyout.ShowNearPoint(left, top, _targetMonitor);
        }

        private void FocusInputBox(TextBox tb)
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero) NativeMethods.SwitchToThisWindow(hwnd, true);
                Activate();
                Keyboard.Focus(tb);
            }
            catch { }
            finally { _mediaRefreshing = false; }
        }

        private static SolidColorBrush FrozenBrush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        private string _lastCompactDiskSig = "";
        private string _lastDetailedDiskSig = "";
        private bool _paintedLoadedWeather = false;
        private bool _paintedLoadedPrayer = false;
        private IntPtr _ownerBarHwnd = IntPtr.Zero;
        private DisplayScreenInfo _barMonitor;
        private DisplayScreenInfo _targetMonitor;
        private double _relLeftDip;
        private double _relTopDip;
        private int _volPollTick = 0;

        public void SetOwnerBarHwnd(IntPtr hwnd, DisplayScreenInfo barMonitor = null)
        {
            _ownerBarHwnd = hwnd;
            _barMonitor = barMonitor;
        }

        private Border _hitRoot;
        private Border _peekPill;
        private Border _dotsCapsule;
        private Grid _pageHost;
        private StackPanel _dotsPanel;
        private Grid _deckRailGrid;
        private Border _shortcutsCard;
        private ScrollViewer _shortcutsScroll;
        private Border _shortcutsPrevBtn;
        private Border _shortcutsNextBtn;
        private StackPanel _shortcutsStrip;
        private TextBlock _shortcutsCountTb;
        private string _shortcutsSig = "";
        private int _shortcutsPollTick = 0;
        private int _lastPendingAgendaCount = -1;

        // Page 0 (Home) live controls
        private TextBlock _statusStripTb;
        private TextBlock _hourTb, _colonTb, _minTb, _secTb, _dateTb;
        private System.Windows.Shapes.Path _weatherIconPath;
        private TextBlock _weatherTempTb, _weatherCondTb, _weatherSubTb;

        private Border _mediaCard;
        private Image _mediaBgImg;
        private Border _mediaBgScrim;
        private Border _mediaArtWrap, _mediaFallbackBadge;
        private Image _mediaArtImg;
        private Ellipse _mediaLiveDot;
        private TextBlock _mediaSourceTb, _mediaTitleTb, _mediaArtistTb, _mediaBadgeGlyph;
        private StackPanel _hudEqPanel;
        private Border[] _hudEqBars;
        private readonly Random _hudEqRng = new Random();
        private Border _mediaSwitchSrcBtn;
        private StackPanel _mediaQuickLaunchPanel;
        private Grid _mediaProgHost;
        private Border _mediaProgFill, _mediaProgThumb;
        private TextBlock _mediaLeftTimeTb, _mediaRightTimeTb;
        private TextBlock _mediaPlayGlyph;
        private Border _mediaPrevBtn, _mediaNextBtn;
        private Border _volTrack, _volFill, _volThumb;
        private TextBlock _volGlyph, _volNumTb;
        private bool _hasActiveMedia;
        private bool _mediaIsPlaying;
        private bool _mediaCanSeek;
        private bool _draggingSeek;
        private TimeSpan _mediaBasePos = TimeSpan.Zero;
        private TimeSpan _mediaDuration = TimeSpan.Zero;
        private DateTimeOffset _mediaTimelineRef = DateTimeOffset.MinValue;
        private Color? _lastMediaAccent;
        private int _mediaPollTick;
        private bool _mediaRefreshing;
        private DispatcherTimer _quickMediaTimer;

        // Home bottom 4 sparkline cards
        private TextBlock _homeCpuValTb, _homeCpuSubTb;
        private Polyline _homeCpuLine;
        private Polygon _homeCpuArea;
        private TextBlock _homeRamValTb, _homeRamSubTb;
        private Polyline _homeRamLine;
        private Polygon _homeRamArea;
        private TextBlock _homeNetValTb, _homeNetSubTb;
        private Polyline _homeNetLine;
        private Polygon _homeNetArea;
        private StackPanel _homeDiskPanel;
        private TextBlock _homeAgendaHintTb;

        // Page 1 (Planner) live controls
        private TextBlock _planAgendaHeaderTb;
        private DispatcherTimer _scratchSaveTimer;
        private StackPanel _planAgendaList;
        private string _planAgendaSig = "";
        private TextBlock _planFocusBigTb, _planFocusSubTb, _planFocusPlayGlyph, _planSessionTb;

        // Page 2 (System) live controls
        private TextBlock _sysCpuValTb, _sysCpuModelTb, _sysCpuTempTb, _sysGpuValTb, _sysGpuModelTb;
        private Polyline _sysCpuLine;
        private Polygon _sysCpuArea;
        private TextBlock _sysRamValTb, _sysUptimeTb;
        private Border _sysRamFill;
        private StackPanel _sysDisksPanel;
        private TextBlock _sysNetDownTb, _sysNetUpTb;
        private Polyline _sysNetDownLine, _sysNetUpLine;
        private Polygon _sysNetDownArea;
        private TextBlock _sysBatValTb, _sysBatSubTb, _sysScreenTimeTb;

        private DispatcherTimer _timer;
        private bool _placingHud;
        private readonly CultureInfo _idCulture = CultureInfo.GetCultureInfo("id-ID");
        private string _lastHourStr = "";
        private string _lastMinStr = "";
        private string _lastDateStr = "";
        private string _lastStatusStripStr = "";
        private const double DeckRailWidth = 84;
        private const double DeckRailGap = 16;

        private void GetSafeDesktopZoneDip(DisplayScreenInfo mon, out double safeLeft, out double safeTop, out double safeWidth, out double safeHeight)
        {
            if (mon == null) mon = MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
            double sw = mon != null ? mon.WidthDip : SystemParameters.PrimaryScreenWidth;
            double sh = mon != null ? mon.HeightDip : SystemParameters.PrimaryScreenHeight;
            double dpi = (mon != null && mon.DpiScale > 0) ? mon.DpiScale : 1.0;

            double trayLeft = 0, trayTop = 0, trayRight = 0, trayBottom = 0;
            if (mon != null && (_cfg == null || !_cfg.HideNativeTaskbar))
            {
                trayLeft = Math.Max(0, (mon.WorkingAreaPx.Left - mon.BoundsPx.Left) / dpi);
                trayTop = Math.Max(0, (mon.WorkingAreaPx.Top - mon.BoundsPx.Top) / dpi);
                trayRight = Math.Max(0, (mon.BoundsPx.Right - mon.WorkingAreaPx.Right) / dpi);
                trayBottom = Math.Max(0, (mon.BoundsPx.Bottom - mon.WorkingAreaPx.Bottom) / dpi);
            }

            string barPos = _cfg != null ? _cfg.Position : "Bottom";
            double barTopReserve = (barPos == "Top") ? 76.0 : 18.0;
            double barBottomReserve = (barPos != "Top") ? 74.0 : 18.0;

            safeLeft = trayLeft;
            safeTop = trayTop + barTopReserve;
            double safeRight = sw - trayRight;
            double safeBottom = sh - trayBottom - barBottomReserve;
            safeWidth = Math.Max(460.0, safeRight - safeLeft);
            safeHeight = Math.Max(280.0, safeBottom - safeTop);
        }

        private double HudScaleFactor
        {
            get
            {
                int p = (_cfg != null && _cfg.HudScalePercent >= 80 && _cfg.HudScalePercent <= 115) ? _cfg.HudScalePercent : 100;
                return p / 100.0;
            }
        }

        private bool HasAnyHomeStatCard
        {
            get
            {
                if (_cfg == null) return true;
                return _cfg.ShowHudStats && (_cfg.ShowHudCpuCard || _cfg.ShowHudRamCard || _cfg.ShowHudNetCard || _cfg.ShowHudStorageCard);
            }
        }

        private int VisibleHomeStatCardCount
        {
            get
            {
                if (_cfg == null) return 4;
                if (!_cfg.ShowHudStats) return 0;
                int n = 0;
                if (_cfg.ShowHudCpuCard) n++;
                if (_cfg.ShowHudRamCard) n++;
                if (_cfg.ShowHudNetCard) n++;
                if (_cfg.ShowHudStorageCard) n++;
                return n;
            }
        }

        private double ShortcutShelfHeight
        {
            get
            {
                var mon = _targetMonitor ?? MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
                double safeLeft, safeTop, safeW, safeH;
                GetSafeDesktopZoneDip(mon, out safeLeft, out safeTop, out safeW, out safeH);
                double baseH = safeH < 660.0 ? 84.0 : 92.0;
                double s = Math.Max(0.88, Math.Min(1.06, HudScaleFactor));
                return Math.Round(baseH * s);
            }
        }

        private double MainStageHeight
        {
            get
            {
                var mon = _targetMonitor ?? MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
                double safeLeft, safeTop, safeW, safeH;
                GetSafeDesktopZoneDip(mon, out safeLeft, out safeTop, out safeW, out safeH);

                bool hasShelf = _cfg == null || _cfg.ShowHudShortcutsShelf;
                double shelfReserve = hasShelf ? (ShortcutShelfHeight + 12.0) : 0.0;
                double dotsReserve = hasShelf ? 46.0 : 38.0;
                double maxFit = Math.Max(230.0, Math.Round(safeH - dotsReserve - shelfReserve - 16.0));
                double scale = HudScaleFactor;
                if (_activePage == 0 && !HasAnyHomeStatCard)
                {
                    double compactH = Math.Round(Math.Min(308.0, Math.Max(214.0, safeH * 0.46 * scale)));
                    return Math.Min(compactH, maxFit);
                }
                double ideal = Math.Round(Math.Min(480.0, Math.Max(240.0, safeH * 0.69 * scale)));
                return Math.Min(ideal, maxFit);
            }
        }

        public DesktopWidgetWindow(
            AuraTheme theme,
            AppConfig cfg,
            SystemMonitor monitor,
            Action onHide,
            Action onOpenWeather = null,
            Action onOpenCalendar = null,
            Action onOpenStats = null,
            Action onOpenTimer = null,
            Func<string> getTimerDisplay = null,
            Func<bool> isTimerRunning = null,
            Action onToggleTimer = null,
            Action<string> onPinnedChanged = null,
            Action<string> onJunkCleaned = null,
            Action<string> onRefreshAll = null)
        {
            _theme = theme;
            _cfg = cfg;
            _mon = monitor;
            _onHide = onHide;
            _onOpenWeather = onOpenWeather;
            _onOpenCalendar = onOpenCalendar;
            _onOpenStats = onOpenStats;
            _onOpenTimer = onOpenTimer;
            _getTimerDisplay = getTimerDisplay;
            _isTimerRunning = isTimerRunning;
            _onToggleTimer = onToggleTimer;
            _onPinnedChanged = onPinnedChanged;
            _onJunkCleaned = onJunkCleaned;
            _onRefreshAll = onRefreshAll;

            Title = "ZarkaShell Wallpaper HUD";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = false;
            SizeToContent = SizeToContent.Height;
            Width = ComputeDashboardWidth();
            Background = Brushes.Transparent;
            FontFamily = UiHelpers.UiFont;
            _activePage = Math.Max(0, Math.Min(2, _cfg != null ? _cfg.DefaultHudPage : 0));

            PlaceInitial();
            AnalyzeSurface();
            BuildShell();

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                ex &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex);

                // Own HUD to Progman/SHELLDLL_DefView host so Win+D (Show Desktop) keeps it visible!
                NativeMethods.AttachToDesktopLayer(hwnd);

                var src = HwndSource.FromHwnd(hwnd);
                if (src != null)
                {
                    src.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                    {
                        const int WM_SYSCOMMAND = 0x0112;
                        const int SC_MINIMIZE = 0xF020;
                        const int WM_DPICHANGED = 0x02E0;
                        if (msg == WM_SYSCOMMAND && ((wParam.ToInt64() & 0xFFF0) == SC_MINIMIZE))
                        {
                            handled = true;
                            return IntPtr.Zero;
                        }
                        if (msg == WM_DPICHANGED)
                        {
                            Dispatcher.BeginInvoke(new Action(() => ApplyTheme(_theme)));
                        }
                        return IntPtr.Zero;
                    });
                }
            };
            StateChanged += (s, e) =>
            {
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            };
            SizeChanged += (s, e) =>
            {
                if (IsLoaded && !_placingHud && Math.Abs(e.NewSize.Height - e.PreviousSize.Height) > 2.0)
                    PlaceInitial();
            };
            Loaded += (s, e) =>
            {
                PlaceInitial();
                NativeMethods.AttachToDesktopLayer(new WindowInteropHelper(this).Handle);
                Tick(true);
                RefreshMediaAsync();
            };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (s, e) => Tick(false);
            _timer.Start();
            Closed += (s, e) =>
            {
                if (_timer != null) _timer.Stop();
                if (_activeHudFlyout != null) { try { _activeHudFlyout.Close(); } catch { } _activeHudFlyout = null; }
                if (_scratchSaveTimer != null && _scratchSaveTimer.IsEnabled)
                {
                    _scratchSaveTimer.Stop();
                    ConfigManager.Save(_cfg);
                }
            };

            Tick(true);
        }

        private double ComputeDashboardWidth()
        {
            var mon = _targetMonitor ?? MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
            double safeLeft, safeTop, safeW, safeH;
            GetSafeDesktopZoneDip(mon, out safeLeft, out safeTop, out safeW, out safeH);
            double minW = Math.Min(560.0, Math.Max(420.0, safeW - 24.0));
            double scale = HudScaleFactor;
            double maxCap = scale > 1.04 ? Math.Min(1520.0, safeW - 20.0) : Math.Min(1360.0, safeW - 32.0);
            double target = Math.Round(safeW * 0.90 * scale);
            return Math.Round(Math.Min(maxCap, Math.Max(minW, target)));
        }

        private double MainStageWidth
        {
            get
            {
                bool hasRail = _cfg == null || _cfg.ShowHudDeckRail;
                double railReserve = hasRail ? (DeckRailWidth + DeckRailGap) : 0;
                return Math.Max(460, Width - railReserve - 14);
            }
        }

        private double GetDpiScale()
        {
            return MonitorManager.GetWindowDpiScale(this, _targetMonitor);
        }

        internal class HudLayoutSmokeResult
        {
            public double SafeWidth { get; set; }
            public double SafeHeight { get; set; }
            public double DashboardWidth { get; set; }
            public double MainStageHeight { get; set; }
            public double MeasuredWidth { get; set; }
            public double MeasuredHeight { get; set; }
            public double ClockHeight { get; set; }
            public double StatusStripHeight { get; set; }
        }

        internal static HudLayoutSmokeResult RunLayoutSmokeCheck(AppConfig cfg, DisplayScreenInfo mon, int pageIndex)
        {
            var theme = AuraTheme.Get(cfg.Theme, cfg.AccentHex, cfg.OpacityPercent);
            var monitor = new SystemMonitor();
            monitor.UpdateMetrics();
            var win = new DesktopWidgetWindow(theme, cfg, monitor, () => { });
            try
            {
                if (win._timer != null) win._timer.Stop();
                win._targetMonitor = mon;
                win._barMonitor = mon;
                win._activePage = pageIndex;

                double safeLeft, safeTop, safeW, safeH;
                win.GetSafeDesktopZoneDip(mon, out safeLeft, out safeTop, out safeW, out safeH);

                win.Width = win.ComputeDashboardWidth();
                win.BuildShell();
                win.Tick(true);

                var root = win._hitRoot;
                root.Measure(new Size(win.Width, double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, win.Width, root.DesiredSize.Height));

                return new HudLayoutSmokeResult
                {
                    SafeWidth = safeW,
                    SafeHeight = safeH,
                    DashboardWidth = win.Width,
                    MainStageHeight = win.MainStageHeight,
                    MeasuredWidth = root.DesiredSize.Width,
                    MeasuredHeight = root.DesiredSize.Height,
                    ClockHeight = win._hourTb != null ? win._hourTb.DesiredSize.Height : 0,
                    StatusStripHeight = win._statusStripTb != null ? win._statusStripTb.DesiredSize.Height : 0
                };
            }
            finally
            {
                if (win._timer != null) win._timer.Stop();
                if (win._scratchSaveTimer != null) win._scratchSaveTimer.Stop();
            }
        }

        private void AnalyzeSurface()
        {
            var mon = _targetMonitor ?? MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
            double dpi = mon != null ? mon.DpiScale : GetDpiScale();
            double hEst = ActualHeight > 180 ? ActualHeight : 520;
            _surface = LiquidGlassRenderer.AnalyzeRegion(_relLeftDip, _relTopDip, Width, hEst, dpi, dpi, mon != null ? (System.Drawing.Rectangle?)mon.BoundsPx : null);

            double hudOp = Math.Max(5, Math.Min(95, _cfg.HudOpacityPercent)) / 100.0;
            bool lowOp = hudOp < 0.45;
            Color ac = _theme.AccentColor;

            if (!_theme.UseGlassBackdrop && _theme.HudCardBg != null)
            {
                // Solid / Matte / Developer / Neon theme: preserve palette RGB while honoring live HUD transparency so custom wallpapers shine through!
                _surface.IsLightRegion = !_theme.IsDark;
                var scb = _theme.HudCardBg as SolidColorBrush;
                if (scb != null)
                {
                    Color bc = scb.Color;
                    byte aTop = (byte)Math.Max(14, Math.Min(245, Math.Round(255.0 * hudOp)));
                    byte aBot = (byte)Math.Max(18, Math.Min(250, Math.Round(255.0 * Math.Min(1.0, hudOp + 0.05))));
                    var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                    bg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, bc.R, bc.G, bc.B), 0.0));
                    bg.GradientStops.Add(new GradientStop(Color.FromArgb(aBot, bc.R, bc.G, bc.B), 1.0));
                    bg.Freeze();
                    _cardBg = bg;
                    _heroMediaBg = bg;
                }
                else
                {
                    _cardBg = _theme.HudCardBg;
                    _heroMediaBg = _theme.HudCardBg;
                }
                _cardBorder = _theme.HudCardBorder ?? _theme.BorderStroke;
                _cardHoverBorder = _theme.Accent;
                _trackBg = _theme.HudTrackBg ?? _theme.PillBg;
                _inkPrimary = _theme.TextPrimary;
                _inkSecondary = _theme.TextSecondary;
                _inkMuted = _theme.IsDark ? AuraTheme.BrushFromHex("#94A3B8") : AuraTheme.BrushFromHex("#78716C");
                _inkDim = _theme.IsDark ? AuraTheme.BrushFromHex("#475569") : AuraTheme.BrushFromHex("#A8A29E");
                _cardShadow = new DropShadowEffect
                {
                    BlurRadius = _theme.IsDark ? 18 : 14,
                    ShadowDepth = 4,
                    Direction = 270,
                    Opacity = (_theme.IsDark ? 0.34 : 0.10) * Math.Max(0.35, hudOp),
                    Color = Colors.Black
                };
                _cardShadow.Freeze();
            }
            else if (_surface.IsLightRegion)
            {
                byte aTop = (byte)Math.Max(20, Math.Min(236, Math.Round(248.0 * hudOp)));
                byte aBot = (byte)Math.Max(16, Math.Min(224, Math.Round(226.0 * hudOp)));
                var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, 255, 255, 255), 0.0));
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(aBot, 241, 245, 249), 1.0));
                bg.Freeze();
                _cardBg = bg;
                _heroMediaBg = bg;
                _cardBorder = AuraTheme.BrushFromHex(lowOp ? "#D8FFFFFF" : "#CCFFFFFF");
                _cardHoverBorder = _theme.Accent;
                _trackBg = AuraTheme.BrushFromHex("#220F172A");
                _inkPrimary = AuraTheme.BrushFromHex("#0F172A");
                _inkSecondary = AuraTheme.BrushFromHex("#1E293B");
                _inkMuted = AuraTheme.BrushFromHex("#475569");
                _inkDim = AuraTheme.BrushFromHex("#64748B");
                _cardShadow = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Direction = 270, Opacity = 0.12 * Math.Max(0.4, hudOp), Color = Colors.Black };
                _cardShadow.Freeze();
            }
            else
            {
                byte aTop = (byte)Math.Max(58, Math.Min(234, Math.Round(42.0 + 198.0 * hudOp)));
                byte aBot = (byte)Math.Max(78, Math.Min(246, Math.Round(60.0 + 194.0 * hudOp)));
                var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, 14, 17, 27), 0.0));
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(aBot, 9, 11, 19), 1.0));
                bg.Freeze();
                _cardBg = bg;
                _heroMediaBg = CreateHeroMediaBrush(_lastMediaAccent);
                _cardBorder = AuraTheme.BrushFromHex(lowOp ? "#34FFFFFF" : "#22FFFFFF");
                _cardHoverBorder = AuraTheme.BrushFromHex("#52FFFFFF");
                _trackBg = AuraTheme.BrushFromHex("#2EFFFFFF");
                _inkPrimary = AuraTheme.BrushFromHex("#F8FAFC");
                _inkSecondary = AuraTheme.BrushFromHex("#E2E8F0");
                _inkMuted = AuraTheme.BrushFromHex("#CBD5E1");
                _inkDim = AuraTheme.BrushFromHex("#94A3B8");
                _cardShadow = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.38 * Math.Max(0.4, hudOp), Color = Colors.Black };
                _cardShadow.Freeze();
            }

            _heroTextShadow = new DropShadowEffect
            {
                BlurRadius = _surface.IsLightRegion ? 8 : 14,
                ShadowDepth = 1.5,
                Direction = 270,
                Opacity = _surface.IsLightRegion ? 0.45 : 0.78,
                Color = _surface.IsLightRegion ? Colors.White : Colors.Black
            };
            _heroTextShadow.Freeze();

            var ab = new SolidColorBrush(ac); ab.Freeze();
            _inkAccent = ab;
            var asoft = new SolidColorBrush(Color.FromArgb(48, ac.R, ac.G, ac.B)); asoft.Freeze();
            _accentSoft = asoft;
        }

        private Brush CreateHeroMediaBrush(Color? dominant)
        {
            if (!_theme.UseGlassBackdrop && _theme.HudCardBg != null) return _cardBg;
            if (_surface.IsLightRegion) return _cardBg;
            double hudOp = Math.Max(5, Math.Min(95, _cfg.HudOpacityPercent)) / 100.0;
            byte a0 = (byte)Math.Max(20, Math.Min(236, Math.Round(245.0 * hudOp)));
            byte a1 = (byte)Math.Max(26, Math.Min(246, Math.Round(255.0 * hudOp)));
            var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            if (dominant.HasValue)
            {
                var c = dominant.Value;
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(a0, (byte)(18 + c.R / 5), (byte)(18 + c.G / 5), (byte)(26 + c.B / 5)), 0.0));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(a1, (byte)(13 + c.R / 10), (byte)(14 + c.G / 10), (byte)(22 + c.B / 10)), 1.0));
            }
            else
            {
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(a0, 22, 20, 34), 0.0));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(a1, 12, 14, 24), 1.0));
            }
            lg.Freeze();
            return lg;
        }

        public void UpdateTintOnly(AuraTheme theme)
        {
            _theme = theme;
            AnalyzeSurface();
            for (int i = 0; i < _hudSurfaceCards.Count; i++)
            {
                var c = _hudSurfaceCards[i];
                if (c != null)
                {
                    c.Background = _cardBg;
                    c.BorderBrush = _cardBorder;
                }
            }
            if (_mediaCard != null)
            {
                _mediaCard.Background = _heroMediaBg;
                _mediaCard.BorderBrush = _cardBorder;
                UpdateMediaCardClarity();
            }
            RenderPageDots();
        }

        private void UpdateMediaCardClarity()
        {
            double hudOp = Math.Max(5, Math.Min(95, _cfg.HudOpacityPercent)) / 100.0;
            if (_mediaBgImg != null)
            {
                double baseImgOp = _surface.IsLightRegion ? 0.34 : 0.56;
                _mediaBgImg.Opacity = Math.Max(0.14, baseImgOp * Math.Min(1.0, hudOp + 0.22));
            }
            if (_mediaBgScrim != null)
            {
                var scrimBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                if (_surface.IsLightRegion)
                {
                    byte a0 = (byte)Math.Max(28, Math.Min(210, Math.Round(215.0 * hudOp)));
                    byte a1 = (byte)Math.Max(42, Math.Min(230, Math.Round(240.0 * hudOp)));
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(a0, 255, 255, 255), 0.0));
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(a1, 241, 245, 249), 1.0));
                }
                else
                {
                    byte a0 = (byte)Math.Max(24, Math.Min(185, Math.Round(180.0 * hudOp)));
                    byte a1 = (byte)Math.Max(42, Math.Min(228, Math.Round(235.0 * hudOp)));
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(a0, 10, 12, 20), 0.0));
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(a1, 8, 10, 16), 1.0));
                }
                scrimBrush.Freeze();
                _mediaBgScrim.Background = scrimBrush;
            }
        }

        public void ApplyTheme(AuraTheme theme)
        {
            _theme = theme;
            _planAgendaSig = "";
            _lastHourStr = ""; _lastMinStr = ""; _lastDateStr = ""; _lastStatusStripStr = "";
            _targetMonitor = MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
            Width = ComputeDashboardWidth();
            PlaceInitial();
            AnalyzeSurface();
            BuildShell();
            Tick(true);
            RefreshMediaAsync();
        }

        public void ResetPosition()
        {
            _cfg.DesktopWidgetLeft = -1;
            _cfg.DesktopWidgetTop = -1;
            ConfigManager.Save(_cfg);
            PlaceInitial();
            ApplyTheme(_theme);
        }

        private void PlaceInitial()
        {
            if (_placingHud) return;
            _placingHud = true;
            try
            {
                _targetMonitor = MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
                double sw = _targetMonitor.WidthDip;
                double sh = _targetMonitor.HeightDip;
                double dpi = _targetMonitor.DpiScale > 0 ? _targetMonitor.DpiScale : 1.0;

                double safeLeft, safeTop, safeW, safeH;
                GetSafeDesktopZoneDip(_targetMonitor, out safeLeft, out safeTop, out safeW, out safeH);

                double desiredW = ComputeDashboardWidth();
                if (Math.Abs(Width - desiredW) > 1.0) Width = desiredW;

                double shelfH = (_cfg.ShowHudShortcutsShelf) ? (ShortcutShelfHeight + 10.0) : 0.0;
                double estTotalH = MainStageHeight + (_cfg.ShowHudShortcutsShelf ? 42.0 : 34.0) + shelfH;
                double totalH = (ActualHeight > 60.0 && ActualHeight < sh) ? ActualHeight : estTotalH;

                double left = safeLeft + Math.Round((safeW - Width) / 2.0);
                double top = safeTop + Math.Round(Math.Max(6.0, (safeH - totalH) * 0.50));

                double maxLeft = Math.Max(safeLeft + 12.0, safeLeft + safeW - Width - 12.0);
                double maxTop = Math.Max(safeTop, safeTop + safeH - totalH);

                _relLeftDip = Math.Max(safeLeft + 12.0, Math.Min(maxLeft, left));
                _relTopDip = Math.Max(safeTop, Math.Min(maxTop, top));

                int physLeft = _targetMonitor.BoundsPx.Left + (int)Math.Round(_relLeftDip * dpi);
                int physTop = _targetMonitor.BoundsPx.Top + (int)Math.Round(_relTopDip * dpi);
                MonitorManager.MoveWindowPhysical(this, physLeft, physTop);
            }
            finally
            {
                _placingHud = false;
            }
        }

        private Border CreatePhoneBoxCard(UIElement child, Action onClick = null, string tooltip = null, Thickness? padding = null, double radius = 22, Brush customBg = null, Color? frameAccent = null)
        {
            string frameStyle = ConfigManager.NormalizeCardFrameStyle(_cfg != null ? _cfg.CardFrameStyle : "None");
            bool hasChamferFrame = (frameStyle == "OrnamentalGold" || frameStyle == "CyberHud");
            bool hasAnyFrame = (frameStyle != "None");

            var hoverScale = new ScaleTransform(1.0, 1.0);
            Thickness pad = padding ?? new Thickness(18, 16, 18, 16);

            UIElement cardContent;
            OrnamentalFrameOverlay overlay = null;
            if (hasAnyFrame)
            {
                var layered = new Grid();
                layered.Children.Add(new Border { Padding = pad, Child = child });
                overlay = new OrnamentalFrameOverlay
                {
                    FrameStyle = frameStyle,
                    AccentColor = frameAccent ?? _theme.AccentColor,
                    CornerRadius = hasChamferFrame ? Math.Min(10, radius) : radius,
                    IsLightSurface = _surface.IsLightRegion
                };
                layered.Children.Add(overlay);
                cardContent = layered;
            }
            else
            {
                cardContent = child;
            }

            var card = new Border
            {
                Background = customBg ?? _cardBg,
                BorderBrush = hasChamferFrame ? Brushes.Transparent : _cardBorder,
                BorderThickness = new Thickness(hasChamferFrame ? 0 : 1),
                CornerRadius = new CornerRadius(hasChamferFrame ? Math.Min(12, radius) : radius),
                Padding = hasAnyFrame ? new Thickness(0) : pad,
                Effect = _cardShadow,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = hoverScale,
                Child = cardContent
            };
            if (customBg == null) _hudSurfaceCards.Add(card);
            if (!string.IsNullOrEmpty(tooltip)) card.ToolTip = tooltip;
            if (onClick != null)
            {
                card.Cursor = Cursors.Hand;
                card.MouseEnter += (s, e) =>
                {
                    if (!hasChamferFrame) card.BorderBrush = _cardHoverBorder;
                    if (overlay != null) overlay.IsHighlighted = true;
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    hoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.012, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
                    hoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.012, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
                };
                card.MouseLeave += (s, e) =>
                {
                    if (!hasChamferFrame) card.BorderBrush = _cardBorder;
                    if (overlay != null) overlay.IsHighlighted = false;
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    hoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
                    hoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
                };
                card.MouseLeftButtonDown += (s, e) => e.Handled = true;
                card.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            }
            return card;
        }

        private void BuildShell()
        {
            _hudSurfaceCards.Clear();
            _peekingWallpaper = false;
            var outer = new StackPanel { Margin = new Thickness(8, 6, 8, 6) };

            // Upper Split: [ Wide PhoneBox 3-Page Stage ] + [ Optional Right Vertical Control Deck Rail ]
            bool showRail = _cfg.ShowHudDeckRail;
            var splitGrid = new Grid { Height = MainStageHeight };
            splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (showRail)
            {
                splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DeckRailGap) });
                splitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(DeckRailWidth) });
            }

            _pageHost = new Grid { Height = MainStageHeight };
            Grid.SetColumn(_pageHost, 0);
            splitGrid.Children.Add(_pageHost);

            if (showRail)
            {
                _deckRailGrid = BuildControlDeckRail();
                Grid.SetColumn(_deckRailGrid, 2);
                splitGrid.Children.Add(_deckRailGrid);
            }
            else
            {
                _deckRailGrid = null;
            }

            outer.Children.Add(splitGrid);

            // PhoneBox-style page indicator dots + quick controls inside a unified frosted pill capsule
            var dotsWrap = new Grid { Margin = new Thickness(0, 10, showRail ? (DeckRailWidth + DeckRailGap) : 0, _cfg.ShowHudShortcutsShelf ? 10 : 4) };
            _dotsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            string navFrameStyle = ConfigManager.NormalizeCardFrameStyle(_cfg != null ? _cfg.CardFrameStyle : "None");
            bool navHasFrame = navFrameStyle != "None";
            UIElement navChild = _dotsPanel;
            if (navHasFrame)
            {
                var navLayers = new Grid();
                navLayers.Children.Add(new Border { Padding = new Thickness(8, 3, 8, 3), Child = _dotsPanel });
                navLayers.Children.Add(new OrnamentalFrameOverlay
                {
                    FrameStyle = navFrameStyle,
                    AccentColor = _theme.AccentColor,
                    IsCapsule = true,
                    CornerRadius = 15,
                    IsLightSurface = _surface.IsLightRegion
                });
                navChild = navLayers;
            }
            _dotsCapsule = new Border
            {
                Background = _cardBg,
                BorderBrush = navHasFrame ? Brushes.Transparent : _cardBorder,
                BorderThickness = new Thickness(navHasFrame ? 0 : 1),
                CornerRadius = new CornerRadius(15),
                Padding = navHasFrame ? new Thickness(0) : new Thickness(5, 3, 5, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = Cursors.Hand,
                Effect = _cardShadow,
                Child = navChild
            };
            _dotsCapsule.MouseWheel += (s, e) =>
            {
                e.Handled = true;
                SwitchPage((_activePage + (e.Delta < 0 ? 1 : 2)) % 3);
            };
            _hudSurfaceCards.Add(_dotsCapsule);
            dotsWrap.Children.Add(_dotsCapsule);
            outer.Children.Add(dotsWrap);

            // Bottom Horizontal Desktop Shortcuts Glass Shelf (optional via ShowHudShortcutsShelf)
            if (_cfg.ShowHudShortcutsShelf)
            {
                _shortcutsCard = BuildDesktopShortcutsShelf();
                outer.Children.Add(_shortcutsCard);
            }
            else
            {
                _shortcutsCard = null;
            }

            _hitRoot = new Border
            {
                Background = Brushes.Transparent,
                Child = outer
            };
            _hitRoot.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (_peekingWallpaper && (_peekPill == null || !_peekPill.IsMouseOver))
                {
                    SetWallpaperPeek(false);
                }
            };

            Content = _hitRoot;
            _shortcutsSig = "";
            RenderActivePage();
            RenderPageDots();
            Dispatcher.BeginInvoke(new Action(() => RefreshDesktopShortcuts(true)), DispatcherPriority.Background);
        }

        // =========================================================================
        // BOTTOM ZONE: HORIZONTAL DESKTOP SHORTCUTS GLASS SHELF (Above AuraBar!)
        // =========================================================================
        private Border BuildDesktopShortcutsShelf()
        {
            var dock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };

            // Left compact header badge: PINTASAN / SHORTCUTS (N) + open Desktop folder icon
            var leftMeta = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 12, 0),
                Width = 86
            };
            leftMeta.Children.Add(new TextBlock
            {
                Text = L.T("PINTASAN", "SHORTCUTS"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = SemBrSky
            });

            var subRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            _shortcutsCountTb = new TextBlock
            {
                Text = L.T("0 item", "0 items"),
                FontSize = 11,
                FontWeight = FontWeights.Medium,
                Foreground = _inkMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            var openDirGlyph = UiHelpers.CreateGlyph("\uE8B7", 11.5, _inkMuted);
            openDirGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            var openDirBtn = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = Brushes.Transparent,
                Margin = new Thickness(5, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Buka Folder Desktop", "Open Desktop Folder"),
                Child = new Grid { Children = { openDirGlyph } }
            };
            openDirBtn.MouseEnter += (s, e) => { openDirBtn.Background = _trackBg; openDirGlyph.Foreground = _inkPrimary; };
            openDirBtn.MouseLeave += (s, e) => { openDirBtn.Background = Brushes.Transparent; openDirGlyph.Foreground = _inkMuted; };
            openDirBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            openDirBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) + "\"") { UseShellExecute = true }); } catch { }
            };
            subRow.Children.Add(_shortcutsCountTb);
            subRow.Children.Add(openDirBtn);
            leftMeta.Children.Add(subRow);

            DockPanel.SetDock(leftMeta, Dock.Left);
            dock.Children.Add(leftMeta);

            // Subtle vertical divider between label and shortcut tiles
            var vDiv = new Border
            {
                Width = 1,
                Height = 42,
                Background = _cardBorder,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(vDiv, Dock.Left);
            dock.Children.Add(vDiv);

            // Optional horizontal scroll chevrons (auto-shown only when shortcuts overflow!)
            _shortcutsPrevBtn = CreateShelfScrollButton("\uE76B", L.T("Geser kiri", "Scroll left"), () =>
            {
                if (_shortcutsScroll != null)
                    _shortcutsScroll.ScrollToHorizontalOffset(Math.Max(0, _shortcutsScroll.HorizontalOffset - 220));
            });
            _shortcutsPrevBtn.Margin = new Thickness(0, 0, 4, 0);
            _shortcutsPrevBtn.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_shortcutsPrevBtn, Dock.Left);
            dock.Children.Add(_shortcutsPrevBtn);

            _shortcutsNextBtn = CreateShelfScrollButton("\uE76C", L.T("Geser kanan", "Scroll right"), () =>
            {
                if (_shortcutsScroll != null)
                    _shortcutsScroll.ScrollToHorizontalOffset(Math.Min(_shortcutsScroll.ScrollableWidth, _shortcutsScroll.HorizontalOffset + 220));
            });
            _shortcutsNextBtn.Margin = new Thickness(4, 0, 0, 0);
            _shortcutsNextBtn.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_shortcutsNextBtn, Dock.Right);
            dock.Children.Add(_shortcutsNextBtn);

            // Horizontal shortcut strip with wheel-to-horizontal scroll when many shortcuts exist
            _shortcutsStrip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _shortcutsScroll = new ScrollViewer
            {
                Content = _shortcutsStrip,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            _shortcutsScroll.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                _shortcutsScroll.ScrollToHorizontalOffset(_shortcutsScroll.HorizontalOffset - e.Delta * 0.65);
            };
            _shortcutsScroll.ScrollChanged += (s, e) => UpdateShortcutsScrollButtons();
            dock.Children.Add(_shortcutsScroll);

            var card = CreatePhoneBoxCard(dock, null, null, new Thickness(14, 6, 14, 6), 20);
            card.Height = ShortcutShelfHeight;
            return card;
        }

        private Border CreateShelfScrollButton(string glyph, string tip, Action onClick)
        {
            var g = UiHelpers.CreateGlyph(glyph, 11.5, _inkSecondary);
            g.HorizontalAlignment = HorizontalAlignment.Center;
            g.VerticalAlignment = VerticalAlignment.Center;
            var btn = new Border
            {
                Width = 24,
                Height = 44,
                CornerRadius = new CornerRadius(10),
                Background = _trackBg,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = tip,
                Child = new Grid { Children = { g } }
            };
            btn.MouseEnter += (s, e) => { btn.BorderBrush = _cardHoverBorder; g.Foreground = _inkPrimary; };
            btn.MouseLeave += (s, e) => { btn.BorderBrush = _cardBorder; g.Foreground = _inkSecondary; };
            btn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            btn.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (onClick != null) onClick(); };
            return btn;
        }

        private void UpdateShortcutsScrollButtons()
        {
            if (_shortcutsScroll == null || _shortcutsPrevBtn == null || _shortcutsNextBtn == null) return;
            bool overflows = _shortcutsScroll.ScrollableWidth > 4.0;
            _shortcutsPrevBtn.Visibility = overflows ? Visibility.Visible : Visibility.Collapsed;
            _shortcutsNextBtn.Visibility = overflows ? Visibility.Visible : Visibility.Collapsed;
            if (overflows)
            {
                _shortcutsPrevBtn.Opacity = _shortcutsScroll.HorizontalOffset > 2.0 ? 1.0 : 0.35;
                _shortcutsNextBtn.Opacity = _shortcutsScroll.HorizontalOffset < (_shortcutsScroll.ScrollableWidth - 2.0) ? 1.0 : 0.35;
            }
        }

        public void RefreshShortcutsExternal()
        {
            RefreshDesktopShortcuts(true);
        }

        private void RefreshDesktopShortcuts(bool force)
        {
            if (_shortcutsStrip == null) return;
            var entries = NativeMethods.GetDesktopShortcutEntries();
            string sig = string.Join("|", entries.Select(e => e.IsRecycleBin ? (e.FullPath + "#" + e.RecycleBinItems + "#" + e.RecycleBinBytes) : e.FullPath));
            if (!force && sig == _shortcutsSig) return;
            _shortcutsSig = sig;

            if (_shortcutsCountTb != null)
                _shortcutsCountTb.Text = entries.Count + (L.IsEn ? (entries.Count == 1 ? " item" : " items") : " item");

            _shortcutsStrip.Children.Clear();

            if (entries.Count == 0)
            {
                _shortcutsStrip.Children.Add(new TextBlock
                {
                    Text = L.T("Belum ada pintasan di Desktop — klik ikon folder di kiri untuk menambah.", "No Desktop shortcuts yet — click the folder icon on the left to add."),
                    FontSize = 12,
                    Foreground = _inkMuted,
                    VerticalAlignment = VerticalAlignment.Center
                });
                UpdateShortcutsScrollButtons();
                return;
            }

            // Fit up to 10 items evenly with zero cutoff; enable smooth horizontal scroll + chevrons when denser!
            double availStripW = Math.Max(420, Width - 156);
            double naturalPerItem = Math.Floor(availStripW / Math.Max(1, entries.Count)) - 6;
            double tileW = (entries.Count <= 11 && naturalPerItem >= 82)
                ? Math.Min(126, naturalPerItem)
                : 98;
            double tileH = Math.Max(66, ShortcutShelfHeight - 14);
            double iconPx = tileH < 72 ? 26 : 30;

            foreach (var entry in entries)
            {
                var item = entry;
                var sp = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                if (item.Icon != null)
                {
                    var img = new Image
                    {
                        Source = item.Icon,
                        Width = iconPx,
                        Height = iconPx,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    sp.Children.Add(img);
                }
                else
                {
                    string fallbackGlyph = item.IsRecycleBin ? "\uE74D" : (item.IsDirectory ? "\uE8B7" : "\uE737");
                    var g = UiHelpers.CreateGlyph(fallbackGlyph, 21, _inkAccent);
                    g.HorizontalAlignment = HorizontalAlignment.Center;
                    sp.Children.Add(g);
                }

                string shortName = ShortenShortcutLabel(item.Name);
                var lbl = new TextBlock
                {
                    Text = shortName,
                    FontFamily = UiHelpers.UiFont,
                    FontSize = 9.8,
                    FontWeight = FontWeights.Medium,
                    Foreground = _inkSecondary,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = tileW - 4,
                    MaxHeight = 26,
                    LineHeight = 12.0,
                    LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                    Margin = new Thickness(1, 4, 1, 0)
                };
                sp.Children.Add(lbl);

                string tileTip;
                if (item.IsRecycleBin)
                {
                    string rbInfo = item.RecycleBinItems > 0
                        ? string.Format("{0} {1} · {2}", item.RecycleBinItems, L.IsEn ? (item.RecycleBinItems == 1 ? "item" : "items") : "item", FormatBytesShort(item.RecycleBinBytes))
                        : L.T("Kosong", "Empty");
                    tileTip = "Recycle Bin (" + rbInfo + ")\n" + L.T("Klik: buka · Klik kanan: opsi", "Click: open · Right-click: options");
                }
                else
                {
                    tileTip = item.Name + "\n" + L.T("Klik: buka · Klik kanan: opsi", "Click: open · Right-click: options");
                }

                var scale = new ScaleTransform(1.0, 1.0);
                var tile = new Border
                {
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(13),
                    Padding = new Thickness(3, 5, 3, 4),
                    Margin = new Thickness(3, 0, 3, 0),
                    Width = tileW,
                    Height = tileH,
                    Cursor = Cursors.Hand,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = scale,
                    ToolTip = tileTip,
                    Child = sp
                };

                tile.MouseEnter += (s, e) =>
                {
                    tile.Background = _trackBg;
                    tile.BorderBrush = _cardHoverBorder;
                    lbl.Foreground = _inkPrimary;
                    var dur = TimeSpan.FromMilliseconds(110);
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.05, dur));
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.05, dur));
                };
                tile.MouseLeave += (s, e) =>
                {
                    tile.Background = Brushes.Transparent;
                    tile.BorderBrush = Brushes.Transparent;
                    lbl.Foreground = _inkSecondary;
                    var dur = TimeSpan.FromMilliseconds(140);
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, dur));
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, dur));
                };
                tile.MouseLeftButtonDown += (s, e) => e.Handled = true;
                tile.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    try
                    {
                        if (item.IsRecycleBin)
                            Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
                        else
                            Process.Start(new ProcessStartInfo(item.FullPath) { UseShellExecute = true });
                    }
                    catch { }
                };
                tile.MouseRightButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    var scItem = item;
                    var menuItems = new List<GlassMenuItem>();
                    if (scItem.IsRecycleBin)
                    {
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE8E5",
                            Label = L.T("Buka Recycle Bin", "Open Recycle Bin"),
                            OnClick = () => { try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }); } catch { } }
                        });
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE74D",
                            Label = scItem.RecycleBinItems > 0
                                ? L.T("Kosongkan Recycle Bin (" + scItem.RecycleBinItems + " item)", "Empty Recycle Bin (" + scItem.RecycleBinItems + " items)")
                                : L.T("Kosongkan Recycle Bin (Kosong)", "Empty Recycle Bin (Empty)"),
                            IsDanger = scItem.RecycleBinItems > 0,
                            OnClick = () =>
                            {
                                if (scItem.RecycleBinItems <= 0)
                                {
                                    if (_onPinnedChanged != null) _onPinnedChanged(L.T("Recycle Bin sudah kosong", "Recycle Bin is already empty"));
                                    return;
                                }
                                System.Threading.Tasks.Task.Run(() =>
                                {
                                    try { NativeMethods.SHEmptyRecycleBin(IntPtr.Zero, null, 0); } catch { }
                                    Dispatcher.BeginInvoke(new Action(() => RefreshDesktopShortcuts(true)));
                                });
                            }
                        });
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE74D",
                            Label = L.T("Pembersih Sampah", "Junk Cleaner"),
                            OnClick = () => OpenJunkCleanerAtElement(tile)
                        });
                    }
                    else
                    {
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE8E5",
                            Label = L.T("Buka", "Open"),
                            OnClick = () => { try { Process.Start(new ProcessStartInfo(scItem.FullPath) { UseShellExecute = true }); } catch { } }
                        });
                        if (!scItem.IsDirectory)
                        {
                            menuItems.Add(new GlassMenuItem
                            {
                                Glyph = "\uE7EF",
                                Label = L.T("Jalankan sebagai Admin", "Run as Administrator"),
                                OnClick = () => { try { Process.Start(new ProcessStartInfo(scItem.FullPath) { UseShellExecute = true, Verb = "runas" }); } catch { } }
                            });
                            menuItems.Add(new GlassMenuItem
                            {
                                Glyph = "\uE718",
                                Label = L.T("Sematkan ke Dock", "Pin to Dock"),
                                OnClick = () =>
                                {
                                    string resolved = NativeMethods.ResolveShortcutTarget(scItem.FullPath);
                                    if (string.IsNullOrEmpty(resolved)) resolved = scItem.FullPath;
                                    string niceName = ShortenShortcutLabel(scItem.Name);
                                    if (!_cfg.PinnedApps.Any(p => string.Equals(p.Path, resolved, StringComparison.OrdinalIgnoreCase)))
                                    {
                                        _cfg.PinnedApps.Add(new PinnedAppItem { Name = niceName, Path = resolved, Args = "" });
                                        ConfigManager.Save(_cfg);
                                    }
                                    if (_onPinnedChanged != null) _onPinnedChanged(L.T("Disematkan ke Dock: ", "Pinned to Dock: ") + niceName);
                                }
                            });
                        }
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE8B7",
                            Label = L.T("Buka Lokasi File", "Open File Location"),
                            OnClick = () => { try { Process.Start("explorer.exe", "/select,\"" + scItem.FullPath + "\""); } catch { } }
                        });
                    }
                    var menu = new DarkGlassMenuFlyout(_theme, ShortenShortcutLabel(scItem.Name), menuItems);
                    Point ptDip;
                    TryGetScreenDip(tile, new Point(0, 0), out ptDip);
                    double estMenuH = Math.Min(380, 52 + menuItems.Count * 36);
                    OpenHudFlyout(menu, ptDip.X - 24, ptDip.Y - estMenuH - 6);
                };

                _shortcutsStrip.Children.Add(tile);
            }
            Dispatcher.BeginInvoke(new Action(UpdateShortcutsScrollButtons), DispatcherPriority.Loaded);
        }

        private static string FormatBytesShort(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return kb.ToString("0.#") + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.#") + " MB";
            return (mb / 1024.0).ToString("0.##") + " GB";
        }

        private static string ShortenShortcutLabel(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int dashIdx = name.IndexOf(" — ");
            if (dashIdx > 2) name = name.Substring(0, dashIdx).Trim();
            int hyphIdx = name.IndexOf(" - ");
            if (hyphIdx > 2 && name.Length > 20) name = name.Substring(0, hyphIdx).Trim();
            if (name.StartsWith("Mendeley Reference", StringComparison.OrdinalIgnoreCase)) return "Mendeley";
            if (name.Length > 26) name = name.Substring(0, 24).Trim() + "…";
            return name;
        }

        // =========================================================================
        // UNIQUE VERTICAL CONTROL DECK SHORTCUT RAIL (Right Edge Tactile Glass Deck!)
        // =========================================================================
        private Grid BuildControlDeckRail()
        {
            if (_cfg.DesktopShortcuts == null || _cfg.DesktopShortcuts.Count == 0)
                _cfg.DesktopShortcuts = ConfigManager.GetDefaultDeckShortcuts();

            var rail = new Grid { Height = MainStageHeight };
            int count = Math.Min(6, _cfg.DesktopShortcuts.Count);
            double maxTileH = count < 5 ? 74.0 : double.PositiveInfinity;
            if (count < 5)
            {
                rail.VerticalAlignment = VerticalAlignment.Center;
                rail.Height = Double.NaN;
            }
            for (int i = 0; i < count; i++)
            {
                if (i > 0) rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
                rail.RowDefinitions.Add(new RowDefinition
                {
                    Height = count < 5 ? new GridLength(maxTileH) : new GridLength(1, GridUnitType.Star)
                });
            }

            for (int i = 0; i < count; i++)
            {
                int idxCopy = i;
                var item = _cfg.DesktopShortcuts[i];
                var tile = CreateDeckTile(item, idxCopy);
                Grid.SetRow(tile, i * 2);
                rail.Children.Add(tile);
            }

            return rail;
        }

        private Border CreateDeckTile(DeckShortcutItem item, int index)
        {
            Color tileCol;
            try { tileCol = (Color)ColorConverter.ConvertFromString(string.IsNullOrEmpty(item.AccentHex) ? "#60A5FA" : item.AccentHex); }
            catch { tileCol = Color.FromRgb(96, 165, 250); }

            var colBrush = new SolidColorBrush(tileCol); colBrush.Freeze();
            var glowFill = new SolidColorBrush(Color.FromArgb(_surface.IsLightRegion ? (byte)36 : (byte)42, tileCol.R, tileCol.G, tileCol.B)); glowFill.Freeze();
            var glowBorder = new SolidColorBrush(Color.FromArgb(185, tileCol.R, tileCol.G, tileCol.B)); glowBorder.Freeze();

            var inner = new Grid();

            // Subtle glowing accent hairline bar at top edge of each tactile deck key
            inner.Children.Add(new Border
            {
                Width = 24,
                Height = 2.6,
                CornerRadius = new CornerRadius(1.3),
                Background = colBrush,
                Opacity = 0.85,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 0, 0)
            });

            var contentStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(4, 8, 4, 2)
            };

            // Real high-res .exe icon if user bound a custom executable; otherwise crisp colored glyph!
            UIElement visualIcon = null;
            if (!string.IsNullOrEmpty(item.Target) && File.Exists(item.Target))
            {
                var exeIcon = NativeMethods.GetFileIcon(item.Target);
                if (exeIcon != null)
                {
                    var img = new Image { Source = exeIcon, Width = 24, Height = 24, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    visualIcon = img;
                }
            }
            if (visualIcon == null)
            {
                var glyph = UiHelpers.CreateGlyph(string.IsNullOrEmpty(item.Glyph) ? "\uE737" : item.Glyph, 20, colBrush);
                glyph.HorizontalAlignment = HorizontalAlignment.Center;
                visualIcon = glyph;
            }
            contentStack.Children.Add(visualIcon);

            string displayLabel = L.DeckDefaultLabel(item.Label, item.Target);
            var lbl = new TextBlock
            {
                Text = displayLabel,
                FontFamily = UiHelpers.UiFont,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _inkSecondary,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = DeckRailWidth - 12,
                Margin = new Thickness(0, 5, 0, 0)
            };
            contentStack.Children.Add(lbl);
            inner.Children.Add(contentStack);

            var scale = new ScaleTransform(1.0, 1.0);
            var tile = new Border
            {
                Background = _cardBg,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Effect = _cardShadow,
                Cursor = Cursors.Hand,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
                ToolTip = displayLabel + "\n" + L.T("Klik kiri: buka · Klik kanan: atur tombol · Shift+Kanan: reset", "Left-click: open · Right-click: customize · Shift+Right: reset"),
                Child = inner
            };
            _hudSurfaceCards.Add(tile);

            tile.MouseEnter += (s, e) =>
            {
                tile.Background = glowFill;
                tile.BorderBrush = glowBorder;
                lbl.Foreground = _inkPrimary;
                var dur = TimeSpan.FromMilliseconds(120);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.05, dur));
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.05, dur));
            };
            tile.MouseLeave += (s, e) =>
            {
                tile.Background = _cardBg;
                tile.BorderBrush = _cardBorder;
                lbl.Foreground = _inkSecondary;
                var dur = TimeSpan.FromMilliseconds(150);
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, dur));
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, dur));
            };
            tile.MouseLeftButtonDown += (s, e) => e.Handled = true;
            tile.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                ExecuteDeckShortcut(item);
            };
            tile.MouseRightButtonUp += (s, e) =>
            {
                e.Handled = true;
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    _cfg.DesktopShortcuts = ConfigManager.GetDefaultDeckShortcuts();
                    ConfigManager.Save(_cfg);
                    BuildShell();
                    Tick();
                    return;
                }
                var editor = new DeckTileConfigFlyout(
                    _theme,
                    item,
                    index + 1,
                    () =>
                    {
                        ConfigManager.Save(_cfg);
                        BuildShell();
                        Tick(true);
                    },
                    () =>
                    {
                        _cfg.DesktopShortcuts = ConfigManager.GetDefaultDeckShortcuts();
                        ConfigManager.Save(_cfg);
                        BuildShell();
                        Tick(true);
                    });
                Point posDip;
                TryGetScreenDip(tile, new Point(0, 0), out posDip);
                OpenHudFlyout(editor, posDip.X - 348, posDip.Y - 40);
            };

            return tile;
        }

        private static void ExecuteDeckShortcut(DeckShortcutItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Target)) return;
            string t = item.Target.Trim();
            try
            {
                switch (t.ToLowerInvariant())
                {
                    case "downloads":
                        string dl = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dl + "\"") { UseShellExecute = true });
                        break;
                    case "browser":
                        string[] browsers = {
                            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
                        };
                        string found = browsers.FirstOrDefault(File.Exists);
                        if (found != null) Process.Start(new ProcessStartInfo(found) { UseShellExecute = true });
                        else Process.Start(new ProcessStartInfo("https://google.com") { UseShellExecute = true });
                        break;
                    case "terminal":
                        try { Process.Start(new ProcessStartInfo("wt.exe") { UseShellExecute = true }); }
                        catch { Process.Start(new ProcessStartInfo("powershell.exe") { UseShellExecute = true }); }
                        break;
                    case "snip":
                        Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
                        break;
                    case "settings":
                        Process.Start(new ProcessStartInfo("ms-settings:") { UseShellExecute = true });
                        break;
                    case "lock":
                        NativeMethods.LockWorkStation();
                        break;
                    default:
                        if (!ConfigManager.IsSafeLocalOrWebTarget(t)) return;
                        if (Directory.Exists(t))
                            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + t + "\"") { UseShellExecute = true });
                        else
                            Process.Start(new ProcessStartInfo(t) { UseShellExecute = true });
                        break;
                }
            }
            catch { }
        }

        private void SetWallpaperPeek(bool peek)
        {
            _peekingWallpaper = peek;
            double targetOp = peek ? 0.05 : 1.0;
            var dur = TimeSpan.FromMilliseconds(180);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            if (_pageHost != null)
            {
                _pageHost.IsHitTestVisible = !peek;
                _pageHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetOp, dur) { EasingFunction = ease });
            }
            if (_deckRailGrid != null)
            {
                _deckRailGrid.IsHitTestVisible = !peek;
                _deckRailGrid.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetOp, dur) { EasingFunction = ease });
            }
            if (_shortcutsCard != null)
            {
                _shortcutsCard.IsHitTestVisible = !peek;
                _shortcutsCard.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(targetOp, dur) { EasingFunction = ease });
            }
            RenderPageDots();
        }

        public static void ApplyHudPresetToConfig(AppConfig cfg, string preset)
        {
            if (cfg == null) return;
            string p = ConfigManager.NormalizeHudLayoutPreset(preset);
            cfg.HudLayoutPreset = p;
            if (p == "Minimal")
            {
                cfg.ShowHudWeather = true;
                cfg.ShowHudMedia = false;
                cfg.ShowHudStats = false;
                cfg.ShowHudAgenda = false;
                cfg.ShowHudShortcutsShelf = true;
                cfg.ShowHudDeckRail = false;
                cfg.DefaultHudPage = 0;
            }
            else if (p == "Work")
            {
                cfg.ShowHudWeather = true;
                cfg.ShowHudMedia = true;
                cfg.ShowHudStats = true;
                cfg.ShowHudAgenda = true;
                cfg.ShowHudShortcutsShelf = true;
                cfg.ShowHudDeckRail = true;
                cfg.DefaultHudPage = 1;
            }
            else if (p == "System")
            {
                cfg.ShowHudWeather = true;
                cfg.ShowHudMedia = false;
                cfg.ShowHudStats = true;
                cfg.ShowHudAgenda = false;
                cfg.ShowHudShortcutsShelf = false;
                cfg.ShowHudDeckRail = true;
                cfg.DefaultHudPage = 2;
            }
            else
            {
                cfg.ShowHudWeather = true;
                cfg.ShowHudMedia = true;
                cfg.ShowHudStats = true;
                cfg.ShowHudAgenda = true;
                cfg.ShowHudShortcutsShelf = true;
                cfg.ShowHudDeckRail = true;
                cfg.DefaultHudPage = 0;
            }
        }

        public void SetActivePageExternal(int pageIndex)
        {
            if (pageIndex >= 0 && pageIndex <= 2 && _activePage != pageIndex)
                SwitchPage(pageIndex);
        }

        private void SwitchPage(int pageIndex)
        {
            if (_peekingWallpaper) SetWallpaperPeek(false);
            if (pageIndex < 0 || pageIndex > 2 || pageIndex == _activePage) return;
            int dir = (pageIndex > _activePage) ? 1 : -1;
            bool stageHeightChanges = !HasAnyHomeStatCard && (_activePage == 0 || pageIndex == 0);
            _activePage = pageIndex;
            if (stageHeightChanges)
            {
                BuildShell();
                PlaceInitial();
            }
            else
            {
                RenderActivePage();
                RenderPageDots();
            }
            Tick(true);
            if (_activePage == 0) RefreshMediaAsync();

            if (_pageHost != null)
            {
                var tt = new TranslateTransform(dir * 24, 0);
                _pageHost.RenderTransform = tt;
                _pageHost.Opacity = 0.0;
                var dur = TimeSpan.FromMilliseconds(200);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(dir * 24, 0, dur) { EasingFunction = ease });
                _pageHost.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, dur) { EasingFunction = ease });
            }
        }

        private int GetTodayPendingAgendaCount()
        {
            string key = DateTime.Today.ToString("yyyy-MM-dd");
            var todoList = _cfg != null ? (_cfg.Todos ?? new List<TodoItem>()) : new List<TodoItem>();
            return todoList.Count(t => t != null && !t.Done && (string.IsNullOrEmpty(t.DateKey) || t.DateKey == key));
        }

        private void RenderPageDots()
        {
            if (_dotsPanel == null) return;
            _dotsPanel.Children.Clear();
            int pendingAgenda = GetTodayPendingAgendaCount();
            _lastPendingAgendaCount = pendingAgenda;
            string[] names = {
                L.T("Beranda", "Home"),
                pendingAgenda > 0 ? (L.T("Agenda", "Planner") + " · " + pendingAgenda) : L.T("Agenda", "Planner"),
                L.T("Sistem", "System")
            };
            for (int i = 0; i < 3; i++)
            {
                if (i == 1 && !_cfg.ShowHudAgenda && !_cfg.ShowHudMedia) continue;
                if (i == 2 && !_cfg.ShowHudStats) continue;
                int idx = i;
                bool active = (i == _activePage) && !_peekingWallpaper;
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new Border
                {
                    Width = active ? 18 : 6,
                    Height = 5,
                    CornerRadius = new CornerRadius(2.5),
                    Background = active ? _inkPrimary : _inkDim,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                });
                row.Children.Add(new TextBlock
                {
                    Text = names[i],
                    FontSize = 10.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? _inkPrimary : _inkMuted,
                    VerticalAlignment = VerticalAlignment.Center
                });

                var pill = new Border
                {
                    Background = active ? _trackBg : Brushes.Transparent,
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(9, 3, 10, 3),
                    Margin = new Thickness(2, 0, 2, 0),
                    Cursor = Cursors.Hand,
                    Child = row
                };
                pill.MouseEnter += (s, e) => { if (!active) pill.Background = _trackBg; };
                pill.MouseLeave += (s, e) => { if (!active) pill.Background = Brushes.Transparent; };
                pill.MouseLeftButtonDown += (s, e) => e.Handled = true;
                pill.MouseLeftButtonUp += (s, e) => { e.Handled = true; SwitchPage(idx); };
                _dotsPanel.Children.Add(pill);
            }

            // Subtle 1-Click Wallpaper Peek Eye Toggle right beside page pills
            _dotsPanel.Children.Add(new Border
            {
                Width = 1,
                Height = 12,
                Background = _cardBorder,
                Margin = new Thickness(5, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            var peekRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var peekGlyph = UiHelpers.CreateGlyph(_peekingWallpaper ? "\uED1A" : "\uE890", 11.5, _peekingWallpaper ? _inkAccent : _inkMuted);
            peekGlyph.VerticalAlignment = VerticalAlignment.Center;
            peekRow.Children.Add(peekGlyph);
            var peekLbl = new TextBlock
            {
                Text = _peekingWallpaper ? L.T("Tampilkan", "Show") : L.T("Intip", "Peek"),
                FontSize = 10.5,
                FontWeight = _peekingWallpaper ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = _peekingWallpaper ? _inkAccent : _inkMuted,
                Margin = new Thickness(4.5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            peekRow.Children.Add(peekLbl);
            var peekPill = new Border
            {
                Background = _peekingWallpaper ? _accentSoft : Brushes.Transparent,
                BorderBrush = _peekingWallpaper ? _inkAccent : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(8, 3, 9, 3),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                ToolTip = _peekingWallpaper ? L.T("Tampilkan kembali kartu HUD", "Show HUD cards again") : L.T("Samarkan kartu sementara untuk melihat wallpaper", "Fade cards temporarily to view wallpaper"),
                Child = peekRow
            };
            peekPill.MouseEnter += (s, e) => { if (!_peekingWallpaper) { peekPill.Background = _trackBg; peekGlyph.Foreground = _inkPrimary; peekLbl.Foreground = _inkPrimary; } };
            peekPill.MouseLeave += (s, e) => { if (!_peekingWallpaper) { peekPill.Background = Brushes.Transparent; peekGlyph.Foreground = _inkMuted; peekLbl.Foreground = _inkMuted; } };
            peekPill.MouseLeftButtonDown += (s, e) => e.Handled = true;
            peekPill.MouseLeftButtonUp += (s, e) => { e.Handled = true; SetWallpaperPeek(!_peekingWallpaper); };
            _peekPill = peekPill;
            _dotsPanel.Children.Add(peekPill);

            // Flexible 1-Click HUD Customizer Pill (Presets + Individual Modules + Scale + Clarity + Language!)
            var layoutRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var layoutGlyph = UiHelpers.CreateGlyph("\uE8A9", 11.0, _inkMuted);
            layoutGlyph.VerticalAlignment = VerticalAlignment.Center;
            layoutRow.Children.Add(layoutGlyph);
            var layoutLbl = new TextBlock
            {
                Text = L.T("Atur", "Customize"),
                FontSize = 10.5,
                Foreground = _inkMuted,
                Margin = new Thickness(4.5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            layoutRow.Children.Add(layoutLbl);
            var layoutPill = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(8, 3, 9, 3),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Atur tata letak, ukuran, modul, dan bahasa HUD", "Customize HUD layout, size, cards, and language"),
                Child = layoutRow
            };
            layoutPill.MouseEnter += (s, e) => { layoutPill.Background = _trackBg; layoutGlyph.Foreground = _inkPrimary; layoutLbl.Foreground = _inkPrimary; };
            layoutPill.MouseLeave += (s, e) => { layoutPill.Background = Brushes.Transparent; layoutGlyph.Foreground = _inkMuted; layoutLbl.Foreground = _inkMuted; };
            layoutPill.MouseLeftButtonDown += (s, e) => e.Handled = true;
            layoutPill.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                string curPreset = ConfigManager.NormalizeHudLayoutPreset(_cfg.HudLayoutPreset);
                Action<string, int> pickPreset = (presetId, targetPage) =>
                {
                    ApplyHudPresetToConfig(_cfg, presetId);
                    ConfigManager.Save(_cfg);
                    _activePage = targetPage;
                    ApplyTheme(_theme);
                };
                Action<int> setClarity = pct =>
                {
                    _cfg.HudOpacityPercent = pct;
                    ConfigManager.Save(_cfg);
                    UpdateTintOnly(_theme);
                };
                Action<int> setHudScale = pct =>
                {
                    _cfg.HudScalePercent = pct;
                    ConfigManager.Save(_cfg);
                    ApplyTheme(_theme);
                };
                int curScale = _cfg.HudScalePercent <= 92 ? 85 : (_cfg.HudScalePercent >= 106 ? 112 : 100);
                string nextScaleLbl = curScale == 85
                    ? L.T("Ukuran HUD: Sedang (100%)", "HUD Size: Medium (100%)")
                    : (curScale == 100 ? L.T("Ukuran HUD: Besar (112%)", "HUD Size: Large (112%)") : L.T("Ukuran HUD: Kecil (85%)", "HUD Size: Small (85%)"));
                int nextScaleVal = curScale == 85 ? 100 : (curScale == 100 ? 112 : 85);

                Action<Action> toggleStatCard = mut =>
                {
                    mut();
                    bool anyOn = _cfg.ShowHudCpuCard || _cfg.ShowHudRamCard || _cfg.ShowHudNetCard || _cfg.ShowHudStorageCard;
                    if (anyOn && !_cfg.ShowHudStats) _cfg.ShowHudStats = true;
                    ConfigManager.Save(_cfg);
                    ApplyTheme(_theme);
                };

                var items = new List<GlassMenuItem>
                {
                    new GlassMenuItem { Glyph = "\uE80F", Label = (curPreset == "Standard" ? "✓ " : "") + L.T("Tata Letak Lengkap", "Full Layout"), OnClick = () => pickPreset("Standard", 0) },
                    new GlassMenuItem { Glyph = "\uE740", Label = (curPreset == "Minimal" ? "✓ " : "") + L.T("Tata Letak Minimalis", "Minimal Layout"), OnClick = () => pickPreset("Minimal", 0) },
                    new GlassMenuItem { Glyph = "\uE73A", Label = (curPreset == "Work" ? "✓ " : "") + L.T("Tata Letak Kerja", "Work Layout"), OnClick = () => pickPreset("Work", 1) },
                    new GlassMenuItem { Glyph = "\uE9D9", Label = (curPreset == "System" ? "✓ " : "") + L.T("Tata Letak Monitor", "Monitor Layout"), OnClick = () => pickPreset("System", 2) },
                    new GlassMenuItem { Glyph = "\uE744", Label = nextScaleLbl, OnClick = () => setHudScale(nextScaleVal) },
                    new GlassMenuItem
                    {
                        Glyph = "\uE706",
                        Label = _cfg.HudOpacityPercent <= 35
                            ? L.T("Kartu: Seimbang (56%)", "Cards: Balanced (56%)")
                            : (_cfg.HudOpacityPercent <= 74 ? L.T("Kartu: Solid (88%)", "Cards: Solid (88%)") : L.T("Kartu: Bening (24%)", "Cards: Clear (24%)")),
                        OnClick = () => setClarity(_cfg.HudOpacityPercent <= 35 ? 56 : (_cfg.HudOpacityPercent <= 74 ? 88 : 24))
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE790",
                        Label = L.T("Bingkai: ", "Frame: ") + OrnamentalFrameOverlay.GetDisplayName(_cfg.CardFrameStyle),
                        OnClick = () =>
                        {
                            string cur = ConfigManager.NormalizeCardFrameStyle(_cfg.CardFrameStyle);
                            string next = cur == "None" ? "OrnamentalGold" : (cur == "OrnamentalGold" ? "CyberHud" : (cur == "CyberHud" ? "MinimalGlow" : "None"));
                            _cfg.CardFrameStyle = next;
                            ConfigManager.Save(_cfg);
                            if (_onRefreshAll != null) _onRefreshAll(L.T("Bingkai: ", "Frame: ") + OrnamentalFrameOverlay.GetDisplayName(next));
                            else ApplyTheme(_theme);
                        }
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE775",
                        Label = L.IsEn ? "Language: Indonesia" : "Bahasa: English",
                        OnClick = () =>
                        {
                            _cfg.Language = L.IsEn ? "id" : "en";
                            L.SetLanguage(_cfg.Language);
                            ConfigManager.Save(_cfg);
                            if (_onRefreshAll != null) _onRefreshAll(L.T("Bahasa diubah ke Indonesia", "Language switched to English"));
                            else ApplyTheme(_theme);
                        }
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE8D6",
                        Label = (_cfg.ShowHudMedia ? "✓ " : "") + L.T("Kartu Media & Fokus", "Media & Focus Card"),
                        OnClick = () => { _cfg.ShowHudMedia = !_cfg.ShowHudMedia; ConfigManager.Save(_cfg); ApplyTheme(_theme); }
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE9D9",
                        Label = ((_cfg.ShowHudStats && _cfg.ShowHudCpuCard) ? "✓ " : "") + L.T("Kartu CPU", "CPU Card"),
                        OnClick = () => toggleStatCard(() => { _cfg.ShowHudCpuCard = !_cfg.ShowHudCpuCard; })
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE9D9",
                        Label = ((_cfg.ShowHudStats && _cfg.ShowHudRamCard) ? "✓ " : "") + L.T("Kartu RAM", "RAM Card"),
                        OnClick = () => toggleStatCard(() => { _cfg.ShowHudRamCard = !_cfg.ShowHudRamCard; })
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE701",
                        Label = ((_cfg.ShowHudStats && _cfg.ShowHudNetCard) ? "✓ " : "") + L.T("Kartu Jaringan", "Network Card"),
                        OnClick = () => toggleStatCard(() => { _cfg.ShowHudNetCard = !_cfg.ShowHudNetCard; })
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uEDA2",
                        Label = ((_cfg.ShowHudStats && _cfg.ShowHudStorageCard) ? "✓ " : "") + L.T("Kartu Penyimpanan", "Storage Card"),
                        OnClick = () => toggleStatCard(() => { _cfg.ShowHudStorageCard = !_cfg.ShowHudStorageCard; })
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE8FD",
                        Label = (_cfg.ShowHudShortcutsShelf ? "✓ " : "") + L.T("Rak Pintasan", "Shortcuts Shelf"),
                        OnClick = () => { _cfg.ShowHudShortcutsShelf = !_cfg.ShowHudShortcutsShelf; ConfigManager.Save(_cfg); ApplyTheme(_theme); }
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE71D",
                        Label = (_cfg.ShowHudDeckRail ? "✓ " : "") + L.T("Panel Aksi Kanan", "Quick Action Rail"),
                        OnClick = () => { _cfg.ShowHudDeckRail = !_cfg.ShowHudDeckRail; ConfigManager.Save(_cfg); ApplyTheme(_theme); }
                    }
                };
                var menu = new DarkGlassMenuFlyout(_theme, L.T("Atur HUD Desktop", "Customize Desktop HUD"), items);
                Point ptDip;
                TryGetScreenDip(layoutPill, new Point(0, 0), out ptDip);
                double estH = Math.Min(420, 52 + items.Count * 32);
                OpenHudFlyout(menu, ptDip.X - 36, ptDip.Y - estH - 8);
            };
            _dotsPanel.Children.Add(layoutPill);
        }

        private void RenderActivePage()
        {
            if (_pageHost == null) return;
            // Remove page cards from live tint tracker while preserving persistent deck, nav capsule & shortcut cards
            _hudSurfaceCards.RemoveAll(c => c == null || (c != _shortcutsCard && c != _dotsCapsule && (_deckRailGrid == null || !_deckRailGrid.Children.Contains(c))));
            _pageHost.Children.Clear();
            if (_activePage == 0) _pageHost.Children.Add(BuildHomePage());
            else if (_activePage == 1) _pageHost.Children.Add(BuildPlannerPage());
            else _pageHost.Children.Add(BuildSystemPage());
        }

        // =========================================================================
        // PAGE 0: ENLARGED PHONEBOX HOME (108px Clock + Big Media + 4 Tall Sparklines)
        // =========================================================================
        private UIElement BuildHomePage()
        {
            _lastCompactDiskSig = "";
            _lastWeatherIconSig = "";
            _lastHourStr = ""; _lastMinStr = ""; _lastDateStr = ""; _lastStatusStripStr = "";
            double stageH = MainStageHeight;
            bool showStatStrip = HasAnyHomeStatCard;
            double sparkRowH = showStatStrip ? Math.Round(Math.Max(124.0, Math.Min(144.0, stageH * 0.325))) : 0.0;
            double rowGap = showStatStrip ? Math.Round(Math.Max(12.0, Math.Min(16.0, stageH * 0.036))) : 0.0;
            double heroAvailH = Math.Max(175.0, stageH - sparkRowH - rowGap);
            double heroScale = Math.Max(0.70, Math.Min(1.06, heroAvailH / 264.0));

            double clockPx = Math.Round(86 * heroScale);
            double colonPx = Math.Round(76 * heroScale);
            double secPx = Math.Round(21 * heroScale);
            double datePx = Math.Round(20 * heroScale);
            double coverPx = Math.Round(74 * heroScale);
            double playBtnPx = Math.Round(48 * heroScale);
            bool centerHero = !_cfg.ShowHudMedia;

            var g = new Grid { Height = stageH };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            if (showStatStrip)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(rowGap) });
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(sparkRowH) });
            }

            // Upper 2-column Hero row
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            if (_cfg.ShowHudMedia)
            {
                topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });
            }

            // --- LEFT HERO: Open Frameless Clock + Status + Weather (Guaranteed Zero-Clip Layout) ---
            var leftHero = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = centerHero ? HorizontalAlignment.Center : HorizontalAlignment.Stretch,
                Margin = new Thickness(centerHero ? 0 : 8, 6, 4, 6),
                Effect = _heroTextShadow
            };

            var statusRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = centerHero ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Margin = new Thickness(centerHero ? 0 : 3, 0, 0, Math.Round(8 * heroScale)),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Klik untuk melihat Jadwal Sholat 5 Waktu", "Click to view daily Prayer Times")
            };
            statusRow.Children.Add(new Ellipse
            {
                Width = 7.5,
                Height = 7.5,
                Fill = BrEmerald,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            });
            _statusStripTb = new TextBlock
            {
                Text = "100%  ·  Aktif 0j 00m",
                FontFamily = UiHelpers.UiFont,
                FontSize = Math.Round(12.5 * Math.Max(0.88, heroScale), 1),
                FontWeight = FontWeights.Medium,
                Foreground = _inkSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            statusRow.Children.Add(_statusStripTb);
            statusRow.MouseEnter += (s, e) => statusRow.Opacity = 0.82;
            statusRow.MouseLeave += (s, e) => statusRow.Opacity = 1.0;
            statusRow.MouseLeftButtonDown += (s, e) => e.Handled = true;
            statusRow.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                var pf = new PrayerTimesFlyout(_theme, _mon, _cfg, () => { _paintedLoadedPrayer = false; Tick(true); });
                Point ptDip;
                TryGetScreenDip(statusRow, new Point(0, statusRow.ActualHeight + 6), out ptDip);
                OpenHudFlyout(pf, ptDip.X - 12, ptDip.Y);
            };
            leftHero.Children.Add(statusRow);

            // Crisp Proportional Clock (BlockLineHeight eliminates WPF top/bottom overhang clipping!)
            var clockRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = centerHero ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Cursor = Cursors.Hand,
                ToolTip = L.T("Klik untuk membuka Kalender & Agenda", "Click to open Calendar & Agenda")
            };
            clockRow.MouseLeftButtonDown += (s, e) => e.Handled = true;
            clockRow.MouseLeftButtonUp += (s, e) => { if (_onOpenCalendar != null) { e.Handled = true; _onOpenCalendar(); } };

            var clockFont = new FontFamily("Segoe UI Variable Display, Segoe UI Light, Segoe UI");
            _hourTb = new TextBlock { Text = "08", FontFamily = clockFont, FontSize = clockPx, FontWeight = FontWeights.Light, Foreground = _inkPrimary, LineHeight = clockPx, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            _colonTb = new TextBlock { Text = ":", FontFamily = clockFont, FontSize = colonPx, FontWeight = FontWeights.Light, Foreground = _inkDim, Margin = new Thickness(3, -4, 3, 0), VerticalAlignment = VerticalAlignment.Center, LineHeight = colonPx, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            _minTb = new TextBlock { Text = "26", FontFamily = clockFont, FontSize = clockPx, FontWeight = FontWeights.Light, Foreground = _inkPrimary, LineHeight = clockPx, LineStackingStrategy = LineStackingStrategy.BlockLineHeight };
            _secTb = new TextBlock { Text = "00", FontFamily = UiHelpers.UiFont, FontSize = secPx, FontWeight = FontWeights.Normal, Foreground = _inkMuted, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, Math.Round(10 * heroScale), 0, 0) };
            clockRow.Children.Add(_hourTb);
            clockRow.Children.Add(_colonTb);
            clockRow.Children.Add(_minTb);
            clockRow.Children.Add(_secTb);
            leftHero.Children.Add(clockRow);

            _dateTb = new TextBlock
            {
                Text = "Sabtu, 26 Desember",
                FontFamily = UiHelpers.UiFont,
                FontSize = datePx,
                FontWeight = FontWeights.Normal,
                Foreground = _inkSecondary,
                HorizontalAlignment = centerHero ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Margin = new Thickness(centerHero ? 0 : 3, Math.Round(6 * heroScale), 0, Math.Round(12 * heroScale))
            };
            leftHero.Children.Add(_dateTb);

            var wRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = centerHero ? HorizontalAlignment.Center : HorizontalAlignment.Left,
                Margin = new Thickness(centerHero ? 0 : 3, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Klik untuk prakiraan 3 hari & ganti kota", "Click for 3-day forecast & change city")
            };
            _weatherIconPath = new System.Windows.Shapes.Path
            {
                Data = WeatherVector(_mon.Weather),
                Stroke = new SolidColorBrush(ColAmber),
                StrokeThickness = 2.1,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = Math.Round(30 * heroScale),
                Height = Math.Round(30 * heroScale),
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            _weatherTempTb = new TextBlock
            {
                Text = "27°",
                FontFamily = clockFont,
                FontSize = Math.Round(30 * heroScale),
                FontWeight = FontWeights.Normal,
                Foreground = _inkPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            var wInfoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _weatherCondTb = new TextBlock { Text = L.T("Cerah · Lokal", "Clear · Local"), FontSize = Math.Round(13.5 * Math.Max(0.88, heroScale), 1), FontWeight = FontWeights.Medium, Foreground = _inkPrimary };
            _weatherSubTb = new TextBlock { Text = L.T("31° / 25° · Lembap 80%", "31° / 25° · Humidity 80%"), FontSize = Math.Round(12.0 * Math.Max(0.88, heroScale), 1), Foreground = _inkMuted, Margin = new Thickness(0, 1.5, 0, 0) };
            wInfoStack.Children.Add(_weatherCondTb);
            wInfoStack.Children.Add(_weatherSubTb);

            wRow.Children.Add(_weatherIconPath);
            wRow.Children.Add(_weatherTempTb);
            wRow.Children.Add(wInfoStack);
            wRow.MouseEnter += (s, e) => wRow.Opacity = 0.82;
            wRow.MouseLeave += (s, e) => wRow.Opacity = 1.0;
            wRow.MouseLeftButtonDown += (s, e) => e.Handled = true;
            wRow.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (_onOpenWeather != null) _onOpenWeather(); };
            if (_cfg.ShowHudWeather) leftHero.Children.Add(wRow);

            string heroFrameStyle = ConfigManager.NormalizeCardFrameStyle(_cfg != null ? _cfg.CardFrameStyle : "None");
            if (heroFrameStyle != "None")
            {
                leftHero.Margin = new Thickness(0);
                var framedHero = CreatePhoneBoxCard(leftHero, null, null, new Thickness(16, 10, 16, 10), 22, null, _theme.AccentColor);
                framedHero.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(framedHero, 0);
                topGrid.Children.Add(framedHero);
            }
            else
            {
                Grid.SetColumn(leftHero, 0);
                topGrid.Children.Add(leftHero);
            }

            // --- RIGHT HERO: Enlarged PhoneBox Media + Volume Card ---
            var mediaBody = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var mTop = new DockPanel { Margin = new Thickness(0, 0, 0, Math.Round(13 * heroScale)) };
            var coverHost = new Grid { Width = coverPx, Height = coverPx, Margin = new Thickness(0, 0, 14, 0), Cursor = Cursors.Hand, ToolTip = L.T("Klik untuk fokus ke pemutar musik", "Click to focus media player") };
            coverHost.MouseLeftButtonDown += (s, e) => e.Handled = true;
            coverHost.MouseLeftButtonUp += (s, e) => { e.Handled = true; FocusActiveMediaWindow(); };
            var badgeGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            badgeGrad.GradientStops.Add(new GradientStop(Color.FromRgb(236, 72, 153), 0.0));
            badgeGrad.GradientStops.Add(new GradientStop(Color.FromRgb(99, 102, 241), 1.0));
            badgeGrad.Freeze();
            _mediaBadgeGlyph = UiHelpers.CreateGlyph("\uE8D6", Math.Round(28 * heroScale), Brushes.White);
            _mediaBadgeGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            _mediaFallbackBadge = new Border
            {
                Width = coverPx,
                Height = coverPx,
                CornerRadius = new CornerRadius(15),
                Background = badgeGrad,
                Child = new Grid { Children = { _mediaBadgeGlyph } }
            };
            _mediaArtImg = new Image { Width = coverPx, Height = coverPx, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(_mediaArtImg, BitmapScalingMode.HighQuality);
            _mediaArtWrap = new Border
            {
                Width = coverPx,
                Height = coverPx,
                CornerRadius = new CornerRadius(15),
                Clip = new RectangleGeometry(new Rect(0, 0, coverPx, coverPx), 15, 15),
                Visibility = Visibility.Collapsed,
                Child = _mediaArtImg
            };
            coverHost.Children.Add(_mediaFallbackBadge);
            coverHost.Children.Add(_mediaArtWrap);
            DockPanel.SetDock(coverHost, Dock.Left);
            mTop.Children.Add(coverHost);

            var mMeta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            // Top micro row: live dot + Source tag (CHROME / SPOTIFY / FOKUS) + Source Switcher or Quick Launchers
            var srcRow = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };

            _mediaQuickLaunchPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _mediaQuickLaunchPanel.Children.Add(CreateMusicQuickPill("\uE8D6", "YT Music", L.T("Buka YouTube Music", "Open YouTube Music"), () =>
            {
                try { Process.Start(new ProcessStartInfo("https://music.youtube.com") { UseShellExecute = true }); } catch { }
            }));
            _mediaQuickLaunchPanel.Children.Add(CreateMusicQuickPill("\uE8D6", L.T("Pemutar", "Player"), L.T("Buka Windows Media Player", "Open Windows Media Player"), () =>
            {
                try { Process.Start(new ProcessStartInfo("mswindowsmusic:") { UseShellExecute = true }); } catch { }
            }));

            _mediaSwitchSrcBtn = CreateMusicQuickPill("\uE8AB", L.T("Ganti", "Switch"), L.T("Pindah pemutar musik lain", "Switch media player"), () =>
            {
                SystemMonitor.CycleMediaSession();
                RefreshMediaAsync();
            });
            _mediaSwitchSrcBtn.Visibility = Visibility.Collapsed;

            var rightMetaSlot = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            rightMetaSlot.Children.Add(_mediaSwitchSrcBtn);
            rightMetaSlot.Children.Add(_mediaQuickLaunchPanel);
            DockPanel.SetDock(rightMetaSlot, Dock.Right);
            srcRow.Children.Add(rightMetaSlot);

            var leftSrc = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, ToolTip = L.T("Klik untuk membuka pemutar aktif", "Click to open active player") };
            leftSrc.MouseLeftButtonDown += (s, e) => e.Handled = true;
            leftSrc.MouseLeftButtonUp += (s, e) => { e.Handled = true; FocusActiveMediaWindow(); };
            _mediaLiveDot = new Ellipse
            {
                Width = 6.5,
                Height = 6.5,
                Fill = BrEmerald,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
                Visibility = Visibility.Collapsed
            };
            _mediaSourceTb = new TextBlock
            {
                Text = "FOKUS",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = SemBrRose,
                VerticalAlignment = VerticalAlignment.Center
            };
            _hudEqPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom, Height = 11, Margin = new Thickness(7, 0, 0, 1), Visibility = Visibility.Collapsed };
            _hudEqBars = new Border[4];
            for (int eb = 0; eb < 4; eb++)
            {
                _hudEqBars[eb] = new Border
                {
                    Width = 2.2,
                    Height = 5 + (eb % 2) * 3,
                    CornerRadius = new CornerRadius(1.1),
                    Background = SemBrRose,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(1, 0, 1, 0)
                };
                _hudEqPanel.Children.Add(_hudEqBars[eb]);
            }
            leftSrc.Children.Add(_mediaLiveDot);
            leftSrc.Children.Add(_mediaSourceTb);
            leftSrc.Children.Add(_hudEqPanel);
            srcRow.Children.Add(leftSrc);
            mMeta.Children.Add(srcRow);

            _mediaTitleTb = new TextBlock
            {
                Text = "Sesi Fokus · 25:00",
                FontSize = Math.Round(20.5 * Math.Max(0.86, heroScale), 1),
                FontWeight = FontWeights.SemiBold,
                Foreground = _inkPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _mediaArtistTb = new TextBlock
            {
                Text = L.T("Klik Play untuk mulai, atau putar musik", "Click Play to start, or play music"),
                FontSize = 12.5,
                Foreground = _inkMuted,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            mMeta.Children.Add(_mediaTitleTb);
            mMeta.Children.Add(_mediaArtistTb);
            mTop.Children.Add(mMeta);
            mediaBody.Children.Add(mTop);

            // Real Seekable Progress Bar (click or drag to jump to any timestamp!)
            _mediaProgHost = new Grid { Height = 16, Margin = new Thickness(0, 0, 0, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = L.T("Klik atau geser untuk melompat ke posisi lagu", "Click or drag to seek track position") };
            _mediaProgFill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = _inkPrimary, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _mediaProgHost.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = _trackBg, VerticalAlignment = VerticalAlignment.Center, Child = _mediaProgFill });
            _mediaProgThumb = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = _inkPrimary, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0) };
            _mediaProgHost.Children.Add(_mediaProgThumb);

            _mediaProgHost.MouseLeftButtonDown += (s, e) =>
            {
                if (!_hasActiveMedia || _mediaDuration <= TimeSpan.Zero) return;
                e.Handled = true;
                _draggingSeek = true;
                _mediaProgHost.CaptureMouse();
                PreviewSeekFromX(e.GetPosition(_mediaProgHost).X);
            };
            _mediaProgHost.MouseMove += (s, e) =>
            {
                if (_draggingSeek) PreviewSeekFromX(e.GetPosition(_mediaProgHost).X);
            };
            _mediaProgHost.MouseLeftButtonUp += async (s, e) =>
            {
                if (!_draggingSeek) return;
                e.Handled = true;
                _draggingSeek = false;
                _mediaProgHost.ReleaseMouseCapture();
                double w = _mediaProgHost.ActualWidth;
                if (w > 10 && _mediaDuration > TimeSpan.Zero)
                {
                    double ratio = Math.Max(0, Math.Min(1, e.GetPosition(_mediaProgHost).X / w));
                    var target = TimeSpan.FromSeconds(_mediaDuration.TotalSeconds * ratio);
                    _mediaBasePos = target;
                    _mediaTimelineRef = DateTimeOffset.UtcNow;
                    UpdateMediaTimelineUi();
                    await SystemMonitor.MediaSeekAsync(target);
                    ScheduleQuickMediaRefresh();
                }
            };
            mediaBody.Children.Add(_mediaProgHost);

            var timeMeta = new DockPanel { Margin = new Thickness(0, 0, 0, Math.Round(12 * heroScale)) };
            _mediaRightTimeTb = new TextBlock { Text = "25:00", FontSize = 11.5, Foreground = _inkMuted };
            DockPanel.SetDock(_mediaRightTimeTb, Dock.Right);
            timeMeta.Children.Add(_mediaRightTimeTb);
            _mediaLeftTimeTb = new TextBlock { Text = "Siap", FontSize = 11.5, Foreground = _inkMuted };
            timeMeta.Children.Add(_mediaLeftTimeTb);
            mediaBody.Children.Add(timeMeta);

            // Bottom transport + inline Master Volume slider
            var ctrlDock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };

            var volRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _volGlyph = UiHelpers.CreateGlyph("\uE767", 15, _inkSecondary);
            _volGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            var volMuteBtn = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = L.T("Bisukan / Bunyikan", "Mute / Unmute"), Child = new Grid { Children = { _volGlyph } } };
            volMuteBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            volMuteBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; AudioController.ToggleMute(); UpdateVolumeUi(); };

            _volFill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = _inkPrimary, HorizontalAlignment = HorizontalAlignment.Left, Width = 54 };
            _volThumb = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = _inkPrimary, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(48, 0, 0, 0) };
            var volSliderHost = new Grid { Width = 114, Height = 24, Margin = new Thickness(6, 0, 8, 0), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            _volTrack = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = _trackBg, VerticalAlignment = VerticalAlignment.Center, Child = _volFill };
            volSliderHost.Children.Add(_volTrack);
            volSliderHost.Children.Add(_volThumb);
            volSliderHost.MouseLeftButtonDown += (s, e) => { e.Handled = true; _draggingVol = true; volSliderHost.CaptureMouse(); SetVolumeFromX(e.GetPosition(volSliderHost).X, volSliderHost.ActualWidth); };
            volSliderHost.MouseMove += (s, e) => { if (_draggingVol) SetVolumeFromX(e.GetPosition(volSliderHost).X, volSliderHost.ActualWidth); };
            volSliderHost.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (_draggingVol) { _draggingVol = false; volSliderHost.ReleaseMouseCapture(); } };
            volSliderHost.MouseWheel += (s, e) => { e.Handled = true; AudioController.SetVolumePercent(AudioController.GetVolumePercent() + (e.Delta > 0 ? 4 : -4)); UpdateVolumeUi(); };

            _volNumTb = new TextBlock { Text = "50", FontSize = 12.5, FontWeight = FontWeights.Medium, Foreground = _inkMuted, Width = 28, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            volRow.Children.Add(volMuteBtn);
            volRow.Children.Add(volSliderHost);
            volRow.Children.Add(_volNumTb);
            DockPanel.SetDock(volRow, Dock.Right);
            ctrlDock.Children.Add(volRow);

            var transport = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _mediaPrevBtn = CreateMediaBtn("\uE892", 15.5, L.T("Sebelumnya", "Previous"), async () =>
            {
                await SystemMonitor.MediaSkipPreviousAsync();
                ScheduleQuickMediaRefresh();
            });

            _mediaPlayGlyph = UiHelpers.CreateGlyph("\uE768", 18, _surface.IsLightRegion ? Brushes.White : AuraTheme.BrushFromHex("#090B10"));
            _mediaPlayGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            var bigPlayScale = new ScaleTransform(1.0, 1.0);
            var bigPlay = new Border
            {
                Width = playBtnPx,
                Height = playBtnPx,
                CornerRadius = new CornerRadius(playBtnPx / 2.0),
                Background = _inkPrimary,
                Margin = new Thickness(12, 0, 12, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Putar / Jeda", "Play / Pause"),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = bigPlayScale,
                Child = new Grid { Children = { _mediaPlayGlyph } }
            };
            bigPlay.MouseEnter += (s, e) =>
            {
                bigPlay.Opacity = 0.92;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                bigPlayScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
                bigPlayScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
            };
            bigPlay.MouseLeave += (s, e) =>
            {
                bigPlay.Opacity = 1.0;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                bigPlayScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
                bigPlayScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            };
            bigPlay.MouseLeftButtonDown += (s, e) => e.Handled = true;
            bigPlay.MouseLeftButtonUp += async (s, e) =>
            {
                e.Handled = true;
                if (_hasActiveMedia)
                {
                    // Optimistic instant visual flip
                    _mediaIsPlaying = !_mediaIsPlaying;
                    _mediaPlayGlyph.Text = _mediaIsPlaying ? "\uE769" : "\uE768";
                    if (_mediaLiveDot != null) _mediaLiveDot.Visibility = _mediaIsPlaying ? Visibility.Visible : Visibility.Collapsed;
                    await SystemMonitor.MediaTogglePlayPauseAsync();
                    ScheduleQuickMediaRefresh();
                }
                else if (_onToggleTimer != null)
                {
                    _onToggleTimer();
                    UpdateTimerFallbackText();
                }
            };

            _mediaNextBtn = CreateMediaBtn("\uE893", 16, L.T("Berikutnya", "Next"), async () =>
            {
                await SystemMonitor.MediaSkipNextAsync();
                ScheduleQuickMediaRefresh();
            });

            transport.Children.Add(_mediaPrevBtn);
            transport.Children.Add(bigPlay);
            transport.Children.Add(_mediaNextBtn);
            ctrlDock.Children.Add(transport);
            mediaBody.Children.Add(ctrlDock);

            _mediaCard = null;
            _mediaBgImg = null;
            _mediaBgScrim = null;
            if (_cfg.ShowHudMedia)
            {
                var mediaLayers = new Grid();

                // Layer 0: Full-bleed blurred album artwork / YouTube thumbnail background!
                _mediaBgImg = new Image
                {
                    Stretch = Stretch.UniformToFill,
                    Opacity = _surface.IsLightRegion ? 0.36 : 0.60,
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false,
                    Effect = new BlurEffect { Radius = 24, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance }
                };
                RenderOptions.SetBitmapScalingMode(_mediaBgImg, BitmapScalingMode.LowQuality);
                mediaLayers.Children.Add(_mediaBgImg);

                // Layer 1: Atmospheric dark scrim gradient so text & controls stay razor-sharp over any cover art
                var scrimBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                if (_surface.IsLightRegion)
                {
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(165, 255, 255, 255), 0.0));
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(195, 241, 245, 249), 1.0));
                }
                else
                {
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(132, 10, 12, 20), 0.0));
                    scrimBrush.GradientStops.Add(new GradientStop(Color.FromArgb(196, 8, 10, 16), 1.0));
                }
                scrimBrush.Freeze();
                _mediaBgScrim = new Border
                {
                    Background = scrimBrush,
                    CornerRadius = new CornerRadius(24),
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false
                };
                UpdateMediaCardClarity();
                mediaLayers.Children.Add(_mediaBgScrim);

                // Layer 2: Interactive player controls & cover art
                mediaLayers.Children.Add(new Border
                {
                    Padding = new Thickness(20, 16, 20, 14),
                    Child = mediaBody
                });

                _mediaCard = CreatePhoneBoxCard(mediaLayers, null, null, new Thickness(0), 24, _heroMediaBg);
                _mediaCard.ClipToBounds = true;
                _mediaCard.MouseRightButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    var menuItems = new List<GlassMenuItem>();
                    if (_hasActiveMedia)
                    {
                        menuItems.Add(new GlassMenuItem { Glyph = "\uE8A7", Label = L.T("Fokus ke Pemutar Musik", "Focus Media Player"), OnClick = FocusActiveMediaWindow });
                        menuItems.Add(new GlassMenuItem { Glyph = "\uE8AB", Label = L.T("Ganti Sumber Musik", "Switch Media Source"), OnClick = () => { SystemMonitor.CycleMediaSession(); RefreshMediaAsync(); } });
                    }
                    menuItems.Add(new GlassMenuItem { Glyph = "\uE8D6", Label = L.T("Buka YouTube Music", "Open YouTube Music"), OnClick = () => { try { Process.Start(new ProcessStartInfo("https://music.youtube.com") { UseShellExecute = true }); } catch { } } });
                    menuItems.Add(new GlassMenuItem { Glyph = "\uE768", Label = L.T("Buka Media Player", "Open Media Player"), OnClick = () => { try { Process.Start(new ProcessStartInfo("mswindowsmusic:") { UseShellExecute = true }); } catch { } } });
                    menuItems.Add(new GlassMenuItem
                    {
                        Glyph = "\uE767",
                        Label = L.T("Mixer Volume Per-Aplikasi", "Per-App Volume Mixer"),
                        OnClick = () =>
                        {
                            var vm = new VolumeMixerFlyout(_theme, UpdateVolumeUi);
                            var mpt = _mediaCard.PointToScreen(new Point(80, 60));
                            double mdpi = 1.0;
                            var msrc = PresentationSource.FromVisual(this);
                            if (msrc != null && msrc.CompositionTarget != null) mdpi = msrc.CompositionTarget.TransformToDevice.M11;
                            OpenHudFlyout(vm, mpt.X / mdpi, mpt.Y / mdpi);
                        }
                    });
                    var menu = new DarkGlassMenuFlyout(_theme, L.T("Kontrol Musik", "Media Controls"), menuItems);
                    var pos = Mouse.GetPosition(this);
                    var sp = PointToScreen(pos);
                    double dpi = 1.0;
                    var src = PresentationSource.FromVisual(this);
                    if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                    OpenHudFlyout(menu, (sp.X / dpi) - 20, (sp.Y / dpi) - 20);
                };
                _mediaCard.SizeChanged += (s, e) =>
                {
                    if (_mediaBgImg != null && _mediaCard.ActualWidth > 10 && _mediaCard.ActualHeight > 10)
                        _mediaBgImg.Clip = new RectangleGeometry(new Rect(0, 0, _mediaCard.ActualWidth, _mediaCard.ActualHeight), 24, 24);
                };
                Grid.SetColumn(_mediaCard, 2);
                topGrid.Children.Add(_mediaCard);
            }
            else
            {
                _mediaTitleTb = null;
                _volFill = null;
                _volNumTb = null;
            }
            Grid.SetRow(topGrid, 0);
            g.Children.Add(topGrid);

            // =========================================================================
            // LOWER MODULAR LIVE SPARKLINE BENTO STRIP (1..4 cards, individually toggleable!)
            // =========================================================================
            _homeCpuValTb = null; _homeCpuSubTb = null; _homeCpuLine = null; _homeCpuArea = null;
            _homeRamValTb = null; _homeRamSubTb = null; _homeRamLine = null; _homeRamArea = null;
            _homeNetValTb = null; _homeNetSubTb = null; _homeNetLine = null; _homeNetArea = null;
            _homeDiskPanel = null; _homeAgendaHintTb = null;
            if (showStatStrip)
            {
                var activeCards = new List<Border>();
                if (_cfg.ShowHudCpuCard)
                    activeCards.Add(BuildSparklineCard("CPU", SemTeal, out _homeCpuValTb, out _homeCpuSubTb, out _homeCpuLine, out _homeCpuArea, _onOpenStats, L.T("Lihat detail proses & suhu CPU", "View CPU processes & temperature")));
                if (_cfg.ShowHudRamCard)
                    activeCards.Add(BuildSparklineCard("RAM", SemViolet, out _homeRamValTb, out _homeRamSubTb, out _homeRamLine, out _homeRamArea, _onOpenStats, L.T("Lihat penggunaan RAM per aplikasi", "View RAM usage per app")));
                if (_cfg.ShowHudNetCard)
                    activeCards.Add(BuildSparklineCard(L.T("JARINGAN", "NETWORK"), SemAmber, out _homeNetValTb, out _homeNetSubTb, out _homeNetLine, out _homeNetArea, () => SwitchPage(2), L.T("Lihat grafik lengkap di tab Sistem", "View detailed graph in System tab")));
                if (_cfg.ShowHudStorageCard)
                {
                    var diskOuter = new DockPanel();
                    var diskTop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
                    _homeAgendaHintTb = new TextBlock { Text = L.T("Detail →", "Details →"), FontSize = 11, FontWeight = FontWeights.Medium, Foreground = _inkMuted, VerticalAlignment = VerticalAlignment.Center };
                    DockPanel.SetDock(_homeAgendaHintTb, Dock.Right);
                    diskTop.Children.Add(_homeAgendaHintTb);
                    diskTop.Children.Add(new TextBlock { Text = L.T("PENYIMPANAN", "STORAGE"), FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = SemBrSky, VerticalAlignment = VerticalAlignment.Center });
                    DockPanel.SetDock(diskTop, Dock.Top);
                    diskOuter.Children.Add(diskTop);

                    _homeDiskPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    diskOuter.Children.Add(_homeDiskPanel);

                    activeCards.Add(CreatePhoneBoxCard(diskOuter, () => SwitchPage(2), L.T("Lihat detail penyimpanan di tab Sistem", "View storage details in System tab"), new Thickness(18, 14, 18, 12), 20, null, ColSky));
                }

                var botGrid = new Grid();
                for (int c = 0; c < activeCards.Count; c++)
                {
                    if (c > 0) botGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                    botGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    Grid.SetColumn(activeCards[c], c * 2);
                    botGrid.Children.Add(activeCards[c]);
                }

                Grid.SetRow(botGrid, 2);
                g.Children.Add(botGrid);
            }

            UpdateVolumeUi();
            return g;
        }

        private Border BuildSparklineCard(string title, Color color, out TextBlock valTb, out TextBlock subTb, out Polyline line, out Polygon area, Action onClick, string tip)
        {
            var g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = new StackPanel { Margin = new Thickness(18, 13, 18, 0) };
            header.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(color)
            });
            valTb = new TextBlock
            {
                Text = "--",
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
                FontSize = 30,
                FontWeight = FontWeights.SemiBold,
                Foreground = _inkPrimary,
                Margin = new Thickness(0, 1, 0, 0)
            };
            subTb = new TextBlock
            {
                Text = "",
                FontSize = 11.5,
                Foreground = _inkMuted,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            header.Children.Add(valTb);
            header.Children.Add(subTb);
            Grid.SetRow(header, 0);
            g.Children.Add(header);

            var sparkGrid = new Grid { Height = 48, Margin = new Thickness(0, 4, 0, 0), ClipToBounds = true };
            var areaBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(100, color.R, color.G, color.B), 0.0));
            areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(6, color.R, color.G, color.B), 1.0));
            areaBrush.Freeze();

            area = new Polygon { Fill = areaBrush, IsHitTestVisible = false };
            line = new Polyline
            {
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 1.9,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false
            };
            sparkGrid.Children.Add(area);
            sparkGrid.Children.Add(line);
            Grid.SetRow(sparkGrid, 1);
            g.Children.Add(sparkGrid);

            var card = CreatePhoneBoxCard(g, onClick, tip, new Thickness(0), 20, null, color);
            card.ClipToBounds = true;
            return card;
        }

        // =========================================================================
        // PAGE 1: ENLARGED PLANNER & FOCUS CONSOLE
        // =========================================================================
        private UIElement BuildPlannerPage()
        {
            var grid = new Grid { Height = MainStageHeight };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95, GridUnitType.Star) });

            var agDock = new DockPanel();
            var agTop = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var addBtn = new Border
            {
                Background = _accentSoft,
                BorderBrush = _inkAccent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(12, 5, 12, 5),
                Cursor = Cursors.Hand,
                Child = UiHelpers.CreateText(L.T("Kalender", "Calendar"), 12, _inkPrimary, FontWeights.SemiBold)
            };
            addBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            addBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (_onOpenCalendar != null) _onOpenCalendar(); };
            DockPanel.SetDock(addBtn, Dock.Right);
            agTop.Children.Add(addBtn);

            _planAgendaHeaderTb = new TextBlock { Text = L.T("AGENDA HARI INI", "TODAY'S AGENDA"), FontSize = 13, FontWeight = FontWeights.Bold, Foreground = BrSky, VerticalAlignment = VerticalAlignment.Center };
            agTop.Children.Add(_planAgendaHeaderTb);
            DockPanel.SetDock(agTop, Dock.Top);
            agDock.Children.Add(agTop);

            // Inline Quick-Add Todo Box directly inside Planner card!
            var quickAddGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            quickAddGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            quickAddGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            quickAddGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var quickBox = new TextBox
            {
                Background = _trackBg,
                Foreground = _inkPrimary,
                CaretBrush = _inkAccent,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 12.5,
                FontFamily = UiHelpers.UiFont,
                ToolTip = L.T("Ketik tugas baru lalu tekan Enter", "Type a new task and press Enter")
            };
            Action addQuickTask = () =>
            {
                string t = (quickBox.Text ?? "").Trim();
                if (string.IsNullOrEmpty(t)) return;
                _cfg.Todos.Insert(0, new TodoItem { Text = t, Done = false, DateKey = DateTime.Today.ToString("yyyy-MM-dd") });
                ConfigManager.Save(_cfg);
                quickBox.Text = "";
                RenderPlannerAgenda(true);
            };
            quickBox.PreviewMouseLeftButtonDown += (s, e) => FocusInputBox(quickBox);
            quickBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; addQuickTask(); } };
            var quickBtn = new Border
            {
                Background = _inkAccent,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 6, 12, 6),
                Cursor = Cursors.Hand,
                Child = UiHelpers.CreateText(L.T("Tambah", "Add"), 12, Brushes.White, FontWeights.SemiBold)
            };
            quickBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            quickBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; addQuickTask(); };
            Grid.SetColumn(quickBox, 0);
            Grid.SetColumn(quickBtn, 2);
            quickAddGrid.Children.Add(quickBox);
            quickAddGrid.Children.Add(quickBtn);
            DockPanel.SetDock(quickAddGrid, Dock.Top);
            agDock.Children.Add(quickAddGrid);

            _planAgendaList = new StackPanel();
            agDock.Children.Add(_planAgendaList);

            var agCard = CreatePhoneBoxCard(agDock, null, null, new Thickness(24, 22, 24, 22), 24);
            Grid.SetColumn(agCard, 0);
            grid.Children.Add(agCard);

            var rightCol = new Grid();
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0.95, GridUnitType.Star) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
            rightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.05, GridUnitType.Star) });

            // Top-Right: Compact Focus Timer Card
            var focStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            focStack.Children.Add(new TextBlock { Text = L.T("TIMER FOKUS", "FOCUS TIMER"), FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = SemBrRose, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });

            _planFocusBigTb = new TextBlock
            {
                Text = "25:00",
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI Light, Segoe UI"),
                FontSize = 52,
                FontWeight = FontWeights.Light,
                Foreground = _inkPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                LineHeight = 54
            };
            _planFocusSubTb = new TextBlock
            {
                Text = L.T("Siap mulai sesi fokus", "Ready to focus"),
                FontSize = 12,
                Foreground = _inkMuted,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 12)
            };
            focStack.Children.Add(_planFocusBigTb);
            focStack.Children.Add(_planFocusSubTb);

            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
            _planFocusPlayGlyph = UiHelpers.CreateGlyph("\uE768", 17, _surface.IsLightRegion ? Brushes.White : AuraTheme.BrushFromHex("#090B10"));
            _planFocusPlayGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            var playCircle = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Background = _inkPrimary,
                Cursor = Cursors.Hand,
                Margin = new Thickness(0, 0, 12, 0),
                ToolTip = L.T("Mulai / Jeda Timer Fokus", "Start / Pause Focus Timer"),
                Child = new Grid { Children = { _planFocusPlayGlyph } }
            };
            playCircle.MouseLeftButtonDown += (s, e) => e.Handled = true;
            playCircle.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (_onToggleTimer != null) _onToggleTimer(); Tick(true); };

            var cfgTimerBtn = new Border
            {
                Background = _trackBg,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 9, 14, 9),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = UiHelpers.CreateText(L.T("Atur Waktu", "Set Time"), 12, _inkPrimary, FontWeights.Medium)
            };
            cfgTimerBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            cfgTimerBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (_onOpenTimer != null) _onOpenTimer(); };

            btnRow.Children.Add(playCircle);
            btnRow.Children.Add(cfgTimerBtn);
            focStack.Children.Add(btnRow);

            _planSessionTb = new TextBlock { Text = L.T("Layar aktif: 0j 00m", "Screen time: 0h 00m"), FontSize = 11.5, Foreground = _inkMuted, HorizontalAlignment = HorizontalAlignment.Center };
            focStack.Children.Add(_planSessionTb);

            var focCard = CreatePhoneBoxCard(focStack, null, null, new Thickness(20, 14, 20, 14), 22, _heroMediaBg);
            Grid.SetRow(focCard, 0);
            rightCol.Children.Add(focCard);

            // Bottom-Right: Quick Scratchpad (Catatan Cepat auto-save)
            var scratchDock = new DockPanel();
            var scratchTop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var scratchStatusTb = new TextBlock
            {
                Text = L.T("Tersimpan otomatis", "Auto-saved"),
                FontSize = 11,
                Foreground = _inkMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(scratchStatusTb, Dock.Right);
            scratchTop.Children.Add(scratchStatusTb);
            scratchTop.Children.Add(new TextBlock
            {
                Text = L.T("CATATAN CEPAT", "QUICK NOTES"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrAmber,
                VerticalAlignment = VerticalAlignment.Center
            });
            DockPanel.SetDock(scratchTop, Dock.Top);
            scratchDock.Children.Add(scratchTop);

            if (_scratchSaveTimer != null && _scratchSaveTimer.IsEnabled)
            {
                _scratchSaveTimer.Stop();
                ConfigManager.Save(_cfg);
            }
            _scratchSaveTimer = null;

            var scratchBox = new TextBox
            {
                Text = _cfg.Scratchpad ?? "",
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = _trackBg,
                Foreground = _inkPrimary,
                CaretBrush = _inkAccent,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 10, 12, 10),
                FontFamily = UiHelpers.UiFont,
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Top,
                ToolTip = L.T("Tulis ide, link, atau catatan cepat — otomatis tersimpan", "Write ideas, links, or quick notes — auto-saved")
            };
            scratchBox.PreviewMouseLeftButtonDown += (s, e) => FocusInputBox(scratchBox);
            scratchBox.TextChanged += (s, e) =>
            {
                _cfg.Scratchpad = scratchBox.Text ?? "";
                scratchStatusTb.Text = L.T("Menyimpan...", "Saving...");
                if (_scratchSaveTimer == null)
                {
                    _scratchSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
                    _scratchSaveTimer.Tick += (ts, te) =>
                    {
                        _scratchSaveTimer.Stop();
                        ConfigManager.Save(_cfg);
                        scratchStatusTb.Text = L.T("Tersimpan ✓", "Saved ✓");
                    };
                }
                _scratchSaveTimer.Stop();
                _scratchSaveTimer.Start();
            };
            scratchDock.Children.Add(scratchBox);

            var scratchCard = CreatePhoneBoxCard(scratchDock, null, null, new Thickness(20, 16, 20, 16), 22);
            Grid.SetRow(scratchCard, 2);
            rightCol.Children.Add(scratchCard);

            Grid.SetColumn(rightCol, 2);
            grid.Children.Add(rightCol);

            _planAgendaSig = "";
            return grid;
        }

        // =========================================================================
        // PAGE 2: ENLARGED PHONEBOX SYSTEM TELEMETRY
        // =========================================================================
        private UIElement BuildSystemPage()
        {
            var grid = new Grid { Height = MainStageHeight };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var cpuG = new Grid();
            cpuG.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cpuG.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var cpuHdr = new StackPanel { Margin = new Thickness(22, 16, 22, 0) };
            var cpuTop = new DockPanel();
            _sysCpuTempTb = new TextBlock { Text = "", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrAmber, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_sysCpuTempTb, Dock.Right);
            cpuTop.Children.Add(_sysCpuTempTb);
            _sysCpuModelTb = new TextBlock { Text = _mon.CpuModelName, FontSize = 11.5, Foreground = _inkMuted, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 210, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_sysCpuModelTb, Dock.Right);
            cpuTop.Children.Add(_sysCpuModelTb);
            cpuTop.Children.Add(new TextBlock { Text = L.T("PROSESOR & GPU", "PROCESSOR & GPU"), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(SemTeal), VerticalAlignment = VerticalAlignment.Center });
            cpuHdr.Children.Add(cpuTop);

            var procRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var gpuStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _sysGpuValTb = new TextBlock { Text = "GPU --%", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = BrSky, HorizontalAlignment = HorizontalAlignment.Right };
            _sysGpuModelTb = new TextBlock { Text = _mon.GpuModelName ?? "GPU", FontSize = 10.5, Foreground = _inkMuted, MaxWidth = 175, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Right };
            gpuStack.Children.Add(_sysGpuValTb);
            gpuStack.Children.Add(_sysGpuModelTb);
            DockPanel.SetDock(gpuStack, Dock.Right);
            procRow.Children.Add(gpuStack);

            _sysCpuValTb = new TextBlock { Text = "0%", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 38, FontWeight = FontWeights.SemiBold, Foreground = _inkPrimary };
            procRow.Children.Add(_sysCpuValTb);
            cpuHdr.Children.Add(procRow);
            Grid.SetRow(cpuHdr, 0);
            cpuG.Children.Add(cpuHdr);

            var cpuSpark = CreateWideSparkCanvas(ColTeal, out _sysCpuLine, out _sysCpuArea);
            Grid.SetRow(cpuSpark, 1);
            cpuG.Children.Add(cpuSpark);
            var c1 = CreatePhoneBoxCard(cpuG, _onOpenStats, L.T("Klik untuk detail proses CPU", "Click for CPU process details"), new Thickness(0), 22);
            c1.ClipToBounds = true;
            Grid.SetRow(c1, 0); Grid.SetColumn(c1, 0);
            grid.Children.Add(c1);

            var memGrid = new Grid();
            memGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            memGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            memGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var memTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _sysUptimeTb = new TextBlock { Text = "Up --", FontSize = 11.5, Foreground = _inkMuted, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_sysUptimeTb, Dock.Right);
            memTop.Children.Add(_sysUptimeTb);
            memTop.Children.Add(new TextBlock { Text = L.T("MEMORI & PENYIMPANAN", "MEMORY & STORAGE"), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(SemViolet), VerticalAlignment = VerticalAlignment.Center });
            Grid.SetRow(memTop, 0);
            memGrid.Children.Add(memTop);

            var memMid = new StackPanel();
            var ramHdr = new DockPanel { Margin = new Thickness(0, 2, 0, 4) };
            _sysRamValTb = new TextBlock { Text = "0 / 0 GB", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = _inkPrimary };
            DockPanel.SetDock(_sysRamValTb, Dock.Right);
            ramHdr.Children.Add(_sysRamValTb);
            ramHdr.Children.Add(new TextBlock { Text = "RAM", FontSize = 12, Foreground = _inkMuted });
            memMid.Children.Add(ramHdr);

            _sysRamFill = new Border { Height = 6.5, CornerRadius = new CornerRadius(3.2), Background = new SolidColorBrush(ColViolet), HorizontalAlignment = HorizontalAlignment.Left, Width = 140 };
            memMid.Children.Add(new Border { Height = 6.5, CornerRadius = new CornerRadius(3.2), Background = _trackBg, Margin = new Thickness(0, 0, 0, 9), Child = _sysRamFill });

            _sysDisksPanel = new StackPanel();
            memMid.Children.Add(_sysDisksPanel);
            Grid.SetRow(memMid, 1);
            memGrid.Children.Add(memMid);

            // Compact bottom action bar (always anchored cleanly without crowding drives)
            var memActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var optRamRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var optRamGlyph = UiHelpers.CreateGlyph("\uE9D9", 11, _inkAccent);
            optRamGlyph.Margin = new Thickness(0, 0, 5, 0);
            var optRamTxt = UiHelpers.CreateText(L.T("Optimalkan RAM", "Optimize RAM"), 10.5, _inkPrimary, FontWeights.SemiBold);
            optRamRow.Children.Add(optRamGlyph);
            optRamRow.Children.Add(optRamTxt);
            var optRamBtn = new Border
            {
                Background = _accentSoft,
                BorderBrush = _inkAccent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 4, 10, 4),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Pangkas cache memori latar belakang secara aman tanpa menutup aplikasi", "Safely trim unused background memory cache without closing apps"),
                Child = optRamRow
            };
            bool optBusy = false;
            optRamBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            optRamBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (optBusy) return;
                optBusy = true;
                optRamTxt.Text = L.T("Mengoptimalkan...", "Trimming...");
                optRamTxt.Foreground = _inkMuted;
                System.Threading.Tasks.Task.Run(() =>
                {
                    var res = NativeMethods.OptimizeSystemRam();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _mon.UpdateMetrics();
                        Tick(true);
                        if (res.CooldownSkipped)
                        {
                            optRamTxt.Text = L.T("✓ Baru dioptimalkan", "✓ Just trimmed");
                        }
                        else if (res.FreedMB > 0)
                        {
                            optRamTxt.Foreground = AuraTheme.BrushFromHex("#34D399");
                            optRamTxt.Text = string.Format("✓ -{0} MB ({1}% → {2}%)", res.FreedMB, res.BeforePercent, res.AfterPercent);
                        }
                        else
                        {
                            optRamTxt.Foreground = AuraTheme.BrushFromHex("#34D399");
                            optRamTxt.Text = L.T("✓ RAM Optimal", "✓ RAM Optimal");
                        }
                        var resetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                        resetTimer.Tick += (ts, te) =>
                        {
                            resetTimer.Stop();
                            optRamTxt.Foreground = _inkPrimary;
                            optRamTxt.Text = L.T("Optimalkan RAM", "Optimize RAM");
                            optBusy = false;
                        };
                        resetTimer.Start();
                    }));
                });
            };
            memActions.Children.Add(optRamBtn);

            var junkRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var junkGlyph = UiHelpers.CreateGlyph("\uE74D", 11, _inkSecondary);
            junkGlyph.Margin = new Thickness(0, 0, 5, 0);
            var junkTxt = UiHelpers.CreateText(L.T("Hapus Sampah", "Clean Junk"), 10.5, _inkPrimary, FontWeights.SemiBold);
            junkRow.Children.Add(junkGlyph);
            junkRow.Children.Add(junkTxt);
            var junkBtn = new Border
            {
                Background = _trackBg,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 4, 10, 4),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("Pindai & bersihkan file sementara dan cache secara aman", "Scan & safely clean temporary files and caches"),
                Child = junkRow
            };
            junkBtn.MouseEnter += (s, e) => junkBtn.BorderBrush = _cardHoverBorder;
            junkBtn.MouseLeave += (s, e) => junkBtn.BorderBrush = _cardBorder;
            junkBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            junkBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenJunkCleanerAtElement(junkBtn); };
            memActions.Children.Add(junkBtn);

            Grid.SetRow(memActions, 2);
            memGrid.Children.Add(memActions);

            var c2 = CreatePhoneBoxCard(memGrid, _onOpenStats, L.T("Klik untuk cek aplikasi pemakai RAM", "Click to inspect top RAM apps"), new Thickness(20, 14, 20, 12), 22);
            Grid.SetRow(c2, 0); Grid.SetColumn(c2, 2);
            grid.Children.Add(c2);

            var netG = new Grid();
            netG.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            netG.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var netHdr = new StackPanel { Margin = new Thickness(22, 18, 22, 0) };
            netHdr.Children.Add(new TextBlock { Text = L.T("JARINGAN", "NETWORK"), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(SemAmber) });
            var netVals = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            _sysNetDownTb = new TextBlock { Text = "↓ 0 KB/s", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(ColAmber), Margin = new Thickness(0, 0, 22, 0) };
            _sysNetUpTb = new TextBlock { Text = "↑ 0 KB/s", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(ColSky) };
            netVals.Children.Add(_sysNetDownTb);
            netVals.Children.Add(_sysNetUpTb);
            netHdr.Children.Add(netVals);
            Grid.SetRow(netHdr, 0);
            netG.Children.Add(netHdr);

            var netSpark = CreateWideSparkCanvas(ColAmber, out _sysNetDownLine, out _sysNetDownArea);
            _sysNetUpLine = new Polyline { Stroke = new SolidColorBrush(ColSky), StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
            netSpark.Children.Add(_sysNetUpLine);
            Grid.SetRow(netSpark, 1);
            netG.Children.Add(netSpark);
            var c3 = CreatePhoneBoxCard(netG, null, null, new Thickness(0), 22);
            c3.ClipToBounds = true;
            Grid.SetRow(c3, 2); Grid.SetColumn(c3, 0);
            grid.Children.Add(c3);

            var batStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            batStack.Children.Add(new TextBlock { Text = L.T("DAYA & SESI", "POWER & SESSION"), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = BrEmerald, Margin = new Thickness(0, 0, 0, 10) });
            _sysBatValTb = new TextBlock { Text = "100%", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 46, FontWeight = FontWeights.SemiBold, Foreground = _inkPrimary };
            _sysBatSubTb = new TextBlock { Text = L.T("Terhubung daya listrik", "Plugged in (AC)"), FontSize = 13.5, Foreground = _inkSecondary, Margin = new Thickness(0, 4, 0, 14) };
            _sysScreenTimeTb = new TextBlock { Text = L.T("Layar aktif hari ini: 0j 00m", "Screen time today: 0h 00m"), FontSize = 12.5, Foreground = _inkMuted };
            batStack.Children.Add(_sysBatValTb);
            batStack.Children.Add(_sysBatSubTb);
            batStack.Children.Add(_sysScreenTimeTb);
            var c4 = CreatePhoneBoxCard(batStack, _onOpenStats, L.T("Klik untuk Monitor Sistem", "Click for System Monitor"), new Thickness(22, 18, 22, 18), 22);
            Grid.SetRow(c4, 2); Grid.SetColumn(c4, 2);
            grid.Children.Add(c4);

            return grid;
        }

        private Grid CreateWideSparkCanvas(Color color, out Polyline line, out Polygon area)
        {
            var sparkGrid = new Grid { Margin = new Thickness(0, 10, 0, 0), ClipToBounds = true };
            var areaBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(100, color.R, color.G, color.B), 0.0));
            areaBrush.GradientStops.Add(new GradientStop(Color.FromArgb(6, color.R, color.G, color.B), 1.0));
            areaBrush.Freeze();
            area = new Polygon { Fill = areaBrush, IsHitTestVisible = false };
            line = new Polyline { Stroke = new SolidColorBrush(color), StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
            sparkGrid.Children.Add(area);
            sparkGrid.Children.Add(line);
            return sparkGrid;
        }

        private static void UpdateSparkline(Polyline line, Polygon area, List<double> values, double maxScale, double w, double h)
        {
            if (line == null || values == null || values.Count < 2 || w < 20 || h < 14) return;
            if (maxScale <= 0)
            {
                double peak = values.Max();
                maxScale = Math.Max(10.0, peak * 1.25);
            }
            int n = values.Count;
            var pts = new PointCollection(n);
            var areaPts = area != null ? new PointCollection(n + 2) : null;

            double padTop = 5.0;
            double usableH = Math.Max(8.0, h - padTop - 2.0);
            for (int i = 0; i < n; i++)
            {
                double x = (double)i / (n - 1) * w;
                double norm = Math.Max(0.0, Math.Min(1.0, values[i] / maxScale));
                double y = h - 2.0 - (norm * usableH);
                var pt = new Point(x, y);
                pts.Add(pt);
                if (areaPts != null) areaPts.Add(pt);
            }
            line.Points = pts;
            if (area != null && areaPts != null)
            {
                areaPts.Add(new Point(w, h));
                areaPts.Add(new Point(0, h));
                area.Points = areaPts;
            }
        }

        private Border CreateMediaBtn(string glyph, double size, string tip, Action onClick)
        {
            var g = UiHelpers.CreateGlyph(glyph, size, _inkPrimary);
            g.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = tip,
                Child = new Grid { Children = { g } }
            };
            b.MouseEnter += (s, e) => b.Background = _trackBg;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonDown += (s, e) => e.Handled = true;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        private void SetVolumeFromX(double x, double width)
        {
            if (width <= 0) width = 114;
            int pct = (int)Math.Round(Math.Max(0, Math.Min(100, (x / width) * 100.0)));
            AudioController.SetVolumePercent(pct);
            UpdateVolumeUi();
        }

        private void UpdateVolumeUi()
        {
            if (_volFill == null || _volNumTb == null) return;
            bool muted = AudioController.IsMuted();
            int vol = AudioController.GetVolumePercent();
            double fillW = muted ? 0 : (vol / 100.0) * 114.0;
            _volFill.Width = fillW;
            if (_volThumb != null) _volThumb.Margin = new Thickness(Math.Max(0, Math.Min(102, fillW - 6.0)), 0, 0, 0);
            _volNumTb.Text = muted ? "0" : vol.ToString();
            if (_volGlyph != null) _volGlyph.Text = muted || vol == 0 ? "\uE74F" : (vol < 45 ? "\uE993" : "\uE767");
        }

        private static Geometry WeatherVector(WeatherInfo w)
        {
            string c = (w != null && w.Condition != null) ? w.Condition.ToLowerInvariant() : "";
            string pathData;
            if (c.Contains("petir") || c.Contains("thunder"))
                pathData = "M6,14 H17 A3.5,3.5 0 0 0 17.5,7.1 A5,5 0 0 0 8,6.5 A3.5,3.5 0 0 0 6,14 Z M12,14 L10,18 H13 L11,22";
            else if (c.Contains("hujan") || c.Contains("rain") || c.Contains("gerimis") || c.Contains("shower"))
                pathData = "M6,13.5 H17 A3.5,3.5 0 0 0 17.5,6.6 A5,5 0 0 0 8,6 A3.5,3.5 0 0 0 6,13.5 Z M8.5,16.5 L7.5,20 M12.5,16.5 L11.5,20 M16.5,16.5 L15.5,20";
            else if (c.Contains("awan") || c.Contains("cloud") || c.Contains("mendung") || c.Contains("kabut") || c.Contains("mist") || c.Contains("fog"))
                pathData = "M6,16 H17.5 A3.8,3.8 0 0 0 18,8.5 A5.2,5.2 0 0 0 8,7.8 A4,4 0 0 0 6,16 Z";
            else if (w != null && w.IsNight)
                pathData = "M18,14.5 A6.5,6.5 0 1 1 9.5,6 A5,5 0 0 0 18,14.5 Z";
            else
                pathData = "M12,7.5 A4.5,4.5 0 1 1 11.99,7.5 Z M12,2.5 V4.5 M12,19.5 V21.5 M2.5,12 H4.5 M19.5,12 H21.5 M5.3,5.3 L6.7,6.7 M17.3,17.3 L18.7,18.7 M18.7,5.3 L17.3,6.7 M6.7,17.3 L5.3,18.7";

            try { var g = Geometry.Parse(pathData); g.Freeze(); return g; }
            catch { return Geometry.Empty; }
        }

        private Border CreateMusicQuickPill(string glyph, string label, string tip, Action onClick)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = UiHelpers.CreateGlyph(glyph, 9.8, BrRose);
            ic.Margin = new Thickness(0, 0, 4, 0);
            var tb = UiHelpers.CreateText(label, 10, _inkSecondary, FontWeights.SemiBold);
            row.Children.Add(ic);
            row.Children.Add(tb);

            var b = new Border
            {
                Background = _trackBg,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 2.5, 8, 2.5),
                Margin = new Thickness(5, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = tip,
                Child = row
            };
            b.MouseEnter += (s, e) => { b.BorderBrush = _cardHoverBorder; tb.Foreground = _inkPrimary; };
            b.MouseLeave += (s, e) => { b.BorderBrush = _cardBorder; tb.Foreground = _inkSecondary; };
            b.MouseLeftButtonDown += (s, e) => e.Handled = true;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        private static string FormatMediaTime(TimeSpan ts)
        {
            if (ts < TimeSpan.Zero) ts = TimeSpan.Zero;
            if (ts.TotalHours >= 1.0) return string.Format("{0}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            return string.Format("{0}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);
        }

        private void PreviewSeekFromX(double x)
        {
            if (_mediaProgHost == null || _mediaDuration <= TimeSpan.Zero) return;
            double w = _mediaProgHost.ActualWidth;
            if (w <= 10) return;
            double ratio = Math.Max(0, Math.Min(1, x / w));
            double px = ratio * w;
            if (_mediaProgFill != null) _mediaProgFill.Width = px;
            if (_mediaProgThumb != null) _mediaProgThumb.Margin = new Thickness(Math.Max(0, Math.Min(w - 12, px - 6)), 0, 0, 0);
            if (_mediaLeftTimeTb != null) _mediaLeftTimeTb.Text = FormatMediaTime(TimeSpan.FromSeconds(_mediaDuration.TotalSeconds * ratio));
        }

        private void UpdateMediaTimelineUi()
        {
            if (!_hasActiveMedia || _draggingSeek || _mediaProgHost == null) return;
            double w = _mediaProgHost.ActualWidth;
            if (w <= 10) w = 400;

            if (_mediaDuration > TimeSpan.Zero)
            {
                var pos = _mediaBasePos;
                if (_mediaIsPlaying && _mediaTimelineRef != DateTimeOffset.MinValue)
                {
                    var dt = DateTimeOffset.UtcNow - _mediaTimelineRef;
                    if (dt.TotalSeconds > 0 && dt.TotalHours < 4) pos += dt;
                }
                if (pos > _mediaDuration) pos = _mediaDuration;
                double ratio = Math.Max(0, Math.Min(1, pos.TotalSeconds / _mediaDuration.TotalSeconds));
                double px = ratio * w;
                if (_mediaProgFill != null) _mediaProgFill.Width = px;
                if (_mediaProgThumb != null) _mediaProgThumb.Margin = new Thickness(Math.Max(0, Math.Min(w - 12, px - 6)), 0, 0, 0);
                if (_mediaLeftTimeTb != null) _mediaLeftTimeTb.Text = FormatMediaTime(pos);
                if (_mediaRightTimeTb != null) _mediaRightTimeTb.Text = FormatMediaTime(_mediaDuration);
            }
            else
            {
                double px = _mediaIsPlaying ? (w * 0.55) : (w * 0.25);
                if (_mediaProgFill != null) _mediaProgFill.Width = px;
                if (_mediaProgThumb != null) _mediaProgThumb.Margin = new Thickness(Math.Max(0, px - 6), 0, 0, 0);
                if (_mediaLeftTimeTb != null) _mediaLeftTimeTb.Text = _mediaIsPlaying ? "Live" : L.T("Dijeda", "Paused");
                if (_mediaRightTimeTb != null) _mediaRightTimeTb.Text = "Stream";
            }
        }

        private void FocusActiveMediaWindow()
        {
            if (!_hasActiveMedia || _mediaSourceTb == null) return;
            try
            {
                string src = (_mediaSourceTb.Text ?? "").Trim().ToLowerInvariant();
                var myHwnd = new WindowInteropHelper(this).Handle;
                var wins = NativeMethods.GetOpenWindows(_ownerBarHwnd);
                WindowInfo match = null;
                foreach (var w in wins)
                {
                    if (w.Handle == myHwnd) continue;
                    string p = (w.ProcessName ?? "").ToLowerInvariant();
                    string t = (w.Title ?? "").ToLowerInvariant();
                    if ((src.Contains("chrome") && p.Contains("chrome")) ||
                        (src.Contains("edge") && p.Contains("msedge")) ||
                        (src.Contains("firefox") && p.Contains("firefox")) ||
                        (src.Contains("brave") && p.Contains("brave")) ||
                        (src.Contains("spotify") && p.Contains("spotify")) ||
                        (src.Contains("media") && (p.Contains("media") || p.Contains("music") || t.Contains("media player"))) ||
                        (!string.IsNullOrEmpty(src) && src.Length >= 3 && (p.Contains(src) || t.Contains(src))))
                    {
                        match = w;
                        break;
                    }
                }
                if (match != null)
                {
                    if (NativeMethods.IsIconic(match.Handle))
                        NativeMethods.ShowWindow(match.Handle, 9);
                    NativeMethods.SwitchToThisWindow(match.Handle, true);
                }
            }
            catch { }
            finally { _mediaRefreshing = false; }
        }

        private void ScheduleQuickMediaRefresh()
        {
            if (_quickMediaTimer == null)
            {
                _quickMediaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
                _quickMediaTimer.Tick += (s, e) => { _quickMediaTimer.Stop(); RefreshMediaAsync(); };
            }
            _quickMediaTimer.Stop();
            _quickMediaTimer.Start();
        }

        private void UpdateTimerFallbackText()
        {
            if (_mediaTitleTb == null || _hasActiveMedia) return;
            string tStr = _getTimerDisplay != null ? _getTimerDisplay() : "25:00";
            bool running = _isTimerRunning != null && _isTimerRunning();
            if (_mediaLiveDot != null) _mediaLiveDot.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            if (_hudEqPanel != null) _hudEqPanel.Visibility = Visibility.Collapsed;
            if (_mediaSourceTb != null) _mediaSourceTb.Text = L.T("FOKUS", "FOCUS");
            if (_mediaQuickLaunchPanel != null) _mediaQuickLaunchPanel.Visibility = Visibility.Visible;
            if (_mediaSwitchSrcBtn != null) _mediaSwitchSrcBtn.Visibility = Visibility.Collapsed;
            _mediaTitleTb.Text = running
                ? (L.T("Fokus Berjalan", "Focus Active") + " · " + tStr)
                : (L.T("Sesi Fokus", "Focus Session") + " · " + tStr);
            _mediaArtistTb.Text = running
                ? L.T("Tetap fokus — klik jeda kapan saja", "Stay focused — pause anytime")
                : L.T("Klik Play untuk mulai, atau putar musik", "Click Play to start, or play music");
            if (_mediaPlayGlyph != null) _mediaPlayGlyph.Text = running ? "\uE769" : "\uE768";
            if (_mediaBadgeGlyph != null) _mediaBadgeGlyph.Text = "\uE916";
            if (_mediaArtWrap != null) _mediaArtWrap.Visibility = Visibility.Collapsed;
            if (_mediaFallbackBadge != null) _mediaFallbackBadge.Visibility = Visibility.Visible;
            if (_mediaBgImg != null) { _mediaBgImg.Source = null; _mediaBgImg.Visibility = Visibility.Collapsed; }
            if (_mediaBgScrim != null) _mediaBgScrim.Visibility = Visibility.Collapsed;
            if (_mediaLeftTimeTb != null) _mediaLeftTimeTb.Text = running ? L.T("Berjalan", "Running") : L.T("Siap", "Ready");
            if (_mediaRightTimeTb != null) _mediaRightTimeTb.Text = tStr;
            double w = (_mediaProgHost != null && _mediaProgHost.ActualWidth > 10) ? _mediaProgHost.ActualWidth : 400;
            double pw = running ? (w * 0.55) : (w * 0.22);
            if (_mediaProgFill != null) _mediaProgFill.Width = pw;
            if (_mediaProgThumb != null) _mediaProgThumb.Margin = new Thickness(Math.Max(0, pw - 6), 0, 0, 0);
        }

        private async void RefreshMediaAsync()
        {
            if (_activePage != 0 || _mediaTitleTb == null || _mediaRefreshing) return;
            _mediaRefreshing = true;
            try
            {
                var info = await SystemMonitor.GetMediaStateAsync();
                bool timerBusy = _isTimerRunning != null && _isTimerRunning();
                if (info.HasMedia && !timerBusy)
                {
                    _hasActiveMedia = true;
                    _mediaIsPlaying = info.IsPlaying;
                    _mediaCanSeek = info.CanSeek;
                    _mediaBasePos = info.Position;
                    _mediaDuration = info.Duration;
                    _mediaTimelineRef = info.TimelineUpdatedAt;

                    if (_mediaLiveDot != null) _mediaLiveDot.Visibility = info.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
                    if (_hudEqPanel != null) _hudEqPanel.Visibility = info.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
                    if (_mediaSourceTb != null) _mediaSourceTb.Text = string.IsNullOrEmpty(info.SourceName) ? "NOW PLAYING" : info.SourceName;
                    if (_mediaQuickLaunchPanel != null) _mediaQuickLaunchPanel.Visibility = Visibility.Collapsed;
                    if (_mediaSwitchSrcBtn != null) _mediaSwitchSrcBtn.Visibility = (info.SessionCount > 1) ? Visibility.Visible : Visibility.Collapsed;

                    _mediaTitleTb.Text = info.Title;
                    string sub = info.Artist;
                    if (!string.IsNullOrEmpty(info.Album) && !string.Equals(info.Album, info.Title, StringComparison.OrdinalIgnoreCase))
                        sub = string.IsNullOrEmpty(sub) ? info.Album : (sub + " · " + info.Album);
                    _mediaArtistTb.Text = string.IsNullOrEmpty(sub) ? (info.IsPlaying ? L.T("Sedang diputar", "Now playing") : L.T("Dijeda", "Paused")) : sub;
                    if (_mediaPlayGlyph != null) _mediaPlayGlyph.Text = info.IsPlaying ? "\uE769" : "\uE768";
                    if (_mediaBadgeGlyph != null) _mediaBadgeGlyph.Text = "\uE8D6";

                    UpdateMediaTimelineUi();

                    if (info.DominantColor != _lastMediaAccent)
                    {
                        _lastMediaAccent = info.DominantColor;
                        if (_mediaCard != null) _mediaCard.Background = CreateHeroMediaBrush(_lastMediaAccent);
                    }

                    if (_mediaArtWrap != null && _mediaArtImg != null && _mediaFallbackBadge != null)
                    {
                        if (info.Thumbnail != null)
                        {
                            _mediaArtImg.Source = info.Thumbnail;
                            _mediaArtWrap.Visibility = Visibility.Visible;
                            _mediaFallbackBadge.Visibility = Visibility.Collapsed;
                            if (_mediaBgImg != null)
                            {
                                _mediaBgImg.Source = info.Thumbnail;
                                _mediaBgImg.Visibility = Visibility.Visible;
                            }
                            if (_mediaBgScrim != null) _mediaBgScrim.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            _mediaArtWrap.Visibility = Visibility.Collapsed;
                            _mediaFallbackBadge.Visibility = Visibility.Visible;
                            if (_mediaBgImg != null) { _mediaBgImg.Source = null; _mediaBgImg.Visibility = Visibility.Collapsed; }
                            if (_mediaBgScrim != null) _mediaBgScrim.Visibility = Visibility.Collapsed;
                        }
                    }
                }
                else
                {
                    _hasActiveMedia = false;
                    _mediaIsPlaying = false;
                    _mediaDuration = TimeSpan.Zero;
                    if (_lastMediaAccent != null)
                    {
                        _lastMediaAccent = null;
                        if (_mediaCard != null) _mediaCard.Background = CreateHeroMediaBrush(null);
                    }
                    UpdateTimerFallbackText();
                }
            }
            catch { }
            finally { _mediaRefreshing = false; }
        }

        private void Tick(bool force = false)
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;

            var myHwnd = new WindowInteropHelper(this).Handle;
            // Keep HUD pinned above Progman/DefView (skip while user is actively typing in Planner or viewing a HUD flyout)
            if (_activeHudFlyout == null && !IsActive)
                NativeMethods.SendToBottom(myHwnd);

            // AUTO-PAUSE when desktop is completely covered by a maximized/fullscreen app or game -> < 0.5% idle CPU!
            // Still allow a single repaint when async Weather / Prayer Times finish loading after boot.
            bool asyncDataArrived = (!_paintedLoadedWeather && _mon.Weather != null && _mon.Weather.Loaded)
                                 || (!_paintedLoadedPrayer && _mon.PrayerTimes != null && _mon.PrayerTimes.Loaded);
            if (!force && !asyncDataArrived && NativeMethods.IsDesktopObscured(_ownerBarHwnd, myHwnd))
                return;
            if (_mon.Weather != null && _mon.Weather.Loaded) _paintedLoadedWeather = true;
            if (_mon.PrayerTimes != null && _mon.PrayerTimes.Loaded) _paintedLoadedPrayer = true;

            var now = DateTime.Now;
            var st = TimeSpan.FromSeconds(_cfg.ScreenTimeSeconds);
            string stStr = L.FormatHoursMinutes((int)st.TotalHours, st.Minutes);
            string batStr = _mon.HasBattery ? (_mon.BatteryPercent + "%" + (_mon.IsCharging ? " ⚡" : "")) : "AC";

            if (_activePage == 0)
            {
                if (_statusStripTb != null)
                {
                    string nextP = (_cfg.ShowPrayerTimes && _mon.PrayerTimes != null && _mon.PrayerTimes.Loaded)
                        ? _mon.PrayerTimes.GetNextPrayerSummary()
                        : "";
                    string nextStatus = !string.IsNullOrEmpty(nextP)
                        ? string.Format("{0}  ·  {1} {2}  ·  {3}", batStr, L.T("Aktif", "Active"), stStr, nextP)
                        : string.Format("{0}  ·  {1} {2}  ·  {3} {4}", Environment.MachineName, L.T("Daya", "Power"), batStr, L.T("Aktif", "Active"), stStr);
                    if (nextStatus != _lastStatusStripStr) { _lastStatusStripStr = nextStatus; _statusStripTb.Text = nextStatus; }
                }

                string hStr = now.ToString("HH");
                string mStr = now.ToString("mm");
                string dStr = L.IsEn ? now.ToString("dddd, MMMM d", L.Culture) : now.ToString("dddd, d MMMM", L.Culture);
                if (_hourTb != null && hStr != _lastHourStr) { _lastHourStr = hStr; _hourTb.Text = hStr; }
                if (_minTb != null && mStr != _lastMinStr) { _lastMinStr = mStr; _minTb.Text = mStr; }
                if (_secTb != null) _secTb.Text = now.ToString("ss");
                if (_dateTb != null && dStr != _lastDateStr) { _lastDateStr = dStr; _dateTb.Text = dStr; }

                var w = _mon.Weather;
                if (w != null && _weatherTempTb != null)
                {
                    string wSig = (w.Condition ?? "") + "|" + (w.IsNight ? "1" : "0");
                    if (_weatherIconPath != null && wSig != _lastWeatherIconSig)
                    {
                        _lastWeatherIconSig = wSig;
                        _weatherIconPath.Data = WeatherVector(w);
                    }
                    _weatherTempTb.Text = w.TempC;
                    _weatherCondTb.Text = L.WeatherCondition(w.Condition) + " · " + w.City;
                    _weatherSubTb.Text = (string.IsNullOrEmpty(w.HighLow) ? "" : w.HighLow)
                        + (string.IsNullOrEmpty(w.Humidity) ? "" : " · " + L.T("Lembap ", "Humidity ") + w.Humidity);
                }

                int statCount = Math.Max(1, VisibleHomeStatCardCount);
                double cardW = Math.Max(180, (MainStageWidth - ((statCount - 1) * 14.0)) / statCount);
                if (_homeCpuValTb != null)
                {
                    _homeCpuValTb.Text = string.Format("{0:0}%", _mon.CpuPercent);
                    var parts = new List<string>();
                    if (_mon.HasGpuSensor) parts.Add(string.Format("GPU {0:0}%", _mon.GpuPercent));
                    if (_mon.HasTempSensor) parts.Add(string.Format("{0:0}°C", _mon.CpuTempC));
                    if (parts.Count == 0) parts.Add(Environment.ProcessorCount + L.T(" Thread", " Threads"));
                    _homeCpuSubTb.Text = string.Join(" · ", parts);
                    UpdateSparkline(_homeCpuLine, _homeCpuArea, _mon.CpuHistory, 100.0, cardW, 48);
                }
                if (_homeRamValTb != null)
                {
                    _homeRamValTb.Text = string.Format("{0:0.0} GB", _mon.RamUsedGB);
                    _homeRamSubTb.Text = string.Format(L.T("dari {0:0.0} GB ({1:0}%)", "of {0:0.0} GB ({1:0}%)"), _mon.RamTotalGB, _mon.RamPercent);
                    UpdateSparkline(_homeRamLine, _homeRamArea, _mon.RamHistory, 100.0, cardW, 48);
                }
                if (_homeNetValTb != null)
                {
                    _homeNetValTb.Text = SystemMonitor.FormatSpeed(_mon.DownloadKBps);
                    _homeNetSubTb.Text = "↑ " + SystemMonitor.FormatSpeed(_mon.UploadKBps) + (_mon.IsOnline ? " · Online" : " · Offline");
                    UpdateSparkline(_homeNetLine, _homeNetArea, _mon.NetDownHistory, 0, cardW, 48);
                }
                RenderCompactDisks(cardW - 36);

                int pendingNow = GetTodayPendingAgendaCount();
                if (pendingNow != _lastPendingAgendaCount) RenderPageDots();

                if (!_draggingVol)
                {
                    _volPollTick++;
                    if (_volPollTick >= 3)
                    {
                        _volPollTick = 0;
                        UpdateVolumeUi();
                    }
                }
                if (_hasActiveMedia)
                {
                    UpdateMediaTimelineUi();
                    if (_mediaIsPlaying && _hudEqBars != null && _hudEqPanel != null && _hudEqPanel.Visibility == Visibility.Visible)
                    {
                        for (int eb = 0; eb < _hudEqBars.Length; eb++)
                            _hudEqBars[eb].Height = _hudEqRng.Next(3, 12);
                    }
                }
                else UpdateTimerFallbackText();

                _mediaPollTick++;
                if (_mediaPollTick >= 2)
                {
                    _mediaPollTick = 0;
                    RefreshMediaAsync();
                }
            }
            else if (_activePage == 1)
            {
                RenderPlannerAgenda(false);
                string tStr = _getTimerDisplay != null ? _getTimerDisplay() : "25:00";
                bool running = _isTimerRunning != null && _isTimerRunning();
                if (_planFocusBigTb != null) _planFocusBigTb.Text = tStr;
                if (_planFocusSubTb != null) _planFocusSubTb.Text = running ? L.T("Sesi fokus sedang berjalan", "Focus session running") : L.T("Klik Play untuk mulai", "Click Play to start");
                if (_planFocusPlayGlyph != null) _planFocusPlayGlyph.Text = running ? "\uE769" : "\uE768";
                if (_planSessionTb != null) _planSessionTb.Text = L.T("Layar aktif: ", "Screen time: ") + stStr + "  ·  " + L.T("Daya ", "Power ") + batStr;
            }
            else if (_activePage == 2)
            {
                double wideW = Math.Max(320, (MainStageWidth - 16) / 2.0);
                if (_sysCpuValTb != null)
                {
                    _sysCpuValTb.Text = string.Format("{0:0}%", _mon.CpuPercent);
                    if (_sysCpuTempTb != null)
                    {
                        _sysCpuTempTb.Text = _mon.HasTempSensor ? string.Format("{0:0.0}°C", _mon.CpuTempC) : "Suhu N/A";
                        _sysCpuTempTb.Foreground = _mon.HasTempSensor && _mon.CpuTempC >= 80.0 ? BrDanger : (_mon.HasTempSensor ? BrAmber : _inkDim);
                    }
                    if (_sysGpuValTb != null)
                    {
                        _sysGpuValTb.Text = _mon.HasGpuSensor ? string.Format("GPU {0:0}%", _mon.GpuPercent) : "GPU N/A";
                    }
                    UpdateSparkline(_sysCpuLine, _sysCpuArea, _mon.CpuHistory, 100.0, wideW, 118);
                }
                if (_sysRamValTb != null && _sysRamFill != null)
                {
                    _sysRamValTb.Text = string.Format("{0:0.1} / {1:0.1} GB ({2:0}%)", _mon.RamUsedGB, _mon.RamTotalGB, _mon.RamPercent);
                    _sysRamFill.Width = Math.Max(10, (_mon.RamPercent / 100.0) * (wideW - 48));
                    ulong upMs = 0;
                    try { upMs = NativeMethods.GetTickCount64(); } catch { }
                    var up = TimeSpan.FromMilliseconds(upMs);
                    _sysUptimeTb.Text = string.Format("Up {0}j {1:00}m", (int)up.TotalHours, up.Minutes);
                    RenderDetailedDisks(wideW - 48);
                }
                if (_sysNetDownTb != null)
                {
                    _sysNetDownTb.Text = "↓ " + SystemMonitor.FormatSpeed(_mon.DownloadKBps);
                    _sysNetUpTb.Text = "↑ " + SystemMonitor.FormatSpeed(_mon.UploadKBps);
                    double peak = Math.Max(20.0, Math.Max(_mon.NetDownHistory.DefaultIfEmpty(0).Max(), _mon.NetUpHistory.DefaultIfEmpty(0).Max()) * 1.25);
                    UpdateSparkline(_sysNetDownLine, _sysNetDownArea, _mon.NetDownHistory, peak, wideW, 130);
                    UpdateSparkline(_sysNetUpLine, null, _mon.NetUpHistory, peak, wideW, 130);
                }
                if (_sysBatValTb != null)
                {
                    _sysBatValTb.Text = _mon.HasBattery ? (_mon.BatteryPercent + "%") : "AC";
                    _sysBatSubTb.Text = !string.IsNullOrEmpty(_mon.BatteryRemainingText)
                        ? _mon.BatteryRemainingText
                        : (_mon.HasBattery ? (_mon.IsCharging ? L.T("Sedang Mengisi Daya ⚡", "Charging ⚡") : L.T("Mode Baterai", "On Battery")) : L.T("Daya Listrik Langsung", "AC Power"));
                    _sysScreenTimeTb.Text = L.T("Layar aktif hari ini: ", "Screen time today: ") + stStr + "  ·  " + (_mon.IsOnline ? "Online" : "Offline");
                }
            }

            _shortcutsPollTick++;
            if (_shortcutsPollTick >= 5)
            {
                _shortcutsPollTick = 0;
                RefreshDesktopShortcuts(false);
            }
        }

        private void RenderCompactDisks(double barW)
        {
            if (_homeDiskPanel == null) return;
            var drives = _mon.Drives.Take(2).ToList();
            string sig = string.Join(",", drives.Select(d => d.Name + ":" + Math.Round(d.UsedPercent) + ":" + Math.Round(d.FreeGB)));
            if (sig == _lastCompactDiskSig) return;
            _lastCompactDiskSig = sig;

            _homeDiskPanel.Children.Clear();
            if (_homeAgendaHintTb != null)
            {
                double totalFree = _mon.Drives.Sum(d => d.FreeGB);
                _homeAgendaHintTb.Text = totalFree > 0 ? string.Format(L.T("{0:0} GB kosong", "{0:0} GB free"), totalFree) : L.T("Detail →", "Details →");
            }

            double usableBarW = Math.Max(120, barW);
            foreach (var d in drives)
            {
                var row = new StackPanel { Margin = new Thickness(0, 2, 0, 9) };
                var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var pctTb = new TextBlock { Text = string.Format("{0:0}%", d.UsedPercent), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _inkPrimary };
                DockPanel.SetDock(pctTb, Dock.Right);
                top.Children.Add(pctTb);
                top.Children.Add(new TextBlock { Text = string.Format(L.T("{0} · {1:0} GB kosong", "{0} · {1:0} GB free"), d.Name, d.FreeGB), FontSize = 11.5, Foreground = _inkMuted });
                row.Children.Add(top);

                var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = d.UsedPercent > 88 ? BrDanger : SemBrSky, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, (d.UsedPercent / 100.0) * usableBarW) };
                row.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = _trackBg, Child = fill });
                _homeDiskPanel.Children.Add(row);
            }
        }

        private void RenderDetailedDisks(double barMaxW)
        {
            if (_sysDisksPanel == null) return;
            string sig = string.Join(",", _mon.Drives.Take(3).Select(d => d.Name + ":" + Math.Round(d.UsedPercent) + ":" + Math.Round(d.UsedGB)));
            if (sig == _lastDetailedDiskSig) return;
            _lastDetailedDiskSig = sig;

            _sysDisksPanel.Children.Clear();
            foreach (var d in _mon.Drives.Take(2))
            {
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
                var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var val = new TextBlock { Text = string.Format("{0:0} / {1:0} GB ({2:0}%)", d.UsedGB, d.TotalGB, d.UsedPercent), FontSize = 11.8, Foreground = _inkSecondary };
                DockPanel.SetDock(val, Dock.Right);
                top.Children.Add(val);
                top.Children.Add(new TextBlock { Text = "Disk " + d.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _inkMuted });
                row.Children.Add(top);

                var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = d.UsedPercent > 88 ? BrDanger : BrSky, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, (d.UsedPercent / 100.0) * Math.Max(140, barMaxW)) };
                row.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = _trackBg, Child = fill });
                _sysDisksPanel.Children.Add(row);
            }
        }

        private void RenderPlannerAgenda(bool force)
        {
            if (_planAgendaList == null || _planAgendaHeaderTb == null) return;
            string key = DateTime.Today.ToString("yyyy-MM-dd");
            var items = (_cfg.Todos ?? new List<TodoItem>()).Where(t => t != null && !t.Done && (string.IsNullOrEmpty(t.DateKey) || t.DateKey == key)).ToList();
            string sig = string.Join("|", items.Select(i => i.Text)) + "#" + items.Count;
            if (!force && sig == _planAgendaSig) return;
            _planAgendaSig = sig;

            _planAgendaList.Children.Clear();
            _planAgendaHeaderTb.Text = L.T("AGENDA HARI INI  (", "TODAY'S AGENDA  (") + items.Count + ")";

            if (items.Count == 0)
            {
                _planAgendaList.Children.Add(new TextBlock
                {
                    Text = L.T("Belum ada agenda hari ini. Tulis tugas di atas lalu tekan Enter.", "No tasks for today. Type one above and press Enter."),
                    FontSize = 13,
                    Foreground = _inkMuted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 12, 0, 0)
                });
                return;
            }

            foreach (var item in items.Take(8))
            {
                var todo = item;
                var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6), Cursor = Cursors.Hand, ToolTip = L.T("Klik untuk tandai selesai", "Click to mark done") };
                var ring = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    BorderBrush = new SolidColorBrush(ColSky),
                    BorderThickness = new Thickness(1.8),
                    Background = Brushes.Transparent,
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(ring, Dock.Left);
                row.Children.Add(ring);

                if (!string.IsNullOrEmpty(todo.DueTime))
                {
                    var dueBadge = new Border
                    {
                        Background = _accentSoft,
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(6, 1.5, 6, 1.5),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = "⏰ " + todo.DueTime,
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = _inkAccent
                        }
                    };
                    DockPanel.SetDock(dueBadge, Dock.Right);
                    row.Children.Add(dueBadge);
                }

                var lbl = new TextBlock
                {
                    Text = todo.Text,
                    FontSize = 14.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = _inkPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                row.Children.Add(lbl);

                row.MouseEnter += (s, e) => { ring.Background = _accentSoft; lbl.Opacity = 0.8; };
                row.MouseLeave += (s, e) => { ring.Background = Brushes.Transparent; lbl.Opacity = 1.0; };
                row.MouseLeftButtonDown += (s, e) => e.Handled = true;
                row.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    todo.Done = true;
                    ConfigManager.Save(_cfg);
                    RenderPlannerAgenda(true);
                };
                _planAgendaList.Children.Add(row);
            }
        }

        private bool TryGetScreenDip(Visual visual, Point localOffset, out Point screenDip)
        {
            screenDip = new Point(Left + Width * 0.5, Top + Height * 0.5);
            if (visual == null || PresentationSource.FromVisual(visual) == null) return false;
            try
            {
                double dpi = GetDpiScale();
                if (dpi <= 0) dpi = 1.0;
                var pt = visual.PointToScreen(localOffset);
                screenDip = new Point(pt.X / dpi, pt.Y / dpi);
                return true;
            }
            catch { return false; }
        }

        private void OpenJunkCleanerAtElement(FrameworkElement anchor)
        {
            var jf = new JunkCleanerFlyout(_theme, _onJunkCleaned, () =>
            {
                _mon.UpdateMetrics();
                RefreshDesktopShortcuts(true);
                Tick(true);
            });
            double left = Left + Width / 2.0 - 192;
            double top = Top + 80;
            Point ptDip;
            if (anchor != null && TryGetScreenDip(anchor, new Point(0, anchor.ActualHeight + 6), out ptDip))
            {
                left = ptDip.X - 80;
                top = ptDip.Y;
            }
            OpenHudFlyout(jf, left, top);
        }
    }
}
