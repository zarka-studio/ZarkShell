using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AuraBar
{
    public class AuraTheme
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public bool IsDark { get; set; }
        public bool UseGlassBackdrop { get; set; }
        public double BorderWidth { get; set; }
        public Brush BarBackground { get; set; }
        public Brush FlyoutTint { get; set; }
        public Brush PillBg { get; set; }
        public Brush PillHoverBg { get; set; }
        public Brush PillActiveBg { get; set; }
        public Brush BorderStroke { get; set; }
        public Brush TextPrimary { get; set; }
        public Brush TextSecondary { get; set; }
        public Color AccentColor { get; set; }
        public Brush Accent { get; set; }
        public Brush AccentSoft { get; set; }
        public Brush AccentGlow { get; set; }
        public Brush Separator { get; set; }
        public Brush HudCardBg { get; set; }
        public Brush HudCardBorder { get; set; }
        public Brush HudTrackBg { get; set; }

        public static readonly Dictionary<string, string> NamedAccents = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "blue", "#3B82F6" },
            { "biru", "#3B82F6" },
            { "pink", "#EC4899" },
            { "merah muda", "#EC4899" },
            { "rose", "#F43F5E" },
            { "red", "#EF4444" },
            { "merah", "#EF4444" },
            { "purple", "#A855F7" },
            { "violet", "#8B5CF6" },
            { "ungu", "#A855F7" },
            { "cyan", "#06B6D4" },
            { "teal", "#14B8A6" },
            { "green", "#22C55E" },
            { "emerald", "#10B981" },
            { "hijau", "#22C55E" },
            { "amber", "#F59E0B" },
            { "orange", "#F97316" },
            { "oranye", "#F97316" },
            { "yellow", "#EAB308" },
            { "kuning", "#EAB308" },
            { "white", "#E2E8F0" },
            { "putih", "#E2E8F0" }
        };

        public static AuraTheme Get(string id, string accentHex = "#3B82F6", int opacityPercent = 42)
        {
            Color accColor;
            try { accColor = (Color)ColorConverter.ConvertFromString(string.IsNullOrEmpty(accentHex) ? "#3B82F6" : accentHex); }
            catch { accColor = (Color)ColorConverter.ConvertFromString("#3B82F6"); }

            var accentBrush = new SolidColorBrush(accColor); accentBrush.Freeze();
            var accentSoft = new SolidColorBrush(Color.FromArgb(52, accColor.R, accColor.G, accColor.B)); accentSoft.Freeze();
            var accentGlow = new SolidColorBrush(Color.FromArgb(100, accColor.R, accColor.G, accColor.B)); accentGlow.Freeze();

            string tid = string.IsNullOrEmpty(id) ? "DarkGlass" : id;

            // --- NON-GLASS SOLID / MATTE / DEVELOPER / NEON THEMES (0% blur overhead, razor-sharp legibility!) ---
            if (tid == "OledPitch")
            {
                return new AuraTheme
                {
                    Id = tid,
                    DisplayName = "OLED Pitch",
                    IsDark = true,
                    UseGlassBackdrop = false,
                    BorderWidth = 1.0,
                    BarBackground = BrushFromHex("#F5090B10"),
                    FlyoutTint = BrushFromHex("#FA0A0C12"),
                    PillBg = BrushFromHex("#FF141822"),
                    PillHoverBg = BrushFromHex("#FF1E2433"),
                    PillActiveBg = accentSoft,
                    BorderStroke = BrushFromHex("#FF232938"),
                    TextPrimary = BrushFromHex("#F8FAFC"),
                    TextSecondary = BrushFromHex("#94A3B8"),
                    AccentColor = accColor,
                    Accent = accentBrush,
                    AccentSoft = accentSoft,
                    AccentGlow = accentGlow,
                    Separator = BrushFromHex("#FF222836"),
                    HudCardBg = BrushFromHex("#EE0B0E15"),
                    HudCardBorder = BrushFromHex("#FF222838"),
                    HudTrackBg = BrushFromHex("#FF1A202E")
                };
            }
            if (tid == "WarmPaper")
            {
                return new AuraTheme
                {
                    Id = tid,
                    DisplayName = "Warm Paper",
                    IsDark = false,
                    UseGlassBackdrop = false,
                    BorderWidth = 1.1,
                    BarBackground = BrushFromHex("#FAF5F1E8"),
                    FlyoutTint = BrushFromHex("#FCF7F3EB"),
                    PillBg = BrushFromHex("#FFEAE3D5"),
                    PillHoverBg = BrushFromHex("#FFDFD6C5"),
                    PillActiveBg = accentSoft,
                    BorderStroke = BrushFromHex("#FFD4C9B6"),
                    TextPrimary = BrushFromHex("#1C1917"),
                    TextSecondary = BrushFromHex("#57534E"),
                    AccentColor = accColor,
                    Accent = accentBrush,
                    AccentSoft = accentSoft,
                    AccentGlow = accentGlow,
                    Separator = BrushFromHex("#FFD6CCBA"),
                    HudCardBg = BrushFromHex("#F2F5F0E6"),
                    HudCardBorder = BrushFromHex("#FFD5CBB8"),
                    HudTrackBg = BrushFromHex("#FFE3DAC8")
                };
            }
            if (tid == "CatppuccinMocha")
            {
                return new AuraTheme
                {
                    Id = tid,
                    DisplayName = "Catppuccin",
                    IsDark = true,
                    UseGlassBackdrop = false,
                    BorderWidth = 1.1,
                    BarBackground = BrushFromHex("#F71E1E2E"),
                    FlyoutTint = BrushFromHex("#FA1E1E2E"),
                    PillBg = BrushFromHex("#FF313244"),
                    PillHoverBg = BrushFromHex("#FF45475A"),
                    PillActiveBg = accentSoft,
                    BorderStroke = BrushFromHex("#FF45475A"),
                    TextPrimary = BrushFromHex("#CDD6F4"),
                    TextSecondary = BrushFromHex("#A6ADC8"),
                    AccentColor = accColor,
                    Accent = accentBrush,
                    AccentSoft = accentSoft,
                    AccentGlow = accentGlow,
                    Separator = BrushFromHex("#FF45475A"),
                    HudCardBg = BrushFromHex("#F01E1E2E"),
                    HudCardBorder = BrushFromHex("#FF45475A"),
                    HudTrackBg = BrushFromHex("#FF313244")
                };
            }
            if (tid == "NordFrost")
            {
                return new AuraTheme
                {
                    Id = tid,
                    DisplayName = "Nord Frost",
                    IsDark = true,
                    UseGlassBackdrop = false,
                    BorderWidth = 1.1,
                    BarBackground = BrushFromHex("#F72E3440"),
                    FlyoutTint = BrushFromHex("#FA2E3440"),
                    PillBg = BrushFromHex("#FF3B4252"),
                    PillHoverBg = BrushFromHex("#FF434C5E"),
                    PillActiveBg = accentSoft,
                    BorderStroke = BrushFromHex("#FF4C566A"),
                    TextPrimary = BrushFromHex("#ECEFF4"),
                    TextSecondary = BrushFromHex("#D8DEE9"),
                    AccentColor = accColor,
                    Accent = accentBrush,
                    AccentSoft = accentSoft,
                    AccentGlow = accentGlow,
                    Separator = BrushFromHex("#FF4C566A"),
                    HudCardBg = BrushFromHex("#F02E3440"),
                    HudCardBorder = BrushFromHex("#FF4C566A"),
                    HudTrackBg = BrushFromHex("#FF3B4252")
                };
            }
            if (tid == "CyberNeon")
            {
                var neonBorder = new SolidColorBrush(Color.FromArgb(215, accColor.R, accColor.G, accColor.B)); neonBorder.Freeze();
                var neonHudBorder = new SolidColorBrush(Color.FromArgb(145, accColor.R, accColor.G, accColor.B)); neonHudBorder.Freeze();
                return new AuraTheme
                {
                    Id = tid,
                    DisplayName = "Cyber Neon",
                    IsDark = true,
                    UseGlassBackdrop = false,
                    BorderWidth = 1.5,
                    BarBackground = BrushFromHex("#F70A0C14"),
                    FlyoutTint = BrushFromHex("#FA0B0E17"),
                    PillBg = BrushFromHex("#FF131826"),
                    PillHoverBg = BrushFromHex("#FF1C2338"),
                    PillActiveBg = accentSoft,
                    BorderStroke = neonBorder,
                    TextPrimary = BrushFromHex("#F8FAFC"),
                    TextSecondary = BrushFromHex("#94A3B8"),
                    AccentColor = accColor,
                    Accent = accentBrush,
                    AccentSoft = accentSoft,
                    AccentGlow = accentGlow,
                    Separator = neonHudBorder,
                    HudCardBg = BrushFromHex("#F00A0D16"),
                    HudCardBorder = neonHudBorder,
                    HudTrackBg = BrushFromHex("#FF171D2E")
                };
            }

            // --- GLASS THEMES (DarkGlass, LiquidClear, LightGlass, MidnightAura) ---
            bool isLight = (tid == "LightGlass");
            int clampedOp = Math.Max(10, Math.Min(95, opacityPercent));
            if (tid == "LiquidClear") clampedOp = Math.Max(10, (int)Math.Round(clampedOp * 0.65));

            byte aTop = (byte)Math.Round(255.0 * (clampedOp / 100.0));
            byte aBot = (byte)Math.Min(245, Math.Round(255.0 * ((clampedOp + 10) / 100.0)));

            Brush barBg;
            if (isLight)
            {
                var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, 250, 252, 255), 0.0));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(aBot, 232, 240, 252), 1.0));
                lg.Freeze();
                barBg = lg;
            }
            else if (tid == "MidnightAura")
            {
                var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, 20, 14, 42), 0.0));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(aBot, 32, 18, 58), 0.5));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, 14, 18, 40), 1.0));
                lg.Freeze();
                barBg = lg;
            }
            else
            {
                var lg = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(aTop, (byte)(24 + accColor.R / 22), (byte)(28 + accColor.G / 22), (byte)(40 + accColor.B / 22)), 0.0));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(aTop * 0.85), (byte)(14 + accColor.R / 26), (byte)(17 + accColor.G / 26), (byte)(26 + accColor.B / 26)), 0.45));
                lg.GradientStops.Add(new GradientStop(Color.FromArgb(aBot, (byte)(8 + accColor.R / 28), (byte)(10 + accColor.G / 28), (byte)(16 + accColor.B / 28)), 1.0));
                lg.Freeze();
                barBg = lg;
            }

            byte pillAlpha = (byte)Math.Min(160, Math.Max(68, aTop + 26));
            Brush darkPill = new SolidColorBrush(Color.FromArgb(pillAlpha, 12, 15, 22)); darkPill.Freeze();
            Brush darkPillHover = new SolidColorBrush(Color.FromArgb((byte)Math.Min(200, pillAlpha + 36), 24, 30, 44)); darkPillHover.Freeze();

            return new AuraTheme
            {
                Id = tid,
                DisplayName = tid,
                IsDark = !isLight,
                UseGlassBackdrop = true,
                BorderWidth = 1.1,
                BarBackground = barBg,
                FlyoutTint = isLight ? BrushFromHex("#F0FAFCFF") : BrushFromHex("#EC10131B"),
                PillBg = isLight ? BrushFromHex("#65FFFFFF") : darkPill,
                PillHoverBg = isLight ? BrushFromHex("#A5FFFFFF") : darkPillHover,
                PillActiveBg = accentSoft,
                BorderStroke = isLight ? BrushFromHex("#AAFFFFFF") : BrushFromHex("#48FFFFFF"),
                TextPrimary = isLight ? BrushFromHex("#0F172A") : BrushFromHex("#F8FAFC"),
                TextSecondary = isLight ? BrushFromHex("#475569") : BrushFromHex("#CBD5E1"),
                AccentColor = accColor,
                Accent = accentBrush,
                AccentSoft = accentSoft,
                AccentGlow = accentGlow,
                Separator = isLight ? BrushFromHex("#300F172A") : BrushFromHex("#34FFFFFF")
            };
        }

        public static SolidColorBrush BrushFromHex(string hex)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(hex))
                {
                    var fb = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                    fb.Freeze();
                    return fb;
                }
                var b = (SolidColorBrush)(new BrushConverter().ConvertFromString(hex.Trim()));
                b.Freeze();
                return b;
            }
            catch
            {
                var fb = new SolidColorBrush(Color.FromRgb(59, 130, 246));
                fb.Freeze();
                return fb;
            }
        }

        public static Color ColorFromHex(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Color.FromRgb(59, 130, 246); }
        }
    }

    public static class UiHelpers
    {
        public static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public static Border CreatePill(AuraTheme theme, UIElement child, string tooltip, Action onClick, Action onRightClick = null, Action onMiddleClick = null, Thickness? padding = null, double radius = 14)
        {
            var b = new Border
            {
                Background = theme.PillBg,
                BorderBrush = theme.IsDark ? AuraTheme.BrushFromHex("#18FFFFFF") : AuraTheme.BrushFromHex("#40FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(radius),
                Padding = padding ?? new Thickness(9, 4, 9, 4),
                Margin = new Thickness(2.5, 0, 2.5, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = child
            };
            if (!string.IsNullOrEmpty(tooltip)) b.ToolTip = tooltip;

            b.MouseEnter += (s, e) => { b.Background = theme.PillHoverBg; };
            b.MouseLeave += (s, e) => { b.Background = theme.PillBg; };
            if (onClick != null)
            {
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            }
            if (onRightClick != null)
            {
                b.MouseRightButtonUp += (s, e) => { e.Handled = true; onRightClick(); };
            }
            if (onMiddleClick != null)
            {
                b.MouseDown += (s, e) =>
                {
                    if (e.ChangedButton == MouseButton.Middle)
                    {
                        e.Handled = true;
                        onMiddleClick();
                    }
                };
            }
            return b;
        }

        public static Border CreateIconButton(AuraTheme theme, string glyph, double size, string tooltip, Action onClick, Brush customFg = null)
        {
            var tb = new TextBlock
            {
                Text = glyph,
                FontFamily = IconFont,
                FontSize = size,
                Foreground = customFg ?? theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var b = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(9),
                Width = 24,
                Height = 24,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Child = tb
            };
            b.MouseEnter += (s, e) => { b.Background = theme.PillHoverBg; };
            b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; };
            if (onClick != null)
            {
                b.MouseLeftButtonUp += (s, e) => { e.Handled = true; onClick(); };
            }
            return b;
        }

        public static Border CreateSeparator(AuraTheme theme)
        {
            return new Border
            {
                Width = 1,
                Height = 20,
                Margin = new Thickness(4, 0, 4, 0),
                Background = theme.Separator,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBlock CreateGlyph(string glyph, double size, Brush fg)
        {
            return new TextBlock
            {
                Text = glyph,
                FontFamily = IconFont,
                FontSize = size,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        public static TextBlock CreateText(string text, double size, Brush fg, FontWeight? weight = null)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = UiFont,
                FontSize = size,
                Foreground = fg,
                FontWeight = weight ?? FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
    }
}
