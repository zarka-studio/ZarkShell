using System;
using System.Windows;
using System.Windows.Media;

namespace AuraBar
{
    /// <summary>
    /// Lightweight GPU-friendly vector ornamental frame overlay that hugs the exact live bounds
    /// of any HUD card, nav pill, shortcuts shelf, or floating taskbar capsule.
    /// Supports 4 styles: None, OrnamentalGold, CyberHud, and MinimalGlow.
    /// Zero extra visual tree bloat — renders directly via OnRender and follows resizes/page switches at 60 FPS.
    /// </summary>
    public class OrnamentalFrameOverlay : FrameworkElement
    {
        private string _styleId = "None";
        private Color _accentColor = Color.FromRgb(232, 198, 120);
        private bool _isCapsule;
        private bool _isLightSurface;
        private bool _isHighlighted;
        private double _cornerRadius = 20;

        public OrnamentalFrameOverlay()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
        }

        public string FrameStyle
        {
            get { return _styleId; }
            set
            {
                string norm = ConfigManager.NormalizeCardFrameStyle(value);
                if (_styleId != norm)
                {
                    _styleId = norm;
                    InvalidateVisual();
                }
            }
        }

        public Color AccentColor
        {
            get { return _accentColor; }
            set { _accentColor = value; InvalidateVisual(); }
        }

        public bool IsCapsule
        {
            get { return _isCapsule; }
            set { _isCapsule = value; InvalidateVisual(); }
        }

        public bool IsLightSurface
        {
            get { return _isLightSurface; }
            set { _isLightSurface = value; InvalidateVisual(); }
        }

        public bool IsHighlighted
        {
            get { return _isHighlighted; }
            set
            {
                if (_isHighlighted != value)
                {
                    _isHighlighted = value;
                    InvalidateVisual();
                }
            }
        }

        public double CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = value; InvalidateVisual(); }
        }

        public static string GetDisplayName(string styleId)
        {
            switch (ConfigManager.NormalizeCardFrameStyle(styleId))
            {
                case "OrnamentalGold": return L.T("Emas Nusantara", "Ornamental Gold");
                case "CyberHud":       return "Cyber HUD";
                case "MinimalGlow":    return L.T("Kilau Minimal", "Minimal Glow");
                default:               return L.T("Polos", "None");
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_styleId == "None") return;
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 24 || h < 18) return;

            if (_styleId == "OrnamentalGold")
                DrawOrnamentalGold(dc, w, h);
            else if (_styleId == "CyberHud")
                DrawCyberHud(dc, w, h);
            else if (_styleId == "MinimalGlow")
                DrawMinimalGlow(dc, w, h);
        }

        private void DrawOrnamentalGold(DrawingContext dc, double w, double h)
        {
            // Warm metallic gold blended subtly with each card's semantic accent color
            Color goldLight = _isLightSurface ? Color.FromRgb(176, 128, 36) : Color.FromRgb(244, 214, 138);
            Color goldMid = _isLightSurface ? Color.FromRgb(145, 98, 24) : Color.FromRgb(212, 168, 86);
            Color accentMix = Blend(goldLight, _accentColor, _isHighlighted ? 0.52 : 0.34);

            byte outerAlpha = (byte)(_isHighlighted ? 235 : 182);
            byte innerAlpha = (byte)(_isHighlighted ? 95 : 58);

            var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(outerAlpha, goldLight.R, goldLight.G, goldLight.B), 0.0));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(outerAlpha, accentMix.R, accentMix.G, accentMix.B), 0.5));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(outerAlpha, goldMid.R, goldMid.G, goldMid.B), 1.0));
            grad.Freeze();

            var outerPen = new Pen(grad, _isHighlighted ? 1.55 : 1.2);
            outerPen.Freeze();

            var innerBrush = new SolidColorBrush(Color.FromArgb(innerAlpha, goldLight.R, goldLight.G, goldLight.B));
            innerBrush.Freeze();
            var innerPen = new Pen(innerBrush, 0.75);
            innerPen.Freeze();

            var gemBrush = new SolidColorBrush(Color.FromArgb((byte)(_isHighlighted ? 255 : 220), accentMix.R, accentMix.G, accentMix.B));
            gemBrush.Freeze();
            var gemCore = new SolidColorBrush(Color.FromArgb(235, 255, 248, 224));
            gemCore.Freeze();

            if (_isCapsule)
            {
                // Graceful pill capsule with side wing accents & top/bottom center diamonds
                double pad = 1.5;
                double r = Math.Min((h - pad * 2) / 2.0, Math.Max(10, _cornerRadius));
                dc.DrawRoundedRectangle(null, outerPen, new Rect(pad, pad, w - pad * 2, h - pad * 2), r, r);

                if (h >= 28 && w >= 120)
                {
                    double inPad = 4.2;
                    double inR = Math.Max(6, r - 2.5);
                    dc.DrawRoundedRectangle(null, innerPen, new Rect(inPad, inPad, w - inPad * 2, h - inPad * 2), inR, inR);
                }

                // Side midpoint diamond jewels + top/bottom center diamond jewels
                double dm = h >= 38 ? 3.8 : 2.9;
                DrawDiamond(dc, pad + 0.5, h / 2.0, dm, gemBrush, gemCore);
                DrawDiamond(dc, w - pad - 0.5, h / 2.0, dm, gemBrush, gemCore);
                if (w >= 180)
                {
                    DrawDiamond(dc, w / 2.0, pad + 0.5, dm * 0.88, gemBrush, gemCore);
                    DrawDiamond(dc, w / 2.0, h - pad - 0.5, dm * 0.88, gemBrush, gemCore);
                }
                return;
            }

            // Chamfered octagonal frame matching Nusantara / fantasy HUD aesthetic
            double padC = 1.5;
            double cut = Math.Max(7.0, Math.Min(15.0, Math.Min(w, h) * 0.16));
            var outerGeo = BuildChamferedRect(padC, padC, w - padC * 2, h - padC * 2, cut);
            dc.DrawGeometry(null, outerPen, outerGeo);

            // Subtle double-hairline inner frame for depth
            if (w >= 110 && h >= 68)
            {
                double inPad = 4.5;
                double inCut = Math.Max(5.0, cut - 2.5);
                var innerGeo = BuildChamferedRect(inPad, inPad, w - inPad * 2, h - inPad * 2, inCut);
                dc.DrawGeometry(null, innerPen, innerGeo);
            }

            // Reinforcing corner filigree chevrons along the 4 chamfered corners
            var cornerPen = new Pen(gemBrush, _isHighlighted ? 2.1 : 1.7);
            cornerPen.StartLineCap = PenLineCap.Round;
            cornerPen.EndLineCap = PenLineCap.Round;
            cornerPen.Freeze();
            double arm = Math.Min(14.0, Math.Min(w, h) * 0.14);
            DrawCornerFiligree(dc, cornerPen, padC, padC, w - padC * 2, h - padC * 2, cut, arm);

            // Key diamond nodes (◆) at top & bottom centers, plus left & right midpoints on taller cards
            double dSize = Math.Min(w, h) >= 120 ? 3.8 : 3.0;
            DrawDiamond(dc, w / 2.0, padC, dSize, gemBrush, gemCore);
            DrawDiamond(dc, w / 2.0, h - padC, dSize, gemBrush, gemCore);
            if (h >= 96)
            {
                DrawDiamond(dc, padC, h / 2.0, dSize * 0.82, gemBrush, gemCore);
                DrawDiamond(dc, w - padC, h / 2.0, dSize * 0.82, gemBrush, gemCore);
            }
        }

        private void DrawCyberHud(DrawingContext dc, double w, double h)
        {
            Color c = _accentColor;
            byte baseA = (byte)(_isHighlighted ? 140 : 88);
            byte brA = (byte)(_isHighlighted ? 250 : 210);

            var lineBrush = new SolidColorBrush(Color.FromArgb(baseA, c.R, c.G, c.B));
            lineBrush.Freeze();
            var linePen = new Pen(lineBrush, 0.9);
            linePen.Freeze();

            var bracketBrush = new SolidColorBrush(Color.FromArgb(brA, c.R, c.G, c.B));
            bracketBrush.Freeze();
            var bracketPen = new Pen(bracketBrush, _isHighlighted ? 2.2 : 1.8);
            bracketPen.StartLineCap = PenLineCap.Square;
            bracketPen.EndLineCap = PenLineCap.Square;
            bracketPen.Freeze();

            double pad = 1.5;
            if (_isCapsule)
            {
                double r = Math.Min((h - pad * 2) / 2.0, Math.Max(8, _cornerRadius));
                dc.DrawRoundedRectangle(null, linePen, new Rect(pad, pad, w - pad * 2, h - pad * 2), r, r);
                double tick = Math.Min(26.0, w * 0.14);
                dc.DrawLine(bracketPen, new Point(w / 2.0 - tick, pad), new Point(w / 2.0 + tick, pad));
                dc.DrawLine(bracketPen, new Point(w / 2.0 - tick, h - pad), new Point(w / 2.0 + tick, h - pad));
                return;
            }

            double cut = Math.Max(6.0, Math.Min(12.0, Math.Min(w, h) * 0.12));
            var geo = BuildChamferedRect(pad, pad, w - pad * 2, h - pad * 2, cut);
            dc.DrawGeometry(null, linePen, geo);

            double arm = Math.Min(18.0, Math.Min(w, h) * 0.18);
            DrawCornerFiligree(dc, bracketPen, pad, pad, w - pad * 2, h - pad * 2, cut, arm);

            // Tech top-right micro status tick
            if (w >= 140)
            {
                dc.DrawLine(bracketPen, new Point(w - pad - cut - arm - 10, pad), new Point(w - pad - cut - arm - 4, pad));
                dc.DrawLine(bracketPen, new Point(pad + cut + arm + 4, h - pad), new Point(pad + cut + arm + 10, h - pad));
            }
        }

        private void DrawMinimalGlow(DrawingContext dc, double w, double h)
        {
            Color c = _accentColor;
            Color hi = _isLightSurface ? Color.FromRgb(15, 23, 42) : Color.FromRgb(255, 255, 255);
            byte aMain = (byte)(_isHighlighted ? 210 : 140);
            byte aSoft = (byte)(_isHighlighted ? 95 : 46);

            var grad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(aMain, c.R, c.G, c.B), 0.0));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(aSoft, hi.R, hi.G, hi.B), 0.5));
            grad.GradientStops.Add(new GradientStop(Color.FromArgb(aMain, c.R, c.G, c.B), 1.0));
            grad.Freeze();

            var pen = new Pen(grad, _isHighlighted ? 1.45 : 1.1);
            pen.Freeze();

            double pad = 1.2;
            double r = Math.Min((h - pad * 2) / 2.0, Math.Max(6, _cornerRadius));
            dc.DrawRoundedRectangle(null, pen, new Rect(pad, pad, w - pad * 2, h - pad * 2), r, r);

            if (w >= 120)
            {
                var dotBrush = new SolidColorBrush(Color.FromArgb((byte)(_isHighlighted ? 235 : 175), c.R, c.G, c.B));
                dotBrush.Freeze();
                dc.DrawEllipse(dotBrush, null, new Point(w / 2.0, pad), 1.8, 1.8);
                dc.DrawEllipse(dotBrush, null, new Point(w / 2.0, h - pad), 1.8, 1.8);
            }
        }

        private static StreamGeometry BuildChamferedRect(double x, double y, double w, double h, double cut)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x + cut, y), false, true);
                ctx.LineTo(new Point(x + w - cut, y), true, false);
                ctx.LineTo(new Point(x + w, y + cut), true, false);
                ctx.LineTo(new Point(x + w, y + h - cut), true, false);
                ctx.LineTo(new Point(x + w - cut, y + h), true, false);
                ctx.LineTo(new Point(x + cut, y + h), true, false);
                ctx.LineTo(new Point(x, y + h - cut), true, false);
                ctx.LineTo(new Point(x, y + cut), true, false);
            }
            g.Freeze();
            return g;
        }

        private static void DrawCornerFiligree(DrawingContext dc, Pen pen, double x, double y, double w, double h, double cut, double arm)
        {
            // Top-left
            DrawPoly(dc, pen, new Point(x, y + cut + arm), new Point(x, y + cut), new Point(x + cut, y), new Point(x + cut + arm, y));
            // Top-right
            DrawPoly(dc, pen, new Point(x + w - cut - arm, y), new Point(x + w - cut, y), new Point(x + w, y + cut), new Point(x + w, y + cut + arm));
            // Bottom-right
            DrawPoly(dc, pen, new Point(x + w, y + h - cut - arm), new Point(x + w, y + h - cut), new Point(x + w - cut, y + h), new Point(x + w - cut - arm, y + h));
            // Bottom-left
            DrawPoly(dc, pen, new Point(x + cut + arm, y + h), new Point(x + cut, y + h), new Point(x, y + h - cut), new Point(x, y + h - cut - arm));
        }

        private static void DrawPoly(DrawingContext dc, Pen pen, Point p0, Point p1, Point p2, Point p3)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.LineTo(p1, true, true);
                ctx.LineTo(p2, true, true);
                ctx.LineTo(p3, true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private static void DrawDiamond(DrawingContext dc, double cx, double cy, double r, Brush fill, Brush core)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(cx, cy - r), true, true);
                ctx.LineTo(new Point(cx + r, cy), true, false);
                ctx.LineTo(new Point(cx, cy + r), true, false);
                ctx.LineTo(new Point(cx - r, cy), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(fill, null, g);

            double ir = r * 0.42;
            var ig = new StreamGeometry();
            using (var ctx = ig.Open())
            {
                ctx.BeginFigure(new Point(cx, cy - ir), true, true);
                ctx.LineTo(new Point(cx + ir, cy), true, false);
                ctx.LineTo(new Point(cx, cy + ir), true, false);
                ctx.LineTo(new Point(cx - ir, cy), true, false);
            }
            ig.Freeze();
            dc.DrawGeometry(core, null, ig);
        }

        private static Color Blend(Color a, Color b, double t)
        {
            double inv = 1.0 - t;
            return Color.FromRgb(
                (byte)Math.Round(a.R * inv + b.R * t),
                (byte)Math.Round(a.G * inv + b.G * t),
                (byte)Math.Round(a.B * inv + b.B * t));
        }
    }
}
