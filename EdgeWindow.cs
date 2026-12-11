using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using WinScreen = System.Windows.Forms.Screen;

namespace Glowbeat
{
    /// Transparent, click-through window that paints light around one monitor's edges.
    /// Brushes are created once; each frame only changes stop colours and sizes.
    public class EdgeWindow : Window
    {
        public static readonly string[] Styles = { "Classic", "Rainbow", "Breathe", "Strobe", "Duo", "Calm", "Fire", "Ice", "Sunset", "Aurora" };
        public static readonly string[] Placements = { "All edges", "Top", "Bottom", "Sides", "Corners" };

        public readonly WinScreen Screen;
        readonly Rectangle[] _edge = new Rectangle[4];         // top, bottom, left, right
        readonly GradientStop[][] _edgeStops = new GradientStop[4][];
        readonly Ellipse[] _corner = new Ellipse[4];
        readonly GradientStop[][] _cornerStops = new GradientStop[4][];
        readonly Canvas _canvas = new() { IsHitTestVisible = false };
        readonly Random _rnd = new();

        public EdgeWindow(WinScreen screen)
        {
            Screen = screen;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            var dirs = new[] { (new Point(0, 0), new Point(0, 1)), (new Point(0, 1), new Point(0, 0)), (new Point(0, 0), new Point(1, 0)), (new Point(1, 0), new Point(0, 0)) };
            for (int i = 0; i < 4; i++)
            {
                _edgeStops[i] = new[] { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, .25), new GradientStop(Colors.Transparent, 1) };
                var b = new LinearGradientBrush(new GradientStopCollection(_edgeStops[i]), dirs[i].Item1, dirs[i].Item2);
                _edge[i] = new Rectangle { Fill = b };
                _canvas.Children.Add(_edge[i]);
                _cornerStops[i] = new[] { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, .45), new GradientStop(Colors.Transparent, 1) };
                _corner[i] = new Ellipse { Fill = new RadialGradientBrush(new GradientStopCollection(_cornerStops[i])) };
                _canvas.Children.Add(_corner[i]);
            }
            Content = _canvas;
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Native.MakeOverlay(h, true);
                var b = Screen.Bounds;
                Native.SetWindowPos(h, Native.HWND_TOPMOST, b.X, b.Y, b.Width, b.Height, 0x0010);
            };
        }

        static Color Mix(Color a, Color b, double t) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        static Color Hsv(double h)
        {
            h = (h % 360 + 360) % 360; double x = 1 - Math.Abs(h / 60 % 2 - 1);
            (double r, double g, double b) = h < 60 ? (1.0, x, 0.0) : h < 120 ? (x, 1.0, 0.0) : h < 180 ? (0.0, 1.0, x) : h < 240 ? (0.0, x, 1.0) : h < 300 ? (x, 0.0, 1.0) : (1.0, 0.0, x);
            return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }
        static void Set(GradientStop[] s, Color c, double op, bool corner)
        {
            s[0].Color = Color.FromArgb((byte)(255 * op), c.R, c.G, c.B);
            s[1].Color = Color.FromArgb((byte)((corner ? 140 : 110) * op), c.R, c.G, c.B);
            s[2].Color = Color.FromArgb(0, c.R, c.G, c.B);
        }

        /// energy 0..1 = beat/loudness, pulse = sharp beat hit, phase = drifting time.
        public void Render(string style, string placement, Color a, Color b, double thickness, double glow, double energy, double pulse, double phase)
        {
            double size = 0.55 + energy * 1.6, bright = 0.25 + energy * 0.9;
            double s = (Math.Sin(phase) + 1) / 2, c2 = (Math.Cos(phase * .8) + 1) / 2;
            Color top = Mix(a, b, s), bottom = Mix(b, a, s), left = Mix(a, b, c2), right = Mix(b, a, c2);
            switch (style)
            {
                case "Rainbow": { double hu = phase * 40; top = Hsv(hu); right = Hsv(hu + 90); bottom = Hsv(hu + 180); left = Hsv(hu + 270); break; }
                case "Breathe": { double br = (Math.Sin(phase * 1.2) + 1) / 2; size = .6 + br * .9; bright = .25 + br * .6; break; }
                case "Strobe": size = .5 + pulse * 1.8; bright = .05 + pulse * 1.0; break;
                case "Duo": top = left = a; bottom = right = b; break;
                case "Calm": size = .7 + energy * .3; bright = .35 + energy * .2; break;
                case "Fire":
                    { var f1 = Color.FromRgb(255, (byte)(60 + _rnd.Next(60)), 0); var f2 = Color.FromRgb(255, (byte)(150 + _rnd.Next(60)), 20);
                      bottom = f1; left = right = Mix(f1, f2, .5); top = f2; size *= 1 + _rnd.NextDouble() * .15; break; }
                case "Ice": top = right = Color.FromRgb(120, 220, 255); bottom = left = Color.FromRgb(220, 245, 255); break;
                case "Sunset": top = right = Color.FromRgb(255, 94, 140); bottom = left = Color.FromRgb(255, 170, 60); break;
                case "Aurora": top = Mix(Color.FromRgb(60, 255, 160), Color.FromRgb(160, 80, 255), s); bottom = Mix(Color.FromRgb(160, 80, 255), Color.FromRgb(60, 200, 255), c2);
                    left = Mix(top, bottom, .5); right = Mix(bottom, top, .5); break;
            }
            double t = thickness * size * 3, op = Math.Clamp(glow * bright, 0, 1);
            double w = ActualWidth, h = ActualHeight;
            bool corners = placement == "Corners";
            bool[] on = {
                !corners && (placement == "All edges" || placement == "Top"),
                !corners && (placement == "All edges" || placement == "Bottom"),
                !corners && (placement == "All edges" || placement == "Sides"),
                !corners && (placement == "All edges" || placement == "Sides") };
            Color[] cols = { top, bottom, left, right };
            for (int i = 0; i < 4; i++)
            {
                var r = _edge[i];
                r.Visibility = on[i] ? Visibility.Visible : Visibility.Collapsed;
                if (!on[i]) continue;
                Set(_edgeStops[i], cols[i], op, false);
                if (i < 2) { r.Width = w; r.Height = t; Canvas.SetLeft(r, 0); Canvas.SetTop(r, i == 0 ? 0 : h - t); }
                else { r.Height = h; r.Width = t; Canvas.SetTop(r, 0); Canvas.SetLeft(r, i == 2 ? 0 : w - t); }
            }
            double cs = t * 4.5;
            Color[] cc = { top, right, bottom, left };
            for (int i = 0; i < 4; i++)
            {
                var e = _corner[i]; e.Visibility = corners ? Visibility.Visible : Visibility.Collapsed;
                if (!corners) continue;
                Set(_cornerStops[i], cc[i], op, true);
                e.Width = e.Height = cs;
                Canvas.SetLeft(e, (i == 0 || i == 3 ? 0 : w) - cs / 2);
                Canvas.SetTop(e, (i < 2 ? 0 : h) - cs / 2);
            }
        }
    }
}
