using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Glowbeat
{
    /// The edge light: one continuous glow around the screen. Colours travel around the frame, a bright line hugs the edge
    /// and a wide soft bloom behind it swells with the music. Used by the overlay window and by Desktop mode.
    ///
    /// How it is drawn: two full-size rectangles share one rotating colour gradient. Each is cut to shape by a mask picture
    /// (bright at the screen edge, fading inwards, rounded at the corners) that is only rebuilt when a setting changes,
    /// so a frame costs two gradient updates and nothing else.
    public class EdgeGlow : Grid
    {
        public static readonly string[] Styles = { "Flow", "Breathe", "Strobe", "Calm", "Still" };
        public static readonly string[] Palettes = { "App colours", "Rainbow", "Neon", "Fire", "Ice", "Sunset", "Aurora", "Ocean", "Gold", "Candy", "Toxic", "Blood", "White", "Custom" };
        public static readonly string[] Placements = { "All edges", "Top", "Bottom", "Sides", "Corners" };
        public static readonly string[] Speeds = { "Slow", "Normal", "Fast", "Wild" };
        public static readonly string[] Reactions = { "Off", "Gentle", "Normal", "Strong" };
        public static readonly string[] Softness = { "Sharp line", "Soft", "Dreamy" };

        readonly Rectangle _core = new() { IsHitTestVisible = false }, _bloom = new() { IsHitTestVisible = false };
        readonly LinearGradientBrush _fill = new() { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1), SpreadMethod = GradientSpreadMethod.Reflect };
        readonly RotateTransform _rot = new(0, .5, .5);
        readonly Stopwatch _sw = Stopwatch.StartNew(); double _last, _angle, _breath;
        readonly Random _rnd = new();
        string _maskKey = "", _paletteKey = "";

        public EdgeGlow()
        {
            IsHitTestVisible = false;
            _fill.RelativeTransform = _rot;
            _bloom.Fill = _fill; _core.Fill = _fill;
            Children.Add(_bloom); Children.Add(_core);
        }

        static Color Hex(string s, Color fallback) { try { return (Color)ColorConverter.ConvertFromString(s); } catch { return fallback; } }
        static Color Rgb(int r, int g, int b) => Color.FromRgb((byte)r, (byte)g, (byte)b);

        static Color[] PaletteColors(Settings cfg, Color a, Color b) => cfg.LightPalette switch
        {
            "Rainbow" => new[] { Rgb(255, 60, 60), Rgb(255, 190, 40), Rgb(70, 255, 110), Rgb(50, 200, 255), Rgb(130, 90, 255), Rgb(255, 80, 220) },
            "Neon" => new[] { Rgb(255, 60, 220), Rgb(60, 230, 255), Rgb(150, 90, 255) },
            "Fire" => new[] { Rgb(255, 70, 0), Rgb(255, 170, 30), Rgb(255, 40, 40) },
            "Ice" => new[] { Rgb(110, 215, 255), Rgb(225, 247, 255), Rgb(120, 150, 255) },
            "Sunset" => new[] { Rgb(255, 94, 140), Rgb(255, 170, 60), Rgb(170, 80, 255) },
            "Aurora" => new[] { Rgb(60, 255, 160), Rgb(160, 80, 255), Rgb(60, 200, 255) },
            "Ocean" => new[] { Rgb(0, 120, 255), Rgb(0, 230, 210), Rgb(40, 60, 200) },
            "Gold" => new[] { Rgb(255, 205, 90), Rgb(255, 150, 40), Rgb(255, 240, 190) },
            "Candy" => new[] { Rgb(255, 130, 200), Rgb(150, 220, 255), Rgb(255, 240, 150), Rgb(190, 150, 255) },
            "Toxic" => new[] { Rgb(150, 255, 40), Rgb(40, 255, 150), Rgb(220, 255, 60) },
            "Blood" => new[] { Rgb(255, 20, 40), Rgb(140, 0, 30), Rgb(255, 90, 90) },
            "White" => new[] { Rgb(255, 255, 255), Rgb(205, 220, 255) },
            "Custom" => new[] { Hex(cfg.LightColorA, a), Hex(cfg.LightColorB, b), Hex(cfg.LightColorC, a) },
            _ => new[] { a, b }
        };

        /// energy 0..1 = how loud the music is right now, pulse 0..1 = a sharp beat hit.
        public void Render(Settings cfg, Color appA, Color appB, double energy, double pulse)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 8 || h < 8) return;
            double now = _sw.Elapsed.TotalSeconds, dt = Math.Min(.1, now - _last); _last = now;

            // ---- shape: rebuilt only when thickness / softness / placement / size change ----
            var key = $"{cfg.Thickness}|{cfg.LightSoft}|{cfg.LightPlacement}|{(int)w}x{(int)h}";
            if (key != _maskKey)
            {
                _maskKey = key;
                double t = Math.Max(3, cfg.Thickness);
                var (coreT, coreP, bloomT, bloomP) = cfg.LightSoft switch
                {
                    "Sharp line" => (t * .6, 3.0, t * 2.6, 1.4),
                    "Dreamy" => (t * 1.8, 1.25, t * 9, 1.05),
                    _ => (t * 1.1, 1.6, t * 6, 1.15)
                };
                _core.OpacityMask = Mask(w, h, coreT, coreP, cfg.LightPlacement);
                _bloom.OpacityMask = Mask(w, h, bloomT, bloomP, cfg.LightPlacement);
            }

            // ---- colours ----
            var cols = PaletteColors(cfg, appA, appB);
            var pk = cfg.LightPalette + cols.Length;
            if (pk != _paletteKey || _fill.GradientStops.Count != cols.Length * 2 + 1)
            {   // the colours run round twice across the brush so every edge shows more than one of them
                _paletteKey = pk; var stops = new GradientStopCollection();
                int n = cols.Length * 2;
                for (int i = 0; i <= n; i++) stops.Add(new GradientStop(cols[i % cols.Length], (double)i / n));
                _fill.GradientStops = stops;
            }
            else for (int i = 0; i < _fill.GradientStops.Count; i++) { var c = cols[i % cols.Length]; if (_fill.GradientStops[i].Color != c) _fill.GradientStops[i].Color = c; }

            // ---- motion ----
            double react = cfg.LightReact switch { "Off" => 0, "Gentle" => .5, "Strong" => 1.7, _ => 1 };
            double e = react == 0 ? .55 : Math.Clamp(energy * react, 0, 1), p = Math.Clamp(pulse * react, 0, 1);
            double speed = cfg.LightSpeed switch { "Slow" => .4, "Fast" => 2.2, "Wild" => 4.5, _ => 1 };
            double glow = Math.Clamp(cfg.Glow, 0, 1.2), core, bloom, spin = 26 * speed * (1 + e * .8);
            switch (cfg.LightStyle)
            {
                case "Breathe": { _breath += dt * speed * 1.1; double br = (Math.Sin(_breath) + 1) / 2; core = .3 + br * .6; bloom = .1 + br * .75; spin *= .4; break; }
                case "Strobe": core = .06 + p * 1.0; bloom = p * 1.1; break;
                case "Calm": core = .6 + e * .1; bloom = .3 + e * .15; spin *= .35; break;
                case "Still": core = .55 + e * .4; bloom = .2 + e * .7 + p * .15; spin = 0; break;
                default: core = .6 + e * .4; bloom = .32 + e * .7 + p * .2; break;
            }
            if (cfg.LightPalette == "Fire") bloom *= .9 + _rnd.NextDouble() * .2;
            _angle = (_angle + spin * dt) % 360; _rot.Angle = _angle;
            _core.Opacity = Math.Clamp(core * glow, 0, 1); _bloom.Opacity = Math.Clamp(bloom * glow, 0, 1);
        }

        /// A picture that is solid at the chosen screen edges and fades inwards: reach = how far, power = how sharply.
        static ImageBrush Mask(double w, double h, double reach, double power, string placement)
        {
            int mw = 640, mh = Math.Max(8, (int)Math.Round(mw * h / w));
            var px = new byte[mw * mh * 4];
            double sx = w / mw, sy = h / mh, r = reach * 3;   // r: how round the inside of the corners is
            for (int y = 0; y < mh; y++)
            {
                double py = (y + .5) * sy, dy = Math.Min(py, h - py);
                for (int x = 0; x < mw; x++)
                {
                    double pxl = (x + .5) * sx, dx = Math.Min(pxl, w - pxl), d;
                    switch (placement)
                    {
                        case "Top": d = py; break;
                        case "Bottom": d = h - py; break;
                        case "Sides": d = dx; break;
                        case "Corners": d = Math.Sqrt(dx * dx + dy * dy) / 3.2; break;
                        default:
                            if (dx >= r || dy >= r) d = Math.Min(dx, dy);
                            else { double qx = r - dx, qy = r - dy; d = Math.Max(0, r - Math.Sqrt(qx * qx + qy * qy)); }
                            break;
                    }
                    double a = Math.Exp(-Math.Pow(d / reach, power));
                    if (a < .004) continue;
                    byte v = (byte)(a * 255); int i = (y * mw + x) * 4;
                    px[i] = px[i + 1] = px[i + 2] = px[i + 3] = v;
                }
            }
            var bmp = BitmapSource.Create(mw, mh, 96, 96, PixelFormats.Pbgra32, null, px, mw * 4); bmp.Freeze();
            var brush = new ImageBrush(bmp) { Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear); brush.Freeze();
            return brush;
        }
    }
}
