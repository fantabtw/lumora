using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Glowbeat
{
    /// First-run welcome + in-app Spotify login (also reachable later from Settings / tray).
    public partial class MainWindow
    {
        readonly Border _welcome = new() { Visibility = Visibility.Collapsed };
        readonly StackPanel _wp = new() { MaxWidth = 620, VerticalAlignment = VerticalAlignment.Center };
        bool _loginOnly;

        void BuildWelcome(Grid root)
        {
            _welcome.Background = new SolidColorBrush(Color.FromRgb(8, 8, 12));
            Grid.SetRowSpan(_welcome, 2);
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _wp, Padding = new Thickness(28, 70, 28, 40) };
            var g = new Grid(); var aur = new AuroraBackground(); aur.SetColors(Color.FromRgb(255, 79, 216), Color.FromRgb(79, 195, 255));
            g.Children.Add(aur); g.Children.Add(sv);
            // keep the window draggable / closable while this page is up
            var bar = new Grid { Height = 56, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.Transparent };
            bar.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) ToggleMax(); else DragMove(); };
            var x = Icon("", 11, Hide, 40); x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new Thickness(0, 0, 14, 0);
            bar.Children.Add(x); g.Children.Add(bar);
            _welcome.Child = g;
            root.Children.Add(_welcome);
            if (!_cfg.Onboarded) ShowWelcome(1);
        }

        TextBlock Big(string t, double size, byte alpha = 255)
        {
            var b = T(size, size > 20 ? FontWeights.Bold : FontWeights.Normal, alpha); b.Text = t; b.TextWrapping = TextWrapping.Wrap; b.TextTrimming = TextTrimming.None;
            b.TextAlignment = TextAlignment.Center; b.HorizontalAlignment = HorizontalAlignment.Center; return b;
        }
        Border Primary(string text, Action click)
        {
            var c = Chip(text, click, true); Mark(c, true, _a);
            c.Padding = new Thickness(26, 10, 26, 11); c.CornerRadius = new CornerRadius(22); ((TextBlock)c.Child).FontSize = 15;
            c.Background = new LinearGradientBrush(Color.FromRgb(255, 79, 216), Color.FromRgb(120, 120, 255), 0);
            c.HorizontalAlignment = HorizontalAlignment.Center; c.Margin = new Thickness(6); return c;
        }
        Border Secondary(string text, Action click)
        {
            var c = Chip(text, click, true); c.Padding = new Thickness(20, 9, 20, 10); c.CornerRadius = new CornerRadius(20);
            c.HorizontalAlignment = HorizontalAlignment.Center; c.Margin = new Thickness(6); return c;
        }
        StackPanel Row(params UIElement[] els) { var r = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 22, 0, 0) }; foreach (var e in els) r.Children.Add(e); return r; }
        Border Dots(int page)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 1; i <= 3; i++) sp.Children.Add(new Border { Width = i == page ? 22 : 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(3), Background = i == page ? Brushes.White : W(60) });
            return new Border { Child = sp, Margin = new Thickness(0, 0, 0, 26) };
        }

        public void ShowWelcomePage(int page) { _loginOnly = false; ShowWelcome(page); }
        public void HideWelcome() => _welcome.Visibility = Visibility.Collapsed;
        public void OpenSpotifyLogin() { _loginOnly = true; ShowWelcome(2); }

        void FinishWelcome() { _cfg.Onboarded = true; Changed(); _welcome.Visibility = Visibility.Collapsed; _loginOnly = false; if (_settings.Visibility == Visibility.Visible) Fill(); }

        void ShowWelcome(int page)
        {
            _welcome.Visibility = Visibility.Visible; _wp.Children.Clear();
            if (!_loginOnly) _wp.Children.Add(Dots(page));
            if (page == 1)
            {
                var logo = new Image { Width = 104, Height = 104, Margin = new Thickness(0, 0, 0, 26), HorizontalAlignment = HorizontalAlignment.Center,
                    Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/icon.png")),
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(255, 79, 216), BlurRadius = 60, ShadowDepth = 0, Opacity = .6 } };
                _wp.Children.Add(logo);
                _wp.Children.Add(Big("Welcome to Lumora", 40));
                var sub = Big("Your Spotify, on your desktop. Synced lyrics, living wallpapers, a 3D album wall and a glass player — all following the song you're playing.", 16, 170);
                sub.Margin = new Thickness(0, 12, 0, 0); _wp.Children.Add(sub);
                var startRow = Row(Primary("Get started", () => ShowWelcome(2)));
                _wp.Children.Add(startRow);
                // first-launch animation: the logo springs in and pulses, then the words rise one by one
                var sc = new ScaleTransform(.2, .2); logo.RenderTransformOrigin = new Point(.5, .5); logo.RenderTransform = sc; logo.Opacity = 0;
                var spring = new System.Windows.Media.Animation.DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(1100)) { EasingFunction = new System.Windows.Media.Animation.ElasticEase { Oscillations = 2, Springiness = 6 } };
                sc.BeginAnimation(ScaleTransform.ScaleXProperty, spring); sc.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
                logo.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500)));
                if (logo.Effect is System.Windows.Media.Effects.DropShadowEffect glow)
                    glow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.BlurRadiusProperty, new System.Windows.Media.Animation.DoubleAnimation(40, 110, TimeSpan.FromSeconds(1.6))
                    { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(900), EasingFunction = new System.Windows.Media.Animation.SineEase() });
                int n = 0;
                foreach (FrameworkElement el in new FrameworkElement[] { (FrameworkElement)_wp.Children[_wp.Children.Count - 3], sub, startRow })
                {
                    var tt = new TranslateTransform(0, 34); el.RenderTransform = tt; el.Opacity = 0;
                    var delay = TimeSpan.FromMilliseconds(650 + n++ * 220);
                    el.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)) { BeginTime = delay });
                    tt.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(34, 0, TimeSpan.FromMilliseconds(700)) { BeginTime = delay, EasingFunction = new System.Windows.Media.Animation.CubicEase() });
                }
            }
            else if (page == 2)
            {
                bool connected = Spotify?.Connected == true;
                _wp.Children.Add(Big(connected ? "Spotify is connected" : "Connect Spotify", 34));
                var sub = Big(connected ? "You can play albums and songs from Lumora, like songs, shuffle, repeat, and see your queue and playlists."
                    : "Just press play in Spotify and Lumora follows along. No login needed for lyrics, the wallpaper or the controls. Log in once to also play songs from here, like them, and see what's up next.", 15, 170);
                sub.Margin = new Thickness(0, 10, 0, 18); _wp.Children.Add(sub);
                if ((!connected || Spotify.NeedsReconnect) && SpotifyApi.BuiltInClientId.Length == 0) BuildLoginCard();
                else if (!connected || Spotify.NeedsReconnect)
                {
                    // one click: opens Spotify's own login page in the browser, then comes straight back
                    var status = T(13, FontWeights.SemiBold, 200); status.TextAlignment = TextAlignment.Center; status.TextWrapping = TextWrapping.Wrap; status.TextTrimming = TextTrimming.None; status.Margin = new Thickness(0, 10, 0, 0);
                    bool busy = false;
                    var go = Primary("Log in with Spotify", async () =>
                    {
                        if (busy) return; busy = true;
                        status.Text = "Spotify's login page opened in your browser. Click Agree there, then come back…";
                        bool ok = false; try { ok = await Spotify.Login(SpotifyApi.BuiltInClientId); } catch { }
                        busy = false;
                        if (ok) { Toast("Spotify connected"); RefreshState(); ShowWelcome(2); }
                        else status.Text = "Login didn't finish. Try again, or use “Advanced” below.";
                    });
                    _wp.Children.Add(Row(go)); _wp.Children.Add(status);
                    var adv = T(12, FontWeights.Normal, 130); adv.Text = "Advanced: use my own Spotify developer app"; adv.HorizontalAlignment = HorizontalAlignment.Center; adv.Margin = new Thickness(0, 16, 0, 0); adv.Cursor = Cursors.Hand;
                    adv.MouseLeftButtonUp += (_, __) => { adv.Visibility = Visibility.Collapsed; int at = _wp.Children.IndexOf(adv); BuildLoginCard(); var card = _wp.Children[_wp.Children.Count - 1]; _wp.Children.Remove(card); _wp.Children.Insert(at, card); };
                    _wp.Children.Add(adv);
                }
                var next = _loginOnly ? Secondary(connected ? "Done" : "Not now", () => { _welcome.Visibility = Visibility.Collapsed; _loginOnly = false; if (_settings.Visibility == Visibility.Visible) Fill(); })
                                      : Secondary(connected ? "Continue" : "Skip for now", () => ShowWelcome(3));
                _wp.Children.Add(Row(next));
            }
            else
            {
                _wp.Children.Add(Big("Pick your setup", 34));
                var sub = Big("Turn on what you like. You can change everything later in Settings.", 15, 170); sub.Margin = new Thickness(0, 10, 0, 18); _wp.Children.Add(sub);
                var holder = new StackPanel();
                _wp.Children.Add(holder);
                SettingsInto(holder, () =>
                {
                    Toggle("Desktop mode", "Lumora takes over your desktop: clock, up-next list, song cards and a player bar. Off = just the app window.", () => _cfg.DesktopMode, v => _cfg.DesktopMode = v);
                    Toggle("Desktop lyrics", "Lyrics rise onto your desktop as the song plays.", () => _cfg.DesktopLyrics, v => _cfg.DesktopLyrics = v);
                    Toggle("Live wallpaper", "Your wallpaper changes with the music.", () => _cfg.LiveWallpaper, v => _cfg.LiveWallpaper = v);
                    Choice("Background", new[] { "My wallpaper", "Album motion", "Aurora", "Custom image", "Custom video" }, () => _cfg.WallpaperMode, v => PickWallpaper(v), "Use your own picture or a looping video, your Windows wallpaper, or let the album art set the mood.");
                    Toggle("Glass player", "A small now-playing card on the desktop.", () => _cfg.Player, v => _cfg.Player = v);
                    Toggle("Edge light", "Light around the screen edges, moving with the beat.", () => _cfg.EdgeLight, v => _cfg.EdgeLight = v);
                    if (GetAutostart != null) Toggle("Start with Windows", null, () => GetAutostart(), v => SetAutostart(v));
                });
                _wp.Children.Add(Row(Primary("Start listening", FinishWelcome)));
            }
        }

        /// Temporarily point the settings builders (Toggle/Choice/Card) at another panel.
        void SettingsInto(StackPanel target, Action build)
        {
            var real = _spTarget; _spTarget = target;
            try { build(); } finally { _spTarget = real; }
        }

        void BuildLoginCard()
        {
            var card = Glass(20); card.Padding = new Thickness(24, 20, 24, 22); card.Background = new SolidColorBrush(Color.FromArgb(150, 16, 16, 24));
            var sp = new StackPanel(); card.Child = sp;
            TextBlock Step(string n, string text)
            {
                var t = T(14, FontWeights.SemiBold, 230); t.Text = n + "   " + text; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.Margin = new Thickness(0, 10, 0, 6); return t;
            }
            sp.Children.Add(Step("1", "Create a free Spotify app (one time). Name it anything, tick “Web API”."));
            var open = Secondary("Open Spotify Developer Dashboard ↗", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://developer.spotify.com/dashboard/create") { UseShellExecute = true }));
            open.HorizontalAlignment = HorizontalAlignment.Left; open.Margin = new Thickness(0, 2, 0, 4); sp.Children.Add(open);

            sp.Children.Add(Step("2", "Paste this as the app's Redirect URI and click Add:"));
            var uriRow = new Grid();
            uriRow.ColumnDefinitions.Add(new ColumnDefinition()); uriRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var uriBox = new Border { Background = W(14), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 8, 12, 8) };
            var uriTxt = T(14, FontWeights.SemiBold); uriTxt.Text = SpotifyApi.Redirect; uriTxt.FontFamily = new FontFamily("Consolas"); uriBox.Child = uriTxt;
            uriRow.Children.Add(uriBox);
            var copy = Secondary("Copy", () => { try { Clipboard.SetText(SpotifyApi.Redirect); Toast("Copied"); } catch { } }); copy.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(copy, 1); uriRow.Children.Add(copy); sp.Children.Add(uriRow);

            sp.Children.Add(Step("3", "Save, open the app's Settings, copy its Client ID and paste it here:"));
            var idBox = new TextBox { Text = _cfg.SpotifyClientId ?? "", FontSize = 15, Foreground = Brushes.White, CaretBrush = Brushes.White, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), FontFamily = new FontFamily("Consolas"), VerticalContentAlignment = VerticalAlignment.Center };
            var idWrap = new Border { Background = W(14), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7, 10, 7), BorderBrush = W(40), BorderThickness = new Thickness(1), Child = idBox };
            sp.Children.Add(idWrap);
            var status = T(13, FontWeights.SemiBold, 200); status.Margin = new Thickness(0, 12, 0, 0); status.TextWrapping = TextWrapping.Wrap; status.TextTrimming = TextTrimming.None;
            Border go = null;
            go = Primary("Log in with Spotify", async () =>
            {
                var id = idBox.Text.Trim();
                if (id.Length < 20) { status.Text = "That doesn't look like a Client ID (it's a long string of letters and numbers)."; return; }
                status.Text = "Finish logging in in your browser, then come back here…";
                bool ok = false; try { ok = await Spotify.Login(id); } catch (Exception ex) { status.Text = "Login failed: " + ex.Message; return; }
                if (ok) { Toast("Spotify connected"); RefreshState(); ShowWelcome(2); }
                else status.Text = "Login didn't finish. Check the Redirect URI matches exactly, then try again.";
            });
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 16, 0, 0);
            sp.Children.Add(go); sp.Children.Add(status);
            _wp.Children.Add(card);
        }
    }
}
