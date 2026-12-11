using System;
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

        void BuildSettings(Grid root)
        {
            _settings.Background = new SolidColorBrush(Color.FromRgb(10, 10, 15));
            Grid.SetRow(_settings, 1);
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _sp, Padding = new Thickness(0, 4, 0, 0) };
            var wrap = new Grid { MaxWidth = 760, Margin = new Thickness(28, 6, 28, 0) }; wrap.Children.Add(sv);
            _settings.Child = wrap;
            root.Children.Add(_settings);
        }

        /// Self-test hook: (settings shown, settings in total) for a search query.
        public (int shown, int total) SettingsSearch(string query)
        {
            if (_settings.Visibility != Visibility.Visible) ToggleSettings(); else Fill();
            _settingsQuery = query; Fill();
            int shown = 0, total = 0;
            foreach (var c in _sp.Children) if (c is Border b && b != _searchBoxCard) { total++; if (b.Visibility == Visibility.Visible) shown++; }
            return (shown, total);
        }
        public void CloseSettings() { _settingsQuery = ""; if (_settings.Visibility == Visibility.Visible) ToggleSettings(); }
        /// For the Discord status: what the person is doing in this window right now ("" when it isn't in front).
        public string Doing()
        {
            if (!IsVisible || WindowState == WindowState.Minimized || !IsActive) return "";
            if (_welcome.Visibility == Visibility.Visible) return "Setting up Lumora";
            if (_settings.Visibility == Visibility.Visible) return "Browsing settings";
            if (_search.Text.Trim().Length > 0) return "Searching for songs";
            return _tab switch { "Queue" => "Browsing the queue", "Playlists" => "Browsing playlists", "Songs" => "Browsing songs", _ => "Browsing Lumora" };
        }
        public void OpenSettings() { if (_settings.Visibility != Visibility.Visible) ToggleSettings(); }
        void ToggleSettings()
        {
            bool show = _settings.Visibility != Visibility.Visible;
            if (show) Fill();
            _settings.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            _results.Visibility = Visibility.Collapsed;
        }

        void Changed() { _cfg.Save(); SettingsChanged?.Invoke(); ApplyLayout(); }

        void Section(string title, string sub = null)
        {
            var t = T(13, FontWeights.Bold, 150); t.Text = title.ToUpperInvariant(); t.Margin = new Thickness(4, 26, 0, 8);
            _sp.Children.Add(t);
            if (sub != null) { var s = T(12, FontWeights.Normal, 120); s.Text = sub; s.Margin = new Thickness(4, -4, 0, 10); s.TextWrapping = TextWrapping.Wrap; s.TextTrimming = TextTrimming.None; _sp.Children.Add(s); }
        }

        Border Card(UIElement content)
        {
            var b = Glass(16); b.Padding = new Thickness(18, 12, 18, 12); b.Margin = new Thickness(0, 0, 0, 8); b.Child = content;
            Target.Children.Add(b); return b;
        }

        void Toggle(string label, string help, Func<bool> get, Action<bool> set)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var l = T(15, FontWeights.SemiBold); l.Text = label; txt.Children.Add(l);
            if (help != null) { var h = T(12, FontWeights.Normal, 130); h.Text = help; h.TextWrapping = TextWrapping.Wrap; h.TextTrimming = TextTrimming.None; txt.Children.Add(h); }
            g.Children.Add(txt);
            var knob = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 3, 0) };
            var pill = new Border { Width = 46, Height = 26, CornerRadius = new CornerRadius(13), Child = knob, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            Grid.SetColumn(pill, 1); g.Children.Add(pill);
            void Show() { bool on = get(); pill.Background = on ? new LinearGradientBrush(_a, _b, 0) : W(40); knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left; }
            Show();
            var card = Card(g); card.Tag = label + " " + help; card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, __) => { set(!get()); Show(); Changed(); };
        }

        void Choice(string label, string[] options, Func<string> get, Action<string> set, string help = null)
        {
            var sp = new StackPanel();
            var l = T(15, FontWeights.SemiBold); l.Text = label; l.Margin = new Thickness(0, 0, 0, help == null ? 10 : 0); sp.Children.Add(l);
            if (help != null) { var h = T(12, FontWeights.Normal, 130); h.Text = help; h.Margin = new Thickness(0, 0, 0, 10); h.TextWrapping = TextWrapping.Wrap; h.TextTrimming = TextTrimming.None; sp.Children.Add(h); }
            var wp = new WrapPanel(); sp.Children.Add(wp);
            void Paint() { foreach (Border c in wp.Children) Mark(c, ((TextBlock)c.Child).Text == get(), _a); }
            foreach (var o in options) { var opt = o; wp.Children.Add(Chip(opt, () => { set(opt); Paint(); Changed(); }, true)); }
            Paint(); Card(sp).Tag = label + " " + help + " " + string.Join(" ", options);
        }

        void Button(string label, string help, string button, Action click)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var l = T(15, FontWeights.SemiBold); l.Text = label; txt.Children.Add(l);
            if (help != null) { var h = T(12, FontWeights.Normal, 130); h.Text = help; h.TextWrapping = TextWrapping.Wrap; h.TextTrimming = TextTrimming.None; txt.Children.Add(h); }
            g.Children.Add(txt);
            var b = Chip(button, click, true); Mark(b, true, _a); b.Margin = new Thickness(16, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(b, 1); g.Children.Add(b);
            Card(g).Tag = label + " " + help + " " + button;
        }

        void Fill()
        {
            _sp.Children.Clear();
            var title = new Grid { Margin = new Thickness(4, 8, 0, 0) };
            var h = T(30, FontWeights.Bold); h.Text = "Settings"; title.Children.Add(h);
            var done = Chip("Done", ToggleSettings, true); Mark(done, true, _a); done.HorizontalAlignment = HorizontalAlignment.Right; done.VerticalAlignment = VerticalAlignment.Center;
            title.Children.Add(done); _sp.Children.Add(title);

            // search: type a word and only the settings that mention it stay
            var box = Glass(18); box.Height = 40; box.Margin = new Thickness(0, 14, 0, 4);
            var bg = new Grid(); box.Child = bg;
            var mag = T(14, FontWeights.Normal, 150); mag.Text = ""; mag.FontFamily = new FontFamily("Segoe MDL2 Assets"); mag.VerticalAlignment = VerticalAlignment.Center; mag.Margin = new Thickness(14, 0, 0, 0); bg.Children.Add(mag);
            var hint = T(14, FontWeights.Normal, 110); hint.Text = "Search settings"; hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new Thickness(40, 0, 0, 0); bg.Children.Add(hint);
            var q = new TextBox { Text = _settingsQuery, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White, FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(38, 0, 14, 0) };
            bg.Children.Add(q);
            hint.Visibility = _settingsQuery.Length > 0 ? Visibility.Hidden : Visibility.Visible;
            q.TextChanged += (_, __) => { _settingsQuery = q.Text; hint.Visibility = q.Text.Length > 0 ? Visibility.Hidden : Visibility.Visible; FilterSettings(); };
            q.KeyDown += (_, e) => { if (e.Key == Key.Escape) q.Text = ""; };
            _sp.Children.Add(box); _searchBoxCard = box;

            // master switch
            Toggle("Turn everything off", "Pauses the desktop view, lyrics, wallpaper, edge light, glass player and Discord status in one go. Your other settings are kept for when you turn it back on.", () => _cfg.AllOff, v => _cfg.AllOff = v);

            // which app to follow
            Section("Music app");
            Choice("Follow", new[] { "Auto", "Spotify", "Apple Music" }, () => _cfg.MusicApp, v => _cfg.MusicApp = v,
                "Auto follows whichever of the two is playing. Apple Music gets the song, cover, backgrounds, lyrics and play / pause / skip; the up-next list, song cards and likes need Spotify.");

            // Spotify
            Section("Spotify");
            string status = Spotify?.Connected != true ? "Not connected. Needed to play covers/search results, like, shuffle, repeat, queue and playlists."
                : Spotify.NeedsReconnect ? "Connected, but reconnect once to allow likes, queue and playlists." : "Connected.";
            Button("Spotify account", status, Spotify?.Connected == true ? (Spotify.NeedsReconnect ? "Reconnect" : "Reconnect") : "Connect", () => ConnectRequested?.Invoke());
            if (Spotify?.Connected == true) Button("Disconnect", "Forget the Spotify login on this PC.", "Disconnect", () => { Spotify.Disconnect(); Fill(); Toast("Spotify disconnected"); });

            // Discord
            Section("Discord");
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

            // Features
            Section("Features", "Switch any part of Lumora on or off.");
            Toggle("Desktop mode", "Lumora takes over the desktop: wallpaper, big clock, up-next list, album cards and a player bar. Your apps stay on top.", () => _cfg.DesktopMode, v => _cfg.DesktopMode = v);
            Toggle("Glass player", "Small floating now-playing card (when Desktop mode is off).", () => _cfg.Player, v => _cfg.Player = v);
            Toggle("Desktop lyrics", "Synced lyrics rise onto the desktop line by line.", () => _cfg.DesktopLyrics, v => _cfg.DesktopLyrics = v);
            Toggle("Live wallpaper", "Replace your desktop wallpaper while music plays (styles below).", () => _cfg.LiveWallpaper, v => _cfg.LiveWallpaper = v);
            Toggle("Edge light", "Light around your screen edges, moving with the beat. In Desktop mode it glows on the desktop, behind your apps.", () => _cfg.EdgeLight, v => _cfg.EdgeLight = v);
            Toggle("Beating tray icon", "The icon by the clock shows the cover with a ring that beats along.", () => _cfg.TrayPulse, v => _cfg.TrayPulse = v);
            Toggle("Album cover flow", "The artist's albums at the top of this window.", () => _cfg.ShowCoverFlow, v => _cfg.ShowCoverFlow = v);
            Toggle("Lyrics & queue panel", "The panel on the right of this window.", () => _cfg.ShowLyricsPanel, v => _cfg.ShowLyricsPanel = v);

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
            Section("Lyrics");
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

            // Edge light
            Section("Edge light");
            Choice("Light style", EdgeWindow.Styles, () => _cfg.LightStyle, v => _cfg.LightStyle = v);
            Choice("Where the light shows", EdgeWindow.Placements, () => _cfg.LightPlacement, v => _cfg.LightPlacement = v);
            Choice("Thickness", new[] { "Thin", "Medium", "Thick", "Huge" },
                () => _cfg.Thickness switch { <= 7 => "Thin", <= 14 => "Medium", <= 24 => "Thick", _ => "Huge" },
                v => _cfg.Thickness = v switch { "Thin" => 7, "Medium" => 14, "Thick" => 24, _ => 40 });
            Choice("Glow", new[] { "Subtle", "Normal", "Intense" },
                () => _cfg.Glow < .6 ? "Subtle" : _cfg.Glow < .95 ? "Normal" : "Intense",
                v => _cfg.Glow = v switch { "Subtle" => .45, "Normal" => .8, _ => 1.0 });
            Choice("Colours", new[] { "From album art", "Custom" }, () => _cfg.UseAlbumColors ? "From album art" : "Custom",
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
            Section("Playback");
            Toggle("Start every song at 0:15", "Skips intros.", () => _cfg.StartAt15, v => _cfg.StartAt15 = v);

            // Performance
            Section("Performance");
            Toggle("Optimized mode", "Lighter on CPU/GPU: fewer frames, still wallpaper, calm tray icon.", () => _cfg.OptimizedMode, v => _cfg.OptimizedMode = v);
            Toggle("Lighter on battery", "Switches to optimized mode automatically when unplugged.", () => _cfg.LighterOnBattery, v => _cfg.LighterOnBattery = v);
            Toggle("Step aside for full screen", "Hides the light, desktop lyrics and wallpaper while a game or video is full screen.", () => _cfg.HideOnFullscreen, v => _cfg.HideOnFullscreen = v);

            // System
            Section("System");
            if (GetAutostart != null) Toggle("Start with Windows", null, () => GetAutostart(), v => SetAutostart(v));
            Button("Clear your desk", "Hide desktop icons and minimise every window. Click again to bring it all back.", Desktop.Cleared ? "Bring back" : "Clear", () => { Desktop.ToggleClear(); Fill(); });
            if (Settings.TipPage.Length > 0)
                Button("Support Lumora", "Lumora is free. If you enjoy it, you can leave a tip. Everything works the same either way.", "♡ Tip",
                    () => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Settings.TipPage) { UseShellExecute = true }); } catch { } });
            var ver = T(12, FontWeights.Normal, 110); ver.Text = "Lumora 1.0  ·  follows Spotify only  ·  settings saved automatically"; ver.Margin = new Thickness(4, 18, 0, 0);
            _sp.Children.Add(ver);
            _noResults = T(15, FontWeights.SemiBold, 140); _noResults.Text = "No settings match that. Try another word."; _noResults.Margin = new Thickness(4, 24, 0, 0); _noResults.Visibility = Visibility.Collapsed; _sp.Children.Add(_noResults);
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

        string _settingsQuery = ""; Border _searchBoxCard;
        /// Shows only the settings whose name, description or options contain every word typed. Section titles hide while searching.
        void FilterSettings()
        {
            var words = _settingsQuery.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool searching = words.Length > 0; int shown = 0;
            foreach (var child in _sp.Children)
            {
                if (child is Border b && b != _searchBoxCard)
                {
                    bool match = !searching || (b.Tag is string tag && words.All(w => tag.ToLowerInvariant().Contains(w)));
                    b.Visibility = match ? Visibility.Visible : Visibility.Collapsed; if (match) shown++;
                }
                else if (child is TextBlock t && t != _noResults) t.Visibility = searching ? Visibility.Collapsed : Visibility.Visible;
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
