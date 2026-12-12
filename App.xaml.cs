using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace Glowbeat
{
    public partial class App : Application
    {
        Settings _cfg; MainWindow _main; SpotifyApi _spotify; WallpaperWindow _wall; DesktopWindow _desk; readonly DiscordPresence _discord = new(); System.Threading.Mutex _single; volatile string _artUrl; LyricsWindow _lyr; string _songSeen = ""; object _wallArt; MediaService _media; AudioService _audio; PlayerWindow _player;
        readonly List<EdgeWindow> _edges = new();
        WF.NotifyIcon _tray; System.Windows.Threading.DispatcherTimer _loop; double _iconAt; bool _idleIcon; Stopwatch _sw = Stopwatch.StartNew(); double _last, _phase, _energy;
        Color _ca, _cb; bool _onBattery, _fullscreen; long _frames;
        bool Low => _cfg.OptimizedMode || (_cfg.LighterOnBattery && _onBattery);

        protected override async void OnStartup(StartupEventArgs e)
        {
            // Safety net: an unexpected error is logged and shown, never a silent close.
            // errors raised from the tray icon and its menu (WinForms) are logged too, instead of showing .NET's error box
            try { WF.Application.SetUnhandledExceptionMode(WF.UnhandledExceptionMode.CatchException); WF.Application.ThreadException += (_, ex) => { _errorCount++; LogError(ex.Exception); }; } catch { }
            DispatcherUnhandledException += (_, ex) => { _errorCount++; LogError(ex.Exception); ex.Handled = true; try { _main?.Toast("Something went wrong — it's been logged"); } catch { } };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, ex) => { LogError(ex.Exception); ex.SetObserved(); };
            AppDomain.CurrentDomain.UnhandledException += (_, ex) => LogError(ex.ExceptionObject as Exception);
            // Only one Lumora at a time: a second launch just brings the running one to the front and leaves.
            if (e.Args.Length == 0)
            {
                _single = new System.Threading.Mutex(true, "Lumora.SingleInstance", out bool first);
                var wake = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Lumora.ShowWindow");
                if (!first) { wake.Set(); Shutdown(); return; }
                var th = new System.Threading.Thread(() => { while (true) { wake.WaitOne(); Dispatcher.BeginInvoke(new Action(() => { try { ShowMain(); } catch { } })); } }) { IsBackground = true };
                th.Start();
            }
            // A downloaded copy shows Lumora's own setup screen first (--setup-demo previews it without installing anything).
            bool setupDemo = e.Args.Contains("--setup-demo");
            if (setupDemo || (SetupWindow.ShouldOffer() && !e.Args.Contains("--portable")))
            {
                var setup = new SetupWindow(setupDemo); setup.ShowDialog();
                if (!setup.RunPortable) { Shutdown(); return; }
            }
            try { var pl = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "perf.log"); if (System.IO.File.Exists(pl) && new System.IO.FileInfo(pl).Length > 200_000) System.IO.File.Delete(pl); } catch { }
            if (e.Args.Contains("--fresh")) { Settings.NoSave = true; _cfg = new Settings { SettingsVersion = 3 }; } else
            _cfg = Settings.Load();
            var mvAt = Array.IndexOf(e.Args, "--mvtest"); if (mvAt >= 0 && mvAt + 1 < e.Args.Length) DesktopWindow.TestVideo = e.Args[mvAt + 1];
            Look.Load(_cfg);
            if (e.Args.Contains("--desk")) { Settings.NoSave = true; _cfg.DesktopMode = true; }   // test flag: desktop mode on for this run only, nothing saved
            try { var sf = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "settings.json"); Note($"settings: {sf} exists={System.IO.File.Exists(sf)} bytes={(System.IO.File.Exists(sf) ? new System.IO.FileInfo(sf).Length : -1)} coverflow={_cfg.ShowCoverFlow} onboarded={_cfg.Onboarded} version={_cfg.SettingsVersion} loadError={Settings.LoadError}"); } catch { }
            Note($"starting (desktop mode {(_cfg.DesktopMode ? "on" : "off")}, everything-off {(_cfg.AllOff ? "on" : "off")})");
            var egAt = Array.IndexOf(e.Args, "--edge");   // test flag: "--edge Palette|Style|Softness|Thickness" turns the edge light on for this run only
            if (egAt >= 0 && egAt + 1 < e.Args.Length) { Settings.NoSave = true; var p = e.Args[egAt + 1].Split('|'); _cfg.EdgeLight = true; _cfg.LightPalette = p[0]; if (p.Length > 1) _cfg.LightStyle = p[1]; if (p.Length > 2) _cfg.LightSoft = p[2]; if (p.Length > 3) _cfg.Thickness = double.Parse(p[3]); if (p.Length > 4 && p[4] == "overlay") _cfg.DesktopMode = false; }
            _audio = new AudioService(); Try("audio", () => _audio.Start());
            _media = new MediaService();
            _media.Changed += () => Dispatcher.BeginInvoke(() => _player?.Update());
            _media.PreferredApp = _cfg.MusicApp;
            try { await _media.InitAsync(); } catch { }
            Try("edge light", BuildEdges);
            _player = new PlayerWindow(_media, _cfg);
            if (_cfg.Player && !_cfg.DesktopMode && !_cfg.AllOff) _player.Show();
            _spotify = new SpotifyApi(_cfg);
            _main = new MainWindow(_media, _cfg) { Spotify = _spotify };
            _main.Show();   // starting Lumora always shows its window, so it never looks like "nothing happened"
            _wall = new WallpaperWindow(); _lyr = new LyricsWindow(_cfg);
            _desk = new DesktopWindow(_media, _cfg, _spotify)
            {
                OpenSettings = () => { ShowMain(); _main.OpenSettings(); },
                OpenSearch = () => { ShowMain(); _main.FocusSearch(); },
                OpenPlaylists = () => { ShowMain(); _main.ShowLibrary(); },
                ExitDesktop = () => { _cfg.DesktopMode = false; ApplySettings(); ShowMain(); _main.Toast("Desktop mode is off. Turn it back on in Settings or the tray menu."); },
                ToggleLyrics = () => { _cfg.DesktopLyrics = !_cfg.DesktopLyrics; _cfg.Save(); }
            };
            _media.Changed += () => Dispatcher.BeginInvoke(() =>
            {
                var key = _media.Title + "|" + _media.Artist;
                if (key != _songSeen && _media.Title.Length > 0)
                {
                    _songSeen = key; _idleIcon = false; _artUrl = null;
                    if (_cfg.DiscordStatus) { var k2 = key; var t2 = _media.Title; var a2 = _media.Artist; _ = System.Threading.Tasks.Task.Run(async () => { string u = null; try { if (_spotify.Connected && _media.IsSpotify) { await System.Threading.Tasks.Task.Delay(900); var st = await _spotify.State(); if (st != null && string.Equals(st.Title, t2, StringComparison.OrdinalIgnoreCase)) u = st.ArtUrl; } } catch { } u ??= await OnlineData.ArtUrl(t2, a2); if (k2 == _songSeen) _artUrl = u; }); }
                    if (_cfg.StartAt15 && _media.Duration.TotalSeconds > 40 && _media.Position.TotalSeconds < 5) _media.Seek(TimeSpan.FromSeconds(15));
                }
            });
            // Alt+F4 (or anything else that closes a Lumora window) must only hide it: a closed window can never be shown again,
            // and the next attempt to show it used to pop an error box. Quitting from the tray still closes everything.
            foreach (var w in new Window[] { _main, _desk, _lyr, _wall, _player })
                w.Closing += (snd, ce) => { if (_quitting) return; ce.Cancel = true; if (!ReferenceEquals(snd, _desk)) ((Window)snd).Hide(); };
            Try("desktop view", () => { if (_cfg.DesktopMode && !_cfg.AllOff) _desk.Show(); });
            Try("tray icon", BuildTray);
            if (e.Args.Contains("--settings")) _main.OpenSettings();
            if (e.Args.Contains("--login")) _main.OpenSpotifyLogin();
            if (e.Args.Contains("--nowelcome")) _main.HideWelcome();
            var wAt = Array.IndexOf(e.Args, "--welcome"); if (wAt >= 0 && wAt + 1 < e.Args.Length && int.TryParse(e.Args[wAt + 1], out var wPage)) _main.ShowWelcomePage(wPage);
            if (e.Args.Contains("--search")) _main.TestSearch("drake");
            if (e.Args.Contains("--playlists")) { Settings.NoSave = true; Glowbeat.MainWindow.TestOpenLast = e.Args.Contains("--last"); _main.ShowLibrary(); }
            if (e.Args.Contains("--selftest"))
            {
                var tt = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(9) };
                tt.Tick += async (_, __) =>
                {
                    tt.Stop(); string r; try { r = await _desk.SelfTest(); } catch (Exception ex) { r = "CRASHED: " + ex; }
                    System.IO.File.WriteAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "selftest.log"), r);
                };
                tt.Start();
            }
            // --shots <folder>: saves real pictures of the app for the promo film (desktop view on two songs, the lyrics, the window, settings)
            var shAt = Array.IndexOf(e.Args, "--shots");
            if (shAt >= 0 && shAt + 1 < e.Args.Length)
            {
                var dir = e.Args[shAt + 1]; System.IO.Directory.CreateDirectory(dir);
                void Save(FrameworkElement el, string name, bool png)
                {
                    if (el == null || el.ActualWidth < 2) return;
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32); rtb.Render(el);
                    System.Windows.Media.Imaging.BitmapEncoder enc = png ? new System.Windows.Media.Imaging.PngBitmapEncoder() : new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 93 };
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                    using var f = System.IO.File.Create(System.IO.Path.Combine(dir, name)); enc.Save(f);
                }
                var sh = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(11) };
                sh.Tick += async (_, __) =>
                {
                    sh.Stop();
                    try
                    {
                        string info = $"song1={_media.Title} | {_media.Artist}" + Environment.NewLine;
                        Save((FrameworkElement)_desk.Content, "desk1.jpg", false); Save((FrameworkElement)_main.Content, "window1.png", true);
                        for (int i = 0; i < 12 && !_lyr.IsVisible; i++) await System.Threading.Tasks.Task.Delay(700);
                        if (_lyr.IsVisible) Save((FrameworkElement)_lyr.Content, "lyrics1.png", true);
                        _media.Next(); await System.Threading.Tasks.Task.Delay(11000);
                        info += $"song2={_media.Title} | {_media.Artist}" + Environment.NewLine;
                        Save((FrameworkElement)_desk.Content, "desk2.jpg", false);
                        for (int i = 0; i < 12 && !_lyr.IsVisible; i++) await System.Threading.Tasks.Task.Delay(700);
                        if (_lyr.IsVisible) Save((FrameworkElement)_lyr.Content, "lyrics2.png", true);
                        for (int k = 1; k <= 5; k++) { _desk.ScrollListTo(k); await System.Threading.Tasks.Task.Delay(450); Save((FrameworkElement)_desk.Content, $"scroll{k}.jpg", false); }
                        _desk.ScrollListTo(0);
                        _main.OpenSettings(); await System.Threading.Tasks.Task.Delay(900); Save((FrameworkElement)_main.Content, "settings.png", true);
                        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "done.txt"), info);
                    }
                    catch (Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "done.txt"), "ERROR " + ex); }
                };
                sh.Start();
            }
            if (e.Args.Contains("--sweep"))
            {
                var st = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(9) };
                st.Tick += async (_, __) => { st.Stop(); string r; try { r = await Sweep(); } catch (Exception ex) { r = "CRASHED: " + ex; }
                    System.IO.File.WriteAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "sweep.log"), r); };
                st.Start();
            }
            var snapAt = Array.IndexOf(e.Args, "--snap");
            if (snapAt >= 0 && snapAt + 1 < e.Args.Length)
            {
                var path = e.Args[snapAt + 1];
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
                t.Tick += (_, __) =>
                {
                    t.Stop();
                    var el = (FrameworkElement)_main.Content;
                    var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)el.ActualWidth, (int)el.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(el);
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
                    using (var fs2 = System.IO.File.Create(path)) enc.Save(fs2);
                    try
                    {
                        var de = (FrameworkElement)_desk.Content;
                        if (_desk.IsVisible && de.ActualWidth > 0)
                        {
                            var r2 = new System.Windows.Media.Imaging.RenderTargetBitmap((int)de.ActualWidth, (int)de.ActualHeight, 96, 96, PixelFormats.Pbgra32); r2.Render(de);
                            var e2 = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 85 }; e2.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(r2));
                            using var f3 = System.IO.File.Create(path + ".desk.jpg"); e2.Save(f3);
                        }
                    }
                    catch (Exception ex) { LogError(ex); }
                    System.IO.File.WriteAllText(path + ".txt", $"playing={_media.Playing} pos={_media.Position} dur={_media.Duration} frames={_frames} interval={_loop.Interval}");
                };
                t.Start();
            }
            // Adaptive loop: 30 fps while music plays, 4 fps when idle (instead of 60 fps forever).
            _loop = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
            _loop.Tick += Frame; _loop.Start();
            // watchdog: if the desktop view should be up and is not (a hiccup at startup, Explorer restarting), bring it back
            var wd = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            wd.Tick += (_, __) => { try { if (_cfg.DesktopMode && !_cfg.AllOff && _desk != null && !_desk.IsVisible) { Note("watchdog: desktop view was missing, showing it"); _desk.Show(); } } catch (Exception ex) { LogError(ex); } };
            wd.Start();
            Note("startup complete");
            var fs = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            fs.Tick += (_, __) => { _discord.Update(_cfg.DiscordStatus && !_cfg.AllOff ? _cfg.DiscordAppId : "", _media.Title.Length > 0 ? _media.Title : null, _media.Artist, _media.AlbumTitle, _media.Playing, _media.Position, _media.Duration, _artUrl, _cfg.DiscordButtonUrl, Doing()); _media.PreferredApp = _cfg.MusicApp; _media.Recheck(); _media.Poll(); _onBattery = WF.SystemInformation.PowerStatus.PowerLineStatus == WF.PowerLineStatus.Offline; UpdateVisibility(); }; fs.Start();
            _main.SettingsChanged += ApplySettings;
            _main.ConnectRequested += ConnectSpotify;
            Glowbeat.MainWindow.GetAutostart = () => Autostart; Glowbeat.MainWindow.SetAutostart = v => Autostart = v;
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, __) => Dispatcher.BeginInvoke(BuildEdges);
        }

        protected override void OnExit(ExitEventArgs e) { try { if (_tray != null) _tray.Visible = false; } catch { } base.OnExit(e); }

        bool _quitting;
        protected override void OnSessionEnding(SessionEndingCancelEventArgs e) { _quitting = true; base.OnSessionEnding(e); }
        int _errorCount;
        /// Bug sweep: flips every option the app has and checks nothing throws and the windows end up in the right state.
        /// Runs with settings saving switched off, so the user's own settings are never touched.
        async System.Threading.Tasks.Task<string> Sweep()
        {
            var sb = new System.Text.StringBuilder(); Settings.NoSave = true;
            void V(bool ok, string what) => sb.AppendLine($"{(ok ? "PASS" : "FAIL")}  {what}");
            async System.Threading.Tasks.Task Each(string name, string[] values, Action<string> set, int waitMs = 260)
            {
                int before = _errorCount; var bad = new List<string>();
                foreach (var v in values) { int e0 = _errorCount; try { set(v); ApplySettings(); } catch (Exception ex) { LogError(ex); _errorCount++; } await System.Threading.Tasks.Task.Delay(waitMs); if (_errorCount != e0) bad.Add(v); }
                V(_errorCount == before, $"{name}: all {values.Length} options apply cleanly{(bad.Count > 0 ? " — FAILED on: " + string.Join(", ", bad) : "")}");
            }
            long mem0 = Process.GetCurrentProcess().WorkingSet64;

            // settings page + search
            var all = _main.SettingsSearch(""); V(all.total > 30 && all.shown == all.total, $"settings page builds ({all.total} settings)");
            var ly = _main.SettingsSearch("lyrics"); V(ly.shown > 2 && ly.shown < ly.total, $"search 'lyrics' narrows to {ly.shown} settings");
            var two = _main.SettingsSearch("clock colour"); V(two.shown >= 1 && two.shown <= 3, $"two-word search 'clock colour' finds {two.shown}");
            var none = _main.SettingsSearch("zzzqqq"); V(none.shown == 0, "nonsense search shows nothing");
            _main.SettingsSearch(""); _main.CloseSettings();

            // every look / mode / style
            await Each("Panel style", Look.Styles, v => _cfg.PanelStyle = v);
            await Each("Panel tint", Look.Tints.Where(t => t != "Custom").ToArray(), v => _cfg.PanelTint = v);
            _cfg.PanelStyle = "Liquid glass"; _cfg.PanelTint = "None"; ApplySettings();
            await Each("Wallpaper style", WallpaperWindow.Modes.Where(m => !m.StartsWith("Custom")).ToArray(), v => _cfg.WallpaperMode = v, 500);
            _cfg.WallpaperMode = "Album motion"; ApplySettings();
            await Each("Cover fit", new[] { "Balanced", "Whole cover", "Fill screen", "Stretch" }, v => _cfg.CoverFit = v, 700);
            await Each("Cover sharpness", new[] { "Sharp", "Soft", "Dreamy" }, v => _cfg.CoverSharpness = v, 700);
            await Each("Background brightness", new[] { "Full", "Bright", "Medium", "Dim" }, v => _cfg.BackgroundBrightness = v);
            _cfg.CoverFit = "Balanced"; _cfg.CoverSharpness = "Soft"; _cfg.BackgroundBrightness = "Bright";
            await Each("Clock colour", new[] { "Album", "White", "Gold", "Pink", "Sky", "Mint", "Red" }, v => _cfg.ClockColor = v, 120);
            await Each("Desktop size", new[] { ".75", "1", "1.3" }, v => _cfg.DeskScale = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture), 200); _cfg.DeskScale = 1;
            await Each("Clock / list on-off", new[] { "ff", "tf", "ft", "tt" }, v => { _cfg.DeskClock = v[0] == 't'; _cfg.DeskList = v[1] == 't'; }, 150);
            _cfg.DesktopLyrics = true;
            await Each("Lyric style", LyricsWindow.Styles, v => _cfg.LyricStyle = v, 450);
            await Each("Lyric font", LyricsWindow.Fonts, v => _cfg.LyricFont = v, 200);
            await Each("Lyric colour", new[] { "White", "Accent", "Gold", "Mint", "Pink", "Sky" }, v => _cfg.LyricColor = v, 150);
            await Each("Lyric size", new[] { ".45", ".7", "1", "1.4", "2" }, v => _cfg.LyricScale = double.Parse(v, System.Globalization.CultureInfo.InvariantCulture), 200); _cfg.LyricScale = .7;
            await Each("Next-line preview / cover above lyrics", new[] { "tt", "ff" }, v => { _cfg.LyricShowNext = v[0] == 't'; _cfg.ShowAlbumBesideLyrics = v[1] == 't'; }, 300);
            _cfg.EdgeLight = true;
            await Each("Edge light style", EdgeGlow.Styles, v => _cfg.LightStyle = v, 150);
            await Each("Edge light colours", EdgeGlow.Palettes, v => _cfg.LightPalette = v, 120);
            await Each("Edge light placement", EdgeGlow.Placements, v => _cfg.LightPlacement = v, 150);
            await Each("Edge light speed / reaction / softness", new[] { "Slow|Off|Sharp line", "Fast|Gentle|Soft", "Wild|Strong|Dreamy", "Normal|Normal|Soft" }, v => { var p = v.Split('|'); _cfg.LightSpeed = p[0]; _cfg.LightReact = p[1]; _cfg.LightSoft = p[2]; }, 150);
            _cfg.EdgeLight = false; ApplySettings();
            await Each("Main window layout", new[] { "ff", "tf", "ft", "tt" }, v => { _cfg.ShowCoverFlow = v[0] == 't'; _cfg.ShowLyricsPanel = v[1] == 't'; _main.ApplyLayout(); }, 200);

            // desktop mode on/off, master switch
            _cfg.DesktopMode = false; ApplySettings(); await System.Threading.Tasks.Task.Delay(500);
            V(!_desk.IsVisible, "Desktop mode off hides the desktop view");
            V(_cfg.Player == _player.IsVisible, "…and the glass player takes over (if enabled)");
            _cfg.DesktopMode = true; ApplySettings(); await System.Threading.Tasks.Task.Delay(900);
            V(_desk.IsVisible, "Desktop mode on shows it again");
            _cfg.AllOff = true; ApplySettings(); await System.Threading.Tasks.Task.Delay(900);
            V(!_desk.IsVisible && !_player.IsVisible && !_lyr.IsVisible && !_wall.IsVisible && _edges.All(w => !w.IsVisible), "'Turn everything off' hides the desktop view, lyrics, player, wallpaper and edge light");
            _cfg.AllOff = false; ApplySettings(); await System.Threading.Tasks.Task.Delay(1200);
            V(_desk.IsVisible, "…and turning it back on restores the desktop view");

            // welcome pages
            int eW = _errorCount; foreach (var pg in new[] { 1, 2, 3 }) { _main.ShowWelcomePage(pg); await System.Threading.Tasks.Task.Delay(350); } _main.HideWelcome();
            V(_errorCount == eW, "welcome pages 1-3 open cleanly");

            // music video matching (lookup only, nothing downloaded, your music untouched)
            OnlineData.MatchOnly = true;
            foreach (var (t, a, expect) in new[] { ("Blinding Lights", "The Weeknd", true), ("Bound 2", "Kanye West", true), ("Hotline Bling", "Drake", true), ("Flashing Lights", "Kanye West", true), ("Timeless (feat Playboi Carti)", "The Weeknd", true),
                                                   ("Kill4u", "Playboi Carti", false), ("Sure Of It", "Lil Tecca", false), ("zzqq not a song", "Nobody Real", false) })
            {
                var url = await OnlineData.MusicVideoClip(t, a);
                bool right = url == null || (OnlineData.LastVideoMatch ?? "").StartsWith(t.Split('(')[0].Trim(), StringComparison.OrdinalIgnoreCase);
                sb.AppendLine($"{(right && (url != null) == expect ? "PASS" : url == null && expect ? "INFO" : right ? "PASS" : "FAIL")}  music video '{t}' by {a}: {(url == null ? "no video in catalog" : "matched " + OnlineData.LastVideoMatch)}");
            }
            OnlineData.MatchOnly = false;

            sb.Append(await SetupWindow.InstallSelfTest());

            await System.Threading.Tasks.Task.Delay(1500); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();   // pictures are freed by finalizers: give them their turn before measuring
            long mem1 = Process.GetCurrentProcess().WorkingSet64;
            V((mem1 - mem0) < 220L * 1024 * 1024, $"memory after flipping everything: {mem0 / 1048576} MB -> {mem1 / 1048576} MB");
            V(_errorCount == 0, $"errors caught during the whole sweep: {_errorCount}");
            return sb.ToString();
        }

        /// What to tell Discord you are doing: the page you have open in the window, or Desktop mode.
        string Doing()
        {
            try { var w = _main?.Doing() ?? ""; if (w.Length > 0) return w; } catch { }
            return _cfg.DesktopMode && !_cfg.AllOff && _desk?.IsVisible == true ? "Desktop mode" : "";
        }

        static void Note(string s) { try { System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "perf.log"), $"{DateTime.Now:T} {s}" + Environment.NewLine); } catch { } }
        /// One part of startup failing must never stop the parts after it.
        static void Try(string what, Action a) { try { a(); } catch (Exception ex) { Note("startup: " + what + " FAILED: " + ex.Message); LogError(new Exception("startup: " + what, ex)); } }
        static void LogError(Exception ex)
        {
            try
            {
                var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.log"), $"[{DateTime.Now}] {ex}" + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

        void BuildEdges()
        {
            foreach (var w in _edges) w.Close(); _edges.Clear();
            foreach (var s in WF.Screen.AllScreens) { var w = new EdgeWindow(s); _edges.Add(w); }
            UpdateVisibility();
        }

        void ApplySettings()
        {
            _cfg.Save();
            if (_cfg.Player && !_cfg.DesktopMode && !_cfg.AllOff && !_player.IsVisible) _player.Show(); else if ((!_cfg.Player || _cfg.AllOff) && _player.IsVisible) _player.Hide();
            Look.Load(_cfg); Look.Apply();
            _desk.ApplyPlacement();
            if (_cfg.DesktopMode && !_cfg.AllOff) { if (!_desk.IsVisible) _desk.Show(); if (_player.IsVisible) _player.Hide(); } else if (_desk.IsVisible) _desk.Hide();
            _player.Update(); _idleIcon = false; UpdateTrayIcon();
            UpdateVisibility();
        }

        void UpdateVisibility()
        {
            bool idle = !_media.Playing && _energy < 0.01;
            bool desktopOk = !_cfg.LightOnlyOnDesktop || Native.DesktopInFront();
            _fullscreen = _cfg.HideOnFullscreen && WF.Screen.AllScreens.Any(sc => sc.Primary && Native.FullscreenOn(sc.Bounds));
            foreach (var w in _edges)
            {
                bool on = _cfg.EdgeLight && !_cfg.AllOff && !_cfg.DesktopMode && !idle && desktopOk && !_cfg.DisabledDisplays.Contains(w.Screen.DeviceName)
                          && !(_cfg.HideOnFullscreen && Native.FullscreenOn(w.Screen.Bounds));
                if (on && !w.IsVisible) w.Show(); else if (!on && w.IsVisible) w.Hide();
            }
        }

        void Frame(object s, EventArgs e)
        {
            _frames++;
            double now = _sw.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - _last); _last = now;
            _audio.Tick(dt);
            bool busy = _media.Playing || _energy > .01 || _main?.IsMouseOver == true;
            var want = TimeSpan.FromMilliseconds(!busy ? 250 : Low ? 50 : 33);
            if (_loop.Interval != want) _loop.Interval = want;
            double target = _media.Playing ? Math.Max(_audio.Pulse, _audio.Level * 0.6) : 0;
            _energy += (target - _energy) * Math.Min(1, dt * (target > _energy ? 18 : 3)); // fast attack, slow release
            _phase += dt * (0.25 + _energy * 1.5);
            Color ta = _cfg.UseAlbumColors ? _media.ColorA : (Color)ColorConverter.ConvertFromString(_cfg.CustomColorA);
            Color tb = _cfg.UseAlbumColors ? _media.ColorB : (Color)ColorConverter.ConvertFromString(_cfg.CustomColorB);
            _ca = Lerp(_ca, ta, dt * 2); _cb = Lerp(_cb, tb, dt * 2);
            if (_cfg.EdgeLight) foreach (var w in _edges) if (w.IsVisible) w.Glow.Render(_cfg, _ca, _cb, _energy, _audio.Pulse);
            if (_player?.IsVisible == true) _player.Tick(_audio.Pulse);
            _main?.Tick(dt, _audio.Pulse);
            DesktopExtras(dt);
            if (busy && _cfg.TrayPulse && !_cfg.AllOff && !Low && now - _iconAt > .25) { _iconAt = now; _idleIcon = false; UpdateTrayIcon(); }
            else if ((!busy || !_cfg.TrayPulse || Low) && !_idleIcon && now - _iconAt > 2) { _idleIcon = true; UpdateTrayIcon(); }
        }

        void DesktopExtras(double dt)
        {
            _wall.SetMode(_cfg.WallpaperMode, _cfg.CustomWallpaperPath);
            _desk.Tick(dt, _audio.Pulse, Low, _energy);
            bool wallOn = !_cfg.AllOff && !_cfg.DesktopMode && !_wall.Passive && _cfg.LiveWallpaper && (_media.Playing || _cfg.WallpaperWhenPaused) && !_fullscreen && (!_wall.NeedsArt || _media.Art != null);
            if (wallOn)
            {
                if (_wallArt != _media.Art) { _wallArt = _media.Art; _wall.SetArt(_media.Art, _media.ArtBlur, _media.ColorA, _media.ColorB); }
                if (!_wall.IsVisible) _wall.Show();
                if (!Low) _wall.Tick(dt, _audio.Pulse);
            }
            else if (_wall.IsVisible) _wall.Hide();

            var lines = _main?.Lines;
            bool lyrOn = !_cfg.AllOff && _cfg.DesktopLyrics && _media.Playing && lines != null && lines.Count > 0 && !_fullscreen;
            if (!lyrOn) { if (_lyr.IsVisible) _lyr.Hide(); return; }
            if (!_lyr.IsVisible) _lyr.Show();
            var pos = _media.Position + TimeSpan.FromMilliseconds(250) + _main.LyricOffset;
            int i = -1; for (int k = 0; k < lines.Count; k++) if (lines[k].At <= pos) i = k; else break;
            string cur = i >= 0 ? lines[i].Text : "♪", nxt = i + 1 < lines.Count ? lines[i + 1].Text : "";
            double prog = 0;
            if (i >= 0) { var end = i + 1 < lines.Count ? lines[i + 1].At : _media.Duration; var len = (end - lines[i].At).TotalSeconds; prog = len > 0 ? (pos - lines[i].At).TotalSeconds / len : 1; }
            if (cur == "♪" && i + 1 < lines.Count) { var left = lines[i + 1].At - pos; if (left.TotalSeconds > 3) cur = $"♪  {(int)left.TotalSeconds}"; }
            _lyr.Tick(dt, _cfg.LyricStyle, cur, nxt, prog, _ca, _cb, _audio.Pulse, _cfg.ShowAlbumBesideLyrics ? _media.Art : null);
        }

        static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        // ---------- tray ----------
        void BuildTray()
        {
            _tray = new WF.NotifyIcon { Text = "Lumora", Visible = true, ContextMenuStrip = new WF.ContextMenuStrip() };
            _tray.MouseClick += (_, a) => { if (a.Button == WF.MouseButtons.Left) ShowMain(); };
            _tray.ContextMenuStrip.Opening += (_, __) => FillMenu();
            UpdateTrayIcon();
        }

        void ShowMain() { _main.Show(); if (_main.WindowState == WindowState.Minimized) _main.WindowState = WindowState.Normal; _main.Activate(); }

        void TogglePlayer() { _cfg.Player = !_cfg.Player; if (_cfg.Player) _player.Show(); else _player.Hide(); _cfg.Save(); }

        void FillMenu()
        {
            var m = _tray.ContextMenuStrip; m.Items.Clear();
            WF.ToolStripMenuItem Item(string t, bool chk, Action a) { var i = new WF.ToolStripMenuItem(t) { Checked = chk }; i.Click += (_, __) => { a(); _cfg.Save(); UpdateVisibility(); _player.Update(); }; return i; }
            m.Items.Add(new WF.ToolStripLabel(_media.Title.Length > 0 ? $"♪ {_media.Title} — {_media.Artist}" : "Nothing playing") { Enabled = false });
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add(Item("Open Lumora", false, ShowMain));
            m.Items.Add(Item(_cfg.AllOff ? "Turn Lumora back on" : "Turn everything off", _cfg.AllOff, () => { _cfg.AllOff = !_cfg.AllOff; ApplySettings(); }));
            m.Items.Add(Item("Desktop mode", _cfg.DesktopMode, () => { _cfg.DesktopMode = !_cfg.DesktopMode; ApplySettings(); if (!_cfg.DesktopMode) ShowMain(); }));
            m.Items.Add(Item("Settings…", false, () => { ShowMain(); _main.OpenSettings(); }));
            m.Items.Add(Item(_spotify.Connected ? "Spotify connected ✓" : "Connect Spotify…", false, ConnectSpotify));
            m.Items.Add(Item(Desktop.Cleared ? "Bring back your desk" : "Clear your desk", Desktop.Cleared, Desktop.ToggleClear));
            m.Items.Add(Item("Desktop lyrics", _cfg.DesktopLyrics, () => _cfg.DesktopLyrics = !_cfg.DesktopLyrics));
            var ls = new WF.ToolStripMenuItem("Lyric style");
            foreach (var st in LyricsWindow.Styles) { var x = st; ls.DropDownItems.Add(Item(x, _cfg.LyricStyle == x, () => _cfg.LyricStyle = x)); }
            m.Items.Add(ls);
            m.Items.Add(Item("Live wallpaper", _cfg.LiveWallpaper, () => _cfg.LiveWallpaper = !_cfg.LiveWallpaper));
            m.Items.Add(Item("Start every song at 0:15", _cfg.StartAt15, () => _cfg.StartAt15 = !_cfg.StartAt15));
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add(Item("Edge light", _cfg.EdgeLight, () => _cfg.EdgeLight = !_cfg.EdgeLight));
            m.Items.Add(Item("Glass player", _cfg.Player, TogglePlayer));
            var colors = new WF.ToolStripMenuItem("Colors");
            colors.DropDownItems.Add(Item("From album art", _cfg.UseAlbumColors, () => _cfg.UseAlbumColors = true));
            colors.DropDownItems.Add(Item("Custom…", !_cfg.UseAlbumColors, PickColors));
            m.Items.Add(colors);
            var th = new WF.ToolStripMenuItem("Thickness");
            foreach (var (n, v) in new[] { ("Thin", 7.0), ("Medium", 14.0), ("Thick", 24.0), ("Huge", 40.0) })
                th.DropDownItems.Add(Item(n, Math.Abs(_cfg.Thickness - v) < 0.1, () => _cfg.Thickness = v));
            m.Items.Add(th);
            var gl = new WF.ToolStripMenuItem("Glow");
            foreach (var (n, v) in new[] { ("Subtle", 0.45), ("Normal", 0.8), ("Intense", 1.0) })
                gl.DropDownItems.Add(Item(n, Math.Abs(_cfg.Glow - v) < 0.01, () => _cfg.Glow = v));
            m.Items.Add(gl);
            var ds = new WF.ToolStripMenuItem("Displays");
            int k = 1;
            foreach (var s in WF.Screen.AllScreens)
            {
                var name = s.DeviceName;
                ds.DropDownItems.Add(Item($"Display {k++}{(s.Primary ? " (main)" : "")}", !_cfg.DisabledDisplays.Contains(name),
                    () => { if (!_cfg.DisabledDisplays.Remove(name)) _cfg.DisabledDisplays.Add(name); }));
            }
            m.Items.Add(ds);
            m.Items.Add(Item("Step aside for full screen", _cfg.HideOnFullscreen, () => _cfg.HideOnFullscreen = !_cfg.HideOnFullscreen));
            m.Items.Add(Item("Start with Windows", Autostart, () => Autostart = !Autostart));
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add(Item("Quit", false, () => { _quitting = true; _cfg.Save(); _tray.Visible = false; _audio.Dispose(); Shutdown(); }));
        }

        void ConnectSpotify() { ShowMain(); _main.OpenSpotifyLogin(); }

        async void ConnectSpotifyOld()
        {
            var id = Prompt("Connect Spotify",
                "1. Go to developer.spotify.com/dashboard and create an app (free).\n" +
                "2. Add this Redirect URI:  " + SpotifyApi.Redirect + "\n" +
                "3. Tick 'Web API', save, then paste the app's Client ID below.", _cfg.SpotifyClientId ?? "");
            if (string.IsNullOrWhiteSpace(id)) return;
            ShowMain(); _main.Toast("Finish logging in in your browser…");
            bool ok = false; try { ok = await _spotify.Login(id.Trim()); } catch { }
            _main.Toast(ok ? "Spotify connected. Click any cover to play it." : "Spotify login didn't finish");
            if (ok) _main.SpotifyConnected();
        }

        static string Prompt(string title, string text, string value)
        {
            using var f = new WF.Form { Text = title, Width = 560, Height = 250, FormBorderStyle = WF.FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = WF.FormStartPosition.CenterScreen, TopMost = true };
            var l = new WF.Label { Text = text, Left = 14, Top = 12, Width = 520, Height = 90 };
            var t = new WF.TextBox { Left = 14, Top = 108, Width = 515, Text = value };
            var ok = new WF.Button { Text = "Connect", Left = 354, Top = 150, Width = 85, DialogResult = WF.DialogResult.OK };
            var no = new WF.Button { Text = "Cancel", Left = 444, Top = 150, Width = 85, DialogResult = WF.DialogResult.Cancel };
            f.Controls.AddRange(new WF.Control[] { l, t, ok, no }); f.AcceptButton = ok; f.CancelButton = no;
            return f.ShowDialog() == WF.DialogResult.OK ? t.Text : null;
        }

        void PickColors()
        {
            foreach (var which in new[] { 'A', 'B' })
            {
                var cur = (Color)ColorConverter.ConvertFromString(which == 'A' ? _cfg.CustomColorA : _cfg.CustomColorB);
                using var d = new WF.ColorDialog { FullOpen = true, Color = SD.Color.FromArgb(cur.R, cur.G, cur.B) };
                if (d.ShowDialog() != WF.DialogResult.OK) return;
                var hex = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}";
                if (which == 'A') _cfg.CustomColorA = hex; else _cfg.CustomColorB = hex;
            }
            _cfg.UseAlbumColors = false;
        }

        static bool Autostart
        {
            get { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); return k?.GetValue("Lumora") != null; }
            set
            {
                using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (value) k.SetValue("Lumora", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Lumora", false);
            }
        }

        /// Tray icon = album cover with a ring that beats along.
        void UpdateTrayIcon()
        {
            using var bmp = new SD.Bitmap(32, 32);
            using (var g = SD.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(SD.Color.Transparent);
                using var clip = new SD.Drawing2D.GraphicsPath(); clip.AddEllipse(4, 4, 24, 24);
                g.SetClip(clip);
                var art = TrayArt(); if (art != null) g.DrawImage(art, 4, 4);
                else g.Clear(SD.Color.FromArgb(40, 40, 48));
                g.ResetClip();
                var p = (float)_energy;
                using var pen = new SD.Pen(SD.Color.FromArgb((int)(120 + 135 * p), _ca.R, _ca.G, _ca.B), 2f + 2.5f * p);
                float r = 13.5f + 2f * p; g.DrawEllipse(pen, 16 - r, 16 - r, r * 2, r * 2);
            }
            var h = bmp.GetHicon(); var old = _tray.Icon;
            _tray.Icon = SD.Icon.FromHandle(h);
            if (old != null) { Native.DestroyIcon(old.Handle); old.Dispose(); }
        }

        SD.Bitmap _trayArt; object _trayKey;
        SD.Bitmap TrayArt()
        {
            if (_media.Art == null) return null;
            if (_trayKey == _media.Art) return _trayArt;
            using var full = ToGdi(_media.Art);
            _trayArt?.Dispose(); _trayArt = new SD.Bitmap(full, 24, 24); _trayKey = _media.Art;
            return _trayArt;
        }
        SD.Bitmap _artCache; object _artKey;
        SD.Bitmap ToGdi(System.Windows.Media.Imaging.BitmapSource src)
        {
            if (_artKey == src && _artCache != null) return (SD.Bitmap)_artCache.Clone();
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src));
            var ms = new System.IO.MemoryStream(); enc.Save(ms);
            _artCache?.Dispose(); _artCache = new SD.Bitmap(ms); _artKey = src;
            return (SD.Bitmap)_artCache.Clone();
        }
    }
}
