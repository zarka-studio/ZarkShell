using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuraBar
{
    public class WindowInfo
    {
        public IntPtr Handle { get; set; }
        public string Title { get; set; }
        public string ProcessName { get; set; }
        public string ExePath { get; set; }
        public bool IsActive { get; set; }
        public bool IsMinimized { get; set; }
        public ImageSource Icon { get; set; }
        public Rectangle BoundsPx { get; set; }
        public string MonitorDeviceName { get; set; }
    }

    public static class NativeMethods
    {
        // DWM attributes (Windows 11)
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        public const int DWMWA_CLOAKED = 14;
        public const int DWMWA_EXCLUDED_FROM_PEEK = 12;

        public const int DWMWCP_ROUND = 2;
        public const int DWMSBT_MAINWINDOW = 2;
        public const int DWMSBT_TRANSIENTWINDOW = 3; // Acrylic

        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_APPWINDOW = 0x00040000;

        public const int SW_HIDE = 0;
        public const int SW_SHOWNORMAL = 1;
        public const int SW_SHOWMINIMIZED = 2;
        public const int SW_SHOW = 5;
        public const int SW_MINIMIZE = 6;
        public const int SW_RESTORE = 9;

        public const uint WM_CLOSE = 0x0010;
        public const uint WM_GETICON = 0x007F;
        public const uint WM_SYSCOMMAND = 0x0112;
        public const int SC_MINIMIZE = 0xF020;
        public const uint GA_ROOT = 2;
        public const uint GA_ROOTOWNER = 3;
        public const int ICON_SMALL2 = 2;
        public const int ICON_SMALL = 0;
        public const int ICON_BIG = 1;
        public const int GCLP_HICONSM = -34;
        public const int GCLP_HICON = -14;

        public const byte VK_LWIN = 0x5B;
        public const byte VK_LCONTROL = 0xA2;
        public const byte VK_TAB = 0x09;
        public const byte VK_LEFT = 0x25;
        public const byte VK_RIGHT = 0x27;
        public const byte VK_A = 0x41;
        public const byte VK_D = 0x44;
        public const byte VK_N = 0x4E;
        public const byte VK_F4 = 0x73;
        public const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        public const byte VK_MEDIA_PREV_TRACK = 0xB1;
        public const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        public const uint SPI_SETWORKAREA = 0x002F;
        public const uint SPI_GETWORKAREA = 0x0030;
        public const uint SPIF_SENDCHANGE = 0x0002;
        public const int SM_CXSCREEN = 0;
        public const int SM_CYSCREEN = 1;

        // Win32 AppBar API (SHAppBarMessage)
        public const uint ABM_NEW = 0x00000000;
        public const uint ABM_REMOVE = 0x00000001;
        public const uint ABM_QUERYPOS = 0x00000002;
        public const uint ABM_SETPOS = 0x00000003;
        public const uint ABM_GETSTATE = 0x00000004;
        public const uint ABS_AUTOHIDE = 0x00000001;
        public const uint ABE_LEFT = 0;
        public const uint ABE_TOP = 1;
        public const uint ABE_RIGHT = 2;
        public const uint ABE_BOTTOM = 3;

        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public uint cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public IntPtr lParam;
        }

        [DllImport("shell32.dll", CallingConvention = CallingConvention.StdCall)]
        public static extern uint SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS
        {
            public int Left, Right, Top, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left, Top, Right, Bottom;
            public int Width { get { return Right - Left; } }
            public int Height { get { return Bottom - Top; } }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
            public ulong ToUInt64() { return ((ulong)dwHighDateTime << 32) | dwLowDateTime; }
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct PSIZE
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct DWM_THUMBNAIL_PROPERTIES
        {
            public int dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fSourceClientAreaOnly;
        }

        public const int DWM_TNP_RECTDESTINATION = 0x00000001;
        public const int DWM_TNP_OPACITY = 0x00000004;
        public const int DWM_TNP_VISIBLE = 0x00000008;
        public const int DWM_TNP_SOURCECLIENTAREAONLY = 0x00000010;

        [DllImport("dwmapi.dll")]
        public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);

        [DllImport("dwmapi.dll")]
        public static extern int DwmUnregisterThumbnail(IntPtr thumb);

        [DllImport("dwmapi.dll")]
        public static extern int DwmUpdateThumbnailProperties(IntPtr hThumb, ref DWM_THUMBNAIL_PROPERTIES props);

        [DllImport("dwmapi.dll")]
        public static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out PSIZE size);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        public static string GetWallpaperPath()
        {
            try
            {
                // 1. Windows 11 per-Virtual-Desktop wallpaper (Task View aware!)
                using (var vdKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops"))
                {
                    if (vdKey != null)
                    {
                        var curBytes = vdKey.GetValue("CurrentVirtualDesktop") as byte[];
                        if (curBytes != null && curBytes.Length == 16)
                        {
                            string curGuid = "{" + new Guid(curBytes).ToString().ToUpperInvariant() + "}";
                            using (var deskKey = vdKey.OpenSubKey(@"Desktops\" + curGuid))
                            {
                                if (deskKey != null)
                                {
                                    string vdWp = deskKey.GetValue("Wallpaper") as string;
                                    if (!string.IsNullOrEmpty(vdWp) && File.Exists(vdWp))
                                        return vdWp;
                                }
                            }
                        }
                    }
                }

                // 2. Standard registry wallpaper path
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
                {
                    if (key != null)
                    {
                        string wp = key.GetValue("WallPaper") as string;
                        if (!string.IsNullOrEmpty(wp) && File.Exists(wp)) return wp;
                    }
                }

                // 3. Fallback to Windows TranscodedWallpaper
                string transcoded = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (File.Exists(transcoded)) return transcoded;
            }
            catch { }
            return null;
        }

        public static System.Windows.Media.Color GetDesktopFallbackColor()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors"))
                {
                    if (key != null)
                    {
                        string bg = key.GetValue("Background") as string;
                        if (!string.IsNullOrEmpty(bg))
                        {
                            var parts = bg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length >= 3)
                            {
                                byte r, g, b;
                                if (byte.TryParse(parts[0], out r) && byte.TryParse(parts[1], out g) && byte.TryParse(parts[2], out b))
                                    return System.Windows.Media.Color.FromRgb(r, g, b);
                            }
                        }
                    }
                }
            }
            catch { }
            return System.Windows.Media.Color.FromRgb(20, 24, 34);
        }

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern void SwitchToThisWindow(IntPtr hWnd, bool fAltTab);

        [DllImport("user32.dll")]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")]
        public static extern IntPtr GetClassLongPtr(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern bool LockWorkStation();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref RECT pvParam, uint fWinIni);

        [DllImport("user32.dll")]
        public static extern int GetSystemMetrics(int nIndex);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [DllImport("psapi.dll")]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint SetThreadExecutionState(uint esFlags);

        public const uint ES_CONTINUOUS = 0x80000000;
        public const uint ES_DISPLAY_REQUIRED = 0x00000002;
        public const uint ES_SYSTEM_REQUIRED = 0x00000001;

        public static void SetKeepAwake(bool keepAwake)
        {
            try
            {
                if (keepAwake)
                    SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED);
                else
                    SetThreadExecutionState(ES_CONTINUOUS);
            }
            catch { }
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        public static bool AreDesktopIconsVisible()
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
                    if (listView != IntPtr.Zero) return IsWindowVisible(listView);
                }
            }
            catch { }
            return true;
        }

        public static void ToggleDesktopIcons()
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
                    // WM_COMMAND 0x7402 toggles desktop icons natively in Explorer!
                    PostMessage(defView, 0x0111, new IntPtr(0x7402), IntPtr.Zero);
                }
            }
            catch { }
        }

        public static void SetDesktopIconsVisible(bool visible)
        {
            if (AreDesktopIconsVisible() != visible)
                ToggleDesktopIcons();
        }

        public static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                using (var cur = Process.GetCurrentProcess())
                {
                    EmptyWorkingSet(cur.Handle);
                }
            }
            catch { }
        }

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int pquns);

        // Apply native Windows 11 Acrylic + Rounded Corners
        public static void ApplyWindows11Glass(Window window, bool darkMode, bool hideFromAltTab)
        {
            var helper = new WindowInteropHelper(window);
            IntPtr hwnd = helper.Handle;
            if (hwnd == IntPtr.Zero) return;

            var src = HwndSource.FromHwnd(hwnd);
            if (src != null && src.CompositionTarget != null)
            {
                src.CompositionTarget.BackgroundColor = Colors.Transparent;
            }

            // Extend glass frame into entire client area
            var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);

            // Dark/Light mode for DWM backdrop
            int dark = darkMode ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

            // Rounded corners (native Win11)
            int corner = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

            // Acrylic backdrop (stays blurred even when unfocused!)
            int backdrop = DWMSBT_TRANSIENTWINDOW;
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));

            // Subtle glass border
            int borderColor = darkMode ? 0x0044403A : 0x00D8D4D0;
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref borderColor, sizeof(int));

            // Keep visible during Aero Peek
            int excludePeek = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_EXCLUDED_FROM_PEEK, ref excludePeek, sizeof(int));

            if (hideFromAltTab)
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                ex |= WS_EX_TOOLWINDOW;
                ex &= ~WS_EX_APPWINDOW;
                SetWindowLong(hwnd, GWL_EXSTYLE, ex);
            }
        }

        public const uint MOD_ALT = 0x0001;
        public const uint MOD_NOREPEAT = 0x4000;
        public const uint VK_SPACE = 0x20;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_CLIPBOARDUPDATE = 0x031D;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const int GWLP_HWNDPARENT = -8;
        private const uint GW_HWNDPREV = 3;

        public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
        public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
        public const uint EVENT_OBJECT_SHOW = 0x8002;
        public const uint EVENT_OBJECT_HIDE = 0x8003;
        public const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        public const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsZoomed(IntPtr hWnd);

        public static void SnapWindow(IntPtr hwnd, string side, AppConfig cfg)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                if (IsZoomed(hwnd) || IsIconic(hwnd))
                    ShowWindow(hwnd, SW_RESTORE);

                var sc = MonitorManager.GetScreenFromHwnd(hwnd);
                double dpi = sc.DpiScale > 0 ? sc.DpiScale : 1.0;
                var area = (cfg == null || cfg.HideNativeTaskbar) ? sc.BoundsPx : sc.WorkingAreaPx;
                int topOff = (cfg != null && cfg.Position == "Top") ? (int)Math.Round(72 * dpi) : 0;
                int botOff = (cfg == null || cfg.Position != "Top") ? (int)Math.Round(72 * dpi) : 0;

                int workL = area.Left;
                int workT = area.Top + topOff;
                int workW = Math.Max(320, area.Width);
                int workH = Math.Max(240, area.Height - topOff - botOff);

                int x = workL, y = workT, w = workW / 2, h = workH;
                if (string.Equals(side, "Right", StringComparison.OrdinalIgnoreCase))
                    x = workL + (workW - w);
                else if (string.Equals(side, "Center", StringComparison.OrdinalIgnoreCase))
                {
                    w = (int)Math.Round(workW * 0.80);
                    h = (int)Math.Round(workH * 0.86);
                    x = workL + (workW - w) / 2;
                    y = workT + (workH - h) / 2;
                }

                SetWindowPos(hwnd, HWND_TOP, x, y, w, h, 0);
                SwitchToThisWindow(hwnd, true);
            }
            catch { }
        }

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        // Finds the active Windows desktop shell host (Progman on Win11 24H2/25H2, or WorkerW hosting SHELLDLL_DefView).
        public static IntPtr GetDesktopHostHwnd()
        {
            IntPtr progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                return progman;

            IntPtr found = IntPtr.Zero;
            EnumWindows((h, l) =>
            {
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    found = h;
                    return false;
                }
                return true;
            }, IntPtr.Zero);

            return found != IntPtr.Zero ? found : progman;
        }

        // Owns the HUD window to Progman/DefView so Windows DWM keeps it VISIBLE on Win+D (Show Desktop)
        // while staying cleanly underneath all normal application windows!
        public static void AttachToDesktopLayer(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                IntPtr host = GetDesktopHostHwnd();
                if (host != IntPtr.Zero)
                {
                    if (GetWindowLongPtr64(hwnd, GWLP_HWNDPARENT) != host)
                        SetWindowLongPtr64(hwnd, GWLP_HWNDPARENT, host);
                }
                SendToBottom(hwnd);
            }
            catch { }
        }

        // Keeps a window pinned immediately ABOVE the desktop wallpaper host (Progman/WorkerW)
        // and BENEATH all normal app windows — never hiding behind Progman during Win+D!
        public static void SendToBottom(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                IntPtr host = GetDesktopHostHwnd();
                if (host != IntPtr.Zero)
                {
                    if (GetWindowLongPtr64(hwnd, GWLP_HWNDPARENT) != host)
                        SetWindowLongPtr64(hwnd, GWLP_HWNDPARENT, host);

                    IntPtr aboveHost = GetWindow(host, GW_HWNDPREV);
                    if (aboveHost == hwnd) return; // already in exact slot above wallpaper!
                    IntPtr insertAfter = (aboveHost != IntPtr.Zero) ? aboveHost : HWND_TOP;
                    SetWindowPos(hwnd, insertAfter, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
                    return;
                }
            }
            catch { }
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        }

        // Crops the desktop wallpaper behind a screen region (ratios 0..1), for the frosted-glass card backdrop.
        public static ImageSource LoadWallpaperRegion(double rx, double ry, double rw, double rh)
        {
            try
            {
                string wpPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (!File.Exists(wpPath))
                {
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                    {
                        if (key != null) wpPath = key.GetValue("WallPaper") as string;
                    }
                }
                if (string.IsNullOrEmpty(wpPath) || !File.Exists(wpPath)) return null;

                byte[] bytes = File.ReadAllBytes(wpPath);
                using (var ms = new MemoryStream(bytes))
                using (var srcBmp = new Bitmap(ms))
                {
                    int sw = GetSystemMetrics(SM_CXSCREEN);
                    int sh = GetSystemMetrics(SM_CYSCREEN);
                    if (sw <= 0 || sh <= 0) { sw = 1920; sh = 1080; }

                    double screenAspect = (double)sw / sh;
                    double imgAspect = (double)srcBmp.Width / srcBmp.Height;
                    int cropW, cropH, cropX, cropY;
                    if (imgAspect > screenAspect)
                    {
                        cropH = srcBmp.Height;
                        cropW = (int)Math.Round(cropH * screenAspect);
                        cropX = (srcBmp.Width - cropW) / 2;
                        cropY = 0;
                    }
                    else
                    {
                        cropW = srcBmp.Width;
                        cropH = (int)Math.Round(cropW / screenAspect);
                        cropX = 0;
                        cropY = (srcBmp.Height - cropH) / 2;
                    }

                    rx = Math.Max(0, Math.Min(0.98, rx)); ry = Math.Max(0, Math.Min(0.98, ry));
                    rw = Math.Max(0.02, Math.Min(1.0 - rx, rw)); rh = Math.Max(0.02, Math.Min(1.0 - ry, rh));
                    int srcX = cropX + (int)Math.Round(rx * cropW);
                    int srcY = cropY + (int)Math.Round(ry * cropH);
                    int srcW = Math.Max(8, (int)Math.Round(rw * cropW));
                    int srcH = Math.Max(8, (int)Math.Round(rh * cropH));
                    if (srcX + srcW > srcBmp.Width) srcW = Math.Max(1, srcBmp.Width - srcX);
                    if (srcY + srcH > srcBmp.Height) srcH = Math.Max(1, srcBmp.Height - srcY);

                    int targetW = 240;
                    int targetH = Math.Max(24, (int)Math.Round(targetW * ((double)srcH / srcW)));
                    using (var small = new Bitmap(targetW, targetH))
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(srcBmp, new Rectangle(0, 0, targetW, targetH), new Rectangle(srcX, srcY, srcW, srcH), GraphicsUnit.Pixel);
                        IntPtr hBmp = small.GetHbitmap();
                        try
                        {
                            var imgSrc = Imaging.CreateBitmapSourceFromHBitmap(hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            imgSrc.Freeze();
                            return imgSrc;
                        }
                        finally { DeleteObject(hBmp); }
                    }
                }
            }
            catch { return null; }
        }

        // Generates a lightweight cropped desktop wallpaper strip for real Frosted Glass inside full-pill corners!
        public static ImageSource LoadWallpaperStrip(bool atBottom, double barHeightRatio, int targetScreenW = 0, int targetScreenH = 0)
        {
            try
            {
                string wpPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (!File.Exists(wpPath))
                {
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                    {
                        if (key != null) wpPath = key.GetValue("WallPaper") as string;
                    }
                }
                if (string.IsNullOrEmpty(wpPath) || !File.Exists(wpPath)) return null;

                byte[] bytes = File.ReadAllBytes(wpPath);
                using (var ms = new MemoryStream(bytes))
                using (var srcBmp = new Bitmap(ms))
                {
                    int sw = targetScreenW > 0 ? targetScreenW : GetSystemMetrics(SM_CXSCREEN);
                    int sh = targetScreenH > 0 ? targetScreenH : GetSystemMetrics(SM_CYSCREEN);
                    if (sw <= 0 || sh <= 0) { sw = 1920; sh = 1080; }

                    // Aspect-Fill crop region matching Windows Fill mode
                    double screenAspect = (double)sw / sh;
                    double imgAspect = (double)srcBmp.Width / srcBmp.Height;
                    int cropW, cropH, cropX, cropY;
                    if (imgAspect > screenAspect)
                    {
                        cropH = srcBmp.Height;
                        cropW = (int)Math.Round(cropH * screenAspect);
                        cropX = (srcBmp.Width - cropW) / 2;
                        cropY = 0;
                    }
                    else
                    {
                        cropW = srcBmp.Width;
                        cropH = (int)Math.Round(cropW / screenAspect);
                        cropX = 0;
                        cropY = (srcBmp.Height - cropH) / 2;
                    }

                    int stripSrcH = Math.Max(10, (int)Math.Round(cropH * barHeightRatio));
                    int stripSrcY = atBottom ? (cropY + cropH - stripSrcH) : cropY;

                    // Downscale moderately (320x20) — tiny RAM (<25 KB!) and creates silky smooth frosted backdrop when GPU-blurred!
                    int targetW = 320;
                    int targetH = Math.Max(14, (int)Math.Round(targetW * ((double)stripSrcH / cropW)));
                    using (var small = new Bitmap(targetW, targetH))
                    using (var g = Graphics.FromImage(small))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(srcBmp,
                            new Rectangle(0, 0, targetW, targetH),
                            new Rectangle(cropX, stripSrcY, cropW, stripSrcH),
                            GraphicsUnit.Pixel);

                        IntPtr hBmp = small.GetHbitmap();
                        try
                        {
                            var imgSrc = Imaging.CreateBitmapSourceFromHBitmap(
                                hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            imgSrc.Freeze();
                            return imgSrc;
                        }
                        finally
                        {
                            DeleteObject(hBmp);
                        }
                    }
                }
            }
            catch { return null; }
        }

        public static int GetVisibleNativeTaskbarBottomPx(Rectangle? monitorBounds = null)
        {
            try
            {
                Rectangle bounds = monitorBounds ?? System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                bool isPrimary = (bounds == System.Windows.Forms.Screen.PrimaryScreen.Bounds);

                if (isPrimary)
                {
                    IntPtr tray = FindWindow("Shell_TrayWnd", null);
                    if (tray != IntPtr.Zero && IsWindowVisible(tray))
                    {
                        RECT r;
                        if (GetWindowRect(tray, out r))
                        {
                            int visiblePx = bounds.Bottom - r.Top;
                            if (visiblePx > 12 && visiblePx < 160 && r.Bottom >= bounds.Bottom - 4)
                                return visiblePx;
                        }
                    }
                }
                else
                {
                    int foundPx = 0;
                    EnumWindows((h, l) =>
                    {
                        if (!IsWindowVisible(h)) return true;
                        var cls = new StringBuilder(64);
                        GetClassName(h, cls, cls.Capacity);
                        if (cls.ToString() != "Shell_SecondaryTrayWnd") return true;
                        RECT r;
                        if (GetWindowRect(h, out r))
                        {
                            var rect = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                            if (bounds.IntersectsWith(rect))
                            {
                                int visiblePx = bounds.Bottom - r.Top;
                                if (visiblePx > 12 && visiblePx < 160 && r.Bottom >= bounds.Bottom - 4)
                                {
                                    foundPx = visiblePx;
                                    return false;
                                }
                            }
                        }
                        return true;
                    }, IntPtr.Zero);
                    return foundPx;
                }
            }
            catch { }
            return 0;
        }

        public static void SetNativeTaskbarVisible(bool visible)
        {
            try
            {
                IntPtr tray = FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero)
                {
                    bool currentlyVis = IsWindowVisible(tray);
                    if (currentlyVis != visible)
                        ShowWindow(tray, visible ? SW_SHOW : SW_HIDE);
                }

                EnumWindows((h, l) =>
                {
                    var cls = new StringBuilder(64);
                    GetClassName(h, cls, cls.Capacity);
                    if (cls.ToString() == "Shell_SecondaryTrayWnd")
                    {
                        bool secVis = IsWindowVisible(h);
                        if (secVis != visible)
                            ShowWindow(h, visible ? SW_SHOW : SW_HIDE);
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        private static bool _appBarRegistered;
        private static IntPtr _appBarHwnd = IntPtr.Zero;
        private static uint _appBarCallbackMsg;
        private static bool _lastAppBarAtBottom;
        private static int _lastAppBarPx;
        private static Rectangle _lastAppBarBounds;

        // Official Win32 query: true if Windows native taskbar has Auto-Hide enabled (reserves 0px work area).
        public static bool IsNativeTaskbarAutoHide()
        {
            try
            {
                var abd = new APPBARDATA { cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA)) };
                uint state = SHAppBarMessage(ABM_GETSTATE, ref abd);
                return (state & ABS_AUTOHIDE) != 0;
            }
            catch { return false; }
        }

        public static void RegisterAndReserveAppBar(IntPtr hwnd, bool atBottom, int reservedPhysicalPx, Rectangle? monitorBounds = null)
        {
            if (hwnd == IntPtr.Zero) return;
            Rectangle bounds = monitorBounds ?? new Rectangle(0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN));
            if (bounds.Width <= 0 || bounds.Height <= 0) return;

            // Skip redundant ABM_SETPOS broadcasts so open apps never get force-resized/unstable!
            if (_appBarRegistered && _appBarHwnd == hwnd && _lastAppBarAtBottom == atBottom &&
                _lastAppBarPx == reservedPhysicalPx && _lastAppBarBounds == bounds)
                return;
            try
            {
                if (_appBarCallbackMsg == 0)
                    _appBarCallbackMsg = RegisterWindowMessage("ZarkaShell_AppBar_Callback");

                if (!_appBarRegistered || _appBarHwnd != hwnd)
                {
                    UnregisterAppBar();
                    var abdNew = new APPBARDATA
                    {
                        cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA)),
                        hWnd = hwnd,
                        uCallbackMessage = _appBarCallbackMsg
                    };
                    SHAppBarMessage(ABM_NEW, ref abdNew);
                    _appBarRegistered = true;
                    _appBarHwnd = hwnd;
                }

                var abd = new APPBARDATA
                {
                    cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA)),
                    hWnd = hwnd,
                    uEdge = atBottom ? ABE_BOTTOM : ABE_TOP,
                    rc = new RECT
                    {
                        Left = bounds.Left,
                        Right = bounds.Right,
                        Top = atBottom ? (bounds.Bottom - reservedPhysicalPx) : bounds.Top,
                        Bottom = atBottom ? bounds.Bottom : (bounds.Top + reservedPhysicalPx)
                    }
                };

                SHAppBarMessage(ABM_QUERYPOS, ref abd);
                if (atBottom)
                    abd.rc.Top = abd.rc.Bottom - reservedPhysicalPx;
                else
                    abd.rc.Bottom = abd.rc.Top + reservedPhysicalPx;

                SHAppBarMessage(ABM_SETPOS, ref abd);
                _lastAppBarAtBottom = atBottom;
                _lastAppBarPx = reservedPhysicalPx;
                _lastAppBarBounds = bounds;
            }
            catch { }
        }

        public static void UnregisterAppBar()
        {
            try
            {
                if (_appBarRegistered && _appBarHwnd != IntPtr.Zero)
                {
                    var abd = new APPBARDATA
                    {
                        cbSize = (uint)Marshal.SizeOf(typeof(APPBARDATA)),
                        hWnd = _appBarHwnd
                    };
                    SHAppBarMessage(ABM_REMOVE, ref abd);
                }
            }
            catch { }
            _appBarRegistered = false;
            _appBarHwnd = IntPtr.Zero;
            _lastAppBarPx = 0;
        }

        public static void CaptureOriginalWorkArea() { }
        public static void ReserveScreenWorkArea(bool atBottom, int reservedPhysicalPx, bool nativeTaskbarHidden) { }
        public static void RestoreOriginalWorkArea() { UnregisterAppBar(); }

        public static void OpenStartMenu()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void ToggleShowDesktop()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_D, 0, 0, UIntPtr.Zero);
            keybd_event(VK_D, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void OpenNotifications()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_N, 0, 0, UIntPtr.Zero);
            keybd_event(VK_N, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void OpenWindowsQuickSettings()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_A, 0, 0, UIntPtr.Zero);
            keybd_event(VK_A, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void OpenTaskView()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_TAB, 0, 0, UIntPtr.Zero);
            keybd_event(VK_TAB, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void SwitchVirtualDesktop(bool next)
        {
            byte arrow = next ? VK_RIGHT : VK_LEFT;
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_LCONTROL, 0, 0, UIntPtr.Zero);
            keybd_event(arrow, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            keybd_event(arrow, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LCONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        [DllImport("powrprof.dll", SetLastError = true)]
        public static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

        public static void SleepComputer()
        {
            try { SetSuspendState(false, false, false); } catch { }
        }

        public static void CreateVirtualDesktop()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_LCONTROL, 0, 0, UIntPtr.Zero);
            keybd_event(VK_D, 0, 0, UIntPtr.Zero);
            keybd_event(VK_D, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LCONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        public static void CloseVirtualDesktop()
        {
            keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
            keybd_event(VK_LCONTROL, 0, 0, UIntPtr.Zero);
            keybd_event(VK_F4, 0, 0, UIntPtr.Zero);
            keybd_event(VK_F4, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LCONTROL, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        private const uint PROCESS_QUERY_INFORMATION = 0x0400;
        private const uint PROCESS_SET_QUOTA = 0x0100;
        private static readonly object _ramOptLock = new object();
        private static DateTime _lastRamOptUtc = DateTime.MinValue;

        public class RamOptimizeResult
        {
            public int FreedMB { get; set; }
            public int BeforePercent { get; set; }
            public int AfterPercent { get; set; }
            public bool CooldownSkipped { get; set; }
        }

        /// <summary>
        /// Safely trims unused background working-set pages across accessible user processes + ZarkaShell itself.
        /// Never terminates or harms any running app; enforces a 3-second cooldown to prevent accidental spam.
        /// </summary>
        public static RamOptimizeResult OptimizeSystemRam()
        {
            var res = new RamOptimizeResult();
            lock (_ramOptLock)
            {
                var m1 = new MEMORYSTATUSEX();
                long availBefore = 0;
                if (GlobalMemoryStatusEx(m1))
                {
                    availBefore = (long)m1.ullAvailPhys;
                    res.BeforePercent = (int)m1.dwMemoryLoad;
                    res.AfterPercent = res.BeforePercent;
                }

                if ((DateTime.UtcNow - _lastRamOptUtc).TotalSeconds < 3.0)
                {
                    res.CooldownSkipped = true;
                    return res;
                }
                _lastRamOptUtc = DateTime.UtcNow;

                try
                {
                    foreach (var p in Process.GetProcesses())
                    {
                        try
                        {
                            if (p.SessionId == 0) continue; // skip system services
                            IntPtr h = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_SET_QUOTA, false, (uint)p.Id);
                            if (h != IntPtr.Zero)
                            {
                                try { EmptyWorkingSet(h); }
                                finally { CloseHandle(h); }
                            }
                        }
                        catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
                    TrimMemory();

                    var m2 = new MEMORYSTATUSEX();
                    if (GlobalMemoryStatusEx(m2) && availBefore > 0)
                    {
                        long delta = (long)m2.ullAvailPhys - availBefore;
                        res.FreedMB = Math.Max(0, (int)Math.Round(delta / (1024.0 * 1024.0)));
                        res.AfterPercent = (int)m2.dwMemoryLoad;
                    }
                }
                catch { }
            }
            return res;
        }

        public static bool IsFullscreenAppActive(IntPtr ownHwnd, Rectangle? targetMonitorBounds = null)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == ownHwnd) return false;

                uint pid = 0;
                GetWindowThreadProcessId(fg, out pid);
                if (pid == OwnPid) return false;

                var cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" ||
                    c == "Windows.UI.Core.CoreWindow" || c == "XamlExplorerHostIslandWindow")
                    return false;

                if (IsIconic(fg)) return false;

                Rectangle fgScreen = System.Windows.Forms.Screen.FromHandle(fg).Bounds;
                if (targetMonitorBounds.HasValue && fgScreen != targetMonitorBounds.Value)
                    return false;

                RECT r;
                if (GetWindowRect(fg, out r))
                {
                    if (r.Left <= fgScreen.Left && r.Top <= fgScreen.Top &&
                        r.Right >= fgScreen.Right && r.Bottom >= fgScreen.Bottom)
                    {
                        return true;
                    }
                }

                // Secondary check ONLY for true exclusive D3D fullscreen (3), avoiding QUNS_BUSY (2) false locks on Alt+Tab!
                int state;
                if (SHQueryUserNotificationState(out state) == 0 && state == 3)
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static void SendMediaKey(byte vk)
        {
            keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        private const uint SHGFI_ICON = 0x000000100;
        private const uint SHGFI_LARGEICON = 0x000000000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public class DesktopShortcutEntry
        {
            public string Name { get; set; }
            public string FullPath { get; set; }
            public bool IsDirectory { get; set; }
            public bool IsRecycleBin { get; set; }
            public long RecycleBinItems { get; set; }
            public long RecycleBinBytes { get; set; }
            public ImageSource Icon { get; set; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SHQUERYRBINFO
        {
            public int cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHSTOCKICONINFO
        {
            public uint cbSize;
            public IntPtr hIcon;
            public int iSysImageIndex;
            public int iIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szPath;
        }

        private const uint SIID_RECYCLER = 31;
        private const uint SIID_RECYCLERFULL = 32;
        private const uint SHGSI_ICON = 0x000000100;
        private const uint SHGSI_LARGEICON = 0x000000000;

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [DllImport("shell32.dll", SetLastError = false)]
        private static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref SHSTOCKICONINFO psii);

        public static void QueryRecycleBin(out long itemCount, out long totalBytes)
        {
            itemCount = 0;
            totalBytes = 0;
            try
            {
                var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
                if (SHQueryRecycleBin(null, ref info) == 0)
                {
                    itemCount = Math.Max(0, info.i64NumItems);
                    totalBytes = Math.Max(0, info.i64Size);
                }
            }
            catch { }
        }

        public static ImageSource GetRecycleBinIcon(bool isFull)
        {
            string cacheKey = isFull ? "stock::recycler_full" : "stock::recycler_empty";
            ImageSource cached;
            lock (_iconCacheLock)
            {
                if (IconCache.TryGetValue(cacheKey, out cached)) return cached;
            }

            try
            {
                var sii = new SHSTOCKICONINFO { cbSize = (uint)Marshal.SizeOf(typeof(SHSTOCKICONINFO)) };
                int hr = SHGetStockIconInfo(isFull ? SIID_RECYCLERFULL : SIID_RECYCLER, SHGSI_ICON | SHGSI_LARGEICON, ref sii);
                if (hr == 0 && sii.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ico = Icon.FromHandle(sii.hIcon))
                        {
                            var img = ToImageSource(ico);
                            if (img != null)
                            {
                                img.Freeze();
                                CacheIconBounded(cacheKey, img);
                                return img;
                            }
                        }
                    }
                    finally
                    {
                        DestroyIcon(sii.hIcon);
                    }
                }
            }
            catch { }
            return null;
        }

        public static bool IsDesktopObscured(IntPtr barHwnd, IntPtr hudHwnd, Rectangle? monitorBounds = null)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == barHwnd || fg == hudHwnd) return false;
                if (IsIconic(fg)) return false;

                var cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;

                Rectangle bounds = monitorBounds ?? System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                RECT r;
                if (GetWindowRect(fg, out r))
                {
                    var winRect = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                    if (!bounds.IntersectsWith(winRect)) return false;
                    if (r.Width >= (int)(bounds.Width * 0.92) && r.Height >= (int)(bounds.Height * 0.85))
                        return true;
                }
            }
            catch { }
            return false;
        }

        public static bool IsWindowOverlappingBarEdge(IntPtr barHwnd, IntPtr hudHwnd, bool atBottom, int barZonePx, Rectangle? monitorBounds = null)
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == barHwnd || fg == hudHwnd) return false;
                if (IsIconic(fg)) return false;

                uint pid = 0;
                GetWindowThreadProcessId(fg, out pid);
                if (pid == OwnPid) return false;

                var cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "XamlExplorerHostIslandWindow")
                    return false;

                Rectangle bounds = monitorBounds ?? System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                RECT r;
                if (GetWindowRect(fg, out r))
                {
                    if (r.Right <= bounds.Left + 10 || r.Left >= bounds.Right - 10 ||
                        r.Bottom <= bounds.Top + 10 || r.Top >= bounds.Bottom - 10)
                        return false;
                    return atBottom
                        ? (r.Bottom >= bounds.Bottom - barZonePx && r.Top < bounds.Bottom)
                        : (r.Top <= bounds.Top + barZonePx && r.Bottom > bounds.Top);
                }
            }
            catch { }
            return false;
        }

        private static void CacheIconBounded(string key, ImageSource img)
        {
            lock (_iconCacheLock)
            {
                if (IconCache.Count >= 140) IconCache.Clear();
                IconCache[key] = img;
            }
        }

        private static ImageSource ExtractIconFromLocation(string filePath, int iconIndex)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath)) return null;
                filePath = Environment.ExpandEnvironmentVariables(filePath.Trim().Trim('"'));
                if (!File.Exists(filePath)) return null;

                IntPtr[] large = new IntPtr[1];
                uint count = ExtractIconEx(filePath, iconIndex, large, null, 1);
                if (count > 0 && large[0] != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ico = Icon.FromHandle(large[0]))
                        {
                            var img = ToImageSource(ico);
                            if (img != null) { img.Freeze(); return img; }
                        }
                    }
                    finally { DestroyIcon(large[0]); }
                }
            }
            catch { }
            return null;
        }

        private static ImageSource ResolveCleanLnkIcon(string lnkPath)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return null;
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object sc = shellType.InvokeMember("CreateShortcut",
                        System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                    if (sc != null)
                    {
                        try
                        {
                            string iconLoc = (sc.GetType().InvokeMember("IconLocation",
                                System.Reflection.BindingFlags.GetProperty, null, sc, null) as string) ?? "";
                            string targetPath = (sc.GetType().InvokeMember("TargetPath",
                                System.Reflection.BindingFlags.GetProperty, null, sc, null) as string) ?? "";

                            // 1. Try explicit IconLocation (e.g. "C:\...\app.ico,0" or "C:\...\game.exe,0")
                            if (!string.IsNullOrWhiteSpace(iconLoc))
                            {
                                string icFile = iconLoc;
                                int icIdx = 0;
                                int comma = iconLoc.LastIndexOf(',');
                                if (comma > 0)
                                {
                                    icFile = iconLoc.Substring(0, comma).Trim();
                                    int.TryParse(iconLoc.Substring(comma + 1).Trim(), out icIdx);
                                }
                                var fromLoc = ExtractIconFromLocation(icFile, icIdx);
                                if (fromLoc != null) return fromLoc;
                            }

                            // 2. Try resolved TargetPath directly (zero shortcut arrow!)
                            if (!string.IsNullOrWhiteSpace(targetPath))
                            {
                                var fromTarget = ExtractIconFromLocation(targetPath, 0);
                                if (fromTarget != null) return fromTarget;
                            }
                        }
                        finally
                        {
                            try { Marshal.FinalReleaseComObject(sc); } catch { }
                        }
                    }
                }
                finally
                {
                    try { Marshal.FinalReleaseComObject(shell); } catch { }
                }
            }
            catch { }
            return null;
        }

        public static string ResolveShortcutTarget(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return path;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return path;
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object sc = shellType.InvokeMember("CreateShortcut",
                        System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { path });
                    if (sc != null)
                    {
                        try
                        {
                            string target = (sc.GetType().InvokeMember("TargetPath",
                                System.Reflection.BindingFlags.GetProperty, null, sc, null) as string) ?? "";
                            if (!string.IsNullOrWhiteSpace(target) && File.Exists(target)) return target;
                        }
                        finally { try { Marshal.FinalReleaseComObject(sc); } catch { } }
                    }
                }
                finally { try { Marshal.FinalReleaseComObject(shell); } catch { } }
            }
            catch { }
            return path;
        }

        public static ImageSource GetShellIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string cacheKey = "clean::" + path;
            ImageSource cached;
            lock (_iconCacheLock)
            {
                if (IconCache.TryGetValue(cacheKey, out cached)) return cached;
            }

            try
            {
                // For .lnk shortcuts, resolve target/.ico first so there is NO legacy blue shortcut arrow!
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    var cleanLnk = ResolveCleanLnkIcon(path);
                    if (cleanLnk != null)
                    {
                        CacheIconBounded(cacheKey, cleanLnk);
                        return cleanLnk;
                    }
                }

                SHFILEINFO shfi = new SHFILEINFO();
                IntPtr res = SHGetFileInfo(path, 0, ref shfi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), SHGFI_ICON | SHGFI_LARGEICON);
                if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ico = Icon.FromHandle(shfi.hIcon))
                        {
                            var img = ToImageSource(ico);
                            if (img != null)
                            {
                                img.Freeze();
                                CacheIconBounded(cacheKey, img);
                                return img;
                            }
                        }
                    }
                    finally
                    {
                        DestroyIcon(shfi.hIcon);
                    }
                }
            }
            catch { }
            return GetFileIcon(path);
        }

        public static List<DesktopShortcutEntry> GetDesktopShortcutEntries()
        {
            var results = new List<DesktopShortcutEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] dirs = {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            foreach (var dir in dirs)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                try
                {
                    foreach (var entryPath in Directory.EnumerateFileSystemEntries(dir))
                    {
                        string fileName = Path.GetFileName(entryPath);
                        if (string.IsNullOrEmpty(fileName)) continue;
                        if (string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                        try
                        {
                            var attrs = File.GetAttributes(entryPath);
                            if ((attrs & FileAttributes.Hidden) != 0 || (attrs & FileAttributes.System) != 0)
                                continue;
                            bool isDir = (attrs & FileAttributes.Directory) != 0;
                            string displayName = isDir ? fileName : Path.GetFileNameWithoutExtension(fileName);
                            if (string.IsNullOrEmpty(displayName) || !seen.Add(displayName)) continue;

                            results.Add(new DesktopShortcutEntry
                            {
                                Name = displayName,
                                FullPath = entryPath,
                                IsDirectory = isDir,
                                Icon = GetShellIcon(entryPath)
                            });
                        }
                        catch { }
                    }
                }
                catch { }
            }

            results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            // Always include Windows Recycle Bin (virtual shell folder, not present on Desktop filesystem) as first tile
            long rbItems, rbBytes;
            QueryRecycleBin(out rbItems, out rbBytes);
            results.Insert(0, new DesktopShortcutEntry
            {
                Name = "Recycle Bin",
                FullPath = "shell:RecycleBinFolder",
                IsDirectory = true,
                IsRecycleBin = true,
                RecycleBinItems = rbItems,
                RecycleBinBytes = rbBytes,
                Icon = GetRecycleBinIcon(rbItems > 0)
            });

            return results;
        }

        private static readonly object _iconCacheLock = new object();
        private static readonly Dictionary<string, ImageSource> IconCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource GetFileIcon(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            ImageSource cached;
            lock (_iconCacheLock)
            {
                if (IconCache.TryGetValue(path, out cached)) return cached;
            }

            try
            {
                if (!File.Exists(path)) return null;
                // App Execution Aliases in WindowsApps (like wt.exe) have 0 length and return generic icon
                var fi = new FileInfo(path);
                if (fi.Length == 0) return null;
                using (Icon ico = Icon.ExtractAssociatedIcon(path))
                {
                    if (ico != null)
                    {
                        var img = ToImageSource(ico);
                        if (img != null)
                        {
                            img.Freeze();
                            CacheIconBounded(path, img);
                            return img;
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        private static ImageSource ToImageSource(Icon icon)
        {
            try
            {
                using (Bitmap bmp = icon.ToBitmap())
                {
                    IntPtr hBitmap = bmp.GetHbitmap();
                    try
                    {
                        var src = Imaging.CreateBitmapSourceFromHBitmap(
                            hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        return src;
                    }
                    finally
                    {
                        DeleteObject(hBitmap);
                    }
                }
            }
            catch { return null; }
        }

        private static ImageSource GetWindowIcon(IntPtr hwnd, string exePath)
        {
            if (!string.IsNullOrEmpty(exePath))
            {
                var fromFile = GetFileIcon(exePath);
                if (fromFile != null) return fromFile;
            }
            try
            {
                IntPtr hIcon;
                SendMessageTimeout(hwnd, WM_GETICON, new IntPtr(ICON_SMALL2), IntPtr.Zero, 2, 50, out hIcon);
                if (hIcon == IntPtr.Zero)
                    SendMessageTimeout(hwnd, WM_GETICON, new IntPtr(ICON_SMALL), IntPtr.Zero, 2, 50, out hIcon);
                if (hIcon == IntPtr.Zero)
                    hIcon = GetClassLongPtr(hwnd, GCLP_HICONSM);
                if (hIcon == IntPtr.Zero)
                    hIcon = GetClassLongPtr(hwnd, GCLP_HICON);

                if (hIcon != IntPtr.Zero)
                {
                    using (Icon ico = Icon.FromHandle(hIcon))
                    {
                        var img = ToImageSource(ico);
                        if (img != null) { img.Freeze(); return img; }
                    }
                }
            }
            catch { }
            return null;
        }

        private class PidInfo
        {
            public string ProcName;
            public string ExePath;
            public ImageSource Icon;
            public DateTime Stamp;
        }

        private static readonly object _pidCacheLock = new object();
        private static readonly Dictionary<uint, PidInfo> PidCache = new Dictionary<uint, PidInfo>();
        private static readonly uint OwnPid = InitOwnPid();
        private static uint InitOwnPid()
        {
            using (var p = Process.GetCurrentProcess()) return (uint)p.Id;
        }

        private static string GetProcessExePathLimited(uint pid)
        {
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc == IntPtr.Zero) return "";
                var sb = new StringBuilder(512);
                uint sz = (uint)sb.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sb, ref sz))
                    return sb.ToString();
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero) CloseHandle(hProc);
            }
            return "";
        }

        private static PidInfo ResolvePid(uint pid, IntPtr hwnd)
        {
            PidInfo info;
            // Cache per process: avoids opening the process + MainModule + icon lookup every second per window.
            lock (_pidCacheLock)
            {
                if (PidCache.TryGetValue(pid, out info) &&
                    (info.Icon != null || (DateTime.Now - info.Stamp).TotalSeconds < 30))
                    return info;
            }

            info = new PidInfo { ProcName = "", ExePath = "", Stamp = DateTime.Now };
            try
            {
                info.ExePath = GetProcessExePathLimited(pid);
                if (!string.IsNullOrEmpty(info.ExePath))
                    info.ProcName = Path.GetFileNameWithoutExtension(info.ExePath);

                using (var proc = Process.GetProcessById((int)pid))
                {
                    if (string.IsNullOrEmpty(info.ProcName)) info.ProcName = proc.ProcessName;
                    if (string.IsNullOrEmpty(info.ExePath))
                    {
                        try { info.ExePath = proc.MainModule.FileName; } catch { }
                    }
                }
            }
            catch { }
            info.Icon = GetWindowIcon(hwnd, info.ExePath);

            lock (_pidCacheLock)
            {
                if (PidCache.Count > 80) PidCache.Clear();
                PidCache[pid] = info;
            }
            return info;
        }

        public static List<WindowInfo> GetOpenWindows(IntPtr ignoreHwnd)
        {
            var result = new List<WindowInfo>();
            var livePids = new HashSet<uint>();
            IntPtr fg = GetForegroundWindow();
            uint myPid = OwnPid;

            EnumWindows((hwnd, lParam) =>
            {
                if (hwnd == ignoreHwnd) return true;
                if (!IsWindowVisible(hwnd)) return true;

                int len = GetWindowTextLength(hwnd);
                if (len <= 0) return true;

                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

                // Exclude owned windows unless WS_EX_APPWINDOW
                IntPtr owner = GetWindow(hwnd, 4); // GW_OWNER
                if (owner != IntPtr.Zero && (exStyle & WS_EX_APPWINDOW) == 0) return true;

                // Exclude cloaked UWP background windows
                int cloaked = 0;
                DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, sizeof(int));
                if (cloaked != 0) return true;

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == myPid) return true;

                var sb = new StringBuilder(len + 1);
                GetWindowText(hwnd, sb, sb.Capacity);
                string title = sb.ToString();
                if (string.IsNullOrWhiteSpace(title) || title == "Program Manager") return true;

                var cls = new StringBuilder(64);
                GetClassName(hwnd, cls, cls.Capacity);
                string className = cls.ToString();
                if (className == "Windows.UI.Core.CoreWindow" || className == "Shell_TrayWnd") return true;

                livePids.Add(pid);
                var pi = ResolvePid(pid, hwnd);

                Rectangle winBounds = Rectangle.Empty;
                RECT wr;
                if (GetWindowRect(hwnd, out wr))
                    winBounds = new Rectangle(wr.Left, wr.Top, Math.Max(0, wr.Right - wr.Left), Math.Max(0, wr.Bottom - wr.Top));
                string monDev = "";
                try { monDev = System.Windows.Forms.Screen.FromHandle(hwnd).DeviceName ?? ""; } catch { }

                result.Add(new WindowInfo
                {
                    Handle = hwnd,
                    Title = title,
                    ProcessName = pi.ProcName,
                    ExePath = pi.ExePath,
                    IsActive = IsWindowOrOwnedActive(hwnd, fg),
                    IsMinimized = IsIconic(hwnd),
                    Icon = pi.Icon,
                    BoundsPx = winBounds,
                    MonitorDeviceName = monDev
                });

                return result.Count < 30;
            }, IntPtr.Zero);

            // Prune closed processes from PidCache so Windows PID reuse can never show stale app icons/names!
            lock (_pidCacheLock)
            {
                if (PidCache.Count > livePids.Count)
                {
                    var stale = new List<uint>();
                    foreach (var k in PidCache.Keys)
                    {
                        if (!livePids.Contains(k)) stale.Add(k);
                    }
                    for (int i = 0; i < stale.Count; i++) PidCache.Remove(stale[i]);
                }
            }

            return result;
        }

        public static bool IsWindowOrOwnedActive(IntPtr targetHwnd, IntPtr activeFg)
        {
            if (targetHwnd == IntPtr.Zero || activeFg == IntPtr.Zero) return false;
            if (activeFg == targetHwnd) return true;
            try
            {
                if (GetAncestor(activeFg, GA_ROOTOWNER) == targetHwnd) return true;
                if (GetAncestor(activeFg, GA_ROOT) == targetHwnd) return true;
            }
            catch { }
            return false;
        }

        // Restores & focuses even minimized DirectX / Unreal Engine / anti-cheat game windows reliably!
        // Returns true if the window was minimized; false if it was restored/focused.
        public static bool ToggleWindowFocus(IntPtr hwnd, IntPtr previousExternalForeground = default(IntPtr), bool allowMinimize = true)
        {
            if (hwnd == IntPtr.Zero) return false;
            IntPtr fg = GetForegroundWindow();
            bool wasActive = IsWindowOrOwnedActive(hwnd, fg)
                || (previousExternalForeground != IntPtr.Zero && IsWindowOrOwnedActive(hwnd, previousExternalForeground));

            if (allowMinimize && wasActive && !IsIconic(hwnd))
            {
                // Native Windows taskbar minimize path: triggers smooth DWM minimize on Electron/Chrome/UWP/Win32!
                PostMessage(hwnd, WM_SYSCOMMAND, (IntPtr)SC_MINIMIZE, IntPtr.Zero);
                return true;
            }

            // Use SwitchToThisWindow (same Window Manager switch as Alt+Tab / Task View!)
            // plus ShowWindowAsync + AttachThreadInput for stubborn DirectX/Unreal windows.
            uint targetPid;
            uint targetTid = GetWindowThreadProcessId(hwnd, out targetPid);
            uint myTid = GetCurrentThreadId();
            bool attached = false;
            try
            {
                if (targetTid != 0 && targetTid != myTid)
                    attached = AttachThreadInput(myTid, targetTid, true);

                if (IsIconic(hwnd))
                    ShowWindowAsync(hwnd, SW_RESTORE);

                SwitchToThisWindow(hwnd, true);
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
            catch { }
            finally
            {
                if (attached) AttachThreadInput(myTid, targetTid, false);
            }

            return false;
        }
    }

    // Core Audio COM Interop for Master Volume (zero external NuGet needed!)
    public static class AudioController
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int NotImpl1();
            [PreserveSig]
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
            [PreserveSig] int GetChannelCount(out int pnChannelCount);
            [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
            [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float fLevel, ref Guid EventContext);
            [PreserveSig] int GetMasterVolume(out float pfLevel);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl methods
            [PreserveSig] int GetState(out int pRetVal);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string Value, ref Guid EventContext);
            [PreserveSig] int GetGroupingParam(out Guid pRetVal);
            [PreserveSig] int SetGroupingParam(ref Guid Override, ref Guid EventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr NewNotifications);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr NewNotifications);
            // IAudioSessionControl2 methods
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            [PreserveSig] int GetProcessId(out uint pRetVal);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int SessionCount);
            [PreserveSig] int GetSession(int SessionCount, out IAudioSessionControl2 Session);
        }

        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig] int NotImpl1();
            [PreserveSig] int NotImpl2();
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        }

        public class AppAudioSession
        {
            public string AppKey { get; set; }
            public string DisplayName { get; set; }
            public int VolumePercent { get; set; }
            public bool IsMuted { get; set; }
            public bool IsSystemSounds { get; set; }
            public bool IsActive { get; set; }
            public ImageSource Icon { get; set; }
        }

        private static string GetExePathForPid(uint pid)
        {
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc != IntPtr.Zero)
                {
                    var sb = new StringBuilder(1024);
                    uint sz = (uint)sb.Capacity;
                    if (NativeMethods.QueryFullProcessImageName(hProc, 0, sb, ref sz))
                        return sb.ToString();
                }
            }
            catch { }
            finally
            {
                if (hProc != IntPtr.Zero) try { NativeMethods.CloseHandle(hProc); } catch { }
            }
            return null;
        }

        private static string ResolveSessionAppKeyAndName(IAudioSessionControl2 ctl, out string niceName, out string exePath, out bool isSys)
        {
            isSys = false;
            exePath = null;
            niceName = L.T("Aplikasi", "App");
            try
            {
                if (ctl.IsSystemSoundsSession() == 0)
                {
                    isSys = true;
                    niceName = L.T("Suara Sistem", "System Sounds");
                    return "__SYSTEM__";
                }
                uint pid;
                ctl.GetProcessId(out pid);
                if (pid > 0)
                {
                    exePath = GetExePathForPid(pid);
                    if (!string.IsNullOrEmpty(exePath))
                    {
                        string baseName = Path.GetFileNameWithoutExtension(exePath);
                        niceName = FriendlyAppName(baseName);
                        return baseName.ToLowerInvariant();
                    }
                    try
                    {
                        using (var p = Process.GetProcessById((int)pid))
                        {
                            niceName = FriendlyAppName(p.ProcessName);
                            return p.ProcessName.ToLowerInvariant();
                        }
                    }
                    catch { }
                }
                string dn;
                if (ctl.GetDisplayName(out dn) == 0 && !string.IsNullOrWhiteSpace(dn) && !dn.StartsWith("@"))
                {
                    niceName = dn.Trim();
                    return niceName.ToLowerInvariant();
                }
            }
            catch { }
            return null;
        }

        private static string FriendlyAppName(string proc)
        {
            if (string.IsNullOrWhiteSpace(proc)) return "Aplikasi";
            string p = proc.ToLowerInvariant();
            if (p == "chrome") return "Google Chrome";
            if (p == "msedge") return "Microsoft Edge";
            if (p == "firefox") return "Firefox";
            if (p == "spotify") return "Spotify";
            if (p == "discord") return "Discord";
            if (p == "robloxplayerbeta") return "Roblox Player";
            if (p == "projectre-win64-shipping") return "Seven Knights ReBIRTH";
            if (p == "microsoft.media.player") return "Media Player";
            if (p == "vlc") return "VLC Media Player";
            if (proc.Length > 1) return char.ToUpperInvariant(proc[0]) + proc.Substring(1);
            return proc;
        }

        public static List<AppAudioSession> GetActiveAppSessions()
        {
            var map = new Dictionary<string, AppAudioSession>(StringComparer.OrdinalIgnoreCase);
            IMMDeviceEnumerator devEnum = null;
            IMMDevice dev = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator sesEnum = null;
            try
            {
                devEnum = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                if (devEnum.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return new List<AppAudioSession>();
                Guid iid = typeof(IAudioSessionManager2).GUID;
                object obj;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null) return new List<AppAudioSession>();
                mgr = obj as IAudioSessionManager2;
                if (mgr == null) return new List<AppAudioSession>();
                if (mgr.GetSessionEnumerator(out sesEnum) != 0 || sesEnum == null) return new List<AppAudioSession>();

                int count;
                sesEnum.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl2 ctl = null;
                    try
                    {
                        if (sesEnum.GetSession(i, out ctl) != 0 || ctl == null) continue;
                        int state;
                        ctl.GetState(out state);
                        if (state == 2) continue; // AudioSessionStateExpired

                        string niceName, exePath;
                        bool isSys;
                        string key = ResolveSessionAppKeyAndName(ctl, out niceName, out exePath, out isSys);
                        if (string.IsNullOrEmpty(key)) continue;

                        var vol = ctl as ISimpleAudioVolume;
                        if (vol == null) continue;
                        float scalar;
                        bool muted;
                        if (vol.GetMasterVolume(out scalar) != 0) continue;
                        vol.GetMute(out muted);

                        int pct = (int)Math.Round(Math.Max(0, Math.Min(1, scalar)) * 100.0);
                        bool isActive = (state == 1);

                        AppAudioSession existing;
                        if (!map.TryGetValue(key, out existing))
                        {
                            map[key] = new AppAudioSession
                            {
                                AppKey = key,
                                DisplayName = niceName,
                                VolumePercent = pct,
                                IsMuted = muted,
                                IsSystemSounds = isSys,
                                IsActive = isActive,
                                Icon = !string.IsNullOrEmpty(exePath) ? NativeMethods.GetFileIcon(exePath) : null
                            };
                        }
                        else if (isActive && !existing.IsActive)
                        {
                            existing.IsActive = true;
                            existing.VolumePercent = pct;
                            existing.IsMuted = muted;
                        }
                    }
                    catch { }
                    finally
                    {
                        if (ctl != null) try { Marshal.ReleaseComObject(ctl); } catch { }
                    }
                }
            }
            catch { }
            finally
            {
                if (sesEnum != null) try { Marshal.ReleaseComObject(sesEnum); } catch { }
                if (mgr != null) try { Marshal.ReleaseComObject(mgr); } catch { }
                if (dev != null) try { Marshal.ReleaseComObject(dev); } catch { }
                if (devEnum != null) try { Marshal.ReleaseComObject(devEnum); } catch { }
            }

            // Active audio apps first, System Sounds last
            var list = new List<AppAudioSession>(map.Values);
            list.Sort((a, b) =>
            {
                int c = a.IsSystemSounds.CompareTo(b.IsSystemSounds);
                if (c != 0) return c;
                c = b.IsActive.CompareTo(a.IsActive);
                if (c != 0) return c;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        public static void SetAppVolumePercent(string appKey, int percent)
        {
            if (string.IsNullOrEmpty(appKey)) return;
            float scalar = Math.Max(0, Math.Min(100, percent)) / 100f;
            ModifyAppAudio(appKey, (vol, isMuted) =>
            {
                Guid ctx = Guid.Empty;
                vol.SetMasterVolume(scalar, ref ctx);
                if (percent > 0 && isMuted) vol.SetMute(false, ref ctx);
            });
        }

        public static void ToggleAppMute(string appKey)
        {
            if (string.IsNullOrEmpty(appKey)) return;
            ModifyAppAudio(appKey, (vol, isMuted) =>
            {
                Guid ctx = Guid.Empty;
                vol.SetMute(!isMuted, ref ctx);
            });
        }

        private static void ModifyAppAudio(string appKey, Action<ISimpleAudioVolume, bool> action)
        {
            IMMDeviceEnumerator devEnum = null;
            IMMDevice dev = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator sesEnum = null;
            try
            {
                devEnum = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                if (devEnum.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return;
                Guid iid = typeof(IAudioSessionManager2).GUID;
                object obj;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null) return;
                mgr = obj as IAudioSessionManager2;
                if (mgr == null || mgr.GetSessionEnumerator(out sesEnum) != 0 || sesEnum == null) return;

                int count;
                sesEnum.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl2 ctl = null;
                    try
                    {
                        if (sesEnum.GetSession(i, out ctl) != 0 || ctl == null) continue;
                        string niceName, exePath;
                        bool isSys;
                        string key = ResolveSessionAppKeyAndName(ctl, out niceName, out exePath, out isSys);
                        if (!string.Equals(key, appKey, StringComparison.OrdinalIgnoreCase)) continue;

                        var vol = ctl as ISimpleAudioVolume;
                        if (vol == null) continue;
                        bool muted;
                        vol.GetMute(out muted);
                        action(vol, muted);
                    }
                    catch { }
                    finally
                    {
                        if (ctl != null) try { Marshal.ReleaseComObject(ctl); } catch { }
                    }
                }
            }
            catch { }
            finally
            {
                if (sesEnum != null) try { Marshal.ReleaseComObject(sesEnum); } catch { }
                if (mgr != null) try { Marshal.ReleaseComObject(mgr); } catch { }
                if (dev != null) try { Marshal.ReleaseComObject(dev); } catch { }
                if (devEnum != null) try { Marshal.ReleaseComObject(devEnum); } catch { }
            }
        }

        private static readonly object _audioLock = new object();
        private static IAudioEndpointVolume _cachedEndpoint;
        private static IAudioEndpointVolume _cachedMicEndpoint;
        private static DateTime _cachedEndpointAt = DateTime.MinValue;

        private static IAudioEndpointVolume GetEndpoint(bool capture = false)
        {
            lock (_audioLock)
            {
                // Re-resolve default endpoint every 5s so plugging in headphones / Bluetooth earbuds switches seamlessly!
                if ((DateTime.UtcNow - _cachedEndpointAt).TotalSeconds > 5.0)
                {
                    ResetAudioCache();
                    _cachedEndpointAt = DateTime.UtcNow;
                }
                if (!capture && _cachedEndpoint != null) return _cachedEndpoint;
                if (capture && _cachedMicEndpoint != null) return _cachedMicEndpoint;
                IMMDeviceEnumerator enumerator = null;
                IMMDevice dev = null;
                try
                {
                    enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumeratorCom());
                    // dataFlow: 0 = eRender (Speakers), 1 = eCapture (Microphone)
                    if (enumerator.GetDefaultAudioEndpoint(capture ? 1 : 0, 1, out dev) != 0 || dev == null) return null;
                    Guid iid = typeof(IAudioEndpointVolume).GUID;
                    object obj;
                    if (dev.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0) return null;
                    var ep = obj as IAudioEndpointVolume;
                    if (capture) _cachedMicEndpoint = ep;
                    else _cachedEndpoint = ep;
                    return ep;
                }
                catch
                {
                    return null;
                }
                finally
                {
                    if (dev != null) try { Marshal.ReleaseComObject(dev); } catch { }
                    if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
                }
            }
        }

        public static void ResetAudioCache()
        {
            lock (_audioLock)
            {
                if (_cachedEndpoint != null)
                {
                    try { Marshal.ReleaseComObject(_cachedEndpoint); } catch { }
                    _cachedEndpoint = null;
                }
                if (_cachedMicEndpoint != null)
                {
                    try { Marshal.ReleaseComObject(_cachedMicEndpoint); } catch { }
                    _cachedMicEndpoint = null;
                }
            }
        }

        public static bool IsMicMuted()
        {
            lock (_audioLock)
            {
                try
                {
                    var ep = GetEndpoint(true);
                    if (ep == null) return false;
                    bool muted;
                    int hr = ep.GetMute(out muted);
                    if (hr != 0) { ResetAudioCache(); return false; }
                    return muted;
                }
                catch { ResetAudioCache(); return false; }
            }
        }

        public static void ToggleMicMute()
        {
            lock (_audioLock)
            {
                try
                {
                    var ep = GetEndpoint(true);
                    if (ep == null) return;
                    bool muted;
                    ep.GetMute(out muted);
                    Guid ctx = Guid.Empty;
                    ep.SetMute(!muted, ref ctx);
                }
                catch { ResetAudioCache(); }
            }
        }

        public static int GetVolumePercent()
        {
            lock (_audioLock)
            {
                try
                {
                    var ep = GetEndpoint();
                    if (ep == null) return 0;
                    float scalar;
                    int hr = ep.GetMasterVolumeLevelScalar(out scalar);
                    if (hr != 0) { ResetAudioCache(); return 0; }
                    return (int)Math.Round(scalar * 100f);
                }
                catch { ResetAudioCache(); return 0; }
            }
        }

        public static bool IsMuted()
        {
            lock (_audioLock)
            {
                try
                {
                    var ep = GetEndpoint();
                    if (ep == null) return false;
                    bool muted;
                    int hr = ep.GetMute(out muted);
                    if (hr != 0) { ResetAudioCache(); return false; }
                    return muted;
                }
                catch { ResetAudioCache(); return false; }
            }
        }

        public static void SetVolumePercent(int pct)
        {
            lock (_audioLock)
            {
                try
                {
                    if (pct < 0) pct = 0;
                    if (pct > 100) pct = 100;
                    var ep = GetEndpoint();
                    if (ep == null) return;
                    Guid ctx = Guid.Empty;
                    ep.SetMasterVolumeLevelScalar(pct / 100f, ref ctx);
                    if (pct > 0) ep.SetMute(false, ref ctx);
                }
                catch { ResetAudioCache(); }
            }
        }

        public static void ToggleMute()
        {
            lock (_audioLock)
            {
                try
                {
                    var ep = GetEndpoint();
                    if (ep == null) return;
                    bool muted;
                    ep.GetMute(out muted);
                    Guid ctx = Guid.Empty;
                    ep.SetMute(!muted, ref ctx);
                }
                catch { ResetAudioCache(); }
            }
        }
    }
}
