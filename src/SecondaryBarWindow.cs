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

namespace AuraBar
{
    /// <summary>
    /// Secondary monitor Floating Glass/Matte Taskbar controlled by MainBarWindow.
    /// Shares config, theme, and flyout/focus actions while rendering per-monitor DPI,
    /// optical refraction, fullscreen auto-hide, smart dodge, and optional per-monitor window filtering.
    /// </summary>
    public class SecondaryBarWindow : Window
    {
        private DisplayScreenInfo _barMonitor;
        private AppConfig _cfg;
        private AuraTheme _theme;

        private readonly Action<Window, double> _onOpenSearch;
        private readonly Action<Window, double> _onOpenSettings;
        private readonly Action<Window, double> _onOpenVolumeMixer;
        private readonly Action<Window, double> _onOpenCalendar;
        private readonly Action<Window, double> _onOpenPower;
        private readonly Action<Window, GlassFlyoutBase, double> _onOpenFlyout;
        private readonly Action<IntPtr, bool> _onFocusWindow;
        private readonly Action<string> _onShowToast;
        private readonly Action _onRefreshAllBars;
        private readonly Func<bool> _hasActiveFlyout;

        private Border _dockShadowBackdrop;
        private Border _dockBorder;
        private Image _frostImage;
        private Border _tintLayer;
        private Border _sheenLine;
        private string _lastRefractSig = "";
        private string _lastWallpaperSig = "";
        private ImageSource _cachedWallpaperStrip;
        private bool _cachedWallpaperAtBottom;
        private int _lastNativeTrayPx = -1;

        private StackPanel _centerDockHost;
        private StackPanel _dockAppsPanel;
        private readonly List<DockIconSlot> _dockSlots = new List<DockIconSlot>();
        private DockIconSlot _startSlot;
        private DockIconSlot _taskViewSlot;
        private bool _waveAnimating;

        private HoverPreviewPopup _hoverPreview;
        private WindowPreviewPopup _livePreview;
        private DispatcherTimer _previewDelayTimer;
        private Action _pendingPreviewAction;

        private TextBlock _clockMainText;
        private TextBlock _clockSecText;
        private TextBlock _clockDateText;

        private double _relLeftDip;
        private double _relTopDip;
        private string _lastWindowsSignature = "";
        private bool _hiddenByFullscreen;
        private bool _dodgedHidden;
        private int _dodgeHideTicks;

        public string MonitorDeviceName { get { return _barMonitor.DeviceName; } }
        public DisplayScreenInfo MonitorInfo { get { return _barMonitor; } }

        private double DockHeight
        {
            get { return Math.Round(44.0 * (_cfg.DockSizePercent / 100.0)); }
        }

        public SecondaryBarWindow(
            DisplayScreenInfo monitor,
            AppConfig cfg,
            AuraTheme theme,
            Action<Window, double> onOpenSearch,
            Action<Window, double> onOpenSettings,
            Action<Window, double> onOpenVolumeMixer,
            Action<Window, double> onOpenCalendar,
            Action<Window, double> onOpenPower,
            Action<Window, GlassFlyoutBase, double> onOpenFlyout,
            Action<IntPtr, bool> onFocusWindow,
            Action<string> onShowToast,
            Action onRefreshAllBars,
            Func<bool> hasActiveFlyout)
        {
            _barMonitor = monitor;
            _cfg = cfg;
            _theme = theme;
            _onOpenSearch = onOpenSearch;
            _onOpenSettings = onOpenSettings;
            _onOpenVolumeMixer = onOpenVolumeMixer;
            _onOpenCalendar = onOpenCalendar;
            _onOpenPower = onOpenPower;
            _onOpenFlyout = onOpenFlyout;
            _onFocusWindow = onFocusWindow;
            _onShowToast = onShowToast;
            _onRefreshAllBars = onRefreshAllBars;
            _hasActiveFlyout = hasActiveFlyout;

            Title = "ZarkaShell Secondary Bar";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = Brushes.Transparent;
            FontFamily = UiHelpers.UiFont;

            _hoverPreview = new HoverPreviewPopup();
            _livePreview = new WindowPreviewPopup(
                h => { if (_onFocusWindow != null) _onFocusWindow(h, false); },
                h => NativeMethods.PostMessage(h, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero));
            _previewDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(140) };
            _previewDelayTimer.Tick += (s, e) =>
            {
                _previewDelayTimer.Stop();
                var act = _pendingPreviewAction;
                _pendingPreviewAction = null;
                if (act != null && (_hasActiveFlyout == null || !_hasActiveFlyout())) act();
            };

            _lastWallpaperSig = LiquidGlassRenderer.GetCurrentWallpaperSignature();
            RefreshWallpaperStripCache();
            BuildUi();
            PositionBar();

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                ex &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex);

                var src = HwndSource.FromHwnd(hwnd);
                if (src != null)
                {
                    src.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
                    {
                        const int WM_MOUSEACTIVATE = 0x0021;
                        const int MA_NOACTIVATE = 3;
                        const int WM_SYSCOMMAND = 0x0112;
                        const int SC_MINIMIZE = 0xF020;
                        if (msg == WM_MOUSEACTIVATE && (_hasActiveFlyout == null || !_hasActiveFlyout()))
                        {
                            handled = true;
                            return (IntPtr)MA_NOACTIVATE;
                        }
                        if (msg == WM_SYSCOMMAND && ((wParam.ToInt64() & 0xFFF0) == SC_MINIMIZE))
                        {
                            handled = true;
                            return IntPtr.Zero;
                        }
                        return IntPtr.Zero;
                    });
                }
                PositionBar();
            };

            Loaded += (s, e) =>
            {
                PositionBar();
                UpdateFrostClip(true);
            };
        }

        private double GetDpiScale()
        {
            return MonitorManager.GetWindowDpiScale(this, _barMonitor);
        }

        private void RefreshWallpaperStripCache()
        {
            bool atBottom = (_cfg.Position == "Bottom");
            double sh = _barMonitor.HeightDip > 0 ? _barMonitor.HeightDip : 720;
            double ratio = (DockHeight + 12.0) / sh;
            _cachedWallpaperStrip = NativeMethods.LoadWallpaperStrip(atBottom, ratio, _barMonitor.BoundsPx.Width, _barMonitor.BoundsPx.Height);
            _cachedWallpaperAtBottom = atBottom;
        }

        public void PositionBar()
        {
            double sw = _barMonitor.WidthDip;
            double sh = _barMonitor.HeightDip;
            double dpi = _barMonitor.DpiScale > 0 ? _barMonitor.DpiScale : 1.0;
            double dockH = DockHeight;
            double totalH = dockH + 28;

            double targetW = Math.Min(sw - 36, Math.Max(620, sw * 0.72));
            double barW = Math.Min(sw - 16, targetW);
            Width = barW;
            Height = totalH;

            _relLeftDip = Math.Round((sw - barW) / 2.0);
            if (_cfg.Position == "Bottom")
            {
                double trayLift = 0;
                if (!_cfg.HideNativeTaskbar)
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
                    if (_onRefreshAllBars != null) _onRefreshAllBars();
                    if (_onShowToast != null) _onShowToast(added == 1 ? ("📌 Di-pin ke Dock: " + lastNice) : ("📌 " + added + " aplikasi di-pin ke Dock"));
                }
            };

            var dockLayers = new Grid();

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

            _tintLayer = new Border
            {
                Background = _theme.BarBackground,
                CornerRadius = new CornerRadius(radius),
                IsHitTestVisible = false
            };
            dockLayers.Children.Add(_tintLayer);

            var sheenBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            sheenBrush.GradientStops.Add(new GradientStop(Colors.Transparent, 0.0));
            sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(_theme.IsDark ? (byte)110 : (byte)175, 255, 255, 255), 0.22));
            sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(_theme.IsDark ? (byte)140 : (byte)205, 255, 255, 255), 0.5));
            sheenBrush.GradientStops.Add(new GradientStop(Color.FromArgb(_theme.IsDark ? (byte)110 : (byte)175, 255, 255, 255), 0.78));
            sheenBrush.GradientStops.Add(new GradientStop(Colors.Transparent, 1.0));
            sheenBrush.Freeze();

            _sheenLine = new Border
            {
                Height = 1.0,
                VerticalAlignment = VerticalAlignment.Top,
                Background = sheenBrush,
                Margin = new Thickness(Math.Max(10, radius), 0, Math.Max(10, radius), 0),
                IsHitTestVisible = false
            };
            dockLayers.Children.Add(_sheenLine);

            var barGrid = new Grid { Margin = new Thickness(6, 0, 6, 0) };
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            barGrid.MouseRightButtonUp += (s, e) =>
            {
                if (e.OriginalSource == barGrid || e.OriginalSource == _centerDockHost || e.OriginalSource == _dockAppsPanel)
                {
                    e.Handled = true;
                    var pt = e.GetPosition(this);
                    if (_onOpenSettings != null) _onOpenSettings(this, Left + pt.X);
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

            // LEFT ZONE: Compact Search + Volume Mixer + Monitor Tag
            var leftPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var toggleGroup = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            Border compactSearch = null;
            compactSearch = CreateCircleToggle(UiHelpers.CreateGlyph("\uE721", 11.5, _theme.Accent), () =>
            {
                if (_onOpenSearch != null) _onOpenSearch(this, GetAnchorX(compactSearch) + 110);
            });
            AttachSimpleHoverPreview(compactSearch, "Smart Search & Perintah", "Alt+Space", new List<string> { "Cari aplikasi, file, kalkulator, perintah cepat" });
            toggleGroup.Children.Add(compactSearch);

            Border volBtn = null;
            volBtn = CreateCircleToggle(UiHelpers.CreateGlyph("\uE767", 11.5, _theme.TextPrimary), () =>
            {
                if (_onOpenVolumeMixer != null) _onOpenVolumeMixer(this, GetAnchorX(volBtn));
            });
            AttachSimpleHoverPreview(volBtn, "Volume Mixer", "Klik", new List<string> { "Atur volume master & per aplikasi" });
            toggleGroup.Children.Add(volBtn);

            var toggleCapsule = new Border
            {
                Background = _theme.PillBg,
                BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#1AFFFFFF") : AuraTheme.BrushFromHex("#38FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Math.Max(6, radius - 6)),
                Height = Math.Max(28, dockH - 12),
                Padding = new Thickness(4, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = toggleGroup
            };
            leftPanel.Children.Add(toggleCapsule);

            // Subtle monitor badge on secondary monitors
            var monBadge = new Border
            {
                Background = _theme.PillBg,
                BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#15FFFFFF") : AuraTheme.BrushFromHex("#28FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = UiHelpers.CreateText("M" + _barMonitor.Index, 10, _theme.TextSecondary, FontWeights.SemiBold)
            };
            AttachSimpleHoverPreview(monBadge, _barMonitor.DisplayLabel, "Multi-Monitor", new List<string> { "DPI: " + Math.Round(_barMonitor.DpiScale * 100) + "%" });
            leftPanel.Children.Add(monBadge);

            Grid.SetColumn(leftPanel, 0);
            barGrid.Children.Add(leftPanel);

            // CENTER ZONE: 60 FPS Spring Wave Dock
            _centerDockHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = Brushes.Transparent
            };
            _centerDockHost.MouseMove += OnDockWaveMouseMove;
            _centerDockHost.MouseLeave += OnDockWaveMouseLeave;

            var startGrid = new Grid { Width = 15, Height = 15 };
            startGrid.RowDefinitions.Add(new RowDefinition());
            startGrid.RowDefinitions.Add(new RowDefinition());
            startGrid.ColumnDefinitions.Add(new ColumnDefinition());
            startGrid.ColumnDefinitions.Add(new ColumnDefinition());
            string[] startHex = { "#60A5FA", "#38BDF8", "#3B82F6", "#2563EB" };
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    var sq = new Border
                    {
                        Background = AuraTheme.BrushFromHex(startHex[r * 2 + c]),
                        CornerRadius = new CornerRadius(1.5),
                        Margin = new Thickness(0.8)
                    };
                    Grid.SetRow(sq, r);
                    Grid.SetColumn(sq, c);
                    startGrid.Children.Add(sq);
                }
            }
            _startSlot = CreateWaveIconSlot(startGrid, "Start Menu", "Win", new List<string> { "Klik Kiri: Start Menu · Klik Kanan: Menu Power" }, false, false,
                NativeMethods.OpenStartMenu,
                () => { if (_onOpenPower != null) _onOpenPower(this, GetAnchorX(_startSlot.Wrapper)); });
            _centerDockHost.Children.Add(_startSlot.Wrapper);

            if (_cfg.ShowTaskView)
            {
                var tvGlyph = UiHelpers.CreateGlyph("\uE7C4", 15, _theme.TextPrimary);
                tvGlyph.HorizontalAlignment = HorizontalAlignment.Center;
                _taskViewSlot = CreateWaveIconSlot(tvGlyph, "Task View", "Win+Tab", new List<string> { "Lihat & kelola Desktop Virtual" }, false, false,
                    NativeMethods.OpenTaskView);
                _centerDockHost.Children.Add(_taskViewSlot.Wrapper);
            }
            else
            {
                _taskViewSlot = null;
            }

            _dockAppsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _centerDockHost.Children.Add(_dockAppsPanel);

            Grid.SetColumn(_centerDockHost, 1);
            barGrid.Children.Add(_centerDockHost);

            // RIGHT ZONE: Clock/Date + Settings Gear + Show Desktop Sliver
            var rightPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };

            var clockStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var timeRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _clockMainText = UiHelpers.CreateText("12:00", 12.8, _theme.TextPrimary, FontWeights.Bold);
            _clockSecText = UiHelpers.CreateText(":00", 10, _theme.Accent, FontWeights.SemiBold);
            _clockSecText.VerticalAlignment = VerticalAlignment.Bottom;
            _clockSecText.Margin = new Thickness(1, 0, 0, 1.5);
            _clockSecText.Visibility = _cfg.ShowClockSeconds ? Visibility.Visible : Visibility.Collapsed;
            timeRow.Children.Add(_clockMainText);
            timeRow.Children.Add(_clockSecText);
            _clockDateText = UiHelpers.CreateText("Rab 01 Jan", 9.6, _theme.TextSecondary);
            _clockDateText.HorizontalAlignment = HorizontalAlignment.Right;
            clockStack.Children.Add(timeRow);
            clockStack.Children.Add(_clockDateText);

            Border clockBtn = null;
            clockBtn = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(2, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = clockStack
            };
            clockBtn.MouseEnter += (s, e) => clockBtn.Background = _theme.PillBg;
            clockBtn.MouseLeave += (s, e) => clockBtn.Background = Brushes.Transparent;
            clockBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (_onOpenCalendar != null) _onOpenCalendar(this, GetAnchorX(clockBtn));
            };
            rightPanel.Children.Add(clockBtn);

            Border gearBtn = null;
            var gearGlyph = UiHelpers.CreateGlyph("\uE713", 12.5, _theme.TextPrimary);
            gearGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            gearGlyph.VerticalAlignment = VerticalAlignment.Center;
            gearBtn = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = _theme.PillBg,
                BorderBrush = _theme.IsDark ? AuraTheme.BrushFromHex("#1AFFFFFF") : AuraTheme.BrushFromHex("#38FFFFFF"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(2, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = new Grid { Children = { gearGlyph } }
            };
            gearBtn.MouseEnter += (s, e) => gearBtn.Background = _theme.PillHoverBg;
            gearBtn.MouseLeave += (s, e) => gearBtn.Background = _theme.PillBg;
            gearBtn.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (_onOpenSettings != null) _onOpenSettings(this, GetAnchorX(gearBtn));
            };
            AttachSimpleHoverPreview(gearBtn, "Pengaturan & Tema", "Klik", new List<string> { "Atur monitor, tema, wallpaper, widget" });
            rightPanel.Children.Add(gearBtn);

            var deskSliver = new Border
            {
                Width = 6,
                Height = Math.Max(20, dockH - 22),
                CornerRadius = new CornerRadius(3),
                Background = _theme.Separator,
                Margin = new Thickness(2, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            deskSliver.MouseEnter += (s, e) => deskSliver.Background = _theme.Accent;
            deskSliver.MouseLeave += (s, e) => deskSliver.Background = _theme.Separator;
            deskSliver.MouseLeftButtonUp += (s, e) => { e.Handled = true; NativeMethods.ToggleShowDesktop(); };
            AttachSimpleHoverPreview(deskSliver, "Tampilkan Desktop", "Win+D", new List<string> { "Klik untuk sembunyikan/tampilkan jendela" });
            rightPanel.Children.Add(deskSliver);

            Grid.SetColumn(rightPanel, 2);
            barGrid.Children.Add(rightPanel);

            dockLayers.Children.Add(barGrid);
            _dockBorder.Child = dockLayers;
            outerGrid.Children.Add(_dockBorder);
            Content = outerGrid;
        }

        private Border CreateCircleToggle(UIElement icon, Action onClick)
        {
            var b = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = Brushes.Transparent,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = new Grid { Children = { icon } }
            };
            if (icon is FrameworkElement)
            {
                ((FrameworkElement)icon).HorizontalAlignment = HorizontalAlignment.Center;
                ((FrameworkElement)icon).VerticalAlignment = VerticalAlignment.Center;
            }
            b.MouseEnter += (s, e) => b.Background = _theme.PillHoverBg;
            b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; _hoverPreview.HidePreview(); if (onClick != null) onClick(); };
            return b;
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
                if (_hasActiveFlyout != null && _hasActiveFlyout()) return;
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

            var wrapper = new Border
            {
                Background = AuraTheme.BrushFromHex("#01000000"),
                Margin = new Thickness(1.5, 0, 1.5, 0),
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = Cursors.Hand,
                Child = grid
            };

            var slot = new DockIconSlot
            {
                Wrapper = wrapper,
                Scale = scale,
                Translate = translate,
                PreviewTitle = title,
                PreviewBadge = badge,
                PreviewLines = lines,
                TargetWindowHwnd = targetHwnd,
                TargetWindows = targetWindows,
                PreviewIcon = previewIcon
            };

            wrapper.MouseEnter += (s, e) =>
            {
                if (_hasActiveFlyout != null && _hasActiveFlyout()) return;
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
            const double lerp = 0.34;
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
            if (_centerDockHost == null) return;
            double mouseX = e.GetPosition(_centerDockHost).X;
            bool atBottom = (_cfg.Position == "Bottom");
            UpdateSlotWaveTarget(_startSlot, mouseX, atBottom);
            UpdateSlotWaveTarget(_taskViewSlot, mouseX, atBottom);
            for (int i = 0; i < _dockSlots.Count; i++) UpdateSlotWaveTarget(_dockSlots[i], mouseX, atBottom);
            EnsureWaveSpringRunning();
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

        public void SyncClock()
        {
            if (_clockMainText == null) return;
            var now = DateTime.Now;
            _clockMainText.Text = now.ToString("HH:mm");
            if (_clockSecText != null)
            {
                _clockSecText.Text = now.ToString(":ss");
                _clockSecText.Visibility = _cfg.ShowClockSeconds ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_clockDateText != null)
                _clockDateText.Text = now.ToString("ddd, dd MMM", new CultureInfo("id-ID"));
        }

        public void SyncFastTick(bool hasActiveFlyout)
        {
            SyncClock();

            int curTrayPx = (!_cfg.HideNativeTaskbar && _cfg.Position == "Bottom")
                ? NativeMethods.GetVisibleNativeTaskbarBottomPx(_barMonitor.BoundsPx)
                : 0;
            if (curTrayPx != _lastNativeTrayPx)
            {
                _lastNativeTrayPx = curTrayPx;
                PositionBar();
                UpdateFrostClip(true);
            }

            if (_cfg.AutoHideFullscreen)
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                bool isFs = NativeMethods.IsFullscreenAppActive(hwnd, _barMonitor.BoundsPx);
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

            if (_cfg.SmartDodgeBar && !_hiddenByFullscreen)
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                bool atBottom = (_cfg.Position == "Bottom");
                double dpi = _barMonitor.DpiScale > 0 ? _barMonitor.DpiScale : GetDpiScale();
                int barZonePx = (int)Math.Ceiling((DockHeight + 16) * dpi);
                var cur = System.Windows.Forms.Cursor.Position;
                bool inMonitorX = cur.X >= _barMonitor.BoundsPx.Left && cur.X <= _barMonitor.BoundsPx.Right;
                bool edgeTrigger = inMonitorX && (atBottom ? (cur.Y >= _barMonitor.BoundsPx.Bottom - 4) : (cur.Y <= _barMonitor.BoundsPx.Top + 3));
                bool insideBarBand = inMonitorX && (atBottom ? (cur.Y >= _barMonitor.BoundsPx.Bottom - barZonePx) : (cur.Y <= _barMonitor.BoundsPx.Top + barZonePx));

                bool keepVisible = hasActiveFlyout
                    || edgeTrigger
                    || (!_dodgedHidden && insideBarBand)
                    || !NativeMethods.IsWindowOverlappingBarEdge(hwnd, IntPtr.Zero, atBottom, barZonePx, _barMonitor.BoundsPx);

                if (keepVisible)
                {
                    _dodgeHideTicks = 0;
                    if (_dodgedHidden)
                    {
                        _dodgedHidden = false;
                        Visibility = Visibility.Visible;
                    }
                }
                else if (!_dodgedHidden)
                {
                    _dodgeHideTicks++;
                    if (_dodgeHideTicks >= 3)
                    {
                        _dodgedHidden = true;
                        CancelPendingPreview();
                        _hoverPreview.HidePreview();
                        if (_livePreview != null) _livePreview.HideImmediate();
                        Visibility = Visibility.Hidden;
                    }
                }
            }
            else if (_dodgedHidden)
            {
                _dodgedHidden = false;
                _dodgeHideTicks = 0;
                if (!_hiddenByFullscreen) Visibility = Visibility.Visible;
            }
        }

        public void UpdateWindows(List<WindowInfo> allWindows, bool force = false)
        {
            if (_dockAppsPanel == null || allWindows == null) return;

            var filteredWins = _cfg.PerMonitorWindowFilter
                ? allWindows.Where(w => MonitorManager.IsPointOnMonitor(w.BoundsPx, _barMonitor) ||
                                        string.Equals(w.MonitorDeviceName, _barMonitor.DeviceName, StringComparison.OrdinalIgnoreCase)).ToList()
                : allWindows;

            var pinnedList = _cfg.PinnedApps ?? new List<PinnedAppItem>();
            string pinSig = string.Join(",", pinnedList.Where(a => a != null).Select(a => (a.Name ?? "") + "|" + (a.Path ?? "")));
            string winSig = string.Join("|", filteredWins.Select(w => w.Handle.ToInt64() + ":" + (w.IsActive ? "1" : "0") + ":" + (w.IsMinimized ? "m" : "n")));
            string combinedSig = pinSig + "||" + winSig;
            if (!force && combinedSig == _lastWindowsSignature) return;
            _lastWindowsSignature = combinedSig;

            _dockAppsPanel.Children.Clear();
            _dockSlots.Clear();
            var matchedHandles = new HashSet<IntPtr>();

            if (_cfg.ShowPinnedApps)
            {
                for (int idx = 0; idx < pinnedList.Count; idx++)
                {
                    int indexCopy = idx;
                    var appCopy = pinnedList[idx];
                    if (appCopy == null || string.IsNullOrWhiteSpace(appCopy.Path)) continue;
                    string appNameSafe = string.IsNullOrWhiteSpace(appCopy.Name) ? System.IO.Path.GetFileNameWithoutExtension(appCopy.Path) : appCopy.Name;
                    var matchingWins = filteredWins.Where(w => MainBarWindow.WindowMatchesPinned(w, appCopy)).ToList();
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

                    string badge = isActive ? "Aktif" : (isRunning ? matchingWins.Count + " Jendela" : "Pinned");
                    var previewLines = isRunning
                        ? matchingWins.Select(m => "• " + m.Title).Take(3).ToList()
                        : new List<string> { "Klik: Buka · Klik Kanan: Atur Urutan / Unpin" };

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
                                var activeWin = matchingWins.FirstOrDefault(w => w.IsActive);
                                if (matchingWins.Count == 1)
                                {
                                    if (_onFocusWindow != null) _onFocusWindow(matchingWins[0].Handle, true);
                                }
                                else if (activeWin != null)
                                {
                                    int curIdx = matchingWins.IndexOf(activeWin);
                                    WindowInfo nextOther = null;
                                    for (int k = 1; k < matchingWins.Count; k++)
                                    {
                                        var cand = matchingWins[(curIdx + k) % matchingWins.Count];
                                        if (!NativeMethods.IsIconic(cand.Handle)) { nextOther = cand; break; }
                                    }
                                    if (nextOther != null) { if (_onFocusWindow != null) _onFocusWindow(nextOther.Handle, false); }
                                    else { if (_onFocusWindow != null) _onFocusWindow(activeWin.Handle, true); }
                                }
                                else
                                {
                                    var targetWin = matchingWins.FirstOrDefault(w => !NativeMethods.IsIconic(w.Handle)) ?? matchingWins[0];
                                    if (_onFocusWindow != null) _onFocusWindow(targetWin.Handle, false);
                                }
                            }
                        },
                        () =>
                        {
                            var menu = new List<GlassMenuItem>();
                            menu.Add(new GlassMenuItem
                            {
                                Glyph = "\uE8A7",
                                Label = "Buka Jendela Baru",
                                OnClick = () => { try { Process.Start(new ProcessStartInfo(appCopy.Path, appCopy.Args ?? "") { UseShellExecute = true }); } catch { } }
                            });
                            if (indexCopy > 0)
                            {
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE76B",
                                    Label = "Geser ke Kiri",
                                    OnClick = () =>
                                    {
                                        var tmp = _cfg.PinnedApps[indexCopy - 1];
                                        _cfg.PinnedApps[indexCopy - 1] = appCopy;
                                        _cfg.PinnedApps[indexCopy] = tmp;
                                        ConfigManager.Save(_cfg);
                                        if (_onRefreshAllBars != null) _onRefreshAllBars();
                                    }
                                });
                            }
                            if (indexCopy < _cfg.PinnedApps.Count - 1)
                            {
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE76C",
                                    Label = "Geser ke Kanan",
                                    OnClick = () =>
                                    {
                                        var tmp = _cfg.PinnedApps[indexCopy + 1];
                                        _cfg.PinnedApps[indexCopy + 1] = appCopy;
                                        _cfg.PinnedApps[indexCopy] = tmp;
                                        ConfigManager.Save(_cfg);
                                        if (_onRefreshAllBars != null) _onRefreshAllBars();
                                    }
                                });
                            }
                            if (isRunning)
                            {
                                var snapTarget = matchingWins.FirstOrDefault(w => w.IsActive) ?? matchingWins[0];
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90C",
                                    Label = "Tempel Kiri (50%)",
                                    OnClick = () => NativeMethods.SnapWindow(snapTarget.Handle, "Left", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90D",
                                    Label = "Tempel Kanan (50%)",
                                    OnClick = () => NativeMethods.SnapWindow(snapTarget.Handle, "Right", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE740",
                                    Label = "Tengah Fokus (80%)",
                                    OnClick = () => NativeMethods.SnapWindow(snapTarget.Handle, "Center", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE8BB",
                                    Label = "Tutup Aplikasi",
                                    IsDanger = true,
                                    OnClick = () => { foreach (var mw in matchingWins) NativeMethods.PostMessage(mw.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero); }
                                });
                            }
                            menu.Add(new GlassMenuItem
                            {
                                Glyph = "\uE77A",
                                Label = "Unpin dari Dock",
                                IsDanger = true,
                                OnClick = () =>
                                {
                                    _cfg.PinnedApps.Remove(appCopy);
                                    ConfigManager.Save(_cfg);
                                    if (_onRefreshAllBars != null) _onRefreshAllBars();
                                    if (_onShowToast != null) _onShowToast("✓ Unpin: " + appCopy.Name);
                                }
                            });
                            if (_onOpenFlyout != null) _onOpenFlyout(this, new DarkGlassMenuFlyout(_theme, appCopy.Name, menu), GetAnchorX(slot.Wrapper));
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

                    _dockSlots.Add(slot);
                    _dockAppsPanel.Children.Add(slot.Wrapper);
                }
            }

            if (_cfg.ShowActiveWindows)
            {
                var unpinned = filteredWins.Where(w => !matchedHandles.Contains(w.Handle)).Take(12).ToList();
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
                        slot = CreateWaveIconSlot(iconEl, w.Title, w.IsActive ? "Aktif" : "Berjalan",
                            new List<string> { w.Title, "Klik Kanan: Pin ke Dock / Tutup" }, true, w.IsActive,
                            () => { if (_onFocusWindow != null) _onFocusWindow(winCopy.Handle, true); },
                            () =>
                            {
                                var menu = new List<GlassMenuItem>();
                                if (!string.IsNullOrEmpty(winCopy.ExePath) && System.IO.File.Exists(winCopy.ExePath))
                                {
                                    menu.Add(new GlassMenuItem
                                    {
                                        Glyph = "\uE718",
                                        Label = "Pin ke Dock",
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
                                            if (_onRefreshAllBars != null) _onRefreshAllBars();
                                            if (_onShowToast != null) _onShowToast("📌 Di-pin ke Dock: " + nice);
                                        }
                                    });
                                }
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90C",
                                    Label = "Tempel Kiri (50%)",
                                    OnClick = () => NativeMethods.SnapWindow(winCopy.Handle, "Left", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE90D",
                                    Label = "Tempel Kanan (50%)",
                                    OnClick = () => NativeMethods.SnapWindow(winCopy.Handle, "Right", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE740",
                                    Label = "Tengah Fokus (80%)",
                                    OnClick = () => NativeMethods.SnapWindow(winCopy.Handle, "Center", _cfg)
                                });
                                menu.Add(new GlassMenuItem
                                {
                                    Glyph = "\uE8BB",
                                    Label = "Tutup Jendela",
                                    IsDanger = true,
                                    OnClick = () => NativeMethods.PostMessage(winCopy.Handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero)
                                });
                                if (_onOpenFlyout != null) _onOpenFlyout(this, new DarkGlassMenuFlyout(_theme, titleName, menu), GetAnchorX(slot.Wrapper));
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
        }

        public void ApplyLiveStyleOnly(AuraTheme theme)
        {
            _theme = theme;
            if (_dockBorder == null) return;
            double radius = (DockHeight / 2.0) * (_cfg.CornerRadiusPercent / 100.0);
            _dockBorder.CornerRadius = new CornerRadius(radius);
            if (_tintLayer != null) _tintLayer.Background = _theme.BarBackground;
            UpdateFrostClip();
        }

        public void RebuildForThemeAndMonitor(DisplayScreenInfo monitor, AuraTheme theme, string wallpaperSig)
        {
            _barMonitor = monitor;
            _theme = theme;
            _lastWallpaperSig = wallpaperSig;
            _lastRefractSig = "";
            RefreshWallpaperStripCache();
            BuildUi();
            PositionBar();
            UpdateFrostClip(true);
            SyncClock();
        }

        public void RecoverFromRenderFault()
        {
            _lastRefractSig = "";
            RefreshWallpaperStripCache();
            UpdateFrostClip(true);
        }

        public void Cleanup()
        {
            try { StopWaveSpring(); } catch { }
            try { CancelPendingPreview(); } catch { }
            try { if (_hoverPreview != null) _hoverPreview.Close(); } catch { }
            try { if (_livePreview != null) _livePreview.Close(); } catch { }
            try { Close(); } catch { }
        }
    }
}
