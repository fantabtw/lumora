using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Glowbeat
{
    /// Hover light: a soft spotlight that follows the cursor across a surface, plus a glowing rim.
    public static class Fx
    {
        public static Color Accent = Color.FromRgb(255, 79, 216);

        public static T Spotlight<T>(T b, double strength = 1) where T : Border
        {
            var light = new RadialGradientBrush { RadiusX = .55, RadiusY = 1.1, Opacity = 0 };
            light.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(46 * strength), 255, 255, 255), 0));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
            var rim = new RadialGradientBrush { RadiusX = .6, RadiusY = 1.4, Opacity = 0 };
            rim.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(200 * strength), 255, 255, 255), 0));
            rim.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
            var baseBg = b.Background; var baseBorder = b.BorderBrush; var baseThick = b.BorderThickness;
            var host = new DrawingBrush { Stretch = Stretch.Fill };
            void Paint()
            {
                var dg = new DrawingGroup();
                var r = new Rect(0, 0, 1, 1);
                if (baseBg != null) dg.Children.Add(new GeometryDrawing(baseBg, null, new RectangleGeometry(r)));
                dg.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(r)));
                host.Drawing = dg;
            }
            b.MouseEnter += (_, __) =>
            {
                baseBg = b.Background == host ? baseBg : b.Background; Paint(); b.Background = host;
                if (b.BorderBrush != rim) { baseBorder = b.BorderBrush; baseThick = b.BorderThickness; }
                if (b.BorderThickness.Left < 1) b.BorderThickness = new Thickness(1);
                b.BorderBrush = rim;
                Fade(light, 1, 140); Fade(rim, 1, 140);
            };
            b.MouseMove += (_, e) =>
            {
                if (b.ActualWidth <= 0) return;
                var p = e.GetPosition(b); var c = new Point(p.X / b.ActualWidth, p.Y / b.ActualHeight);
                light.Center = light.GradientOrigin = c; rim.Center = rim.GradientOrigin = c;
            };
            b.MouseLeave += (_, __) =>
            {
                Fade(light, 0, 260); Fade(rim, 0, 260);
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(270) };
                t.Tick += (_, ___) => { t.Stop(); if (!b.IsMouseOver) { if (b.Background == host) b.Background = baseBg; if (b.BorderBrush == rim) { b.BorderBrush = baseBorder; b.BorderThickness = baseThick; } } };
                t.Start();
            };
            return b;
        }

        static void Fade(Brush br, double to, int ms) =>
            br.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new QuadraticEase() });

        /// Icon buttons: glow in the accent colour on hover.
        public static void Glow(FrameworkElement el)
        {
            var glow = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0, Color = Colors.White };
            el.Effect = glow;
            el.MouseEnter += (_, __) => { glow.Color = Accent; glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140))); };
            el.MouseLeave += (_, __) => glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)));
        }
    }
}
