using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace AuraBar
{
    public class GlassFlyoutBase : Window
    {
        protected AuraTheme Theme;
        protected Border RootBorder;
        protected bool SuspendAutoClose;

        public GlassFlyoutBase(AuraTheme theme, double width, double maxHeight)
        {
            Theme = theme;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Width = width + 24; // margin for shadow
            SizeToContent = SizeToContent.Height;
            MaxHeight = maxHeight + 24;
            Background = Brushes.Transparent;
            FontFamily = UiHelpers.UiFont;

            RootBorder = new Border
            {
                Background = theme.FlyoutTint,
                BorderBrush = theme.BorderStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(15),
                Margin = new Thickness(12),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 6,
                    Opacity = 0.45,
                    Color = Colors.Black
                }
            };
            Content = RootBorder;

            // Modern slim scrollbar + sleek slider for every flyout (resolved via implicit styles)
            var sbStyle = UiStyles.ScrollBarStyle(theme.IsDark);
            if (sbStyle != null) RootBorder.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = sbStyle;
            var slStyle = UiStyles.SliderStyle(theme.IsDark, theme.AccentColor);
            if (slStyle != null) RootBorder.Resources[typeof(Slider)] = slStyle;

            Deactivated += (s, e) =>
            {
                if (SuspendAutoClose) return;
                try { Close(); } catch { }
            };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { try { Close(); } catch { } }
            };
        }

        protected double EstimateFlyoutHeight()
        {
            try
            {
                RootBorder.Measure(new Size(Width, MaxHeight));
                double h = RootBorder.DesiredSize.Height;
                if (h > 10 && !double.IsInfinity(h) && !double.IsNaN(h))
                    return Math.Min(MaxHeight, h);
            }
            catch { }
            return Math.Min(MaxHeight, 380);
        }

        public void ShowNearAnchor(Window barWindow, double anchorCenterX, bool barAtTop)
        {
            var mon = MonitorManager.GetScreenFromWindow(barWindow);
            double dpi = mon.DpiScale > 0 ? mon.DpiScale : 1.0;
            double barLeftDip = barWindow.Left;
            double barTopDip = barWindow.Top;
            try
            {
                var barOriginPx = barWindow.PointToScreen(new Point(0, 0));
                barLeftDip = barOriginPx.X / dpi;
                barTopDip = barOriginPx.Y / dpi;
            }
            catch { }

            double monLeftDip = mon.BoundsPx.Left / dpi;
            double monTopDip = mon.BoundsPx.Top / dpi;
            double monWidthDip = mon.WidthDip;
            double monHeightDip = mon.HeightDip;

            // anchorCenterX is passed in barWindow's DIP coordinate space (barWindow.Left + relX);
            // adjust relative to barLeftDip in case mixed-DPI shifted barWindow.Left vs barOriginPx.X / dpi
            double relAnchor = anchorCenterX - barWindow.Left;
            if (relAnchor < 0 || relAnchor > Math.Max(barWindow.Width, barWindow.ActualWidth) + 80)
                relAnchor = (barWindow.ActualWidth > 0 ? barWindow.ActualWidth : barWindow.Width) / 2.0;
            double absAnchorDip = barLeftDip + relAnchor;

            double left = absAnchorDip - (Width / 2.0);
            if (left < monLeftDip + 4) left = monLeftDip + 4;
            if (left + Width > monLeftDip + monWidthDip - 4) left = Math.Max(monLeftDip + 4, monLeftDip + monWidthDip - Width - 4);

            double estH = EstimateFlyoutHeight();
            double top;
            if (barAtTop)
            {
                double dockBottom = barTopDip + Math.Max(28, barWindow.ActualHeight - 25);
                top = dockBottom + 6;
                if (top + estH > monTopDip + monHeightDip - 4)
                    top = Math.Max(monTopDip + 4, monTopDip + monHeightDip - estH - 4);
            }
            else
            {
                top = barTopDip + 20 - estH;
                if (top < monTopDip + 4) top = monTopDip + 4;
            }

            // Smooth Flagship Scale + Slide + Fade Entrance Animation!
            var scale = new ScaleTransform(0.96, 0.96);
            var slide = new TranslateTransform(0, barAtTop ? -10 : 12);
            var tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(slide);
            RootBorder.RenderTransformOrigin = new Point(0.5, barAtTop ? 0.0 : 1.0);
            RootBorder.RenderTransform = tg;
            RootBorder.Opacity = 0;

            Left = left;
            Top = top;
            Show();
            MonitorManager.MoveWindowPhysical(this, (int)Math.Round(left * dpi), (int)Math.Round(top * dpi));

            if (!barAtTop)
            {
                Action repositionBottom = () =>
                {
                    if (!IsVisible) return;
                    double curDpi = MonitorManager.GetWindowDpiScale(this, mon);
                    double mTop = mon.BoundsPx.Top / curDpi;
                    double mH = mon.BoundsPx.Height / curDpi;
                    double bTop = barTopDip;
                    try { bTop = barWindow.PointToScreen(new Point(0, 0)).Y / curDpi; } catch { }
                    double hNow = ActualHeight > 10 ? ActualHeight : estH;
                    double targetTop = bTop + 20 - hNow;
                    if (targetTop < mTop + 4) targetTop = mTop + 4;
                    if (targetTop + hNow > mTop + mH - 4) targetTop = Math.Max(mTop + 4, mTop + mH - hNow - 4);
                    MonitorManager.MoveWindowPhysical(this, (int)Math.Round(left * curDpi), (int)Math.Round(targetTop * curDpi));
                };
                SizeChanged += (s, e) => repositionBottom();
                Loaded += (s, e) => repositionBottom();
            }

            Activate();

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(180);
            RootBorder.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(barAtTop ? -10 : 12, 0, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
        }

        public void ShowNearPoint(double left, double top, DisplayScreenInfo targetMonitor = null)
        {
            double estDpi = MonitorManager.GetPrimaryScreen().DpiScale;
            var mon = targetMonitor ?? MonitorManager.GetScreenFromPointPx((int)Math.Round(left * estDpi), (int)Math.Round(top * estDpi));
            double dpi = mon.DpiScale > 0 ? mon.DpiScale : 1.0;
            double mLeft = mon.BoundsPx.Left / dpi;
            double mTop = mon.BoundsPx.Top / dpi;
            double sw = mon.WidthDip;
            double sh = mon.HeightDip;
            double estH = EstimateFlyoutHeight();
            if (left < mLeft + 6) left = mLeft + 6;
            if (left + Width > mLeft + sw - 6) left = Math.Max(mLeft + 6, mLeft + sw - Width - 6);
            if (top + estH > mTop + sh - 6) top = Math.Max(mTop + 6, mTop + sh - estH - 6);
            if (top < mTop + 6) top = mTop + 6;
            Left = left;
            Top = top;

            var scale = new ScaleTransform(0.96, 0.96);
            var slide = new TranslateTransform(10, 0);
            var tg = new TransformGroup();
            tg.Children.Add(scale);
            tg.Children.Add(slide);
            RootBorder.RenderTransformOrigin = new Point(0.0, 0.5);
            RootBorder.RenderTransform = tg;
            RootBorder.Opacity = 0;

            Show();
            MonitorManager.MoveWindowPhysical(this, (int)Math.Round(left * dpi), (int)Math.Round(top * dpi));

            Action repositionPoint = () =>
            {
                if (!IsVisible) return;
                double curDpi = MonitorManager.GetWindowDpiScale(this, mon);
                double cmTop = mon.BoundsPx.Top / curDpi;
                double cmH = mon.BoundsPx.Height / curDpi;
                double hNow = ActualHeight > 10 ? ActualHeight : estH;
                double curTop = top;
                if (curTop + hNow > cmTop + cmH - 6) curTop = Math.Max(cmTop + 6, cmTop + cmH - hNow - 6);
                MonitorManager.MoveWindowPhysical(this, (int)Math.Round(left * curDpi), (int)Math.Round(curTop * curDpi));
            };
            SizeChanged += (s, e) => repositionPoint();
            Loaded += (s, e) => repositionPoint();
            Activate();

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var dur = TimeSpan.FromMilliseconds(170);
            RootBorder.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur) { EasingFunction = ease });
            slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(10, 0, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1.0, dur) { EasingFunction = ease });
        }

        protected Button CreateActionButton(string text, Action onClick, bool isPrimary = false)
        {
            var btn = new Button
            {
                Content = text,
                FontFamily = UiHelpers.UiFont,
                FontSize = 12,
                Foreground = isPrimary ? Brushes.White : Theme.TextPrimary,
                Background = isPrimary ? Theme.Accent : Theme.PillBg,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 6, 10, 6),
                Cursor = Cursors.Hand
            };
            var tpl = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(cp);
            tpl.VisualTree = borderFactory;
            btn.Template = tpl;

            btn.MouseEnter += (s, e) => btn.Opacity = 0.88;
            btn.MouseLeave += (s, e) => btn.Opacity = 1.0;
            btn.Click += (s, e) => { if (onClick != null) onClick(); };
            return btn;
        }

        protected Border CreateSwitchRow(string glyph, string label, bool isOn, Action<bool> onToggle)
        {
            bool state = isOn;
            var dock = new DockPanel();

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = UiHelpers.CreateGlyph(glyph, 13, Theme.TextSecondary);
            ic.Margin = new Thickness(0, 0, 9, 0);
            left.Children.Add(ic);
            left.Children.Add(UiHelpers.CreateText(label, 12.2, Theme.TextPrimary, FontWeights.Medium));

            Color onColor = (Color)ColorConverter.ConvertFromString("#22C55E");
            Color offColor = (Color)ColorConverter.ConvertFromString("#45FFFFFF");
            var knobMove = new TranslateTransform(state ? 16 : 0, 0);
            var knob = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = knobMove
            };
            var trackBrush = new SolidColorBrush(state ? onColor : offColor);
            var track = new Border
            {
                Width = 36,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(3),
                Background = trackBrush,
                Child = knob
            };
            DockPanel.SetDock(track, Dock.Right);
            dock.Children.Add(track);
            dock.Children.Add(left);

            var row = new Border
            {
                Background = Theme.PillBg,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 5),
                Cursor = Cursors.Hand,
                Child = dock
            };
            row.MouseEnter += (s, e) => row.Background = Theme.PillHoverBg;
            row.MouseLeave += (s, e) => row.Background = Theme.PillBg;
            row.MouseLeftButtonUp += (s, e) =>
            {
                state = !state;
                var dur = TimeSpan.FromMilliseconds(170);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                knobMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(state ? 16 : 0, dur) { EasingFunction = ease });
                trackBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(state ? onColor : offColor, dur));
                if (onToggle != null) onToggle(state);
            };
            return row;
        }
    }

    // 1. LumaBar-style Quick Toggles & Brightness/Volume Flyout
    public class QuickTogglesFlyout : GlassFlyoutBase
    {
        public QuickTogglesFlyout(AuraTheme theme, AppConfig cfg, SystemMonitor monitor, Action onApplySettings, Action onRefreshBar, Action onPeekTray = null)
            : base(theme, 305, 580)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };

            var title = UiHelpers.CreateText("Quick Toggles & Kontrol", 13.5, theme.TextPrimary, FontWeights.SemiBold);
            title.Margin = new Thickness(2, 0, 0, 10);
            stack.Children.Add(title);

            // Brightness slider
            int curBri = monitor.BrightnessPercent;
            var briVal = UiHelpers.CreateText(curBri + "%", 11.5, theme.TextSecondary);
            stack.Children.Add(CreateMiniSlider("\uE706", "Kecerahan Layar", curBri, 5, 100, briVal, v =>
            {
                monitor.SetBrightness(v);
                briVal.Text = v + "%";
                if (onRefreshBar != null) onRefreshBar();
            }));

            // Switches (LumaBar Quick Toggles!)
            stack.Children.Add(CreateActionButton("📶 Pengaturan Wi-Fi (" + (string.IsNullOrEmpty(monitor.WifiName) ? "Settings" : monitor.WifiName) + ")", () =>
            {
                Close();
                try { Process.Start(new ProcessStartInfo("ms-settings:network-wifi") { UseShellExecute = true }); } catch { }
            }));
            stack.Children.Add(CreateActionButton("🔵 Pengaturan Bluetooth & Perangkat", () =>
            {
                Close();
                try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); } catch { }
            }));
            stack.Children.Add(CreateSwitchRow("\uE720", "Bisukan Mikrofon (Mic Mute)", AudioController.IsMicMuted(), v =>
            {
                AudioController.ToggleMicMute();
            }));
            stack.Children.Add(CreateSwitchRow("\uE74F", "Mute Speakers", AudioController.IsMuted(), v =>
            {
                AudioController.ToggleMute();
                if (onRefreshBar != null) onRefreshBar();
            }));
            stack.Children.Add(CreateSwitchRow("\uE708", "Keep Awake (Jangan Tidur)", cfg.KeepAwake, v =>
            {
                cfg.KeepAwake = v;
                NativeMethods.SetKeepAwake(v);
                ConfigManager.Save(cfg);
            }));
            stack.Children.Add(CreateSwitchRow("\uE7F4", "Tampilkan Ikon Desktop", NativeMethods.AreDesktopIconsVisible(), v =>
            {
                NativeMethods.ToggleDesktopIcons();
            }));
            stack.Children.Add(CreateSwitchRow("\uE793", "Windows Dark Mode", SystemMonitor.IsWindowsDarkMode(), v =>
            {
                SystemMonitor.ToggleWindowsDarkMode();
            }));
            stack.Children.Add(CreateSwitchRow("\uE737", "Ganti Taskbar Windows", cfg.HideNativeTaskbar, v =>
            {
                cfg.HideNativeTaskbar = v;
                ConfigManager.Save(cfg);
                onApplySettings();
            }));

            // Quick utility buttons (3x2 grid)
            var btnGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition());
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition());
            btnGrid.RowDefinitions.Add(new RowDefinition());
            btnGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            btnGrid.RowDefinitions.Add(new RowDefinition());
            btnGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            btnGrid.RowDefinitions.Add(new RowDefinition());

            var trayBtn = CreateActionButton("^ Intip System Tray", () => { Close(); if (onPeekTray != null) onPeekTray(); }, true);
            var nightBtn = CreateActionButton("Cahaya Malam", () => { Close(); try { Process.Start(new ProcessStartInfo("ms-settings:nightlight") { UseShellExecute = true }); } catch { } });
            var notifBtn = CreateActionButton("Notifikasi (Win+N)", () => { Close(); NativeMethods.OpenNotifications(); });
            var batBtn = CreateActionButton("Hemat Baterai", () => { Close(); try { Process.Start(new ProcessStartInfo("ms-settings:powersleep") { UseShellExecute = true }); } catch { } });
            var snipBtn = CreateActionButton("Screenshot", () => { Close(); try { Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true }); } catch { } });
            var lockBtn = CreateActionButton("Kunci Layar", () => { Close(); NativeMethods.LockWorkStation(); });

            Grid.SetRow(trayBtn, 0); Grid.SetColumn(trayBtn, 0);
            Grid.SetRow(nightBtn, 0); Grid.SetColumn(nightBtn, 2);
            Grid.SetRow(notifBtn, 2); Grid.SetColumn(notifBtn, 0);
            Grid.SetRow(batBtn, 2); Grid.SetColumn(batBtn, 2);
            Grid.SetRow(snipBtn, 4); Grid.SetColumn(snipBtn, 0);
            Grid.SetRow(lockBtn, 4); Grid.SetColumn(lockBtn, 2);
            btnGrid.Children.Add(trayBtn); btnGrid.Children.Add(nightBtn);
            btnGrid.Children.Add(notifBtn); btnGrid.Children.Add(batBtn);
            btnGrid.Children.Add(snipBtn); btnGrid.Children.Add(lockBtn);
            stack.Children.Add(btnGrid);

            var scroller = new SmoothScrollViewer { MaxHeight = 520, Content = stack };
            RootBorder.Child = scroller;
        }

        private Border CreateMiniSlider(string glyph, string label, int initial, int min, int max, TextBlock valLabel, Action<int> onChange)
        {
            var sp = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
            DockPanel.SetDock(valLabel, Dock.Right);
            top.Children.Add(valLabel);

            var left = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = UiHelpers.CreateGlyph(glyph, 12.5, Theme.Accent);
            ic.Margin = new Thickness(0, 0, 6, 0);
            left.Children.Add(ic);
            left.Children.Add(UiHelpers.CreateText(label, 12, Theme.TextPrimary, FontWeights.Medium));
            top.Children.Add(left);
            sp.Children.Add(top);

            var slider = new Slider { Minimum = min, Maximum = max, Value = initial, TickFrequency = 1, IsSnapToTickEnabled = true, Cursor = Cursors.Hand };
            slider.ValueChanged += (s, e) => onChange((int)Math.Round(e.NewValue));
            sp.Children.Add(slider);

            return new Border
            {
                Background = Theme.PillBg,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7, 10, 5),
                Margin = new Thickness(0, 0, 0, 8),
                Child = sp
            };
        }
    }

    // 2. LumaBar-style Monthly Calendar & Agenda/To-Do Flyout!
    public class CalendarAgendaFlyout : GlassFlyoutBase
    {
        private readonly AppConfig _cfg;
        private DateTime _viewMonth;
        private DateTime _selectedDate;
        private readonly TextBlock _monthTitle;
        private readonly Grid _daysGrid;
        private readonly StackPanel _agendaPanel;
        private readonly TextBlock _agendaHeader;
        private readonly TextBox _newAgendaBox;

        public CalendarAgendaFlyout(AuraTheme theme, AppConfig cfg) : base(theme, 520, 400)
        {
            _cfg = cfg;
            _selectedDate = DateTime.Today;
            _viewMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

            var mainGrid = new Grid();
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // LEFT: Monthly Calendar
            var calStack = new StackPanel();
            var navDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };

            var nextBtn = UiHelpers.CreateIconButton(theme, "\uE76C", 11, "Bulan Berikutnya", () => { _viewMonth = _viewMonth.AddMonths(1); RenderCalendar(); });
            var prevBtn = UiHelpers.CreateIconButton(theme, "\uE76B", 11, "Bulan Sebelumnya", () => { _viewMonth = _viewMonth.AddMonths(-1); RenderCalendar(); });
            DockPanel.SetDock(nextBtn, Dock.Right);
            DockPanel.SetDock(prevBtn, Dock.Right);
            navDock.Children.Add(nextBtn);
            navDock.Children.Add(prevBtn);

            _monthTitle = UiHelpers.CreateText("", 13.5, theme.TextPrimary, FontWeights.SemiBold);
            navDock.Children.Add(_monthTitle);
            calStack.Children.Add(navDock);

            // Day headers
            var hdrGrid = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            string[] dayNames = { "Sen", "Sel", "Rab", "Kam", "Jum", "Sab", "Min" };
            for (int c = 0; c < 7; c++)
            {
                hdrGrid.ColumnDefinitions.Add(new ColumnDefinition());
                var d = UiHelpers.CreateText(dayNames[c], 10.5, theme.TextSecondary, FontWeights.SemiBold);
                d.HorizontalAlignment = HorizontalAlignment.Center;
                Grid.SetColumn(d, c);
                hdrGrid.Children.Add(d);
            }
            calStack.Children.Add(hdrGrid);

            _daysGrid = new Grid();
            for (int c = 0; c < 7; c++) _daysGrid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int r = 0; r < 6; r++) _daysGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            calStack.Children.Add(_daysGrid);

            Grid.SetColumn(calStack, 0);
            mainGrid.Children.Add(calStack);

            // Divider
            var div = new Border { Width = 1, Background = theme.Separator, HorizontalAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(div, 1);
            mainGrid.Children.Add(div);

            // RIGHT: Agenda & To-Do for Selected Day
            var agDock = new DockPanel();

            _agendaHeader = UiHelpers.CreateText("", 13, theme.TextPrimary, FontWeights.SemiBold);
            _agendaHeader.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(_agendaHeader, Dock.Top);
            agDock.Children.Add(_agendaHeader);

            // Add agenda input at bottom
            var addGrid = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            addGrid.ColumnDefinitions.Add(new ColumnDefinition());
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            addGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _newAgendaBox = new TextBox
            {
                Background = theme.PillBg,
                Foreground = theme.TextPrimary,
                CaretBrush = theme.Accent,
                BorderBrush = theme.BorderStroke,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5),
                FontSize = 12,
                FontFamily = UiHelpers.UiFont
            };
            _newAgendaBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) AddAgenda(); };
            var addBtn = CreateActionButton("Tambah", () => AddAgenda(), true);
            Grid.SetColumn(_newAgendaBox, 0);
            Grid.SetColumn(addBtn, 2);
            addGrid.Children.Add(_newAgendaBox);
            addGrid.Children.Add(addBtn);
            DockPanel.SetDock(addGrid, Dock.Bottom);
            agDock.Children.Add(addGrid);

            _agendaPanel = new StackPanel();
            var scroller = new SmoothScrollViewer
            {
                MaxHeight = 200,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _agendaPanel
            };
            agDock.Children.Add(scroller);

            Grid.SetColumn(agDock, 2);
            mainGrid.Children.Add(agDock);

            RootBorder.Child = mainGrid;

            RenderCalendar();
            RenderAgenda();
        }

        private void RenderCalendar()
        {
            var idCulture = CultureInfo.GetCultureInfo("id-ID");
            _monthTitle.Text = _viewMonth.ToString("MMMM yyyy", idCulture);
            _daysGrid.Children.Clear();

            int firstDow = ((int)_viewMonth.DayOfWeek + 6) % 7; // Monday = 0
            int daysInMonth = DateTime.DaysInMonth(_viewMonth.Year, _viewMonth.Month);

            for (int day = 1; day <= daysInMonth; day++)
            {
                int slot = firstDow + day - 1;
                int row = slot / 7;
                int col = slot % 7;

                var dt = new DateTime(_viewMonth.Year, _viewMonth.Month, day);
                string dateKey = dt.ToString("yyyy-MM-dd");
                bool isToday = (dt == DateTime.Today);
                bool isSelected = (dt == _selectedDate);
                bool hasTasks = _cfg.Todos != null && _cfg.Todos.Any(t => t != null && t.DateKey == dateKey && !t.Done);

                var cellStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var numTb = UiHelpers.CreateText(day.ToString(), 12,
                    isSelected ? Brushes.White : (isToday ? Theme.Accent : Theme.TextPrimary),
                    (isToday || isSelected) ? FontWeights.Bold : FontWeights.Normal);
                numTb.HorizontalAlignment = HorizontalAlignment.Center;
                cellStack.Children.Add(numTb);

                if (hasTasks)
                {
                    cellStack.Children.Add(new Ellipse
                    {
                        Width = 4,
                        Height = 4,
                        Fill = isSelected ? Brushes.White : Theme.Accent,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 1, 0, 0)
                    });
                }

                var cell = new Border
                {
                    Width = 30,
                    Height = 30,
                    CornerRadius = new CornerRadius(15),
                    Background = isSelected ? Theme.Accent : (isToday ? Theme.AccentSoft : Brushes.Transparent),
                    Cursor = Cursors.Hand,
                    Child = cellStack
                };
                if (!isSelected)
                {
                    Brush baseBg = cell.Background;
                    cell.MouseEnter += (s, e) => cell.Background = Theme.PillHoverBg;
                    cell.MouseLeave += (s, e) => cell.Background = baseBg;
                }
                cell.MouseLeftButtonUp += (s, e) =>
                {
                    _selectedDate = dt;
                    RenderCalendar();
                    RenderAgenda();
                };

                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, col);
                _daysGrid.Children.Add(cell);
            }
        }

        private void AddAgenda()
        {
            string txt = (_newAgendaBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(txt)) return;
            _cfg.Todos.Insert(0, new TodoItem
            {
                Text = txt,
                Done = false,
                DateKey = _selectedDate.ToString("yyyy-MM-dd")
            });
            _newAgendaBox.Text = "";
            ConfigManager.Save(_cfg);
            RenderCalendar();
            RenderAgenda();
        }

        private void RenderAgenda()
        {
            var idCulture = CultureInfo.GetCultureInfo("id-ID");
            string key = _selectedDate.ToString("yyyy-MM-dd");
            _agendaHeader.Text = (_selectedDate == DateTime.Today ? "Hari Ini · " : "") + _selectedDate.ToString("ddd, dd MMM", idCulture);
            _agendaPanel.Children.Clear();

            var items = (_cfg.Todos ?? new List<TodoItem>()).Where(t => t != null && (string.IsNullOrEmpty(t.DateKey) || t.DateKey == key)).ToList();
            if (items.Count == 0)
            {
                _agendaPanel.Children.Add(UiHelpers.CreateText("Tidak ada jadwal/tugas di tanggal ini.", 11.5, Theme.TextSecondary));
                return;
            }

            foreach (var item in items)
            {
                var row = new DockPanel();
                var del = new TextBlock
                {
                    Text = "×",
                    FontSize = 14,
                    Foreground = Theme.TextSecondary,
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                del.MouseLeftButtonUp += (s, e) =>
                {
                    _cfg.Todos.Remove(item);
                    ConfigManager.Save(_cfg);
                    RenderCalendar();
                    RenderAgenda();
                };
                DockPanel.SetDock(del, Dock.Right);
                row.Children.Add(del);

                var cb = new CheckBox { IsChecked = item.Done, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
                var lbl = UiHelpers.CreateText(item.Text, 12, item.Done ? Theme.TextSecondary : Theme.TextPrimary);
                lbl.TextWrapping = TextWrapping.Wrap;
                if (item.Done) lbl.TextDecorations = TextDecorations.Strikethrough;

                cb.Checked += (s, e) => { item.Done = true; ConfigManager.Save(_cfg); RenderCalendar(); RenderAgenda(); };
                cb.Unchecked += (s, e) => { item.Done = false; ConfigManager.Save(_cfg); RenderCalendar(); RenderAgenda(); };

                DockPanel.SetDock(cb, Dock.Left);
                row.Children.Add(cb);
                row.Children.Add(lbl);

                _agendaPanel.Children.Add(new Border
                {
                    Background = Theme.PillBg,
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 0, 0, 5),
                    Child = row
                });
            }
        }
    }

    // 3. System Monitor & Top RAM Apps Flyout
    public class SystemStatsFlyout : GlassFlyoutBase
    {
        private static readonly HashSet<string> ProtectedProcs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "svchost", "dwm", "csrss", "wininit", "lsass", "services", "smss", "winlogon", "sihost", "ctfmon", "taskhostw", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost"
        };

        public SystemStatsFlyout(AuraTheme theme, SystemMonitor monitor, AppConfig cfg = null, Action onOpenJunkCleaner = null) : base(theme, 344, 520)
        {
            var stack = new StackPanel();

            var topDock = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var st = cfg != null ? TimeSpan.FromSeconds(cfg.ScreenTimeSeconds) : monitor.SessionDuration;
            var screenTime = UiHelpers.CreateText(string.Format("Hari ini: {0}j {1}m", (int)st.TotalHours, st.Minutes), 11.5, theme.Accent, FontWeights.SemiBold);
            DockPanel.SetDock(screenTime, Dock.Right);
            topDock.Children.Add(screenTime);
            topDock.Children.Add(UiHelpers.CreateText("Monitor Sistem & RAM", 13.5, theme.TextPrimary, FontWeights.SemiBold));
            stack.Children.Add(topDock);

            stack.Children.Add(CreateMetricBar(
                monitor.HasTempSensor ? string.Format("CPU ({0:0.0}°C)", monitor.CpuTempC) : "CPU",
                string.Format("{0:0}%", monitor.CpuPercent),
                monitor.CpuPercent,
                monitor.HasTempSensor && monitor.CpuTempC >= 80.0 ? AuraTheme.BrushFromHex("#F87171") : theme.Accent));

            if (monitor.HasGpuSensor)
            {
                stack.Children.Add(CreateMetricBar(
                    "GPU (" + (string.IsNullOrEmpty(monitor.GpuModelName) ? "Grafis" : monitor.GpuModelName) + ")",
                    string.Format("{0:0}%", monitor.GpuPercent),
                    monitor.GpuPercent,
                    AuraTheme.BrushFromHex("#38BDF8")));
            }

            Brush ramColor = monitor.RamPercent >= 88 ? AuraTheme.BrushFromHex("#F87171")
                           : monitor.RamPercent >= 75 ? AuraTheme.BrushFromHex("#FBBF24")
                           : AuraTheme.BrushFromHex("#22C55E");
            stack.Children.Add(CreateMetricBar("RAM Terpakai",
                string.Format("{0:0.0} / {1:0.0} GB ({2:0}%)", monitor.RamUsedGB, monitor.RamTotalGB, monitor.RamPercent),
                monitor.RamPercent, ramColor));

            // Battery & Thermal Sensor quick pill
            var hwInfoDock = new DockPanel();
            string tempBadge = monitor.HasTempSensor ? string.Format("Suhu {0:0.0}°C", monitor.CpuTempC) : "Suhu: N/A";
            var tempTb = UiHelpers.CreateText(tempBadge, 11, monitor.HasTempSensor ? AuraTheme.BrushFromHex("#FBBF24") : theme.TextSecondary, FontWeights.SemiBold);
            DockPanel.SetDock(tempTb, Dock.Right);
            hwInfoDock.Children.Add(tempTb);
            string batLabel = monitor.HasBattery
                ? string.Format("Baterai {0}% · {1}", monitor.BatteryPercent, monitor.BatteryRemainingText ?? "")
                : "Daya AC (Desktop)";
            var batTb = UiHelpers.CreateText(batLabel, 11, theme.TextSecondary);
            batTb.TextTrimming = TextTrimming.CharacterEllipsis;
            hwInfoDock.Children.Add(batTb);
            stack.Children.Add(new Border
            {
                Background = theme.PillBg,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Child = hwInfoDock
            });

            // Live Network Download / Upload Speed card
            var netDock = new DockPanel();
            var upTxt = UiHelpers.CreateText("↑ " + SystemMonitor.FormatSpeed(monitor.UploadKBps), 11.5, AuraTheme.BrushFromHex("#60A5FA"), FontWeights.SemiBold);
            DockPanel.SetDock(upTxt, Dock.Right);
            netDock.Children.Add(upTxt);
            var dlTxt = UiHelpers.CreateText("↓ " + SystemMonitor.FormatSpeed(monitor.DownloadKBps), 11.5, AuraTheme.BrushFromHex("#34D399"), FontWeights.SemiBold);
            dlTxt.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(dlTxt, Dock.Right);
            netDock.Children.Add(dlTxt);
            netDock.Children.Add(UiHelpers.CreateText("Internet Live", 11.5, theme.TextSecondary));
            stack.Children.Add(new Border
            {
                Background = theme.PillBg,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 6, 9, 6),
                Margin = new Thickness(0, 2, 0, 6),
                Child = netDock
            });

            var subTitle = UiHelpers.CreateText("Aplikasi Pemakai RAM Terbesar", 11.5, theme.TextSecondary, FontWeights.SemiBold);
            subTitle.Margin = new Thickness(0, 8, 0, 6);
            stack.Children.Add(subTitle);

            var listPanel = new StackPanel();
            PopulateTopProcs(listPanel);
            stack.Children.Add(listPanel);

            var footer = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            footer.ColumnDefinitions.Add(new ColumnDefinition());

            Button optBtn = null;
            optBtn = CreateActionButton("Optimalkan RAM", () =>
            {
                optBtn.Content = "Proses...";
                System.Threading.Tasks.Task.Run(() =>
                {
                    int freed = NativeMethods.OptimizeSystemRamMB();
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        monitor.UpdateMetrics();
                        PopulateTopProcs(listPanel);
                        optBtn.Content = freed > 0 ? ("✓ -" + freed + " MB") : "✓ Optimal";
                    }));
                });
            });
            var tmBtn = CreateActionButton("Task Manager", () =>
            {
                try { Process.Start("taskmgr.exe"); } catch { }
                Close();
            }, true);
            Grid.SetColumn(optBtn, 0);
            Grid.SetColumn(tmBtn, 2);
            footer.Children.Add(optBtn);
            footer.Children.Add(tmBtn);
            stack.Children.Add(footer);

            if (onOpenJunkCleaner != null)
            {
                var junkBtn = CreateActionButton("Bersihkan Sampah (%TEMP%, Prefetch...)", () =>
                {
                    Close();
                    onOpenJunkCleaner();
                });
                junkBtn.Margin = new Thickness(0, 7, 0, 0);
                stack.Children.Add(junkBtn);
            }

            RootBorder.Child = stack;
        }

        private void PopulateTopProcs(StackPanel panel)
        {
            panel.Children.Clear();
            var procs = SystemMonitor.GetTopRamProcesses(6);
            foreach (var p in procs)
            {
                var row = new DockPanel();
                bool isProtected = ProtectedProcs.Contains(p.Name);

                if (!isProtected)
                {
                    var procNameCopy = p.Name;
                    var closeBtn = new TextBlock
                    {
                        Text = "Tutup",
                        FontSize = 11,
                        Foreground = AuraTheme.BrushFromHex("#FCA5A5"),
                        Cursor = Cursors.Hand,
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    closeBtn.MouseLeftButtonUp += (s, e) =>
                    {
                        try
                        {
                            foreach (var pr in Process.GetProcessesByName(procNameCopy))
                            {
                                using (pr)
                                {
                                    try { pr.CloseMainWindow(); } catch { }
                                }
                            }
                        }
                        catch { }
                        var refTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
                        refTimer.Tick += (ts, te) => { refTimer.Stop(); PopulateTopProcs(panel); };
                        refTimer.Start();
                    };
                    DockPanel.SetDock(closeBtn, Dock.Right);
                    row.Children.Add(closeBtn);
                }

                var memTxt = UiHelpers.CreateText(string.Format("{0:0} MB", p.RamMB), 11.5, Theme.TextSecondary);
                DockPanel.SetDock(memTxt, Dock.Right);
                row.Children.Add(memTxt);

                var nameTxt = UiHelpers.CreateText(p.Name, 12, Theme.TextPrimary);
                nameTxt.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(nameTxt);

                panel.Children.Add(new Border
                {
                    Background = Theme.PillBg,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(9, 5, 9, 5),
                    Margin = new Thickness(0, 2, 0, 2),
                    Child = row
                });
            }
        }

        private UIElement CreateMetricBar(string label, string value, double pct, Brush fill)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var valTb = UiHelpers.CreateText(value, 11.5, Theme.TextPrimary, FontWeights.SemiBold);
            DockPanel.SetDock(valTb, Dock.Right);
            top.Children.Add(valTb);
            top.Children.Add(UiHelpers.CreateText(label, 11.5, Theme.TextSecondary));
            sp.Children.Add(top);

            var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = Theme.PillBg, ClipToBounds = true };
            double clamped = Math.Max(2, Math.Min(100, pct));
            track.Child = new Border
            {
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = fill,
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = (clamped / 100.0) * 314.0
            };
            sp.Children.Add(track);
            return sp;
        }
    }

    // 4. Settings & Customization Flyout — sticky header/footer, smooth-scrolling body, live (non-closing) theme & accent sync!
    public class SettingsFlyout : GlassFlyoutBase
    {
        private readonly AppConfig _cfg;
        private readonly Action _onApplySettings;
        private readonly Action _onLiveStyleOnly;
        private readonly Action _onExit;
        private readonly Action _onCheckDayNight;
        private readonly Action _onExitForUpdate;
        private readonly Action _onUpdateStatusChanged;
        private readonly Action _onResetHud;
        private readonly List<Tuple<string, Border>> _swatches = new List<Tuple<string, Border>>();
        private readonly Dictionary<string, Button> _themeButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _fitButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _barMonitorButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _hudMonitorButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Button> _hudPresetButtons = new Dictionary<string, Button>();
        private readonly List<Tuple<string, Border>> _studioCards = new List<Tuple<string, Border>>();
        private readonly List<TextBlock> _sectionHeaders = new List<TextBlock>();
        private readonly Border[] _tabButtons = new Border[4];
        private readonly TextBlock[] _tabIcons = new TextBlock[4];
        private readonly TextBlock[] _tabLabels = new TextBlock[4];
        private readonly StackPanel[] _tabPanels = new StackPanel[4];
        private int _activeTab = 0;
        private Button _topBtn, _botBtn;
        private Button _hudClearBtn, _hudBalBtn, _hudSolidBtn;
        private Slider _hudOpSlider;
        private TextBlock _hudOpValTb;
        private bool _syncingHudSlider;
        private SmoothScrollViewer _scroller;
        private bool _builtIsDark;

        public SettingsFlyout(AuraTheme theme, AppConfig cfg, Action onApplySettings, Action onLiveStyleOnly, Action onExit, Action onCheckDayNight = null, Action onExitForUpdate = null, Action onUpdateStatusChanged = null, Action onResetHud = null) : base(theme, 344, 640)
        {
            _cfg = cfg;
            _onApplySettings = onApplySettings;
            _onLiveStyleOnly = onLiveStyleOnly;
            _onExit = onExit;
            _onCheckDayNight = onCheckDayNight;
            _onExitForUpdate = onExitForUpdate;
            _onUpdateStatusChanged = onUpdateStatusChanged;
            _onResetHud = onResetHud;
            Closed += (s, e) => ConfigManager.Save(cfg); // never lose a slider change

            BuildContent(0);
        }

        private void BuildContent(double restoreScrollOffset)
        {
            var theme = Theme;
            var cfg = _cfg;
            var onApplySettings = _onApplySettings;
            var onLiveStyleOnly = _onLiveStyleOnly;
            var onExit = _onExit;

            _builtIsDark = theme.IsDark;
            _swatches.Clear();
            _themeButtons.Clear();
            _fitButtons.Clear();
            _barMonitorButtons.Clear();
            _hudMonitorButtons.Clear();
            _hudPresetButtons.Clear();
            _studioCards.Clear();
            _sectionHeaders.Clear();

            var sbStyle = UiStyles.ScrollBarStyle(theme.IsDark);
            if (sbStyle != null) RootBorder.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = sbStyle;
            var slStyle = UiStyles.SliderStyle(theme.IsDark, theme.AccentColor);
            if (slStyle != null) RootBorder.Resources[typeof(Slider)] = slStyle;

            var outer = new StackPanel();

            // ---- Sticky header ----
            var header = new DockPanel { Margin = new Thickness(2, 0, 2, 8) };
            var closeBtn = UiHelpers.CreateIconButton(theme, "\uE711", 11, "Tutup (Esc)", () => Close());
            DockPanel.SetDock(closeBtn, Dock.Right);
            header.Children.Add(closeBtn);
            var titles = new StackPanel();
            titles.Children.Add(UiHelpers.CreateText("Pengaturan ZarkaShell", 14.5, theme.TextPrimary, FontWeights.Bold));
            titles.Children.Add(UiHelpers.CreateText("by Zarka Studio · Perubahan langsung aktif", 10.5, theme.TextSecondary));
            header.Children.Add(titles);
            outer.Children.Add(header);

            // ---- 4-Tab Categorized Navigation Bar (clean, easy-to-scan settings!) ----
            var tabStrip = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            string[] tabNames = { "Tampilan", "Tata Letak", "Otomatis", "Sistem" };
            string[] tabGlyphs = { "\uE790", "\uE7F4", "\uE945", "\uE713" };
            for (int ti = 0; ti < 4; ti++)
            {
                if (ti > 0) tabStrip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                tabStrip.ColumnDefinitions.Add(new ColumnDefinition());
                int tabIdx = ti;
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var ic = UiHelpers.CreateGlyph(tabGlyphs[ti], 10.5, theme.TextSecondary);
                ic.Margin = new Thickness(0, 0, 4, 0);
                var lb = UiHelpers.CreateText(tabNames[ti], 10.5, theme.TextSecondary, FontWeights.SemiBold);
                row.Children.Add(ic);
                row.Children.Add(lb);
                var pill = new Border
                {
                    Background = theme.PillBg,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(4, 6, 4, 6),
                    Cursor = Cursors.Hand,
                    Child = row
                };
                pill.MouseLeftButtonUp += (s, e) => SelectSettingsTab(tabIdx);
                _tabButtons[ti] = pill;
                _tabIcons[ti] = ic;
                _tabLabels[ti] = lb;
                Grid.SetColumn(pill, ti * 2);
                tabStrip.Children.Add(pill);
            }
            outer.Children.Add(tabStrip);
            outer.Children.Add(new Border { Height = 1, Background = theme.Separator, Margin = new Thickness(0, 0, 0, 2) });

            // ---- Tabbed Scrollable Body ----
            var bodyHost = new Grid { Margin = new Thickness(0, 0, 6, 8) };
            for (int ti = 0; ti < 4; ti++)
            {
                _tabPanels[ti] = new StackPanel { Visibility = (ti == _activeTab) ? Visibility.Visible : Visibility.Collapsed };
                bodyHost.Children.Add(_tabPanels[ti]);
            }

            var tabAppearance = _tabPanels[0];
            var tabLayout = _tabPanels[1];
            var tabAuto = _tabPanels[2];
            var tabSystem = _tabPanels[3];

            // =========================================================================
            // TAB 0: TAMPILAN (Tema, Wallpaper, Transparansi, Ukuran)
            // =========================================================================
            var stack = tabAppearance;
            stack.Children.Add(SectionHeader("Studio Tema & Wallpaper (1-Klik)"));
            stack.Children.Add(BuildStudioPresetGrid(WallpaperStudio.Presets, false));

            stack.Children.Add(FieldLabel("Koleksi Gambar Pemandangan (HUD Bening)"));
            stack.Children.Add(BuildStudioPresetGrid(WallpaperStudio.ArtworkPresets, true));

            var customWallBtn = CreateActionButton("Pilih Gambar Wallpaper Sendiri…", () =>
            {
                SuspendAutoClose = true;
                try
                {
                    var dlg = new OpenFileDialog
                    {
                        Title = "Pilih Gambar Wallpaper (Semua Virtual Desktop & Lock Screen)",
                        Filter = "Gambar (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        WallpaperStudio.ApplyWallpaperEverywhere(dlg.FileName, cfg.WallpaperFitMode);
                        LiquidGlassRenderer.ReleaseWallpaperCache();
                        double dpiX = 1.0, dpiY = 1.0;
                        var pSrc = PresentationSource.FromVisual(this);
                        if (pSrc != null && pSrc.CompositionTarget != null)
                        {
                            dpiX = pSrc.CompositionTarget.TransformToDevice.M11;
                            dpiY = pSrc.CompositionTarget.TransformToDevice.M22;
                        }
                        var surf = LiquidGlassRenderer.AnalyzeRegion(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight, dpiX, dpiY);
                        cfg.Theme = surf.IsLightRegion ? "LightGlass" : "DarkGlass";
                        cfg.HudOpacityPercent = surf.IsLightRegion ? 28 : 24;
                        cfg.AutoSyncWallpaperAccent = true;
                        cfg.AutoDayNightTheme = false;
                        var wc = LiquidGlassRenderer.ExtractWallpaperAccent(dpiX, dpiY);
                        cfg.AccentName = "Auto";
                        cfg.AccentHex = string.Format("#{0:X2}{1:X2}{2:X2}", wc.R, wc.G, wc.B);
                        ConfigManager.Save(cfg);
                        onApplySettings();
                        RefreshSelection();
                    }
                }
                finally
                {
                    SuspendAutoClose = false;
                    Activate();
                }
            });
            customWallBtn.ToolTip = "Pasang foto sendiri — otomatis menyesuaikan kartu HUD jadi bening agar gambarnya terlihat jelas!";
            customWallBtn.Margin = new Thickness(0, 0, 0, 8);
            stack.Children.Add(customWallBtn);

            stack.Children.Add(FieldLabel("Penyesuaian Layar Wallpaper"));

            var fitRow = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            string[] fitKeys = new string[] { "Fill", "Fit", "Stretch", "Center" };
            string[] fitLabels = new string[] { "Penuh", "Pas Utuh", "Rentang", "Tengah" };
            for (int fi = 0; fi < fitKeys.Length; fi++)
            {
                if (fi > 0) fitRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                fitRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                string fitKey = fitKeys[fi];
                string fitText = fitLabels[fi];
                var fitBtn = CreateActionButton(fitText, () =>
                {
                    cfg.WallpaperFitMode = ConfigManager.NormalizeWallpaperFitMode(fitKey);
                    ConfigManager.Save(cfg);
                    string curWall = NativeMethods.GetWallpaperPath();
                    if (!string.IsNullOrEmpty(curWall) && System.IO.File.Exists(curWall))
                        WallpaperStudio.ApplyWallpaperEverywhere(curWall, cfg.WallpaperFitMode);
                    LiquidGlassRenderer.ReleaseWallpaperCache();
                    onApplySettings();
                    RefreshSelection();
                }, false);
                fitBtn.ToolTip = "Mode tampilan wallpaper: " + fitText + " (" + fitKey + ")";
                Grid.SetColumn(fitBtn, fi * 2);
                fitRow.Children.Add(fitBtn);
                _fitButtons[fitKey] = fitBtn;
            }
            stack.Children.Add(fitRow);

            // Move Auto Day/Night into Tab 2 (Otomatis) below; keep Appearance tab focused on Visual Style!
            tabAuto.Children.Add(SectionHeader("Otomatisasi Kondisi Cerdas"));
            tabAuto.Children.Add(CreateSwitchRow("\uE706", "Auto Tema Siang / Malam (06:00 & 18:00)", cfg.AutoDayNightTheme, v =>
            {
                cfg.AutoDayNightTheme = v;
                ConfigManager.Save(cfg);
                if (v && _onCheckDayNight != null) _onCheckDayNight();
                else onApplySettings();
                RefreshSelection();
            }));
            tabAuto.Children.Add(CreateSwitchRow("\uEBA7", "Mode Hemat Baterai Otomatis", cfg.AutoBatterySaver, v =>
            {
                cfg.AutoBatterySaver = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            tabAuto.Children.Add(SliderBlock("Batas Aktif Hemat Baterai", 10, 50, cfg.BatterySaverThreshold, "%",
                v => { cfg.BatterySaverThreshold = v; },
                () => ConfigManager.Save(cfg), "Turunkan efek GPU & kecerahan saat baterai di bawah batas ini"));
            tabAuto.Children.Add(CreateSwitchRow("\uE7FC", "Mode Gaming Otomatis (Fullscreen)", cfg.AutoGamingMode, v =>
            {
                cfg.AutoGamingMode = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            tabAuto.Children.Add(CreateSwitchRow("\uE823", "Jadwal Kerja (Senin–Jumat, buka Planner)", cfg.WorkScheduleEnabled, v =>
            {
                cfg.WorkScheduleEnabled = v; ConfigManager.Save(cfg); onApplySettings();
            }));

            var workHoursGrid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            workHoursGrid.ColumnDefinitions.Add(new ColumnDefinition());
            workHoursGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            workHoursGrid.ColumnDefinitions.Add(new ColumnDefinition());
            Button wStartBtn = null, wEndBtn = null;
            wStartBtn = CreateActionButton(string.Format("Mulai: {0:00}:00", cfg.WorkStartHour), () =>
            {
                cfg.WorkStartHour = (cfg.WorkStartHour + 1) % 24;
                wStartBtn.Content = string.Format("Mulai: {0:00}:00", cfg.WorkStartHour);
                ConfigManager.Save(cfg);
                onApplySettings();
            }, false);
            wEndBtn = CreateActionButton(string.Format("Selesai: {0:00}:00", cfg.WorkEndHour), () =>
            {
                cfg.WorkEndHour = (cfg.WorkEndHour + 1) % 24;
                wEndBtn.Content = string.Format("Selesai: {0:00}:00", cfg.WorkEndHour);
                ConfigManager.Save(cfg);
                onApplySettings();
            }, false);
            wStartBtn.ToolTip = "Klik untuk menggeser jam mulai kerja";
            wEndBtn.ToolTip = "Klik untuk menggeser jam selesai kerja";
            Grid.SetColumn(wStartBtn, 0); Grid.SetColumn(wEndBtn, 2);
            workHoursGrid.Children.Add(wStartBtn); workHoursGrid.Children.Add(wEndBtn);
            tabAuto.Children.Add(workHoursGrid);

            tabAuto.Children.Add(CreateSwitchRow("\uE708", "Pengingat Jadwal Sholat (Kemenag RI)", cfg.ShowPrayerTimes, v =>
            {
                cfg.ShowPrayerTimes = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            tabAuto.Children.Add(CreateSwitchRow("\uE7E8", "Jalankan Otomatis saat Windows Nyala", SystemMonitor.IsAutoStartEnabled(), v =>
            {
                SystemMonitor.SetAutoStart(v);
            }));

            stack.Children.Add(FieldLabel("Warna Aksen"));
            var swatchPanel = new WrapPanel { Margin = new Thickness(0, 2, 0, 12) };
            string[,] accents = {
                { "Blue", "#3B82F6" }, { "Pink", "#EC4899" }, { "Purple", "#A855F7" },
                { "Cyan", "#06B6D4" }, { "Green", "#22C55E" }, { "Orange", "#F97316" }, { "Rose", "#F43F5E" }
            };
            for (int i = 0; i < accents.GetLength(0); i++)
            {
                string aName = accents[i, 0];
                string aHex = accents[i, 1];
                var dot = new Border
                {
                    Width = 26,
                    Height = 26,
                    CornerRadius = new CornerRadius(13),
                    Background = AuraTheme.BrushFromHex(aHex),
                    BorderThickness = new Thickness(2),
                    Margin = new Thickness(0, 0, 9, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = aName
                };
                dot.MouseEnter += (s, e) => dot.Opacity = 0.85;
                dot.MouseLeave += (s, e) => dot.Opacity = 1.0;
                dot.MouseLeftButtonUp += (s, e) =>
                {
                    cfg.AutoSyncWallpaperAccent = false;
                    cfg.AccentName = aName;
                    cfg.AccentHex = aHex;
                    ConfigManager.Save(cfg);
                    onApplySettings();
                    RefreshSelection();
                };
                _swatches.Add(Tuple.Create(aHex, dot));
                swatchPanel.Children.Add(dot);
            }
            stack.Children.Add(swatchPanel);

            stack.Children.Add(FieldLabel("Gaya Tema (Kaca & Non-Kaca)"));
            var themeGrid = new Grid { Margin = new Thickness(0, 4, 0, 12) };
            themeGrid.ColumnDefinitions.Add(new ColumnDefinition());
            themeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            themeGrid.ColumnDefinitions.Add(new ColumnDefinition());
            string[,] themes = {
                { "DarkGlass", "Dark Glass" },
                { "LiquidClear", "Liquid Clear" },
                { "LightGlass", "Light Glass" },
                { "OledPitch", "OLED Pitch" },
                { "WarmPaper", "Warm Paper" },
                { "CatppuccinMocha", "Catppuccin" },
                { "NordFrost", "Nord Frost" },
                { "CyberNeon", "Cyber Neon" }
            };
            int themeRows = (themes.GetLength(0) + 1) / 2;
            for (int r = 0; r < themeRows; r++)
            {
                if (r > 0) themeGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
                themeGrid.RowDefinitions.Add(new RowDefinition());
            }
            for (int i = 0; i < themes.GetLength(0); i++)
            {
                string id = themes[i, 0];
                var btn = CreateActionButton(themes[i, 1], () =>
                {
                    cfg.Theme = id;
                    cfg.AutoDayNightTheme = false;
                    ConfigManager.Save(cfg);
                    onApplySettings();
                    RefreshSelection();
                }, false);
                _themeButtons[id] = btn;
                Grid.SetRow(btn, (i / 2) * 2);
                Grid.SetColumn(btn, (i % 2) * 2);
                themeGrid.Children.Add(btn);
            }
            stack.Children.Add(themeGrid);

            stack.Children.Add(CreateSwitchRow("\uE790", "Sinkron Aksen Otomatis dari Wallpaper", cfg.AutoSyncWallpaperAccent, v =>
            {
                cfg.AutoSyncWallpaperAccent = v;
                if (v)
                {
                    double dpiX = 1.0, dpiY = 1.0;
                    var pSrc = PresentationSource.FromVisual(this);
                    if (pSrc != null && pSrc.CompositionTarget != null)
                    {
                        dpiX = pSrc.CompositionTarget.TransformToDevice.M11;
                        dpiY = pSrc.CompositionTarget.TransformToDevice.M22;
                    }
                    var c = LiquidGlassRenderer.ExtractWallpaperAccent(dpiX, dpiY);
                    cfg.AccentName = "Auto";
                    cfg.AccentHex = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                }
                ConfigManager.Save(cfg);
                onApplySettings();
                RefreshSelection();
            }));
            stack.Children.Add(CreateSwitchRow("\uE706", "Efek Kaca Liquid Refraction (Monolith)", cfg.EnableLiquidRefraction, v =>
            {
                cfg.EnableLiquidRefraction = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE8A7", "Live Preview Jendela 60 FPS saat Hover", cfg.EnableLivePreviews, v =>
            {
                cfg.EnableLivePreviews = v; ConfigManager.Save(cfg); onApplySettings();
            }));

            stack.Children.Add(SliderBlock("Opasitas Kaca", 10, 95, cfg.OpacityPercent, "%",
                v => { cfg.OpacityPercent = v; if (onLiveStyleOnly != null) onLiveStyleOnly(); },
                () => ConfigManager.Save(cfg), "Makin kecil makin bening"));
            stack.Children.Add(SliderBlock("Corner Radius", 0, 100, cfg.CornerRadiusPercent, "%",
                v => { cfg.CornerRadiusPercent = v; if (onLiveStyleOnly != null) onLiveStyleOnly(); },
                () => ConfigManager.Save(cfg), null));
            stack.Children.Add(SliderBlock("Ukuran Dock", 75, 110, cfg.DockSizePercent, "%",
                v => { cfg.DockSizePercent = v; },
                () => { ConfigManager.Save(cfg); onApplySettings(); }, null));

            // =========================================================================
            // TAB 1: TATA LETAK (Posisi Bar, Multi-Monitor, Smart Desktop, Widget Bar)
            // =========================================================================
            stack = tabLayout;
            stack.Children.Add(SectionHeader("Posisi Floating Bar"));
            var posGrid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            posGrid.ColumnDefinitions.Add(new ColumnDefinition());
            posGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            posGrid.ColumnDefinitions.Add(new ColumnDefinition());
            _topBtn = CreateActionButton("Atas", () =>
            {
                cfg.Position = "Top";
                ConfigManager.Save(cfg);
                Close();
                onApplySettings();
            }, cfg.Position == "Top");
            _botBtn = CreateActionButton("Bawah", () =>
            {
                cfg.Position = "Bottom";
                ConfigManager.Save(cfg);
                Close();
                onApplySettings();
            }, cfg.Position == "Bottom");
            Grid.SetColumn(_topBtn, 0);
            Grid.SetColumn(_botBtn, 2);
            posGrid.Children.Add(_topBtn);
            posGrid.Children.Add(_botBtn);
            stack.Children.Add(posGrid);

            tabSystem.Children.Add(SectionHeader("Perilaku Taskbar & Desktop"));
            tabSystem.Children.Add(CreateSwitchRow("\uE737", "Sembunyikan Taskbar Bawaan", cfg.HideNativeTaskbar, v =>
            {
                cfg.HideNativeTaskbar = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            tabSystem.Children.Add(CreateSwitchRow("\uE740", "Auto-Hide saat Fullscreen", cfg.AutoHideFullscreen, v =>
            {
                cfg.AutoHideFullscreen = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            tabSystem.Children.Add(CreateSwitchRow("\uE75B", "Smart Dodge (Sembunyi saat Tertutup Jendela)", cfg.SmartDodgeBar, v =>
            {
                cfg.SmartDodgeBar = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            tabSystem.Children.Add(CreateSwitchRow("\uED1A", "Sembunyikan Ikon Desktop Bawaan", !NativeMethods.AreDesktopIconsVisible(), v =>
            {
                NativeMethods.SetDesktopIconsVisible(!v);
            }));

            // --- MULTI-MONITOR & TATA LETAK ---
            var allScreens = MonitorManager.GetAllScreens();
            stack.Children.Add(SectionHeader("Multi-Monitor (" + allScreens.Count + " Layar Terdeteksi)"));
            stack.Children.Add(FieldLabel("Monitor Taskbar"));
            var barMonGrid = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            barMonGrid.ColumnDefinitions.Add(new ColumnDefinition());
            barMonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            barMonGrid.ColumnDefinitions.Add(new ColumnDefinition());
            barMonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            barMonGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Action<string> setBarMode = mode =>
            {
                cfg.BarMonitorMode = ConfigManager.NormalizeBarMonitorMode(mode);
                ConfigManager.Save(cfg);
                onApplySettings();
                RefreshSelection();
            };
            var bAll = CreateActionButton("Semua", () => setBarMode("All"), false);
            bAll.ToolTip = "Tampilkan Floating Bar di setiap monitor yang terhubung";
            var bPri = CreateActionButton("Utama", () => setBarMode("Primary"), false);
            bPri.ToolTip = "Tampilkan Floating Bar hanya di monitor utama";
            var bCur = CreateActionButton("Ikuti Kursor", () => setBarMode("FollowCursor"), false);
            bCur.ToolTip = "Bar otomatis berpindah mengikuti monitor tempat kursor berada";
            Grid.SetColumn(bAll, 0); Grid.SetColumn(bPri, 2); Grid.SetColumn(bCur, 4);
            barMonGrid.Children.Add(bAll); barMonGrid.Children.Add(bPri); barMonGrid.Children.Add(bCur);
            _barMonitorButtons["All"] = bAll;
            _barMonitorButtons["Primary"] = bPri;
            _barMonitorButtons["FollowCursor"] = bCur;
            stack.Children.Add(barMonGrid);

            if (allScreens.Count > 1)
            {
                var specBarGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                for (int si = 0; si < allScreens.Count; si++)
                {
                    if (si > 0) specBarGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                    specBarGrid.ColumnDefinitions.Add(new ColumnDefinition());
                    var sc = allScreens[si];
                    string key = "Monitor:" + sc.DeviceName;
                    var btn = CreateActionButton("Layar " + sc.Index + (sc.IsPrimary ? "*" : ""), () => setBarMode(key), false);
                    btn.ToolTip = sc.DisplayLabel;
                    Grid.SetColumn(btn, si * 2);
                    specBarGrid.Children.Add(btn);
                    _barMonitorButtons[key] = btn;
                }
                stack.Children.Add(specBarGrid);
                stack.Children.Add(CreateSwitchRow("\uE7F4", "Filter Jendela per Monitor", cfg.PerMonitorWindowFilter, v =>
                {
                    cfg.PerMonitorWindowFilter = v;
                    ConfigManager.Save(cfg);
                    onApplySettings();
                }));
            }

            stack.Children.Add(FieldLabel("Monitor Wallpaper HUD"));
            var hudMonGrid = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            hudMonGrid.ColumnDefinitions.Add(new ColumnDefinition());
            hudMonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            hudMonGrid.ColumnDefinitions.Add(new ColumnDefinition());
            Action<string> setHudTarget = tgt =>
            {
                cfg.HudMonitorTarget = ConfigManager.NormalizeHudMonitorTarget(tgt);
                ConfigManager.Save(cfg);
                onApplySettings();
                RefreshSelection();
            };
            var hPri = CreateActionButton("Monitor Utama", () => setHudTarget("Primary"), false);
            var hFol = CreateActionButton("Ikuti Taskbar", () => setHudTarget("FollowBar"), false);
            Grid.SetColumn(hPri, 0); Grid.SetColumn(hFol, 2);
            hudMonGrid.Children.Add(hPri); hudMonGrid.Children.Add(hFol);
            _hudMonitorButtons["Primary"] = hPri;
            _hudMonitorButtons["FollowBar"] = hFol;
            stack.Children.Add(hudMonGrid);

            if (allScreens.Count > 1)
            {
                var specHudGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                for (int si = 0; si < allScreens.Count; si++)
                {
                    if (si > 0) specHudGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                    specHudGrid.ColumnDefinitions.Add(new ColumnDefinition());
                    var sc = allScreens[si];
                    string key = "Monitor:" + sc.DeviceName;
                    var btn = CreateActionButton("HUD Layar " + sc.Index, () => setHudTarget(key), false);
                    btn.ToolTip = sc.DisplayLabel;
                    Grid.SetColumn(btn, si * 2);
                    specHudGrid.Children.Add(btn);
                    _hudMonitorButtons[key] = btn;
                }
                stack.Children.Add(specHudGrid);
            }

            var resetHudBtn = CreateActionButton("Reset Posisi & Skala HUD ke Tengah Layar", () =>
            {
                if (_onResetHud != null) _onResetHud();
                else onApplySettings();
            }, false);
            resetHudBtn.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(resetHudBtn);

            // --- SMART DESKTOP (DASHBOARD KUSTOMISASI) ---
            stack.Children.Add(SectionHeader("Smart Desktop (Wallpaper HUD)"));
            stack.Children.Add(CreateSwitchRow("\uE7F4", "Tampilkan HUD Menyatu di Wallpaper", cfg.ShowDesktopWidget, v =>
            {
                cfg.ShowDesktopWidget = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(FieldLabel("Preset Tata Letak Dashboard"));
            var presetGrid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            string[] pKeys = { "Standard", "Minimal", "Work", "System" };
            string[] pLbls = { "Lengkap", "Minimalis", "Kerja", "Monitor" };
            for (int pi = 0; pi < pKeys.Length; pi++)
            {
                if (pi > 0) presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
                presetGrid.ColumnDefinitions.Add(new ColumnDefinition());
                string pk = pKeys[pi];
                var pBtn = CreateActionButton(pLbls[pi], () =>
                {
                    DesktopWidgetWindow.ApplyHudPresetToConfig(cfg, pk);
                    ConfigManager.Save(cfg);
                    onApplySettings();
                    RefreshSelection();
                }, false);
                Grid.SetColumn(pBtn, pi * 2);
                presetGrid.Children.Add(pBtn);
                _hudPresetButtons[pk] = pBtn;
            }
            stack.Children.Add(presetGrid);

            stack.Children.Add(CreateSwitchRow("\uE8FD", "Tampilkan Rak Shortcuts Desktop", cfg.ShowHudShortcutsShelf, v =>
            {
                cfg.ShowHudShortcutsShelf = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE71D", "Tampilkan Control Deck (Sisi Kanan)", cfg.ShowHudDeckRail, v =>
            {
                cfg.ShowHudDeckRail = v; ConfigManager.Save(cfg); onApplySettings();
            }));

            // Transparansi HUD tetap berada di tab Tampilan agar bersebelahan dengan tema & wallpaper
            tabAppearance.Children.Add(SectionHeader("Transparansi Kartu HUD"));
            tabAppearance.Children.Add(FieldLabel("Kejelasan Gambar di Balik HUD"));
            var hudClarityGrid = new Grid { Margin = new Thickness(0, 2, 0, 6) };
            hudClarityGrid.ColumnDefinitions.Add(new ColumnDefinition());
            hudClarityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            hudClarityGrid.ColumnDefinitions.Add(new ColumnDefinition());
            hudClarityGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            hudClarityGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Action<int> applyHudPreset = pct =>
            {
                cfg.HudOpacityPercent = pct;
                ConfigManager.Save(cfg);
                if (onLiveStyleOnly != null) onLiveStyleOnly();
                RefreshSelection();
            };
            _hudClearBtn = CreateActionButton("Bening", () => applyHudPreset(22), false);
            _hudClearBtn.ToolTip = "Pamer gambar wallpaper (22%) — ilustrasi / foto di belakang terlihat sangat jelas";
            _hudBalBtn = CreateActionButton("Seimbang", () => applyHudPreset(56), false);
            _hudBalBtn.ToolTip = "Keseimbangan ideal (56%) antara teks dan latar";
            _hudSolidBtn = CreateActionButton("Solid", () => applyHudPreset(90), false);
            _hudSolidBtn.ToolTip = "Kartu tegas (90%) untuk fokus baca maksimal";
            Grid.SetColumn(_hudClearBtn, 0);
            Grid.SetColumn(_hudBalBtn, 2);
            Grid.SetColumn(_hudSolidBtn, 4);
            hudClarityGrid.Children.Add(_hudClearBtn);
            hudClarityGrid.Children.Add(_hudBalBtn);
            hudClarityGrid.Children.Add(_hudSolidBtn);
            tabAppearance.Children.Add(hudClarityGrid);

            var hudOpTop = new DockPanel();
            _hudOpValTb = UiHelpers.CreateText(cfg.HudOpacityPercent + "%", 11.5, theme.TextPrimary, FontWeights.SemiBold);
            DockPanel.SetDock(_hudOpValTb, Dock.Right);
            hudOpTop.Children.Add(_hudOpValTb);
            hudOpTop.Children.Add(UiHelpers.CreateText("Transparansi Kartu HUD", 11.5, theme.TextSecondary, FontWeights.SemiBold));
            _hudOpSlider = new Slider
            {
                Minimum = 5,
                Maximum = 95,
                Value = cfg.HudOpacityPercent,
                SmallChange = 1,
                LargeChange = 5,
                Margin = new Thickness(0, 4, 0, 0)
            };
            _hudOpSlider.ValueChanged += (s, e) =>
            {
                if (_syncingHudSlider) return;
                int v = (int)Math.Round(e.NewValue);
                cfg.HudOpacityPercent = v;
                _hudOpValTb.Text = v + "%";
                if (onLiveStyleOnly != null) onLiveStyleOnly();
                UpdateHudClarityButtons();
            };
            _hudOpSlider.PreviewMouseLeftButtonUp += (s, e) => ConfigManager.Save(cfg);
            _hudOpSlider.PreviewKeyUp += (s, e) => ConfigManager.Save(cfg);
            var hudOpStack = new StackPanel();
            hudOpStack.Children.Add(hudOpTop);
            hudOpStack.Children.Add(_hudOpSlider);
            var hudOpHint = UiHelpers.CreateText("Makin kecil, gambar wallpaper di belakang makin jelas (atau klik ikon mata di HUD)", 10, theme.TextSecondary);
            hudOpHint.TextWrapping = TextWrapping.Wrap;
            hudOpHint.Margin = new Thickness(0, 2, 0, 0);
            hudOpStack.Children.Add(hudOpHint);
            tabAppearance.Children.Add(new Border
            {
                Background = theme.PillBg,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Child = hudOpStack
            });
            stack.Children.Add(CreateSwitchRow("\uE753", "Cuaca di Wallpaper", cfg.ShowHudWeather, v =>
            {
                cfg.ShowHudWeather = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE8D6", "Musik & Focus Timer di Wallpaper", cfg.ShowHudMedia, v =>
            {
                cfg.ShowHudMedia = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE9D9", "Statistik & Screen Time di Wallpaper", cfg.ShowHudStats, v =>
            {
                cfg.ShowHudStats = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE73A", "Agenda Harian di Wallpaper", cfg.ShowHudAgenda, v =>
            {
                cfg.ShowHudAgenda = v; ConfigManager.Save(cfg); onApplySettings();
            }));

            // --- WIDGET BAR (OPSIONAL) ---
            stack.Children.Add(SectionHeader("Widget Bar (Opsional)"));
            stack.Children.Add(CreateSwitchRow("\uE721", "Kolom Smart Search Lebar di Bar", cfg.ShowSearchPill, v =>
            {
                cfg.ShowSearchPill = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE7C4", "Ikon Task View (Win+Tab)", cfg.ShowTaskView, v =>
            {
                cfg.ShowTaskView = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE823", "Detik pada Jam Bar", cfg.ShowClockSeconds, v =>
            {
                cfg.ShowClockSeconds = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE767", "Slider Speakers di Bar", cfg.ShowSpeakers, v =>
            {
                cfg.ShowSpeakers = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE9D9", "CPU, RAM & Baterai di Bar", cfg.ShowStats, v =>
            {
                cfg.ShowStats = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE753", "Kartu Cuaca di Bar", cfg.ShowWeather, v =>
            {
                cfg.ShowWeather = v; ConfigManager.Save(cfg); onApplySettings();
            }));
            stack.Children.Add(CreateSwitchRow("\uE8D6", "Kartu Media & Timer di Bar", cfg.ShowMedia, v =>
            {
                cfg.ShowMedia = v; ConfigManager.Save(cfg); onApplySettings();
            }));

            // =========================================================================
            // TAB 3: SISTEM (Pembaruan Aplikasi & Cadangan / Pemulihan Config)
            // =========================================================================
            stack = tabSystem;
            stack.Children.Add(SectionHeader("Pembaruan Aplikasi"));
            var cachedUpd = AppUpdater.LatestResult;
            string initUpdText = (cachedUpd != null && cachedUpd.HasUpdate)
                ? ("✨ Tersedia v" + cachedUpd.LatestVersion + " (terpasang v" + AppUpdater.GetCurrentVersionString() + ")")
                : ("Versi terpasang: v" + AppUpdater.GetCurrentVersionString() + (AppUpdater.IsInstalledMode() ? " · Terinstal" : " · Portabel"));
            var updStatusTb = UiHelpers.CreateText(initUpdText, 11, (cachedUpd != null && cachedUpd.HasUpdate) ? theme.Accent : theme.TextSecondary, FontWeights.SemiBold);
            updStatusTb.TextWrapping = TextWrapping.Wrap;
            updStatusTb.Margin = new Thickness(2, 0, 2, 6);
            stack.Children.Add(updStatusTb);

            stack.Children.Add(CreateSwitchRow("\uE895", "Cek Pembaruan Otomatis (GitHub)", cfg.AutoCheckUpdates, v =>
            {
                cfg.AutoCheckUpdates = v; ConfigManager.Save(cfg);
            }));
            stack.Children.Add(CreateSwitchRow("\uE896", "Pasang Update Otomatis di Background", cfg.AutoInstallUpdates, v =>
            {
                cfg.AutoInstallUpdates = v; ConfigManager.Save(cfg);
            }));

            Button updBtn = null;
            bool updReady = (cachedUpd != null && cachedUpd.HasUpdate);
            updBtn = CreateActionButton(updReady ? ("⬇ Update ke v" + cachedUpd.LatestVersion) : "Cek Pembaruan Sekarang", async () =>
            {
                if (AppUpdater.IsUpdating) return;
                updBtn.IsEnabled = false;
                var cur = AppUpdater.LatestResult;
                if (cur != null && cur.HasUpdate)
                {
                    SuspendAutoClose = true;
                    updBtn.Content = "Mengunduh...";
                    try
                    {
                        var res = await AppUpdater.DownloadAndInstallUpdateAsync(cur, msg =>
                        {
                            Dispatcher.BeginInvoke(new Action(() => { updStatusTb.Text = msg; }));
                        });
                        if (res.Started)
                        {
                            updStatusTb.Text = "✓ " + res.Message;
                            SuspendAutoClose = false;
                            Close();
                            if (_onExitForUpdate != null) _onExitForUpdate();
                            return;
                        }
                        updStatusTb.Text = res.Message;
                        updBtn.Content = "Coba Update Lagi";
                        updBtn.IsEnabled = true;
                    }
                    finally
                    {
                        SuspendAutoClose = false;
                    }
                    return;
                }

                updBtn.Content = "Mengecek GitHub...";
                updStatusTb.Text = "Menghubungi GitHub Releases...";
                var chk = await AppUpdater.CheckForUpdatesAsync();
                if (!chk.Success)
                {
                    updStatusTb.Text = chk.ErrorMessage ?? "Gagal mengecek pembaruan.";
                    updBtn.Content = "Cek Pembaruan Sekarang";
                    updBtn.IsEnabled = true;
                }
                else if (chk.HasUpdate)
                {
                    updStatusTb.Text = "✨ Versi baru v" + chk.LatestVersion + " tersedia! Klik tombol di bawah untuk update.";
                    updStatusTb.Foreground = Theme.Accent;
                    updBtn.Content = "⬇ Update ke v" + chk.LatestVersion;
                    updBtn.Background = Theme.Accent;
                    updBtn.Foreground = Brushes.White;
                    updBtn.IsEnabled = true;
                    if (_onUpdateStatusChanged != null) _onUpdateStatusChanged();
                }
                else
                {
                    updStatusTb.Text = "✓ ZarkaShell sudah versi terbaru (v" + chk.CurrentVersion + ").";
                    updBtn.Content = "Cek Pembaruan Sekarang";
                    updBtn.IsEnabled = true;
                    if (_onUpdateStatusChanged != null) _onUpdateStatusChanged();
                }
            }, updReady);
            updBtn.Margin = new Thickness(0, 2, 0, 8);
            stack.Children.Add(updBtn);

            // --- CADANGAN KONFIGURASI ---
            stack.Children.Add(SectionHeader("Cadangan Konfigurasi"));
            var backupGrid = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            backupGrid.ColumnDefinitions.Add(new ColumnDefinition());
            backupGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            backupGrid.ColumnDefinitions.Add(new ColumnDefinition());

            Button exportBtn = null;
            exportBtn = CreateActionButton("Ekspor (.json)", () =>
            {
                SuspendAutoClose = true;
                try
                {
                    var dlg = new SaveFileDialog
                    {
                        Title = "Simpan Cadangan Konfigurasi ZarkaShell",
                        Filter = "JSON Config (*.json)|*.json",
                        FileName = "ZarkaShell-Backup-" + DateTime.Now.ToString("yyyy-MM-dd") + ".json"
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        bool ok = ConfigManager.ExportToFile(cfg, dlg.FileName);
                        exportBtn.Content = ok ? "✓ Diekspor!" : "Gagal Ekspor";
                    }
                }
                finally
                {
                    SuspendAutoClose = false;
                    Activate();
                }
            });
            Button importBtn = null;
            importBtn = CreateActionButton("Impor (.json)", () =>
            {
                SuspendAutoClose = true;
                try
                {
                    var dlg = new OpenFileDialog
                    {
                        Title = "Pulihkan Cadangan Konfigurasi ZarkaShell",
                        Filter = "JSON Config (*.json)|*.json"
                    };
                    if (dlg.ShowDialog() == true)
                    {
                        if (ConfigManager.ImportFromFile(dlg.FileName, cfg))
                        {
                            importBtn.Content = "✓ Dipulihkan!";
                            onApplySettings();
                            RefreshSelection();
                        }
                        else
                        {
                            importBtn.Content = "File Tidak Valid";
                        }
                    }
                }
                finally
                {
                    SuspendAutoClose = false;
                    Activate();
                }
            });
            Grid.SetColumn(exportBtn, 0);
            Grid.SetColumn(importBtn, 2);
            backupGrid.Children.Add(exportBtn);
            backupGrid.Children.Add(importBtn);
            stack.Children.Add(backupGrid);

            var curMon = MonitorManager.GetScreenFromCursor();
            double monH = curMon != null ? curMon.HeightDip : SystemParameters.PrimaryScreenHeight;
            double maxBody = Math.Max(220, Math.Min(440, monH - 300));
            _scroller = new SmoothScrollViewer { MaxHeight = maxBody, Content = bodyHost };
            outer.Children.Add(_scroller);

            // ---- Sticky footer ----
            outer.Children.Add(new Border { Height = 1, Background = theme.Separator, Margin = new Thickness(0, 0, 0, 10) });
            var footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition());
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            footer.ColumnDefinitions.Add(new ColumnDefinition());

            var pinBtn = CreateActionButton("+ Pin Aplikasi", () =>
            {
                SuspendAutoClose = true;
                try
                {
                    var dlg = new OpenFileDialog { Title = "Pilih Aplikasi (.exe) untuk di-Pin", Filter = "Aplikasi (*.exe)|*.exe" };
                    if (dlg.ShowDialog() == true)
                    {
                        string name = System.IO.Path.GetFileNameWithoutExtension(dlg.FileName);
                        cfg.PinnedApps.Add(new PinnedAppItem { Name = name, Path = dlg.FileName, Args = "" });
                        ConfigManager.Save(cfg);
                        onApplySettings();
                    }
                }
                finally
                {
                    SuspendAutoClose = false;
                    Activate();
                }
            });
            var exitBtn = CreateActionButton("Keluar ZarkaShell", () =>
            {
                Close();
                if (onExit != null) onExit();
            });
            exitBtn.Foreground = AuraTheme.BrushFromHex("#FCA5A5");
            Grid.SetColumn(pinBtn, 0);
            Grid.SetColumn(exitBtn, 2);
            footer.Children.Add(pinBtn);
            footer.Children.Add(exitBtn);
            outer.Children.Add(footer);

            RootBorder.Child = outer;
            if (restoreScrollOffset > 0 && _scroller != null)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { _scroller.ScrollToVerticalOffset(restoreScrollOffset); } catch { }
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            // Live-sync SettingsFlyout's own theme & accent instantly!
            Theme = AuraTheme.Get(_cfg.Theme, _cfg.AccentHex, _cfg.OpacityPercent);
            RootBorder.Background = Theme.FlyoutTint;
            RootBorder.BorderBrush = Theme.BorderStroke;

            // If Dark <-> Light polarity flipped, rebuild body in-place preserving scroll so ALL text/switches stay 100% readable!
            if (Theme.IsDark != _builtIsDark)
            {
                double curOffset = _scroller != null ? _scroller.VerticalOffset : 0;
                BuildContent(curOffset);
                return;
            }

            var slStyle = UiStyles.SliderStyle(Theme.IsDark, Theme.AccentColor);
            if (slStyle != null) RootBorder.Resources[typeof(Slider)] = slStyle;

            foreach (var h in _sectionHeaders) h.Foreground = Theme.Accent;
            foreach (var sc in _studioCards)
            {
                bool active = string.Equals(_cfg.AccentName, sc.Item1, StringComparison.OrdinalIgnoreCase);
                sc.Item2.Background = active ? Theme.AccentSoft : Theme.PillBg;
                sc.Item2.BorderBrush = active ? Theme.Accent : Theme.Separator;
            }
            foreach (var sw in _swatches)
            {
                bool active = string.Equals(_cfg.AccentHex, sw.Item1, StringComparison.OrdinalIgnoreCase);
                sw.Item2.BorderBrush = active ? (Theme.IsDark ? Brushes.White : AuraTheme.BrushFromHex("#0F172A")) : Brushes.Transparent;
            }
            foreach (var kv in _themeButtons)
            {
                bool active = kv.Key == _cfg.Theme;
                kv.Value.Background = active ? Theme.Accent : Theme.PillBg;
                kv.Value.Foreground = active ? Brushes.White : Theme.TextPrimary;
            }
            string activeFit = ConfigManager.NormalizeWallpaperFitMode(_cfg.WallpaperFitMode);
            foreach (var kv in _fitButtons)
            {
                bool active = string.Equals(kv.Key, activeFit, StringComparison.OrdinalIgnoreCase);
                kv.Value.Background = active ? Theme.Accent : Theme.PillBg;
                kv.Value.Foreground = active ? Brushes.White : Theme.TextPrimary;
            }
            if (_topBtn != null) { _topBtn.Background = (_cfg.Position == "Top") ? Theme.Accent : Theme.PillBg; _topBtn.Foreground = (_cfg.Position == "Top") ? Brushes.White : Theme.TextPrimary; }
            if (_botBtn != null) { _botBtn.Background = (_cfg.Position == "Bottom") ? Theme.Accent : Theme.PillBg; _botBtn.Foreground = (_cfg.Position == "Bottom") ? Brushes.White : Theme.TextPrimary; }

            string activeBarMon = ConfigManager.NormalizeBarMonitorMode(_cfg.BarMonitorMode);
            foreach (var kv in _barMonitorButtons)
            {
                bool active = string.Equals(kv.Key, activeBarMon, StringComparison.OrdinalIgnoreCase);
                kv.Value.Background = active ? Theme.Accent : Theme.PillBg;
                kv.Value.Foreground = active ? Brushes.White : Theme.TextPrimary;
            }
            string activeHudMon = ConfigManager.NormalizeHudMonitorTarget(_cfg.HudMonitorTarget);
            foreach (var kv in _hudMonitorButtons)
            {
                bool active = string.Equals(kv.Key, activeHudMon, StringComparison.OrdinalIgnoreCase);
                kv.Value.Background = active ? Theme.Accent : Theme.PillBg;
                kv.Value.Foreground = active ? Brushes.White : Theme.TextPrimary;
            }
            string activePreset = ConfigManager.NormalizeHudLayoutPreset(_cfg.HudLayoutPreset);
            foreach (var kv in _hudPresetButtons)
            {
                bool active = string.Equals(kv.Key, activePreset, StringComparison.OrdinalIgnoreCase);
                kv.Value.Background = active ? Theme.Accent : Theme.PillBg;
                kv.Value.Foreground = active ? Brushes.White : Theme.TextPrimary;
            }
            UpdateTabStripVisuals();

            if (_hudOpSlider != null)
            {
                _syncingHudSlider = true;
                try
                {
                    _hudOpSlider.Value = Math.Max(5, Math.Min(95, _cfg.HudOpacityPercent));
                    if (_hudOpValTb != null) _hudOpValTb.Text = _cfg.HudOpacityPercent + "%";
                }
                finally { _syncingHudSlider = false; }
            }
            UpdateHudClarityButtons();
        }

        private void SelectSettingsTab(int idx)
        {
            if (idx < 0 || idx > 3 || idx == _activeTab) return;
            _activeTab = idx;
            for (int i = 0; i < 4; i++)
            {
                if (_tabPanels[i] != null)
                {
                    _tabPanels[i].Visibility = (i == idx) ? Visibility.Visible : Visibility.Collapsed;
                    if (i == idx)
                    {
                        _tabPanels[i].Opacity = 0;
                        _tabPanels[i].BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
                    }
                }
            }
            if (_scroller != null) _scroller.ScrollToVerticalOffset(0);
            UpdateTabStripVisuals();
        }

        private void UpdateTabStripVisuals()
        {
            for (int i = 0; i < 4; i++)
            {
                bool active = (i == _activeTab);
                if (_tabButtons[i] != null)
                {
                    _tabButtons[i].Background = active ? Theme.AccentSoft : Theme.PillBg;
                    _tabButtons[i].BorderBrush = active ? Theme.Accent : Brushes.Transparent;
                }
                if (_tabIcons[i] != null) _tabIcons[i].Foreground = active ? Theme.Accent : Theme.TextSecondary;
                if (_tabLabels[i] != null) _tabLabels[i].Foreground = active ? Theme.TextPrimary : Theme.TextSecondary;
            }
        }

        private void UpdateHudClarityButtons()
        {
            int op = _cfg.HudOpacityPercent;
            bool isClear = op <= 35;
            bool isBal = op > 35 && op <= 74;
            bool isSolid = op > 74;
            if (_hudClearBtn != null) { _hudClearBtn.Background = isClear ? Theme.Accent : Theme.PillBg; _hudClearBtn.Foreground = isClear ? Brushes.White : Theme.TextPrimary; }
            if (_hudBalBtn != null) { _hudBalBtn.Background = isBal ? Theme.Accent : Theme.PillBg; _hudBalBtn.Foreground = isBal ? Brushes.White : Theme.TextPrimary; }
            if (_hudSolidBtn != null) { _hudSolidBtn.Background = isSolid ? Theme.Accent : Theme.PillBg; _hudSolidBtn.Foreground = isSolid ? Brushes.White : Theme.TextPrimary; }
        }

        private Grid BuildStudioPresetGrid(StudioThemePreset[] presets, bool isArtworkGrid)
        {
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            int rows = (presets.Length + 1) / 2;
            for (int r = 0; r < rows; r++)
            {
                if (r > 0) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
                grid.RowDefinitions.Add(new RowDefinition());
            }

            for (int i = 0; i < presets.Length; i++)
            {
                var preset = presets[i];
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

                Border swatch;
                if (isArtworkGrid)
                {
                    var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                    lg.GradientStops.Add(new GradientStop(AuraTheme.ColorFromHex(preset.PreviewHex), 0.0));
                    lg.GradientStops.Add(new GradientStop(AuraTheme.ColorFromHex(preset.AccentHex), 1.0));
                    lg.Freeze();
                    swatch = new Border
                    {
                        Width = 18,
                        Height = 14,
                        CornerRadius = new CornerRadius(4),
                        Background = lg,
                        BorderBrush = Theme.Separator,
                        BorderThickness = new Thickness(1),
                        Margin = new Thickness(0, 0, 7, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }
                else
                {
                    swatch = new Border
                    {
                        Width = 14,
                        Height = 14,
                        CornerRadius = new CornerRadius(7),
                        Background = AuraTheme.BrushFromHex(preset.PreviewHex),
                        BorderBrush = AuraTheme.BrushFromHex(preset.AccentHex),
                        BorderThickness = new Thickness(1.8),
                        Margin = new Thickness(0, 0, 7, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }
                row.Children.Add(swatch);
                var nameTb = UiHelpers.CreateText(preset.Name, 10.8, Theme.TextPrimary, FontWeights.SemiBold);
                nameTb.TextTrimming = TextTrimming.CharacterEllipsis;
                row.Children.Add(nameTb);

                var cardBtn = new Border
                {
                    Background = Theme.PillBg,
                    BorderBrush = Theme.Separator,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(8, 7, 8, 7),
                    Cursor = Cursors.Hand,
                    ToolTip = isArtworkGrid
                        ? ("Pasang ilustrasi " + preset.Name + " + otomatis HUD bening (" + preset.HudOpacityPercent + "%) agar gambar terlihat jelas!")
                        : ("Terapkan wallpaper " + preset.Name + " ke semua Virtual Desktop + Lock Screen + tema bar"),
                    Child = row
                };
                cardBtn.MouseEnter += (s, e) => { cardBtn.Background = Theme.PillHoverBg; cardBtn.BorderBrush = Theme.Accent; };
                cardBtn.MouseLeave += (s, e) =>
                {
                    bool act = string.Equals(_cfg.AccentName, preset.Name, StringComparison.OrdinalIgnoreCase);
                    cardBtn.Background = act ? Theme.AccentSoft : Theme.PillBg;
                    cardBtn.BorderBrush = act ? Theme.Accent : Theme.Separator;
                };
                cardBtn.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    string path = WallpaperStudio.EnsurePresetWallpaperFile(preset.Id);
                    WallpaperStudio.ApplyWallpaperEverywhere(path, _cfg.WallpaperFitMode);
                    _cfg.Theme = preset.BarTheme;
                    _cfg.AccentName = preset.Name;
                    _cfg.AccentHex = preset.AccentHex;
                    _cfg.OpacityPercent = preset.OpacityPercent;
                    _cfg.HudOpacityPercent = preset.HudOpacityPercent;
                    _cfg.AutoSyncWallpaperAccent = false;
                    _cfg.AutoDayNightTheme = false;
                    ConfigManager.Save(_cfg);
                    _onApplySettings();
                    RefreshSelection();
                };
                _studioCards.Add(Tuple.Create(preset.Name, cardBtn));
                Grid.SetRow(cardBtn, (i / 2) * 2);
                Grid.SetColumn(cardBtn, (i % 2) * 2);
                grid.Children.Add(cardBtn);
            }
            return grid;
        }

        private UIElement SectionHeader(string text)
        {
            var tb = UiHelpers.CreateText(text.ToUpperInvariant(), 10, Theme.Accent, FontWeights.Bold);
            tb.Margin = new Thickness(2, 14, 0, 7);
            _sectionHeaders.Add(tb);
            return tb;
        }

        private UIElement FieldLabel(string text)
        {
            var tb = UiHelpers.CreateText(text, 11.5, Theme.TextSecondary, FontWeights.SemiBold);
            tb.Margin = new Thickness(2, 0, 0, 4);
            return tb;
        }

        private UIElement SliderBlock(string label, int min, int max, int value, string suffix, Action<int> onChange, Action onRelease, string hint)
        {
            var top = new DockPanel();
            var valTb = UiHelpers.CreateText(value + suffix, 11.5, Theme.TextPrimary, FontWeights.SemiBold);
            DockPanel.SetDock(valTb, Dock.Right);
            top.Children.Add(valTb);
            top.Children.Add(UiHelpers.CreateText(label, 11.5, Theme.TextSecondary, FontWeights.SemiBold));

            var slider = new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = value,
                SmallChange = 1,
                LargeChange = 5,
                Margin = new Thickness(0, 4, 0, 0)
            };
            slider.ValueChanged += (s, e) =>
            {
                int v = (int)Math.Round(e.NewValue);
                valTb.Text = v + suffix;
                if (onChange != null) onChange(v);
            };
            slider.PreviewMouseLeftButtonUp += (s, e) => { if (onRelease != null) onRelease(); };
            slider.PreviewKeyUp += (s, e) => { if (onRelease != null) onRelease(); };

            var sp = new StackPanel();
            sp.Children.Add(top);
            sp.Children.Add(slider);
            if (!string.IsNullOrEmpty(hint))
            {
                var h = UiHelpers.CreateText(hint, 10, Theme.TextSecondary);
                h.Margin = new Thickness(0, 1, 0, 0);
                sp.Children.Add(h);
            }

            return new Border
            {
                Background = Theme.PillBg,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 6),
                Child = sp
            };
        }
    }

    // 5. Interactive Update Available Notification Flyout — shows version diff, changelog, 1-click SHA-256 verified update
    public class UpdateAvailableFlyout : GlassFlyoutBase
    {
        public UpdateAvailableFlyout(AuraTheme theme, UpdateCheckResult info, Action onExitForUpdate)
            : base(theme, 352, 460)
        {
            var root = new StackPanel();

            // Header with accent icon badge
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var updBadgeGlyph = UiHelpers.CreateGlyph("\uE896", 16, Brushes.White);
            updBadgeGlyph.HorizontalAlignment = HorizontalAlignment.Center;
            updBadgeGlyph.VerticalAlignment = VerticalAlignment.Center;
            var iconBadge = new Border
            {
                Width = 36,
                Height = 36,
                CornerRadius = new CornerRadius(12),
                Background = theme.Accent,
                Margin = new Thickness(0, 0, 11, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Grid { Children = { updBadgeGlyph } }
            };
            DockPanel.SetDock(iconBadge, Dock.Left);
            hdr.Children.Add(iconBadge);

            var hdrText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            hdrText.Children.Add(UiHelpers.CreateText("Pembaruan ZarkaShell Tersedia!", 13.5, theme.TextPrimary, FontWeights.Bold));
            string modeLabel = AppUpdater.IsInstalledMode() ? "Mode Terinstal" : "Mode Portabel";
            string verLine = string.Format("v{0}  →  v{1}  ·  {2}", info.CurrentVersion, info.LatestVersion, modeLabel);
            var verTb = UiHelpers.CreateText(verLine, 11.2, theme.Accent, FontWeights.SemiBold);
            verTb.Margin = new Thickness(0, 2, 0, 0);
            hdrText.Children.Add(verTb);
            hdr.Children.Add(hdrText);
            root.Children.Add(hdr);

            // Release notes preview card
            string notes = FormatReleaseNotes(info.ReleaseNotes);
            var notesTb = UiHelpers.CreateText(notes, 11.2, theme.TextSecondary);
            notesTb.TextWrapping = TextWrapping.Wrap;
            notesTb.LineHeight = 17;

            var notesScroll = new SmoothScrollViewer
            {
                MaxHeight = 148,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = notesTb
            };
            var notesCard = new Border
            {
                Background = theme.PillBg,
                BorderBrush = theme.BorderStroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 10),
                Child = notesScroll
            };
            root.Children.Add(notesCard);

            // Live status & SHA-256 verification badge
            var statusTb = UiHelpers.CreateText("🔒 Dilindungi verifikasi SHA-256 otomatis sebelum pemasangan.", 10.5, theme.TextSecondary);
            statusTb.TextWrapping = TextWrapping.Wrap;
            statusTb.Margin = new Thickness(2, 0, 2, 8);
            root.Children.Add(statusTb);

            var progressTrack = new Border
            {
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = theme.PillBg,
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
            var progressBar = new Border
            {
                Height = 4,
                Width = 90,
                CornerRadius = new CornerRadius(2),
                Background = theme.Accent,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            var progressShift = new TranslateTransform(0, 0);
            progressBar.RenderTransform = progressShift;
            progressTrack.Child = progressBar;
            root.Children.Add(progressTrack);

            // Primary 1-Click Update button
            Button installBtn = null;
            installBtn = CreateActionButton("⬇ Update Sekarang ke v" + info.LatestVersion, async () =>
            {
                if (AppUpdater.IsUpdating) return;
                SuspendAutoClose = true;
                installBtn.IsEnabled = false;
                installBtn.Content = "Menyiapkan pembaruan...";
                statusTb.Foreground = theme.Accent;
                statusTb.Text = "Menghubungi GitHub Releases...";
                progressTrack.Visibility = Visibility.Visible;
                var anim = new DoubleAnimation(-90, 320, TimeSpan.FromSeconds(1.1))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                };
                progressShift.BeginAnimation(TranslateTransform.XProperty, anim);

                var res = await AppUpdater.DownloadAndInstallUpdateAsync(info, msg =>
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        statusTb.Text = msg;
                        installBtn.Content = msg;
                    }));
                });

                progressShift.BeginAnimation(TranslateTransform.XProperty, null);
                progressTrack.Visibility = Visibility.Collapsed;

                if (res.Started)
                {
                    statusTb.Text = "✓ " + res.Message;
                    SuspendAutoClose = false;
                    try { Close(); } catch { }
                    if (onExitForUpdate != null) onExitForUpdate();
                    return;
                }

                statusTb.Foreground = AuraTheme.BrushFromHex("#F87171");
                statusTb.Text = "⚠ " + (res.Message ?? "Gagal memasang pembaruan.");
                installBtn.Content = "Coba Update Lagi";
                installBtn.IsEnabled = true;
                SuspendAutoClose = false;
            }, true);
            installBtn.FontWeight = FontWeights.SemiBold;
            installBtn.Padding = new Thickness(12, 9, 12, 9);
            installBtn.Margin = new Thickness(0, 0, 0, 7);
            root.Children.Add(installBtn);

            // Secondary row: GitHub Releases + Later
            var secGrid = new Grid();
            secGrid.ColumnDefinitions.Add(new ColumnDefinition());
            secGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            secGrid.ColumnDefinitions.Add(new ColumnDefinition());

            var ghBtn = CreateActionButton("Lihat di GitHub", () =>
            {
                try
                {
                    string url = info.ReleasePageUrl ?? "";
                    if (url.StartsWith("https://github.com/" + AppUpdater.RepoOwner + "/" + AppUpdater.RepoName, StringComparison.OrdinalIgnoreCase))
                        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                catch { }
            }, false);
            Grid.SetColumn(ghBtn, 0);
            secGrid.Children.Add(ghBtn);

            var laterBtn = CreateActionButton("Nanti Saja", () =>
            {
                SuspendAutoClose = false;
                try { Close(); } catch { }
            }, false);
            Grid.SetColumn(laterBtn, 2);
            secGrid.Children.Add(laterBtn);

            root.Children.Add(secGrid);
            RootBorder.Child = root;
        }

        private static string FormatReleaseNotes(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return "• Peningkatan stabilitas, performa, dan fitur terbaru ZarkaShell.\n• Klik tombol di bawah untuk memperbarui otomatis tanpa kehilangan pengaturan.";

            var lines = raw.Replace("\r\n", "\n").Split('\n');
            var clean = new List<string>();
            foreach (var rawLine in lines)
            {
                string s = rawLine.Trim();
                if (string.IsNullOrEmpty(s) || s.StartsWith("---") || s.StartsWith("```")) continue;
                while (s.StartsWith("#")) s = s.Substring(1).Trim();
                s = s.Replace("**", "").Replace("`", "");
                if (s.StartsWith("- ")) s = "• " + s.Substring(2);
                else if (s.StartsWith("* ")) s = "• " + s.Substring(2);
                clean.Add(s);
                if (clean.Count >= 14) break;
            }
            return clean.Count > 0 ? string.Join("\n", clean) : raw.Trim();
        }
    }
}
