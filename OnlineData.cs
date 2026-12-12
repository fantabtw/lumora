using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Glowbeat
{
    public record Album(string Name, string Artist, string ArtUrl, string Year);
    public record Track(string Name, string Artist, string Album, string ArtUrl);
    public record LyricLine(TimeSpan At, string Text);

    /// Public, key-less catalogs: Apple's iTunes Search (albums/search) and LRCLIB (synced lyrics).
    public static class OnlineData
    {
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
        /// Network failures go to the log with their real reason (they used to vanish silently).
        public static void Net(string what, Exception ex)
        {
            try { var m = ex.Message; for (var e = ex.InnerException; e != null; e = e.InnerException) m += " <- " + e.GetType().Name + ": " + e.Message;
                  System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "perf.log"), $"{DateTime.Now:T} network FAILED ({what}): {ex.GetType().Name}: {m}" + Environment.NewLine); } catch { }
        }
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Windows.Media.Imaging.BitmapSource> _pics = new();
        /// Downloads a picture with the app's own HTTP client and decodes it off the UI thread. (WPF's built-in "give the image a web
        /// address" loader goes through the old Windows internet stack, which silently fails on some PCs and left the covers blank.)
        public static async Task<System.Windows.Media.Imaging.BitmapSource> Picture(string url, int width)
        {
            if (string.IsNullOrEmpty(url)) return null;
            var key = width + "|" + url; if (_pics.TryGetValue(key, out var hit)) return hit;
            try
            {
                var pic = await Task.Run(async () =>
                {
                    byte[] bytes; try { bytes = await Http.GetByteArrayAsync(url); } catch { await Task.Delay(500); bytes = await Http.GetByteArrayAsync(url); }   // one retry: a busy list asks for many covers at once
                    var bi = new System.Windows.Media.Imaging.BitmapImage(); bi.BeginInit(); bi.StreamSource = new System.IO.MemoryStream(bytes); bi.DecodePixelWidth = width;
                    bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze();
                    return (System.Windows.Media.Imaging.BitmapSource)bi;
                });
                if (_pics.Count > 300) _pics.Clear();
                _pics[key] = pic; return pic;
            }
            catch (Exception ex) { Net("picture", ex); return null; }
        }
        /// A brush that fills itself in once its picture has downloaded.
        public static System.Windows.Media.ImageBrush WebBrush(string url, int width)
        {
            var b = new System.Windows.Media.ImageBrush { Stretch = System.Windows.Media.Stretch.UniformToFill };
            _ = Fill(); return b;
            async Task Fill() { var pic = await Picture(url, width); if (pic != null) b.ImageSource = pic; }
        }
        public static void Note(string s) { try { System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "perf.log"), $"{DateTime.Now:T} {s}" + Environment.NewLine); } catch { } }
        static OnlineData() { Http.DefaultRequestHeaders.UserAgent.ParseAdd("Lumora/1.0"); }
        static string Big(string u) => u?.Replace("100x100bb", "600x600bb") ?? "";

        public static async Task<List<Album>> ArtistAlbums(string artist)
        {
            var list = new List<Album>();
            if (string.IsNullOrWhiteSpace(artist)) return list;
            try
            {
                var main = artist.Split(new[] { ",", " & ", " feat", " x " }, StringSplitOptions.None)[0].Trim();
                var j = JsonDocument.Parse(await Http.GetStringAsync($"https://itunes.apple.com/search?entity=album&limit=40&term={Uri.EscapeDataString(main)}"));
                foreach (var r in j.RootElement.GetProperty("results").EnumerateArray())
                {
                    var an = r.GetProperty("artistName").GetString();
                    if (!an.Contains(main, StringComparison.OrdinalIgnoreCase)) continue;
                    var n = r.GetProperty("collectionName").GetString();
                    if (list.Any(a => a.Name == n)) continue;
                    var y = r.TryGetProperty("releaseDate", out var d) ? d.GetString()[..4] : "";
                    list.Add(new Album(n, an, Big(r.GetProperty("artworkUrl100").GetString()), y));
                }
            }
            catch (Exception ex) { Net("albums for " + artist, ex); }
            return list.OrderByDescending(a => a.Year).Take(18).ToList();
        }

        /// Public cover URL for a song (Discord needs a web address, not a local picture).
        public static async Task<string> ArtUrl(string title, string artist)
        {
            var r = await Search(title + " " + artist);
            return r.FirstOrDefault(t => t.Artist.Contains(artist.Split(',')[0], StringComparison.OrdinalIgnoreCase))?.ArtUrl ?? r.FirstOrDefault()?.ArtUrl;
        }

        /// A 2000px copy of an album's cover from Apple's catalog. Only returned when album AND artist match exactly,
        /// so the desktop never shows the wrong artwork. Null = no confident match (caller keeps its own cover).
        public static async Task<string> HiResCover(string album, string artist)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(album) || string.IsNullOrWhiteSpace(artist)) return null;
                string Norm(string x) => Regex.Replace(x.ToLowerInvariant(), @"[^a-z0-9]", "");
                var main = artist.Split(',')[0].Trim();
                var j = JsonDocument.Parse(await Http.GetStringAsync($"https://itunes.apple.com/search?entity=album&limit=12&term={Uri.EscapeDataString(album + " " + main)}"));
                foreach (var r in j.RootElement.GetProperty("results").EnumerateArray())
                {
                    if (!r.TryGetProperty("collectionName", out var cn) || !r.TryGetProperty("artistName", out var an) || !r.TryGetProperty("artworkUrl100", out var art)) continue;
                    if (Norm(cn.GetString()) != Norm(album) || !Norm(an.GetString()).Contains(Norm(main))) continue;
                    return art.GetString().Replace("100x100bb", "2000x2000bb");
                }
            }
            catch { }
            return null;
        }

        /// Official music-video preview clip (about 30 s) from Apple's public catalog, saved to a temp file. Null when the song has no video.
        public static string LastVideoMatch; public static bool MatchOnly;   // test hooks: what was matched, and "don't download, just tell me"
        // every video an artist has, per country catalog, fetched once and remembered for the session
        static readonly Dictionary<string, List<(string track, string artist, string url)>> VideoLists = new();
        static readonly string[] Catalogs = { "us", "gb", "ca", "au", "de" };
        static readonly System.Threading.SemaphoreSlim VideoGate = new(1, 1);

        static async Task<List<(string track, string artist, string url)>> ArtistVideos(string artist, string country)
        {
            var key = artist.ToLowerInvariant() + "|" + country;
            if (VideoLists.TryGetValue(key, out var have)) return have;
            var list = new List<(string, string, string)>();
            try
            {
                var j = JsonDocument.Parse(await Http.GetStringAsync($"https://itunes.apple.com/search?entity=musicVideo&attribute=artistTerm&limit=200&country={country}&term={Uri.EscapeDataString(artist)}"));
                foreach (var r in j.RootElement.GetProperty("results").EnumerateArray())
                    if (r.TryGetProperty("previewUrl", out var pv) && r.TryGetProperty("trackName", out var tn) && r.TryGetProperty("artistName", out var an))
                        list.Add((tn.GetString(), an.GetString(), pv.GetString()));
                VideoLists[key] = list;            // only remember real answers: a failed request gets retried next time
                await Task.Delay(320);             // stay polite to the catalog
            }
            catch { }
            return list;
        }

        /// Official music-video preview clip (about 30 s) from Apple's public catalog, saved to a temp file. Null when the song has no video.
        /// Looks through everything the artist has (in several countries' catalogs) and takes the video whose title and artist both match:
        /// a wrong video is worse than no video.
        public static async Task<string> MusicVideoClip(string title, string artist)
        {
            LastVideoMatch = null;
            await VideoGate.WaitAsync();
            try
            {
                string Norm(string x) => Regex.Replace(Regex.Replace(x.ToLowerInvariant(), @"[\(\[].*?[\)\]]", ""), @"[^a-z0-9]", "");
                var main = artist.Split(',')[0].Trim(); var want = Norm(title); if (want.Length == 0 || main.Length == 0) return null;
                foreach (var cc in Catalogs)
                {
                    var vids = await ArtistVideos(main, cc);
                    var hit = vids.FirstOrDefault(v => Norm(v.track) == want && Norm(v.artist).Contains(Norm(main)));
                    if (hit.url == null) continue;
                    LastVideoMatch = $"{hit.track} / {hit.artist} [{cc}]";
                    if (MatchOnly) return hit.url;
                    var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Lumora"); System.IO.Directory.CreateDirectory(dir);
                    var file = System.IO.Path.Combine(dir, "mv_" + Math.Abs((title + artist).GetHashCode()) + ".m4v");
                    if (!System.IO.File.Exists(file)) await System.IO.File.WriteAllBytesAsync(file, await Http.GetByteArrayAsync(hit.url));
                    foreach (var old in System.IO.Directory.GetFiles(dir, "mv_*.m4v")) if (old != file) { try { System.IO.File.Delete(old); } catch { } }   // keep only the current clip
                    return file;
                }
            }
            catch { }
            finally { VideoGate.Release(); }
            return null;
        }

        public static async Task<List<Track>> Search(string q)
        {
            var list = new List<Track>();
            try
            {
                var j = JsonDocument.Parse(await Http.GetStringAsync($"https://itunes.apple.com/search?entity=song&limit=25&term={Uri.EscapeDataString(q)}"));
                foreach (var r in j.RootElement.GetProperty("results").EnumerateArray())
                    list.Add(new Track(r.GetProperty("trackName").GetString(), r.GetProperty("artistName").GetString(),
                        r.TryGetProperty("collectionName", out var c) ? c.GetString() : "", Big(r.GetProperty("artworkUrl100").GetString())));
            }
            catch { }
            return list;
        }

        public static async Task<List<LyricLine>> Lyrics(string title, string artist, double seconds)
        {
            try
            {
                var t = Regex.Replace(title, @"\s*[\(\[].*?(remaster|feat|with|version|edit|live).*?[\)\]]", "", RegexOptions.IgnoreCase).Trim();
                var url = $"https://lrclib.net/api/search?track_name={Uri.EscapeDataString(t)}&artist_name={Uri.EscapeDataString(artist)}";
                var j = JsonDocument.Parse(await Http.GetStringAsync(url));
                var best = j.RootElement.EnumerateArray()
                    .Where(e => e.TryGetProperty("syncedLyrics", out var s) && s.ValueKind == JsonValueKind.String)
                    .OrderBy(e => seconds > 0 && e.TryGetProperty("duration", out var d) && d.ValueKind == JsonValueKind.Number ? Math.Abs(d.GetDouble() - seconds) : 0)
                    .FirstOrDefault();
                if (best.ValueKind == JsonValueKind.Undefined) return new();
                return Parse(best.GetProperty("syncedLyrics").GetString());
            }
            catch { return new(); }
        }

        static List<LyricLine> Parse(string lrc)
        {
            var res = new List<LyricLine>();
            foreach (var line in lrc.Split('\n'))
            {
                var m = Regex.Match(line, @"^\[(\d+):(\d+(?:\.\d+)?)\](.*)");
                if (!m.Success) continue;
                var at = TimeSpan.FromMinutes(int.Parse(m.Groups[1].Value)) + TimeSpan.FromSeconds(double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
                var text = m.Groups[3].Value.Trim();
                res.Add(new LyricLine(at, text.Length == 0 ? "♪" : text));
            }
            return res;
        }
    }
}
