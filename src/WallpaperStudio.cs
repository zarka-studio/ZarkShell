using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace AuraBar
{
    public class StudioThemePreset
    {
        public string Id;
        public string Name;
        public string PreviewHex;
        public string BarTheme;
        public string AccentHex;
        public int OpacityPercent;
        public int HudOpacityPercent;
        public bool IsArtwork;
    }

    /// <summary>
    /// 1-Click Theme & Wallpaper Studio:
    /// Generates silky dithered 1920x1080 minimalist wallpapers + 4 rich illustrated scenic artworks
    /// (Senja Pegunungan, Aurora Malam, Sakura Pagi, Neon Horizon) or applies any custom image
    /// across ALL Windows 11 Virtual Desktops + Lock Screen simultaneously.
    /// </summary>
    public static class WallpaperStudio
    {
        public static readonly StudioThemePreset[] Presets = new[]
        {
            new StudioThemePreset { Id = "obsidian",   Name = "Obsidian Glass",  PreviewHex = "#121828", BarTheme = "DarkGlass",       AccentHex = "#3568DC", OpacityPercent = 48, HudOpacityPercent = 56, IsArtwork = false },
            new StudioThemePreset { Id = "mist",       Name = "Soft Mist Glass", PreviewHex = "#DCE3EC", BarTheme = "LightGlass",      AccentHex = "#2563EB", OpacityPercent = 56, HudOpacityPercent = 56, IsArtwork = false },
            new StudioThemePreset { Id = "oled",       Name = "OLED Pitch",      PreviewHex = "#08090E", BarTheme = "OledPitch",       AccentHex = "#38BDF8", OpacityPercent = 95, HudOpacityPercent = 90, IsArtwork = false },
            new StudioThemePreset { Id = "paper",      Name = "Warm Paper",      PreviewHex = "#EFE9DC", BarTheme = "WarmPaper",       AccentHex = "#C2410C", OpacityPercent = 95, HudOpacityPercent = 90, IsArtwork = false },
            new StudioThemePreset { Id = "catppuccin", Name = "Catppuccin",      PreviewHex = "#1E1E2E", BarTheme = "CatppuccinMocha", AccentHex = "#CBA6F7", OpacityPercent = 95, HudOpacityPercent = 90, IsArtwork = false },
            new StudioThemePreset { Id = "nord",       Name = "Nord Frost",      PreviewHex = "#2E3440", BarTheme = "NordFrost",       AccentHex = "#88C0D0", OpacityPercent = 95, HudOpacityPercent = 90, IsArtwork = false }
        };

        public static readonly StudioThemePreset[] ArtworkPresets = new[]
        {
            new StudioThemePreset { Id = "sunset_peaks", Name = "Senja Pegunungan", PreviewHex = "#D95D39", BarTheme = "DarkGlass",  AccentHex = "#F97316", OpacityPercent = 42, HudOpacityPercent = 24, IsArtwork = true },
            new StudioThemePreset { Id = "aurora_night", Name = "Aurora Malam",     PreviewHex = "#0F3D3E", BarTheme = "DarkGlass",  AccentHex = "#2DD4BF", OpacityPercent = 42, HudOpacityPercent = 24, IsArtwork = true },
            new StudioThemePreset { Id = "sakura_mist",  Name = "Sakura Pagi",      PreviewHex = "#F3C6D4", BarTheme = "LightGlass", AccentHex = "#EC4899", OpacityPercent = 46, HudOpacityPercent = 28, IsArtwork = true },
            new StudioThemePreset { Id = "cyber_grid",   Name = "Neon Horizon",     PreviewHex = "#180B2E", BarTheme = "CyberNeon",  AccentHex = "#06B6D4", OpacityPercent = 82, HudOpacityPercent = 26, IsArtwork = true }
        };

        public static StudioThemePreset[] GetAllPresets()
        {
            var all = new StudioThemePreset[Presets.Length + ArtworkPresets.Length];
            Array.Copy(Presets, 0, all, 0, Presets.Length);
            Array.Copy(ArtworkPresets, 0, all, Presets.Length, ArtworkPresets.Length);
            return all;
        }

        private static readonly string WallpaperDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ZarkaShell", "wallpapers");

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        public static void GetPrimaryScreenPhysicalSize(out int width, out int height)
        {
            width = 1920;
            height = 1080;
            try
            {
                int cx = GetSystemMetrics(0);
                int cy = GetSystemMetrics(1);
                if (cx >= 640 && cy >= 480) { width = cx; height = cy; return; }
                var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                if (b.Width >= 640 && b.Height >= 480) { width = b.Width; height = b.Height; }
            }
            catch { }
        }

        private static bool TryReadPngDimensions(string path, out int w, out int h)
        {
            w = 0; h = 0;
            try
            {
                if (!File.Exists(path)) return false;
                var fi = new FileInfo(path);
                if (fi.Length < 10000) return false;
                byte[] hdr = new byte[24];
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Read(hdr, 0, 24) < 24) return false;
                }
                if (hdr[0] != 0x89 || hdr[1] != 0x50 || hdr[2] != 0x4E || hdr[3] != 0x47) return false;
                w = (hdr[16] << 24) | (hdr[17] << 16) | (hdr[18] << 8) | hdr[19];
                h = (hdr[20] << 24) | (hdr[21] << 16) | (hdr[22] << 8) | hdr[23];
                return w > 0 && h > 0;
            }
            catch { return false; }
        }

        public static void GetBestRenderPhysicalSize(out int width, out int height)
        {
            GetPrimaryScreenPhysicalSize(out width, out height);
            try
            {
                foreach (var sc in MonitorManager.GetAllScreens())
                {
                    if (sc.BoundsPx.Width > width) width = sc.BoundsPx.Width;
                    if (sc.BoundsPx.Height > height) height = sc.BoundsPx.Height;
                }
            }
            catch { }
            width = Math.Max(640, Math.Min(3840, width));
            height = Math.Max(480, Math.Min(2160, height));
        }

        public static string EnsurePresetWallpaperFile(string presetId)
        {
            Directory.CreateDirectory(WallpaperDir);
            string outPath = Path.Combine(WallpaperDir, "studio_" + presetId + ".png");
            int targetW, targetH;
            GetBestRenderPhysicalSize(out targetW, out targetH);
            int curW, curH;
            if (TryReadPngDimensions(outPath, out curW, out curH) && curW == targetW && curH == targetH)
                return outPath;

            GeneratePresetBitmap(presetId, outPath, targetW, targetH);
            return outPath;
        }

        public static void RefreshStudioWallpaperForCurrentScreen(AppConfig cfg)
        {
            if (cfg == null) return;
            try
            {
                string activeId = null;
                foreach (var p in GetAllPresets())
                {
                    if (string.Equals(p.Name, cfg.AccentName, StringComparison.OrdinalIgnoreCase))
                    {
                        activeId = p.Id;
                        break;
                    }
                }
                if (string.IsNullOrEmpty(activeId))
                {
                    string curWp = NativeMethods.GetWallpaperPath();
                    if (!string.IsNullOrEmpty(curWp))
                    {
                        string fn = Path.GetFileName(curWp);
                        if (fn.StartsWith("studio_", StringComparison.OrdinalIgnoreCase) && fn.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                            activeId = fn.Substring(7, fn.Length - 11);
                    }
                }
                if (!string.IsNullOrEmpty(activeId))
                {
                    string outPath = Path.Combine(WallpaperDir, "studio_" + activeId + ".png");
                    int targetW, targetH;
                    GetBestRenderPhysicalSize(out targetW, out targetH);
                    int curW, curH;
                    if (!TryReadPngDimensions(outPath, out curW, out curH) || curW != targetW || curH != targetH)
                    {
                        GeneratePresetBitmap(activeId, outPath, targetW, targetH);
                        ApplyWallpaperEverywhere(outPath, cfg.WallpaperFitMode);
                    }
                }
            }
            catch { }
        }

        private static void GeneratePresetBitmap(string presetId, string outPath, int w, int h)
        {
            if (presetId == "sunset_peaks" || presetId == "aurora_night" || presetId == "sakura_mist" || presetId == "cyber_grid")
            {
                GenerateScenicArtwork(presetId, outPath, w, h);
                return;
            }

            using (var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                int stride = bd.Stride;
                byte[] buf = new byte[stride * h];
                uint seed = 0x9E3779B9;

                for (int y = 0; y < h; y++)
                {
                    double ny = (double)y / (h - 1);
                    int row = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        double nx = (double)x / (w - 1);
                        double diag = 0.55 * nx + 0.45 * ny;
                        double sinD = Math.Sin(diag * Math.PI);
                        double r, g, b;

                        if (presetId == "studio")
                        {
                            // Warm Charcoal & Amber Studio
                            r = 16.0 + 14.0 * sinD;
                            g = 13.0 + 10.0 * sinD;
                            b = 11.0 + 7.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.15, 0.16, 1.3, 1.0, 0.20);
                            double g2 = Gauss(nx, ny, 0.85, 0.86, 1.2, 1.0, 0.22);
                            r += g1 * 72.0 + g2 * 56.0;
                            g += g1 * 42.0 + g2 * 26.0;
                            b += g1 * 12.0 + g2 * 16.0;
                        }
                        else if (presetId == "midnight")
                        {
                            // Midnight Indigo Mesh
                            r = 9.0 + 14.0 * sinD;
                            g = 15.0 + 18.0 * sinD;
                            b = 34.0 + 30.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.16, 0.18, 1.3, 1.0, 0.20);
                            double g2 = Gauss(nx, ny, 0.84, 0.82, 1.2, 1.0, 0.24);
                            r += g1 * 14.0 + g2 * 44.0;
                            g += g1 * 64.0 + g2 * 22.0;
                            b += g1 * 92.0 + g2 * 82.0;
                        }
                        else if (presetId == "oled")
                        {
                            // OLED Pitch Minimal Matte
                            r = 5.0 + 4.0 * sinD;
                            g = 6.0 + 5.0 * sinD;
                            b = 9.0 + 8.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.50, 0.45, 1.1, 1.1, 0.30);
                            r += g1 * 10.0;
                            g += g1 * 14.0;
                            b += g1 * 24.0;
                        }
                        else if (presetId == "paper")
                        {
                            // Warm Paper Editorial Cream
                            r = 236.0 + 10.0 * sinD;
                            g = 229.0 + 9.0 * sinD;
                            b = 215.0 + 8.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.20, 0.18, 1.2, 1.0, 0.26);
                            double g2 = Gauss(nx, ny, 0.82, 0.85, 1.2, 1.0, 0.28);
                            r += g1 * 6.0 - g2 * 6.0;
                            g += g1 * 3.0 - g2 * 8.0;
                            b -= g1 * 4.0 + g2 * 10.0;
                        }
                        else if (presetId == "catppuccin")
                        {
                            // Catppuccin Mocha Crust/Base with subtle mauve & sapphire aura
                            r = 22.0 + 9.0 * sinD;
                            g = 22.0 + 9.0 * sinD;
                            b = 34.0 + 13.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.18, 0.20, 1.3, 1.0, 0.22);
                            double g2 = Gauss(nx, ny, 0.84, 0.84, 1.2, 1.0, 0.24);
                            r += g1 * 38.0 + g2 * 18.0;
                            g += g1 * 26.0 + g2 * 30.0;
                            b += g1 * 56.0 + g2 * 52.0;
                        }
                        else if (presetId == "nord")
                        {
                            // Nord Polar Night with subtle Arctic Frost glow
                            r = 34.0 + 12.0 * sinD;
                            g = 40.0 + 14.0 * sinD;
                            b = 50.0 + 16.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.16, 0.18, 1.3, 1.0, 0.22);
                            double g2 = Gauss(nx, ny, 0.84, 0.84, 1.2, 1.0, 0.26);
                            r += g1 * 18.0 + g2 * 12.0;
                            g += g1 * 42.0 + g2 * 24.0;
                            b += g1 * 54.0 + g2 * 40.0;
                        }
                        else if (presetId == "mist")
                        {
                            // Soft Mist Light Minimal
                            r = 216.0 + 22.0 * sinD;
                            g = 223.0 + 18.0 * sinD;
                            b = 234.0 + 14.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.18, 0.16, 1.3, 1.0, 0.22);
                            double g2 = Gauss(nx, ny, 0.82, 0.84, 1.2, 1.0, 0.24);
                            r -= g1 * 12.0;
                            g -= g1 * 4.0;
                            b += g1 * 10.0 + g2 * 8.0;
                        }
                        else
                        {
                            // Obsidian Matte (default)
                            r = 9.0 + 8.0 * sinD;
                            g = 11.0 + 10.0 * sinD;
                            b = 16.0 + 16.0 * sinD;
                            double g1 = Gauss(nx, ny, 0.14, 0.16, 1.35, 1.0, 0.18);
                            double g2 = Gauss(nx, ny, 0.86, 0.88, 1.25, 1.0, 0.22);
                            double g3 = Gauss(nx, ny, 0.50, 0.96, 1.10, 2.2, 0.25);
                            r += g1 * 18.0 + g2 * 28.0 + g3 * 12.0;
                            g += g1 * 38.0 + g2 * 24.0 + g3 * 22.0;
                            b += g1 * 78.0 + g2 * 66.0 + g3 * 42.0;
                        }

                        seed = seed * 1664525u + 1013904223u;
                        double dither = ((seed >> 24) / 255.0 - 0.5) * 1.5;

                        int ri = Clamp((int)Math.Round(r + dither));
                        int gi = Clamp((int)Math.Round(g + dither));
                        int bi = Clamp((int)Math.Round(b + dither));

                        int idx = row + x * 3;
                        buf[idx] = (byte)bi;
                        buf[idx + 1] = (byte)gi;
                        buf[idx + 2] = (byte)ri;
                    }
                }

                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
                bmp.UnlockBits(bd);
                bmp.Save(outPath, ImageFormat.Png);
            }
        }

        private static double Gauss(double nx, double ny, double cx, double cy, double sx, double sy, double spread)
        {
            double dx = (nx - cx) * sx;
            double dy = (ny - cy) * sy;
            return Math.Exp(-(dx * dx + dy * dy) / spread);
        }

        private static void DrawRadialGlow(Graphics g, float cx, float cy, float rx, float ry, Color centerColor, float focusScale = 0.25f)
        {
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterPoint = new PointF(cx, cy);
                    pgb.CenterColor = centerColor;
                    pgb.SurroundColors = new[] { Color.FromArgb(0, centerColor.R, centerColor.G, centerColor.B) };
                    pgb.FocusScales = new PointF(focusScale, focusScale);
                    g.FillPath(pgb, gp);
                }
            }
        }

        private static void GenerateScenicArtwork(string id, string outPath, int w, int h)
        {
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                var rng = new Random(id.GetHashCode() & 0x7FFFFFFF);
                float sc = Math.Max(0.55f, Math.Min(w / 1920f, h / 1080f));

                if (id == "sunset_peaks")
                {
                    // Warm Sunset Sky Gradient
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(20, 16, 44), Color.FromArgb(250, 160, 90), 90f))
                    {
                        var cb = new ColorBlend(5)
                        {
                            Colors = new[] {
                                Color.FromArgb(14, 14, 38),
                                Color.FromArgb(52, 24, 66),
                                Color.FromArgb(148, 52, 74),
                                Color.FromArgb(234, 108, 76),
                                Color.FromArgb(254, 186, 106)
                            },
                            Positions = new[] { 0.0f, 0.28f, 0.52f, 0.72f, 1.0f }
                        };
                        sky.InterpolationColors = cb;
                        g.FillRectangle(sky, 0, 0, w, h);
                    }
                    // Faint dusk stars at upper sky
                    for (int i = 0; i < 110; i++)
                    {
                        float sx = (float)(rng.NextDouble() * w);
                        float sy = (float)(rng.NextDouble() * h * 0.36);
                        int a = rng.Next(40, 155);
                        float sr = (float)((1.0 + rng.NextDouble() * 1.8) * sc);
                        using (var sb = new SolidBrush(Color.FromArgb(a, 255, 244, 228))) g.FillEllipse(sb, sx, sy, sr, sr);
                    }
                    // Silky smooth radial sunset bloom (zero stepped rings!)
                    float sunX = w * 0.34f, sunY = h * 0.48f, sunR = h * 0.135f;
                    DrawRadialGlow(g, sunX, sunY, sunR * 5.2f, sunR * 3.6f, Color.FromArgb(115, 255, 160, 92), 0.08f);
                    DrawRadialGlow(g, sunX, sunY, sunR * 2.4f, sunR * 2.4f, Color.FromArgb(155, 255, 220, 145), 0.15f);
                    using (var sunB = new LinearGradientBrush(new RectangleF(sunX - sunR, sunY - sunR, sunR * 2, sunR * 2),
                        Color.FromArgb(255, 255, 244, 188), Color.FromArgb(255, 255, 128, 78), 90f))
                        g.FillEllipse(sunB, sunX - sunR, sunY - sunR, sunR * 2, sunR * 2);

                    // 4 Atmospheric Mountain Ranges with subtle mist depth
                    DrawMountainLayer(g, w, h, 0.58f, 0.17f, 7, 11, Color.FromArgb(245, 108, 46, 78), Color.FromArgb(245, 62, 28, 56));
                    DrawRadialGlow(g, sunX, h * 0.62f, w * 0.45f, h * 0.14f, Color.FromArgb(55, 255, 155, 98), 0.1f);
                    DrawMountainLayer(g, w, h, 0.68f, 0.14f, 6, 23, Color.FromArgb(250, 62, 26, 56), Color.FromArgb(250, 34, 16, 40));
                    DrawMountainLayer(g, w, h, 0.77f, 0.11f, 8, 37, Color.FromArgb(255, 34, 16, 38), Color.FromArgb(255, 18, 10, 26));
                    DrawMountainLayer(g, w, h, 0.87f, 0.07f, 9, 53, Color.FromArgb(255, 16, 10, 22), Color.FromArgb(255, 9, 6, 16));

                    // Soft Lake Horizon Reflection with sun shimmer column
                    int lakeY = (int)(h * 0.875);
                    using (var lake = new LinearGradientBrush(new Rectangle(0, lakeY, w, h - lakeY + 2),
                        Color.FromArgb(255, 36, 18, 36), Color.FromArgb(255, 10, 8, 18), 90f))
                        g.FillRectangle(lake, 0, lakeY, w, h - lakeY + 2);
                    DrawRadialGlow(g, sunX, lakeY + 12, sunR * 2.8f, h * 0.08f, Color.FromArgb(140, 255, 175, 108), 0.12f);
                    for (int r = 0; r < 14; r++)
                    {
                        float ry = lakeY + (8f + r * 8.5f) * sc;
                        float rw = sunR * (1.8f - r * 0.09f);
                        if (rw <= 12f * sc) break;
                        using (var rp = new SolidBrush(Color.FromArgb(Math.Max(18, 115 - r * 7), 255, 205, 138)))
                            g.FillRectangle(rp, sunX - rw * 0.5f + (float)Math.Sin(r * 2.1) * 14f * sc, ry, rw, Math.Max(1.2f, 2.2f * sc));
                    }
                }
                else if (id == "aurora_night")
                {
                    // Deep Arctic Night Sky
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(5, 10, 22), Color.FromArgb(12, 32, 50), 90f))
                        g.FillRectangle(sky, 0, 0, w, h);

                    // Ambient Aurora Sky Glow
                    DrawRadialGlow(g, w * 0.45f, h * 0.30f, w * 0.55f, h * 0.36f, Color.FromArgb(65, 20, 184, 166), 0.1f);
                    DrawRadialGlow(g, w * 0.72f, h * 0.40f, w * 0.40f, h * 0.28f, Color.FromArgb(48, 124, 58, 237), 0.1f);

                    // Crisp Starfield
                    for (int i = 0; i < 240; i++)
                    {
                        float sx = (float)(rng.NextDouble() * w);
                        float sy = (float)(rng.NextDouble() * h * 0.68);
                        float sr = (float)((0.9 + rng.NextDouble() * 2.1) * sc);
                        int a = rng.Next(70, 235);
                        using (var sb = new SolidBrush(Color.FromArgb(a, 226, 244, 255))) g.FillEllipse(sb, sx, sy, sr, sr);
                    }

                    // Silky Vertical Curtain Aurora Borealis Waves
                    DrawAuroraCurtain(g, w, h, 0.28f, 0.22f, Color.FromArgb(135, 45, 212, 191), Color.FromArgb(80, 16, 185, 129), 0.7f);
                    DrawAuroraCurtain(g, w, h, 0.36f, 0.20f, Color.FromArgb(110, 56, 189, 248), Color.FromArgb(65, 139, 92, 246), 2.3f);
                    DrawAuroraCurtain(g, w, h, 0.43f, 0.16f, Color.FromArgb(85, 167, 139, 250), Color.FromArgb(50, 45, 212, 191), 4.1f);

                    // Silky Moon Glow (zero hard edge ring!)
                    float mx = w * 0.77f, my = h * 0.21f, mr = 36f * sc;
                    DrawRadialGlow(g, mx, my, mr * 5.8f, mr * 5.8f, Color.FromArgb(72, 186, 230, 253), 0.08f);
                    DrawRadialGlow(g, mx, my, mr * 2.2f, mr * 2.2f, Color.FromArgb(115, 224, 242, 254), 0.18f);
                    using (var mb = new SolidBrush(Color.FromArgb(245, 240, 250, 255))) g.FillEllipse(mb, mx - mr, my - mr, mr * 2, mr * 2);

                    // Layered Arctic Mountains with subtle moonlit ridge tops
                    DrawMountainLayer(g, w, h, 0.66f, 0.17f, 7, 17, Color.FromArgb(248, 22, 42, 62), Color.FromArgb(250, 10, 20, 34));
                    DrawMountainLayer(g, w, h, 0.77f, 0.12f, 8, 31, Color.FromArgb(252, 12, 24, 38), Color.FromArgb(255, 7, 14, 24));
                    DrawMountainLayer(g, w, h, 0.89f, 0.06f, 12, 61, Color.FromArgb(255, 7, 12, 22), Color.FromArgb(255, 4, 7, 14));
                }
                else if (id == "sakura_mist")
                {
                    // Soft Pastel Dawn Sky
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(212, 228, 252), Color.FromArgb(252, 212, 226), 90f))
                    {
                        var cb = new ColorBlend(3)
                        {
                            Colors = new[] { Color.FromArgb(204, 224, 250), Color.FromArgb(246, 230, 240), Color.FromArgb(252, 208, 224) },
                            Positions = new[] { 0.0f, 0.52f, 1.0f }
                        };
                        sky.InterpolationColors = cb;
                        g.FillRectangle(sky, 0, 0, w, h);
                    }
                    // Silky Morning Sun Bloom
                    float sx = w * 0.28f, sy = h * 0.30f, sr = h * 0.115f;
                    DrawRadialGlow(g, sx, sy, sr * 4.2f, sr * 3.8f, Color.FromArgb(135, 255, 250, 246), 0.12f);
                    using (var sb = new SolidBrush(Color.FromArgb(245, 255, 252, 248))) g.FillEllipse(sb, sx - sr, sy - sr, sr * 2, sr * 2);

                    // Graceful Curved Mt. Fuji Silhouette
                    using (var fuji = new GraphicsPath())
                    {
                        fuji.StartFigure();
                        fuji.AddBezier(
                            new PointF(w * 0.16f, h),
                            new PointF(w * 0.34f, h * 0.84f),
                            new PointF(w * 0.42f, h * 0.62f),
                            new PointF(w * 0.46f, h * 0.45f));
                        fuji.AddLine(new PointF(w * 0.46f, h * 0.45f), new PointF(w * 0.54f, h * 0.45f));
                        fuji.AddBezier(
                            new PointF(w * 0.54f, h * 0.45f),
                            new PointF(w * 0.58f, h * 0.62f),
                            new PointF(w * 0.66f, h * 0.84f),
                            new PointF(w * 0.84f, h));
                        fuji.CloseFigure();
                        using (var fb = new LinearGradientBrush(new Rectangle(0, (int)(h * 0.44), w, (int)(h * 0.56)),
                            Color.FromArgb(235, 134, 150, 192), Color.FromArgb(242, 198, 176, 206), 90f))
                            g.FillPath(fb, fuji);
                    }
                    // Natural jagged snow cap
                    using (var cap = new GraphicsPath())
                    {
                        cap.AddPolygon(new[] {
                            new PointF(w * 0.46f, h * 0.45f),
                            new PointF(w * 0.54f, h * 0.45f),
                            new PointF(w * 0.575f, h * 0.555f),
                            new PointF(w * 0.545f, h * 0.53f),
                            new PointF(w * 0.515f, h * 0.565f),
                            new PointF(w * 0.488f, h * 0.535f),
                            new PointF(w * 0.458f, h * 0.56f),
                            new PointF(w * 0.425f, h * 0.55f)
                        });
                        using (var cb = new SolidBrush(Color.FromArgb(242, 255, 253, 255))) g.FillPath(cb, cap);
                    }

                    // Soft Morning Mist Band at base of Fuji
                    DrawRadialGlow(g, w * 0.50f, h * 0.72f, w * 0.65f, h * 0.16f, Color.FromArgb(145, 255, 245, 250), 0.25f);

                    // Gentle Misty Hills
                    DrawMountainLayer(g, w, h, 0.74f, 0.09f, 6, 41, Color.FromArgb(205, 214, 180, 208), Color.FromArgb(225, 192, 160, 194));
                    DrawMountainLayer(g, w, h, 0.86f, 0.07f, 7, 73, Color.FromArgb(228, 182, 148, 184), Color.FromArgb(245, 152, 122, 162));

                    // Delicate Top-Right Sakura Branch & Blossoms Framing
                    using (var branchPen = new Pen(Color.FromArgb(175, 118, 76, 98), 7f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawBezier(branchPen, new PointF(w + 20 * sc, h * 0.06f), new PointF(w * 0.88f, h * 0.12f), new PointF(w * 0.80f, h * 0.17f), new PointF(w * 0.72f, h * 0.14f));
                        branchPen.Width = 4f * sc;
                        g.DrawBezier(branchPen, new PointF(w * 0.86f, h * 0.12f), new PointF(w * 0.83f, h * 0.20f), new PointF(w * 0.80f, h * 0.24f), new PointF(w * 0.77f, h * 0.27f));
                    }
                    float[,] clusterPts = { { 0.94f, 0.08f }, { 0.89f, 0.11f }, { 0.84f, 0.14f }, { 0.79f, 0.16f }, { 0.74f, 0.14f }, { 0.83f, 0.20f }, { 0.79f, 0.25f } };
                    for (int c = 0; c < clusterPts.GetLength(0); c++)
                    {
                        float bx = w * clusterPts[c, 0], by = h * clusterPts[c, 1];
                        for (int b = 0; b < 7; b++)
                        {
                            float ox = (float)((rng.NextDouble() - 0.5) * 46 * sc);
                            float oy = (float)((rng.NextDouble() - 0.5) * 34 * sc);
                            float br = (float)((12 + rng.NextDouble() * 14) * sc);
                            using (var bb = new SolidBrush(Color.FromArgb(rng.Next(155, 230), 252, rng.Next(178, 210), rng.Next(202, 228))))
                                g.FillEllipse(bb, bx + ox - br / 2f, by + oy - br / 2f, br, br);
                        }
                    }

                    // Drifting Sakura Petals
                    for (int i = 0; i < 65; i++)
                    {
                        float px = (float)(rng.NextDouble() * w);
                        float py = (float)(rng.NextDouble() * h * 0.88);
                        float pw = (float)((7 + rng.NextDouble() * 11) * sc);
                        float ph = pw * 0.52f;
                        float ang = (float)(rng.NextDouble() * 360);
                        int a = rng.Next(120, 220);
                        var state = g.Save();
                        g.TranslateTransform(px, py);
                        g.RotateTransform(ang);
                        using (var pb = new SolidBrush(Color.FromArgb(a, 244, 148, 186)))
                            g.FillEllipse(pb, -pw / 2f, -ph / 2f, pw, ph);
                        g.Restore(state);
                    }
                }
                else // cyber_grid — Neon Synthwave Horizon
                {
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, (int)(h * 0.64)), Color.FromArgb(7, 5, 22), Color.FromArgb(58, 14, 82), 90f))
                        g.FillRectangle(sky, 0, 0, w, (int)(h * 0.64));
                    using (var ground = new LinearGradientBrush(new Rectangle(0, (int)(h * 0.61), w, (int)(h * 0.40)), Color.FromArgb(26, 9, 48), Color.FromArgb(5, 6, 15), 90f))
                        g.FillRectangle(ground, 0, (int)(h * 0.61), w, (int)(h * 0.40));

                    // Cyber stars
                    for (int i = 0; i < 150; i++)
                    {
                        float sx = (float)(rng.NextDouble() * w);
                        float sy = (float)(rng.NextDouble() * h * 0.55);
                        float sr = (float)((1.0 + rng.NextDouble() * 1.9) * sc);
                        using (var sb = new SolidBrush(Color.FromArgb(rng.Next(70, 215), 210, 240, 255)))
                            g.FillEllipse(sb, sx, sy, sr, sr);
                    }

                    // Silky Magenta/Cyan Synthwave Sun Bloom (zero hard ring!)
                    float cx = w * 0.50f, cy = h * 0.54f, sr2 = h * 0.185f;
                    DrawRadialGlow(g, cx, cy, sr2 * 4.5f, sr2 * 2.8f, Color.FromArgb(115, 236, 72, 153), 0.12f);
                    DrawRadialGlow(g, cx, cy, sr2 * 2.2f, sr2 * 2.0f, Color.FromArgb(130, 251, 146, 60), 0.15f);

                    // Retro Striped Neon Sun with classic horizontal scanlines
                    using (var sunB = new LinearGradientBrush(new RectangleF(cx - sr2, cy - sr2, sr2 * 2, sr2 * 2),
                        Color.FromArgb(255, 254, 240, 138), Color.FromArgb(255, 236, 72, 153), 90f))
                        g.FillEllipse(sunB, cx - sr2, cy - sr2, sr2 * 2, sr2 * 2);
                    for (int sl = 0; sl < 6; sl++)
                    {
                        float syLine = cy + sr2 * (0.08f + sl * 0.135f);
                        float shLine = (3.5f + sl * 2.4f) * sc;
                        using (var cut = new SolidBrush(Color.FromArgb(245, 42, 12, 66)))
                            g.FillRectangle(cut, cx - sr2 - 2, syLine, sr2 * 2 + 4, shLine);
                    }

                    // Horizon clip & Distant Neon-Rimmed Mountain Ridge
                    using (var mask = new SolidBrush(Color.FromArgb(255, 22, 9, 44)))
                        g.FillRectangle(mask, 0, h * 0.62f, w, h * 0.38f);
                    DrawMountainLayer(g, w, h, 0.62f, 0.105f, 9, 89, Color.FromArgb(255, 18, 8, 36), Color.FromArgb(255, 10, 5, 22));

                    // Glowing Horizon Bloom
                    float horizonY = h * 0.62f;
                    DrawRadialGlow(g, cx, horizonY, w * 0.62f, h * 0.055f, Color.FromArgb(135, 236, 72, 153), 0.2f);
                    DrawRadialGlow(g, cx, horizonY + 12 * sc, w * 0.55f, h * 0.045f, Color.FromArgb(95, 6, 182, 212), 0.2f);

                    // Perspective Neon Grid
                    using (var cyanGlow = new Pen(Color.FromArgb(48, 6, 182, 212), 5.0f * sc))
                    using (var cyanPen = new Pen(Color.FromArgb(175, 34, 211, 238), 1.6f * sc))
                    using (var pinkPen = new Pen(Color.FromArgb(225, 244, 114, 182), 2.4f * sc))
                    {
                        g.DrawLine(pinkPen, 0, horizonY, w, horizonY);
                        for (int i = 1; i <= 11; i++)
                        {
                            float t = (float)i / 11f;
                            float y = horizonY + (t * t) * (h - horizonY);
                            g.DrawLine(cyanGlow, 0, y, w, y);
                            g.DrawLine(cyanPen, 0, y, w, y);
                        }
                        for (int i = -12; i <= 12; i++)
                        {
                            float topX = cx + i * (w * 0.042f);
                            float botX = cx + i * (w * 0.24f);
                            g.DrawLine(cyanPen, topX, horizonY, botX, h);
                        }
                    }
                }

                bmp.Save(outPath, ImageFormat.Png);
            }
        }

        private static void DrawMountainLayer(Graphics g, int w, int h, float baseYRatio, float ampRatio, int peaks, int seed, Color topColor, Color? botColor = null)
        {
            var pts = new PointF[w / 16 + 4];
            int idx = 0;
            pts[idx++] = new PointF(0, h);
            for (int x = 0; x <= w; x += 16)
            {
                double nx = (double)x / w;
                double wave = Math.Sin(nx * Math.PI * peaks + seed) * 0.55
                            + Math.Sin(nx * Math.PI * (peaks * 2.1) + seed * 1.7) * 0.28
                            + Math.Cos(nx * Math.PI * (peaks * 3.7) + seed * 0.6) * 0.17;
                float y = h * baseYRatio - (float)((wave * 0.5 + 0.5) * h * ampRatio);
                if (idx < pts.Length - 2) pts[idx++] = new PointF(x, y);
            }
            pts[idx++] = new PointF(w, h);
            Array.Resize(ref pts, idx);
            if (botColor.HasValue)
            {
                int yTop = Math.Max(0, (int)(h * (baseYRatio - ampRatio) - 10));
                using (var b = new LinearGradientBrush(new Rectangle(0, yTop, w, Math.Max(10, h - yTop + 10)), topColor, botColor.Value, 90f))
                    g.FillPolygon(b, pts);
            }
            else
            {
                using (var b = new SolidBrush(topColor)) g.FillPolygon(b, pts);
            }
        }

        private static void DrawAuroraCurtain(Graphics g, int w, int h, float yCenterRatio, float bandHeightRatio, Color peakCol, Color midCol, float phase)
        {
            // Render soft vertical glowing aurora columns along a sinuous path (zero hard ribbon edges!)
            int cols = 160;
            float colW = (float)w / cols + 3f;
            for (int i = 0; i <= cols; i++)
            {
                float nx = (float)i / cols;
                float x = nx * w;
                double sway = Math.Sin(nx * Math.PI * 2.4 + phase) * h * 0.085
                            + Math.Cos(nx * Math.PI * 4.8 + phase * 1.3) * h * 0.032;
                double intensity = 0.45 + 0.55 * Math.Pow(Math.Sin(nx * Math.PI * 1.8 + phase * 0.7) * 0.5 + 0.5, 1.4);
                float bh = (float)(h * bandHeightRatio * (0.72 + 0.55 * intensity));
                float yTop = (float)(h * yCenterRatio + sway - bh * 0.45);
                if (bh < 20) continue;

                int aPeak = Math.Min(255, (int)(peakCol.A * intensity));
                int aMid = Math.Min(255, (int)(midCol.A * intensity));
                using (var b = new LinearGradientBrush(new RectangleF(x, yTop, colW, bh),
                    Color.FromArgb(0, peakCol.R, peakCol.G, peakCol.B),
                    Color.FromArgb(0, midCol.R, midCol.G, midCol.B), 90f))
                {
                    var cb = new ColorBlend(4)
                    {
                        Colors = new[] {
                            Color.FromArgb(0, peakCol.R, peakCol.G, peakCol.B),
                            Color.FromArgb(aMid, midCol.R, midCol.G, midCol.B),
                            Color.FromArgb(aPeak, peakCol.R, peakCol.G, peakCol.B),
                            Color.FromArgb(0, peakCol.R, peakCol.G, peakCol.B)
                        },
                        Positions = new[] { 0.0f, 0.35f, 0.76f, 1.0f }
                    };
                    b.InterpolationColors = cb;
                    g.FillRectangle(b, x, yTop, colW, bh);
                }
            }
        }

        private static int Clamp(int v) { return v < 0 ? 0 : (v > 255 ? 255 : v); }

        /// <summary>
        /// Applies a wallpaper image across ALL Windows 11 Virtual Desktops AND the Lock Screen cleanly.
        /// </summary>
        public static void ApplyWallpaperEverywhere(string imagePath, string fitMode = "Fill")
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return;
            imagePath = Path.GetFullPath(imagePath);
            string styleVal = "10"; // Fill
            switch ((fitMode ?? "Fill").Trim().ToLowerInvariant())
            {
                case "fit": styleVal = "6"; break;
                case "stretch": styleVal = "2"; break;
                case "center": styleVal = "0"; break;
                default: styleVal = "10"; break;
            }

            try
            {
                // 1. Set WallpaperStyle mode in registry
                using (var desk = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (desk != null)
                    {
                        desk.SetValue("WallpaperStyle", styleVal);
                        desk.SetValue("TileWallpaper", "0");
                    }
                }

                // 2. Sync ALL Windows 11 Virtual Desktops so Task View stays 100% consistent
                using (var vdRoot = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops\Desktops", true))
                {
                    if (vdRoot != null)
                    {
                        foreach (var subName in vdRoot.GetSubKeyNames())
                        {
                            try
                            {
                                using (var sub = vdRoot.OpenSubKey(subName, true))
                                {
                                    if (sub != null) sub.SetValue("Wallpaper", imagePath);
                                }
                            }
                            catch { }
                        }
                    }
                }

                // 3. Apply immediately on active desktop
                SystemParametersInfo(0x0014, 0, imagePath, 0x01 | 0x02);
                LiquidGlassRenderer.ReleaseWallpaperCache();

                // 4. Apply asynchronously to Windows 11 Lock Screen
                string lockPath = imagePath;
                Task.Run(() => ApplyLockScreenSafe(lockPath));
            }
            catch { }
        }

        private static void ApplyLockScreenSafe(string imagePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)) return;
                // Static constant WinRT script — path passed ONLY via EnvironmentVariable (0% command injection surface!)
                const string script =
                    "$p = $env:ZARKASHELL_LOCK_IMG;" +
                    "if (-not $p -or -not (Test-Path -LiteralPath $p)) { exit 0 };" +
                    "[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]|Out-Null;" +
                    "[Windows.System.UserProfile.LockScreen,Windows.System.UserProfile,ContentType=WindowsRuntime]|Out-Null;" +
                    "Add-Type -AssemblyName System.Runtime.WindowsRuntime;" +
                    "$g=([System.WindowsRuntimeSystemExtensions].GetMethods()|?{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'})[0];" +
                    "$a=([System.WindowsRuntimeSystemExtensions].GetMethods()|?{$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction'})[0];" +
                    "$f=$g.MakeGenericMethod([Windows.Storage.StorageFile]).Invoke($null,@([Windows.Storage.StorageFile]::GetFileFromPathAsync($p))).GetAwaiter().GetResult();" +
                    "$a.Invoke($null,@([Windows.System.UserProfile.LockScreen]::SetImageFileAsync($f))).GetAwaiter().GetResult();";
                string b64 = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));

                var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " + b64)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                psi.EnvironmentVariables["ZARKASHELL_LOCK_IMG"] = Path.GetFullPath(imagePath);
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(6000);
                }
            }
            catch { }
        }
    }
}
