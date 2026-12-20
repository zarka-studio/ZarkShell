using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace AuraBar
{
    // Inertial mouse-wheel / touchpad scrolling with edge-fade hints.
    // Uses a frame-rate independent exponential ease, so wheel ticks glide instead of jumping.
    public class SmoothScrollViewer : ScrollViewer
    {
        private double _target;
        private double _pos;
        private bool _animating;
        private long _lastTicks;
        private LinearGradientBrush _mask;
        private GradientStop _stopTop, _stopTopSolid, _stopBotSolid, _stopBot;

        public double WheelStep = 0.55;      // px per wheel delta unit (120 => 66px)
        public double Smoothness = 15.0;     // higher = snappier, lower = floatier

        public SmoothScrollViewer()
        {
            CanContentScroll = false;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            PanningMode = PanningMode.VerticalOnly;
            Focusable = false;

            _mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            _stopTop = new GradientStop(Colors.Black, 0.0);
            _stopTopSolid = new GradientStop(Colors.Black, 0.0);
            _stopBotSolid = new GradientStop(Colors.Black, 1.0);
            _stopBot = new GradientStop(Colors.Black, 1.0);
            _mask.GradientStops.Add(_stopTop);
            _mask.GradientStops.Add(_stopTopSolid);
            _mask.GradientStops.Add(_stopBotSolid);
            _mask.GradientStops.Add(_stopBot);
            OpacityMask = null; // only enabled once content actually overflows

            Unloaded += (s, e) => StopAnimation();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (ScrollableHeight <= 0.5)
            {
                base.OnMouseWheel(e);
                return;
            }

            e.Handled = true;
            if (!_animating) _pos = _target = VerticalOffset;
            _target = Math.Max(0, Math.Min(ScrollableHeight, _target - e.Delta * WheelStep));
            StartAnimation();
        }

        private void StartAnimation()
        {
            if (_animating) return;
            _animating = true;
            _lastTicks = Stopwatch.GetTimestamp();
            CompositionTarget.Rendering += OnRender;
        }

        private void StopAnimation()
        {
            if (!_animating) return;
            _animating = false;
            CompositionTarget.Rendering -= OnRender;
        }

        private void OnRender(object sender, EventArgs e)
        {
            long now = Stopwatch.GetTimestamp();
            double dt = (now - _lastTicks) / (double)Stopwatch.Frequency;
            _lastTicks = now;
            if (dt < 0.001) dt = 0.001;
            if (dt > 0.05) dt = 0.05;

            if (_target > ScrollableHeight) _target = ScrollableHeight;
            if (_target < 0) _target = 0;
            if (_pos > ScrollableHeight) _pos = ScrollableHeight;

            double diff = _target - _pos;
            if (Math.Abs(diff) < 0.35)
            {
                _pos = _target;
                ScrollToVerticalOffset(_pos);
                StopAnimation();
                return;
            }

            _pos += diff * (1.0 - Math.Exp(-dt * Smoothness));
            ScrollToVerticalOffset(_pos);
        }

        protected override void OnScrollChanged(ScrollChangedEventArgs e)
        {
            base.OnScrollChanged(e);

            // Scrollbar drag / keyboard moved us: keep the animation target in sync.
            if (!_animating) _pos = _target = VerticalOffset;

            UpdateEdgeFade();
        }

        private void UpdateEdgeFade()
        {
            double h = ViewportHeight;
            if (ScrollableHeight <= 0.5 || h <= 0)
            {
                if (OpacityMask != null) OpacityMask = null;
                return;
            }

            double fade = Math.Min(0.14, 26.0 / h);
            double topK = Math.Max(0.0, Math.Min(1.0, VerticalOffset / 26.0));
            double botK = Math.Max(0.0, Math.Min(1.0, (ScrollableHeight - VerticalOffset) / 26.0));

            _stopTop.Color = Color.FromArgb((byte)(255 - 235 * topK), 0, 0, 0);
            _stopTopSolid.Offset = fade;
            _stopBotSolid.Offset = 1.0 - fade;
            _stopBot.Color = Color.FromArgb((byte)(255 - 235 * botK), 0, 0, 0);

            if (OpacityMask != _mask) OpacityMask = _mask;
        }
    }

    // Modern slim scrollbar + sleek slider (replaces the dated default WPF look).
    public static class UiStyles
    {
        private const string NS = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";

        private static string Hex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B);
        }

        public static Style ScrollBarStyle(bool dark)
        {
            try
            {
                string thumb = dark ? "#55FFFFFF" : "#55000000";
                string hover = dark ? "#B0FFFFFF" : "#A0000000";
                string xaml =
"<Style TargetType=\"ScrollBar\" " + NS + ">" +
" <Setter Property=\"Width\" Value=\"8\"/>" +
" <Setter Property=\"MinWidth\" Value=\"8\"/>" +
" <Setter Property=\"Background\" Value=\"Transparent\"/>" +
" <Setter Property=\"Template\"><Setter.Value><ControlTemplate TargetType=\"ScrollBar\">" +
"  <Grid Background=\"Transparent\" Width=\"8\">" +
"   <Track x:Name=\"PART_Track\" IsDirectionReversed=\"True\">" +
"    <Track.DecreaseRepeatButton><RepeatButton Command=\"ScrollBar.PageUpCommand\" Focusable=\"False\" IsTabStop=\"False\"><RepeatButton.Template><ControlTemplate TargetType=\"RepeatButton\"><Border Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>" +
"    <Track.IncreaseRepeatButton><RepeatButton Command=\"ScrollBar.PageDownCommand\" Focusable=\"False\" IsTabStop=\"False\"><RepeatButton.Template><ControlTemplate TargetType=\"RepeatButton\"><Border Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>" +
"    <Track.Thumb><Thumb MinHeight=\"28\"><Thumb.Template><ControlTemplate TargetType=\"Thumb\">" +
"      <Border x:Name=\"b\" Margin=\"2,0,2,0\" CornerRadius=\"2\" Background=\"" + thumb + "\"/>" +
"      <ControlTemplate.Triggers>" +
"       <Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"b\" Property=\"Background\" Value=\"" + hover + "\"/><Setter TargetName=\"b\" Property=\"Margin\" Value=\"1,0,1,0\"/></Trigger>" +
"       <Trigger Property=\"IsDragging\" Value=\"True\"><Setter TargetName=\"b\" Property=\"Background\" Value=\"" + hover + "\"/><Setter TargetName=\"b\" Property=\"Margin\" Value=\"1,0,1,0\"/></Trigger>" +
"      </ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
"   </Track>" +
"  </Grid></ControlTemplate></Setter.Value></Setter>" +
"</Style>";
                return (Style)XamlReader.Parse(xaml);
            }
            catch (Exception ex) { Log.Error("ScrollBarStyle", ex); return null; }
        }

        public static Style SliderStyle(bool dark, Color accent)
        {
            try
            {
                string track = dark ? "#33FFFFFF" : "#26000000";
                string acc = Hex(accent);
                string xaml =
"<Style TargetType=\"Slider\" " + NS + ">" +
" <Setter Property=\"Height\" Value=\"22\"/>" +
" <Setter Property=\"Focusable\" Value=\"False\"/>" +
" <Setter Property=\"Template\"><Setter.Value><ControlTemplate TargetType=\"Slider\">" +
"  <Grid Background=\"Transparent\" Height=\"22\">" +
"   <Border Height=\"4\" CornerRadius=\"2\" Background=\"" + track + "\" VerticalAlignment=\"Center\" Margin=\"2,0,2,0\"/>" +
"   <Track x:Name=\"PART_Track\">" +
"    <Track.DecreaseRepeatButton><RepeatButton Command=\"Slider.DecreaseLarge\" Focusable=\"False\" IsTabStop=\"False\"><RepeatButton.Template><ControlTemplate TargetType=\"RepeatButton\"><Border Height=\"4\" CornerRadius=\"2\" Margin=\"2,0,0,0\" Background=\"" + acc + "\" VerticalAlignment=\"Center\"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>" +
"    <Track.IncreaseRepeatButton><RepeatButton Command=\"Slider.IncreaseLarge\" Focusable=\"False\" IsTabStop=\"False\"><RepeatButton.Template><ControlTemplate TargetType=\"RepeatButton\"><Border Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>" +
"    <Track.Thumb><Thumb Width=\"16\" Height=\"16\" Cursor=\"Hand\"><Thumb.Template><ControlTemplate TargetType=\"Thumb\">" +
"      <Ellipse x:Name=\"e\" Width=\"15\" Height=\"15\" Fill=\"White\" Stroke=\"" + acc + "\" StrokeThickness=\"2\"/>" +
"      <ControlTemplate.Triggers>" +
"       <Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"e\" Property=\"Width\" Value=\"17\"/><Setter TargetName=\"e\" Property=\"Height\" Value=\"17\"/></Trigger>" +
"       <Trigger Property=\"IsDragging\" Value=\"True\"><Setter TargetName=\"e\" Property=\"Width\" Value=\"17\"/><Setter TargetName=\"e\" Property=\"Height\" Value=\"17\"/></Trigger>" +
"      </ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
"   </Track>" +
"  </Grid></ControlTemplate></Setter.Value></Setter>" +
"</Style>";
                return (Style)XamlReader.Parse(xaml);
            }
            catch (Exception ex) { Log.Error("SliderStyle", ex); return null; }
        }
    }
}
