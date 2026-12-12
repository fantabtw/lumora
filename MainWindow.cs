using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Glowbeat
{
    /// The full Lumora app window: album cover flow, now playing, search and synced lyrics on glass.
    public partial class MainWindow : Window
    {
        readonly MediaService _m; readonly Settings _cfg; public SpotifyApi Spotify;
        readonly TextBlock _toast = T(13, FontWeights.SemiBold);
        readonly Border _toastBox = new() { Visibility = Visibility.Collapsed };
        readonly AuroraBackground _bg = new();
        readonly CoverFlow3D _flow = new() { ToolTip = "Click the centre cover to play · scroll or click to browse · right-click for songs" };
        List<Album> _albums = new(), _cachedAlbums;
        readonly TextBlock _title = T(30, FontWeights.Bold), _artist = T(17, FontWeights.Normal, 190), _albumName = T(13, FontWeights.Normal, 140);
        readonly TextBlock _tNow = T(12, FontWeights.Normal, 160), _tEnd = T(12, FontWeights.Normal, 160), _src = T(11, FontWeights.SemiBold, 220);
        readonly Border _track = new() { Height = 5, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), Cursor = Cursors.Hand };
        readonly Border _fill = new() { Height = 5, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left };
        Button _play, _shuffle, _repeat, _like;
        SpotifyApi.PlayerState _state;
        public event Action SettingsChanged, ConnectRequested;
        readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal };
        readonly StackPanel _listPanel = new();
        readonly ScrollViewer _listScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Visibility = Visibility.Collapsed };
        readonly StackPanel _offsetBox = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _offsetLbl = T(11, FontWeights.SemiBold, 170);
        string _tab = "Lyrics"; Album _songsAlbum; (string ctx, string title, List<SpItem> items)? _songsList;
        ColumnDefinition _rightCol, _gapCol; Border _rightPanel;
        public TimeSpan LyricOffset => TimeSpan.FromMilliseconds(_cfg.LyricOffsetMs + (_cfg.SongLyricOffsets.TryGetValue(_songKey, out var o) ? o : 0));
        readonly StackPanel _lyrics = new();
        readonly TranslateTransform _lyrMove = new();
        readonly Canvas _lyrHost = new() { ClipToBounds = true };
        List<LyricLine> _lines = new(); int _active = -1;
        public List<LyricLine> Lines => _lines; string _songKey = "", _artistKey = "";
        readonly TextBox _search = new();
        readonly Border _results = new() { Visibility = Visibility.Collapsed };
        readonly StackPanel _resultList = new();
        Button _plBtn; bool _searchTyped;
        readonly VolumeBar _vol = new(110);
        readonly DispatcherTimer _searchDelay = new() { Interval = TimeSpan.FromMilliseconds(350) };
        Color _a = Color.FromRgb(255, 79, 216), _b = Color.FromRgb(79, 195, 255);

        static TextBlock T(double size, FontWeight w, byte alpha = 255) => new()
        {
            FontSize = size, FontWeight = w, Foreground = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)),
            TextTrimming = TextTrimming.CharacterEllipsis, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI")
        };
        static SolidColorBrush W(byte a) => new(Color.FromArgb(a, 255, 255, 255));
        // every panel gets its look from Look (style + tint chosen in Settings), and restyles live when that changes
        static Border Glass(double radius) => Fx.Spotlight(Look.Panel(new Border { CornerRadius = new CornerRadius(radius) }), .7);

        public MainWindow(MediaService m, Settings cfg)
        {
            _m = m; _cfg = cfg;
            Title = "Lumora"; Width = 1180; Height = 740; MinWidth = 900; MinHeight = 600;
            WindowStyle = WindowStyle.None; Background = new SolidColorBrush(Color.FromRgb(8, 8, 12)); ResizeMode = ResizeMode.CanResize;
            Native.ChromeLess(this, 6);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var shell = new Border { Background = new SolidColorBrush(Color.FromRgb(8, 8, 12)) };
            var layers = new Grid(); shell.Child = layers;
            layers.Children.Add(_bg);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
            root.RowDefinitions.Add(new RowDefinition());
            layers.Children.Add(root);

            // ---------- top bar ----------
            var top = new Grid { Margin = new Thickness(22, 12, 14, 0), Background = Brushes.Transparent };
            top.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) ToggleMax(); else DragMove(); };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(420) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var logoImg = new BitmapImage(new Uri("pack://application:,,,/icon.png"));
            ((Window)this).Icon = logoImg;
            var dot = new Image { Width = 26, Height = 26, Margin = new Thickness(0, 0, 10, 0), Source = logoImg };
            RenderOptions.SetBitmapScalingMode(dot, BitmapScalingMode.HighQuality);
            brand.Children.Add(dot); var bt = T(17, FontWeights.SemiBold); bt.Text = "Lumora"; brand.Children.Add(bt);
            var srcPill = Glass(12); srcPill.Padding = new Thickness(10, 4, 10, 4); srcPill.Margin = new Thickness(14, 0, 0, 0); srcPill.Child = _src;
            // (source badge removed: Lumora only follows Spotify, so the label was noise)
            top.Children.Add(brand);

            var sb = Glass(18); sb.Height = 38; Grid.SetColumn(sb, 1);
            var sg = new Grid(); sb.Child = sg;
            var ico = T(14, FontWeights.Normal, 150); ico.Text = ""; ico.FontFamily = new FontFamily("Segoe MDL2 Assets");
            ico.VerticalAlignment = VerticalAlignment.Center; ico.Margin = new Thickness(14, 0, 0, 0); sg.Children.Add(ico);
            _search.Background = Brushes.Transparent; _search.BorderThickness = new Thickness(0); _search.Foreground = Brushes.White; _search.CaretBrush = Brushes.White;
            _search.FontSize = 14; _search.VerticalContentAlignment = VerticalAlignment.Center; _search.Margin = new Thickness(38, 0, 14, 0);
            var ph = T(14, FontWeights.Normal, 110); ph.Text = "Search songs and artists"; ph.IsHitTestVisible = false; ph.VerticalAlignment = VerticalAlignment.Center; ph.Margin = new Thickness(40, 0, 0, 0);
            sg.Children.Add(ph); sg.Children.Add(_search);
            _search.TextChanged += (_, __) => { ph.Visibility = _search.Text.Length > 0 ? Visibility.Hidden : Visibility.Visible; _searchDelay.Stop(); _searchDelay.Start(); };
            _search.KeyDown += (_, e) => { if (e.Key == Key.Escape) { CloseDrop(); Keyboard.ClearFocus(); } };
            _search.PreviewMouseLeftButtonUp += (_, __) => { if (_search.Text.Trim().Length < 2 && _results.Visibility != Visibility.Visible) ShowHome(); };
            ph.Text = "Search songs, artists and playlists";
            // a click anywhere else closes the drop-down
            PreviewMouseDown += (_, __) => { if (_results.Visibility == Visibility.Visible && !_results.IsMouseOver && !sb.IsMouseOver && _plBtn?.IsMouseOver != true) { _results.Visibility = Visibility.Collapsed; _drop = ""; } };
            _searchDelay.Tick += async (_, __) => { _searchDelay.Stop(); await RunSearch(); };
            top.Children.Add(sb);

            var winBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(winBtns, 2);
            _plBtn = Icon("\uE8FD", 14, () => { if (LibraryOpen) CloseLibrary(); else ShowLibrary(); }, 40); _plBtn.ToolTip = "Your Spotify playlists"; winBtns.Children.Add(_plBtn);
            winBtns.Children.Add(Icon("", 14, ToggleSettings, 40));
            winBtns.Children.Add(Icon("", 11, () => WindowState = WindowState.Minimized, 40));
            winBtns.Children.Add(Icon("", 11, ToggleMax, 40));
            winBtns.Children.Add(Icon("", 11, Hide, 40));
            top.Children.Add(winBtns);
            root.Children.Add(top);

            // ---------- body ----------
            var body = new Grid { Margin = new Thickness(22, 8, 22, 22) };
            Grid.SetRow(body, 1);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.65, GridUnitType.Star) });
            body.ColumnDefinitions.Add(_gapCol = new ColumnDefinition { Width = new GridLength(18) });
            body.ColumnDefinitions.Add(_rightCol = new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(body);

            var left = new Grid();
            left.RowDefinitions.Add(new RowDefinition());
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.Children.Add(left);
            _flow.Clicked += FlowClicked;
            _flow.RightClicked += i => { if (i < _albums.Count) { _flow.Target = i; ShowAlbumSongs(_albums[i]); } };
            left.Children.Add(_flow);

            var np = Glass(24); np.Padding = new Thickness(26, 20, 26, 16); Grid.SetRow(np, 1);
            var nps = new StackPanel(); np.Child = nps;
            nps.Children.Add(_title); nps.Children.Add(_artist); _albumName.Margin = new Thickness(0, 2, 0, 14); nps.Children.Add(_albumName);
            var bar = new Grid(); bar.Children.Add(_track); bar.Children.Add(_fill); nps.Children.Add(bar);
            _track.MouseLeftButtonDown += (_, e) => { if (_m.Duration.TotalSeconds > 0) _m.Seek(TimeSpan.FromSeconds(_m.Duration.TotalSeconds * e.GetPosition(_track).X / _track.ActualWidth)); };
            var times = new Grid { Margin = new Thickness(0, 6, 0, 4) }; _tEnd.HorizontalAlignment = HorizontalAlignment.Right;
            times.Children.Add(_tNow); times.Children.Add(_tEnd); nps.Children.Add(times);
            var ctr = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            _shuffle = Icon("", 15, ToggleShuffle, 46); ctr.Children.Add(_shuffle);
            ctr.Children.Add(Icon("", 18, () => _m.Prev(), 56));
            _play = Icon("", 22, () => _m.PlayPause(), 64, true); ctr.Children.Add(_play);
            ctr.Children.Add(Icon("", 18, () => _m.Next(), 56));
            _repeat = Icon("", 15, CycleRepeat, 46); ctr.Children.Add(_repeat);
            _like = Icon("", 16, ToggleLike, 46); ctr.Children.Add(_like);
            _shuffle.Opacity = _repeat.Opacity = .45;
            // controls stay centred; the volume bar sits at the right end of the same row, like Spotify
            var ctrRow = new Grid(); ctrRow.Children.Add(ctr);
            _vol.HorizontalAlignment = HorizontalAlignment.Right; _vol.Margin = new Thickness(0, 0, 4, 0); ctrRow.Children.Add(_vol);
            _vol.Changed = async v => { if (Spotify?.Connected != true) { Toast("Connect Spotify in Settings to change the volume"); return; } var e = await Spotify.SetVolume(v); if (e != null) Toast(e); };
            nps.Children.Add(ctrRow);
            left.Children.Add(np);

            var lyr = Glass(24); Grid.SetColumn(lyr, 2); lyr.Padding = new Thickness(22, 18, 22, 22); _rightPanel = lyr;
            var lg = new Grid(); lyr.Child = lg;
            lg.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); lg.RowDefinitions.Add(new RowDefinition());
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            foreach (var tname in new[] { "Lyrics", "Queue", "Playlists", "Songs" }) _tabs.Children.Add(Chip(tname, () => SelectTab(tname)));
            head.Children.Add(_tabs);
            _offsetBox.Children.Add(SmallBtn("−", () => NudgeLyrics(-250)));
            _offsetLbl.Margin = new Thickness(6, 0, 6, 0); _offsetLbl.VerticalAlignment = VerticalAlignment.Center; _offsetBox.Children.Add(_offsetLbl);
            _offsetBox.Children.Add(SmallBtn("+", () => NudgeLyrics(250)));
            _offsetBox.ToolTip = "Lyrics timing for this song (right-click to reset)";
            _offsetBox.MouseRightButtonUp += (_, __) => { _cfg.SongLyricOffsets.Remove(_songKey); _cfg.Save(); UpdateOffsetLabel(); };
            head.Children.Add(_offsetBox);
            lg.Children.Add(head);
            Grid.SetRow(_lyrHost, 1); lg.Children.Add(_lyrHost);
            _listScroll.Content = _listPanel; Grid.SetRow(_listScroll, 1); lg.Children.Add(_listScroll);
            _lyrics.RenderTransform = _lyrMove; _lyrHost.Children.Add(_lyrics);
            _lyrHost.SizeChanged += (_, __) => _lyrics.Width = _lyrHost.ActualWidth;
            _lyrHost.OpacityMask = new LinearGradientBrush(new GradientStopCollection {
                new(Colors.Transparent, 0), new(Colors.Black, .14), new(Colors.Black, .82), new(Colors.Transparent, 1) }, 90);
            body.Children.Add(lyr);

            // search results overlay
            _results.Background = new SolidColorBrush(Color.FromArgb(225, 14, 14, 20)); _results.CornerRadius = new CornerRadius(20);
            _results.BorderBrush = W(30); _results.BorderThickness = new Thickness(1); _results.Width = 460; _results.MaxHeight = 520;
            _results.VerticalAlignment = VerticalAlignment.Top; _results.Margin = new Thickness(0, 58, 0, 0); _results.Padding = new Thickness(8);
            _results.Effect = new DropShadowEffect { BlurRadius = 30, Opacity = .6, ShadowDepth = 4 };
            _results.Child = new ScrollViewer { Content = _resultList, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
            Grid.SetRowSpan(_results, 2); root.Children.Add(_results);
            _toastBox.Background = new SolidColorBrush(Color.FromArgb(230, 24, 24, 32)); _toastBox.CornerRadius = new CornerRadius(14);
            _toastBox.Padding = new Thickness(16, 9, 16, 9); _toastBox.Child = _toast; _toastBox.HorizontalAlignment = HorizontalAlignment.Center;
            _toastBox.VerticalAlignment = VerticalAlignment.Bottom; _toastBox.Margin = new Thickness(0, 0, 0, 30); _toastBox.IsHitTestVisible = false;
            Grid.SetRowSpan(_toastBox, 2); root.Children.Add(_toastBox);

            BuildSettings(root);
            BuildLibrary(root);
            BuildWelcome(root);
            Content = shell;
            _m.Changed += () => Dispatcher.BeginInvoke(Refresh);
            ApplyLayout(); SelectTab("Lyrics"); UpdateOffsetLabel();
            Refresh();
        }

        void ToggleMax() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        Button Icon(string glyph, double size, Action click, double w, bool round = false)
        {
            var b = new Button { Content = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = size, Foreground = Brushes.White,
                Width = w, Height = round ? w : 40, Cursor = Cursors.Hand, Focusable = false, Margin = new Thickness(6, 0, 6, 0) };
            var tpl = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(round ? w / 2 : 10));
            bd.SetValue(Border.BackgroundProperty, round ? W(235) : Brushes.Transparent);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp); tpl.VisualTree = bd; b.Template = tpl;
            if (round) b.Foreground = new SolidColorBrush(Color.FromRgb(10, 10, 14));
            Fx.Glow(b);
            b.Click += (_, __) => click();
            return b;
        }

        static string Fmt(TimeSpan t) => $"{(int)t.TotalMinutes}:{t.Seconds:00}";

        async void Refresh()
        {
            _title.Text = _m.Title.Length > 0 ? _m.Title : "Nothing playing";
            _artist.Text = _m.Title.Length > 0 ? _m.Artist : "Press play in Spotify or Apple Music";
            _albumName.Text = _m.AlbumTitle;
            var s = _m.Source.ToLowerInvariant();
            _src.Text = s.Contains("spotify") ? "● SPOTIFY" : s.Contains("apple") ? "● APPLE MUSIC" : s.Contains("chrome") || s.Contains("edge") || s.Contains("firefox") || s.Contains("opera") ? "● BROWSER" : s.Length > 0 ? "● " + s.Split('!')[0].Split('.')[0].ToUpperInvariant() : "● IDLE";
            _bg.SetArt(_m.ArtBlur); RefreshLibraryLook();
            _play.Content = _m.Playing ? "" : "";
            if (_cfg.UseAlbumColors) { _a = _m.ColorA; _b = _m.ColorB; }
            else { _a = (Color)ColorConverter.ConvertFromString(_cfg.CustomColorA); _b = (Color)ColorConverter.ConvertFromString(_cfg.CustomColorB); }
            _fill.Background = new LinearGradientBrush(_a, _b, 0); _flow.SetGlow(_a); Fx.Accent = _a;
            if (Look.Album != _a) { Look.Album = _a; if (Look.Tint == "Album") Look.Apply(); } _bg.SetColors(_a, _b); _vol.SetColor(VolumeBar.Pick(_cfg.VolumeColor, _cfg.VolumeCustomColor, _a));

            var key = _m.Title + "|" + _m.Artist;
            if (key != _songKey && _m.Title.Length > 0)
            {
                _songKey = key; UpdateOffsetLabel(); RefreshState();
                if (_tab == "Queue") SelectTab("Queue");
                _lines = new(); _active = -1; ShowLyrics(null);
                List<LyricLine> got = null; try { got = await OnlineData.Lyrics(_m.Title, _m.Artist, _m.Duration.TotalSeconds); } catch (Exception ex) { OnlineData.Net("lyrics", ex); }
                if (key == _songKey) { _lines = got; ShowLyrics(got); }
            }
            var ak = _m.Artist + "|" + _m.AlbumTitle;
            if (ak != _artistKey && _m.Artist.Length > 0)
            {
                bool sameArtist = _artistKey.StartsWith(_m.Artist + "|");
                _artistKey = ak;
                if (!sameArtist || _cachedAlbums == null) _cachedAlbums = await OnlineData.ArtistAlbums(_m.Artist);
                if (_artistKey == ak) BuildFlow(_cachedAlbums);
            }
        }

        // ---------- cover flow ----------
        static bool SameAlbum(string a, string b) => a.Length > 0 && b.Length > 0 &&
            (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase));

        /// Current album sits in the middle; the artist's other albums stand angled off to its left (newest nearest).
        async void BuildFlow(List<Album> albums)
        {
            var want = _artistKey;
            var cur = albums.FirstOrDefault(a => SameAlbum(a.Name, _m.AlbumTitle)) ?? new Album(_m.AlbumTitle, _m.Artist, null, "");
            var others = albums.Where(a => a != cur).Take(10).ToList();
            others.Reverse();
            var list = others; list.Add(cur);
            var fallback = _m.Art;
            var pics = await Task.WhenAll(list.Select(al => OnlineData.Picture(al.ArtUrl, 360)));
            if (want != _artistKey) return;   // the song changed while the covers were downloading
            _albums = list;
            var imgs = new List<ImageSource>();
            for (int i = 0; i < list.Count; i++) imgs.Add(pics[i] ?? (list[i] == cur ? fallback : null));
            _flow.SetCovers(imgs, _albums.Count - 1);
            _flow.SetGlow(_a);
        }

        void SelectCurrentAlbum()
        {
            var i = _albums.FindIndex(a => SameAlbum(a.Name, _m.AlbumTitle));
            if (i >= 0) _flow.Target = i;
        }

        void FlowClicked(int i)
        {
            if (i < 0 || i >= _albums.Count) return;
            if ((int)Math.Round(_flow.Target) == i) PlayAlbum(_albums[i]); else _flow.Target = i;
        }

        // ---------- lyrics ----------
        void ShowLyrics(List<LyricLine> lines)
        {
            _lyrics.Children.Clear(); _lyrMove.Y = 0;
            if (lines == null || lines.Count == 0)
            {
                var t = T(18, FontWeights.SemiBold, 130); t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
                t.Text = lines == null ? "Finding lyrics…" : "No synced lyrics for this song";
                t.Margin = new Thickness(0, 120, 0, 0); _lyrics.Children.Add(t); return;
            }
            foreach (var l in lines)
            {
                var t = T(24 * _cfg.PanelLyricScale, FontWeights.Bold, 90); t.Text = l.Text; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None;
                t.Margin = new Thickness(0, 9, 0, 9); t.Cursor = Cursors.Hand; var at = l.At;
                t.MouseLeftButtonUp += (_, __) => _m.Seek(at);
                _lyrics.Children.Add(t);
            }
        }

        // ---------- search ----------
        async Task RunSearch()
        {
            var q = _search.Text.Trim();
            if (q.Length < 2) { if (_drop == "search" || _drop == "") { _results.Visibility = Visibility.Collapsed; _drop = ""; if (_search.IsKeyboardFocused && _searchTyped) ShowHome(); } _searchTyped = false; return; }
            _searchTyped = true;
            if (Spotify?.Connected == true) { await RunSpotifySearch(q); return; }
            var tracks = await OnlineData.Search(q);
            if (q != _search.Text.Trim()) return;
            _resultList.Children.Clear();
            foreach (var t in tracks)
            {
                var row = new Grid { Height = 56, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) }); row.ColumnDefinitions.Add(new ColumnDefinition());
                var art = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(8), Background = Uri.IsWellFormedUriString(t.ArtUrl, UriKind.Absolute) ? OnlineData.WebBrush(t.ArtUrl, 96) : W(20) };
                row.Children.Add(art);
                var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(txt, 1);
                var n = T(14, FontWeights.SemiBold); n.Text = t.Name; var ar = T(12, FontWeights.Normal, 150); ar.Text = $"{t.Artist}  ·  {t.Album}";
                txt.Children.Add(n); txt.Children.Add(ar); row.Children.Add(txt);
                var bg = new Border { CornerRadius = new CornerRadius(12), Child = row };
                bg.MouseEnter += (_, __) => bg.Background = W(18); bg.MouseLeave += (_, __) => bg.Background = Brushes.Transparent;
                bg.MouseLeftButtonUp += (_, __) => { PlayTrack(t); _results.Visibility = Visibility.Collapsed; _search.Text = ""; };
                _resultList.Children.Add(bg);
            }
            _results.Visibility = tracks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        async void PlayAlbum(Album al)
        {
            if (Spotify?.Connected != true) { Toast("Connect Spotify from the tray menu to play from here"); return; }
            Toast($"Playing {al.Name}…");
            var err = await Spotify.PlayAlbum(al.Name, al.Artist); if (err != null) Toast(err);
        }

        async void PlayTrack(Track t)
        {
            if (Spotify?.Connected != true) { Toast("Connect Spotify from the tray menu to play from here"); return; }
            Toast($"Playing {t.Name}…");
            var err = await Spotify.PlayTrack(t.Name, t.Artist); if (err != null) Toast(err);
        }

        DispatcherTimer _toastTimer;
        public void Toast(string msg)
        {
            _toast.Text = msg; _toastBox.Visibility = Visibility.Visible;
            _toastTimer?.Stop();
            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _toastTimer.Tick += (_, __) => { _toastBox.Visibility = Visibility.Collapsed; _toastTimer.Stop(); };
            _toastTimer.Start();
        }

        static void OpenInSpotify(string q)
        {
            try { Process.Start(new ProcessStartInfo("spotify:search:" + Uri.EscapeDataString(q)) { UseShellExecute = true }); }
            catch { Process.Start(new ProcessStartInfo("https://open.spotify.com/search/" + Uri.EscapeDataString(q)) { UseShellExecute = true }); }
        }

        // ---------- per frame ----------
        public void Tick(double dt, double pulse)
        {
            if (!IsVisible || WindowState == WindowState.Minimized) return;
            if (_cfg.ShowCoverFlow) _flow.Tick(dt, pulse);
            _bg.Still = _cfg.OptimizedMode; if (_m.Playing) _bg.Tick(dt, pulse);

            var d = _m.Duration; var p = _m.Position; if (d.TotalSeconds > 0 && p > d) p = d;
            _fill.Width = d.TotalSeconds > 0 ? _track.ActualWidth * p.TotalSeconds / d.TotalSeconds : 0;
            var tn = Fmt(p); if (_tNow.Text != tn) _tNow.Text = tn; var te = d.TotalSeconds > 0 ? Fmt(d) : ""; if (_tEnd.Text != te) _tEnd.Text = te;

            if (_lines.Count > 0 && _lyrics.Children.Count == _lines.Count)
            {
                int act = -1; var lp = p + TimeSpan.FromMilliseconds(250) + LyricOffset;
                for (int i = 0; i < _lines.Count; i++) if (_lines[i].At <= lp) act = i; else break;
                if (act != _active)
                {
                    for (int i = 0; i < _lyrics.Children.Count; i++)
                    {
                        var t = (TextBlock)_lyrics.Children[i];
                        bool on = i == act;
                        t.Foreground = W(on ? (byte)255 : i < act ? (byte)70 : (byte)95);
                        // depth of field: the sung line is sharp and glowing, lines further away go softly out of focus
                        int dist = act < 0 ? 0 : Math.Abs(i - act);
                        t.Effect = on ? new DropShadowEffect { Color = _a, BlurRadius = 22, ShadowDepth = 0, Opacity = .9 } : dist >= 2 && dist < 9 ? new BlurEffect { Radius = Math.Min(4.5, (dist - 1) * 1.1), KernelType = KernelType.Gaussian } : null;
                        t.CacheMode = t.Effect != null ? new BitmapCache() : null;
                    }
                    _active = act;
                }
                if (_active >= 0)
                {
                    var el = (FrameworkElement)_lyrics.Children[_active];
                    double y = el.TranslatePoint(new Point(0, 0), _lyrics).Y;
                    double target = _lyrHost.ActualHeight * .36 - y;
                    _lyrMove.Y += (target - _lyrMove.Y) * Math.Min(1, dt * 7);
                }
            }
        }
    }
}
