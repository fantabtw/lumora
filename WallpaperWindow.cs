using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Glowbeat
{
    /// Desktop wallpaper layer (behind the icons). Modes: album motion/still, aurora, still gradient, custom image, custom video.
    public class WallpaperWindow : Window
    {
        public static readonly string[] Modes = { "My wallpaper", "Album motion", "Album still", "Aurora", "Gradient still", "Custom image", "Custom video" };
        readonly Image _blur = new() { Stretch = Stretch.UniformToFill, Opacity = .9 };
        readonly Image _art = new() { Stretch = Stretch.Uniform };
        readonly Border _artBox;
        readonly Grid _albumLayer = new() { ClipToBounds = true };
        readonly AuroraBackground _aurora = new();
        readonly Image _custom = new() { Stretch = Stretch.UniformToFill };
        readonly MediaElement _video = new() { Stretch = Stretch.UniformToFill, IsMuted = true, LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        readonly ScaleTransform _zoom = new(1.15, 1.15);
        readonly TranslateTransform _pan = new();
        string _mode = "", _path = ""; double _t;

        public WallpaperWindow()
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Background = Brushes.Black;
            var root = new Grid();
            var tg = new TransformGroup(); tg.Children.Add(_zoom); tg.Children.Add(_pan);
            _blur.RenderTransform = tg; _blur.RenderTransformOrigin = new Point(.5, .5);
            RenderOptions.SetBitmapScalingMode(_blur, BitmapScalingMode.Linear);
            _albumLayer.Children.Add(_blur);
            _albumLayer.Children.Add(new Border { Background = new RadialGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 0, 0, 0)) });
            _artBox = new Border { Child = _art, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Effect = new DropShadowEffect { BlurRadius = 80, Opacity = .7, ShadowDepth = 0 }, CacheMode = new BitmapCache() };
            _albumLayer.Children.Add(_artBox);
            _video.MediaEnded += (_, __) => { _video.Position = TimeSpan.Zero; _video.Play(); };
            root.Children.Add(_aurora); root.Children.Add(_albumLayer); root.Children.Add(_custom); root.Children.Add(_video);
            Content = root;
            SourceInitialized += (_, __) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                Desktop.SetParent(h, Desktop.WallpaperLayer());
                var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                Native.SetWindowPos(h, IntPtr.Zero, 0, 0, b.Width, b.Height, 0x0010 | 0x0004);
            };
            IsVisibleChanged += (_, __) => { if (_mode == "Custom video") { if (IsVisible) _video.Play(); else _video.Pause(); } };
        }

        public void SetMode(string mode, string path)
        {
            if (mode == _mode && path == _path) return;
            _mode = mode; _path = path ?? "";
            bool album = mode.StartsWith("Album"), aurora = mode == "Aurora" || mode == "Gradient still";
            _albumLayer.Visibility = album ? Visibility.Visible : Visibility.Collapsed;
            _aurora.Visibility = aurora ? Visibility.Visible : Visibility.Collapsed;
            _aurora.Still = mode == "Gradient still";
            _custom.Visibility = mode == "Custom image" ? Visibility.Visible : Visibility.Collapsed;
            _video.Visibility = mode == "Custom video" ? Visibility.Visible : Visibility.Collapsed;
            _custom.Source = null; _video.Stop(); _video.Source = null;
            try
            {
                if (mode == "Custom image" && System.IO.File.Exists(_path))
                {
                    var bi = new BitmapImage(); bi.BeginInit(); bi.UriSource = new Uri(_path); bi.DecodePixelWidth = 2560; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze();
                    _custom.Source = bi;
                }
                if (mode == "Custom video" && System.IO.File.Exists(_path)) { _video.Source = new Uri(_path); if (IsVisible) _video.Play(); }
            }
            catch { }
            if (mode == "Album still") { _zoom.ScaleX = _zoom.ScaleY = 1.15; _pan.X = _pan.Y = 0; }
        }

        /// "My wallpaper" = leave the real Windows wallpaper alone (nothing for this window to draw).
        public bool Passive => _mode == "My wallpaper";
        public bool NeedsArt => _mode.StartsWith("Album") || _mode == "Aurora" || _mode == "Gradient still";

        public void SetArt(ImageSource art, ImageSource tiny, Color a, Color b)
        {
            _blur.Source = tiny; _art.Source = art;
            _artBox.Height = SystemParameters.PrimaryScreenHeight * .42;
            ((DropShadowEffect)_artBox.Effect).Color = a;
            _aurora.SetArt(tiny); _aurora.SetColors(a, b);
        }

        public void Tick(double dt, double pulse)
        {
            _t += dt;
            if (_mode == "Album motion")
            {
                _zoom.ScaleX = _zoom.ScaleY = 1.18 + Math.Sin(_t * .07) * .06;
                _pan.X = Math.Sin(_t * .05) * 60; _pan.Y = Math.Cos(_t * .04) * 40;
            }
            else if (_mode == "Aurora") _aurora.Tick(dt, pulse);
        }
    }
}
