using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using WColor = System.Windows.Media.Color;

namespace Glowbeat
{
    /// Reads "now playing" from Windows' media session (Spotify, browsers, Apple Music, etc).
    public class MediaService
    {
        GlobalSystemMediaTransportControlsSessionManager _mgr;
        GlobalSystemMediaTransportControlsSession _s;

        public string Title { get; private set; } = "";
        public string Artist { get; private set; } = "";
        public string AlbumTitle { get; private set; } = "";
        public string Source { get; private set; } = "";
        public BitmapSource Art { get; private set; }
        /// 40px copy: stretched up it looks like a heavy blur, at ~zero GPU cost.
        public BitmapSource ArtBlur { get; private set; }
        /// 0 (black) .. 1 (white): how bright the current cover is overall. Used to keep text readable on top of it.
        public double ArtBrightness { get; private set; } = .3;
        public WColor ColorA { get; private set; } = WColor.FromRgb(255, 79, 216);
        public WColor ColorB { get; private set; } = WColor.FromRgb(79, 195, 255);
        public bool Playing { get; private set; }
        public TimeSpan Duration { get; private set; }
        TimeSpan _pos; DateTimeOffset _posAt;

        public event Action Changed;
        /// "Auto", "Spotify" or "Apple Music" (from Settings).
        public string PreferredApp = "Auto";
        static bool IsSpotifyId(string id) => id.Contains("spotify", StringComparison.OrdinalIgnoreCase);
        static bool IsAppleId(string id) => id.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase) || id.Contains("AppleInc.AppleMusic", StringComparison.OrdinalIgnoreCase) || id.Contains("iTunes", StringComparison.OrdinalIgnoreCase);
        public bool IsSpotify => IsSpotifyId(Source);
        public bool IsAppleMusic => IsAppleId(Source);
        public string AppName => IsAppleMusic ? "Apple Music" : "Spotify";
        /// Called once a second: notices when the other music app starts playing.
        public void Recheck() { try { if (_mgr != null) Attach(); } catch { } }

        public TimeSpan Position => Playing ? _pos + (DateTimeOffset.Now - _posAt) : _pos;

        public async Task InitAsync()
        {
            _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _mgr.CurrentSessionChanged += (_, __) => Attach();
            _mgr.SessionsChanged += (_, __) => Attach();
            Attach();
        }

        void Attach()
        {
            // Follow Spotify and/or Apple Music (never browsers or video players). In Auto, the one that is playing wins;
            // if neither is playing, stay with the one we already had so the display doesn't flip around.
            bool Is(GlobalSystemMediaTransportControlsSession x, string kind) { var id = x.SourceAppUserModelId ?? ""; return kind == "spotify" ? IsSpotifyId(id) : IsAppleId(id); }
            bool Playing(GlobalSystemMediaTransportControlsSession x) { try { return x.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; } catch { return false; } }
            var all = _mgr.GetSessions().Where(x => (PreferredApp != "Apple Music" && Is(x, "spotify")) || (PreferredApp != "Spotify" && Is(x, "apple"))).ToList();
            var cur = all.FirstOrDefault(Playing) ?? (_s != null && all.Any(x => x.SourceAppUserModelId == _s.SourceAppUserModelId) ? _s : all.FirstOrDefault());
            if (cur != null && _s != null && cur.SourceAppUserModelId == _s.SourceAppUserModelId) return;
            if (cur == _s) return;
            _s = cur;
            if (_s != null)
            {
                _s.MediaPropertiesChanged += async (_, __) => await RefreshProps();
                _s.PlaybackInfoChanged += (_, __) => RefreshPlayback();
                _s.TimelinePropertiesChanged += (_, __) => RefreshTimeline();
            }
            _ = RefreshAll();
        }

        async Task RefreshAll() { RefreshPlayback(); RefreshTimeline(); await RefreshProps(); }

        void RefreshPlayback()
        {
            var p = _s?.GetPlaybackInfo();
            Playing = p?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            Source = _s?.SourceAppUserModelId ?? "";
            Changed?.Invoke();
        }

        void RefreshTimeline()
        {
            var t = _s?.GetTimelineProperties();
            if (t == null) return;
            Duration = t.EndTime - t.StartTime;
            _pos = t.Position; _posAt = t.LastUpdatedTime;
            if (_posAt.Year < 2000) _posAt = DateTimeOffset.Now;
            Changed?.Invoke();
        }

        async Task RefreshProps()
        {
            try
            {
                if (_s == null) { Title = Artist = AlbumTitle = ""; Art = null; ArtBlur = null; Playing = false; Changed?.Invoke(); return; }
                var m = await _s.TryGetMediaPropertiesAsync();
                Title = m?.Title ?? ""; Artist = m?.Artist ?? ""; AlbumTitle = m?.AlbumTitle ?? "";
                // Apple Music on Windows reports the artist as "Artist — Album": split it back apart
                if (IsAppleId(_s.SourceAppUserModelId ?? ""))
                {
                    var parts = Artist.Split(new[] { " \u2014 ", " \u2013 " }, 2, StringSplitOptions.None);
                    if (parts.Length == 2) { Artist = parts[0].Trim(); if (AlbumTitle.Length == 0) AlbumTitle = parts[1].Trim(); }
                }
                Art = null; ArtBlur = null;
                if (m?.Thumbnail != null)
                {
                    using var ras = await m.Thumbnail.OpenReadAsync();
                    using var src = ras.AsStreamForRead();
                    var ms = new MemoryStream(); await src.CopyToAsync(ms); ms.Position = 0;
                    var bmp = new BitmapImage();
                    bmp.BeginInit(); bmp.DecodePixelWidth = 600; bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze();
                    Art = bmp;
                    ArtBlur = await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => MakeBlur(bmp));
                    (ColorA, ColorB) = Palette.Extract(bmp);
                    ArtBrightness = Palette.Brightness(bmp);
                }
            }
            catch { }
            Changed?.Invoke();
        }

        /// Cheap re-sync of the position (Spotify only pushes timeline updates occasionally).
        public void Poll()
        {
            try
            {
                var t = _s?.GetTimelineProperties(); if (t == null) return;
                if (t.LastUpdatedTime.Year > 2000 && t.LastUpdatedTime != _posAt) { _pos = t.Position; _posAt = t.LastUpdatedTime; Duration = t.EndTime - t.StartTime; }
            }
            catch { }
        }

        /// One real gaussian blur per song, baked into a small bitmap. Stretched up it stays silky, and costs nothing per frame.
        /// bleed = how far the picture extends past the frame so blurred edges stay solid (crops that much).
        /// bleed 0 keeps the ENTIRE image; its edges then fade out softly instead.
        public static BitmapSource MakeBlur(BitmapSource src, int n = 128, double radius = 17, int bleed = 40)
        {
            int w = n, h = Math.Max(8, (int)Math.Round(n * (double)src.PixelHeight / Math.Max(1, src.PixelWidth)));   // keeps the picture's own shape
            var img = new System.Windows.Controls.Image { Source = src, Width = w + bleed * 2, Height = h + bleed * 2, Stretch = Stretch.UniformToFill,
                Effect = new System.Windows.Media.Effects.BlurEffect { Radius = radius, KernelType = System.Windows.Media.Effects.KernelType.Gaussian } };
            var host = new System.Windows.Controls.Canvas { Width = w, Height = h, ClipToBounds = true };
            System.Windows.Controls.Canvas.SetLeft(img, -bleed); System.Windows.Controls.Canvas.SetTop(img, -bleed); host.Children.Add(img);
            host.Measure(new System.Windows.Size(w, h)); host.Arrange(new System.Windows.Rect(0, 0, w, h)); host.UpdateLayout();
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); rtb.Render(host); rtb.Freeze();
            return rtb;
        }

        public async void PlayPause() { try { if (_s != null) await _s.TryTogglePlayPauseAsync(); } catch { } }
        public async void Next() { try { if (_s != null) await _s.TrySkipNextAsync(); } catch { } }
        public async void Prev() { try { if (_s != null) await _s.TrySkipPreviousAsync(); } catch { } }
        public async void Seek(TimeSpan t) { try { if (_s != null) await _s.TryChangePlaybackPositionAsync(t.Ticks); } catch { } }
    }

    static class Palette
    {
        /// Two vivid, distinct colours from album art (hue buckets weighted by saturation).
        public static (WColor, WColor) Extract(BitmapSource img)
        {
            var small = new TransformedBitmap(img, new ScaleTransform(48.0 / img.PixelWidth, 48.0 / img.PixelHeight));
            var conv = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight;
            var px = new byte[w * h * 4]; conv.CopyPixels(px, w * 4, 0);
            var score = new double[24]; var r = new double[24]; var g = new double[24]; var b = new double[24];
            for (int i = 0; i < px.Length; i += 4)
            {
                double B = px[i] / 255.0, G = px[i + 1] / 255.0, R = px[i + 2] / 255.0;
                double mx = Math.Max(R, Math.Max(G, B)), mn = Math.Min(R, Math.Min(G, B)), d = mx - mn;
                if (mx < 0.15) continue;
                double sat = mx == 0 ? 0 : d / mx;
                double hue = d == 0 ? 0 : mx == R ? ((G - B) / d % 6) : mx == G ? ((B - R) / d + 2) : ((R - G) / d + 4);
                hue = (hue * 60 + 360) % 360;
                int k = (int)(hue / 15) % 24; double wgt = sat * sat * mx + 0.02;
                score[k] += wgt; r[k] += R * wgt; g[k] += G * wgt; b[k] += B * wgt;
            }
            int a = Array.IndexOf(score, score.Max());
            int c = -1; double best = -1;
            for (int k = 0; k < 24; k++) { int dist = Math.Min(Math.Abs(k - a), 24 - Math.Abs(k - a)); if (dist >= 3 && score[k] > best) { best = score[k]; c = k; } }
            WColor Mk(int k) => score[k] <= 0 ? WColor.FromRgb(255, 255, 255) : Vivid(r[k] / score[k], g[k] / score[k], b[k] / score[k]);
            var ca = Mk(a);
            var cb = c < 0 || best < score[a] * 0.08 ? Shift(ca) : Mk(c);
            return (ca, cb);
        }
        public static double Brightness(BitmapSource img)
        {
            var small = new TransformedBitmap(img, new ScaleTransform(24.0 / img.PixelWidth, 24.0 / img.PixelHeight));
            var conv = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight; var px = new byte[w * h * 4]; conv.CopyPixels(px, w * 4, 0);
            double sum = 0; for (int i = 0; i < px.Length; i += 4) sum += (px[i] * .114 + px[i + 1] * .587 + px[i + 2] * .299) / 255.0;
            return px.Length == 0 ? .3 : sum / (px.Length / 4);
        }
        static WColor Vivid(double R, double G, double B)
        {
            double mx = Math.Max(R, Math.Max(G, B)); if (mx <= 0) return Colors.White;
            double k = 1 / mx; return WColor.FromRgb((byte)(R * k * 255), (byte)(G * k * 255), (byte)(B * k * 255));
        }
        static WColor Shift(WColor c) => WColor.FromRgb(c.B, c.R, c.G);
    }
}
