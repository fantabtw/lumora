using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Glowbeat
{
    /// Lyrics floating on the desktop. Visuals are built once per line; each frame only nudges
    /// transforms/opacity/gradient offsets, and glow effects are bitmap-cached on the GPU.
    public class LyricsWindow : Window
    {
        public static readonly string[] Styles = { "Rise", "Karaoke", "Neon", "Typewriter", "Fisheye", "Echo", "Glitch", "Cinema" };
        readonly Canvas _c = new();
        readonly TextBlock _cur = new(), _next = new(), _ghostA = new(), _ghostB = new();
        readonly Border _artBox = new() { Width = 56, Height = 56, CornerRadius = new CornerRadius(10) };
        readonly ImageBrush _artBrush = new() { Stretch = Stretch.UniformToFill };
        ImageSource _artSrc;
        readonly TranslateTransform _move = new(); readonly ScaleTransform _scale = new();
        readonly GradientStop _k1 = new(), _k2 = new(), _k3 = new();
        string _shown, _style; double _age; Color _a;
        static readonly FontFamily UiDefault = new("Segoe UI Variable Display, Segoe UI");
        public static readonly string[] Fonts = { "Default", "Rounded", "Serif", "Mono", "Impact", "Handwritten" };
        FontFamily Ui => _cfg.LyricFont switch { "Rounded" => new FontFamily("Arial Rounded MT Bold, Segoe UI"), "Serif" => new FontFamily("Georgia"), "Mono" => new FontFamily("Consolas"),
            "Impact" => new FontFamily("Impact"), "Handwritten" => new FontFamily("Segoe Print, Ink Free"), _ => UiDefault };
        const double K = 1, W0 = 900, H0 = 300;   // design size; the window scales this as a whole
        double Scale => Math.Clamp(_cfg.LyricScale, .3, 3);
        double _scaleSeen = -1;
        string _lookSeen = ""; bool _blurIn; double _outFade;
        static readonly Effect NextBlur = Freeze(new BlurEffect { Radius = 2.2, KernelType = KernelType.Gaussian });
        readonly BlurEffect _focus = new() { Radius = 0, KernelType = KernelType.Gaussian };
        static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromArgb(110, 255, 255, 255)));
        static readonly Effect Shadow = Freeze(new DropShadowEffect { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 0, Opacity = .8 });
        double Y0 = 76;   // top of the current line; recomputed per line so the words sit centred in the box
        const double Pad = 44;   // breathing room left and right
        readonly TextBlock _out = new() { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false, Opacity = 0 };
        readonly TranslateTransform _outMove = new(); readonly BlurEffect _outBlur = new() { Radius = 0, KernelType = KernelType.Gaussian };
        string _prevLine = "";
        static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

        readonly Settings _cfg; readonly Border _frame = new() { CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(1), IsHitTestVisible = false, Opacity = 0 };
        readonly TextBlock _hint = new() { Text = "drag to move  ·  scroll or drag the corner to resize  ·  right-click to reset", FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)), IsHitTestVisible = false, Opacity = 0 };
        bool _locked; IntPtr _hwnd; Point _gripStart; double _gripScale;
        readonly System.Windows.Threading.DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromMilliseconds(600) };
        readonly Border _grip = new() { Width = 20, Height = 20, CornerRadius = new CornerRadius(6), Opacity = 0, Cursor = System.Windows.Input.Cursors.SizeNWSE,
            Background = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
            Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };

        /// Resize the whole lyrics box around its centre.
        void ApplyScale()
        {
            double k = Scale, cx = Left + Width / 2, cy = Top + Height / 2;
            Width = W0 * k; Height = H0 * k; Left = cx - Width / 2; Top = cy - Height / 2; _scaleSeen = k;
        }

        public LyricsWindow(Settings cfg)
        {
            _cfg = cfg;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Cursor = System.Windows.Input.Cursors.SizeAll;
            _frame.BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255)); _frame.Background = Brushes.Transparent;   // just a faint outline while hovering
            _hint.Visibility = Visibility.Collapsed; ToolTip = "Drag to move · scroll or drag the corner to resize · right-click to reset";
            _c.Children.Add(_frame); _c.Children.Add(_hint); Panel.SetZIndex(_frame, -1);
            MouseEnter += (_, __) => { if (!_locked) _frame.Opacity = _hint.Opacity = _grip.Opacity = 1; };
            MouseLeave += (_, __) => { if (!_grip.IsMouseCaptured) _frame.Opacity = _hint.Opacity = _grip.Opacity = 0; };
            MouseLeftButtonDown += (_, e) => { if (!_locked && e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) { try { DragMove(); } catch { } _cfg.LyricsLeft = Left; _cfg.LyricsTop = Top; _cfg.Save(); } };
            MouseWheel += (_, e) => { if (_locked) return; _cfg.LyricScale = Math.Clamp(_cfg.LyricScale * (e.Delta > 0 ? 1.06 : 1 / 1.06), .3, 3); ApplyScale(); _saveSoon.Stop(); _saveSoon.Start(); };
            MouseRightButtonUp += (_, __) => { if (_locked) return; _cfg.LyricsLeft = _cfg.LyricsTop = double.NaN; _cfg.LyricScale = 1; ApplyScale(); _cfg.Save(); Home(); };
            _saveSoon.Tick += (_, __) => { _saveSoon.Stop(); _cfg.LyricsLeft = Left; _cfg.LyricsTop = Top; _cfg.Save(); };
            foreach (var t in new[] { _ghostA, _ghostB, _cur, _next }) { t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; _c.Children.Add(t); }
            _out.RenderTransform = _outMove; _out.Effect = _outBlur; _c.Children.Add(_out);
            var g = new TransformGroup(); g.Children.Add(_scale); g.Children.Add(_move);
            _cur.RenderTransform = g; _cur.RenderTransformOrigin = new Point(.5, .5);
            _artBox.Background = _artBrush; _c.Children.Add(_artBox);
            _c.Width = W0; _c.Height = H0;
            Content = new Viewbox { Child = _c, Stretch = Stretch.Uniform };   // vector scaling: always crisp
            Width = W0 * Scale; Height = H0 * Scale; Home();
            _frame.Width = W0; _frame.Height = H0; Canvas.SetLeft(_hint, 18); Canvas.SetTop(_hint, 12);
            if (!double.IsNaN(_cfg.LyricsLeft) && !double.IsNaN(_cfg.LyricsTop)) { Left = _cfg.LyricsLeft; Top = _cfg.LyricsTop; }
            foreach (var t in new[] { _ghostA, _ghostB, _cur, _next }) t.Width = W0;
            Canvas.SetTop(_cur, Y0);
            Canvas.SetLeft(_artBox, (W0 - 56) / 2); Canvas.SetTop(_artBox, 0);
            // corner handle: drag to resize
            _grip.MouseLeftButtonDown += (_, e) =>
            {
                if (_locked) return;
                _gripStart = PointToScreen(e.GetPosition(this)); _gripScale = Scale; _grip.CaptureMouse(); e.Handled = true;
            };
            _grip.MouseMove += (_, e) =>
            {
                if (!_grip.IsMouseCaptured) return;
                var p = PointToScreen(e.GetPosition(this));
                double d = ((p.X - _gripStart.X) / W0 + (p.Y - _gripStart.Y) / H0) / 2 * 2;   // drag right/down = bigger
                _cfg.LyricScale = Math.Clamp(_gripScale + d / VisualTreeHelper.GetDpi(this).DpiScaleX, .3, 3); ApplyScale();
            };
            _grip.MouseLeftButtonUp += (_, e) => { if (_grip.IsMouseCaptured) { _grip.ReleaseMouseCapture(); _cfg.LyricsLeft = Left; _cfg.LyricsTop = Top; _cfg.Save(); e.Handled = true; } };
            Canvas.SetLeft(_grip, W0 - 28); Canvas.SetTop(_grip, H0 - 28); _c.Children.Add(_grip);
            SourceInitialized += (_, __) => { _hwnd = new WindowInteropHelper(this).Handle; Native.MakeOverlay(_hwnd, false); ApplyLock(); };
        }

        void Home() { var wa = SystemParameters.WorkArea; Left = wa.Left + (wa.Width - Width) / 2; Top = wa.Bottom - Height - 110; }

        /// Locked = clicks pass straight through the lyrics to whatever is behind them.
        void ApplyLock()
        {
            _locked = _cfg.LyricsLocked; if (_hwnd == IntPtr.Zero) return;
            int s = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
            s = _locked ? s | Native.WS_EX_TRANSPARENT : s & ~Native.WS_EX_TRANSPARENT;
            Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, s);
        }

        void Setup(string style, string line, string next, Color a, Color b)
        {
            _cur.Text = line; _next.Text = next;
            _cur.FontFamily = Ui; _cur.FontWeight = FontWeights.Bold; _cur.FontSize = 46 * K; _cur.FontStyle = FontStyles.Normal;
            _cur.Foreground = _cfg.LyricColor switch { "Accent" => new SolidColorBrush(Color.FromRgb((byte)(a.R / 2 + 127), (byte)(a.G / 2 + 127), (byte)(a.B / 2 + 127))), "Gold" => new SolidColorBrush(Color.FromRgb(255, 214, 120)),
                "Mint" => new SolidColorBrush(Color.FromRgb(150, 255, 210)), "Pink" => new SolidColorBrush(Color.FromRgb(255, 150, 215)), "Sky" => new SolidColorBrush(Color.FromRgb(150, 210, 255)), _ => Brushes.White };
            _cur.Effect = Shadow; _cur.CacheMode = new BitmapCache();
            _next.FontFamily = Ui; _next.FontSize = 22 * K; _next.FontWeight = FontWeights.SemiBold; _next.Foreground = Dim; _next.Visibility = _cfg.LyricShowNext ? Visibility.Visible : Visibility.Collapsed;
            _next.Effect = NextBlur; _next.CacheMode = new BitmapCache();
            _blurIn = style is "Rise" or "Cinema" or "Fisheye" or "Echo";
            _ghostA.Visibility = _ghostB.Visibility = Visibility.Collapsed;
            _cur.Opacity = 1; _move.X = _move.Y = 0; _scale.ScaleX = _scale.ScaleY = 1;
            switch (style)
            {
                case "Karaoke":
                    var kb = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
                    _k1.Color = a; _k1.Offset = 0; _k2.Color = b; _k3.Color = Color.FromArgb(120, 255, 255, 255);
                    kb.GradientStops.Add(_k1); kb.GradientStops.Add(_k2); kb.GradientStops.Add(_k3);
                    kb.GradientStops.Add(new GradientStop(Color.FromArgb(120, 255, 255, 255), 1));
                    _cur.Foreground = kb; _cur.CacheMode = null; break;
                case "Neon":
                    _cur.Foreground = new SolidColorBrush(Color.FromRgb((byte)(255 - (255 - a.R) / 3), (byte)(255 - (255 - a.G) / 3), (byte)(255 - (255 - a.B) / 3)));
                    _cur.Effect = new DropShadowEffect { Color = a, BlurRadius = 36, ShadowDepth = 0, Opacity = 1 };
                    _cur.FontFamily = new FontFamily("Segoe UI Light"); _cur.FontWeight = FontWeights.Light; break;
                case "Typewriter":
                    _cur.FontFamily = new FontFamily("Consolas"); _cur.FontWeight = FontWeights.Normal; _cur.FontSize = 40 * K; _cur.CacheMode = null; break;
                case "Echo":
                case "Glitch":
                    _ghostA.Visibility = _ghostB.Visibility = Visibility.Visible;
                    var ca = style == "Echo" ? Color.FromArgb(90, a.R, a.G, a.B) : Color.FromArgb(200, 255, 0, 80);
                    var cb = style == "Echo" ? Color.FromArgb(45, b.R, b.G, b.B) : Color.FromArgb(200, 0, 220, 255);
                    foreach (var (g, c) in new[] { (_ghostA, ca), (_ghostB, cb) })
                    { g.Text = line; g.FontSize = 46 * K; g.FontWeight = FontWeights.Bold; g.FontFamily = Ui; g.Foreground = new SolidColorBrush(c); g.CacheMode = new BitmapCache(); }
                    if (style == "Glitch") _cur.Effect = null;
                    break;
                case "Cinema":
                    _cur.FontFamily = new FontFamily("Georgia"); _cur.FontStyle = FontStyles.Italic; _cur.FontWeight = FontWeights.Normal; _cur.FontSize = 40 * K;
                    _next.Visibility = Visibility.Collapsed; break;
            }
            // long lines shrink to fit on one line (down to a floor), instead of touching the edges
            double room = W0 - Pad * 2;
            _cur.TextWrapping = TextWrapping.NoWrap; _cur.Width = double.NaN;
            _cur.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (_cur.DesiredSize.Width > room) _cur.FontSize = Math.Max(26, _cur.FontSize * room / _cur.DesiredSize.Width);
            _cur.TextWrapping = TextWrapping.Wrap; _cur.Width = room; Canvas.SetLeft(_cur, Pad);
            foreach (var g in new[] { _ghostA, _ghostB }) { g.FontSize = _cur.FontSize; g.Width = room; }
            _next.Width = room; Canvas.SetLeft(_next, Pad);
            _cur.Measure(new Size(room, double.PositiveInfinity)); _next.Measure(new Size(room, double.PositiveInfinity));
            bool showNext = _next.Visibility == Visibility.Visible && next.Length > 0;
            double block = _cur.DesiredSize.Height + (showNext ? 14 + _next.DesiredSize.Height : 0);
            Y0 = Math.Max(8, (H0 - block) / 2);
            Canvas.SetTop(_cur, Y0); Canvas.SetTop(_next, Y0 + _cur.DesiredSize.Height + 14);
            Canvas.SetTop(_artBox, Math.Max(0, Y0 - 66));
        }

        public void Tick(double dt, string style, string line, string next, double prog, Color a, Color b, double pulse, ImageSource art)
        {
            if (_locked != _cfg.LyricsLocked) ApplyLock();
            if (Math.Abs(_scaleSeen - Scale) > .0001) ApplyScale();   // changed from Settings
            if (art != _artSrc) { _artSrc = art; _artBrush.ImageSource = art; _artBox.Visibility = art == null ? Visibility.Collapsed : Visibility.Visible; }
            line ??= ""; next ??= "";
            var look = $"{_cfg.LyricFont}|{_cfg.LyricShowNext}|{_cfg.LyricColor}";
            if (line != _shown || style != _style || a != _a || look != _lookSeen)
            {
                _lookSeen = look;
                bool newLine = line != _shown;
                _shown = line; _style = style; _a = a;
                if (newLine)
                {
                    _age = 0;
                    _out.Text = _prevLine; _out.FontFamily = _cur.FontFamily; _out.FontSize = _cur.FontSize; _out.FontWeight = _cur.FontWeight; _out.FontStyle = _cur.FontStyle;
                    _out.Foreground = _cur.Foreground is SolidColorBrush ? _cur.Foreground : Brushes.White; _out.Width = W0 - Pad * 2;
                    Canvas.SetLeft(_out, Pad); Canvas.SetTop(_out, Y0); _outFade = _prevLine.Length > 0 && _prevLine != "♪" ? 1 : 0;
                    _prevLine = line;
                }
                Setup(style, line, next, a, b);
            }
            _age += dt;
            if (_outFade > 0)
            {   // the line that was just sung drifts up and dissolves
                _outFade = Math.Max(0, _outFade - dt / .26); double k = 1 - _outFade;
                _out.Opacity = _outFade * _outFade * .7; _outMove.Y = -70 * k; _outBlur.Radius = 14 * k;   // gone before the new line settles
                if (_outFade == 0) _out.Opacity = 0;
            }
            // each new line comes into focus: starts blurred, sharpens as it rises
            if (_blurIn)
            {
                if (_age < .55) { if (_cur.Effect != _focus) { _cur.Effect = _focus; _cur.CacheMode = null; } _focus.Radius = 14 * Math.Pow(1 - _age / .55, 2); }
                else if (_cur.Effect == _focus) { _cur.Effect = Shadow; _cur.CacheMode = new BitmapCache(); }
            }
            double ease = 1 - Math.Pow(1 - Math.Min(1, _age / .6), 4);
            switch (style)
            {
                case "Karaoke":
                    double p = Math.Clamp(prog, 0, 1); _k2.Offset = Math.Max(0, p - .001); _k3.Offset = p; break;
                case "Typewriter":
                    int n = (int)Math.Min(line.Length, _age * 28);
                    var txt = line[..n] + (n < line.Length || (int)(_age * 2) % 2 == 0 ? "▍" : " ");
                    if (_cur.Text != txt) _cur.Text = txt; break;
                case "Fisheye":
                    _scale.ScaleX = _scale.ScaleY = .6 + .4 * ease + pulse * .06; _cur.Opacity = ease; break;
                case "Echo":
                    Canvas.SetTop(_ghostA, Y0 - 14 * (1 + pulse)); Canvas.SetTop(_ghostB, Y0 - 28 * (1 + pulse)); break;
                case "Glitch":
                    double j = (_age < .3 ? 10 : 2) + pulse * 8; var r = Random.Shared;
                    Canvas.SetLeft(_ghostA, (r.NextDouble() - .5) * j); Canvas.SetTop(_ghostA, Y0 + (r.NextDouble() - .5) * j / 2);
                    Canvas.SetLeft(_ghostB, (r.NextDouble() - .5) * j); Canvas.SetTop(_ghostB, Y0 + (r.NextDouble() - .5) * j / 2); break;
                case "Neon":
                    _cur.Opacity = .85 + pulse * .15; break;
                default: // Rise, Cinema
                    _cur.Opacity = ease; _move.Y = style == "Cinema" ? 0 : (1 - ease) * 34; break;
            }
        }
    }
}
