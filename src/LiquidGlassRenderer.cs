using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuraBar
{
    public class WallpaperSurfaceInfo
    {
        public bool IsLightRegion;
        public double AvgLuminance;
        public System.Windows.Media.Color DominantAccent;
        public string DominantAccentHex;
        public string WallpaperSignature;
    }

    /// <summary>
    /// Renders genuine optical-refraction Liquid Glass backdrops by sampling the real desktop wallpaper
    /// behind the bar's exact screen coordinates, applying a fast separable blur, and warping the curved
    /// capsule perimeter with SDF normal displacement + chromatic dispersion + Fresnel specular rim glow.
    /// Also analyzes local wallpaper brightness & dominant palette so the permanent Wallpaper HUD adapts automatically.
    /// </summary>
    internal static class LiquidGlassRenderer
    {
        private static readonly object _cacheLock = new object();
        private static string _cachedWallpaperPath;
        private static string _cachedWallpaperStyle;
        private static DateTime _cachedWallpaperMtime;
        private static readonly Dictionary<string, Bitmap> _cacheByRes = new Dictionary<string, Bitmap>();
        private static Bitmap _cachedScaledScreen;
        private static System.Windows.Media.Color _cachedAccent = System.Windows.Media.Color.FromRgb(220, 76, 62);
        private static bool _accentComputed;

        public static void ReleaseWallpaperCache()
        {
            lock (_cacheLock)
            {
                foreach (var kv in _cacheByRes)
                {
                    try { if (kv.Value != null) kv.Value.Dispose(); } catch { }
                }
                _cacheByRes.Clear();
                _cachedScaledScreen = null;
                _cachedWallpaperPath = null;
                _accentComputed = false;
            }
        }

        public static string GetCurrentWallpaperSignature()
        {
            string wpPath = NativeMethods.GetWallpaperPath();
            if (string.IsNullOrEmpty(wpPath)) return "fallback";
            try
            {
                var fi = new FileInfo(wpPath);
                return wpPath + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length;
            }
            catch
            {
                return wpPath;
            }
        }

        private static string ReadWallpaperStyle()
        {
            try
            {
                using (var desk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                {
                    if (desk != null) return (desk.GetValue("WallpaperStyle") as string) ?? "10";
                }
            }
            catch { }
            return "10";
        }

        private static void EnsureWallpaperCache(int screenW, int screenH)
        {
            // Store wallpaper at half screen resolution (75% less RAM, fast rendering!)
            int cacheW = Math.Max(160, screenW / 2);
            int cacheH = Math.Max(90, screenH / 2);

            string wpPath = NativeMethods.GetWallpaperPath();
            string wpStyle = ReadWallpaperStyle();
            DateTime mtime = DateTime.MinValue;
            if (!string.IsNullOrEmpty(wpPath))
            {
                try { mtime = File.GetLastWriteTimeUtc(wpPath); } catch { }
            }

            if (_cachedWallpaperPath != wpPath ||
                _cachedWallpaperStyle != wpStyle ||
                _cachedWallpaperMtime != mtime)
            {
                foreach (var kv in _cacheByRes)
                {
                    try { if (kv.Value != null) kv.Value.Dispose(); } catch { }
                }
                _cacheByRes.Clear();
                _cachedScaledScreen = null;
                _cachedWallpaperPath = wpPath;
                _cachedWallpaperStyle = wpStyle;
                _cachedWallpaperMtime = mtime;
                _accentComputed = false;
            }

            string resKey = cacheW + "x" + cacheH;
            Bitmap existing;
            if (_cacheByRes.TryGetValue(resKey, out existing) && existing != null)
            {
                _cachedScaledScreen = existing;
                return;
            }

            if (_cacheByRes.Count >= 4)
            {
                foreach (var kv in _cacheByRes)
                {
                    try { if (kv.Value != null) kv.Value.Dispose(); } catch { }
                }
                _cacheByRes.Clear();
            }

            Bitmap canvas = new Bitmap(cacheW, cacheH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.InterpolationMode = InterpolationMode.Bilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;

                var bg = NativeMethods.GetDesktopFallbackColor();
                g.Clear(System.Drawing.Color.FromArgb(255, bg.R, bg.G, bg.B));

                if (!string.IsNullOrEmpty(wpPath) && File.Exists(wpPath))
                {
                    try
                    {
                        using (FileStream fs = new FileStream(wpPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (Image img = Image.FromStream(fs))
                        {
                            double scaleX = (double)cacheW / img.Width;
                            double scaleY = (double)cacheH / img.Height;
                            if (wpStyle == "2") // Stretch
                            {
                                g.DrawImage(img, 0, 0, cacheW, cacheH);
                            }
                            else if (wpStyle == "0") // Center (1:1 physical scaled to half-res cache)
                            {
                                double halfRatio = (double)cacheW / Math.Max(1, screenW);
                                int drawW = Math.Max(1, (int)Math.Round(img.Width * halfRatio));
                                int drawH = Math.Max(1, (int)Math.Round(img.Height * halfRatio));
                                g.DrawImage(img, (cacheW - drawW) / 2, (cacheH - drawH) / 2, drawW, drawH);
                            }
                            else if (wpStyle == "6") // Fit
                            {
                                double scale = Math.Min(scaleX, scaleY);
                                int drawW = (int)Math.Ceiling(img.Width * scale);
                                int drawH = (int)Math.Ceiling(img.Height * scale);
                                g.DrawImage(img, (cacheW - drawW) / 2, (cacheH - drawH) / 2, drawW, drawH);
                            }
                            else // "10" Fill (default)
                            {
                                double scale = Math.Max(scaleX, scaleY);
                                int drawW = (int)Math.Ceiling(img.Width * scale);
                                int drawH = (int)Math.Ceiling(img.Height * scale);
                                g.DrawImage(img, (cacheW - drawW) / 2, (cacheH - drawH) / 2, drawW, drawH);
                            }
                        }
                    }
                    catch { }
                }
            }

            _cacheByRes[cacheW + "x" + cacheH] = canvas;
            _cachedScaledScreen = canvas;
        }

        /// <summary>
        /// Extracts a harmonious, high-clarity accent color from the entire cached wallpaper
        /// using weighted hue-saturation histogram bucketing (prefers rich signature hues like maple crimson, ocean blue, etc.).
        /// </summary>
        public static System.Windows.Media.Color ExtractWallpaperAccent(double dpiScaleX = 1.0, double dpiScaleY = 1.0)
        {
            lock (_cacheLock)
            {
            int screenW = Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpiScaleX));
            int screenH = Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpiScaleY));
            EnsureWallpaperCache(screenW, screenH);
            if (_accentComputed) return _cachedAccent;
            if (_cachedScaledScreen == null) return System.Windows.Media.Color.FromRgb(59, 130, 246);

            try
            {
                int w = _cachedScaledScreen.Width;
                int h = _cachedScaledScreen.Height;
                byte[] pixels = new byte[w * h * 4];
                BitmapData bd = _cachedScaledScreen.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                Marshal.Copy(bd.Scan0, pixels, 0, pixels.Length);
                _cachedScaledScreen.UnlockBits(bd);

                // 24 hue buckets (15 deg each)
                double[] bucketScore = new double[24];
                double[] bucketR = new double[24];
                double[] bucketG = new double[24];
                double[] bucketB = new double[24];
                double[] bucketW = new double[24];

                int step = 4;
                for (int y = 0; y < h; y += step)
                {
                    int row = y * w;
                    for (int x = 0; x < w; x += step)
                    {
                        int idx = (row + x) * 4;
                        byte b = pixels[idx];
                        byte g = pixels[idx + 1];
                        byte r = pixels[idx + 2];

                        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
                        double max = Math.Max(rf, Math.Max(gf, bf));
                        double min = Math.Min(rf, Math.Min(gf, bf));
                        double delta = max - min;
                        if (delta < 0.08) continue; // ignore near-grayscale fog/black/white

                        double sat = (max <= 0.001) ? 0 : (delta / max);
                        double lum = 0.299 * rf + 0.587 * gf + 0.114 * bf;
                        if (sat < 0.22 || lum < 0.12 || lum > 0.88) continue;

                        double hue;
                        if (max == rf) hue = 60.0 * (((gf - bf) / delta) % 6.0);
                        else if (max == gf) hue = 60.0 * (((bf - rf) / delta) + 2.0);
                        else hue = 60.0 * (((rf - gf) / delta) + 4.0);
                        if (hue < 0) hue += 360.0;

                        int bi = ((int)(hue / 15.0)) % 24;
                        double weight = sat * sat * (1.0 - Math.Abs(lum - 0.48));
                        bucketScore[bi] += weight;
                        bucketR[bi] += r * weight;
                        bucketG[bi] += g * weight;
                        bucketB[bi] += b * weight;
                        bucketW[bi] += weight;
                    }
                }

                int best = -1;
                double bestScore = 0;
                for (int i = 0; i < 24; i++)
                {
                    if (bucketScore[i] > bestScore)
                    {
                        bestScore = bucketScore[i];
                        best = i;
                    }
                }

                if (best >= 0 && bucketW[best] > 0.01)
                {
                    double r = bucketR[best] / bucketW[best];
                    double g = bucketG[best] / bucketW[best];
                    double b = bucketB[best] / bucketW[best];

                    // Boost vibrancy slightly so natural artwork hues (e.g. maple red) stay crisp & rich
                    double lum = 0.299 * r + 0.587 * g + 0.114 * b;
                    double satBoost = 1.38;
                    r = Math.Max(0, Math.Min(255, lum + (r - lum) * satBoost));
                    g = Math.Max(0, Math.Min(255, lum + (g - lum) * satBoost));
                    b = Math.Max(0, Math.Min(255, lum + (b - lum) * satBoost));

                    lum = 0.299 * r + 0.587 * g + 0.114 * b;
                    if (lum < 102)
                    {
                        double boost = 102.0 / Math.Max(1.0, lum);
                        r = Math.Min(238, r * boost);
                        g = Math.Min(238, g * boost);
                        b = Math.Min(238, b * boost);
                    }
                    else if (lum > 180)
                    {
                        double damp = 170.0 / lum;
                        r *= damp; g *= damp; b *= damp;
                    }

                    _cachedAccent = System.Windows.Media.Color.FromRgb((byte)Math.Round(r), (byte)Math.Round(g), (byte)Math.Round(b));
                    _accentComputed = true;
                    return _cachedAccent;
                }
            }
            catch { }

            _cachedAccent = System.Windows.Media.Color.FromRgb(59, 130, 246);
            _accentComputed = true;
            return _cachedAccent;
            }
        }

        /// <summary>
        /// Analyzes the exact wallpaper area behind a Desktop HUD region to determine
        /// whether dark ink (for bright skies/mist) or light ink (for dark backgrounds) provides optimal harmony.
        /// </summary>
        public static WallpaperSurfaceInfo AnalyzeRegion(double leftDip, double topDip, double widthDip, double heightDip, double dpiScaleX = 1.0, double dpiScaleY = 1.0, Rectangle? monitorBoundsPx = null)
        {
            lock (_cacheLock)
            {
            int screenW = monitorBoundsPx.HasValue
                ? Math.Max(1, monitorBoundsPx.Value.Width)
                : Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpiScaleX));
            int screenH = monitorBoundsPx.HasValue
                ? Math.Max(1, monitorBoundsPx.Value.Height)
                : Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpiScaleY));
            EnsureWallpaperCache(screenW, screenH);

            var accent = ExtractWallpaperAccent(dpiScaleX, dpiScaleY);
            var info = new WallpaperSurfaceInfo
            {
                IsLightRegion = false,
                AvgLuminance = 40,
                DominantAccent = accent,
                DominantAccentHex = string.Format("#{0:X2}{1:X2}{2:X2}", accent.R, accent.G, accent.B),
                WallpaperSignature = GetCurrentWallpaperSignature()
            };

            if (_cachedScaledScreen == null) return info;

            try
            {
                int cw = _cachedScaledScreen.Width;
                int ch = _cachedScaledScreen.Height;
                int x0 = Math.Max(0, Math.Min(cw - 1, (int)Math.Round(leftDip * dpiScaleX * 0.5)));
                int y0 = Math.Max(0, Math.Min(ch - 1, (int)Math.Round(topDip * dpiScaleY * 0.5)));
                int x1 = Math.Max(x0 + 1, Math.Min(cw, (int)Math.Round((leftDip + widthDip) * dpiScaleX * 0.5)));
                int y1 = Math.Max(y0 + 1, Math.Min(ch, (int)Math.Round((topDip + heightDip) * dpiScaleY * 0.5)));

                int rw = x1 - x0;
                int rh = y1 - y0;
                if (rw <= 0 || rh <= 0) return info;

                byte[] buf = new byte[rw * rh * 4];
                BitmapData bd = _cachedScaledScreen.LockBits(new Rectangle(x0, y0, rw, rh), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                int stride = bd.Stride;
                IntPtr ptr = bd.Scan0;
                for (int row = 0; row < rh; row++)
                {
                    Marshal.Copy(IntPtr.Add(ptr, row * stride), buf, row * rw * 4, rw * 4);
                }
                _cachedScaledScreen.UnlockBits(bd);

                double sumLum = 0;
                int count = 0;
                int step = 2;
                for (int y = 0; y < rh; y += step)
                {
                    int rOff = y * rw;
                    for (int x = 0; x < rw; x += step)
                    {
                        int idx = (rOff + x) * 4;
                        double lum = 0.299 * buf[idx + 2] + 0.587 * buf[idx + 1] + 0.114 * buf[idx];
                        sumLum += lum;
                        count++;
                    }
                }

                if (count > 0)
                {
                    info.AvgLuminance = sumLum / count;
                    // > 142 = bright sky/paper/mist -> dark ink typography blends like native artwork!
                    info.IsLightRegion = info.AvgLuminance >= 142.0;
                }
            }
            catch { }

            return info;
            }
        }

        /// <summary>
        /// Renders a genuine Monolith-style optical refraction Liquid Glass brush for the floating dock capsule.
        /// </summary>
        public static System.Windows.Media.Brush RenderBackdropBrush(
            double dockLeftDip,
            double dockTopDip,
            double dockWidthDip,
            double dockHeightDip,
            double cornerRadiusDip,
            double dpiScaleX,
            double dpiScaleY,
            AuraTheme theme,
            int opacityPercent,
            Rectangle? monitorBoundsPx = null)
        {
            if (dockWidthDip < 24 || dockHeightDip < 20)
                return theme.BarBackground;

            try
            {
                byte[] srcPixels;
                int fullW = Math.Max(4, (int)Math.Round(dockWidthDip * dpiScaleX));
                int fullH = Math.Max(4, (int)Math.Round(dockHeightDip * dpiScaleY));
                int w = Math.Max(4, fullW / 2);
                int h = Math.Max(4, fullH / 2);

                int pad = 14;
                int srcX = (int)Math.Round(dockLeftDip * dpiScaleX * 0.5) - pad;
                int srcY = (int)Math.Round(dockTopDip * dpiScaleY * 0.5) - pad;
                int workW = w + pad * 2;
                int workH = h + pad * 2;
                srcPixels = new byte[workW * workH * 4];

                lock (_cacheLock)
                {
                    int screenW = monitorBoundsPx.HasValue
                        ? Math.Max(1, monitorBoundsPx.Value.Width)
                        : Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenWidth * dpiScaleX));
                    int screenH = monitorBoundsPx.HasValue
                        ? Math.Max(1, monitorBoundsPx.Value.Height)
                        : Math.Max(1, (int)Math.Round(SystemParameters.PrimaryScreenHeight * dpiScaleY));
                    EnsureWallpaperCache(screenW, screenH);
                    if (_cachedScaledScreen == null)
                        return theme.BarBackground;

                    using (Bitmap crop = new Bitmap(workW, workH, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(crop))
                        {
                            g.InterpolationMode = InterpolationMode.Bilinear;
                            g.Clear(System.Drawing.Color.FromArgb(255, 22, 24, 30));
                            Rectangle destRect = new Rectangle(0, 0, workW, workH);
                            Rectangle srcRect = new Rectangle(srcX, srcY, workW, workH);
                            g.DrawImage(_cachedScaledScreen, destRect, srcRect, GraphicsUnit.Pixel);
                        }

                        BitmapData bd = crop.LockBits(new Rectangle(0, 0, workW, workH), ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        Marshal.Copy(bd.Scan0, srcPixels, 0, srcPixels.Length);
                        crop.UnlockBits(bd);
                    }
                }

                // Fast separable 2-pass blur (LiquidClear = sharper lens, DarkGlass/LightGlass = silky frost)
                bool isClear = (theme.Id == "LiquidClear");
                int blurR = isClear ? 4 : 8;
                byte[] blurred = BoxBlur(srcPixels, workW, workH, blurR);
                blurred = BoxBlur(blurred, workW, workH, Math.Max(1, blurR / 2));

                byte[] output = new byte[w * h * 4];
                float halfW = w * 0.5f;
                float halfH = h * 0.5f;
                float radius = (float)Math.Min(Math.Min(halfW - 1, halfH - 1), cornerRadiusDip * dpiScaleX * 0.5);
                float rimDepth = Math.Max(5f, Math.Min(halfH * 0.72f, 13f));
                float refract = isClear ? 7.5f : 5.2f;
                float chroma = isClear ? 1.8f : 1.2f;

                int clampedOp = Math.Max(10, Math.Min(92, opacityPercent));
                float tintA = (isClear ? clampedOp * 0.55f : clampedOp * 0.82f) / 100f;
                float invTintA = 1f - tintA;

                float tintR, tintG, tintB;
                if (!theme.IsDark)
                {
                    tintR = 246f; tintG = 249f; tintB = 255f;
                }
                else if (theme.Id == "MidnightAura")
                {
                    tintR = 22f; tintG = 16f; tintB = 46f;
                }
                else
                {
                    tintR = 14f + theme.AccentColor.R / 18f;
                    tintG = 16f + theme.AccentColor.G / 18f;
                    tintB = 22f + theme.AccentColor.B / 18f;
                }

                byte outAlpha = isClear ? (byte)222 : (byte)236;

                for (int y = 0; y < h; y++)
                {
                    float py = y + 0.5f - halfH;
                    float ay = Math.Abs(py);
                    float qy = ay - (halfH - radius);

                    for (int x = 0; x < w; x++)
                    {
                        float px = x + 0.5f - halfW;
                        float ax = Math.Abs(px);
                        float qx = ax - (halfW - radius);

                        float dxOut = qx > 0 ? qx : 0;
                        float dyOut = qy > 0 ? qy : 0;
                        float outDist = (float)Math.Sqrt(dxOut * dxOut + dyOut * dyOut);
                        float inDist = Math.Min(Math.Max(qx, qy), 0f);
                        float sdf = outDist + inDist - radius;

                        float distFromEdge = -sdf;
                        if (distFromEdge < 0f) distFromEdge = 0f;

                        float nx = 0f, ny = 0f;
                        if (qx > 0 && qy > 0)
                        {
                            float len = (float)Math.Sqrt(qx * qx + qy * qy) + 0.0001f;
                            nx = -(px >= 0 ? 1f : -1f) * (qx / len);
                            ny = -(py >= 0 ? 1f : -1f) * (qy / len);
                        }
                        else if (qx > qy)
                        {
                            nx = -(px >= 0 ? 1f : -1f);
                        }
                        else
                        {
                            ny = -(py >= 0 ? 1f : -1f);
                        }

                        float rimT = 1f - Math.Min(1f, distFromEdge / rimDepth);
                        float bend = rimT * rimT * refract;

                        float baseX = x + pad + nx * bend;
                        float baseY = y + pad + ny * bend;

                        float cShift = rimT * rimT * chroma;
                        float sampleR = SampleChannel(blurred, workW, workH, baseX + nx * cShift, baseY + ny * cShift, 2);
                        float sampleG = SampleChannel(blurred, workW, workH, baseX, baseY, 1);
                        float sampleB = SampleChannel(blurred, workW, workH, baseX - nx * cShift, baseY - ny * cShift, 0);

                        // Subtle saturation lift so underlying maple/river tones shine warmly through glass
                        float lum = 0.299f * sampleR + 0.587f * sampleG + 0.114f * sampleB;
                        float sat = isClear ? 1.22f : 1.14f;
                        sampleR = ClampByte(lum + (sampleR - lum) * sat);
                        sampleG = ClampByte(lum + (sampleG - lum) * sat);
                        sampleB = ClampByte(lum + (sampleB - lum) * sat);

                        float r = sampleR * invTintA + tintR * tintA;
                        float g = sampleG * invTintA + tintG * tintA;
                        float b = sampleB * invTintA + tintB * tintA;

                        // Fresnel specular rim glow (overhead glass light catch)
                        if (rimT > 0.05f)
                        {
                            float topBias = (ny > 0 ? 1.0f : 0.42f);
                            float fresnelGain = isClear ? 86f : 62f;
                            float fresnel = rimT * rimT * rimT * fresnelGain * topBias;
                            r = ClampByte(r + fresnel);
                            g = ClampByte(g + fresnel * 1.02f);
                            b = ClampByte(b + fresnel * 1.05f);
                        }

                        int idx = (y * w + x) * 4;
                        output[idx + 0] = (byte)b;
                        output[idx + 1] = (byte)g;
                        output[idx + 2] = (byte)r;
                        output[idx + 3] = outAlpha;
                    }
                }

                WriteableBitmap wb = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
                wb.WritePixels(new Int32Rect(0, 0, w, h), output, w * 4, 0);
                wb.Freeze();

                ImageBrush brush = new ImageBrush(wb);
                brush.Stretch = Stretch.Fill;
                RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
                brush.Freeze();
                return brush;
            }
            catch
            {
                return theme.BarBackground;
            }
        }

        private static float SampleChannel(byte[] buf, int w, int h, float fx, float fy, int channel)
        {
            if (fx < 0) fx = 0;
            if (fy < 0) fy = 0;
            if (fx > w - 1.001f) fx = w - 1.001f;
            if (fy > h - 1.001f) fy = h - 1.001f;

            int x0 = (int)fx;
            int y0 = (int)fy;
            int x1 = Math.Min(w - 1, x0 + 1);
            int y1 = Math.Min(h - 1, y0 + 1);
            float tx = fx - x0;
            float ty = fy - y0;

            int i00 = (y0 * w + x0) * 4 + channel;
            int i10 = (y0 * w + x1) * 4 + channel;
            int i01 = (y1 * w + x0) * 4 + channel;
            int i11 = (y1 * w + x1) * 4 + channel;

            float top = buf[i00] + (buf[i10] - buf[i00]) * tx;
            float bot = buf[i01] + (buf[i11] - buf[i01]) * tx;
            return top + (bot - top) * ty;
        }

        private static float ClampByte(float v)
        {
            if (v < 0f) return 0f;
            if (v > 255f) return 255f;
            return v;
        }

        private static byte[] BoxBlur(byte[] src, int w, int h, int radius)
        {
            byte[] temp = new byte[src.Length];
            byte[] dst = new byte[src.Length];
            int div = radius * 2 + 1;

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                int sumB = 0, sumG = 0, sumR = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int cx = Math.Max(0, Math.Min(w - 1, k));
                    int idx = (row + cx) * 4;
                    sumB += src[idx];
                    sumG += src[idx + 1];
                    sumR += src[idx + 2];
                }
                for (int x = 0; x < w; x++)
                {
                    int outIdx = (row + x) * 4;
                    temp[outIdx] = (byte)(sumB / div);
                    temp[outIdx + 1] = (byte)(sumG / div);
                    temp[outIdx + 2] = (byte)(sumR / div);
                    temp[outIdx + 3] = 255;

                    int remX = Math.Max(0, x - radius);
                    int addX = Math.Min(w - 1, x + radius + 1);
                    int rIdx = (row + remX) * 4;
                    int aIdx = (row + addX) * 4;
                    sumB += src[aIdx] - src[rIdx];
                    sumG += src[aIdx + 1] - src[rIdx + 1];
                    sumR += src[aIdx + 2] - src[rIdx + 2];
                }
            }

            for (int x = 0; x < w; x++)
            {
                int sumB = 0, sumG = 0, sumR = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int cy = Math.Max(0, Math.Min(h - 1, k));
                    int idx = (cy * w + x) * 4;
                    sumB += temp[idx];
                    sumG += temp[idx + 1];
                    sumR += temp[idx + 2];
                }
                for (int y = 0; y < h; y++)
                {
                    int outIdx = (y * w + x) * 4;
                    dst[outIdx] = (byte)(sumB / div);
                    dst[outIdx + 1] = (byte)(sumG / div);
                    dst[outIdx + 2] = (byte)(sumR / div);
                    dst[outIdx + 3] = 255;

                    int remY = Math.Max(0, y - radius);
                    int addY = Math.Min(h - 1, y + radius + 1);
                    int rIdx = (remY * w + x) * 4;
                    int aIdx = (addY * w + x) * 4;
                    sumB += temp[aIdx] - temp[rIdx];
                    sumG += temp[aIdx + 1] - temp[rIdx + 1];
                    sumR += temp[aIdx + 2] - temp[rIdx + 2];
                }
            }

            return dst;
        }
    }
}
