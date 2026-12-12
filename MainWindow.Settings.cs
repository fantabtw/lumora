using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WF = System.Windows.Forms;

namespace Glowbeat
{
    /// Settings page: every feature can be switched on/off here. Changes apply instantly and are saved.
    public partial class MainWindow
    {
        readonly Border _settings = new() { Visibility = Visibility.Collapsed };
        readonly StackPanel _sp = new() { Margin = new Thickness(0, 0, 0, 30) };
        StackPanel _spTarget;
        StackPanel Target => _spTarget ?? _sp;
        public static Func<bool> GetAutostart; public static Action<bool> SetAutostart;

        // Modern layout: categories down the left, one category at a time on the right as grouped rows.
        readonly StackPanel _nav = new();
        readonly List<(Border row, StackPanel section)> _allRows = new();
        readonly Dictionary<string, StackPanel> _sections = new(); readonly Dictionary<string, Border> _navItems = new();
        StackPanel _rowsHost; string _page = "General"; TextBox _settingsBox; ScrollViewer _settingsScroll;
        static readonly Dictionary<string, string> NavIcons = new()
        {
            ["General"] = "\uE713", ["Music app"] = "\uE8D6", ["Spotify"] = "\uE93C", ["Discord"] = "\uE8F2", ["Look"] = "\uE790", ["Features"] = "\uE71D",
            ["Desktop mode"] = "\uE7F4", ["Lyrics"] = "\uE8BD", ["Library"] = "\uE8FD", ["Wallpaper"] = "\uE91B", ["Edge light"] = "\uE706", ["Playback"] = "\uE768", ["Performance"] = "\uE9D9", ["System"] = "\uE7F8"
        };

        void BuildSettings(Grid root)
        {
            _settings.Background = new SolidColorBrush(Color.FromRgb(9, 9, 13));
            Grid.SetRow(_settings, 1);
            var g = new Grid { MaxWidth = 1180 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(264) }); g.ColumnDefinitions.Add(new ColumnDefinition());

            // sidebar
            var side = new DockPanel { Margin = new Thickness(22, 14, 10, 22), LastChildFill = true };
            var head = T(28, FontWeights.Bold); head.Text = "Settings"; head.Margin = new Thickness(10, 4, 0, 14); DockPanel.SetDock(head, Dock.Top); side.Children.Add(head);
            var box = new Border { Height = 40, CornerRadius = new CornerRadius(12), Background = W(14), BorderBrush = W(22), BorderThickness = new Thickness(1), Margin = new Thickness(4, 0, 4, 14) };
            var bg = new Grid(); box.Child = bg;
            var mag = T(13, FontWeights.Normal, 150); mag.Text = "\uE721"; mag.FontFamily = new FontFamily("Segoe MDL2 Assets"); mag.VerticalAlignment = VerticalAlignment.Center; mag.Margin = new Thickness(13, 0, 0, 0); bg.Children.Add(mag);
            var hint = T(14, FontWeights.Normal, 110); hint.Text = "Search settings"; hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new Thickness(38, 0, 0, 0); bg.Children.Add(hint);
            _settingsBox = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White, FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(36, 0, 12, 0) };
            bg.Children.Add(_settingsBox);
            _settingsBox.TextChanged += (_, __) => { _settingsQuery = _settingsBox.Text; hint.Visibility = _settingsBox.Text.Length > 0 ? Visibility.Hidden : Visibility.Visible; FilterSettings(); };
            _settingsBox.KeyDown += (_, e) => { if (e.Key == Key.Escape) _settingsBox.Text = ""; };
            DockPanel.SetDock(box, Dock.Top); side.Children.Add(box);
            var close = NavItem("\uE72B", "Back to Lumora", ToggleSettings); close.Margin = new Thickness(0, 10, 0, 0); DockPanel.SetDock(close, Dock.Bottom); side.Children.Add(close);
            side.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _nav });
            g.Children.Add(side);

            // content
            _settingsScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _sp, Padding = new Thickness(18, 14, 30, 0) };
            _sp.MaxWidth = 820; _sp.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(_settingsScroll, 1); g.Children.Add(_settingsScroll);
            _settings.Child = g;
            root.Children.Add(_settings);
        }

        Border NavItem(string glyph, string text, Action click)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = T(15, FontWeights.Normal, 215); ic.Text = glyph; ic.FontFamily = new FontFamily("Segoe MDL2 Assets"); ic.Width = 30; ic.VerticalAlignment = VerticalAlignment.Center;
            var tx = T(15, FontWeights.SemiBold, 215); tx.Text = text; tx.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic); sp.Children.Add(tx);
            var b = new Border { Child = sp, CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 8, 12, 8), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            b.MouseEnter += (_, __) => { if (b.Tag as string != "on") b.Background = W(10); };
            b.MouseLeave += (_, __) => { if (b.Tag as string != "on") b.Background = Brushes.Transparent; };
            b.MouseLeftButtonUp += (_, __) => click();
            return b;
        }

        void ShowPage(string name)
        {
            _page = name; if (_settingsBox != null && _settingsBox.Text.Length > 0) { _settingsBox.Text = ""; return; }   // clearing the search re-filters, which shows the page
            FilterSettings(); _settingsScroll?.ScrollToTop();
        }

        /// Self-test hook: (settings shown, settings in total) for a search query.
        public (int shown, int total) SettingsSearch(string query)
        {
            if (_settings.Visibility != Visibility.Visible) ToggleSettings(); else Fill();
            _settingsBox.Text = query; _settingsQuery = query; FilterSettings();
            int shown = 0; foreach (var (row, sec) in _allRows) if (row.Visibility == Visibility.Visible && (query.Length > 0 || true)) { if (query.Length > 0 ? sec.Visibility == Visibility.Visible : true) shown++; }
            if (query.Length == 0) shown = _allRows.Count;
            return (shown, _allRows.Count);
        }
        public void CloseSettings() { _settingsQuery = ""; if (_settingsBox != null) _settingsBox.Text = ""; if (_settings.Visibility == Visibility.Visible) ToggleSettings(); }
        /// For the Discord status: what the person is doing in this window right now ("" when it isn't in front).
        public string Doing()
        {
            if (!IsVisible || WindowState == WindowState.Minimized || !IsActive) return "";
            if (_welcome.Visibility == Visibility.Visible) return "Setting up Lumora";
            if (_settings.Visibility == Visibility.Visible) return "Browsing settings";
            if (_search.Text.Trim().Length > 0) return "Searching for songs";
            if (LibraryOpen || (_results.Visibility == Visibility.Visible && (_drop == "playlists" || _drop == "list"))) return "Browsing playlists";
            return _tab switch { "Queue" => "Browsing the queue", "Playlists" => "Browsing playlists", "Songs" => "Browsing songs", _ => "Browsing Lumora" };
        }
        public void OpenSettings() { if (_settings.Visibility != Visibility.Visible) ToggleSettings(); }
        void ToggleSettings()
        {
            bool show = _settings.Visibility != Visibility.Visible;
            if (show) { Fill(); CloseLibrary(); }
            _settings.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _results.Visibility = Visibility.Collapsed; _drop = "";
        }

        void Changed() { _cfg.Save(); SettingsChanged?.Invoke(); ApplyLayout(); }

        /// Starts a category: a nav entry on the left and, on the right, a title over one glass group that its rows go into.
        void Section(string title, string sub = null)
        {
            var sec = new StackPanel { Tag = title, Margin = new Thickness(0, 0, 0, 26) };
            var t = T(26, FontWeights.Bold); t.Text = title; t.Margin = new Thickness(6, 4, 0, sub == null ? 14 : 4); sec.Children.Add(t);
            if (sub != null) { var d = T(14, FontWeights.Normal, 150); d.Text = sub; d.Margin = new Thickness(6, 0, 0, 14); d.TextWrapping = TextWrapping.Wrap; d.TextTrimming = TextTrimming.None; sec.Children.Add(d); }
            var group = new Border { CornerRadius = new CornerRadius(18), Background = new SolidColorBrush(Color.FromArgb(150, 22, 23, 31)), BorderBrush = W(20), BorderThickness = new Thickness(1) };
            _rowsHost = new StackPanel(); group.Child = _rowsHost; sec.Children.Add(group);
            _sp.Children.Add(sec); _sections[title] = sec;
            var name = title; var item = NavItem(NavIcons.TryGetValue(title, out var gl) ? gl : "\uE713", title, () => ShowPage(name));
            _navItems[title] = item; _nav.Children.Add(item);
        }

        /// One row inside the current group (a hairline separates it from the row above). On the welcome page it is a stand-alone card instead.
        Border Card(UIElement content)
        {
            if (_spTarget != null)
            {
                var solo = Glass(16); solo.Padding = new Thickness(18, 12, 18, 12); solo.Margin = new Thickness(0, 0, 0, 8); solo.Child = content;
                _spTarget.Children.Add(solo); return solo;
            }
            var row = new Border { Padding = new Thickness(20, 15, 20, 15), Background = Brushes.Transparent, Child = content,
                BorderBrush = W(14), BorderThickness = new Thickness(0, _rowsHost.Children.Count == 0 ? 0 : 1, 0, 0) };
            row.MouseEnter += (_, __) => row.Background = W(7); row.MouseLeave += (_, __) => row.Background = Brushes.Transparent;
            _rowsHost.Children.Add(row); _allRows.Add((row, (StackPanel)((Border)_rowsHost.Parent).Parent));
            return row;
        }

        StackPanel Labels(string label, string help)
        {
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var l = T(15.5, FontWeights.SemiBold); l.Text = label; txt.Children.Add(l);
            if (!string.IsNullOrEmpty(help)) { var h = T(13, FontWeights.Normal, 140); h.Text = help; h.TextWrapping = TextWrapping.Wrap; h.TextTrimming = TextTrimming.None; h.Margin = new Thickness(0, 2, 0, 0); txt.Children.Add(h); }
            return txt;
        }

        void Toggle(string label, string help, Func<bool> get, Action<bool> set)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Labels(label, help));
            var knob = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 3, 0),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Opacity = .35 } };
            var pill = new Border { Width = 50, Height = 28, CornerRadius = new CornerRadius(14), Child = knob, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
            Grid.SetColumn(pill, 1); g.Children.Add(pill);
            void Show() { bool on = get(); pill.Background = on ? new LinearGradientBrush(_a, _b, 0) : W(34); knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left; }
            Show();
            var card = Card(g); card.Tag = label + " " + help;
            // only the switch itself toggles: a click anywhere on the row used to flip it, which made it easy to turn things off by accident
            pill.Cursor = Cursors.Hand; pill.Background ??= Brushes.Transparent;
            pill.MouseLeftButtonUp += (_, e) => { set(!get()); Show(); Changed(); e.Handled = true; };
        }

        /// A segmented control: the options sit in one rounded track and the chosen one is a white pill.
        void Choice(string label, string[] options, Func<string> get, Action<string> set, string help = null)
        {
            var sp = new StackPanel();
            var lab = Labels(label, help); lab.Margin = new Thickness(0, 0, 0, 11); sp.Children.Add(lab);
            var wp = new WrapPanel();
            var track = new Border { CornerRadius = new CornerRadius(13), Background = W(10), Padding = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Left, Child = wp };
            sp.Children.Add(track);
            void Paint()
            {
                foreach (Border c in wp.Children)
                {
                    bool on = ((TextBlock)c.Child).Text == get();
                    c.Background = on ? Brushes.White : Brushes.Transparent;
                    ((TextBlock)c.Child).Foreground = on ? new SolidColorBrush(Color.FromRgb(14, 14, 20)) : W(205);
                }
            }
            foreach (var o in options)
            {
                var opt = o; var tb = T(13.5, FontWeights.SemiBold, 205); tb.Text = opt;
                var seg = new Border { Child = tb, CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(1), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                seg.MouseLeftButtonUp += (_, e) => { set(opt); Paint(); Changed(); e.Handled = true; };
                wp.Children.Add(seg);
            }
            Paint(); Card(sp).Tag = label + " " + help + " " + string.Join(" ", options);
        }

        void Button(string label, string help, string button, Action click)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(Labels(label, help));
            var tb = T(13.5, FontWeights.SemiBold); tb.Text = button;
            var b = new Border { Child = tb, CornerRadius = new CornerRadius(11), Padding = new Thickness(16, 8, 16, 9), Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand,
                Background = W(22), BorderBrush = W(34), BorderThickness = new Thickness(1) };
            b.MouseEnter += (_, __) => b.Background = W(40); b.MouseLeave += (_, __) => b.Background = W(22);
            b.MouseLeftButtonUp += (_, e) => { click(); e.Handled = true; };
            Grid.SetColumn(b, 1); g.Children.Add(b);
            Card(g).Tag = label + " " + help + " " + button;
        }

        void Fill()
        {
            _sp.Children.Clear(); _nav.Children.Clear(); _allRows.Clear(); _sections.Clear(); _navItems.Clear();
            if (_settingsBox != null && _settingsBox.Text != _settingsQuery) _settingsBox.Text = _settingsQuery;

            Section("General", "Switch any part of Lumora on or off.");
            // master switch
            Toggle("Turn everything off", "Pauses the desktop view, lyrics, wallpaper, edge light, glass player and Discord status in one go. Your other settings are kept for when you turn it back on.", () => _cfg.AllOff, v => _cfg.AllOff = v);

            Toggle("Desktop mode", "Lumora takes over the desktop: wallpaper, big clock, up-next list, album cards and a player bar. Your apps stay on top.", () => _cfg.DesktopMode, v => _cfg.DesktopMode = v);
            Toggle("Glass player", "Small floating now-playing card (when Desktop mode is off).", () => _cfg.Player, v => _cfg.Player = v);
            Toggle("Desktop lyrics", "Synced lyrics rise onto the desktop line by line.", () => _cfg.DesktopLyrics, v => _cfg.DesktopLyrics = v);
            Toggle("Live wallpaper", "Replace your desktop wallpaper while music plays (styles below).", () => _cfg.LiveWallpaper, v => _cfg.LiveWallpaper = v);
            Toggle("Edge light", "Light around your screen edges, moving with the beat. In Desktop mode it glows on the desktop, behind your apps.", () => _cfg.EdgeLight, v => _cfg.EdgeLight = v);
            Toggle("Beating tray icon", "The icon by the clock shows the cover with a ring that beats along.", () => _cfg.TrayPulse, v => _cfg.TrayPulse = v);
            Toggle("Album cover flow", "The artist's albums at the top of this window.", () => _cfg.ShowCoverFlow, v => _cfg.ShowCoverFlow = v);
            Toggle("Lyrics & queue panel", "The panel on the right of this window.", () => _cfg.ShowLyricsPanel, v => _cfg.ShowLyricsPanel = v);

            // which app to follow
            Section("Music app", "Which player Lumora follows.");
            Choice("Follow", new[] { "Auto", "Spotify", "Apple Music" }, () => _cfg.MusicApp, v => _cfg.MusicApp = v,
                "Auto follows whichever of the two is playing. Apple Music gets the song, cover, backgrounds, lyrics and play / pause / skip; the up-next list, song cards and likes need Spotify.");

            // Spotify
            Section("Spotify", "Log in to unlock the up-next list, song cards, likes and playing from Lumora.");
            string status = Spotify?.Connected != true ? "Not connected. Needed to play covers/search results, like, shuffle, repeat, queue and playlists."
                : Spotify.NeedsReconnect ? "Connected, but reconnect once to allow likes, queue and playlists." : "Connected.";
            Button("Spotify account", status, Spotify?.Connected == true ? (Spotify.NeedsReconnect ? "Reconnect" : "Reconnect") : "Connect", () => ConnectRequested?.Invoke());
            if (Spotify?.Connected == true) Button("Disconnect", "Forget the Spotify login on this PC.", "Disconnect", () => { Spotify.Disconnect(); Fill(); Toast("Spotify disconnected"); });

            // Discord
            Section("Discord", "Share what you're listening to.");
            Toggle("Show what I'm listening to on Discord", "Your Discord profile shows the song and artist while Lumora is open.", () => _cfg.DiscordStatus, v => _cfg.DiscordStatus = v);

            // Look
            Section("Look", "Restyle every panel in Lumora. Changes show straight away; the song cards pick it up on the next song.");
            Choice("Panel style", Look.Styles, () => _cfg.PanelStyle, v => _cfg.PanelStyle = v, "Liquid glass: see-through with a bright rim. Frosted: darker and calmer. Solid: no see-through. Clear: barely there.");
            Choice("Panel tint", Look.Tints, () => _cfg.PanelTint, v =>
            {
                if (v == "Custom")
                {
                    Color cur; try { cur = (Color)ColorConverter.ConvertFromString(_cfg.PanelCustomTint); } catch { cur = Colors.White; }
                    using var d = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(cur.R, cur.G, cur.B) };
                    if (d.ShowDialog() != WF.DialogResult.OK) return;
                    _cfg.PanelCustomTint = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}";
                }
                _cfg.PanelTint = v;
            }, "Colour the glass. Album follows the song that's playing; Custom opens a colour picker.");

            // Desktop mode
            Section("Desktop mode", "Drag empty space to move everything · Ctrl + scroll to resize · double right-click to reset · scroll over the cards or the list to browse.");
            Toggle("Show the clock", null, () => _cfg.DeskClock, v => _cfg.DeskClock = v);
            Toggle("Music video background", "When the song has a music video, loop its official preview clip (silent) behind everything. Other songs show the cover. Needs the Album wallpaper style.", () => _cfg.DeskMusicVideo, v => _cfg.DeskMusicVideo = v);
            Choice("Background brightness", new[] { "Full", "Bright", "Medium", "Dim" }, () => _cfg.BackgroundBrightness, v => _cfg.BackgroundBrightness = v, "How much the background is darkened behind the clock and cards. Full = not at all.");
            Choice("Cover fit", new[] { "Balanced", "Whole cover", "Fill screen", "Stretch" }, () => _cfg.CoverFit, v => _cfg.CoverFit = v, "A square cover can't fill a wide screen untouched. Balanced: fills the screen with a small trim and a slight widening. Whole cover: the full square in the middle, blurred sides. Fill screen: true shape, but the top and bottom are cut off. Stretch: everything visible, pulled wide.");
            Choice("Cover sharpness", new[] { "Sharp", "Soft", "Dreamy" }, () => _cfg.CoverSharpness, v => _cfg.CoverSharpness = v, "How clearly the song's cover shows as the desktop background.");
            Choice("Clock colour", new[] { "Album", "White", "Gold", "Pink", "Sky", "Mint", "Red", "Custom" }, () => _cfg.ClockColor, v =>
            {
                if (v == "Custom")
                {
                    Color cur; try { cur = (Color)ColorConverter.ConvertFromString(_cfg.ClockCustomColor); } catch { cur = Colors.White; }
                    using var d = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(cur.R, cur.G, cur.B) };
                    if (d.ShowDialog() != WF.DialogResult.OK) return;
                    _cfg.ClockCustomColor = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}";
                }
                _cfg.ClockColor = v;
            }, "Album = follows the colours of the song that's playing. Custom = pick any colour.");
            Toggle("Show the Continue Playing list", null, () => _cfg.DeskList, v => _cfg.DeskList = v);
            Choice("Size", new[] { "Small", "Medium", "Large" }, () => _cfg.DeskScale < .9 ? "Small" : _cfg.DeskScale < 1.15 ? "Medium" : "Large", v => _cfg.DeskScale = v switch { "Small" => .75, "Medium" => 1, _ => 1.3 });
            Button("Reset position", "Put the clock, cards and player back in the middle.", "Reset", () => { _cfg.DeskX = _cfg.DeskY = 0; _cfg.DeskScale = 1; Changed(); });

            // Lyrics
            Section("Lyrics", "How the words look on your desktop and in the app.");
            Choice("Desktop lyric style", LyricsWindow.Styles, () => _cfg.LyricStyle, v => _cfg.LyricStyle = v);
            Choice("Desktop lyrics size", new[] { "Tiny", "Small", "Medium", "Large", "Huge" },
                () => _cfg.LyricScale switch { < .55 => "Tiny", < .85 => "Small", < 1.2 => "Medium", < 1.7 => "Large", _ => "Huge" },
                v => _cfg.LyricScale = v switch { "Tiny" => .45, "Small" => .7, "Medium" => 1, "Large" => 1.4, _ => 2 },
                "Or scroll the mouse wheel over the lyrics on your desktop for any size in between.");
            Choice("Lyrics colour", new[] { "White", "Accent", "Gold", "Mint", "Pink", "Sky" }, () => _cfg.LyricColor, v => _cfg.LyricColor = v, "Accent follows the album's colour. Karaoke and Neon styles use their own colours.");
            Choice("Lyrics font", LyricsWindow.Fonts, () => _cfg.LyricFont, v => _cfg.LyricFont = v);
            Toggle("Show the next line", "A dim preview of the upcoming line under the current one.", () => _cfg.LyricShowNext, v => _cfg.LyricShowNext = v);
            Choice("In-app lyrics size", new[] { "Small", "Medium", "Large" },
                () => _cfg.PanelLyricScale < .9 ? "Small" : _cfg.PanelLyricScale < 1.15 ? "Medium" : "Large",
                v => { _cfg.PanelLyricScale = v switch { "Small" => .75, "Medium" => 1, _ => 1.3 }; ShowLyrics(_lines.Count > 0 ? _lines : null); _active = -1; });
            Toggle("Lock desktop lyrics in place", "Off = drag the lyrics anywhere on your desktop (right-click them to reset). On = clicks pass through them.", () => _cfg.LyricsLocked, v => _cfg.LyricsLocked = v);
            Toggle("Album beside lyrics", "Show the cover above the desktop lyrics. Off = words alone.", () => _cfg.ShowAlbumBesideLyrics, v => _cfg.ShowAlbumBesideLyrics = v);
            Choice("Lyrics timing (all songs)", new[] { "-1.0s", "-0.5s", "-0.25s", "0", "+0.25s", "+0.5s", "+1.0s" },
                () => _cfg.LyricOffsetMs == 0 ? "0" : (_cfg.LyricOffsetMs > 0 ? "+" : "") + (_cfg.LyricOffsetMs / 1000.0).ToString("0.0#") + "s",
                v => { _cfg.LyricOffsetMs = v == "0" ? 0 : (int)(double.Parse(v.TrimEnd('s'), System.Globalization.CultureInfo.InvariantCulture) * 1000); _active = -1; UpdateOffsetLabel(); },
                "Lyrics early or late? Shift them here. For one song, use the − / + next to Lyrics.");

            // Wallpaper
            Section("Wallpaper", "Shown behind your desktop icons. Your normal wallpaper comes back when it's off.");
            Choice("Wallpaper style", WallpaperWindow.Modes, () => _cfg.WallpaperMode, v => { if (PickWallpaper(v)) Dispatcher.BeginInvoke(new Action(Fill)); }, "My wallpaper: your own Windows wallpaper · Album motion: slow drifting cover · Album still: static cover · Aurora: animated album colours · Gradient still: static colours · or pick your own image / looping video.");
            if (_cfg.WallpaperMode.StartsWith("Custom") && _cfg.CustomWallpaperPath.Length > 0)
            { var f = T(12, FontWeights.Normal, 130); f.Text = "Using: " + System.IO.Path.GetFileName(_cfg.CustomWallpaperPath); f.Margin = new Thickness(4, -2, 0, 8); _sp.Children.Add(f); }
            Toggle("Keep wallpaper when paused", "Off = your normal wallpaper returns when the music stops.", () => _cfg.WallpaperWhenPaused, v => _cfg.WallpaperWhenPaused = v);

            // Library
            Section("Library", "How your playlists and Liked Songs page looks. Its glass follows Panel style and Panel tint under Look.");
            Choice("Library backdrop", new[] { "Song colours", "Dark" }, () => _cfg.LibraryBackdrop, v => _cfg.LibraryBackdrop = v, "Song colours puts a soft wash of the playing song's cover behind the glass.");
            Choice("Song rows", new[] { "Comfortable", "Compact" }, () => _cfg.LibraryRows, v => _cfg.LibraryRows = v, "Compact fits more songs on screen.");
            Toggle("Show song covers", "The small cover beside each song.", () => _cfg.LibraryCovers, v => _cfg.LibraryCovers = v);
            Toggle("Show song lengths", "The time at the end of each row.", () => _cfg.LibraryDurations, v => _cfg.LibraryDurations = v);

            // Edge light
            Section("Edge light", "A glow around your screen that moves with the beat.");
            Toggle("Edge light", "Turn the glow on or off.", () => _cfg.EdgeLight, v => _cfg.EdgeLight = v);
            Choice("Motion", EdgeGlow.Styles, () => _cfg.LightStyle, v => _cfg.LightStyle = v, "Flow: colours travel around the screen. Breathe: slow in and out. Strobe: flashes on the beat. Calm: barely moves. Still: no movement.");
            Choice("Light colours", EdgeGlow.Palettes, () => _cfg.LightPalette, v => _cfg.LightPalette = v, "App colours follows the song's cover (or your accent colours). Custom uses the three colours below.");
            void PickLight(string name, Func<string> get, Action<string> set) => Button(name, "Used when Light colours is set to Custom. Now: " + get(), "Choose", () =>
            {
                Color cur; try { cur = (Color)ColorConverter.ConvertFromString(get()); } catch { cur = Colors.White; }
                using var d = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(cur.R, cur.G, cur.B) };
                if (d.ShowDialog() != WF.DialogResult.OK) return;
                set($"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}"); _cfg.LightPalette = "Custom"; Changed(); Fill();
            });
            PickLight("Custom colour 1", () => _cfg.LightColorA, v => _cfg.LightColorA = v);
            PickLight("Custom colour 2", () => _cfg.LightColorB, v => _cfg.LightColorB = v);
            PickLight("Custom colour 3", () => _cfg.LightColorC, v => _cfg.LightColorC = v);
            Choice("Speed", EdgeGlow.Speeds, () => _cfg.LightSpeed, v => _cfg.LightSpeed = v, "How fast the colours move.");
            Choice("Reacts to the beat", EdgeGlow.Reactions, () => _cfg.LightReact, v => _cfg.LightReact = v, "Off keeps a steady glow that ignores the music.");
            Choice("Softness", EdgeGlow.Softness, () => _cfg.LightSoft, v => _cfg.LightSoft = v, "Sharp line: a crisp neon border. Dreamy: a wide, hazy glow.");
            Choice("Where the light shows", EdgeGlow.Placements, () => _cfg.LightPlacement, v => _cfg.LightPlacement = v);
            Choice("Thickness", new[] { "Hairline", "Thin", "Medium", "Thick", "Huge" },
                () => _cfg.Thickness switch { <= 4 => "Hairline", <= 7 => "Thin", <= 14 => "Medium", <= 24 => "Thick", _ => "Huge" },
                v => _cfg.Thickness = v switch { "Hairline" => 4, "Thin" => 7, "Medium" => 14, "Thick" => 24, _ => 40 });
            Choice("Brightness", new[] { "Faint", "Subtle", "Normal", "Intense", "Max" },
                () => _cfg.Glow < .35 ? "Faint" : _cfg.Glow < .6 ? "Subtle" : _cfg.Glow < .95 ? "Normal" : _cfg.Glow < 1.1 ? "Intense" : "Max",
                v => _cfg.Glow = v switch { "Faint" => .25, "Subtle" => .45, "Normal" => .8, "Intense" => 1.0, _ => 1.2 });
            Choice("App colours", new[] { "From album art", "Custom" }, () => _cfg.UseAlbumColors ? "From album art" : "Custom",
                v => { if (v == "Custom") PickColors(); else _cfg.UseAlbumColors = true; });
            Toggle("Only on the desktop", "Light shows only when no app is in front.", () => _cfg.LightOnlyOnDesktop, v => _cfg.LightOnlyOnDesktop = v);
            int n = 1;
            foreach (var s in WF.Screen.AllScreens)
            {
                var name = s.DeviceName;
                Toggle($"Display {n++}{(s.Primary ? " (main)" : "")}  ·  {s.Bounds.Width} × {s.Bounds.Height}", "Light this screen.",
                    () => !_cfg.DisabledDisplays.Contains(name), v => { if (v) _cfg.DisabledDisplays.Remove(name); else if (!_cfg.DisabledDisplays.Contains(name)) _cfg.DisabledDisplays.Add(name); });
            }

            // Playback
            Section("Playback", "How songs start, and the volume bar.");
            Toggle("Volume bar", "A Spotify-style volume bar in the player and on the desktop bar. It changes Spotify's own volume.", () => _cfg.VolumeBar, v => _cfg.VolumeBar = v);
            Choice("Volume bar colour", VolumeBar.Colors_, () => _cfg.VolumeColor, v =>
            {
                if (v == "Custom")
                {
                    Color cur; try { cur = (Color)ColorConverter.ConvertFromString(_cfg.VolumeCustomColor); } catch { cur = Colors.White; }
                    using var d = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(cur.R, cur.G, cur.B) };
                    if (d.ShowDialog() != WF.DialogResult.OK) return;
                    _cfg.VolumeCustomColor = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}";
                }
                _cfg.VolumeColor = v;
            }, "Song colours follows the cover of what's playing. Custom opens a colour picker.");
            Toggle("Start every song at 0:15", "Skips intros.", () => _cfg.StartAt15, v => _cfg.StartAt15 = v);

            // Performance
            Section("Performance", "Keep Lumora light on your PC.");
            Toggle("Optimized mode", "Lighter on CPU/GPU: fewer frames, still wallpaper, calm tray icon.", () => _cfg.OptimizedMode, v => _cfg.OptimizedMode = v);
            Toggle("Lighter on battery", "Switches to optimized mode automatically when unplugged.", () => _cfg.LighterOnBattery, v => _cfg.LighterOnBattery = v);
            Toggle("Step aside for full screen", "Hides the light, desktop lyrics and wallpaper while a game or video is full screen.", () => _cfg.HideOnFullscreen, v => _cfg.HideOnFullscreen = v);

            // System
            Section("System", "Startup and housekeeping.");
            if (GetAutostart != null) Toggle("Start with Windows", null, () => GetAutostart(), v => SetAutostart(v));
            Button("Clear your desk", "Hide desktop icons and minimise every window. Click again to bring it all back.", Desktop.Cleared ? "Bring back" : "Clear", () => { Desktop.ToggleClear(); Fill(); });
            if (Settings.TipPage.Length > 0)
                Button("Support Lumora", "Lumora is free. If you enjoy it, you can leave a tip. Everything works the same either way.", "♡ Tip",
                    () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Settings.TipPage) { UseShellExecute = true }); } catch { } });
            var ver = T(12, FontWeights.Normal, 110); ver.Text = "Lumora 1.0  ·  follows Spotify only  ·  settings saved automatically"; ver.Margin = new Thickness(4, 18, 0, 0);
            _sp.Children.Add(ver);
            _noResults = T(15, FontWeights.SemiBold, 140); _noResults.Text = "No settings match that. Try another word."; _noResults.Margin = new Thickness(6, 24, 0, 0); _noResults.Visibility = Visibility.Collapsed; _sp.Children.Add(_noResults);
            FilterSettings();
        }

        /// Sets the wallpaper style; for the custom ones, asks for a picture or a video first. False = cancelled.
        bool PickWallpaper(string v)
        {
            if (v == "Custom image" || v == "Custom video")
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = v == "Custom image" ? "Choose a picture" : "Choose a video (it loops, muted)",
                    Filter = v == "Custom image" ? "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif" : "Videos|*.mp4;*.wmv;*.mov;*.avi;*.m4v;*.mkv"
                };
                if (dlg.ShowDialog() != true) return false;
                _cfg.CustomWallpaperPath = dlg.FileName;
            }
            _cfg.WallpaperMode = v; _cfg.LiveWallpaper = true;
            return true;
        }

        string _settingsQuery = "";
        /// No search: show the chosen category. Searching: show every row, in any category, that mentions all the words typed.
        void FilterSettings()
        {
            var words = _settingsQuery.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool searching = words.Length > 0; int shown = 0;
            if (!_sections.ContainsKey(_page)) _page = _sections.Keys.FirstOrDefault() ?? "General";
            var hits = new HashSet<StackPanel>();
            foreach (var (row, sec) in _allRows)
            {
                bool match = !searching || (row.Tag is string tag && words.All(w => tag.ToLowerInvariant().Contains(w)));
                row.Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                if (match) { hits.Add(sec); if (searching) shown++; }
            }
            foreach (var kv in _sections) kv.Value.Visibility = searching ? (hits.Contains(kv.Value) ? Visibility.Visible : Visibility.Collapsed) : (kv.Key == _page ? Visibility.Visible : Visibility.Collapsed);
            // the first visible row of a group has no hairline above it
            foreach (var sec in _sections.Values) { bool first = true; foreach (var (row, s2) in _allRows) if (s2 == sec && row.Visibility == Visibility.Visible) { row.BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0); first = false; } }
            foreach (var kv in _navItems)
            {
                bool on = !searching && kv.Key == _page; kv.Value.Tag = on ? "on" : null;
                kv.Value.Background = on ? W(20) : Brushes.Transparent;
                var kids = ((StackPanel)kv.Value.Child).Children; ((TextBlock)kids[0]).Foreground = on ? new SolidColorBrush(_a) : W(215); ((TextBlock)kids[1]).Foreground = on ? Brushes.White : W(215);
            }
            if (_noResults != null) _noResults.Visibility = searching && shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        TextBlock _noResults;

        void PickColors()
        {
            foreach (var which in new[] { 'A', 'B' })
            {
                var cur = (Color)ColorConverter.ConvertFromString(which == 'A' ? _cfg.CustomColorA : _cfg.CustomColorB);
                using var d = new WF.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(cur.R, cur.G, cur.B) };
                if (d.ShowDialog() != WF.DialogResult.OK) return;
                var hex = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}";
                if (which == 'A') _cfg.CustomColorA = hex; else _cfg.CustomColorB = hex;
            }
            _cfg.UseAlbumColors = false;
        }
    }
}
