using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Glowbeat
{
    /// The library page: your Spotify playlists down the left, the chosen one on the right with its cover, Play / Shuffle and every song.
    public partial class MainWindow
    {
        readonly Border _library = new() { Visibility = Visibility.Collapsed };
        readonly StackPanel _libNav = new(), _libBody = new() { MaxWidth = 900 };
        readonly Image _libArt = new() { Stretch = Stretch.UniformToFill, Opacity = .55 }; Action _libMore; SpItem _libItem;
        long _libTicket;
        ScrollViewer _libScroll; string _libOpen = ""; readonly Dictionary<string, Border> _libRows = new();

        void BuildLibrary(Grid root)
        {
            Grid.SetRow(_library, 1);
            // backdrop: the playing song's colours, softly, under dark glass (or plain dark, in Settings > Library)
            var back = new Grid { ClipToBounds = true };
            back.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(9, 9, 13)) });
            RenderOptions.SetBitmapScalingMode(_libArt, BitmapScalingMode.Linear); back.Children.Add(_libArt);
            back.Children.Add(new Border { Background = new LinearGradientBrush(Color.FromArgb(150, 8, 8, 12), Color.FromArgb(215, 8, 8, 12), 90) });
            var g = new Grid { MaxWidth = 1260 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var side = new DockPanel { Margin = new Thickness(14, 14, 12, 14), LastChildFill = true };
            var head = T(26, FontWeights.Bold); head.Text = "Your library"; head.Margin = new Thickness(8, 4, 0, 12); DockPanel.SetDock(head, Dock.Top); side.Children.Add(head);
            var close = NavItem("\uE72B", "Back to Lumora", CloseLibrary); close.Margin = new Thickness(0, 8, 0, 0); DockPanel.SetDock(close, Dock.Bottom); side.Children.Add(close);
            side.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _libNav });
            var sideGlass = Look.Panel(new Border { CornerRadius = new CornerRadius(24), Margin = new Thickness(18, 16, 4, 18), Child = side });
            g.Children.Add(sideGlass);
            _libScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = _libBody, Padding = new Thickness(22, 20, 30, 30) };
            _libScroll.ScrollChanged += (_, e) => { if (e.VerticalOffset > _libScroll.ScrollableHeight - 900) _libMore?.Invoke(); };
            Grid.SetColumn(_libScroll, 1); g.Children.Add(_libScroll);
            back.Children.Add(g);
            _library.Child = back;
            root.Children.Add(_library);
        }

        /// Re-applies the library's look after a setting changes or the song (and so its colours) changes.
        public void RefreshLibraryLook()
        {
            _libArt.Source = _cfg.LibraryBackdrop == "Dark" ? null : _m.ArtBlur;
            if (LibraryOpen && _libItem != null && _libLookSeen != LibLookKey) OpenInLibrary(_libItem);
        }
        string LibLookKey => $"{_cfg.LibraryRows}|{_cfg.LibraryCovers}|{_cfg.LibraryDurations}"; string _libLookSeen = "";

        public static bool TestOpenLast;
        public void CloseLibrary() { _library.Visibility = Visibility.Collapsed; }
        public bool LibraryOpen => _library.Visibility == Visibility.Visible;

        /// Opens the library page (and the first playlist, or the one that was open last).
        public async void ShowLibrary()
        {
            if (!NeedSpotify()) return;
            if (_settings.Visibility == Visibility.Visible) ToggleSettings();
            _results.Visibility = Visibility.Collapsed; _drop = "";
            _library.Visibility = Visibility.Visible; _libArt.Source = _cfg.LibraryBackdrop == "Dark" ? null : _m.ArtBlur;
            if (_libNav.Children.Count == 0) LibNote(_libNav, "Loading your playlists…");
            var lists = await MyPlaylists();
            _libNav.Children.Clear(); _libRows.Clear();
            foreach (var it in lists)
            {
                var pl = it;
                var row = LibNavRow(pl); _libRows[pl.Uri] = row; _libNav.Children.Add(row);
                row.MouseLeftButtonUp += (_, __) => OpenInLibrary(pl);
            }
            if (lists.Count == 0) { LibNote(_libNav, "No playlists found in your Spotify library."); return; }
            OpenInLibrary(lists.FirstOrDefault(x => x.Uri == _libOpen) ?? (TestOpenLast ? lists[^1] : lists[0]));
        }

        /// Opens the library page on one playlist (used by search results too).
        public void ShowInLibrary(SpItem pl) { _libOpen = pl.Uri; if (!LibraryOpen) ShowLibrary(); else OpenInLibrary(pl); }

        static void LibNote(Panel host, string text) { var t = T(14, FontWeights.Normal, 140); t.Text = text; t.Margin = new Thickness(12, 10, 0, 0); t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; host.Children.Add(t); }

        /// A cover tile; Liked Songs (which has no picture) gets a heart on the app's colours.
        FrameworkElement Cover(SpItem pl, double size, double radius)
        {
            var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius) };
            if (!string.IsNullOrEmpty(pl.Art) && Uri.IsWellFormedUriString(pl.Art, UriKind.Absolute)) b.Background = OnlineData.WebBrush(pl.Art, size > 100 ? 400 : 120);
            else
            {
                b.Background = new LinearGradientBrush(_a, _b, 45);
                var gl = T(size * .38, FontWeights.Normal); gl.Text = pl.Uri == "liked" ? "\uEB52" : "\uE8D6"; gl.FontFamily = new FontFamily("Segoe MDL2 Assets");
                gl.HorizontalAlignment = HorizontalAlignment.Center; gl.VerticalAlignment = VerticalAlignment.Center; b.Child = gl;
            }
            return b;
        }

        Border LibNavRow(SpItem pl)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(Cover(pl, 44, 9));
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(txt, 1);
            var n = T(14.5, FontWeights.SemiBold); n.Text = pl.Name; var s = T(12, FontWeights.Normal, 140); s.Text = pl.Sub;
            txt.Children.Add(n); txt.Children.Add(s); g.Children.Add(txt);
            var row = new Border { Child = g, CornerRadius = new CornerRadius(12), Padding = new Thickness(8, 7, 8, 7), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            row.MouseEnter += (_, __) => { if (row.Tag as string != "on") row.Background = W(10); };
            row.MouseLeave += (_, __) => { if (row.Tag as string != "on") row.Background = Brushes.Transparent; };
            return row;
        }

        static string Clock(int ms) { var t = TimeSpan.FromMilliseconds(ms); return ms <= 0 ? "" : $"{(int)t.TotalMinutes}:{t.Seconds:00}"; }

        async void OpenInLibrary(SpItem pl)
        {
            _libOpen = pl.Uri; _libItem = pl; _libMore = null; _libLookSeen = LibLookKey; bool liked = pl.Uri == "liked";
            bool compact = _cfg.LibraryRows == "Compact", showArt = _cfg.LibraryCovers, showDur = _cfg.LibraryDurations;
            foreach (var kv in _libRows) { bool on = kv.Key == pl.Uri; kv.Value.Tag = on ? "on" : null; kv.Value.Background = on ? W(28) : Brushes.Transparent; }
            _libBody.Children.Clear(); _libScroll.ScrollToTop();

            // ---- header: cover, name, Play / Shuffle ----
            var top = new Grid { Margin = new Thickness(0, 0, 0, 26) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); top.ColumnDefinitions.Add(new ColumnDefinition());
            var cover = Cover(pl, 176, 20); cover.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 10, Opacity = .55, Direction = 270 }; top.Children.Add(cover);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(26, 0, 0, 2) }; Grid.SetColumn(info, 1);
            var kind = T(12, FontWeights.SemiBold, 150); kind.Text = "PLAYLIST"; info.Children.Add(kind);
            var name = T(38, FontWeights.Bold); name.Text = pl.Name; name.Margin = new Thickness(0, 2, 0, 2); info.Children.Add(name);
            var meta = T(14, FontWeights.Normal, 160); meta.Text = pl.Sub; info.Children.Add(meta);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) }; info.Children.Add(btns);
            top.Children.Add(info); _libBody.Children.Add(top);
            var loading = T(14, FontWeights.Normal, 140); loading.Text = "Loading songs…"; loading.Margin = new Thickness(4, 0, 0, 0); _libBody.Children.Add(loading);

            // the first page shows at once; the rest of a long playlist keeps arriving in the background
            int step = liked ? 50 : 100, totalSongs = 0; long ticket = ++_libTicket;
            async System.Threading.Tasks.Task<List<SpItem>> Page(int offset)
            {
                try { var (got, tot) = liked ? await Spotify.LikedPage(offset) : await Spotify.PlaylistPage(pl.Id, offset); if (tot > 0) totalSongs = tot; return tot < 0 ? null : got; } catch { return null; }
            }
            var items = await Page(0) ?? new List<SpItem>();
            if (_libOpen != pl.Uri || ticket != _libTicket) return;
            _libBody.Children.Remove(loading);
            var uris = items.Select(x => x.Uri).ToList();
            void Meta(bool done)
            {
                int n = Math.Max(totalSongs, items.Count); long ms = items.Sum(x => (long)x.Ms); var len = TimeSpan.FromMilliseconds(ms);
                meta.Text = $"{pl.Sub}  ·  {n:N0} song{(n == 1 ? "" : "s")}" + (done && ms > 0 ? $"  ·  {(len.TotalHours >= 1 ? $"{(int)len.TotalHours} hr {len.Minutes} min" : $"{len.Minutes} min")}" : done ? "" : $"  ·  loading {items.Count:N0} of {n:N0}…");
            }
            Meta(items.Count >= totalSongs);

            Border Pill(string glyph, string text, bool solid, Action click)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = T(12, FontWeights.Normal); ic.Text = glyph; ic.FontFamily = new FontFamily("Segoe MDL2 Assets"); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(0, 1, 9, 0);
                var tx = T(14, FontWeights.SemiBold); tx.Text = text;
                if (solid) { ic.Foreground = tx.Foreground = new SolidColorBrush(Color.FromRgb(14, 14, 20)); }
                sp.Children.Add(ic); sp.Children.Add(tx);
                var b = new Border { Child = sp, CornerRadius = new CornerRadius(19), Height = 38, Padding = new Thickness(20, 0, 22, 0), Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand,
                    Background = solid ? Brushes.White : W(20), BorderBrush = solid ? Brushes.Transparent : W(34), BorderThickness = new Thickness(1) };
                sp.VerticalAlignment = VerticalAlignment.Center;
                b.MouseEnter += (_, __) => b.Opacity = .86; b.MouseLeave += (_, __) => b.Opacity = 1;
                b.MouseLeftButtonUp += (_, __) => click();
                return b;
            }
            btns.Children.Add(Pill("\uE768", "Play", true, async () => { var e = liked ? await Spotify.PlayList(uris) : await Spotify.PlayContext(pl.Uri); Toast(e ?? $"Playing {pl.Name}"); }));
            btns.Children.Add(Pill("\uE8B1", "Shuffle", false, async () =>
            {
                await Spotify.SetShuffle(true);
                // shuffle on, then start from a random song (starting at song 1 every time made each shuffle open the same way)
                int count = Math.Max(totalSongs, items.Count);
                var e = liked ? await Spotify.PlayList(uris.OrderBy(_ => Guid.NewGuid())) : await Spotify.PlayContextAt(pl.Uri, count > 1 ? Random.Shared.Next(count) : 0);
                if (e != null && !liked) e = await Spotify.PlayContext(pl.Uri);
                Toast(e ?? $"Shuffling {pl.Name}"); RefreshState();
            }));
            if (items.Count == 0) { LibNote(_libBody, "This playlist has no songs Lumora can read."); return; }

            // ---- songs: one glass group, a hairline between rows; long playlists are drawn 80 rows at a time as you scroll ----
            var list = new StackPanel();
            var group = Look.Panel(new Border { CornerRadius = new CornerRadius(20), Child = list, ClipToBounds = true });
            int drawn = 0;
            void More()
            {
                int end = Math.Min(items.Count, drawn + 80);
                for (int n = drawn; n < end; n++)
                {
                    var item = items[n]; int at = n; bool playing = item.Name == _m.Title;
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(showArt ? (compact ? 44 : 56) : 4) });
                    g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var num = T(13, FontWeights.Normal, 130); num.Text = playing ? "\uE768" : (n + 1).ToString(); if (playing) { num.FontFamily = new FontFamily("Segoe MDL2 Assets"); num.Foreground = new SolidColorBrush(_a); }
                    num.VerticalAlignment = VerticalAlignment.Center; num.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(num);
                    if (showArt)
                    {
                        double sz = compact ? 32 : 42;
                        var art = new Border { Width = sz, Height = sz, CornerRadius = new CornerRadius(compact ? 6 : 8), HorizontalAlignment = HorizontalAlignment.Left,
                            Background = !string.IsNullOrEmpty(item.Art) && Uri.IsWellFormedUriString(item.Art, UriKind.Absolute) ? OnlineData.WebBrush(item.Art, 96) : W(16) };
                        Grid.SetColumn(art, 1); g.Children.Add(art);
                    }
                    FrameworkElement txt;
                    var a1 = T(compact ? 14 : 14.5, FontWeights.SemiBold); a1.Text = item.Name; if (playing) a1.Foreground = new SolidColorBrush(_a);
                    var a2 = T(12.5, FontWeights.Normal, 150); a2.Text = item.Sub;
                    if (compact) { var dp = new DockPanel { VerticalAlignment = VerticalAlignment.Center }; a1.Margin = new Thickness(0, 0, 12, 0); a2.VerticalAlignment = VerticalAlignment.Center; dp.Children.Add(a1); dp.Children.Add(a2); txt = dp; }
                    else { var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; sp.Children.Add(a1); sp.Children.Add(a2); txt = sp; }
                    Grid.SetColumn(txt, 2); g.Children.Add(txt);
                    if (showDur) { var dur = T(13, FontWeights.Normal, 140); dur.Text = Clock(item.Ms); dur.VerticalAlignment = VerticalAlignment.Center; dur.Margin = new Thickness(16, 0, 6, 0); Grid.SetColumn(dur, 3); g.Children.Add(dur); }
                    var row = new Border { Child = g, Padding = new Thickness(10, compact ? 6 : 9, 14, compact ? 6 : 9), Background = Brushes.Transparent, Cursor = Cursors.Hand, BorderBrush = W(14), BorderThickness = new Thickness(0, n == 0 ? 0 : 1, 0, 0) };
                    row.MouseEnter += (_, __) => row.Background = W(12); row.MouseLeave += (_, __) => row.Background = Brushes.Transparent;
                    row.MouseLeftButtonUp += async (_, __) => { var e = liked ? await Spotify.PlayList(uris.Skip(at)) : await Spotify.PlayContext(pl.Uri, item.Uri); Toast(e ?? $"Playing {item.Name}"); };
                    var menu = new ContextMenu(); var q = new MenuItem { Header = "Add to queue (plays next)" };
                    q.Click += async (_, __) => { var e = await Spotify.AddToQueue(item.Uri); Toast(e ?? $"Added {item.Name} to the queue"); };
                    menu.Items.Add(q); row.ContextMenu = menu;
                    list.Children.Add(row);
                }
                drawn = end;
            }
            More(); _libMore = More;
            _libBody.Children.Add(group);
            for (int offset = step; offset < totalSongs && offset < 20000; offset += step)
            {
                var more = await Page(offset);
                if (_libOpen != pl.Uri || ticket != _libTicket) return;
                if (more == null) break;
                items.AddRange(more); uris.AddRange(more.Select(x => x.Uri)); _libMore = More; Meta(false);
                if (more.Count == 0 && offset + step >= totalSongs) break;
            }
            Meta(true);
        }
    }
}
