using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Glowbeat
{
    /// Desktop mode: Lumora lives on the desktop itself — full-screen backdrop, big clock, up-next list,
    /// album cards in 3D and a pill player bar. Sits at the very bottom of the window stack (apps stay on top).
    public class DesktopWindow : Window
    {
        readonly MediaService _m; readonly Settings _cfg; readonly SpotifyApi _sp;
        public Action OpenSettings, OpenSearch, ExitDesktop, ToggleLyrics;
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
        static readonly FontFamily Ui = new("Segoe UI Variable Display, Segoe UI");

        // backdrop
        readonly Image _wash = new() { Stretch = Stretch.UniformToFill };
        readonly AuroraBackground _aurora = new();
        readonly Image _custom = new() { Stretch = Stretch.UniformToFill };
        readonly MediaElement _video = new() { Stretch = Stretch.UniformToFill, IsMuted = true, LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        readonly ScaleTransform _zoom = new(1.12, 1.12); readonly TranslateTransform _pan = new(); readonly RotateTransform _tilt = new();
        readonly MediaElement _mv = new() { Stretch = Stretch.UniformToFill, IsMuted = true, LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Opacity = 0 }; string _mvKey = "";
        BitmapSource _sharpCover; string _sharpKey = "";
        readonly Image _cover = new() { Stretch = Stretch.UniformToFill, Opacity = 0 };   // a soft-focus copy of the cover, full screen
        readonly LinearGradientBrush _coverMask = new() { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; string _coverKey = "";
        string _mode = "", _path = "", _fitSeen = "", _brightSeen = ""; double _t; int _frame;
        readonly Rectangle _shade = new() { IsHitTestVisible = false, Opacity = 0 };
        readonly Rectangle _dim = new() { IsHitTestVisible = false }, _tint = new() { IsHitTestVisible = false, Opacity = .22 };
        readonly SolidColorBrush _tintBrush = new(Colors.Transparent);

        // foreground (designed on a 1920x1080 canvas, scaled to the screen)
        readonly Canvas _stage = new() { Width = 1920, Height = 1080 };
        readonly TextBlock _date = new(), _time = new();
        readonly StackPanel _list = new();
        readonly CoverFlow3D _flow = new() { CoverW = 1.5, CoverH = 1.98, CenterX = 0, Spread = 1.5, Step = 1.05, Angle = 32, Depth = .7, Mirror = false, ShadeSides = false, Halo = false, MaxSide = 2.6, LightStrength = 70 };
        readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal };
        readonly TextBlock _barTitle = new(), _barSub = new();
        readonly Border _barArt = new() { Width = 44, Height = 44, CornerRadius = new CornerRadius(9) };
        readonly ImageBrush _barArtBrush = new() { Stretch = Stretch.UniformToFill };
        readonly Border _progBg = new() { Height = 3, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), Cursor = Cursors.Hand };
        readonly Border _prog = new() { Height = 3, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = Brushes.White };
        TextBlock _playGlyph, _likeGlyph, _repeatGlyph; FrameworkElement _clock; Border _srcDot;
        readonly TextBlock _listHead = new(), _listSub = new();
        List<Album> _albums = new(), _cached; string _artistKey = "", _songKey = ""; int _lastSec = -1;
        SpotifyApi.PlayerState _state; Color _a = Color.FromRgb(255, 170, 90);
        IntPtr _hwnd; bool _usingSongs; double _guard; int _guardLogs;
        FrameworkElement _listHost; StackPanel _listScroll; int _listOffset; readonly List<Border> _rows = new();
        readonly List<(string title, Func<Task> click)> _rowActions = new();   // what each row does, so the self-test can press them
        readonly TranslateTransform _stageMove = new(); readonly ScaleTransform _stageScale = new(1, 1);
        record CardItem(string Title, string Sub, string Uri, Album Album, int Ahead = 0);   // Ahead = how many songs from now in the queue (1 = next)
        List<CardItem> _cards = new();

        /// Hosts live, clickable 2D content on a plane turned in 3D (used for the angled song list).
        static Viewport3D Tilted(FrameworkElement content, double w, double h, double angle)
        {
            var vp = new Viewport3D { ClipToBounds = false };
            double a = w / h;
            vp.Camera = new System.Windows.Media.Media3D.PerspectiveCamera(new System.Windows.Media.Media3D.Point3D(0, 0, 2.9), new System.Windows.Media.Media3D.Vector3D(0, 0, -1), new System.Windows.Media.Media3D.Vector3D(0, 1, 0), 45);
            var mesh = new System.Windows.Media.Media3D.MeshGeometry3D
            {
                Positions = new System.Windows.Media.Media3D.Point3DCollection { new(-a, -1, 0), new(a, -1, 0), new(a, 1, 0), new(-a, 1, 0) },
                TextureCoordinates = new PointCollection { new(0, 1), new(1, 1), new(1, 0), new(0, 0) },
                TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 }
            };
            var mat = new System.Windows.Media.Media3D.DiffuseMaterial(Brushes.White);
            System.Windows.Media.Media3D.Viewport2DVisual3D.SetIsVisualHostMaterial(mat, true);
            var v = new System.Windows.Media.Media3D.Viewport2DVisual3D { Geometry = mesh, Material = mat, Visual = content,
                Transform = new System.Windows.Media.Media3D.RotateTransform3D(new System.Windows.Media.Media3D.AxisAngleRotation3D(new System.Windows.Media.Media3D.Vector3D(0, 1, 0), angle)) };
            vp.Children.Add(v);
            vp.Children.Add(new System.Windows.Media.Media3D.ModelVisual3D { Content = new System.Windows.Media.Media3D.AmbientLight(Colors.White) });
            return vp;
        }
        readonly Rectangle[] _edges = new Rectangle[4]; readonly GradientStop[][] _edgeStops = new GradientStop[4][];

        /// Queue, song cards, likes and "play this" come from Spotify's login, so they only apply while Spotify is the app playing.
        bool SpotifyOn => _sp?.Connected == true && _m.IsSpotify;
        static SolidColorBrush W(byte a) => new(Color.FromArgb(a, 255, 255, 255));

        public DesktopWindow(MediaService m, Settings cfg, SpotifyApi sp)
        {
            _m = m; _cfg = cfg; _sp = sp;
            Title = "Lumora Desktop";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Background = Brushes.Black;
            var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            var root = new Grid { ClipToBounds = true };
            var tg = new TransformGroup(); tg.Children.Add(_zoom); tg.Children.Add(_tilt); tg.Children.Add(_pan);
            _cover.RenderTransform = tg; _cover.RenderTransformOrigin = new Point(.5, .5);
            RenderOptions.SetBitmapScalingMode(_cover, BitmapScalingMode.HighQuality);
            // feather the cover's left and right edges into the blurred fill behind it
            for (int i = 0; i < 4; i++) _coverMask.GradientStops.Add(new GradientStop(i == 0 || i == 3 ? Colors.Transparent : Colors.Black, i / 3.0));
            root.SizeChanged += (_, __) =>
            {
                double w = root.ActualWidth, h = root.ActualHeight; if (w <= 0 || h <= 0) return;
                double half = Math.Min(.5, h / w / 2), l = .5 - half, r = .5 + half, f = half * .03;   // the square cover's span across the screen
                _coverMask.GradientStops[0].Offset = l; _coverMask.GradientStops[1].Offset = l + f; _coverMask.GradientStops[2].Offset = r - f; _coverMask.GradientStops[3].Offset = r;
            };
            RenderOptions.SetBitmapScalingMode(_wash, BitmapScalingMode.Linear);
            _video.MediaEnded += (_, __) => { _video.Position = TimeSpan.Zero; _video.Play(); };
            root.Children.Add(_aurora); root.Children.Add(_wash); root.Children.Add(_cover); root.Children.Add(_mv); root.Children.Add(_custom); root.Children.Add(_video);
            _mv.MediaEnded += (_, __) => { _mv.Position = TimeSpan.Zero; _mv.Play(); };
            _mv.MediaOpened += (_, __) => _mv.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1200)));
            _mv.MediaFailed += (_, ev) => { Log("music video FAILED to play: " + ev.ErrorException?.Message); _mv.BeginAnimation(OpacityProperty, null); _mv.Opacity = 0; };
            _mv.MediaOpened += (_, __) => Log($"music video playing: {_mv.NaturalVideoWidth}x{_mv.NaturalVideoHeight}");
            _tint.Fill = _tintBrush; root.Children.Add(_tint);
            _shade.Fill = Brushes.Black; root.Children.Add(_shade);
            _dim.Fill = new RadialGradientBrush(Color.FromArgb(70, 0, 0, 0), Color.FromArgb(190, 0, 0, 0)) { RadiusX = .9, RadiusY = .9 }; root.Children.Add(_dim);
            root.Children.Add(new Viewbox { Child = _stage, Stretch = Stretch.Uniform });
            var dirs = new[] { (new Point(0, 0), new Point(0, 1), VerticalAlignment.Top, HorizontalAlignment.Stretch), (new Point(0, 1), new Point(0, 0), VerticalAlignment.Bottom, HorizontalAlignment.Stretch),
                               (new Point(0, 0), new Point(1, 0), VerticalAlignment.Stretch, HorizontalAlignment.Left), (new Point(1, 0), new Point(0, 0), VerticalAlignment.Stretch, HorizontalAlignment.Right) };
            for (int i = 0; i < 4; i++)
            {
                _edgeStops[i] = new[] { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, .3), new GradientStop(Colors.Transparent, 1) };
                _edges[i] = new Rectangle { IsHitTestVisible = false, VerticalAlignment = dirs[i].Item3, HorizontalAlignment = dirs[i].Item4,
                    Fill = new LinearGradientBrush(new GradientStopCollection(_edgeStops[i]), dirs[i].Item1, dirs[i].Item2) };
                root.Children.Add(_edges[i]);
            }
            Content = root;
            BuildStage();
            var st = new TransformGroup(); st.Children.Add(_stageScale); st.Children.Add(_stageMove);
            _stage.RenderTransform = st; _stage.RenderTransformOrigin = new Point(.5, .5); ApplyPlacement();
            // drag empty space to move everything · Ctrl+scroll to resize · double right-click to reset
            Point dragFrom = default; double sx = 0, sy = 0; bool dragging = false;
            _stage.Background = Brushes.Transparent;
            root.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is Viewbox || e.OriginalSource == _stage || e.OriginalSource is Canvas || e.OriginalSource is Image || e.OriginalSource is Rectangle) { dragging = true; dragFrom = e.GetPosition(root); sx = _cfg.DeskX; sy = _cfg.DeskY; root.CaptureMouse(); } };
            root.MouseMove += (_, e) => { if (!dragging) return; var p = e.GetPosition(root); double k = 1920.0 / Math.Max(1, root.ActualWidth); _cfg.DeskX = sx + (p.X - dragFrom.X) * k; _cfg.DeskY = sy + (p.Y - dragFrom.Y) * k; ApplyPlacement(); };
            root.MouseLeftButtonUp += (_, __) => { if (dragging) { dragging = false; root.ReleaseMouseCapture(); _cfg.Save(); } };
            root.PreviewMouseWheel += (_, e) => { if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return; _cfg.DeskScale = Math.Clamp(_cfg.DeskScale * (e.Delta > 0 ? 1.05 : 1 / 1.05), .5, 1.8); ApplyPlacement(); _cfg.Save(); e.Handled = true; };
            root.MouseRightButtonDown += (_, e) => { if (e.ClickCount == 2) { _cfg.DeskX = _cfg.DeskY = 0; _cfg.DeskScale = 1; ApplyPlacement(); _cfg.Save(); } };
            SourceInitialized += (_, __) =>
            {
                _hwnd = new WindowInteropHelper(this).Handle;
                int s = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, s);
                Native.SetWindowPos(_hwnd, IntPtr.Zero, b.X, b.Y, b.Width, b.Height, 0x0010 | 0x0004);
                Desktop.PlaceJustAboveDesktop(_hwnd);
                // Clicking the desktop view must never activate the app (that pulled the main window in front of everything).
                HwndSource.FromHwnd(_hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg == 0x0021) { handled = true; return new IntPtr(3); }   // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                    return IntPtr.Zero;
                });
            };
            Activated += (_, __) => SinkToBottom();
            PreviewMouseDown += (_, __) => SinkToBottom();
            IsVisibleChanged += (_, __) => { if (!IsVisible) { _mv.Stop(); _mv.Source = null; _mvKey = ""; } if (IsVisible) { SinkToBottom(); Refresh(); if (_mode == "Custom video") _video.Play(); } else _video.Pause(); };
            _m.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (IsVisible) Refresh(); }));
        }

        public void ApplyPlacement()
        {
            if (IsVisible) Refresh();   // picks up colour changes from Settings straight away
            _stageMove.X = _cfg.DeskX; _stageMove.Y = _cfg.DeskY; _stageScale.ScaleX = _stageScale.ScaleY = _cfg.DeskScale;
            if (_clock != null) _clock.Visibility = _cfg.DeskClock ? Visibility.Visible : Visibility.Collapsed;
            if (_listHost != null) _listHost.Visibility = _cfg.DeskList ? Visibility.Visible : Visibility.Collapsed;
        }

        // NOT the very bottom: that is underneath the Windows desktop, where the view disappears.
        void SinkToBottom() { if (_hwnd != IntPtr.Zero) Desktop.PlaceJustAboveDesktop(_hwnd); }

        // ---------- building blocks ----------
        static TextBlock Txt(double size, FontWeight w, byte alpha = 255) => new()
        { FontSize = size, FontWeight = w, Foreground = W(alpha), FontFamily = Ui, TextTrimming = TextTrimming.CharacterEllipsis };

        // "liquid glass": see-through tint, a sheen from the top-left and a bright rim that fades away
        static Brush GlassFill() => new LinearGradientBrush(new GradientStopCollection {
            new(Color.FromArgb(64, 255, 255, 255), 0), new(Color.FromArgb(22, 255, 255, 255), .35), new(Color.FromArgb(14, 255, 255, 255), .7), new(Color.FromArgb(40, 255, 255, 255), 1) }, new Point(0, 0), new Point(1, 1));
        static Brush GlassRim() => new LinearGradientBrush(new GradientStopCollection {
            new(Color.FromArgb(210, 255, 255, 255), 0), new(Color.FromArgb(40, 255, 255, 255), .4), new(Color.FromArgb(25, 255, 255, 255), .7), new(Color.FromArgb(120, 255, 255, 255), 1) }, new Point(0, 0), new Point(1, 1));
        static Border GlassBox(double radius) => Fx.Spotlight(Look.Panel(new Border { CornerRadius = new CornerRadius(radius) }), .8);

        Border IconBtn(string glyph, double size, Action click, out TextBlock tb, double box = 40)
        {
            tb = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = box, Height = box, CornerRadius = new CornerRadius(box / 2), Background = Brushes.Transparent, Child = tb, Cursor = Cursors.Hand };
            Fx.Glow(tb);
            b.MouseLeftButtonUp += (_, e) => { click(); e.Handled = true; };
            return b;
        }
        Border IconBtn(string glyph, double size, Action click, double box = 40) => IconBtn(glyph, size, click, out _, box);

        void Place(UIElement el, double x, double y) { Canvas.SetLeft(el, x); Canvas.SetTop(el, y); _stage.Children.Add(el); }

        void BuildStage()
        {
            // clock
            var clock = new StackPanel { Width = 1920, IsHitTestVisible = false };
            _date.FontFamily = Ui; _date.FontSize = 20; _date.FontWeight = FontWeights.SemiBold; _date.TextAlignment = TextAlignment.Center;
            _time.FontFamily = new FontFamily("Bahnschrift Light Condensed, Bahnschrift, Segoe UI Light"); _time.FontSize = 250; _time.FontWeight = FontWeights.Light; _time.TextAlignment = TextAlignment.Center; _time.Margin = new Thickness(0, -30, 0, 0);
            _time.Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 0, Opacity = .75, Color = Colors.Black };
            _date.Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 0, Opacity = .8, Color = Colors.Black };
            clock.Children.Add(_date); clock.Children.Add(_time); clock.CacheMode = new BitmapCache();
            _clock = clock; Place(clock, 0, 62);

            // up-next list
            var listBox = new StackPanel { Width = 300 };
            var head = new StackPanel { Margin = new Thickness(10, 0, 0, 10) };
            _listHead.FontFamily = Ui; _listHead.FontSize = 19; _listHead.FontWeight = FontWeights.Bold; _listHead.Foreground = Brushes.White;
            _listSub.FontFamily = Ui; _listSub.FontSize = 12; _listSub.Foreground = W(150);
            head.Children.Add(_listHead); head.Children.Add(_listSub);
            listBox.Children.Add(head); listBox.Children.Add(_list);
            listBox.OpacityMask = new LinearGradientBrush(new GradientStopCollection { new(Colors.Black, 0), new(Colors.Black, .72), new(Colors.Transparent, 1) }, 90);
            listBox.Width = 300; listBox.Height = 560; listBox.Background = Brushes.Transparent;
            _listHost = Tilted(listBox, 300, 560, 24);
            _listHost.Width = 520; _listHost.Height = 860;
            _listScroll = listBox;
            listBox.MouseWheel += (_, e) => { _listOffset = Math.Clamp(_listOffset - Math.Sign(e.Delta), 0, Math.Max(0, _rows.Count - 3)); ShowRows(); e.Handled = true; };
            Place(_listHost, 196, 172);

            // album cards
            _flow.Width = 900; _flow.Height = 600; _flow.ClipToBounds = false;
            _flow.Camera.Position = new System.Windows.Media.Media3D.Point3D(0, 0, 9.6); _flow.Camera.LookDirection = new System.Windows.Media.Media3D.Vector3D(0, 0, -1); _flow.Camera.FieldOfView = 38;
            _flow.Clicked += FlowClicked;
            Place(_flow, 510, 292);

            Place(_dots, 548, 800);
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (glyph, act, tip) in new (string, Action, string)[] { ("", () => OpenSearch?.Invoke(), "Search"), ("", () => OpenSettings?.Invoke(), "Settings"), ("", () => ExitDesktop?.Invoke(), "Leave desktop mode") })
            {
                var tb = IconBtn(glyph, 14, act, 40); tb.Margin = new Thickness(4, 0, 4, 0); tb.ToolTip = tip;
                tools.Children.Add(Fx.Spotlight(Look.Panel(tb), .8));
            }
            tools.ToolTip = "Search  ·  Settings  ·  Leave desktop mode";
            Place(tools, 1228, 782);

            // pill player bar
            var bar = GlassBox(34); bar.Width = 850; bar.Height = 68; bar.Padding = new Thickness(16, 0, 16, 0);
            bar.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = .45 };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var src = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(Color.FromRgb(30, 215, 96)), Margin = new Thickness(2, 0, 8, 0), ToolTip = "Listening to Spotify",
                Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 13, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            _srcDot = src; left.Children.Add(src);
            left.Children.Add(IconBtn("", 16, () => _m.Prev()));
            left.Children.Add(IconBtn("", 19, () => _m.PlayPause(), out _playGlyph, 44));
            left.Children.Add(IconBtn("", 16, () => _m.Next()));
            left.Children.Add(IconBtn("", 14, CycleRepeat, out _repeatGlyph));
            g.Children.Add(left);

            var mid = new Grid { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            mid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); mid.ColumnDefinitions.Add(new ColumnDefinition());
            _barArt.Background = _barArtBrush; mid.Children.Add(_barArt);
            var txt = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(txt, 1);
            _barTitle.FontFamily = Ui; _barTitle.FontSize = 15; _barTitle.FontWeight = FontWeights.SemiBold; _barTitle.Foreground = Brushes.White; _barTitle.TextTrimming = TextTrimming.CharacterEllipsis;
            _barSub.FontFamily = Ui; _barSub.FontSize = 12; _barSub.Foreground = W(170); _barSub.TextTrimming = TextTrimming.CharacterEllipsis;
            var pg = new Grid { Margin = new Thickness(0, 6, 0, 0) }; pg.Children.Add(_progBg); pg.Children.Add(_prog);
            _progBg.MouseLeftButtonUp += (_, e) => { if (_m.Duration.TotalSeconds > 0) _m.Seek(TimeSpan.FromSeconds(_m.Duration.TotalSeconds * e.GetPosition(_progBg).X / _progBg.ActualWidth)); e.Handled = true; };
            txt.Children.Add(_barTitle); txt.Children.Add(_barSub); txt.Children.Add(pg);
            mid.Children.Add(txt); Grid.SetColumn(mid, 1); g.Children.Add(mid);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(right, 2);
            right.Children.Add(IconBtn("", 15, ToggleLike, out _likeGlyph));
            right.Children.Add(IconBtn("", 15, () => ToggleLyrics?.Invoke()));
            right.Children.Add(IconBtn("", 15, () => Desktop.ToggleClear()));
            g.Children.Add(right);
            bar.Child = g;
            Place(bar, 535, 846);
        }

        // ---------- data ----------
        async void Refresh()
        {
            LoadMusicVideo();
            _playGlyph.Text = _m.Playing ? "" : "";
            _barTitle.Text = _m.Title.Length > 0 ? _m.Title : "Nothing playing";
            _barSub.Text = _m.Title.Length > 0 ? (_m.AlbumTitle.Length > 0 ? $"{_m.Artist} — {_m.AlbumTitle}" : _m.Artist) : "Press play in Spotify or Apple Music";
            if (_srcDot != null) { _srcDot.Background = new SolidColorBrush(_m.IsAppleMusic ? Color.FromRgb(250, 45, 72) : Color.FromRgb(30, 215, 96)); _srcDot.ToolTip = "Listening to " + _m.AppName; }
            _barArtBrush.ImageSource = _m.Art; _wash.Source = _m.ArtBlur; _aurora.SetArt(_m.ArtBlur);
            _a = _cfg.UseAlbumColors ? _m.ColorA : (Color)ColorConverter.ConvertFromString(_cfg.CustomColorA);
            var warm = Color.FromRgb((byte)(_a.R / 2 + 127), (byte)(_a.G / 2 + 110), (byte)(_a.B / 2 + 90));
            Color clock = _cfg.ClockColor switch
            {
                "White" => Colors.White, "Gold" => Color.FromRgb(255, 214, 120), "Pink" => Color.FromRgb(255, 150, 215), "Sky" => Color.FromRgb(150, 210, 255),
                "Mint" => Color.FromRgb(150, 255, 210), "Red" => Color.FromRgb(255, 110, 110), "Custom" => SafeColor(_cfg.ClockCustomColor), _ => warm
            };
            _time.Foreground = new SolidColorBrush(Color.FromArgb(225, clock.R, clock.G, clock.B)); _date.Foreground = new SolidColorBrush(clock);
            _prog.Background = new LinearGradientBrush(_a, _cfg.UseAlbumColors ? _m.ColorB : (Color)ColorConverter.ConvertFromString(_cfg.CustomColorB), 0);
            _aurora.SetColors(_a, _m.ColorB); _tintBrush.Color = _a;
            ApplyBackdrop(); ApplyShade();

            var sk = _m.Title + "|" + _m.Artist;
            if (sk != _songKey && _m.Title.Length > 0) { _songKey = sk; LoadList(); LoadState(); }
            LoadCover();
            var ak = _m.Artist + "|" + _m.AlbumTitle;
            if (!_usingSongs && ak != _artistKey && _m.Artist.Length > 0)
            {
                bool same = _artistKey.StartsWith(_m.Artist + "|"); _artistKey = ak;
                try
                {
                    if (!same || _cached == null) _cached = await OnlineData.ArtistAlbums(_m.Artist);
                    if (_artistKey == ak) await BuildCards(_cached);
                }
                catch { }
            }
        }

        /// The playing song's cover, full screen. Fetches a high-resolution copy so it stays sharp at desktop size, then fades it in.
        async void LoadCover()
        {
            var key = _m.Title + "|" + _m.Artist + "|" + _cfg.CoverSharpness + "|" + _cfg.CoverFit;
            if (key == _coverKey || _m.Title.Length == 0) return; _coverKey = key;
            ImageSource pic = _m.Art;   // what Windows reports: always the right cover, but small
            var songOnly = _m.Title + "|" + _m.Artist;
            bool shownQuick = false;
            if (songOnly == _sharpKey && _sharpCover != null) { pic = _sharpCover; goto styled; }   // same song, only the styling changed: no re-download
            // the new song's cover goes up straight away from what Windows already has; the sharper copy replaces it when it arrives
            if (pic != null) { Show(pic, 0, 280); shownQuick = true; }
            try
            {   // Spotify's own 640px cover for exactly this track (never a guess from a search)
                if (SpotifyOn)
                {
                    await Task.Delay(700);   // let Spotify's "now playing" catch up with the song change
                    var st = await _sp.State();
                    if (key == _coverKey && st?.ArtUrl != null && string.Equals(st.Title, _m.Title, StringComparison.OrdinalIgnoreCase))
                    { var hi = await Download(st.ArtUrl, 1280); if (hi != null) pic = hi; }
                }
                // sharper still: a 2000px copy, used only when album and artist match exactly
                var big = await OnlineData.HiResCover(_m.AlbumTitle, _m.Artist);
                if (key == _coverKey && big != null) { var hi2 = await Download(big, 1600); if (hi2 != null && hi2.PixelWidth >= 900) { pic = hi2; Log($"cover: high-res {hi2.PixelWidth}px for {_m.AlbumTitle}"); } }
                else if (key == _coverKey) Log($"cover: standard {(pic as BitmapSource)?.PixelWidth}px for {_m.AlbumTitle} (no exact high-res match)");
            }
            catch { }
            if (key != _coverKey || pic == null) return;
            _sharpCover = pic as BitmapSource; _sharpKey = songOnly;
            if (shownQuick && ReferenceEquals(pic, _m.Art)) return;   // nothing sharper was found: what is showing already is the cover
            styled:
            Show(pic, shownQuick ? .55 : 0, shownQuick ? 500 : 700);

            // Styles a cover for the backdrop (fit, softness) and puts it on screen.
            void Show(ImageSource pic, double from, int ms)
            {
                if (pic is BitmapSource sharp)
                {
                    try
                    {
                        if (_cfg.CoverFit == "Balanced")
                        {   // meet in the middle: trim an eighth off the top and bottom, so the rest only has to widen by a third to fill a wide screen
                            double screen = Math.Max(1, ActualWidth / Math.Max(1, ActualHeight)), keep = Math.Min(1, 1 / Math.Sqrt(screen));   // 16:9 -> keep 75% of the height
                            int ch = Math.Max(8, (int)(sharp.PixelHeight * keep)), cy = (sharp.PixelHeight - ch) / 2;
                            var cut = new CroppedBitmap(sharp, new Int32Rect(0, cy, sharp.PixelWidth, ch)); cut.Freeze(); sharp = cut; pic = cut;
                        }
                        int bleed = _cfg.CoverFit == "Whole cover" ? 0 : _cfg.CoverFit == "Fill screen" ? 40 : 0;   // Stretch: a sliver of bleed keeps blurred edges solid   // whole-cover mode must not trim the picture
                        if (_cfg.CoverSharpness == "Dreamy") pic = MediaService.MakeBlur(sharp, 512, 11, bleed);
                        else if (_cfg.CoverSharpness != "Sharp") pic = MediaService.MakeBlur(sharp, Math.Min(1600, Math.Max(900, sharp.PixelWidth)), sharp.PixelWidth >= 1500 ? 6 : 4.5, bleed);
                    }
                    catch { }
                }
                if (key != _coverKey) return;
                _cover.Source = pic;
                _cover.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(ms)));
            }
        }

        double _shadeBase; bool _autoShade;
        /// Bright covers (white, yellow, light photos) get darkened a bit more automatically, so the clock and lyrics stay readable.
        void ApplyShade()
        {
            double extra = _autoShade ? Math.Clamp((_m.ArtBrightness - .32) * .95, 0, .42) : 0;
            _shade.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(Math.Min(.8, _shadeBase + extra), TimeSpan.FromMilliseconds(700)));
        }

        static Color SafeColor(string hex) { try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Colors.White; } }

        /// If the playing song has a music video, loop its preview clip (silent) as the backdrop; otherwise the cover stays.
        async void LoadMusicVideo()
        {
            bool want = (_cfg.DeskMusicVideo && _cfg.WallpaperMode.StartsWith("Album") && _m.Title.Length > 0) || TestVideo != null;
            var key = want ? (TestVideo ?? _m.Title + "|" + _m.Artist) : "";
            if (key == _mvKey) { if (want && TestVideo == null && _m.Playing != _mvPlaying && _mv.Source != null) { _mvPlaying = _m.Playing; if (_m.Playing) _mv.Play(); else _mv.Pause(); } return; }
            _mvKey = key;
            _mv.BeginAnimation(OpacityProperty, null); _mv.Opacity = 0; _mv.Stop(); _mv.Source = null;
            if (!want) return;
            string file = null; try { file = TestVideo != null ? await OnlineData.MusicVideoClip(TestVideo.Split('|')[0], TestVideo.Split('|')[1]) : await OnlineData.MusicVideoClip(_m.Title, _m.Artist); } catch { }
            Log("music video: " + (file == null ? "none for " : "found for ") + _m.Title);
            if (key != _mvKey || file == null || !IsVisible) return;
            _mv.Source = new Uri(file); _mvPlaying = true; _mv.Play();
        }
        bool _mvPlaying;
        public static string TestVideo;   // "--mvtest Title|Artist": force a known video to check playback

        void ApplyBackdrop()
        {
            var mode = _cfg.WallpaperMode; var path = _cfg.CustomWallpaperPath ?? "";
            if (mode == _mode && path == _path && _fitSeen == _cfg.CoverFit && _brightSeen == _cfg.BackgroundBrightness) return; _mode = mode; _path = path;
            bool album = mode.StartsWith("Album"), aur = mode == "Aurora" || mode == "Gradient still", mine = mode == "My wallpaper";
            // how much the backdrop is darkened so the text on top stays readable: the user picks
            double dark = _cfg.BackgroundBrightness switch { "Full" => 0, "Bright" => .35, "Dim" => 1, _ => .65 };   // "Medium" = .65
            _dim.Opacity = (mine || mode.StartsWith("Custom") || album ? .6 : 1) * (aur ? 1 : dark); _shadeBase = album ? .42 * dark : 0; _autoShade = album && _cfg.BackgroundBrightness != "Full"; _brightSeen = _cfg.BackgroundBrightness; ApplyShade(); _tint.Visibility = mine ? Visibility.Visible : Visibility.Collapsed;
            _wash.Visibility = album ? Visibility.Visible : Visibility.Collapsed; _cover.Visibility = album ? Visibility.Visible : Visibility.Collapsed;
            // Whole cover: the full square in the middle, feathered into a blurred fill · Fill screen: zoomed to cover everything (crops top and bottom)
            // Stretch: the entire cover pulled wide to fill the whole screen · Whole cover: full square in the middle · Fill screen: zoomed, crops top and bottom
            bool whole = _cfg.CoverFit == "Whole cover", stretch = _cfg.CoverFit == "Stretch" || _cfg.CoverFit == "Balanced";   // Balanced = pre-cropped a little, then fitted to the screen
            _cover.Stretch = stretch ? Stretch.Fill : whole ? Stretch.Uniform : Stretch.UniformToFill; _cover.OpacityMask = whole ? _coverMask : null; _fitSeen = _cfg.CoverFit;
            if (mode == "Album still") { _zoom.ScaleX = _zoom.ScaleY = whole ? .97 : stretch ? 1.01 : 1.0; _pan.X = _pan.Y = 0; _tilt.Angle = 0; }
            _aurora.Visibility = aur ? Visibility.Visible : Visibility.Collapsed; _aurora.Still = mode == "Gradient still";
            _custom.Visibility = mode == "Custom image" || mine ? Visibility.Visible : Visibility.Collapsed;
            _video.Visibility = mode == "Custom video" ? Visibility.Visible : Visibility.Collapsed;
            _custom.Source = null; _video.Stop(); _video.Source = null;
            try
            {
                if (mine)
                {   // the user's real Windows wallpaper
                    var wp = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
                    if (!System.IO.File.Exists(wp)) wp = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", "") as string ?? "";
                    if (System.IO.File.Exists(wp))
                    {
                        var bi = new BitmapImage(); bi.BeginInit(); bi.StreamSource = new System.IO.MemoryStream(System.IO.File.ReadAllBytes(wp)); bi.DecodePixelWidth = 2560; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze();
                        _custom.Source = bi;
                    }
                    else { _wash.Visibility = Visibility.Visible; }
                }
                if (mode == "Custom image" && System.IO.File.Exists(path))
                { var bi = new BitmapImage(); bi.BeginInit(); bi.UriSource = new Uri(path); bi.DecodePixelWidth = 2560; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze(); _custom.Source = bi; }
                if (mode == "Custom video" && System.IO.File.Exists(path)) { _video.Source = new Uri(path); if (IsVisible) _video.Play(); }
            }
            catch { }
        }

        static async Task<BitmapSource> Download(string url, int width)
        {
            try
            {
                return await Task.Run(async () =>   // download AND decode off the UI thread
                {
                    var bytes = await Http.GetByteArrayAsync(url);
                    var bi = new BitmapImage(); bi.BeginInit(); bi.StreamSource = new System.IO.MemoryStream(bytes); bi.DecodePixelWidth = width; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze();
                    return (BitmapSource)bi;
                });
            }
            catch { return null; }
        }

        /// A liquid-glass card (cover + title + artist) rendered once to a texture for the 3D wall:
        /// frosted by a blurred copy of its own cover, a sheen across the top, and a bright rim that fades around the edge.
        static ImageSource Card(ImageSource art, string title, string sub)
        {
            const double w = 300, h = 396, r = 34;
            var root = new Grid { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), r, r) };
            if (art is BitmapSource bs && bs.PixelWidth > 0)
            {   // frosted tint without a blur effect: a 12-pixel copy of the cover stretched smooth (effects here are drawn on the CPU and froze the app)
                var tiny = new TransformedBitmap(bs, new ScaleTransform(12.0 / bs.PixelWidth, 12.0 / bs.PixelHeight));
                var wash = new Image { Source = tiny, Stretch = Stretch.Fill, Opacity = .16 };
                RenderOptions.SetBitmapScalingMode(wash, BitmapScalingMode.Linear);
                root.Children.Add(wash);
            }
            root.Children.Add(new Border { Background = Look.Fill() });
            // sheen: a soft band of light across the top, like light on curved glass
            root.Children.Add(new Border { Height = h * .42, VerticalAlignment = VerticalAlignment.Top,
                Background = new LinearGradientBrush(Color.FromArgb(38, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90) });
            var sp = new StackPanel { Margin = new Thickness(14) };
            sp.Children.Add(new Border { Width = w - 28, Height = w - 28, CornerRadius = new CornerRadius(22), Background = art != null ? new ImageBrush(art) { Stretch = Stretch.UniformToFill } : W(30),
                BorderBrush = W(60), BorderThickness = new Thickness(1) });
            var t = Txt(21, FontWeights.SemiBold); t.Text = title; t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(4, 14, 4, 0);
            var s = Txt(15, FontWeights.Normal, 215); s.Text = sub; s.TextAlignment = TextAlignment.Center; s.Margin = new Thickness(4, 2, 4, 0);
            sp.Children.Add(t); sp.Children.Add(s); root.Children.Add(sp);
            // rim: bright at top-left and bottom-right, nearly gone in between
            root.Children.Add(new Border { CornerRadius = new CornerRadius(r), BorderThickness = new Thickness(2.2), BorderBrush = Look.Rim() });
            root.Children.Add(new Border { CornerRadius = new CornerRadius(r - 3), Margin = new Thickness(3), BorderThickness = new Thickness(1), BorderBrush = W(26) });
            // a visual's own Clip is ignored when it is the thing being rendered, so render a wrapper instead
            var outer = new Grid { Width = w, Height = h }; outer.Children.Add(root);
            outer.Measure(new Size(w, h)); outer.Arrange(new Rect(0, 0, w, h)); outer.UpdateLayout();
            var rtb = new RenderTargetBitmap((int)(w * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32);
            rtb.Render(outer); rtb.Freeze(); return rtb;
        }

        static bool Same(string a, string b) => a.Length > 0 && b.Length > 0 && (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase));

        /// Current album in the middle, the artist's other albums fanned out on both sides.
        async Task BuildCards(List<Album> albums)
        {
            var cur = albums.FirstOrDefault(a => Same(a.Name, _m.AlbumTitle)) ?? new Album(_m.AlbumTitle.Length > 0 ? _m.AlbumTitle : _m.Title, _m.Artist, null, "");
            var others = albums.Where(a => a != cur).Take(8).ToList();
            var ordered = new List<Album>(); int mid = others.Count / 2;
            ordered.AddRange(others.Take(mid)); ordered.Add(cur); ordered.AddRange(others.Skip(mid));
            var arts = await Task.WhenAll(ordered.Select(a => string.IsNullOrEmpty(a.ArtUrl) ? Task.FromResult<BitmapSource>(null) : Download(a.ArtUrl, 300)));
            var imgs = new List<ImageSource>();
            for (int i = 0; i < ordered.Count; i++) imgs.Add(Card(arts[i] ?? (ordered[i] == cur ? _m.Art : null), ordered[i].Name, ordered[i].Artist));
            if (_usingSongs) return;
            _albums = ordered; _cards = ordered.Select(o => new CardItem(o.Name, o.Artist, o == cur ? "current" : null, o)).ToList();
            _flow.SetCovers(imgs, mid); BuildDots(ordered.Count); RevealCards();
        }

        void PaintDots()
        {
            int f = (int)Math.Round(_flow.Target);
            for (int i = 0; i < _dots.Children.Count; i++) ((Ellipse)_dots.Children[i]).Fill = W(i == f ? (byte)255 : (byte)70);
        }

        List<string> _queueUris = new(); DateTime _jumpAt;
        /// Plays a song from the up-next list right away. A second click while the first is still landing is ignored.
        async Task Jump(string uri)
        {
            if (string.IsNullOrEmpty(uri) || (DateTime.UtcNow - _jumpAt).TotalMilliseconds < 900) return;
            _jumpAt = DateTime.UtcNow;
            int at = _queueUris.IndexOf(uri);
            var after = at >= 0 ? _queueUris.Skip(at + 1).ToList() : new List<string>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string err = null; try { err = await _sp.JumpTo(uri, after); } catch (Exception ex) { err = ex.Message; }
            Log($"jump to song {at + 1} in the queue: {(err ?? "ok")} in {sw.ElapsedMilliseconds} ms");
        }

        async void FlowClicked(int i)
        {
            if (i < 0 || i >= _cards.Count) return;
            var c = _cards[i];
            bool centre = (int)Math.Round(_flow.Target) == i;
            Log($"click card #{i} of {_cards.Count}: '{c.Title}' centre={centre} target={_flow.Target:0.##} uri={(c.Uri == "current" ? "current" : c.Uri == null ? "-" : "song")} ahead={c.Ahead}");
            if (!centre) { _flow.Target = i; PaintDots(); }
            try
            {
                if (c.Uri == "current") { if (centre) _m.PlayPause(); }
                else if (!SpotifyOn) { if (centre && !_m.IsAppleMusic) OpenSettings?.Invoke(); }
                else if (c.Uri != null) await Jump(c.Uri);                                 // an upcoming song: jump straight to it
                else if (centre && c.Album != null) await _sp.PlayAlbum(c.Album.Name, c.Album.Artist);
            }
            catch { }
        }

        /// Up-next list + song cards. Current song in the middle, what's coming fanned out around it.
        async void LoadList()
        {
            var key = _songKey;
            List<SpItem> items = null;
            try
            {
                if (SpotifyOn)
                {
                    // Spotify's queue lags a song change by a moment: asked too early it is empty, or still the OLD queue
                    // (which starts with the song that is now playing and makes every row off by one). Wait, check, re-ask.
                    bool Stale(List<SpItem> q) => q.Count == 0 || string.Equals(q[0].Name, _m.Title, StringComparison.OrdinalIgnoreCase);
                    await Task.Delay(450); if (key != _songKey) return;
                    items = await _sp.Queue();
                    for (int attempt = 0; attempt < 2 && Stale(items); attempt++) { await Task.Delay(1100); if (key != _songKey) return; items = await _sp.Queue(); }
                    if (items.Count > 0 && Stale(items) && items.Count > 1 && !string.Equals(items[1].Name, _m.Title, StringComparison.OrdinalIgnoreCase)) Log("queue still starts with the current song after retries (a real repeat, or Spotify is slow)");
                }
            }
            catch { }
            if (key != _songKey) return;
            Log($"queue: {(items == null ? "not connected" : items.Count + " songs")}");
            _listHead.Text = _m.IsAppleMusic ? "Now Playing" : "Continue Playing";
            _listSub.Text = items != null ? "Up next on Spotify" : _m.IsAppleMusic ? "Playing from Apple Music" : "Connect Spotify in Settings to see what's next";
            _rows.Clear(); _rowActions.Clear(); _listOffset = 0;
            _rows.Add(ListRow(_m.Title, _m.Artist, _m.Art, null, true));
            if (items == null || items.Count == 0) { ShowRows(true); _usingSongs = false; _artistKey = ""; Refresh(); return; }
            _queueUris = items.Select(x => x.Uri).ToList();
            var seen = new HashSet<string>(); var q = items.Where(x => seen.Add(x.Uri)).Take(10).ToList();
            int Ahead(SpItem it) => items.IndexOf(it) + 1;   // real position in Spotify's queue (duplicates were filtered out of what we show)
            var arts = await Task.WhenAll(q.Select(x => string.IsNullOrEmpty(x.Art) ? Task.FromResult<BitmapSource>(null) : Download(x.Art, 300)));
            if (key != _songKey) return;
            for (int n = 0; n < q.Count; n++)
            {
                var item = q[n];
                int ahead = Ahead(item);
                Func<Task> go = () => Jump(item.Uri);
                _rowActions.Add((item.Name, go));
                _rows.Add(ListRow(item.Name, item.Sub, arts[n], () => { _ = go(); }, false));
            }
            ShowRows(true);
            // cards: [.. later songs wrap to the left] [current] [next songs to the right ..]
            var swCards = System.Diagnostics.Stopwatch.StartNew();
            int right = Math.Min(q.Count, Math.Max(2, (q.Count + 1) / 2));
            var cards = new List<CardItem>(); var imgs = new List<ImageSource>();
            for (int n = q.Count - 1; n >= right; n--) { cards.Add(new CardItem(q[n].Name, q[n].Sub, q[n].Uri, null, Ahead(q[n]))); imgs.Add(Card(arts[n], q[n].Name, q[n].Sub)); }
            int mid = cards.Count;
            cards.Add(new CardItem(_m.Title, _m.Artist, "current", null)); imgs.Add(Card(_m.Art, _m.Title, _m.Artist));
            for (int n = 0; n < right; n++) { cards.Add(new CardItem(q[n].Name, q[n].Sub, q[n].Uri, null, Ahead(q[n]))); imgs.Add(Card(arts[n], q[n].Name, q[n].Sub)); }
            _usingSongs = true; _cards = cards; _flow.SetCovers(imgs, mid); BuildDots(cards.Count); RevealCards();
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "perf.log"), $"{DateTime.Now:T} built {cards.Count} cards in {swCards.ElapsedMilliseconds} ms" + Environment.NewLine); } catch { }
        }

        static void Log(string s) { try { System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "perf.log"), $"{DateTime.Now:T} {s}" + Environment.NewLine); } catch { } }

        /// Scrolls the Continue Playing list to a row (used when capturing the feature film).
        public void ScrollListTo(int n) { _listOffset = Math.Clamp(n, 0, Math.Max(0, _rows.Count - 3)); ShowRows(); }
        readonly BlurEffect _listBlur = new() { Radius = 0, KernelType = KernelType.Gaussian };
        /// animate = a new song: rows glide in one after another while the list comes into focus. Plain scrolling stays instant.
        void ShowRows(bool animate = false)
        {
            _list.Children.Clear();
            int k = 0;
            for (int n = _listOffset; n < _rows.Count && n < _listOffset + 9; n++, k++)
            {
                var row = _rows[n]; _list.Children.Add(row);
                if (!animate) { row.BeginAnimation(OpacityProperty, null); row.Opacity = 1; row.RenderTransform = null; continue; }
                var slide = new TranslateTransform(-26, 10); row.RenderTransform = slide; row.Opacity = 0;
                var delay = TimeSpan.FromMilliseconds(60 + k * 55); var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
                row.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { BeginTime = delay });
                slide.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(-26, 0, TimeSpan.FromMilliseconds(520)) { BeginTime = delay, EasingFunction = ease });
                slide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(520)) { BeginTime = delay, EasingFunction = ease });
            }
            if (!animate) return;
            _list.Effect = _listBlur;
            var focus = new System.Windows.Media.Animation.DoubleAnimation(9, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
            focus.Completed += (_, __) => _list.Effect = null;   // no effect left running once it is sharp
            _listBlur.BeginAnimation(BlurEffect.RadiusProperty, focus);
        }

        /// New cards fade and settle in rather than snapping.
        void RevealCards()
        {
            var move = new TranslateTransform(0, 16); _flow.RenderTransform = move;
            _flow.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(.15, 1, TimeSpan.FromMilliseconds(480)));
            move.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(560)) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
        }

        void BuildDots(int count)
        {
            _dots.Children.Clear();
            for (int i = 0; i < count; i++) _dots.Children.Add(new Ellipse { Width = 7, Height = 7, Margin = new Thickness(4, 0, 4, 0), Fill = W(70) });
            PaintDots();
        }

        Border ListRow(string title, string sub, ImageSource art, Action click, bool active)
        {
            var g = new Grid { Height = active ? 62 : 50 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(active ? 60 : 50) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            double a = active ? 44 : 34;
            g.Children.Add(new Border { Width = a, Height = a, CornerRadius = new CornerRadius(8), Background = art != null ? new ImageBrush(art) { Stretch = Stretch.UniformToFill } : W(24) });
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(sp, 1);
            var t = Txt(active ? 16 : 14, FontWeights.SemiBold, active ? (byte)255 : (byte)215); t.Text = title;
            if (active) t.Foreground = new SolidColorBrush(Color.FromRgb((byte)(_a.R / 2 + 127), (byte)(_a.G / 2 + 110), (byte)(_a.B / 2 + 90)));
            var s = Txt(12, FontWeights.Normal, 150); s.Text = sub;
            sp.Children.Add(t); sp.Children.Add(s); g.Children.Add(sp);
            var row = active ? GlassBox(16) : Fx.Spotlight(new Border { CornerRadius = new CornerRadius(12), Background = Brushes.Transparent });
            row.Child = g; row.Margin = new Thickness(0, 0, 0, active ? 10 : 2); row.Padding = new Thickness(2, 0, 8, 0);
            if (click != null) { row.Cursor = Cursors.Hand; row.MouseLeftButtonUp += (_, e) => { click(); e.Handled = true; }; }
            return row;
        }

        async void LoadState()
        {
            if (!SpotifyOn) return;
            try { _state = await _sp.State(); } catch { _state = null; }
            ShowState();
        }
        void ShowState()
        {
            bool liked = _state?.Liked == true; _likeGlyph.Text = liked ? "" : ""; _likeGlyph.Foreground = liked ? new SolidColorBrush(_a) : Brushes.White;
            var rep = _state?.Repeat ?? "off"; _repeatGlyph.Text = rep == "track" ? "" : ""; _repeatGlyph.Opacity = rep == "off" ? .5 : 1;
        }
        async void ToggleLike()
        {
            if (!SpotifyOn || _state?.TrackId == null) { OpenSettings?.Invoke(); return; }
            bool like = !_state.Liked; if (await _sp.SetLiked(_state.TrackId, like) == null) { _state = _state with { Liked = like }; ShowState(); }
        }
        async void CycleRepeat()
        {
            if (!SpotifyOn) { OpenSettings?.Invoke(); return; }
            var next = (_state?.Repeat ?? "off") switch { "off" => "context", "context" => "track", _ => "off" };
            if (await _sp.SetRepeat(next) == null) { _state = (_state ?? new SpotifyApi.PlayerState(null, false, "off", false)) with { Repeat = next }; ShowState(); }
        }

        /// Runs exactly what a click runs and reports whether the desktop view survived each step.
        public async Task<string> SelfTest()
        {
            var sb = new System.Text.StringBuilder();
            [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
            void Check(string step)
            {
                if (!Desktop.IsRightAboveDesktop(_hwnd)) { System.Threading.Thread.Sleep(10); SinkToBottom(); sb.AppendLine("NOTE  the view was briefly out of its layer and was put back (the guard does this within a quarter second)"); }
                bool ok = IsVisible && Desktop.IsRightAboveDesktop(_hwnd);
                sb.AppendLine($"{(ok ? "PASS" : "FAIL")}  {step,-44} visible={IsVisible} aboveDesktop={Desktop.IsRightAboveDesktop(_hwnd)} lumoraInFront={GetForegroundWindow() == new WindowInteropHelper(Application.Current.MainWindow).Handle} song='{_m.Title}' playing={_m.Playing} cards={_cards.Count}");
            }
            Check("start");
            int mid = (int)Math.Round(_flow.Target);
            SinkToBottom(); FlowClicked(mid); await Task.Delay(2500); Check("click centre card (pause)");
            SinkToBottom(); FlowClicked(mid); await Task.Delay(2500); Check("click centre card (play again)");
            if (_cards.Count > mid + 1) { SinkToBottom(); FlowClicked(mid + 1); await Task.Delay(700); SinkToBottom(); FlowClicked(mid + 1); await Task.Delay(6000); Check("click next song card (plays it)"); }
            for (int i = 0; i < 5; i++) SinkToBottom(); Check("5 more clicks on empty space");
            _flow.Target = Math.Max(0, mid - 1); await Task.Delay(1500); Check("scroll the cards");
            // ---- Continue Playing list ----
            await Task.Delay(1500);
            sb.AppendLine($"INFO  list: {_rows.Count} rows ({_rowActions.Count} upcoming songs), first shown = {_list.Children.Count}");
            void Verdict(bool ok, string what) => sb.AppendLine($"{(ok ? "PASS" : "FAIL")}  {what}");
            Verdict(_rows.Count >= 2, "list has the current song plus upcoming songs");
            int before = _list.Children.Count; _listOffset = Math.Min(2, Math.Max(0, _rows.Count - 3)); ShowRows();
            Verdict(_list.Children.Count > 0 && (_rows.Count < 4 || _list.Children[0] == _rows[_listOffset]), $"scrolling the list moves it (offset {_listOffset}, {_list.Children.Count} rows shown)");
            _listOffset = 0; ShowRows();
            if (_rowActions.Count >= 2)
            {
                var want = _rowActions[1].title; int queued = _rowActions.Count;
                await _rowActions[1].click(); await Task.Delay(6500);
                Verdict(string.Equals(_m.Title, want, StringComparison.OrdinalIgnoreCase), $"clicking the 2nd upcoming row plays it (wanted '{want}', now playing '{_m.Title}')");
                Verdict(_rowActions.Count >= Math.Min(queued, 3), $"the list is still full afterwards ({_rowActions.Count} upcoming songs)");
                Verdict(_rows.Count > 0 && _list.Children.Count > 0 && ((Border)_list.Children[0]).Opacity > 0 , "rows finished animating in");
                Check("after clicking a list row");
            }
            return sb.ToString();
        }

        // ---------- per frame ----------
        /// Edge light drawn on the desktop itself (behind your apps) while in desktop mode.
        void EdgeLight(double energy)
        {
            bool on = _cfg.EdgeLight && (_m.Playing || energy > .01);
            Color b = _cfg.UseAlbumColors ? _m.ColorB : (Color)ColorConverter.ConvertFromString(_cfg.CustomColorB);
            double t = _cfg.Thickness * (0.55 + energy * 1.6) * 3, op = Math.Clamp(_cfg.Glow * (0.3 + energy * 0.9), 0, 1);
            for (int i = 0; i < 4; i++)
            {
                _edges[i].Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (!on) continue;
                var c = i % 2 == 0 ? _a : b;
                _edgeStops[i][0].Color = Color.FromArgb((byte)(255 * op), c.R, c.G, c.B); _edgeStops[i][1].Color = Color.FromArgb((byte)(100 * op), c.R, c.G, c.B); _edgeStops[i][2].Color = Color.FromArgb(0, c.R, c.G, c.B);
                if (i < 2) _edges[i].Height = t; else _edges[i].Width = t;
            }
        }

        public void Tick(double dt, double pulse, bool low, double energy = 0)
        {
            if (!IsVisible) return;
            // Guard: if anything knocks the view out of its layer (it used to vanish under the desktop on song changes), put it straight back.
            _guard += dt;
            if (_guard > .25)
            {
                _guard = 0;
                if (_hwnd != IntPtr.Zero && !Desktop.IsRightAboveDesktop(_hwnd))
                {
                    if (_guardLogs++ < 30) Log("displaced: under us was " + Desktop.DescribeBelow(_hwnd));
                    SinkToBottom();
                }
            }
            EdgeLight(energy);
            var now = DateTime.Now;
            if (now.Second != _lastSec)
            {
                _lastSec = now.Second;
                var tm = now.ToString("h:mm"); if (_time.Text != tm) { _time.Text = tm; _date.Text = now.ToString("ddd MMM d"); }
            }
            if (_flow.Tick(dt, pulse)) PaintDots();
            var d = _m.Duration; var p = _m.Position; if (d.TotalSeconds > 0 && p > d) p = d;
            _prog.Width = d.TotalSeconds > 0 ? Math.Max(0, _progBg.ActualWidth * p.TotalSeconds / d.TotalSeconds) : 0;
            if (low || !_m.Playing || (++_frame & 1) == 1) return;   // backdrop motion at half rate: big full-screen redraws are the GPU cost
            dt *= 2; _t += dt;
            if (_mode == "Album motion")
            {   // slow cinematic drift: zoom in and out, glide, a hint of rotation, a tiny push on each beat
                bool fit = _cfg.CoverFit == "Whole cover";
                if (_cfg.CoverFit == "Stretch" || _cfg.CoverFit == "Balanced")
                {   // already exactly screen-sized: a slow breath outward only, so the edges never pull in and show a gap
                    _zoom.ScaleX = _zoom.ScaleY = 1.03 + Math.Sin(_t * .11) * .025 + pulse * .004;
                    _pan.X = Math.Sin(_t * .07) * ActualWidth * .008; _pan.Y = Math.Cos(_t * .05) * ActualHeight * .008; _tilt.Angle = 0;
                }
                else
                if (fit)
                {   // whole cover: stays a touch smaller than the screen, so no part of the image is ever cut off while it breathes
                    _zoom.ScaleX = _zoom.ScaleY = .955 + Math.Sin(_t * .11) * .02 + pulse * .004;
                    _pan.X = Math.Sin(_t * .07) * ActualWidth * .01; _pan.Y = Math.Cos(_t * .05) * ActualHeight * .008; _tilt.Angle = Math.Sin(_t * .04) * .5;
                }
                else
                {
                    _zoom.ScaleX = _zoom.ScaleY = 1.04 + Math.Sin(_t * .11) * .03 + pulse * .005;
                    _pan.X = Math.Sin(_t * .07) * ActualWidth * .012; _pan.Y = Math.Cos(_t * .05) * ActualHeight * .015; _tilt.Angle = Math.Sin(_t * .04) * 1.0;
                }
            }
            else if (_mode == "Aurora") _aurora.Tick(dt, pulse);
        }
    }
}

