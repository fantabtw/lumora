using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Glowbeat
{
    /// Floating glass "now playing" player that restyles whatever is playing (Spotify etc).
    public class PlayerWindow : Window
    {
        readonly MediaService _m; readonly Settings _cfg;
        readonly Image _bg = new() { Stretch = Stretch.UniformToFill, Opacity = 0.85 };
        readonly Image _art = new() { Width = 132, Height = 132, Stretch = Stretch.UniformToFill };
        readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _artist = new() { FontSize = 14, Foreground = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _src = new() { FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)) };
        readonly TextBlock _time = new() { FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)) };
        readonly Border _track = new() { Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), Cursor = Cursors.Hand };
        readonly Border _fill = new() { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        readonly Button _play;
        readonly Border _artFrame;
        readonly ScaleTransform _scale = new();

        public PlayerWindow(MediaService m, Settings cfg)
        {
            _m = m; _cfg = cfg;
            WindowStyle = WindowStyle.None; Background = new SolidColorBrush(Color.FromRgb(18, 18, 24));
            Native.ChromeLess(this, 0);
            ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; Width = 408; Height = 178; Topmost = false;
            Title = "Lumora";

            var root = new Border();
            var layers = new Grid();
            layers.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(18, 18, 24)) });
            layers.Children.Add(_bg);
            layers.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(70, 0, 0, 0), Color.FromArgb(150, 0, 0, 0), 90) });
            root.Child = layers;
            // clip rounded

            var content = new Grid { Margin = new Thickness(18) };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition());
            _artFrame = new Border { CornerRadius = new CornerRadius(14), Width = 132, Height = 132, ClipToBounds = true,
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                Effect = new DropShadowEffect { BlurRadius = 24, Opacity = 0.6, ShadowDepth = 0 }, CacheMode = new BitmapCache() };
            var artHost = new Grid(); artHost.Children.Add(_art);
            artHost.Clip = new RectangleGeometry(new Rect(0, 0, 132, 132), 14, 14);
            _artFrame.Child = artHost; _artFrame.RenderTransformOrigin = new Point(.5, .5); _artFrame.RenderTransform = _scale;
            RenderOptions.SetBitmapScalingMode(_bg, BitmapScalingMode.Linear);
            content.Children.Add(_artFrame);

            var right = new DockPanel { Margin = new Thickness(18, 2, 0, 0), LastChildFill = false };
            Grid.SetColumn(right, 1);
            var head = new StackPanel(); head.Children.Add(_src); head.Children.Add(_title); head.Children.Add(_artist);
            DockPanel.SetDock(head, Dock.Top); right.Children.Add(head);

            var ctrls = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            ctrls.Children.Add(Btn("", 16, () => _m.Prev()));
            ctrls.Children.Add(_play = Btn("", 22, () => _m.PlayPause()));
            ctrls.Children.Add(Btn("", 16, () => _m.Next()));
            DockPanel.SetDock(ctrls, Dock.Bottom); right.Children.Add(ctrls);

            var prog = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var bar = new Grid(); bar.Children.Add(_track); bar.Children.Add(_fill);
            _track.MouseLeftButtonDown += (_, e) =>
            {
                if (_m.Duration.TotalSeconds > 0) _m.Seek(TimeSpan.FromSeconds(_m.Duration.TotalSeconds * e.GetPosition(_track).X / _track.ActualWidth));
                e.Handled = true;
            };
            prog.Children.Add(bar); prog.Children.Add(_time);
            DockPanel.SetDock(prog, Dock.Bottom); right.Children.Add(prog);
            content.Children.Add(right);
            layers.Children.Add(content);

            Content = root;
            MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            LocationChanged += (_, __) => { _cfg.PlayerLeft = Left; _cfg.PlayerTop = Top; };
            var wa = SystemParameters.WorkArea;
            Left = double.IsNaN(cfg.PlayerLeft) ? wa.Right - Width - 12 : cfg.PlayerLeft;
            Top = double.IsNaN(cfg.PlayerTop) ? wa.Bottom - Height - 12 : cfg.PlayerTop;
            Update();
        }

        Button Btn(string glyph, double size, Action click)
        {
            var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Foreground = Brushes.White,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Width = 48, Height = 40, Cursor = Cursors.Hand, Focusable = false };
            var tpl = new ControlTemplate(typeof(Button));
            var f = new FrameworkElementFactory(typeof(ContentPresenter));
            f.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); f.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            var bd = new FrameworkElementFactory(typeof(Border)); bd.SetValue(Border.BackgroundProperty, Brushes.Transparent); bd.AppendChild(f);
            tpl.VisualTree = bd; b.Template = tpl;
            b.MouseEnter += (_, __) => b.Opacity = 0.7; b.MouseLeave += (_, __) => b.Opacity = 1;
            b.Click += (_, __) => click();
            return b;
        }

        static string Fmt(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";
        static string Pretty(string id)
        {
            id = id.ToLowerInvariant();
            if (id.Contains("spotify")) return "SPOTIFY";
            if (id.Contains("applemusic") || id.Contains("itunes")) return "APPLE MUSIC";
            if (id.Contains("chrome")) return "CHROME"; if (id.Contains("msedge")) return "EDGE"; if (id.Contains("firefox")) return "FIREFOX";
            if (id.Contains("amazon")) return "AMAZON MUSIC";
            return id.Length == 0 ? "NOTHING PLAYING" : id.Split('!')[0].Split('.')[0].ToUpperInvariant();
        }

        public void Update()
        {
            _title.Text = _m.Title.Length > 0 ? _m.Title : "Play something";
            _artist.Text = _m.Artist;
            _src.Text = Pretty(_m.Source);
            _art.Source = _m.Art; _bg.Source = _m.ArtBlur;
            _play.Content = _m.Playing ? "" : "";
            var ca = _cfg.UseAlbumColors ? _m.ColorA : (Color)ColorConverter.ConvertFromString(_cfg.CustomColorA);
            var cb = _cfg.UseAlbumColors ? _m.ColorB : (Color)ColorConverter.ConvertFromString(_cfg.CustomColorB);
            _fill.Background = new LinearGradientBrush(ca, cb, 0);
        }

        /// Called every frame: progress + art "breathes" with the beat.
        public void Tick(double pulse)
        {
            var d = _m.Duration; var p = _m.Position;
            if (d.TotalSeconds > 0 && p > d) p = d;
            double frac = d.TotalSeconds > 0 ? p.TotalSeconds / d.TotalSeconds : 0;
            _fill.Width = Math.Max(0, _track.ActualWidth * frac);
            var tt = d.TotalSeconds > 0 ? $"{Fmt(p)}  /  {Fmt(d)}" : ""; if (_time.Text != tt) _time.Text = tt;
            _scale.ScaleX = _scale.ScaleY = 1 + pulse * 0.035;
        }
    }
}
