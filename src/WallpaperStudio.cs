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
    /// Generates silky dithered adaptive wallpapers + 5 HUD-aware illustrated scenic artworks
    /// (Senja Nusantara, Crimson Ridge, Arctic Aurora, Kyoto Dawn, Neon Horizon) or applies any custom image
    /// across ALL Windows 11 Virtual Desktops + Lock Screen simultaneously.
    /// </summary>
    public static class WallpaperStudio
    {
        public static readonly StudioThemePreset[] Presets = new[]
        {
            new StudioThemePreset { Id = "obsidian",   Name = "Obsidian Glass",  PreviewHex = "#121828", BarTheme = "LiquidGlass",    AccentHex = "#3568DC", OpacityPercent = 48, HudOpacityPercent = 56, IsArtwork = false },
            new StudioThemePreset { Id = "oled",       Name = "Obsidian Matte",  PreviewHex = "#08090E", BarTheme = "ObsidianMatte",  AccentHex = "#38BDF8", OpacityPercent = 95, HudOpacityPercent = 90, IsArtwork = false },
            new StudioThemePreset { Id = "paper",      Name = "Warm Paper",      PreviewHex = "#EFE9DC", BarTheme = "WarmPaper",      AccentHex = "#C2410C", OpacityPercent = 95, HudOpacityPercent = 90, IsArtwork = false }
        };

        public static readonly StudioThemePreset[] ArtworkPresets = new[]
        {
            new StudioThemePreset { Id = "nusantara_senja", Name = "Senja Nusantara",  PreviewHex = "#B84A39", BarTheme = "LiquidGlass", AccentHex = "#F59E0B", OpacityPercent = 40, HudOpacityPercent = 24, IsArtwork = true },
            new StudioThemePreset { Id = "sunset_peaks",    Name = "Crimson Ridge",    PreviewHex = "#D95D39", BarTheme = "LiquidGlass", AccentHex = "#F97316", OpacityPercent = 42, HudOpacityPercent = 24, IsArtwork = true },
            new StudioThemePreset { Id = "aurora_night",    Name = "Arctic Aurora",    PreviewHex = "#0F3D3E", BarTheme = "LiquidGlass", AccentHex = "#2DD4BF", OpacityPercent = 42, HudOpacityPercent = 24, IsArtwork = true },
            new StudioThemePreset { Id = "sakura_mist",     Name = "Kyoto Dawn",       PreviewHex = "#E899B8", BarTheme = "LiquidGlass", AccentHex = "#EC4899", OpacityPercent = 46, HudOpacityPercent = 28, IsArtwork = true },
            new StudioThemePreset { Id = "cyber_grid",      Name = "Neon Horizon",     PreviewHex = "#180B2E", BarTheme = "CyberNeon",   AccentHex = "#06B6D4", OpacityPercent = 82, HudOpacityPercent = 26, IsArtwork = true }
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

        private const string ArtCacheVersion = "v4";

        public static string EnsurePresetWallpaperFile(string presetId)
        {
            Directory.CreateDirectory(WallpaperDir);
            string outPath = Path.Combine(WallpaperDir, "studio_" + ArtCacheVersion + "_" + presetId + ".png");
            int targetW, targetH;
            GetBestRenderPhysicalSize(out targetW, out targetH);
            int curW, curH;
            if (TryReadPngDimensions(outPath, out curW, out curH) && curW == targetW && curH == targetH)
                return outPath;

            GeneratePresetBitmap(presetId, outPath, targetW, targetH);
            return outPath;
        }

        internal static void RenderPresetToPath(string presetId, string outPath, int w, int h)
        {
            GeneratePresetBitmap(presetId, outPath, w, h);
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
                        string prefix = "studio_" + ArtCacheVersion + "_";
                        if (fn.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && fn.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                            activeId = fn.Substring(prefix.Length, fn.Length - prefix.Length - 4);
                        else if (fn.StartsWith("studio_", StringComparison.OrdinalIgnoreCase) && fn.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                            activeId = fn.Substring(7, fn.Length - 11);
                    }
                }
                if (!string.IsNullOrEmpty(activeId))
                {
                    string outPath = Path.Combine(WallpaperDir, "studio_" + ArtCacheVersion + "_" + activeId + ".png");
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
            if (presetId == "nusantara_senja" || presetId == "sunset_peaks" || presetId == "aurora_night" || presetId == "sakura_mist" || presetId == "cyber_grid")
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

        /// <summary>
        /// HUD-Aware Artist-Grade Scenic Artwork Engine (v2):
        /// Composes every scene around ZarkaShell's actual HUD zones:
        /// - Upper-left & upper-right sky kept calm and high-contrast for Clock/Weather & Media readability.
        /// - Focal centerpiece placed in the upper-center breathing pocket (x ~ 0.45..0.52) or low horizon gap.
        /// - Layered fractal ridges, rim-lighting, painterly clouds, architectural/botanical framing along outer edges,
        ///   water reflections, cinematic vignette, and zero-banding dithering.
        /// </summary>
        private static void GenerateScenicArtwork(string id, string outPath, int w, int h)
        {
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                var rng = new Random((id + "_v2").GetHashCode() & 0x7FFFFFFF);
                float sc = Math.Max(0.55f, Math.Min(w / 1920f, h / 1080f));

                if (id == "nusantara_senja")
                {
                    // 1. Deep Starry Nusantara Twilight Sky (calm dark top for crisp Clock & Media contrast)
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(10, 12, 32), Color.FromArgb(240, 146, 82), 90f))
                    {
                        sky.InterpolationColors = new ColorBlend(7)
                        {
                            Colors = new[] {
                                Color.FromArgb(8, 10, 26),
                                Color.FromArgb(22, 18, 48),
                                Color.FromArgb(68, 28, 66),
                                Color.FromArgb(156, 54, 72),
                                Color.FromArgb(232, 118, 70),
                                Color.FromArgb(254, 188, 108),
                                Color.FromArgb(40, 20, 38)
                            },
                            Positions = new[] { 0.0f, 0.24f, 0.44f, 0.58f, 0.70f, 0.80f, 1.0f }
                        };
                        g.FillRectangle(sky, 0, 0, w, h);
                    }

                    // 2. Starfield + crisp 4-point twilight glints in upper sky
                    DrawStarfield(g, rng, w, h * 0.44f, 165, sc, Color.FromArgb(255, 246, 224), 12);

                    // 3. Low Golden Sun resting cleanly in the valley gap (x=0.46, y=0.61 — NEVER behind Clock or RAM text!)
                    float sunX = w * 0.46f, sunY = h * 0.61f, sunR = h * 0.088f;
                    DrawRadialGlow(g, sunX, sunY, sunR * 6.5f, sunR * 3.8f, Color.FromArgb(120, 255, 148, 76), 0.08f);
                    DrawRadialGlow(g, sunX, sunY, sunR * 2.6f, sunR * 2.3f, Color.FromArgb(175, 255, 222, 140), 0.16f);
                    // Soft diagonal sunbeams fanning upward into the valley mist
                    DrawSunbeams(g, sunX, sunY, w * 0.52f, 7, Color.FromArgb(22, 255, 212, 132));
                    using (var sunB = new LinearGradientBrush(new RectangleF(sunX - sunR, sunY - sunR, sunR * 2, sunR * 2),
                        Color.FromArgb(255, 255, 248, 206), Color.FromArgb(255, 255, 140, 68), 90f))
                        g.FillEllipse(sunB, sunX - sunR, sunY - sunR, sunR * 2, sunR * 2);

                    // 4. Painterly Golden-Rim Twilight Clouds (framed away from clock digits)
                    DrawPainterlyCloud(g, w * 0.48f, h * 0.36f, 260 * sc, 36 * sc, Color.FromArgb(125, 52, 26, 62), Color.FromArgb(145, 255, 168, 102));
                    DrawPainterlyCloud(g, w * 0.78f, h * 0.44f, 310 * sc, 42 * sc, Color.FromArgb(135, 62, 28, 66), Color.FromArgb(150, 252, 152, 92));
                    DrawPainterlyCloud(g, w * 0.18f, h * 0.47f, 240 * sc, 34 * sc, Color.FromArgb(125, 58, 28, 64), Color.FromArgb(140, 248, 158, 96));

                    // 5. Graceful silhouettes of birds gliding across the upper-center breathing pocket
                    DrawBirdsFlock(g, w * 0.47f, h * 0.25f, sc, Color.FromArgb(190, 26, 14, 34));

                    // 6. Iconic Volcanic Twin Peaks + Layered Rim-Lit Ranges
                    DrawVolcanicPeak(g, w * 0.24f, h * 0.76f, w * 0.34f, h * 0.29f, Color.FromArgb(245, 76, 36, 66), Color.FromArgb(250, 36, 18, 44), Color.FromArgb(150, 255, 168, 98), true, sc);
                    DrawVolcanicPeak(g, w * 0.74f, h * 0.77f, w * 0.38f, h * 0.26f, Color.FromArgb(245, 68, 32, 62), Color.FromArgb(250, 32, 16, 40), Color.FromArgb(135, 255, 156, 92), false, sc);

                    // Warm valley mist glowing between mountain layers
                    DrawRadialGlow(g, sunX, h * 0.73f, w * 0.58f, h * 0.13f, Color.FromArgb(72, 255, 164, 96), 0.12f);

                    DrawFractalMountainLayer(g, w, h, 0.75f, 0.105f, 19, Color.FromArgb(252, 42, 20, 46), Color.FromArgb(255, 20, 12, 30), Color.FromArgb(115, 255, 160, 92), sc);
                    DrawFractalMountainLayer(g, w, h, 0.815f, 0.065f, 47, Color.FromArgb(255, 22, 14, 30), Color.FromArgb(255, 12, 8, 20), Color.FromArgb(75, 245, 158, 92), sc);

                    // 7. Silhouetted Javanese Tiered Temples (Candi) perched on left & right terraces
                    DrawTempleSilhouette(g, w * 0.165f, h * 0.775f, 54 * sc, Color.FromArgb(248, 26, 14, 32), Color.FromArgb(115, 255, 184, 108));
                    DrawTempleSilhouette(g, w * 0.825f, h * 0.785f, 46 * sc, Color.FromArgb(248, 24, 13, 30), Color.FromArgb(100, 255, 176, 100));

                    // 8. Mirror Lake & Shimmering Sunset Reflection (dark rich foreground for Shortcuts & Taskbar!)
                    int lakeY = (int)(h * 0.815);
                    DrawWaterSurface(g, w, h, lakeY, sunX, sunR, sc,
                        Color.FromArgb(255, 34, 18, 36), Color.FromArgb(255, 8, 8, 18),
                        Color.FromArgb(155, 255, 178, 102), Color.FromArgb(255, 224, 148));

                    // 9. Tropical Bamboo Silhouettes Framing Extreme Left & Right Edges (never overlapping HUD cards!)
                    DrawBambooCluster(g, 0, h, true, sc, Color.FromArgb(242, 10, 10, 18));
                    DrawBambooCluster(g, w, h, false, sc, Color.FromArgb(242, 10, 10, 18));

                    // 10. Floating Golden Fireflies along the lower water & bamboo edges
                    DrawFireflies(g, rng, w, h, 0.72f, 0.96f, 44, sc, Color.FromArgb(255, 224, 122));
                    DrawCinematicVignette(g, w, h, 96);
                }
                else if (id == "sunset_peaks")
                {
                    // Crimson Ridge — High-contrast alpine sunset with low valley sun & pine silhouettes
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(10, 10, 28), Color.FromArgb(252, 174, 96), 90f))
                    {
                        sky.InterpolationColors = new ColorBlend(7)
                        {
                            Colors = new[] {
                                Color.FromArgb(10, 11, 28),
                                Color.FromArgb(32, 18, 52),
                                Color.FromArgb(102, 34, 68),
                                Color.FromArgb(196, 68, 72),
                                Color.FromArgb(242, 132, 76),
                                Color.FromArgb(254, 198, 118),
                                Color.FromArgb(36, 16, 36)
                            },
                            Positions = new[] { 0.0f, 0.24f, 0.44f, 0.58f, 0.70f, 0.80f, 1.0f }
                        };
                        g.FillRectangle(sky, 0, 0, w, h);
                    }

                    DrawStarfield(g, rng, w, h * 0.40f, 135, sc, Color.FromArgb(255, 242, 226), 9);

                    // Repositioned sun cleanly into center-valley gap (x=0.49, y=0.60) — crisp contrast behind RAM/Weather!
                    float sunX = w * 0.49f, sunY = h * 0.60f, sunR = h * 0.095f;
                    DrawRadialGlow(g, sunX, sunY, sunR * 6.0f, sunR * 3.6f, Color.FromArgb(120, 255, 138, 80), 0.08f);
                    DrawRadialGlow(g, sunX, sunY, sunR * 2.4f, sunR * 2.2f, Color.FromArgb(170, 255, 224, 146), 0.16f);
                    DrawSunbeams(g, sunX, sunY, w * 0.48f, 6, Color.FromArgb(20, 255, 206, 132));
                    using (var sunB = new LinearGradientBrush(new RectangleF(sunX - sunR, sunY - sunR, sunR * 2, sunR * 2),
                        Color.FromArgb(255, 255, 246, 198), Color.FromArgb(255, 248, 114, 72), 90f))
                        g.FillEllipse(sunB, sunX - sunR, sunY - sunR, sunR * 2, sunR * 2);

                    DrawPainterlyCloud(g, w * 0.24f, h * 0.42f, 280 * sc, 36 * sc, Color.FromArgb(130, 58, 24, 58), Color.FromArgb(150, 255, 152, 92));
                    DrawPainterlyCloud(g, w * 0.76f, h * 0.39f, 290 * sc, 38 * sc, Color.FromArgb(128, 52, 22, 56), Color.FromArgb(148, 255, 148, 96));

                    // Sharp Fractal Alpine Ranges with golden sunset rim-lighting
                    DrawFractalMountainLayer(g, w, h, 0.63f, 0.165f, 11, Color.FromArgb(245, 104, 42, 74), Color.FromArgb(250, 54, 24, 52), Color.FromArgb(165, 255, 166, 102), sc);
                    DrawRadialGlow(g, sunX, h * 0.70f, w * 0.52f, h * 0.13f, Color.FromArgb(68, 255, 150, 92), 0.12f);
                    DrawFractalMountainLayer(g, w, h, 0.73f, 0.13f, 29, Color.FromArgb(250, 58, 24, 52), Color.FromArgb(255, 28, 14, 34), Color.FromArgb(130, 255, 148, 90), sc);
                    DrawFractalMountainLayer(g, w, h, 0.82f, 0.085f, 53, Color.FromArgb(255, 26, 12, 30), Color.FromArgb(255, 12, 8, 20), Color.FromArgb(80, 245, 140, 88), sc);

                    int lakeY = (int)(h * 0.835);
                    DrawWaterSurface(g, w, h, lakeY, sunX, sunR, sc,
                        Color.FromArgb(255, 36, 16, 36), Color.FromArgb(255, 9, 7, 16),
                        Color.FromArgb(150, 255, 166, 102), Color.FromArgb(255, 212, 142));

                    // Crisp Pine Silhouettes anchoring outer left & right lake banks
                    DrawPineBank(g, 0, w * 0.18f, lakeY + 6 * sc, sc, Color.FromArgb(250, 11, 7, 18), 14, rng);
                    DrawPineBank(g, w * 0.82f, w, lakeY + 6 * sc, sc, Color.FromArgb(250, 11, 7, 18), 14, rng);
                    DrawCinematicVignette(g, w, h, 92);
                }
                else if (id == "aurora_night")
                {
                    // Arctic Aurora — Deep high-contrast polar night, crescent moon in center-top pocket, aurora lake reflections
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(4, 8, 18), Color.FromArgb(10, 28, 46), 90f))
                        g.FillRectangle(sky, 0, 0, w, h);

                    DrawRadialGlow(g, w * 0.48f, h * 0.34f, w * 0.56f, h * 0.34f, Color.FromArgb(72, 20, 184, 166), 0.10f);
                    DrawRadialGlow(g, w * 0.72f, h * 0.42f, w * 0.40f, h * 0.26f, Color.FromArgb(52, 124, 58, 237), 0.10f);

                    DrawStarfield(g, rng, w, h * 0.65f, 260, sc, Color.FromArgb(228, 246, 255), 18);

                    // Two delicate shooting stars in the upper twilight sky
                    DrawShootingStar(g, w * 0.38f, h * 0.11f, 95 * sc, 28 * sc, sc, Color.FromArgb(220, 224, 248, 255));
                    DrawShootingStar(g, w * 0.62f, h * 0.16f, 70 * sc, 22 * sc, sc, Color.FromArgb(180, 165, 243, 252));

                    // Silky Multi-Ribbon Aurora Borealis
                    DrawAuroraCurtain(g, w, h, 0.30f, 0.23f, Color.FromArgb(148, 45, 212, 191), Color.FromArgb(88, 16, 185, 129), 0.7f);
                    DrawAuroraCurtain(g, w, h, 0.38f, 0.21f, Color.FromArgb(118, 56, 189, 248), Color.FromArgb(70, 139, 92, 246), 2.3f);
                    DrawAuroraCurtain(g, w, h, 0.45f, 0.17f, Color.FromArgb(92, 167, 139, 250), Color.FromArgb(56, 45, 212, 191), 4.1f);

                    // Luminous Crescent Moon framed cleanly in the upper-center pocket (x=0.47, y=0.19 — NEVER hidden by Media!)
                    float mx = w * 0.47f, my = h * 0.19f, mr = 30f * sc;
                    DrawRadialGlow(g, mx, my, mr * 6.0f, mr * 6.0f, Color.FromArgb(68, 186, 230, 253), 0.08f);
                    DrawRadialGlow(g, mx, my, mr * 2.2f, mr * 2.2f, Color.FromArgb(120, 224, 242, 254), 0.16f);
                    DrawCrescentMoon(g, mx, my, mr, Color.FromArgb(248, 242, 252, 255), Color.FromArgb(255, 8, 16, 30));

                    // Sharp Glacier Peaks with moonlit cyan rim highlights
                    DrawFractalMountainLayer(g, w, h, 0.68f, 0.175f, 17, Color.FromArgb(248, 18, 40, 62), Color.FromArgb(252, 8, 18, 32), Color.FromArgb(140, 125, 211, 252), sc);
                    DrawFractalMountainLayer(g, w, h, 0.78f, 0.115f, 37, Color.FromArgb(252, 10, 22, 38), Color.FromArgb(255, 6, 12, 22), Color.FromArgb(110, 45, 212, 191), sc);

                    // Glacial Lake Reflecting Emerald Aurora & Moon
                    int lakeY = (int)(h * 0.825);
                    DrawWaterSurface(g, w, h, lakeY, w * 0.48f, h * 0.09f, sc,
                        Color.FromArgb(255, 10, 26, 42), Color.FromArgb(255, 4, 8, 16),
                        Color.FromArgb(125, 45, 212, 191), Color.FromArgb(165, 243, 252));

                    DrawPineBank(g, 0, w * 0.20f, lakeY + 5 * sc, sc, Color.FromArgb(252, 5, 10, 18), 16, rng);
                    DrawPineBank(g, w * 0.80f, w, lakeY + 5 * sc, sc, Color.FromArgb(252, 5, 10, 18), 16, rng);
                    DrawCinematicVignette(g, w, h, 88);
                }
                else if (id == "sakura_mist")
                {
                    // Kyoto Dawn — Richer pastel dawn contrast, sculpted Mt. Fuji, Torii gate by misty lake, outer-edge sakura framing
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(158, 188, 236), Color.FromArgb(248, 192, 214), 90f))
                    {
                        sky.InterpolationColors = new ColorBlend(4)
                        {
                            Colors = new[] {
                                Color.FromArgb(146, 178, 232),
                                Color.FromArgb(216, 206, 238),
                                Color.FromArgb(248, 212, 226),
                                Color.FromArgb(252, 188, 204)
                            },
                            Positions = new[] { 0.0f, 0.36f, 0.64f, 1.0f }
                        };
                        g.FillRectangle(sky, 0, 0, w, h);
                    }

                    // Morning sun positioned cleanly in the upper-center pocket (x=0.47, y=0.28)
                    float sx = w * 0.47f, sy = h * 0.28f, sr = h * 0.088f;
                    DrawRadialGlow(g, sx, sy, sr * 4.6f, sr * 3.8f, Color.FromArgb(145, 255, 248, 240), 0.12f);
                    using (var sb = new SolidBrush(Color.FromArgb(248, 255, 250, 244))) g.FillEllipse(sb, sx - sr, sy - sr, sr * 2, sr * 2);

                    DrawPainterlyCloud(g, w * 0.26f, h * 0.40f, 260 * sc, 32 * sc, Color.FromArgb(110, 198, 176, 212), Color.FromArgb(185, 255, 246, 248));
                    DrawPainterlyCloud(g, w * 0.74f, h * 0.43f, 280 * sc, 34 * sc, Color.FromArgb(110, 198, 176, 212), Color.FromArgb(180, 255, 244, 248));

                    // Sculpted Mt. Fuji with sunlit left slope & shaded right slope
                    using (var fuji = new GraphicsPath())
                    {
                        fuji.StartFigure();
                        fuji.AddBezier(new PointF(w * 0.18f, h * 0.85f), new PointF(w * 0.34f, h * 0.76f), new PointF(w * 0.42f, h * 0.60f), new PointF(w * 0.46f, h * 0.46f));
                        fuji.AddLine(new PointF(w * 0.46f, h * 0.46f), new PointF(w * 0.54f, h * 0.46f));
                        fuji.AddBezier(new PointF(w * 0.54f, h * 0.46f), new PointF(w * 0.58f, h * 0.60f), new PointF(w * 0.66f, h * 0.76f), new PointF(w * 0.82f, h * 0.85f));
                        fuji.CloseFigure();
                        using (var fb = new LinearGradientBrush(new Rectangle((int)(w * 0.18), (int)(h * 0.45), (int)(w * 0.64), (int)(h * 0.42)),
                            Color.FromArgb(245, 114, 130, 178), Color.FromArgb(245, 76, 86, 136), 12f))
                            g.FillPath(fb, fuji);
                    }
                    // Natural jagged snow cap
                    using (var cap = new GraphicsPath())
                    {
                        cap.AddPolygon(new[] {
                            new PointF(w * 0.46f, h * 0.46f),
                            new PointF(w * 0.54f, h * 0.46f),
                            new PointF(w * 0.572f, h * 0.56f),
                            new PointF(w * 0.542f, h * 0.535f),
                            new PointF(w * 0.515f, h * 0.568f),
                            new PointF(w * 0.488f, h * 0.54f),
                            new PointF(w * 0.458f, h * 0.565f),
                            new PointF(w * 0.428f, h * 0.555f)
                        });
                        using (var cb = new SolidBrush(Color.FromArgb(248, 255, 253, 255))) g.FillPath(cb, cap);
                    }

                    // Soft Morning Mist Band + Layered Hills
                    DrawRadialGlow(g, w * 0.50f, h * 0.74f, w * 0.65f, h * 0.14f, Color.FromArgb(140, 255, 240, 248), 0.22f);
                    DrawFractalMountainLayer(g, w, h, 0.77f, 0.08f, 41, Color.FromArgb(225, 168, 134, 174), Color.FromArgb(238, 128, 98, 146), Color.FromArgb(120, 255, 224, 236), sc);

                    // Misty Dawn Lake + Iconic Crimson Torii Gate Silhouette
                    int lakeY = (int)(h * 0.815);
                    DrawWaterSurface(g, w, h, lakeY, sx, sr, sc,
                        Color.FromArgb(255, 164, 136, 178), Color.FromArgb(255, 96, 78, 118),
                        Color.FromArgb(120, 255, 226, 236), Color.FromArgb(255, 238, 244));
                    DrawToriiGate(g, w * 0.79f, lakeY + 2 * sc, 44 * sc, Color.FromArgb(235, 168, 42, 62));

                    // Delicate Sakura Branches framing outer left-edge & right-edge margins (outside HUD cards!)
                    DrawSakuraBranch(g, rng, -10 * sc, h * 0.58f, w * 0.09f, h * 0.44f, sc);
                    DrawSakuraBranch(g, rng, w + 10 * sc, h * 0.54f, w * 0.90f, h * 0.42f, sc);

                    // Drifting Sakura Petals with varied angles
                    for (int i = 0; i < 62; i++)
                    {
                        float px = (float)(rng.NextDouble() * w);
                        float py = (float)(rng.NextDouble() * h * 0.90);
                        float pw = (float)((6.5 + rng.NextDouble() * 10) * sc);
                        float ph = pw * 0.5f;
                        float ang = (float)(rng.NextDouble() * 360);
                        var state = g.Save();
                        g.TranslateTransform(px, py);
                        g.RotateTransform(ang);
                        using (var pb = new SolidBrush(Color.FromArgb(rng.Next(135, 225), 246, rng.Next(148, 186), rng.Next(188, 214))))
                            g.FillEllipse(pb, -pw / 2f, -ph / 2f, pw, ph);
                        g.Restore(state);
                    }
                    DrawCinematicVignette(g, w, h, 42);
                }
                else // cyber_grid — Neon Horizon v2 (Deep Space Sky + Futuristic Skyline + Glowing Grid)
                {
                    using (var sky = new LinearGradientBrush(new Rectangle(0, 0, w, (int)(h * 0.68)), Color.FromArgb(5, 4, 16), Color.FromArgb(56, 12, 82), 90f))
                    {
                        sky.InterpolationColors = new ColorBlend(4)
                        {
                            Colors = new[] { Color.FromArgb(5, 4, 16), Color.FromArgb(14, 8, 36), Color.FromArgb(46, 12, 74), Color.FromArgb(98, 20, 96) },
                            Positions = new[] { 0.0f, 0.40f, 0.76f, 1.0f }
                        };
                        g.FillRectangle(sky, 0, 0, w, (int)(h * 0.68));
                    }
                    using (var ground = new LinearGradientBrush(new Rectangle(0, (int)(h * 0.65), w, (int)(h * 0.36)), Color.FromArgb(24, 8, 44), Color.FromArgb(4, 5, 14), 90f))
                        g.FillRectangle(ground, 0, (int)(h * 0.65), w, (int)(h * 0.36));

                    // Subtle cosmic cyan & magenta nebula glow
                    DrawRadialGlow(g, w * 0.25f, h * 0.26f, w * 0.32f, h * 0.22f, Color.FromArgb(36, 6, 182, 212), 0.1f);
                    DrawRadialGlow(g, w * 0.76f, h * 0.24f, w * 0.30f, h * 0.20f, Color.FromArgb(38, 236, 72, 153), 0.1f);
                    DrawStarfield(g, rng, w, h * 0.58f, 190, sc, Color.FromArgb(215, 244, 255), 14);

                    // Retro Synthwave Sun positioned cleanly behind the lower horizon ridge
                    float cx = w * 0.50f, cy = h * 0.56f, sr2 = h * 0.165f;
                    DrawRadialGlow(g, cx, cy, sr2 * 4.8f, sr2 * 2.8f, Color.FromArgb(115, 236, 72, 153), 0.12f);
                    DrawRadialGlow(g, cx, cy, sr2 * 2.2f, sr2 * 2.0f, Color.FromArgb(125, 251, 146, 60), 0.15f);
                    using (var sunPath = new GraphicsPath())
                    {
                        sunPath.AddEllipse(cx - sr2, cy - sr2, sr2 * 2, sr2 * 2);
                        using (var sunB = new LinearGradientBrush(new RectangleF(cx - sr2, cy - sr2, sr2 * 2, sr2 * 2),
                            Color.FromArgb(255, 254, 240, 138), Color.FromArgb(255, 236, 72, 153), 90f))
                            g.FillPath(sunB, sunPath);

                        var sunState = g.Save();
                        g.SetClip(sunPath);
                        for (int sl = 0; sl < 6; sl++)
                        {
                            float syLine = cy + sr2 * (0.06f + sl * 0.14f);
                            float shLine = (3.2f + sl * 2.4f) * sc;
                            using (var cut = new SolidBrush(Color.FromArgb(245, 42, 10, 68)))
                                g.FillRectangle(cut, cx - sr2 - 2, syLine, sr2 * 2 + 4, shLine);
                        }
                        g.Restore(sunState);
                    }

                    float horizonY = h * 0.66f;
                    using (var mask = new SolidBrush(Color.FromArgb(255, 20, 8, 40)))
                        g.FillRectangle(mask, 0, horizonY, w, h - horizonY);

                    // Jagged Neon-Rimmed Mountains + Futuristic City Skyline
                    DrawFractalMountainLayer(g, w, h, 0.66f, 0.115f, 89, Color.FromArgb(255, 16, 7, 34), Color.FromArgb(255, 8, 4, 20), Color.FromArgb(185, 236, 72, 153), sc);
                    DrawCyberSkyline(g, rng, w, horizonY, sc);

                    // Glowing Horizon Bloom & Perspective Neon Grid
                    DrawRadialGlow(g, cx, horizonY, w * 0.64f, h * 0.055f, Color.FromArgb(145, 236, 72, 153), 0.2f);
                    DrawRadialGlow(g, cx, horizonY + 12 * sc, w * 0.56f, h * 0.045f, Color.FromArgb(100, 6, 182, 212), 0.2f);
                    using (var cyanGlow = new Pen(Color.FromArgb(46, 6, 182, 212), 5.0f * sc))
                    using (var cyanPen = new Pen(Color.FromArgb(185, 34, 211, 238), 1.5f * sc))
                    using (var pinkPen = new Pen(Color.FromArgb(235, 244, 114, 182), 2.4f * sc))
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
                    DrawCinematicVignette(g, w, h, 86);
                }

                ApplySubtleFilmDither(bmp);
                bmp.Save(outPath, ImageFormat.Png);
            }
        }

        private static void DrawStarfield(Graphics g, Random rng, int w, float maxY, int count, float sc, Color starCol, int flareCount)
        {
            for (int i = 0; i < count; i++)
            {
                float sx = (float)(rng.NextDouble() * w);
                float sy = (float)(rng.NextDouble() * maxY);
                float sr = (float)((0.85 + rng.NextDouble() * 1.9) * sc);
                int a = rng.Next(45, 225);
                using (var sb = new SolidBrush(Color.FromArgb(a, starCol.R, starCol.G, starCol.B)))
                    g.FillEllipse(sb, sx, sy, sr, sr);
            }
            for (int f = 0; f < flareCount; f++)
            {
                float fx = (float)(rng.NextDouble() * w);
                float fy = (float)(rng.NextDouble() * maxY * 0.78);
                float r = (float)((4.0 + rng.NextDouble() * 5.0) * sc);
                using (var fp = new Pen(Color.FromArgb(165, starCol.R, starCol.G, starCol.B), 1.0f * sc))
                {
                    g.DrawLine(fp, fx - r, fy, fx + r, fy);
                    g.DrawLine(fp, fx, fy - r, fx, fy + r);
                }
                using (var fc = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                    g.FillEllipse(fc, fx - 1.4f * sc, fy - 1.4f * sc, 2.8f * sc, 2.8f * sc);
            }
        }

        private static void DrawShootingStar(Graphics g, float x, float y, float dx, float dy, float sc, Color c)
        {
            using (var lg = new LinearGradientBrush(new PointF(x, y), new PointF(x + dx, y + dy), Color.FromArgb(0, c.R, c.G, c.B), c))
            using (var pen = new Pen(lg, 1.8f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, x, y, x + dx, y + dy);
            }
            using (var b = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                g.FillEllipse(b, x + dx - 1.8f * sc, y + dy - 1.8f * sc, 3.6f * sc, 3.6f * sc);
        }

        private static void DrawCrescentMoon(Graphics g, float cx, float cy, float r, Color litCol, Color shadowCol)
        {
            // True geometric crescent using Region exclusion — sky & aurora remain 100% transparent behind the dark side!
            using (var outer = new GraphicsPath())
            using (var cutout = new GraphicsPath())
            {
                outer.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
                cutout.AddEllipse(cx - r * 0.42f, cy - r * 1.18f, r * 1.92f, r * 1.92f);
                using (var reg = new Region(outer))
                {
                    reg.Exclude(cutout);
                    using (var b = new SolidBrush(litCol)) g.FillRegion(b, reg);
                }
            }
        }

        private static void DrawSunbeams(Graphics g, float cx, float cy, float len, int count, Color beamCol)
        {
            for (int i = 0; i < count; i++)
            {
                double ang = -Math.PI * 0.88 + (Math.PI * 0.76) * ((double)i / Math.Max(1, count - 1));
                float wHalf = 0.055f;
                PointF p0 = new PointF(cx, cy);
                PointF p1 = new PointF(cx + (float)(Math.Cos(ang - wHalf) * len), cy + (float)(Math.Sin(ang - wHalf) * len));
                PointF p2 = new PointF(cx + (float)(Math.Cos(ang + wHalf) * len), cy + (float)(Math.Sin(ang + wHalf) * len));
                using (var gp = new GraphicsPath())
                {
                    gp.AddPolygon(new[] { p0, p1, p2 });
                    using (var lg = new LinearGradientBrush(p0, new PointF((p1.X + p2.X) * 0.5f, (p1.Y + p2.Y) * 0.5f), beamCol, Color.FromArgb(0, beamCol.R, beamCol.G, beamCol.B)))
                        g.FillPath(lg, gp);
                }
            }
        }

        private static void DrawPainterlyCloud(Graphics g, float cx, float cy, float cw, float ch, Color bodyCol, Color rimCol)
        {
            // Organic multi-lobe billowing cloud silhouette with soft top-down atmospheric shading
            using (var gp = new GraphicsPath())
            {
                float xL = cx - cw * 0.50f;
                float xR = cx + cw * 0.50f;
                float yB = cy + ch * 0.24f;
                gp.StartFigure();
                gp.AddBezier(new PointF(xL, yB), new PointF(xL + cw * 0.02f, cy - ch * 0.18f), new PointF(cx - cw * 0.34f, cy - ch * 0.38f), new PointF(cx - cw * 0.24f, cy - ch * 0.26f));
                gp.AddBezier(new PointF(cx - cw * 0.24f, cy - ch * 0.26f), new PointF(cx - cw * 0.20f, cy - ch * 0.64f), new PointF(cx - cw * 0.02f, cy - ch * 0.66f), new PointF(cx + cw * 0.04f, cy - ch * 0.38f));
                gp.AddBezier(new PointF(cx + cw * 0.04f, cy - ch * 0.38f), new PointF(cx + cw * 0.12f, cy - ch * 0.56f), new PointF(cx + cw * 0.28f, cy - ch * 0.46f), new PointF(cx + cw * 0.32f, cy - ch * 0.20f));
                gp.AddBezier(new PointF(cx + cw * 0.32f, cy - ch * 0.20f), new PointF(cx + cw * 0.42f, cy - ch * 0.26f), new PointF(xR - cw * 0.02f, cy - ch * 0.04f), new PointF(xR, yB));
                gp.AddBezier(new PointF(xR, yB), new PointF(cx + cw * 0.22f, yB + ch * 0.12f), new PointF(cx - cw * 0.22f, yB + ch * 0.12f), new PointF(xL, yB));
                gp.CloseFigure();

                var bounds = new RectangleF(xL - 4, cy - ch * 0.72f, cw + 8, ch * 1.15f);
                using (var lg = new LinearGradientBrush(bounds, rimCol, bodyCol, 90f))
                {
                    lg.InterpolationColors = new ColorBlend(3)
                    {
                        Colors = new[] {
                            Color.FromArgb((byte)(rimCol.A * 0.78), rimCol.R, rimCol.G, rimCol.B),
                            bodyCol,
                            Color.FromArgb((byte)(bodyCol.A * 0.45), bodyCol.R, bodyCol.G, bodyCol.B)
                        },
                        Positions = new[] { 0.0f, 0.46f, 1.0f }
                    };
                    g.FillPath(lg, gp);
                }
            }
        }

        private static void DrawBirdsFlock(Graphics g, float cx, float cy, float sc, Color col)
        {
            float[,] offsets = { { -42, 8, 1.0f }, { -18, -10, 1.15f }, { 8, -2, 0.95f }, { 32, -16, 0.85f }, { 52, 4, 0.75f } };
            for (int i = 0; i < offsets.GetLength(0); i++)
            {
                float bx = cx + offsets[i, 0] * sc;
                float by = cy + offsets[i, 1] * sc;
                float s = 10f * offsets[i, 2] * sc;
                using (var pen = new Pen(col, Math.Max(1.3f, 2.0f * offsets[i, 2] * sc)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawBezier(pen, new PointF(bx - s, by + s * 0.2f), new PointF(bx - s * 0.5f, by - s * 0.45f), new PointF(bx - s * 0.15f, by - s * 0.25f), new PointF(bx, by + s * 0.15f));
                    g.DrawBezier(pen, new PointF(bx, by + s * 0.15f), new PointF(bx + s * 0.15f, by - s * 0.25f), new PointF(bx + s * 0.5f, by - s * 0.45f), new PointF(bx + s, by + s * 0.2f));
                }
            }
        }

        private static void DrawVolcanicPeak(Graphics g, float cx, float baseY, float spanW, float peakH, Color topCol, Color botCol, Color rimCol, bool rimOnRight, float sc)
        {
            // Natural concave stratovolcano silhouette (Merapi / Semeru) with gentle caldera crest & organic shoulders
            int samples = 44;
            var ridge = new PointF[samples + 1];
            float leftX = cx - spanW * 0.66f;
            float rightX = cx + spanW * 0.66f;
            for (int i = 0; i <= samples; i++)
            {
                double t = (double)i / samples; // 0..1
                double u = (t - 0.5) * 2.0;     // -1..1
                double au = Math.Abs(u);
                // Smooth concave volcanic bell profile with flat sculpted caldera rim
                double profile = Math.Pow(Math.Max(0.0, 1.0 - au), 1.85);
                if (au < 0.13)
                {
                    double k = 1.0 - (au / 0.13);
                    profile = profile * (1.0 - 0.18 * k) - 0.025 * k * k;
                }
                double crag = (Math.Sin(t * 17.0 + (rimOnRight ? 1.1 : 3.4)) * 0.024
                             + Math.Cos(t * 31.0 + 0.8) * 0.011) * Math.Sin(t * Math.PI);
                float x = leftX + (float)(t * (rightX - leftX));
                float y = baseY - (float)(Math.Max(0.0, profile + crag) * peakH);
                ridge[i] = new PointF(x, y);
            }

            var poly = new PointF[ridge.Length + 2];
            poly[0] = new PointF(leftX, baseY + 40 * sc);
            Array.Copy(ridge, 0, poly, 1, ridge.Length);
            poly[poly.Length - 1] = new PointF(rightX, baseY + 40 * sc);

            using (var b = new LinearGradientBrush(new RectangleF(leftX, baseY - peakH - 6, rightX - leftX, peakH + 50 * sc), topCol, botCol, 90f))
                g.FillPolygon(b, poly);

            // Sunlit rim-light strictly on the side facing the valley sun
            int startIdx = rimOnRight ? (samples / 2 - 2) : 3;
            int endIdx = rimOnRight ? (samples - 3) : (samples / 2 + 2);
            var rimPts = new PointF[endIdx - startIdx + 1];
            Array.Copy(ridge, startIdx, rimPts, 0, rimPts.Length);
            using (var rp = new Pen(rimCol, 1.8f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(rp, rimPts);
        }

        private static void DrawFractalMountainLayer(Graphics g, int w, int h, float baseYRatio, float ampRatio, int seed, Color topColor, Color botColor, Color rimColor, float sc)
        {
            int step = Math.Max(8, w / 150);
            int n = w / step + 2;
            var ridge = new PointF[n];
            int idx = 0;
            for (int x = 0; x <= w + step && idx < n; x += step)
            {
                double nx = Math.Min(1.0, (double)x / w);
                // Multi-octave jagged ridge (sharp crags via 1 - |sin|!)
                double o1 = 1.0 - Math.Abs(Math.Sin(nx * Math.PI * 3.1 + seed * 0.7));
                double o2 = 1.0 - Math.Abs(Math.Sin(nx * Math.PI * 7.4 + seed * 1.9));
                double o3 = Math.Sin(nx * Math.PI * 16.3 + seed * 3.1) * 0.5 + 0.5;
                double hVal = o1 * 0.56 + o2 * 0.30 + o3 * 0.14;
                float y = h * baseYRatio - (float)(hVal * h * ampRatio);
                ridge[idx++] = new PointF(Math.Min(w, x), y);
            }
            Array.Resize(ref ridge, idx);

            var poly = new PointF[idx + 2];
            poly[0] = new PointF(0, h);
            Array.Copy(ridge, 0, poly, 1, idx);
            poly[idx + 1] = new PointF(w, h);

            int yTop = Math.Max(0, (int)(h * (baseYRatio - ampRatio) - 10));
            using (var b = new LinearGradientBrush(new Rectangle(0, yTop, w, Math.Max(10, h - yTop + 10)), topColor, botColor, 90f))
                g.FillPolygon(b, poly);

            if (rimColor.A > 0 && idx >= 2)
            {
                using (var rp = new Pen(rimColor, Math.Max(1.0f, 1.5f * sc)))
                    g.DrawLines(rp, ridge);
            }
        }

        private static void DrawTempleSilhouette(Graphics g, float cx, float baseY, float size, Color bodyCol, Color rimCol)
        {
            // Tiered Borobudur / Prambanan stepped sanctuary silhouette
            using (var b = new SolidBrush(bodyCol))
            {
                g.FillRectangle(b, cx - size * 0.65f, baseY - size * 0.22f, size * 1.30f, size * 0.26f);
                g.FillRectangle(b, cx - size * 0.48f, baseY - size * 0.42f, size * 0.96f, size * 0.22f);
                g.FillRectangle(b, cx - size * 0.32f, baseY - size * 0.60f, size * 0.64f, size * 0.20f);
                // Central stupa spire + twin side stupas
                g.FillPolygon(b, new[] { new PointF(cx - size * 0.16f, baseY - size * 0.58f), new PointF(cx, baseY - size * 1.02f), new PointF(cx + size * 0.16f, baseY - size * 0.58f) });
                g.FillPolygon(b, new[] { new PointF(cx - size * 0.40f, baseY - size * 0.40f), new PointF(cx - size * 0.30f, baseY - size * 0.72f), new PointF(cx - size * 0.20f, baseY - size * 0.40f) });
                g.FillPolygon(b, new[] { new PointF(cx + size * 0.20f, baseY - size * 0.40f), new PointF(cx + size * 0.30f, baseY - size * 0.72f), new PointF(cx + size * 0.40f, baseY - size * 0.40f) });
            }
            using (var rp = new Pen(rimCol, 1.2f))
                g.DrawLine(rp, cx, baseY - size * 1.02f, cx + size * 0.16f, baseY - size * 0.58f);
        }

        private static void DrawToriiGate(Graphics g, float cx, float baseY, float size, Color col)
        {
            using (var b = new SolidBrush(col))
            {
                // Pillars
                g.FillRectangle(b, cx - size * 0.34f, baseY - size * 0.78f, size * 0.10f, size * 0.80f);
                g.FillRectangle(b, cx + size * 0.24f, baseY - size * 0.78f, size * 0.10f, size * 0.80f);
                // Lower crossbeam (nuki)
                g.FillRectangle(b, cx - size * 0.44f, baseY - size * 0.62f, size * 0.88f, size * 0.08f);
                // Curved top lintel (kasagi)
                g.FillPolygon(b, new[] {
                    new PointF(cx - size * 0.58f, baseY - size * 0.86f),
                    new PointF(cx, baseY - size * 0.79f),
                    new PointF(cx + size * 0.58f, baseY - size * 0.86f),
                    new PointF(cx + size * 0.52f, baseY - size * 0.74f),
                    new PointF(cx - size * 0.52f, baseY - size * 0.74f)
                });
            }
        }

        private static void DrawWaterSurface(Graphics g, int w, int h, int lakeY, float glowX, float glowR, float sc, Color topWater, Color botWater, Color glowCol, Color shimmerCol)
        {
            using (var lake = new LinearGradientBrush(new Rectangle(0, lakeY, w, h - lakeY + 2), topWater, botWater, 90f))
                g.FillRectangle(lake, 0, lakeY, w, h - lakeY + 2);

            DrawRadialGlow(g, glowX, lakeY + 14 * sc, glowR * 3.4f, h * 0.11f, glowCol, 0.12f);

            for (int r = 0; r < 18; r++)
            {
                float ry = lakeY + (6f + r * 9.0f) * sc;
                if (ry > h - 6) break;
                float rw = glowR * (2.2f - r * 0.085f);
                if (rw <= 14f * sc) break;
                int a = Math.Max(16, 130 - r * 6);
                using (var rp = new SolidBrush(Color.FromArgb(a, shimmerCol.R, shimmerCol.G, shimmerCol.B)))
                    g.FillRectangle(rp, glowX - rw * 0.5f + (float)Math.Sin(r * 1.9) * 16f * sc, ry, rw, Math.Max(1.2f, 2.2f * sc));
            }
        }

        private static void DrawBambooCluster(Graphics g, float edgeX, int h, bool isLeft, float sc, Color col)
        {
            // Ink-wash style gracefully arching bamboo culms + asymmetrical drooping lance-shaped leaves
            float dir = isLeft ? 1f : -1f;
            float[] offsets = { 10f, 34f, 62f };
            float[] leans = { 92f, 138f, 68f };
            float[] heights = { 0.80f, 0.62f, 0.44f };

            for (int s = 0; s < offsets.Length; s++)
            {
                float bx = edgeX + dir * offsets[s] * sc;
                float tx = bx + dir * leans[s] * sc;
                float ty = h * (1f - heights[s]);
                PointF p0 = new PointF(bx, h + 14);
                PointF p1 = new PointF(bx + dir * 10f * sc, h * (1f - heights[s] * 0.38f));
                PointF p2 = new PointF(bx + dir * leans[s] * 0.48f * sc, h * (1f - heights[s] * 0.78f));
                PointF p3 = new PointF(tx, ty);

                float stemW = (7.2f - s * 1.5f) * sc;
                using (var pen = new Pen(col, stemW) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(pen, p0, p1, p2, p3);

                // Subtle warm-rimmed bamboo culm joints + slender asymmetrical drooping leaf sprays
                using (var jointPen = new Pen(Color.FromArgb(46, 255, 198, 134), Math.Max(1.0f, 1.4f * sc)))
                using (var twigPen = new Pen(col, Math.Max(1.2f, 1.8f * sc)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var leafBrush = new SolidBrush(col))
                {
                    int nodes = 5 - s;
                    for (int n = 1; n <= nodes; n++)
                    {
                        float t = 0.24f + ((float)n / (nodes + 0.5f)) * 0.72f;
                        float mt = 1f - t;
                        float nx = mt * mt * mt * p0.X + 3f * mt * mt * t * p1.X + 3f * mt * t * t * p2.X + t * t * t * p3.X;
                        float ny = mt * mt * mt * p0.Y + 3f * mt * mt * t * p1.Y + 3f * mt * t * t * p2.Y + t * t * t * p3.Y;
                        g.DrawLine(jointPen, nx - stemW * 0.55f, ny, nx + stemW * 0.55f, ny);

                        // Alternate graceful side twigs pointing inward toward the scene
                        if (n >= 2)
                        {
                            float twigDir = (n % 2 == 0) ? dir : (dir * 0.75f);
                            float twigLen = (30f + (n % 3) * 14f) * sc;
                            float twigEndX = nx + twigDir * twigLen;
                            float twigEndY = ny - (14f + (n % 2) * 8f) * sc;
                            g.DrawLine(twigPen, nx, ny, twigEndX, twigEndY);

                            // 3-4 tapered curved bamboo leaf blades drooping organically off twig
                            for (int l = 0; l < 4; l++)
                            {
                                float lx = nx + (twigEndX - nx) * (0.45f + l * 0.18f);
                                float ly = ny + (twigEndY - ny) * (0.45f + l * 0.18f);
                                float leafLen = (32f + ((n + l) % 3) * 12f) * sc;
                                float leafDroop = (12f + l * 7f) * sc;
                                float leafDirX = twigDir * leafLen;
                                using (var blade = new GraphicsPath())
                                {
                                    blade.StartFigure();
                                    blade.AddBezier(
                                        new PointF(lx, ly),
                                        new PointF(lx + leafDirX * 0.42f, ly - 5f * sc),
                                        new PointF(lx + leafDirX * 0.78f, ly + leafDroop * 0.45f),
                                        new PointF(lx + leafDirX, ly + leafDroop));
                                    blade.AddBezier(
                                        new PointF(lx + leafDirX, ly + leafDroop),
                                        new PointF(lx + leafDirX * 0.68f, ly + leafDroop * 0.65f + 3.8f * sc),
                                        new PointF(lx + leafDirX * 0.34f, ly + 4.2f * sc),
                                        new PointF(lx, ly));
                                    blade.CloseFigure();
                                    g.FillPath(leafBrush, blade);
                                }
                            }
                        }
                    }
                }
            }
        }

        private static void DrawSakuraBranch(Graphics g, Random rng, float startX, float startY, float endX, float endY, float sc)
        {
            float dir = endX > startX ? 1f : -1f;
            PointF p0 = new PointF(startX, startY);
            PointF p1 = new PointF(startX + (endX - startX) * 0.38f, startY - 26 * sc);
            PointF p2 = new PointF(startX + (endX - startX) * 0.74f, endY + 18 * sc);
            PointF p3 = new PointF(endX, endY);

            // Calligraphic main branch + 2 delicate forked sub-twigs
            using (var mainPen = new Pen(Color.FromArgb(220, 82, 46, 68), 6.2f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var twigPen = new Pen(Color.FromArgb(205, 88, 52, 74), 3.0f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawBezier(mainPen, p0, p1, p2, p3);
                PointF fork1 = new PointF(startX + (endX - startX) * 0.42f, startY + (endY - startY) * 0.44f);
                PointF tip1 = new PointF(fork1.X + dir * 48 * sc, fork1.Y - 34 * sc);
                g.DrawBezier(twigPen, fork1, new PointF(fork1.X + dir * 20 * sc, fork1.Y - 22 * sc), new PointF(tip1.X - dir * 10 * sc, tip1.Y + 4 * sc), tip1);

                PointF fork2 = new PointF(startX + (endX - startX) * 0.68f, startY + (endY - startY) * 0.68f);
                PointF tip2 = new PointF(fork2.X + dir * 36 * sc, fork2.Y + 26 * sc);
                g.DrawBezier(twigPen, fork2, new PointF(fork2.X + dir * 16 * sc, fork2.Y + 14 * sc), new PointF(tip2.X - dir * 8 * sc, tip2.Y - 4 * sc), tip2);

                // Layered painterly blossom clusters along branch & sub-twigs
                PointF[] anchors = {
                    new PointF(startX + (endX - startX) * 0.28f, startY + (endY - startY) * 0.30f),
                    fork1, tip1, fork2, tip2, p3
                };
                foreach (var a in anchors)
                {
                    for (int b = 0; b < 9; b++)
                    {
                        float ox = (float)((rng.NextDouble() - 0.5) * 44 * sc);
                        float oy = (float)((rng.NextDouble() - 0.5) * 32 * sc);
                        float br = (float)((8.5 + rng.NextDouble() * 14.5) * sc);
                        int tone = b % 3;
                        Color c = tone == 0
                            ? Color.FromArgb(rng.Next(175, 225), 232, 134, 174)   // deep sakura rose shadow
                            : tone == 1
                                ? Color.FromArgb(rng.Next(185, 238), 252, 184, 212) // mid blossom pink
                                : Color.FromArgb(rng.Next(195, 245), 255, 232, 242); // sunlit petal highlight
                        using (var bb = new SolidBrush(c))
                            g.FillEllipse(bb, a.X + ox - br * 0.5f, a.Y + oy - br * 0.45f, br, br * 0.88f);
                    }
                }
            }
        }

        private static void DrawPineBank(Graphics g, float xStart, float xEnd, float baseY, float sc, Color col, int count, Random rng)
        {
            using (var b = new SolidBrush(col))
            {
                for (int i = 0; i < count; i++)
                {
                    float t = (float)i / Math.Max(1, count - 1);
                    float tx = xStart + (xEnd - xStart) * t;
                    float th = (float)((26 + rng.NextDouble() * 44) * sc);
                    float tw = th * 0.36f;
                    // 3 stacked pine tiers
                    for (int tier = 0; tier < 3; tier++)
                    {
                        float ty = baseY - th * (0.28f + tier * 0.25f);
                        float tierH = th * (0.48f - tier * 0.08f);
                        float tierW = tw * (1.0f - tier * 0.24f);
                        g.FillPolygon(b, new[] {
                            new PointF(tx, ty - tierH),
                            new PointF(tx - tierW, ty),
                            new PointF(tx + tierW, ty)
                        });
                    }
                }
            }
        }

        private static void DrawCyberSkyline(Graphics g, Random rng, int w, float horizonY, float sc)
        {
            using (var bldg = new SolidBrush(Color.FromArgb(252, 10, 6, 24)))
            using (var winCyan = new SolidBrush(Color.FromArgb(175, 34, 211, 238)))
            using (var winPink = new SolidBrush(Color.FromArgb(165, 244, 114, 182)))
            {
                float x = w * 0.04f;
                while (x < w * 0.96f)
                {
                    // Leave a breathing gap around center sun (0.42..0.58)
                    if (x > w * 0.40f && x < w * 0.58f) { x += 26f * sc; continue; }
                    float bw = (float)((18 + rng.NextDouble() * 30) * sc);
                    float bh = (float)((24 + rng.NextDouble() * 78) * sc);
                    g.FillRectangle(bldg, x, horizonY - bh, bw, bh + 2);
                    int rows = (int)(bh / (10 * sc));
                    for (int r = 1; r < rows; r += 2)
                    {
                        if (rng.NextDouble() < 0.45) continue;
                        var wb = rng.NextDouble() < 0.65 ? winCyan : winPink;
                        g.FillRectangle(wb, x + 4 * sc, horizonY - bh + r * 9 * sc, Math.Max(2f, bw - 8 * sc), 2.2f * sc);
                    }
                    x += bw + (float)((4 + rng.NextDouble() * 14) * sc);
                }
            }
        }

        private static void DrawFireflies(Graphics g, Random rng, int w, int h, float minYRatio, float maxYRatio, int count, float sc, Color c)
        {
            for (int i = 0; i < count; i++)
            {
                float fx = (float)(rng.NextDouble() * w);
                float fy = (float)(h * (minYRatio + rng.NextDouble() * (maxYRatio - minYRatio)));
                float r = (float)((5.5 + rng.NextDouble() * 7.5) * sc);
                DrawRadialGlow(g, fx, fy, r, r, Color.FromArgb(rng.Next(95, 185), c.R, c.G, c.B), 0.15f);
                using (var core = new SolidBrush(Color.FromArgb(245, 255, 250, 214)))
                    g.FillEllipse(core, fx - 1.3f * sc, fy - 1.3f * sc, 2.6f * sc, 2.6f * sc);
            }
        }

        private static void DrawCinematicVignette(Graphics g, int w, int h, byte edgeAlpha)
        {
            // Ellipse covers full diagonal (1.55 > sqrt(2) = 1.414) for 100% seamless corner shading with zero corner arcs
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(-w * 0.28f, -h * 0.28f, w * 1.56f, h * 1.56f);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterPoint = new PointF(w * 0.5f, h * 0.48f);
                    pgb.CenterColor = Color.FromArgb(0, 0, 0, 0);
                    pgb.SurroundColors = new[] { Color.FromArgb(edgeAlpha, 4, 5, 12) };
                    pgb.FocusScales = new PointF(0.42f, 0.42f);
                    g.FillRectangle(pgb, 0, 0, w, h);
                }
            }
        }

        private static void ApplySubtleFilmDither(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int total = bd.Stride * h;
                byte[] buf = new byte[total];
                Marshal.Copy(bd.Scan0, buf, 0, total);
                uint seed = 0x517CC1B7;
                for (int i = 0; i < total; i += 4)
                {
                    seed = seed * 1664525u + 1013904223u;
                    int d = (int)((seed >> 29) & 3) - 1; // -1..+2 micro film grain eliminates 8-bit banding
                    if (d == 0) continue;
                    buf[i] = (byte)Clamp(buf[i] + d);
                    buf[i + 1] = (byte)Clamp(buf[i + 1] + d);
                    buf[i + 2] = (byte)Clamp(buf[i + 2] + d);
                }
                Marshal.Copy(buf, 0, bd.Scan0, total);
            }
            finally
            {
                bmp.UnlockBits(bd);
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
            // Render silky continuous feathered aurora plumes with generous overlap (smooth flowing ribbons, zero vertical ribbing)
            int plumes = 44;
            float rx = ((float)w / plumes) * 2.75f;
            for (int i = 0; i <= plumes; i++)
            {
                float nx = (float)i / plumes;
                float x = nx * w;
                double sway = Math.Sin(nx * Math.PI * 2.2 + phase) * h * 0.088
                            + Math.Cos(nx * Math.PI * 4.4 + phase * 1.3) * h * 0.030;
                double intensity = 0.36 + 0.64 * Math.Pow(Math.Sin(nx * Math.PI * 1.7 + phase * 0.7) * 0.5 + 0.5, 1.35);
                float ry = (float)(h * bandHeightRatio * 0.62 * (0.72 + 0.52 * intensity));
                float cy = (float)(h * yCenterRatio + sway);
                if (ry < 16) continue;

                int aPeak = Math.Min(120, (int)(peakCol.A * 0.44 * intensity));
                int aMid = Math.Min(100, (int)(midCol.A * 0.38 * intensity));
                DrawRadialGlow(g, x, cy - ry * 0.25f, rx, ry * 1.05f, Color.FromArgb(aMid, midCol.R, midCol.G, midCol.B), 0.08f);
                DrawRadialGlow(g, x, cy + ry * 0.20f, rx * 0.90f, ry * 0.70f, Color.FromArgb(aPeak, peakCol.R, peakCol.G, peakCol.B), 0.12f);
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
