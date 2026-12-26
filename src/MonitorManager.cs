using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AuraBar
{
    public class DisplayScreenInfo
    {
        public int Index { get; set; }
        public string DeviceName { get; set; }
        public bool IsPrimary { get; set; }
        public Rectangle BoundsPx { get; set; }
        public Rectangle WorkingAreaPx { get; set; }
        public double DpiScale { get; set; }

        public double WidthDip { get { return BoundsPx.Width / (DpiScale > 0 ? DpiScale : 1.0); } }
        public double HeightDip { get { return BoundsPx.Height / (DpiScale > 0 ? DpiScale : 1.0); } }

        public string DisplayLabel
        {
            get
            {
                string tag = IsPrimary ? L.T(" (Utama)", " (Primary)") : "";
                return string.Format("Monitor {0}{1} · {2}×{3}", Index, tag, BoundsPx.Width, BoundsPx.Height);
            }
        }
    }

    /// <summary>
    /// Centralized multi-monitor & per-monitor DPI helper.
    /// Resolves monitor bounds, DPI scaling (PerMonitorV2), and exact physical placement across mixed-DPI displays.
    /// </summary>
    public static class MonitorManager
    {
        private const int MDT_EFFECTIVE_DPI = 0;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public static double GetDpiScaleForPointPx(int px, int py)
        {
            try
            {
                IntPtr hMon = MonitorFromPoint(new POINT { X = px, Y = py }, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    uint dx, dy;
                    if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out dx, out dy) == 0 && dy >= 72)
                    {
                        double s = dy / 96.0;
                        if (s >= 0.75 && s <= 4.0) return s;
                    }
                }
            }
            catch { }

            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    double s = g.DpiY / 96.0;
                    if (s >= 0.75 && s <= 4.0) return s;
                }
            }
            catch { }
            return 1.0;
        }

        public static double GetWindowDpiScale(Window w, DisplayScreenInfo fallbackMonitor = null)
        {
            if (w != null)
            {
                try
                {
                    var hwnd = new WindowInteropHelper(w).Handle;
                    if (hwnd != IntPtr.Zero)
                    {
                        uint dpi = GetDpiForWindow(hwnd);
                        if (dpi >= 72)
                        {
                            double s = dpi / 96.0;
                            if (s >= 0.75 && s <= 4.0) return s;
                        }
                    }
                }
                catch { }

                try
                {
                    var src = PresentationSource.FromVisual(w);
                    if (src != null && src.CompositionTarget != null)
                    {
                        double s = src.CompositionTarget.TransformToDevice.M22;
                        if (s >= 0.75 && s <= 4.0) return s;
                    }
                }
                catch { }
            }

            if (fallbackMonitor != null && fallbackMonitor.DpiScale > 0)
                return fallbackMonitor.DpiScale;

            return 1.0;
        }

        public static List<DisplayScreenInfo> GetAllScreens()
        {
            var list = new List<DisplayScreenInfo>();
            try
            {
                var raw = new List<System.Windows.Forms.Screen>(System.Windows.Forms.Screen.AllScreens);
                raw.Sort((a, b) =>
                {
                    if (a.Primary != b.Primary) return a.Primary ? -1 : 1;
                    int cmpX = a.Bounds.Left.CompareTo(b.Bounds.Left);
                    return cmpX != 0 ? cmpX : a.Bounds.Top.CompareTo(b.Bounds.Top);
                });

                for (int i = 0; i < raw.Count; i++)
                {
                    var sc = raw[i];
                    int cx = sc.Bounds.Left + sc.Bounds.Width / 2;
                    int cy = sc.Bounds.Top + sc.Bounds.Height / 2;
                    list.Add(new DisplayScreenInfo
                    {
                        Index = i + 1,
                        DeviceName = sc.DeviceName ?? ("DISPLAY" + (i + 1)),
                        IsPrimary = sc.Primary,
                        BoundsPx = sc.Bounds,
                        WorkingAreaPx = sc.WorkingArea,
                        DpiScale = GetDpiScaleForPointPx(cx, cy)
                    });
                }
            }
            catch { }

            if (list.Count == 0)
            {
                var b = new Rectangle(0, 0, 1920, 1080);
                list.Add(new DisplayScreenInfo
                {
                    Index = 1,
                    DeviceName = "PRIMARY",
                    IsPrimary = true,
                    BoundsPx = b,
                    WorkingAreaPx = b,
                    DpiScale = 1.0
                });
            }
            return list;
        }

        public static DisplayScreenInfo GetPrimaryScreen()
        {
            var all = GetAllScreens();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].IsPrimary) return all[i];
            }
            return all[0];
        }

        public static DisplayScreenInfo GetScreenFromDeviceName(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName)) return null;
            var all = GetAllScreens();
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].DeviceName, deviceName.Trim(), StringComparison.OrdinalIgnoreCase))
                    return all[i];
            }
            return null;
        }

        public static DisplayScreenInfo GetScreenFromPointPx(int px, int py)
        {
            var all = GetAllScreens();
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].BoundsPx.Contains(px, py)) return all[i];
            }
            try
            {
                var sc = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(px, py));
                for (int i = 0; i < all.Count; i++)
                {
                    if (string.Equals(all[i].DeviceName, sc.DeviceName, StringComparison.OrdinalIgnoreCase))
                        return all[i];
                }
            }
            catch { }
            return GetPrimaryScreen();
        }

        public static DisplayScreenInfo GetScreenFromCursor()
        {
            try
            {
                var pt = System.Windows.Forms.Cursor.Position;
                return GetScreenFromPointPx(pt.X, pt.Y);
            }
            catch { return GetPrimaryScreen(); }
        }

        public static DisplayScreenInfo GetScreenFromHwnd(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return GetPrimaryScreen();
            try
            {
                var sc = System.Windows.Forms.Screen.FromHandle(hwnd);
                var found = GetScreenFromDeviceName(sc.DeviceName);
                if (found != null) return found;
            }
            catch { }
            return GetPrimaryScreen();
        }

        public static DisplayScreenInfo GetScreenFromWindow(Window w)
        {
            if (w == null) return GetPrimaryScreen();
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd != IntPtr.Zero) return GetScreenFromHwnd(hwnd);
            }
            catch { }
            return GetPrimaryScreen();
        }

        public static DisplayScreenInfo ResolveBarPrimaryTarget(AppConfig cfg)
        {
            string mode = (cfg != null && !string.IsNullOrWhiteSpace(cfg.BarMonitorMode))
                ? cfg.BarMonitorMode.Trim()
                : "All";

            if (string.Equals(mode, "FollowCursor", StringComparison.OrdinalIgnoreCase))
                return GetScreenFromCursor();

            if (mode.StartsWith("Monitor:", StringComparison.OrdinalIgnoreCase))
            {
                string dev = mode.Substring(8).Trim();
                var found = GetScreenFromDeviceName(dev);
                if (found != null) return found;
            }

            return GetPrimaryScreen();
        }

        public static DisplayScreenInfo ResolveHudTarget(AppConfig cfg, DisplayScreenInfo activeBarMonitor = null)
        {
            string target = (cfg != null && !string.IsNullOrWhiteSpace(cfg.HudMonitorTarget))
                ? cfg.HudMonitorTarget.Trim()
                : "Primary";

            if (string.Equals(target, "FollowBar", StringComparison.OrdinalIgnoreCase))
                return activeBarMonitor ?? ResolveBarPrimaryTarget(cfg);

            if (target.StartsWith("Monitor:", StringComparison.OrdinalIgnoreCase))
                target = target.Substring(8).Trim();

            if (!string.Equals(target, "Primary", StringComparison.OrdinalIgnoreCase))
            {
                var found = GetScreenFromDeviceName(target);
                if (found != null) return found;
            }

            return GetPrimaryScreen();
        }

        public static bool IsPointOnMonitor(Rectangle winRectPx, DisplayScreenInfo monitor)
        {
            if (monitor == null) return true;
            if (winRectPx.Width <= 0 || winRectPx.Height <= 0) return monitor.IsPrimary;
            int cx = winRectPx.Left + winRectPx.Width / 2;
            int cy = winRectPx.Top + winRectPx.Height / 2;
            if (monitor.BoundsPx.Contains(cx, cy)) return true;
            var inter = Rectangle.Intersect(winRectPx, monitor.BoundsPx);
            long interArea = (long)Math.Max(0, inter.Width) * Math.Max(0, inter.Height);
            long winArea = (long)winRectPx.Width * winRectPx.Height;
            return winArea > 0 && interArea * 2 >= winArea;
        }

        public static void PlaceWindowPhysical(Window w, int physLeft, int physTop, int physWidth, int physHeight)
        {
            if (w == null) return;
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, physLeft, physTop, Math.Max(1, physWidth), Math.Max(1, physHeight), SWP_NOZORDER | SWP_NOACTIVATE);
                    return;
                }
            }
            catch { }

            double dpi = GetDpiScaleForPointPx(physLeft + physWidth / 2, physTop + physHeight / 2);
            w.Left = physLeft / dpi;
            w.Top = physTop / dpi;
            w.Width = physWidth / dpi;
            w.Height = physHeight / dpi;
        }

        public static void MoveWindowPhysical(Window w, int physLeft, int physTop)
        {
            if (w == null) return;
            try
            {
                var hwnd = new WindowInteropHelper(w).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, physLeft, physTop, 0, 0, SWP_NOZORDER | SWP_NOACTIVATE | 0x0001);
                    return;
                }
            }
            catch { }

            double dpi = GetDpiScaleForPointPx(physLeft, physTop);
            w.Left = physLeft / dpi;
            w.Top = physTop / dpi;
        }
    }
}
