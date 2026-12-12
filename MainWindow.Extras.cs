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
                row.Children.Add(new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(8), Background = OnlineData.WebBrush(art, 96) });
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

        // ---------- the drop-down under the search box: search results, recent searches, playlists ----------
        string _drop = "";   // what it is showing: "", search, home, playlists, list
        List<SpItem> _plCache; DateTime _plAt;
        void DropLabel(string text) { var h = T(11, FontWeights.SemiBold, 140); h.Text = text.ToUpperInvariant(); h.Margin = new Thickness(10, 10, 0, 4); _resultList.Children.Add(h); }
        void DropNote(string text) { var h = T(12, FontWeights.Normal, 130); h.Text = text; h.TextWrapping = TextWrapping.Wrap; h.TextTrimming = TextTrimming.None; h.Margin = new Thickness(10, 8, 10, 6); _resultList.Children.Add(h); }
        void OpenDrop(string kind) { _drop = kind; _results.Visibility = Visibility.Visible; (_results.Child as ScrollViewer)?.ScrollToTop(); }
        void CloseDrop(bool clearText = true) { _drop = ""; _results.Visibility = Visibility.Collapsed; if (clearText && _search.Text.Length > 0) _search.Text = ""; }
        void Remember(string q)
        {
            q = (q ?? "").Trim(); if (q.Length < 2) return;
            _cfg.RecentSearches.RemoveAll(x => string.Equals(x, q, StringComparison.OrdinalIgnoreCase)); _cfg.RecentSearches.Insert(0, q);
            if (_cfg.RecentSearches.Count > 8) _cfg.RecentSearches.RemoveRange(8, _cfg.RecentSearches.Count - 8);
            _cfg.Save();
        }
        async Task<List<SpItem>> MyPlaylists()
        {
            if (_plCache == null || (DateTime.UtcNow - _plAt).TotalMinutes > 5) { try { _plCache = await Spotify.Playlists(); _plAt = DateTime.UtcNow; } catch { _plCache ??= new(); } }
            return _plCache;
        }

        async Task RunSpotifySearch(string q)
        {
            var (songs, artists, lists) = await Spotify.SearchAll(q);
            if (q != _search.Text.Trim()) return;
            _resultList.Children.Clear();
            if (songs.Count > 0) DropLabel("Songs");
            foreach (var it in songs)
            {
                var item = it;
                _resultList.Children.Add(Row(item.Name, item.Sub, item.Art, async () => { Remember(q); CloseDrop(); var e = await Spotify.PlayUri(item.Uri); Toast(e ?? $"Playing {item.Name}"); }, item.Uri));
            }
            if (artists.Count > 0) DropLabel("Artists");
            foreach (var it in artists) { var a = it; _resultList.Children.Add(Row(a.Name, "Artist", a.Art, () => { Remember(q); ShowArtist(a); }, null, "\uE77B")); }
            if (lists.Count > 0) DropLabel("Playlists");
            foreach (var it in lists) { var pl = it; _resultList.Children.Add(Row(pl.Name, pl.Sub, pl.Art, () => { Remember(q); CloseDrop(); ShowInLibrary(pl); }, null, "\uE8FD")); }
            bool any = songs.Count + artists.Count + lists.Count > 0;
            if (any) DropNote("Click to play or open · right-click a song to add it to the queue"); else DropNote("Nothing found for that.");
            OpenDrop("search");
        }

        /// Clicking the empty search box: what you searched for lately, and your playlists.
        async void ShowHome()
        {
            if (Spotify?.Connected != true || _search.Text.Trim().Length >= 2) return;
            _drop = "home";
            var lists = await MyPlaylists();
            if (_drop != "home" || _search.Text.Trim().Length >= 2) return;
            _resultList.Children.Clear();
            if (_cfg.RecentSearches.Count > 0)
            {
                DropLabel("Recent searches");
                foreach (var r in _cfg.RecentSearches.Take(5)) { var q = r; _resultList.Children.Add(Row(q, "Search again", null, () => { _search.Text = q; _search.CaretIndex = q.Length; _search.Focus(); }, null, "\uE81C")); }
            }
            if (lists.Count > 0)
            {
                DropLabel("Your playlists");
                foreach (var it in lists.Take(6)) { var pl = it; _resultList.Children.Add(Row(pl.Name, pl.Sub, pl.Art, () => { CloseDrop(); ShowInLibrary(pl); }, null, pl.Uri == "liked" ? "\uEB52" : "\uE8FD")); }
                _resultList.Children.Add(Row("Open your library", $"{lists.Count} playlists", null, () => { CloseDrop(); ShowLibrary(); }, null, "\uE8FD"));
            }
            if (_resultList.Children.Count > 0) OpenDrop("home");
        }

        /// The playlists button: everything in your Spotify library.
        public async void ShowPlaylists()
        {
            if (!NeedSpotify()) return;
            _resultList.Children.Clear(); DropLabel("Your playlists"); DropNote("Loading…"); OpenDrop("playlists");
            var lists = await MyPlaylists();
            if (_drop != "playlists") return;
            _resultList.Children.Clear(); DropLabel("Your playlists");
            foreach (var it in lists) { var pl = it; _resultList.Children.Add(Row(pl.Name, pl.Sub, pl.Art, () => ShowList(pl, true), null, pl.Uri == "liked" ? "\uEB52" : "\uE8FD")); }
            if (lists.Count == 0) DropNote("No playlists found in your Spotify library.");
        }

        /// One playlist opened inside the drop-down: play it, shuffle it, or pick a song.
        async void ShowList(SpItem pl, bool mine)
        {
            bool liked = pl.Uri == "liked";
            void Head()
            {
                _resultList.Children.Clear();
                _resultList.Children.Add(Row("Back", mine ? "Your playlists" : "Search results", null, () => { if (mine) ShowPlaylists(); else { _searchDelay.Stop(); _searchDelay.Start(); } }, null, "\uE72B"));
                DropLabel(pl.Name);
            }
            Head(); DropNote("Loading songs…"); OpenDrop("list"); var mark = pl.Uri + pl.Id; _listMark = mark;
            List<SpItem> items; try { items = liked ? await Spotify.LikedSongs() : await Spotify.PlaylistTracks(pl.Id); } catch { items = new(); }
            if (_drop != "list" || _listMark != mark) return;
            Head();
            var uris = items.Select(x => x.Uri).ToList();
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 2, 0, 8) };
            var play = Chip("\u25B6  Play", async () => { CloseDrop(); var e = liked ? await Spotify.PlayList(uris) : await Spotify.PlayContext(pl.Uri); Toast(e ?? $"Playing {pl.Name}"); }, true); Mark(play, true, _a);
            var shuf = Chip("Shuffle", async () =>
            {
                CloseDrop(); await Spotify.SetShuffle(true);
                var e = liked ? await Spotify.PlayList(uris.OrderBy(_ => Guid.NewGuid())) : await Spotify.PlayContextAt(pl.Uri, uris.Count > 1 ? Random.Shared.Next(uris.Count) : 0);
                Toast(e ?? $"Shuffling {pl.Name}"); RefreshState();
            }, true);
            shuf.Margin = new Thickness(8, 0, 0, 0); bar.Children.Add(play); bar.Children.Add(shuf); _resultList.Children.Add(bar);
            if (items.Count == 0) { DropNote("This playlist has no songs Lumora can read."); return; }
            for (int n = 0; n < items.Count; n++)
            {
                var item = items[n]; int at = n;
                _resultList.Children.Add(Row(item.Name, item.Sub, item.Art, async () =>
                {
                    CloseDrop();
                    var e = liked ? await Spotify.PlayList(uris.Skip(at)) : await Spotify.PlayContext(pl.Uri, item.Uri);
                    Toast(e ?? $"Playing {item.Name}");
                }, item.Uri, null, item.Name == _m.Title));
            }
        }
        string _listMark = "";

        /// An artist opened inside the drop-down: their most played songs.
        async void ShowArtist(SpItem a)
        {
            void Head() { _resultList.Children.Clear(); _resultList.Children.Add(Row("Back", "Search results", null, () => { _searchDelay.Stop(); _searchDelay.Start(); }, null, "\uE72B")); DropLabel(a.Name); }
            Head(); DropNote("Loading songs…"); OpenDrop("list"); var mark = a.Uri; _listMark = mark;
            List<SpItem> items; try { items = await Spotify.ArtistTopTracks(a.Id); } catch { items = new(); }
            if (_drop != "list" || _listMark != mark) return;
            Head();
            var uris = items.Select(x => x.Uri).ToList();
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 2, 0, 8) };
            var play = Chip("\u25B6  Play artist", async () => { CloseDrop(); var e = await Spotify.PlayContext(a.Uri); Toast(e ?? $"Playing {a.Name}"); }, true); Mark(play, true, _a);
            bar.Children.Add(play); _resultList.Children.Add(bar);
            if (items.Count == 0) { DropNote("Couldn't load this artist's songs."); return; }
            DropLabel("Popular");
            for (int n = 0; n < items.Count; n++)
            {
                var item = items[n]; int at = n;
                _resultList.Children.Add(Row(item.Name, item.Sub, item.Art, async () => { CloseDrop(); var e = await Spotify.PlayList(uris.Skip(at)); Toast(e ?? $"Playing {item.Name}"); }, item.Uri));
            }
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
            if (_state != null) _vol.Show(_state.Volume);
            _vol.Visibility = _cfg.VolumeBar ? Visibility.Visible : Visibility.Collapsed; _vol.SetColor(VolumeBar.Pick(_cfg.VolumeColor, _cfg.VolumeCustomColor, _a));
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
            _vol.Visibility = _cfg.VolumeBar ? Visibility.Visible : Visibility.Collapsed; _vol.SetColor(VolumeBar.Pick(_cfg.VolumeColor, _cfg.VolumeCustomColor, _a));
            _flow.Visibility = _cfg.ShowCoverFlow ? Visibility.Visible : Visibility.Collapsed;
            bool right = _cfg.ShowLyricsPanel;
            _rightPanel.Visibility = right ? Visibility.Visible : Visibility.Collapsed;
            _rightCol.Width = right ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            _gapCol.Width = new GridLength(right ? 18 : 0);
            foreach (var kv in _chips) if (_tabs.Children.Contains(kv.Value)) Mark(kv.Value, kv.Key == _tab, _a);
        }
    }
}
