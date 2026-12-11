using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Glowbeat
{
    /// Living backdrop: soft album-coloured light blobs drifting over a faint cover wash, with a vignette.
    /// Radial gradients instead of blur effects, so it costs almost nothing to animate.
    public class AuroraBackground : Grid
    {
        readonly Image _wash = new() { Stretch = Stretch.UniformToFill, Opacity = .32 };
        readonly Canvas _blobs = new() { ClipToBounds = true };
        readonly (Ellipse e, RadialGradientBrush b, TranslateTransform t, ScaleTransform s, double sx, double sy, double ph)[] _b = new (Ellipse, RadialGradientBrush, TranslateTransform, ScaleTransform, double, double, double)[4];
        double _t;
        public bool Still { get; set; }

        public AuroraBackground()
        {
            Background = new SolidColorBrush(Color.FromRgb(7, 7, 11));
            RenderOptions.SetBitmapScalingMode(_wash, BitmapScalingMode.Linear);
            Children.Add(_wash);
            var rnd = new Random(7);
            for (int i = 0; i < _b.Length; i++)
            {
                var br = new RadialGradientBrush();
                br.GradientStops.Add(new GradientStop(Colors.Transparent, 0)); br.GradientStops.Add(new GradientStop(Colors.Transparent, .45)); br.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                var tt = new TranslateTransform(); var sc = new ScaleTransform(1, 1);
                var g = new TransformGroup(); g.Children.Add(sc); g.Children.Add(tt);
                var el = new Ellipse { Fill = br, RenderTransform = g, RenderTransformOrigin = new Point(.5, .5), IsHitTestVisible = false };
                _blobs.Children.Add(el);
                _b[i] = (el, br, tt, sc, .03 + rnd.NextDouble() * .05, .025 + rnd.NextDouble() * .05, rnd.NextDouble() * 6.28);
            }
            Children.Add(_blobs);
            // vignette + gentle darkening so text stays readable
            Children.Add(new Rectangle { IsHitTestVisible = false, Fill = new RadialGradientBrush(Color.FromArgb(30, 0, 0, 0), Color.FromArgb(200, 5, 5, 8)) { RadiusX = .85, RadiusY = .85 } });
            SizeChanged += (_, __) => Place();
            IsHitTestVisible = false;
        }

        void Place()
        {
            double w = ActualWidth, h = ActualHeight, d = Math.Max(w, h) * .95;
            for (int i = 0; i < _b.Length; i++) { _b[i].e.Width = _b[i].e.Height = d; Canvas.SetLeft(_b[i].e, (i % 2 == 0 ? -.15 : .45) * w); Canvas.SetTop(_b[i].e, (i < 2 ? -.25 : .35) * h); }
            Tick(0, 0);
        }

        public void SetArt(ImageSource tiny) => _wash.Source = tiny;

        public void SetColors(Color a, Color b)
        {
            Color m = Color.FromRgb((byte)((a.R + b.R) / 2), (byte)((a.G + b.G) / 2), (byte)((a.B + b.B) / 2));
            Color[] cs = { a, b, m, Color.FromRgb((byte)(a.R / 2 + 40), (byte)(a.G / 3), (byte)(b.B / 2 + 60)) };
            for (int i = 0; i < _b.Length; i++)
            {
                var c = cs[i]; byte al = (byte)(i == 3 ? 70 : 110);
                _b[i].b.GradientStops[0].Color = Color.FromArgb(al, c.R, c.G, c.B);
                _b[i].b.GradientStops[1].Color = Color.FromArgb((byte)(al / 3), c.R, c.G, c.B);
                _b[i].b.GradientStops[2].Color = Color.FromArgb(0, c.R, c.G, c.B);
            }
        }

        public void Tick(double dt, double pulse)
        {
            if (Still) dt = 0;
            _t += dt;
            double w = ActualWidth, h = ActualHeight;
            for (int i = 0; i < _b.Length; i++)
            {
                var b = _b[i];
                b.t.X = Math.Sin(_t * b.sx * 6 + b.ph) * w * .18;
                b.t.Y = Math.Cos(_t * b.sy * 6 + b.ph * 1.3) * h * .16;
                b.s.ScaleX = b.s.ScaleY = 1 + Math.Sin(_t * .35 + b.ph) * .08 + pulse * .05;
            }
        }
    }
}
