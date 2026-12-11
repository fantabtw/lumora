using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glowbeat
{
    public partial class MainWindow
    {
        // ---------- small building blocks ----------
        readonly Dictionary<string, Border> _chips = new();
        Border Chip(string text, Action click, bool small = false)
        {
            var t = T(small ? 12 : 13, FontWeights.SemiBold, 220); t.Text = text;
            var b = new Border { Child = t, CornerRadius = new CornerRadius(14), Padding = new Thickness(small ? 11 : 13, 5, small ? 11 : 13, 6),
                Margin = new Thickness(0, 0, 6, 6), Cursor = Cursors.Hand, Background = W(14), BorderBrush = W(22), BorderThickness = new Thickness(1) };
            b.MouseLeftButtonUp += (_, __) => click();
            if (!small) _chips[text] = b;
            return Fx.Spotlight(b);
        }
        static void Mark(Border chip, bool on, Color a)
        {
            chip.Background = on ? new SolidColorBrush(Color.FromArgb(210, a.R, a.G, a.B)) : W(14);
            ((TextBlock)chip.Child).Foreground = on ? Brushes.White : W(200);
        }
        Border SmallBtn(string text, Action click)
        {
            var t = T(14, FontWeights.Bold); t.Text = text; t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Fx.Spotlight(new Border { Child = t, Width = 26, Height = 24, CornerRadius = new CornerRadius(8), Background = W(16), Cursor = Cursors.Hand });
            b.MouseLeftButtonUp += (_, e) => { click(); e.Handled = true; };
            return b;
        }

        // ---------- tabs ----------
        void SelectTab(string name)
        {
            _tab = name;
            foreach (var kv in _chips) if (_tabs.Children.Contains(kv.Value)) Mark(kv.Value, kv.Key == name, _a);
            bool lyr = name == "Lyrics";
            _lyrHost.Visibility = lyr ? Visibility.Visible : Visibility.Collapsed;
            _offsetBox.Visibility = lyr ? Visibility.Visible : Visibility.Collapsed;
            _listScroll.Visibility = lyr ? Visibility.Collapsed : Visibility.Visible;
            if (lyr) return;
            if (Spotify?.Connected != true) { Message("Connect Spotify in Settings to see your " + name.ToLower() + "."); return; }
            if (name == "Queue") LoadQueue();
            else if (name == "Playlists") LoadPlaylists();
            else if (name == "Songs")
            {
                if (_songsList is { } sl) ShowItems(sl.title, sl.items, sl.ctx);
                else ShowAlbumSongs(_albums.FirstOrDefault(a => a.Name == _m.AlbumTitle) ?? new Album(_m.AlbumTitle, _m.Artist, null, ""));
            }
        }

        void Message(string text)
        {
            _listPanel.Children.Clear();
            var t = T(15, FontWeights.SemiBold, 140); t.Text = text; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; t.Margin = new Thickness(0, 30, 0, 0);
            _listPanel.Children.Add(t);
        }

        async void LoadQueue()
        {
            Message("Loading queue…");
            var q = await Spotify.Queue();
            if (_tab != "Queue") return;
            if (q.Count == 0) { Message("Nothing queued. Right-click a search result to add songs."); return; }
            ShowItems("Up next", q, null);
        }

        async void LoadPlaylists()
        {
            Message("Loading playlists…");
            var lists = await Spotify.Playlists();
            if (_tab != "Playlists") return;
            _listPanel.Children.Clear();
            Header("Your playlists");
            foreach (var p in lists)
                _listPanel.Children.Add(Row(p.Name, p.Sub, p.Art, async () =>
                {
                    Message("Loading songs…"); _tab = "Songs"; foreach (var kv in _chips) if (_tabs.Children.Contains(kv.Value)) Mark(kv.Value, kv.Key == "Songs", _a);
                    var items = p.Uri == "liked" ? await Spotify.LikedSongs() : await Spotify.PlaylistTracks(p.Id);
                    _songsList = (p.Uri == "liked" ? null : p.Uri, p.Name, items);
                    ShowItems(p.Name, items, _songsList.Value.ctx);
                }, null, p.Uri == "liked" ? "" : null));
        }

        async void ShowAlbumSongs(Album al)
        {
            if (Spotify?.Connected != true) { SelectTab("Songs"); return; }
            _tab = "Songs"; foreach (var kv in _chips) if (_tabs.Children.Contains(kv.Value)) Mark(kv.Value, kv.Key == "Songs", _a);
            _lyrHost.Visibility = Visibility.Collapsed; _offsetBox.Visibility = Visibility.Collapsed; _listScroll.Visibility = Visibility.Visible;
            Message("Loading songs…");
            var (uri, items) = await Spotify.AlbumTracks(al.Name, al.Artist);
            if (_tab != "Songs") return;
            if (items.Count == 0) { Message("Couldn't find that album on Spotify."); return; }
            _songsAlbum = al; _songsList = (uri, al.Name, items);
            ShowItems(al.Name, items, uri);
        }

        void Header(string text)
        {
            var h = T(12, FontWeights.SemiBold, 150); h.Text = text.ToUpperInvariant(); h.Margin = new Thickness(4, 0, 0, 8);
            _listPanel.Children.Add(h);
        }

        void ShowItems(string title, List<SpItem> items, string ctx)
        {
            _listPanel.Children.Clear(); Header(title);
            if (ctx != null)
            {
                var all = Chip("▶  Play all", async () => { var e = await Spotify.PlayContext(ctx); Toast(e ?? $"Playing {title}"); }, true);
                all.HorizontalAlignment = HorizontalAlignment.Left; Mark(all, true, _a); _listPanel.Children.Add(all);
            }
            int n = 1;
            foreach (var it in items)
            {
                var item = it; bool playing = item.Name == _m.Title;
                _listPanel.Children.Add(Row(item.Name, item.Sub, item.Art, async () =>
                {
                    var e = ctx != null ? await Spotify.PlayContext(ctx, item.Uri) : await Spotify.PlayUri(item.Uri);
                    Toast(e ?? $"Playing {item.Name}");
                }, item.Uri, item.Art == null ? (n).ToString() : null, playing));
                n++;
            }
        }

        Border Row(string name, string sub, string art, Action click, string uriForQueue, string glyph = null, bool active = false)
        {
            var row = new Grid { Height = 52, Margin = new Thickness(2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) }); row.ColumnDefinitions.Add(new ColumnDefinition());
            if (!string.IsNullOrEmpty(art) && Uri.IsWellFormedUriString(art, UriKind.Absolute))
                row.Children.Add(new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(8), Background = new ImageBrush(new BitmapImage(new Uri(art)) { }) { Stretch = Stretch.UniformToFill } });
            else
            {
                var g = T(13, FontWeights.SemiBold, 140); g.Text = glyph ?? "♪"; g.HorizontalAlignment = HorizontalAlignment.Center; g.VerticalAlignment = VerticalAlignment.Center;
                if (glyph != null && glyph.Length == 1 && glyph[0] > 0xE000) g.FontFamily = new FontFamily("Segoe MDL2 Assets");
                row.Children.Add(g);
            }
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(txt, 1);
            var a = T(14, FontWeights.SemiBold); a.Text = name; if (active) a.Foreground = new SolidColorBrush(_a);
            var b = T(12, FontWeights.Normal, 150); b.Text = sub;
            txt.Children.Add(a); txt.Children.Add(b); row.Children.Add(txt);
            var bg = new Border { CornerRadius = new CornerRadius(12), Child = row, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            Fx.Spotlight(bg);
            bg.MouseLeftButtonUp += (_, __) => click();
            if (uriForQueue != null)
            {
                var menu = new ContextMenu();
                var play = new MenuItem { Header = "Play now" }; play.Click += (_, __) => click();
                var q = new MenuItem { Header = "Add to queue (plays next)" };
                q.Click += async (_, __) => { var e = await Spotify.AddToQueue(uriForQueue); Toast(e ?? $"Added {name} to the queue"); if (_tab == "Queue") LoadQueue(); };
                menu.Items.Add(play); menu.Items.Add(q); bg.ContextMenu = menu;
            }
            return bg;
        }

        async Task RunSpotifySearch(string q)
        {
            var items = await Spotify.SearchTracks(q);
            if (q != _search.Text.Trim()) return;
            _resultList.Children.Clear();
            foreach (var it in items)
            {
                var item = it;
                _resultList.Children.Add(Row(item.Name, item.Sub, item.Art, async () =>
                {
                    _results.Visibility = Visibility.Collapsed; _search.Text = "";
                    var e = await Spotify.PlayUri(item.Uri); Toast(e ?? $"Playing {item.Name}");
                }, item.Uri));
            }
            var hint = T(11, FontWeights.Normal, 120); hint.Text = "Click to play · right-click to add to queue"; hint.Margin = new Thickness(10, 6, 0, 4);
            if (items.Count > 0) _resultList.Children.Add(hint);
            _results.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------- lyric timing ----------
        void NudgeLyrics(int ms)
        {
            if (_songKey.Length == 0) return;
            _cfg.SongLyricOffsets.TryGetValue(_songKey, out var cur);
            _cfg.SongLyricOffsets[_songKey] = cur + ms; _cfg.Save(); _active = -1; UpdateOffsetLabel();
        }
        void UpdateOffsetLabel()
        {
            var ms = (int)LyricOffset.TotalMilliseconds;
            _offsetLbl.Text = ms == 0 ? "timing" : (ms > 0 ? "+" : "") + (ms / 1000.0).ToString("0.00") + "s";
        }

        // ---------- shuffle / repeat / like ----------
        async void RefreshState()
        {
            if (Spotify?.Connected != true || !_m.IsSpotify) { _state = null; ShowState(); return; }
            try { _state = await Spotify.State(); } catch { _state = null; }
            ShowState();
        }
        void ShowState()
        {
            _shuffle.Opacity = _state?.Shuffle == true ? 1 : .45;
            _shuffle.Foreground = _state?.Shuffle == true ? new SolidColorBrush(_a) : Brushes.White;
            var rep = _state?.Repeat ?? "off";
            _repeat.Content = rep == "track" ? "" : "";
            _repeat.Opacity = rep == "off" ? .45 : 1;
            _repeat.Foreground = rep == "off" ? Brushes.White : new SolidColorBrush(_a);
            _like.Content = _state?.Liked == true ? "" : "";
            _like.Foreground = _state?.Liked == true ? new SolidColorBrush(_a) : Brushes.White;
        }
        bool NeedSpotify() { if (Spotify?.Connected == true) return true; Toast("Connect Spotify in Settings for this"); return false; }
        async void ToggleShuffle()
        {
            if (!NeedSpotify()) return;
            var on = !(_state?.Shuffle ?? false); var e = await Spotify.SetShuffle(on);
            if (e != null) { Toast(e); return; }
            _state = (_state ?? new SpotifyApi.PlayerState(null, false, "off", false)) with { Shuffle = on }; ShowState(); Toast(on ? "Shuffle on" : "Shuffle off");
        }
        async void CycleRepeat()
        {
            if (!NeedSpotify()) return;
            var next = (_state?.Repeat ?? "off") switch { "off" => "context", "context" => "track", _ => "off" };
            var e = await Spotify.SetRepeat(next);
            if (e != null) { Toast(e); return; }
            _state = (_state ?? new SpotifyApi.PlayerState(null, false, "off", false)) with { Repeat = next }; ShowState();
            Toast(next == "off" ? "Repeat off" : next == "track" ? "Repeat this song" : "Repeat on");
        }
        async void ToggleLike()
        {
            if (!NeedSpotify()) return;
            if (_state?.TrackId == null) { RefreshState(); await Task.Delay(800); }
            if (_state?.TrackId == null) { Toast("Couldn't find this song on Spotify"); return; }
            var like = !_state.Liked; var e = await Spotify.SetLiked(_state.TrackId, like);
            if (e != null) { Toast(e); return; }
            _state = _state with { Liked = like }; ShowState(); Toast(like ? "Added to Liked Songs" : "Removed from Liked Songs");
        }

        public void FocusSearch() { Activate(); _search.Focus(); Keyboard.Focus(_search); }
        public void TestSearch(string q) { Activate(); _search.Focus(); System.Windows.Input.Keyboard.Focus(_search); _search.Text = q; _search.CaretIndex = q.Length; }

        public void SpotifyConnected() { RefreshState(); if (_settings.Visibility == Visibility.Visible) Fill(); }

        // ---------- layout toggles ----------
        public void ApplyLayout()
        {
            _flow.Visibility = _cfg.ShowCoverFlow ? Visibility.Visible : Visibility.Collapsed;
            bool right = _cfg.ShowLyricsPanel;
            _rightPanel.Visibility = right ? Visibility.Visible : Visibility.Collapsed;
            _rightCol.Width = right ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            _gapCol.Width = new GridLength(right ? 18 : 0);
            foreach (var kv in _chips) if (_tabs.Children.Contains(kv.Value)) Mark(kv.Value, kv.Key == _tab, _a);
        }
    }
}
