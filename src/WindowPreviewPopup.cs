using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace AuraBar
{
    /// <summary>
    /// Multi-Window Live GPU-composited thumbnail preview popup powered by Windows DWM (DwmRegisterThumbnail).
    /// Displays 1 to 4 open windows side-by-side at 60 FPS with ~0% CPU, native Windows 11 rounded corners,
    /// click-to-focus per window, quick close ('x') per window, cached previews for minimized windows,
    /// and a fallback indicator only when DWM has no cached surface.
    /// </summary>
    public class WindowPreviewPopup : Window
    {
        private class PreviewSlot
        {
            public IntPtr TargetHwnd;
            public IntPtr ThumbHandle;
            public Border PreviewHost;
            public TextBlock FallbackHint;
            public bool IsMinimized;
        }

        private readonly List<PreviewSlot> _slots = new List<PreviewSlot>();
        private readonly DispatcherTimer _hideDelay;
        private readonly Border _rootBorder;
        private readonly StackPanel _cardsRow;

        private bool _isPointerInside = false;
        private readonly Action<IntPtr> _onFocusWindow;
        private readonly Action<IntPtr> _onCloseWindow;

        private const double CardWidth = 248;
        private const double CardHeight = 178;

        public WindowPreviewPopup(Action<IntPtr> onFocusWindow, Action<IntPtr> onCloseWindow)
        {
            _onFocusWindow = onFocusWindow;
            _onCloseWindow = onCloseWindow;

            // IMPORTANT: AllowsTransparency MUST be false for DwmRegisterThumbnail to render!
            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Width = CardWidth + 16;
            Height = CardHeight + 16;

            _cardsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            _rootBorder = new Border
            {
                BorderThickness = new Thickness(1.1),
                Padding = new Thickness(7),
                Child = _cardsRow
            };
            Content = _rootBorder;

            MouseEnter += (s, e) =>
            {
                _isPointerInside = true;
                _hideDelay.Stop();
            };
            MouseLeave += (s, e) =>
            {
                _isPointerInside = false;
                ScheduleHide();
            };

            _hideDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _hideDelay.Tick += (s, e) =>
            {
                _hideDelay.Stop();
                if (!_isPointerInside)
                    HideImmediate();
            };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

            try
            {
                int pref = NativeMethods.DWMWCP_ROUND;
                NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            }
            catch { }
        }

        public void ShowPreview(IntPtr targetWindow, string title, ImageSource icon, FrameworkElement anchor, Window ownerDock, bool isTop, AuraTheme theme)
        {
            if (targetWindow == IntPtr.Zero) return;
            ShowPreviews(new List<WindowInfo>
            {
                new WindowInfo { Handle = targetWindow, Title = title, Icon = icon, IsActive = false, IsMinimized = NativeMethods.IsIconic(targetWindow) }
            }, anchor, ownerDock, isTop, theme);
        }

        public void ShowPreviews(List<WindowInfo> windows, FrameworkElement anchor, Window ownerDock, bool isTop, AuraTheme theme)
        {
            if (windows == null || windows.Count == 0) return;
            var valid = windows.Where(w => w != null && w.Handle != IntPtr.Zero && NativeMethods.IsWindow(w.Handle)).Take(4).ToList();
            if (valid.Count == 0) return;

            _hideDelay.Stop();
            ReleaseAllThumbnails();
            _cardsRow.Children.Clear();

            bool isLight = !theme.IsDark;
            var outerBg = isLight ? AuraTheme.BrushFromHex("#F5F7FB") : AuraTheme.BrushFromHex("#14171F");
            var cardBg = isLight ? AuraTheme.BrushFromHex("#FFFFFF") : AuraTheme.BrushFromHex("#1A1E2A");
            var hostBg = isLight ? AuraTheme.BrushFromHex("#E2E8F0") : AuraTheme.BrushFromHex("#0C0E14");

            Background = outerBg;
            _rootBorder.Background = outerBg;
            _rootBorder.BorderBrush = theme.BorderStroke;

            double perCardW = valid.Count >= 3 ? 216 : (valid.Count == 2 ? 236 : CardWidth);
            double totalW = valid.Count * perCardW + Math.Max(0, valid.Count - 1) * 8 + 16;
            Width = totalW;
            Height = CardHeight + 16;

            for (int i = 0; i < valid.Count; i++)
            {
                var win = valid[i];
                bool isMin = NativeMethods.IsIconic(win.Handle);

                var layout = new Grid();
                layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
                layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                // Header: icon + title + quick close ('x')
                var hdr = new Grid();
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                if (win.Icon != null)
                {
                    var ic = new Image { Source = win.Icon, Width = 15, Height = 15, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                    RenderOptions.SetBitmapScalingMode(ic, BitmapScalingMode.HighQuality);
                    Grid.SetColumn(ic, 0);
                    hdr.Children.Add(ic);
                }

                var titleTb = new TextBlock
                {
                    Text = win.Title ?? "",
                    FontFamily = UiHelpers.UiFont,
                    FontSize = 11.5,
                    FontWeight = win.IsActive ? FontWeights.Bold : FontWeights.SemiBold,
                    Foreground = win.IsActive ? theme.Accent : theme.TextPrimary,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(titleTb, 1);
                hdr.Children.Add(titleTb);

                var closeTxt = new TextBlock
                {
                    Text = "\u2715",
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = isLight ? AuraTheme.BrushFromHex("#DC2626") : AuraTheme.BrushFromHex("#FCA5A5"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, -1, 0, 0)
                };
                var closeBtn = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = AuraTheme.BrushFromHex("#2EEF4444"),
                    BorderBrush = AuraTheme.BrushFromHex("#5FF87171"),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(6, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = L.T("Tutup Jendela", "Close Window"),
                    Child = closeTxt
                };
                closeBtn.MouseEnter += (s, e) => { closeBtn.Background = AuraTheme.BrushFromHex("#EF4444"); closeTxt.Foreground = Brushes.White; };
                closeBtn.MouseLeave += (s, e) => { closeBtn.Background = AuraTheme.BrushFromHex("#2EEF4444"); closeTxt.Foreground = isLight ? AuraTheme.BrushFromHex("#DC2626") : AuraTheme.BrushFromHex("#FCA5A5"); };
                IntPtr hClose = win.Handle;
                closeBtn.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    e.Handled = true;
                    HideImmediate();
                    if (hClose != IntPtr.Zero && _onCloseWindow != null)
                        _onCloseWindow(hClose);
                };
                Grid.SetColumn(closeBtn, 2);
                hdr.Children.Add(closeBtn);
                Grid.SetRow(hdr, 0);
                layout.Children.Add(hdr);

                // Live/cached thumbnail host (fallback text stays hidden unless DWM has no cached surface)
                var fallbackHint = new TextBlock
                {
                    Text = isMin ? L.T("Jendela diminimalkan\nKlik untuk membuka", "Window minimized\nClick to restore") : L.T("Pratinjau tidak tersedia\nKlik untuk membuka", "Preview unavailable\nClick to open"),
                    FontFamily = UiHelpers.UiFont,
                    FontSize = 11,
                    Foreground = theme.TextSecondary,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };
                var previewHost = new Border
                {
                    Background = hostBg,
                    CornerRadius = new CornerRadius(7),
                    Margin = new Thickness(0, 4, 0, 0),
                    Child = fallbackHint
                };
                Grid.SetRow(previewHost, 1);
                layout.Children.Add(previewHost);

                var card = new Border
                {
                    Width = perCardW,
                    Height = CardHeight,
                    Background = valid.Count > 1 ? cardBg : Brushes.Transparent,
                    BorderBrush = win.IsActive ? theme.Accent : (valid.Count > 1 ? theme.BorderStroke : Brushes.Transparent),
                    BorderThickness = new Thickness(valid.Count > 1 ? 1 : 0),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(valid.Count > 1 ? 7 : 3),
                    Margin = new Thickness(i > 0 ? 8 : 0, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    Child = layout
                };
                IntPtr hFocus = win.Handle;
                card.MouseEnter += (s, e) => { if (valid.Count > 1) card.BorderBrush = theme.Accent; };
                card.MouseLeave += (s, e) => { if (valid.Count > 1) card.BorderBrush = win.IsActive ? theme.Accent : theme.BorderStroke; };
                card.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    HideImmediate();
                    if (hFocus != IntPtr.Zero && _onFocusWindow != null)
                        _onFocusWindow(hFocus);
                };

                _cardsRow.Children.Add(card);
                _slots.Add(new PreviewSlot
                {
                    TargetHwnd = win.Handle,
                    PreviewHost = previewHost,
                    FallbackHint = fallbackHint,
                    IsMinimized = isMin
                });
            }

            // Position cleanly anchored above/below dock tile on the exact target monitor
            try
            {
                Point pt = anchor.PointToScreen(new Point(anchor.ActualWidth / 2.0, 0));
                Point dockOriginPx = ownerDock.PointToScreen(new Point(0, 0));
                var mon = MonitorManager.GetScreenFromPointPx((int)Math.Round(pt.X), (int)Math.Round(pt.Y));
                double dpi = mon.DpiScale > 0 ? mon.DpiScale : 1.0;

                int physW = (int)Math.Round(Width * dpi);
                int physH = (int)Math.Round(Height * dpi);
                int physLeft = (int)Math.Round(pt.X - physW / 2.0);
                if (physLeft < mon.BoundsPx.Left + 8) physLeft = mon.BoundsPx.Left + 8;
                if (physLeft + physW > mon.BoundsPx.Right - 8) physLeft = Math.Max(mon.BoundsPx.Left + 8, mon.BoundsPx.Right - physW - 8);

                double dockEdgePx = isTop
                    ? (dockOriginPx.Y + Math.Max(28, ownerDock.ActualHeight - 25) * dpi)
                    : (dockOriginPx.Y + 26 * dpi);
                int physTop = isTop ? (int)Math.Round(dockEdgePx + 6 * dpi) : (int)Math.Round(dockEdgePx - physH - 6 * dpi);
                if (physTop < mon.BoundsPx.Top + 4) physTop = mon.BoundsPx.Top + 4;
                if (physTop + physH > mon.BoundsPx.Bottom - 4) physTop = Math.Max(mon.BoundsPx.Top + 4, mon.BoundsPx.Bottom - physH - 4);

                if (!IsVisible) Show();
                MonitorManager.PlaceWindowPhysical(this, physLeft, physTop, physW, physH);
            }
            catch
            {
                if (!IsVisible) Show();
            }

            UpdateLayout();
            BindAllDwmThumbnails();
        }

        private void BindAllDwmThumbnails()
        {
            IntPtr destHwnd = new WindowInteropHelper(this).Handle;
            if (destHwnd == IntPtr.Zero) return;

            PresentationSource ps = PresentationSource.FromVisual(this);
            double dpiX = (ps != null && ps.CompositionTarget != null) ? ps.CompositionTarget.TransformToDevice.M11 : 1.0;
            double dpiY = (ps != null && ps.CompositionTarget != null) ? ps.CompositionTarget.TransformToDevice.M22 : 1.0;

            foreach (var slot in _slots)
            {
                bool bound = false;
                IntPtr thumb = IntPtr.Zero;
                try
                {
                    if (NativeMethods.DwmRegisterThumbnail(destHwnd, slot.TargetHwnd, out thumb) == 0 && thumb != IntPtr.Zero)
                    {
                        NativeMethods.PSIZE srcSize;
                        bool hasValidSize = NativeMethods.DwmQueryThumbnailSourceSize(thumb, out srcSize) == 0
                            && srcSize.x > 0 && srcSize.y > 0
                            && !(slot.IsMinimized && srcSize.x <= 180 && srcSize.y <= 60);

                        if (hasValidSize)
                        {
                            Point hostOrigin = slot.PreviewHost.TranslatePoint(new Point(0, 0), this);
                            int boxL = (int)Math.Round(hostOrigin.X * dpiX) + 2;
                            int boxT = (int)Math.Round(hostOrigin.Y * dpiY) + 2;
                            int boxW = Math.Max(40, (int)Math.Round(slot.PreviewHost.ActualWidth * dpiX) - 4);
                            int boxH = Math.Max(40, (int)Math.Round(slot.PreviewHost.ActualHeight * dpiY) - 4);

                            double scale = Math.Min((double)boxW / srcSize.x, (double)boxH / srcSize.y);
                            int drawW = Math.Max(20, (int)Math.Round(srcSize.x * scale));
                            int drawH = Math.Max(20, (int)Math.Round(srcSize.y * scale));
                            int drawL = boxL + (boxW - drawW) / 2;
                            int drawT = boxT + (boxH - drawH) / 2;

                            var props = new NativeMethods.DWM_THUMBNAIL_PROPERTIES
                            {
                                dwFlags = NativeMethods.DWM_TNP_RECTDESTINATION | NativeMethods.DWM_TNP_VISIBLE | NativeMethods.DWM_TNP_OPACITY | NativeMethods.DWM_TNP_SOURCECLIENTAREAONLY,
                                rcDestination = new NativeMethods.RECT { Left = drawL, Top = drawT, Right = drawL + drawW, Bottom = drawT + drawH },
                                opacity = 255,
                                fVisible = true,
                                fSourceClientAreaOnly = false
                            };
                            if (NativeMethods.DwmUpdateThumbnailProperties(thumb, ref props) == 0)
                            {
                                slot.ThumbHandle = thumb;
                                bound = true;
                            }
                        }
                    }
                }
                catch { }

                if (!bound)
                {
                    if (thumb != IntPtr.Zero)
                    {
                        try { NativeMethods.DwmUnregisterThumbnail(thumb); } catch { }
                    }
                    if (slot.FallbackHint != null)
                        slot.FallbackHint.Visibility = Visibility.Visible;
                }
                else if (slot.FallbackHint != null)
                {
                    slot.FallbackHint.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void ReleaseAllThumbnails()
        {
            foreach (var slot in _slots)
            {
                if (slot.ThumbHandle != IntPtr.Zero)
                {
                    try { NativeMethods.DwmUnregisterThumbnail(slot.ThumbHandle); } catch { }
                    slot.ThumbHandle = IntPtr.Zero;
                }
            }
            _slots.Clear();
        }

        public void ScheduleHide()
        {
            _hideDelay.Stop();
            _hideDelay.Start();
        }

        public void HideImmediate()
        {
            _hideDelay.Stop();
            _isPointerInside = false;
            ReleaseAllThumbnails();
            if (IsVisible) Hide();
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_hideDelay != null) _hideDelay.Stop();
            ReleaseAllThumbnails();
            base.OnClosed(e);
        }
    }
}
