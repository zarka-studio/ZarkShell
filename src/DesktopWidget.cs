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
        private static readonly Color ColTeal = Color.FromRgb(45, 212, 191);     // CPU
        private static readonly Color ColViolet = Color.FromRgb(167, 139, 250);  // RAM
        private static readonly Color ColAmber = Color.FromRgb(245, 158, 11);    // Network
        private static readonly Color ColSky = Color.FromRgb(56, 189, 248);      // Storage / Info
        private static readonly Color ColEmerald = Color.FromRgb(52, 211, 153);  // Battery / Online
        private static readonly Color ColRose = Color.FromRgb(236, 72, 153);     // Media source tag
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
        private Grid _pageHost;
        private StackPanel _dotsPanel;
        private Grid _deckRailGrid;
        private Border _shortcutsCard;
        private StackPanel _shortcutsStrip;
        private TextBlock _shortcutsCountTb;
        private string _shortcutsSig = "";
        private int _shortcutsPollTick = 0;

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

        private double MainStageHeight
        {
            get
            {
                var mon = _targetMonitor ?? MonitorManager.ResolveHudTarget(_cfg, _barMonitor);
                double safeLeft, safeTop, safeW, safeH;
                GetSafeDesktopZoneDip(mon, out safeLeft, out safeTop, out safeW, out safeH);

                bool hasShelf = _cfg == null || _cfg.ShowHudShortcutsShelf;
                double shelfReserve = hasShelf ? (ShortcutShelfHeight + 10.0) : 0.0;
                double dotsReserve = hasShelf ? 42.0 : 34.0;
                double ideal = Math.Round(Math.Min(432.0, Math.Max(220.0, safeH * 0.67)));
                double maxFit = Math.Max(210.0, Math.Round(safeH - dotsReserve - shelfReserve - 24.0));
                return Math.Min(ideal, maxFit);
            }
        }
        private const double ShortcutShelfHeight = 94;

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
            Action<string> onJunkCleaned = null)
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
            double target = Math.Round(safeW * 0.90);
            return Math.Round(Math.Min(Math.Min(1360.0, safeW - 32.0), Math.Max(minW, target)));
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
                byte aTop = (byte)Math.Max(16, Math.Min(232, Math.Round(235.0 * hudOp)));
                byte aBot = (byte)Math.Max(22, Math.Min(244, Math.Round(252.0 * hudOp)));
                var bg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, 15, 18, 28), 0.0));
                bg.GradientStops.Add(new GradientStop(Color.FromArgb(aBot, 10, 12, 20), 1.0));
                bg.Freeze();
                _cardBg = bg;
                _heroMediaBg = CreateHeroMediaBrush(_lastMediaAccent);
                _cardBorder = AuraTheme.BrushFromHex(lowOp ? "#2EFFFFFF" : "#1CFFFFFF");
                _cardHoverBorder = AuraTheme.BrushFromHex("#44FFFFFF");
                _trackBg = AuraTheme.BrushFromHex("#26FFFFFF");
                _inkPrimary = AuraTheme.BrushFromHex("#F8FAFC");
                _inkSecondary = AuraTheme.BrushFromHex("#E2E8F0");
                _inkMuted = AuraTheme.BrushFromHex("#CBD5E1");
                _inkDim = AuraTheme.BrushFromHex("#64748B");
                _cardShadow = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.36 * Math.Max(0.35, hudOp), Color = Colors.Black };
                _cardShadow.Freeze();
            }

            _heroTextShadow = new DropShadowEffect
            {
                BlurRadius = _surface.IsLightRegion ? 8 : 12,
                ShadowDepth = 1.5,
                Direction = 270,
                Opacity = _surface.IsLightRegion ? 0.45 : 0.65,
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

        private Border CreatePhoneBoxCard(UIElement child, Action onClick = null, string tooltip = null, Thickness? padding = null, double radius = 22, Brush customBg = null)
        {
            var hoverScale = new ScaleTransform(1.0, 1.0);
            var card = new Border
            {
                Background = customBg ?? _cardBg,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(radius),
                Padding = padding ?? new Thickness(18, 16, 18, 16),
                Effect = _cardShadow,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = hoverScale,
                Child = child
            };
            if (customBg == null) _hudSurfaceCards.Add(card);
            if (!string.IsNullOrEmpty(tooltip)) card.ToolTip = tooltip;
            if (onClick != null)
            {
                card.Cursor = Cursors.Hand;
                card.MouseEnter += (s, e) =>
                {
                    card.BorderBrush = _cardHoverBorder;
                    var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                    hoverScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.012, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
                    hoverScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.012, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
                };
                card.MouseLeave += (s, e) =>
                {
                    card.BorderBrush = _cardBorder;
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

            // PhoneBox-style page indicator dots + subtle labels (centered right under the main stage)
            var dotsWrap = new Grid { Margin = new Thickness(0, 12, showRail ? (DeckRailWidth + DeckRailGap) : 0, _cfg.ShowHudShortcutsShelf ? 12 : 4) };
            _dotsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = Cursors.Hand
            };
            _dotsPanel.MouseWheel += (s, e) =>
            {
                e.Handled = true;
                SwitchPage((_activePage + (e.Delta < 0 ? 1 : 2)) % 3);
            };
            dotsWrap.Children.Add(_dotsPanel);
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

            // Left compact header badge: SHORTCUTS (N) + open Desktop folder icon
            var leftMeta = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 14, 0),
                Width = 92
            };
            leftMeta.Children.Add(new TextBlock
            {
                Text = "SHORTCUTS",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ColSky)
            });

            var subRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            _shortcutsCountTb = new TextBlock
            {
                Text = "0 item",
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
                Margin = new Thickness(6, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Buka Folder Desktop (tambah / atur shortcut)",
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
                Height = 46,
                Background = _cardBorder,
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(vDiv, Dock.Left);
            dock.Children.Add(vDiv);

            // Horizontal shortcut strip with wheel-to-horizontal scroll when many shortcuts exist
            _shortcutsStrip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var hScroll = new ScrollViewer
            {
                Content = _shortcutsStrip,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            hScroll.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                hScroll.ScrollToHorizontalOffset(hScroll.HorizontalOffset - e.Delta * 0.65);
            };
            dock.Children.Add(hScroll);

            var card = CreatePhoneBoxCard(dock, null, null, new Thickness(14, 7, 14, 7), 20);
            card.Height = ShortcutShelfHeight;
            return card;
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
                _shortcutsCountTb.Text = entries.Count + " item";

            _shortcutsStrip.Children.Clear();

            if (entries.Count == 0)
            {
                _shortcutsStrip.Children.Add(new TextBlock
                {
                    Text = "Belum ada shortcut di Desktop — klik ikon folder di kiri untuk menambahkan.",
                    FontSize = 12,
                    Foreground = _inkMuted,
                    VerticalAlignment = VerticalAlignment.Center
                });
                return;
            }

            // Compute even tile width so 8 items spread harmoniously across the shelf, or scroll cleanly if >9!
            double availStripW = Math.Max(700, Width - 165);
            double tileW = entries.Count <= 9
                ? Math.Max(96, Math.Min(134, Math.Floor(availStripW / Math.Max(1, entries.Count)) - 8))
                : 112;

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
                        Width = 30,
                        Height = 30,
                        Stretch = Stretch.Uniform,
                        HorizontalAlignment = HorizontalAlignment.Center
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    sp.Children.Add(img);
                }
                else
                {
                    string fallbackGlyph = item.IsRecycleBin ? "\uE74D" : (item.IsDirectory ? "\uE8B7" : "\uE737");
                    var g = UiHelpers.CreateGlyph(fallbackGlyph, 22, _inkAccent);
                    g.HorizontalAlignment = HorizontalAlignment.Center;
                    sp.Children.Add(g);
                }

                string shortName = ShortenShortcutLabel(item.Name);
                var lbl = new TextBlock
                {
                    Text = shortName,
                    FontFamily = UiHelpers.UiFont,
                    FontSize = 10.2,
                    FontWeight = FontWeights.Medium,
                    Foreground = _inkSecondary,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = tileW - 8,
                    MaxHeight = 28,
                    LineHeight = 13.5,
                    Margin = new Thickness(2, 5, 2, 0)
                };
                sp.Children.Add(lbl);

                string tileTip;
                if (item.IsRecycleBin)
                {
                    string rbInfo = item.RecycleBinItems > 0
                        ? string.Format("{0} item · {1}", item.RecycleBinItems, FormatBytesShort(item.RecycleBinBytes))
                        : "Kosong";
                    tileTip = "Recycle Bin (" + rbInfo + ")\nKlik: Buka · Klik Kanan: Buka / Kosongkan";
                }
                else
                {
                    tileTip = item.Name + "\nKlik: Buka · Klik Kanan: Buka Lokasi di Explorer";
                }

                var scale = new ScaleTransform(1.0, 1.0);
                var tile = new Border
                {
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(4, 6, 4, 4),
                    Margin = new Thickness(3, 0, 3, 0),
                    Width = tileW,
                    Height = 76,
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
                            Label = "Buka Recycle Bin",
                            OnClick = () => { try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }); } catch { } }
                        });
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE74D",
                            Label = scItem.RecycleBinItems > 0
                                ? ("Kosongkan Recycle Bin (" + scItem.RecycleBinItems + " item)")
                                : "Kosongkan Recycle Bin (Kosong)",
                            IsDanger = scItem.RecycleBinItems > 0,
                            OnClick = () =>
                            {
                                if (scItem.RecycleBinItems <= 0)
                                {
                                    if (_onPinnedChanged != null) _onPinnedChanged("Recycle Bin sudah kosong");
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
                            Label = "Bersihkan Sampah (%TEMP%, Prefetch...)",
                            OnClick = () => OpenJunkCleanerAtElement(tile)
                        });
                    }
                    else
                    {
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE8E5",
                            Label = "Buka",
                            OnClick = () => { try { Process.Start(new ProcessStartInfo(scItem.FullPath) { UseShellExecute = true }); } catch { } }
                        });
                        if (!scItem.IsDirectory)
                        {
                            menuItems.Add(new GlassMenuItem
                            {
                                Glyph = "\uE7EF",
                                Label = "Jalankan sebagai Admin",
                                OnClick = () => { try { Process.Start(new ProcessStartInfo(scItem.FullPath) { UseShellExecute = true, Verb = "runas" }); } catch { } }
                            });
                            menuItems.Add(new GlassMenuItem
                            {
                                Glyph = "\uE718",
                                Label = "Pin ke Dock Bar",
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
                                    if (_onPinnedChanged != null) _onPinnedChanged("📌 Di-pin ke Dock: " + niceName);
                                }
                            });
                        }
                        menuItems.Add(new GlassMenuItem
                        {
                            Glyph = "\uE8B7",
                            Label = "Buka Lokasi di Explorer",
                            OnClick = () => { try { Process.Start("explorer.exe", "/select,\"" + scItem.FullPath + "\""); } catch { } }
                        });
                    }
                    var menu = new DarkGlassMenuFlyout(_theme, ShortenShortcutLabel(scItem.Name), menuItems);
                    var pt = tile.PointToScreen(new Point(0, 0));
                    double dpi = GetDpiScale();
                    double estMenuH = Math.Min(380, 52 + menuItems.Count * 36);
                    OpenHudFlyout(menu, (pt.X / dpi) - 24, (pt.Y / dpi) - estMenuH - 6);
                };

                _shortcutsStrip.Children.Add(tile);
            }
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
            for (int i = 0; i < count; i++)
            {
                if (i > 0) rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
                rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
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

            var lbl = new TextBlock
            {
                Text = item.Label ?? "App",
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
                ToolTip = item.Label + "\nKlik kiri: Buka · Klik kanan: Menu Kustomisasi · Shift+Klik kanan: Reset",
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
                var pos = tile.PointToScreen(new Point(0, 0));
                double dpi = 1.0;
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                OpenHudFlyout(editor, (pos.X / dpi) - 348, (pos.Y / dpi) - 40);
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
            _activePage = pageIndex;
            RenderActivePage();
            RenderPageDots();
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

        private void RenderPageDots()
        {
            if (_dotsPanel == null) return;
            _dotsPanel.Children.Clear();
            string[] names = { "Home", "Planner", "System" };
            for (int i = 0; i < 3; i++)
            {
                if (i == 1 && !_cfg.ShowHudAgenda && !_cfg.ShowHudMedia) continue;
                if (i == 2 && !_cfg.ShowHudStats) continue;
                int idx = i;
                bool active = (i == _activePage) && !_peekingWallpaper;
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new Border
                {
                    Width = active ? 20 : 6.5,
                    Height = 5.5,
                    CornerRadius = new CornerRadius(2.75),
                    Background = active ? _inkPrimary : _inkDim,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                });
                row.Children.Add(new TextBlock
                {
                    Text = names[i],
                    FontSize = 10,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = active ? _inkPrimary : _inkMuted,
                    VerticalAlignment = VerticalAlignment.Center
                });

                var pill = new Border
                {
                    Background = active ? _trackBg : Brushes.Transparent,
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 2.5, 9, 2.5),
                    Margin = new Thickness(3, 0, 3, 0),
                    Cursor = Cursors.Hand,
                    Child = row
                };
                pill.MouseEnter += (s, e) => { if (!active) pill.Background = _trackBg; };
                pill.MouseLeave += (s, e) => { if (!active) pill.Background = Brushes.Transparent; };
                pill.MouseLeftButtonDown += (s, e) => e.Handled = true;
                pill.MouseLeftButtonUp += (s, e) => { e.Handled = true; SwitchPage(idx); };
                _dotsPanel.Children.Add(pill);
            }

            // Subtle 1-Click Wallpaper Peek Eye Toggle right beside page dots (zero layout shift!)
            _dotsPanel.Children.Add(new Border
            {
                Width = 1,
                Height = 11,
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
                Text = _peekingWallpaper ? "Tampilkan HUD" : "Intip",
                FontSize = 10,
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
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2.5, 8, 2.5),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                ToolTip = _peekingWallpaper ? "Klik untuk menampilkan kembali kartu HUD" : "Intip Gambar Wallpaper Penuh (samarkan kartu sementara)",
                Child = peekRow
            };
            peekPill.MouseEnter += (s, e) => { if (!_peekingWallpaper) { peekPill.Background = _trackBg; peekGlyph.Foreground = _inkPrimary; peekLbl.Foreground = _inkPrimary; } };
            peekPill.MouseLeave += (s, e) => { if (!_peekingWallpaper) { peekPill.Background = Brushes.Transparent; peekGlyph.Foreground = _inkMuted; peekLbl.Foreground = _inkMuted; } };
            peekPill.MouseLeftButtonDown += (s, e) => e.Handled = true;
            peekPill.MouseLeftButtonUp += (s, e) => { e.Handled = true; SetWallpaperPeek(!_peekingWallpaper); };
            _peekPill = peekPill;
            _dotsPanel.Children.Add(peekPill);

            // Smart Desktop 1-Click Preset & Widget Customizer Pill
            var layoutRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var layoutGlyph = UiHelpers.CreateGlyph("\uE8A9", 11.0, _inkMuted);
            layoutGlyph.VerticalAlignment = VerticalAlignment.Center;
            layoutRow.Children.Add(layoutGlyph);
            var layoutLbl = new TextBlock
            {
                Text = "Atur HUD",
                FontSize = 10,
                Foreground = _inkMuted,
                Margin = new Thickness(4.5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            layoutRow.Children.Add(layoutLbl);
            var layoutPill = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2.5, 8, 2.5),
                Margin = new Thickness(2, 0, 2, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Kustomisasi tata letak Smart Desktop (Lengkap / Minimal / Kerja / Monitor)",
                Child = layoutRow
            };
            layoutPill.MouseEnter += (s, e) => { layoutPill.Background = _trackBg; layoutGlyph.Foreground = _inkPrimary; layoutLbl.Foreground = _inkPrimary; };
            layoutPill.MouseLeave += (s, e) => { layoutPill.Background = Brushes.Transparent; layoutGlyph.Foreground = _inkMuted; layoutLbl.Foreground = _inkMuted; };
            layoutPill.MouseLeftButtonDown += (s, e) => e.Handled = true;
            layoutPill.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                Action<string, int> pickPreset = (presetId, targetPage) =>
                {
                    ApplyHudPresetToConfig(_cfg, presetId);
                    ConfigManager.Save(_cfg);
                    _activePage = targetPage;
                    ApplyTheme(_theme);
                };
                var items = new List<GlassMenuItem>
                {
                    new GlassMenuItem { Glyph = "\uE80F", Label = "Mode Lengkap (Standard)", OnClick = () => pickPreset("Standard", 0) },
                    new GlassMenuItem { Glyph = "\uE740", Label = "Mode Minimalis (Wallpaper Lega)", OnClick = () => pickPreset("Minimal", 0) },
                    new GlassMenuItem { Glyph = "\uE73A", Label = "Mode Fokus Kerja (Planner)", OnClick = () => pickPreset("Work", 1) },
                    new GlassMenuItem { Glyph = "\uE9D9", Label = "Mode Monitor Performa", OnClick = () => pickPreset("System", 2) },
                    new GlassMenuItem
                    {
                        Glyph = "\uE71D",
                        Label = _cfg.ShowHudDeckRail ? "Sembunyikan Control Deck" : "Tampilkan Control Deck",
                        OnClick = () => { _cfg.ShowHudDeckRail = !_cfg.ShowHudDeckRail; ConfigManager.Save(_cfg); ApplyTheme(_theme); }
                    },
                    new GlassMenuItem
                    {
                        Glyph = "\uE8FD",
                        Label = _cfg.ShowHudShortcutsShelf ? "Sembunyikan Rak Shortcuts" : "Tampilkan Rak Shortcuts",
                        OnClick = () => { _cfg.ShowHudShortcutsShelf = !_cfg.ShowHudShortcutsShelf; ConfigManager.Save(_cfg); ApplyTheme(_theme); }
                    }
                };
                var menu = new DarkGlassMenuFlyout(_theme, "Smart Desktop (" + ConfigManager.NormalizeHudLayoutPreset(_cfg.HudLayoutPreset) + ")", items);
                double dpi = GetDpiScale();
                if (dpi <= 0) dpi = 1.0;
                var pt = layoutPill.PointToScreen(new Point(0, 0));
                double estH = Math.Min(380, 52 + items.Count * 36);
                OpenHudFlyout(menu, (pt.X / dpi) - 30, (pt.Y / dpi) - estH - 8);
            };
            _dotsPanel.Children.Add(layoutPill);
        }

        private void RenderActivePage()
        {
            if (_pageHost == null) return;
            // Remove page cards from live tint tracker while preserving persistent deck & shortcut cards
            _hudSurfaceCards.RemoveAll(c => c == null || (c != _shortcutsCard && (_deckRailGrid == null || !_deckRailGrid.Children.Contains(c))));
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
            double hScale = Math.Max(0.72, Math.Min(1.06, MainStageHeight / 405.0));
            double sparkRowH = Math.Round(148 * hScale);
            double clockPx = Math.Round(102 * hScale);
            double colonPx = Math.Round(90 * hScale);
            double secPx = Math.Round(23 * hScale);
            double datePx = Math.Round(22 * hScale);
            double coverPx = Math.Round(82 * hScale);

            var g = new Grid { Height = MainStageHeight };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            if (_cfg.ShowHudStats)
            {
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Round(16 * hScale)) });
                g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(sparkRowH) });
            }

            // Upper 2-column Hero row
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
            if (_cfg.ShowHudMedia)
            {
                topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });
            }

            // --- LEFT HERO: Enlarged Open Frameless Clock + Status + Weather ---
            var leftHero = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Effect = _heroTextShadow };

            var statusRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 0, 10),
                Cursor = Cursors.Hand,
                ToolTip = "Klik untuk melihat Jadwal Sholat 5 Waktu (Kemenag RI)"
            };
            statusRow.Children.Add(new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = new SolidColorBrush(ColEmerald),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });
            _statusStripTb = new TextBlock
            {
                Text = Environment.MachineName + "  ·  100%  ·  0j 00m",
                FontFamily = UiHelpers.UiFont,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = _inkMuted,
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
                var pt = statusRow.PointToScreen(new Point(0, statusRow.ActualHeight + 6));
                double dpi = 1.0;
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                OpenHudFlyout(pf, (pt.X / dpi) - 12, pt.Y / dpi);
            };
            leftHero.Children.Add(statusRow);

            // Giant 108px PhoneBox Clock
            var clockRow = new StackPanel { Orientation = Orientation.Horizontal, Cursor = Cursors.Hand, ToolTip = "Klik untuk Kalender & Agenda" };
            clockRow.MouseLeftButtonDown += (s, e) => e.Handled = true;
            clockRow.MouseLeftButtonUp += (s, e) => { if (_onOpenCalendar != null) { e.Handled = true; _onOpenCalendar(); } };

            var clockFont = new FontFamily("Segoe UI Variable Display, Segoe UI Light, Segoe UI");
            _hourTb = new TextBlock { Text = "08", FontFamily = clockFont, FontSize = clockPx, FontWeight = FontWeights.Light, Foreground = _inkPrimary, LineHeight = clockPx };
            _colonTb = new TextBlock { Text = ":", FontFamily = clockFont, FontSize = colonPx, FontWeight = FontWeights.Light, Foreground = _inkDim, Margin = new Thickness(4, -5, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            _minTb = new TextBlock { Text = "26", FontFamily = clockFont, FontSize = clockPx, FontWeight = FontWeights.Light, Foreground = _inkPrimary, LineHeight = clockPx };
            _secTb = new TextBlock { Text = "00", FontFamily = UiHelpers.UiFont, FontSize = secPx, FontWeight = FontWeights.Normal, Foreground = _inkMuted, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, Math.Round(16 * hScale), 0, 0) };
            clockRow.Children.Add(_hourTb);
            clockRow.Children.Add(_colonTb);
            clockRow.Children.Add(_minTb);
            clockRow.Children.Add(_secTb);
            leftHero.Children.Add(clockRow);

            _dateTb = new TextBlock
            {
                Text = "Minggu, 13 Desember",
                FontFamily = UiHelpers.UiFont,
                FontSize = datePx,
                FontWeight = FontWeights.Normal,
                Foreground = _inkSecondary,
                Margin = new Thickness(4, Math.Round(6 * hScale), 0, Math.Round(16 * hScale))
            };
            leftHero.Children.Add(_dateTb);

            var wRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), Cursor = Cursors.Hand, ToolTip = "Klik untuk Prakiraan 3 Hari & Ganti Kota" };
            _weatherIconPath = new System.Windows.Shapes.Path
            {
                Data = WeatherVector(_mon.Weather),
                Stroke = new SolidColorBrush(ColAmber),
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 34,
                Height = 34,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            _weatherTempTb = new TextBlock
            {
                Text = "27°",
                FontFamily = clockFont,
                FontSize = 34,
                FontWeight = FontWeights.Normal,
                Foreground = _inkPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0)
            };
            var wInfoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _weatherCondTb = new TextBlock { Text = "Cerah · Lokal", FontSize = 14.5, FontWeight = FontWeights.Medium, Foreground = _inkSecondary };
            _weatherSubTb = new TextBlock { Text = "↑31° ↓25° · Lembap 80%", FontSize = 12.5, Foreground = _inkMuted, Margin = new Thickness(0, 2, 0, 0) };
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

            Grid.SetColumn(leftHero, 0);
            topGrid.Children.Add(leftHero);

            // --- RIGHT HERO: Enlarged PhoneBox Media + Volume Card ---
            var mediaBody = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            var mTop = new DockPanel { Margin = new Thickness(0, 0, 0, Math.Round(16 * hScale)) };
            var coverHost = new Grid { Width = coverPx, Height = coverPx, Margin = new Thickness(0, 0, 16, 0), Cursor = Cursors.Hand, ToolTip = "Klik untuk fokus ke aplikasi pemutar musik" };
            coverHost.MouseLeftButtonDown += (s, e) => e.Handled = true;
            coverHost.MouseLeftButtonUp += (s, e) => { e.Handled = true; FocusActiveMediaWindow(); };
            var badgeGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            badgeGrad.GradientStops.Add(new GradientStop(Color.FromRgb(236, 72, 153), 0.0));
            badgeGrad.GradientStops.Add(new GradientStop(Color.FromRgb(99, 102, 241), 1.0));
            badgeGrad.Freeze();
            _mediaBadgeGlyph = UiHelpers.CreateGlyph("\uE8D6", Math.Round(31 * hScale), Brushes.White);
            _mediaBadgeGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            _mediaFallbackBadge = new Border
            {
                Width = coverPx,
                Height = coverPx,
                CornerRadius = new CornerRadius(16),
                Background = badgeGrad,
                Child = new Grid { Children = { _mediaBadgeGlyph } }
            };
            _mediaArtImg = new Image { Width = coverPx, Height = coverPx, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(_mediaArtImg, BitmapScalingMode.HighQuality);
            _mediaArtWrap = new Border
            {
                Width = coverPx,
                Height = coverPx,
                CornerRadius = new CornerRadius(16),
                Clip = new RectangleGeometry(new Rect(0, 0, coverPx, coverPx), 16, 16),
                Visibility = Visibility.Collapsed,
                Child = _mediaArtImg
            };
            coverHost.Children.Add(_mediaFallbackBadge);
            coverHost.Children.Add(_mediaArtWrap);
            DockPanel.SetDock(coverHost, Dock.Left);
            mTop.Children.Add(coverHost);

            var mMeta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            // Top micro row: live dot + Source tag (CHROME / SPOTIFY / MODE FOKUS) + Source Switcher (⇄) or Idle Music Launchers
            var srcRow = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };

            _mediaQuickLaunchPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _mediaQuickLaunchPanel.Children.Add(CreateMusicQuickPill("\uE8D6", "YT Music", "Buka YouTube Music di Browser", () =>
            {
                try { Process.Start(new ProcessStartInfo("https://music.youtube.com") { UseShellExecute = true }); } catch { }
            }));
            _mediaQuickLaunchPanel.Children.Add(CreateMusicQuickPill("\uE8D6", "Media", "Buka Windows Media Player", () =>
            {
                try { Process.Start(new ProcessStartInfo("mswindowsmusic:") { UseShellExecute = true }); } catch { }
            }));

            _mediaSwitchSrcBtn = CreateMusicQuickPill("\uE8AB", "Ganti", "Pindah sesi pemutar musik lain", () =>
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

            var leftSrc = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, ToolTip = "Klik untuk membuka pemutar aktif" };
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
                Text = "MODE FOKUS",
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = BrRose,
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
                    Background = BrRose,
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
                Text = "Focus · 25:00",
                FontSize = 21.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _inkPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _mediaArtistTb = new TextBlock
            {
                Text = "Putar YouTube / Media atau mulai fokus",
                FontSize = 13,
                Foreground = _inkMuted,
                Margin = new Thickness(0, 4, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            mMeta.Children.Add(_mediaTitleTb);
            mMeta.Children.Add(_mediaArtistTb);
            mTop.Children.Add(mMeta);
            mediaBody.Children.Add(mTop);

            // Real Seekable Progress Bar (click or drag to jump to any timestamp!)
            _mediaProgHost = new Grid { Height = 18, Margin = new Thickness(0, 0, 0, 3), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Klik atau geser untuk melompat ke posisi lagu" };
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

            var timeMeta = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            _mediaRightTimeTb = new TextBlock { Text = "25:00", FontSize = 11.5, Foreground = _inkMuted };
            DockPanel.SetDock(_mediaRightTimeTb, Dock.Right);
            timeMeta.Children.Add(_mediaRightTimeTb);
            _mediaLeftTimeTb = new TextBlock { Text = "Siap", FontSize = 11.5, Foreground = _inkMuted };
            timeMeta.Children.Add(_mediaLeftTimeTb);
            mediaBody.Children.Add(timeMeta);

            // Bottom transport + wider inline Master Volume slider
            var ctrlDock = new DockPanel { VerticalAlignment = VerticalAlignment.Center };

            var volRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _volGlyph = UiHelpers.CreateGlyph("\uE767", 15, _inkSecondary);
            _volGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            var volMuteBtn = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Mute / Unmute", Child = new Grid { Children = { _volGlyph } } };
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

            _volNumTb = new TextBlock { Text = "50", FontSize = 13, FontWeight = FontWeights.Medium, Foreground = _inkMuted, Width = 28, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            volRow.Children.Add(volMuteBtn);
            volRow.Children.Add(volSliderHost);
            volRow.Children.Add(_volNumTb);
            DockPanel.SetDock(volRow, Dock.Right);
            ctrlDock.Children.Add(volRow);

            var transport = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _mediaPrevBtn = CreateMediaBtn("\uE892", 16, "Sebelumnya", async () =>
            {
                await SystemMonitor.MediaSkipPreviousAsync();
                ScheduleQuickMediaRefresh();
            });

            _mediaPlayGlyph = UiHelpers.CreateGlyph("\uE768", 19, _surface.IsLightRegion ? Brushes.White : AuraTheme.BrushFromHex("#090B10"));
            _mediaPlayGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            var bigPlayScale = new ScaleTransform(1.0, 1.0);
            var bigPlay = new Border
            {
                Width = 52,
                Height = 52,
                CornerRadius = new CornerRadius(26),
                Background = _inkPrimary,
                Margin = new Thickness(14, 0, 14, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Play / Pause",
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

            _mediaNextBtn = CreateMediaBtn("\uE893", 16, "Berikutnya", async () =>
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
                    Padding = new Thickness(24, 20, 24, 18),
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
                        menuItems.Add(new GlassMenuItem { Glyph = "\uE8A7", Label = "Fokus ke Pemutar Musik", OnClick = FocusActiveMediaWindow });
                        menuItems.Add(new GlassMenuItem { Glyph = "\uE8AB", Label = "Ganti Sumber Musik", OnClick = () => { SystemMonitor.CycleMediaSession(); RefreshMediaAsync(); } });
                    }
                    menuItems.Add(new GlassMenuItem { Glyph = "\uE8D6", Label = "Buka YouTube Music", OnClick = () => { try { Process.Start(new ProcessStartInfo("https://music.youtube.com") { UseShellExecute = true }); } catch { } } });
                    menuItems.Add(new GlassMenuItem { Glyph = "\uE768", Label = "Buka Media Player", OnClick = () => { try { Process.Start(new ProcessStartInfo("mswindowsmusic:") { UseShellExecute = true }); } catch { } } });
                    menuItems.Add(new GlassMenuItem
                    {
                        Glyph = "\uE767",
                        Label = "Volume Mixer Per-Aplikasi",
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
                    var menu = new DarkGlassMenuFlyout(_theme, "Kontrol Musik", menuItems);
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
            // LOWER 4-CARD TALL LIVE SPARKLINE BENTO STRIP (controlled by ShowHudStats)
            // =========================================================================
            _homeCpuValTb = null; _homeRamValTb = null; _homeNetValTb = null; _homeDiskPanel = null;
            if (_cfg.ShowHudStats)
            {
                var botGrid = new Grid();
                for (int c = 0; c < 4; c++)
                {
                    if (c > 0) botGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                    botGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }

                var cpuCard = BuildSparklineCard("CPU", SemTeal, out _homeCpuValTb, out _homeCpuSubTb, out _homeCpuLine, out _homeCpuArea, _onOpenStats, "Klik untuk detail proses CPU");
                Grid.SetColumn(cpuCard, 0);
                botGrid.Children.Add(cpuCard);

                var ramCard = BuildSparklineCard("RAM", SemViolet, out _homeRamValTb, out _homeRamSubTb, out _homeRamLine, out _homeRamArea, _onOpenStats, "Klik untuk cek aplikasi boros RAM");
                Grid.SetColumn(ramCard, 2);
                botGrid.Children.Add(ramCard);

                var netCard = BuildSparklineCard("NETWORK", SemAmber, out _homeNetValTb, out _homeNetSubTb, out _homeNetLine, out _homeNetArea, () => SwitchPage(2), "Klik untuk grafik detail System");
                Grid.SetColumn(netCard, 4);
                botGrid.Children.Add(netCard);

                var diskOuter = new DockPanel();
                var diskTop = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                _homeAgendaHintTb = new TextBlock { Text = "", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = SemBrRose, VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(_homeAgendaHintTb, Dock.Right);
                diskTop.Children.Add(_homeAgendaHintTb);
                diskTop.Children.Add(new TextBlock { Text = "STORAGE", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = SemBrSky, VerticalAlignment = VerticalAlignment.Center });
                DockPanel.SetDock(diskTop, Dock.Top);
                diskOuter.Children.Add(diskTop);

                _homeDiskPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                diskOuter.Children.Add(_homeDiskPanel);

                var diskCard = CreatePhoneBoxCard(diskOuter, () => SwitchPage(2), "Klik untuk detail Penyimpanan & System", new Thickness(18, 16, 18, 14), 20);
                Grid.SetColumn(diskCard, 6);
                botGrid.Children.Add(diskCard);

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

            var header = new StackPanel { Margin = new Thickness(18, 15, 18, 0) };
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
                FontSize = 33,
                FontWeight = FontWeights.SemiBold,
                Foreground = _inkPrimary,
                Margin = new Thickness(0, 2, 0, 0)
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

            var sparkGrid = new Grid { Height = 54, Margin = new Thickness(0, 4, 0, 0), ClipToBounds = true };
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

            var card = CreatePhoneBoxCard(g, onClick, tip, new Thickness(0), 20);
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
                Padding = new Thickness(12, 6, 12, 6),
                Cursor = Cursors.Hand,
                Child = UiHelpers.CreateText("+ Tambah / Kalender", 12, _inkPrimary, FontWeights.SemiBold)
            };
            addBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            addBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (_onOpenCalendar != null) _onOpenCalendar(); };
            DockPanel.SetDock(addBtn, Dock.Right);
            agTop.Children.Add(addBtn);

            _planAgendaHeaderTb = new TextBlock { Text = "AGENDA HARI INI", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = BrSky, VerticalAlignment = VerticalAlignment.Center };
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
                ToolTip = "Ketik tugas baru lalu tekan Enter"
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
                Child = UiHelpers.CreateText("Tambah", 12, Brushes.White, FontWeights.SemiBold)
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
            focStack.Children.Add(new TextBlock { Text = "FOCUS TIMER", FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = BrRose, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });

            _planFocusBigTb = new TextBlock
            {
                Text = "25:00",
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI Light, Segoe UI"),
                FontSize = 56,
                FontWeight = FontWeights.Light,
                Foreground = _inkPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                LineHeight = 58
            };
            _planFocusSubTb = new TextBlock
            {
                Text = "Siap mulai sesi fokus",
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
                ToolTip = "Mulai / Jeda Focus Timer",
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
                Child = UiHelpers.CreateText("Atur Preset", 12, _inkPrimary, FontWeights.Medium)
            };
            cfgTimerBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            cfgTimerBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (_onOpenTimer != null) _onOpenTimer(); };

            btnRow.Children.Add(playCircle);
            btnRow.Children.Add(cfgTimerBtn);
            focStack.Children.Add(btnRow);

            _planSessionTb = new TextBlock { Text = "Screen Time Hari Ini: 0j 00m", FontSize = 11.5, Foreground = _inkMuted, HorizontalAlignment = HorizontalAlignment.Center };
            focStack.Children.Add(_planSessionTb);

            var focCard = CreatePhoneBoxCard(focStack, null, null, new Thickness(20, 14, 20, 14), 22, _heroMediaBg);
            Grid.SetRow(focCard, 0);
            rightCol.Children.Add(focCard);

            // Bottom-Right: Quick Scratchpad (Catatan Cepat auto-save)
            var scratchDock = new DockPanel();
            var scratchTop = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var scratchStatusTb = new TextBlock
            {
                Text = "Tersimpan otomatis",
                FontSize = 11,
                Foreground = _inkMuted,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(scratchStatusTb, Dock.Right);
            scratchTop.Children.Add(scratchStatusTb);
            scratchTop.Children.Add(new TextBlock
            {
                Text = "CATATAN CEPAT",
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
                ToolTip = "Tulis ide, link, atau catatan cepat — otomatis tersimpan"
            };
            scratchBox.PreviewMouseLeftButtonDown += (s, e) => FocusInputBox(scratchBox);
            scratchBox.TextChanged += (s, e) =>
            {
                _cfg.Scratchpad = scratchBox.Text ?? "";
                scratchStatusTb.Text = "Menyimpan...";
                if (_scratchSaveTimer == null)
                {
                    _scratchSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
                    _scratchSaveTimer.Tick += (ts, te) =>
                    {
                        _scratchSaveTimer.Stop();
                        ConfigManager.Save(_cfg);
                        scratchStatusTb.Text = "Tersimpan ✓";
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
            cpuTop.Children.Add(new TextBlock { Text = "PROCESSOR & GPU", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(ColTeal), VerticalAlignment = VerticalAlignment.Center });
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
            var c1 = CreatePhoneBoxCard(cpuG, _onOpenStats, "Klik untuk detail proses CPU", new Thickness(0), 22);
            c1.ClipToBounds = true;
            Grid.SetRow(c1, 0); Grid.SetColumn(c1, 0);
            grid.Children.Add(c1);

            var memStack = new StackPanel();
            var memTop = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            _sysUptimeTb = new TextBlock { Text = "Up --", FontSize = 11.5, Foreground = _inkMuted, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(_sysUptimeTb, Dock.Right);
            memTop.Children.Add(_sysUptimeTb);
            memTop.Children.Add(new TextBlock { Text = "MEMORY & STORAGE", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = BrViolet, VerticalAlignment = VerticalAlignment.Center });
            memStack.Children.Add(memTop);

            // Action toolbar cleanly placed below header (zero header crowding)
            var memActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            var optRamTxt = UiHelpers.CreateText("Optimalkan RAM", 10.5, _inkPrimary, FontWeights.SemiBold);
            var optRamBtn = new Border
            {
                Background = _accentSoft,
                BorderBrush = _inkAccent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 3.5, 10, 3.5),
                Cursor = Cursors.Hand,
                ToolTip = "Bebaskan cache RAM tak terpakai secara aman tanpa menutup aplikasi",
                Child = optRamTxt
            };
            optRamBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            optRamBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                optRamTxt.Text = "Mengoptimalkan...";
                System.Threading.Tasks.Task.Run(() =>
                {
                    int freed = NativeMethods.OptimizeSystemRamMB();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        _mon.UpdateMetrics();
                        optRamTxt.Text = freed > 0 ? ("✓ -" + freed + " MB") : "✓ Optimal";
                        Tick(true);
                    }));
                });
            };
            memActions.Children.Add(optRamBtn);

            var junkTxt = UiHelpers.CreateText("Hapus Sampah", 10.5, _inkPrimary, FontWeights.SemiBold);
            var junkBtn = new Border
            {
                Background = _trackBg,
                BorderBrush = _cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 3.5, 10, 3.5),
                Margin = new Thickness(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = "Hapus permanen %TEMP%, Windows Temp, Prefetch & cache tanpa Recycle Bin",
                Child = junkTxt
            };
            junkBtn.MouseLeftButtonDown += (s, e) => e.Handled = true;
            junkBtn.MouseLeftButtonUp += (s, e) => { e.Handled = true; OpenJunkCleanerAtElement(junkBtn); };
            memActions.Children.Add(junkBtn);
            memStack.Children.Add(memActions);

            var ramHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            _sysRamValTb = new TextBlock { Text = "0 / 0 GB", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = _inkPrimary };
            DockPanel.SetDock(_sysRamValTb, Dock.Right);
            ramHdr.Children.Add(_sysRamValTb);
            ramHdr.Children.Add(new TextBlock { Text = "RAM", FontSize = 12, Foreground = _inkMuted });
            memStack.Children.Add(ramHdr);

            _sysRamFill = new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = new SolidColorBrush(ColViolet), HorizontalAlignment = HorizontalAlignment.Left, Width = 140 };
            memStack.Children.Add(new Border { Height = 7, CornerRadius = new CornerRadius(3.5), Background = _trackBg, Margin = new Thickness(0, 0, 0, 11), Child = _sysRamFill });

            _sysDisksPanel = new StackPanel();
            memStack.Children.Add(_sysDisksPanel);
            var c2 = CreatePhoneBoxCard(memStack, _onOpenStats, "Klik untuk cek aplikasi boros RAM", new Thickness(20, 15, 20, 14), 22);
            Grid.SetRow(c2, 0); Grid.SetColumn(c2, 2);
            grid.Children.Add(c2);

            var netG = new Grid();
            netG.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            netG.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var netHdr = new StackPanel { Margin = new Thickness(22, 18, 22, 0) };
            netHdr.Children.Add(new TextBlock { Text = "NETWORK", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(ColAmber) });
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
            batStack.Children.Add(new TextBlock { Text = "POWER & SESSION", FontSize = 12, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(ColEmerald), Margin = new Thickness(0, 0, 0, 10) });
            _sysBatValTb = new TextBlock { Text = "100%", FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = 48, FontWeight = FontWeights.SemiBold, Foreground = _inkPrimary };
            _sysBatSubTb = new TextBlock { Text = "Terhubung Daya AC", FontSize = 14, Foreground = _inkSecondary, Margin = new Thickness(0, 4, 0, 16) };
            _sysScreenTimeTb = new TextBlock { Text = "Screen Time Hari Ini: 0j 00m", FontSize = 13, Foreground = _inkMuted };
            batStack.Children.Add(_sysBatValTb);
            batStack.Children.Add(_sysBatSubTb);
            batStack.Children.Add(_sysScreenTimeTb);
            var c4 = CreatePhoneBoxCard(batStack, _onOpenStats, "Klik untuk Monitor Sistem", new Thickness(22, 18, 22, 18), 22);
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
                if (_mediaLeftTimeTb != null) _mediaLeftTimeTb.Text = _mediaIsPlaying ? "Live" : "Dijeda";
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
            if (_mediaSourceTb != null) _mediaSourceTb.Text = "MODE FOKUS";
            if (_mediaQuickLaunchPanel != null) _mediaQuickLaunchPanel.Visibility = Visibility.Visible;
            if (_mediaSwitchSrcBtn != null) _mediaSwitchSrcBtn.Visibility = Visibility.Collapsed;
            _mediaTitleTb.Text = "Focus · " + tStr;
            _mediaArtistTb.Text = running ? "Sesi fokus berjalan · Tetap tenang" : "Putar YouTube / Media atau klik play untuk fokus";
            if (_mediaPlayGlyph != null) _mediaPlayGlyph.Text = running ? "\uE769" : "\uE768";
            if (_mediaBadgeGlyph != null) _mediaBadgeGlyph.Text = "\uE916";
            if (_mediaArtWrap != null) _mediaArtWrap.Visibility = Visibility.Collapsed;
            if (_mediaFallbackBadge != null) _mediaFallbackBadge.Visibility = Visibility.Visible;
            if (_mediaBgImg != null) { _mediaBgImg.Source = null; _mediaBgImg.Visibility = Visibility.Collapsed; }
            if (_mediaBgScrim != null) _mediaBgScrim.Visibility = Visibility.Collapsed;
            if (_mediaLeftTimeTb != null) _mediaLeftTimeTb.Text = running ? "Aktif" : "Siap";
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
                    _mediaArtistTb.Text = string.IsNullOrEmpty(sub) ? (info.IsPlaying ? "Sedang diputar" : "Dijeda") : sub;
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
            string stStr = string.Format("{0}j {1:00}m", (int)st.TotalHours, st.Minutes);
            string batStr = _mon.HasBattery ? (_mon.BatteryPercent + "%" + (_mon.IsCharging ? " ⚡" : "")) : "AC";

            if (_activePage == 0)
            {
                if (_statusStripTb != null)
                {
                    string nextP = (_cfg.ShowPrayerTimes && _mon.PrayerTimes != null && _mon.PrayerTimes.Loaded)
                        ? _mon.PrayerTimes.GetNextPrayerSummary()
                        : "";
                    string nextStatus = !string.IsNullOrEmpty(nextP)
                        ? string.Format("Baterai {0}  ·  {1}  ·  {2}", batStr, stStr, nextP)
                        : string.Format("{0}  ·  Baterai {1}  ·  Screen Time {2}", Environment.MachineName, batStr, stStr);
                    if (nextStatus != _lastStatusStripStr) { _lastStatusStripStr = nextStatus; _statusStripTb.Text = nextStatus; }
                }

                string hStr = now.ToString("HH");
                string mStr = now.ToString("mm");
                string dStr = now.ToString("dddd, d MMMM", _idCulture);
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
                    _weatherCondTb.Text = w.Condition + " · " + w.City;
                    _weatherSubTb.Text = (string.IsNullOrEmpty(w.HighLow) ? "" : w.HighLow)
                        + (string.IsNullOrEmpty(w.Humidity) ? "" : " · Lembap " + w.Humidity);
                }

                double cardW = Math.Max(180, (MainStageWidth - 42) / 4.0);
                if (_homeCpuValTb != null)
                {
                    _homeCpuValTb.Text = string.Format("{0:0}%", _mon.CpuPercent);
                    string gpuSnippet = _mon.HasGpuSensor ? string.Format(" · GPU {0:0}%", _mon.GpuPercent) : "";
                    string tempSnippet = _mon.HasTempSensor ? string.Format(" · {0:0}°C", _mon.CpuTempC) : "";
                    _homeCpuSubTb.Text = Environment.ProcessorCount + "T" + gpuSnippet + tempSnippet;
                    UpdateSparkline(_homeCpuLine, _homeCpuArea, _mon.CpuHistory, 100.0, cardW, 54);
                }
                if (_homeRamValTb != null)
                {
                    _homeRamValTb.Text = string.Format("{0:0.0} GB", _mon.RamUsedGB);
                    _homeRamSubTb.Text = string.Format("/ {0:0.0} GB · {1:0}%", _mon.RamTotalGB, _mon.RamPercent);
                    UpdateSparkline(_homeRamLine, _homeRamArea, _mon.RamHistory, 100.0, cardW, 54);
                }
                if (_homeNetValTb != null)
                {
                    _homeNetValTb.Text = SystemMonitor.FormatSpeed(_mon.DownloadKBps);
                    _homeNetSubTb.Text = "↑ " + SystemMonitor.FormatSpeed(_mon.UploadKBps) + (_mon.IsOnline ? " · Online" : " · Offline");
                    UpdateSparkline(_homeNetLine, _homeNetArea, _mon.NetDownHistory, 0, cardW, 54);
                }
                RenderCompactDisks(cardW - 36);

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
                if (_planFocusSubTb != null) _planFocusSubTb.Text = running ? "Sesi fokus sedang berjalan..." : "Klik play untuk mulai sesi fokus";
                if (_planFocusPlayGlyph != null) _planFocusPlayGlyph.Text = running ? "\uE769" : "\uE768";
                if (_planSessionTb != null) _planSessionTb.Text = "Screen Time Hari Ini: " + stStr + "  ·  Baterai " + batStr;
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
                        : (_mon.HasBattery ? (_mon.IsCharging ? "Sedang Mengisi Daya ⚡" : "Mode Baterai") : "Daya Listrik Langsung");
                    _sysScreenTimeTb.Text = "Screen Time Hari Ini: " + stStr + "  ·  " + (_mon.IsOnline ? "Terhubung Internet" : "Offline");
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
            string key = DateTime.Today.ToString("yyyy-MM-dd");
            var todoList = _cfg.Todos ?? new List<TodoItem>();
            int pending = todoList.Count(t => t != null && !t.Done && (string.IsNullOrEmpty(t.DateKey) || t.DateKey == key));
            string sig = pending + "|" + string.Join(",", _mon.Drives.Take(2).Select(d => d.Name + ":" + Math.Round(d.UsedPercent) + ":" + Math.Round(d.FreeGB)));
            if (sig == _lastCompactDiskSig) return;
            _lastCompactDiskSig = sig;

            _homeDiskPanel.Children.Clear();
            if (_homeAgendaHintTb != null)
                _homeAgendaHintTb.Text = pending > 0 ? ("Agenda: " + pending) : "Planner →";

            double usableBarW = Math.Max(120, barW);
            foreach (var d in _mon.Drives.Take(2))
            {
                var row = new StackPanel { Margin = new Thickness(0, 3, 0, 10) };
                var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var pctTb = new TextBlock { Text = string.Format("{0:0}%", d.UsedPercent), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = _inkPrimary };
                DockPanel.SetDock(pctTb, Dock.Right);
                top.Children.Add(pctTb);
                top.Children.Add(new TextBlock { Text = string.Format("{0}  ({1:0} GB bebas)", d.Name, d.FreeGB), FontSize = 11.5, Foreground = _inkMuted });
                row.Children.Add(top);

                var fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = d.UsedPercent > 88 ? BrDanger : BrSky, HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(8, (d.UsedPercent / 100.0) * usableBarW) };
                row.Children.Add(new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = _trackBg, Child = fill });
                _homeDiskPanel.Children.Add(row);
            }
        }

        private void OpenJunkCleanerAtElement(FrameworkElement anchor)
        {
            var jf = new JunkCleanerFlyout(_theme, _onJunkCleaned, () =>
            {
                _mon.UpdateMetrics();
                RefreshDesktopShortcuts(true);
                Tick(true);
            });
            double dpi = GetDpiScale();
            if (dpi <= 0) dpi = 1.0;
            double left = Left + Width / 2.0 - 180;
            double top = Top + 80;
            try
            {
                if (anchor != null)
                {
                    var pt = anchor.PointToScreen(new Point(0, anchor.ActualHeight + 6));
                    left = (pt.X / dpi) - 80;
                    top = pt.Y / dpi;
                }
            }
            catch { }
            OpenHudFlyout(jf, left, top);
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
            _planAgendaHeaderTb.Text = "AGENDA HARI INI  (" + items.Count + ")";

            if (items.Count == 0)
            {
                _planAgendaList.Children.Add(new TextBlock
                {
                    Text = "Belum ada tugas aktif — klik '+ Tambah / Kalender' untuk menambahkan agenda baru.",
                    FontSize = 13.5,
                    Foreground = _inkMuted,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 14, 0, 0)
                });
                return;
            }

            foreach (var item in items.Take(8))
            {
                var todo = item;
                var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6), Cursor = Cursors.Hand, ToolTip = "Klik untuk tandai selesai" };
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
    }
}
