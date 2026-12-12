using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Glowbeat
{
    /// Official Spotify Web API (PKCE login, no secret). Lets Lumora start albums/songs inside Spotify.
    /// Playback control requires Spotify Premium.
    public record SpItem(string Name, string Sub, string Uri, string Art, string Id, int Ms = 0);

    public class SpotifyApi
    {
        /// The Spotify app ID used for one-click login. Supplied at build time from BuildIds.cs (kept out of the public source).
        public const string BuiltInClientId = BuildIds.Spotify;
        public const string Redirect = "http://127.0.0.1:43821/callback";
        public const int ScopeVersion = 2;
        const string Scopes = "user-modify-playback-state user-read-playback-state user-read-currently-playing user-library-read user-library-modify playlist-read-private playlist-read-collaborative";
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
        readonly Settings _cfg;
        string _token; DateTime _expires;

        public SpotifyApi(Settings cfg) { _cfg = cfg; }
        public bool Connected => !string.IsNullOrEmpty(_cfg.SpotifyClientId) && !string.IsNullOrEmpty(_cfg.SpotifyRefresh);
        /// Logged in before the like/queue/playlist permissions existed.
        public bool NeedsReconnect => Connected && _cfg.SpotifyScopeVersion < ScopeVersion;

        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public async Task<bool> Login(string clientId)
        {
            var verifier = B64(RandomNumberGenerator.GetBytes(48));
            var challenge = B64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var state = B64(RandomNumberGenerator.GetBytes(12));
            using var listener = new HttpListener(); listener.Prefixes.Add("http://127.0.0.1:43821/"); listener.Start();
            var url = "https://accounts.spotify.com/authorize?response_type=code&client_id=" + Uri.EscapeDataString(clientId) +
                      "&redirect_uri=" + Uri.EscapeDataString(Redirect) + "&scope=" + Uri.EscapeDataString(Scopes) +
                      "&code_challenge_method=S256&code_challenge=" + challenge + "&state=" + state;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            var ctxTask = listener.GetContextAsync();
            if (await Task.WhenAny(ctxTask, Task.Delay(TimeSpan.FromMinutes(3))) != ctxTask) return false;
            var ctx = ctxTask.Result;
            var code = ctx.Request.QueryString["code"]; var ok = code != null && ctx.Request.QueryString["state"] == state;
            var html = Encoding.UTF8.GetBytes($"<html><body style='background:#0b0b10;color:#fff;font-family:Segoe UI;display:grid;place-items:center;height:100vh'><h2>{(ok ? "Lumora is connected to Spotify. You can close this tab." : "Spotify login failed.")}</h2></body></html>");
            ctx.Response.ContentType = "text/html"; await ctx.Response.OutputStream.WriteAsync(html); ctx.Response.Close();
            if (!ok) return false;
            var res = await Http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(new[] {
                KV("grant_type", "authorization_code"), KV("code", code), KV("redirect_uri", Redirect), KV("client_id", clientId), KV("code_verifier", verifier) }));
            if (!res.IsSuccessStatusCode) return false;
            Take(await res.Content.ReadAsStringAsync());
            _cfg.SpotifyClientId = clientId; _cfg.SpotifyScopeVersion = ScopeVersion; _cfg.Save();
            return true;
        }

        static System.Collections.Generic.KeyValuePair<string, string> KV(string k, string v) => new(k, v);

        void Take(string json)
        {
            var j = JsonDocument.Parse(json).RootElement;
            _token = j.GetProperty("access_token").GetString();
            _expires = DateTime.UtcNow.AddSeconds(j.GetProperty("expires_in").GetInt32() - 60);
            if (j.TryGetProperty("refresh_token", out var r)) _cfg.SpotifyRefresh = r.GetString();
            _cfg.Save();
        }

        async Task<bool> Ensure()
        {
            if (_token != null && DateTime.UtcNow < _expires) return true;
            if (!Connected) return false;
            HttpResponseMessage res;
            try
            {
                res = await Http.PostAsync("https://accounts.spotify.com/api/token", new FormUrlEncodedContent(new[] {
                    KV("grant_type", "refresh_token"), KV("refresh_token", _cfg.SpotifyRefresh), KV("client_id", _cfg.SpotifyClientId) }));
            }
            catch { return false; }   // offline
            if (!res.IsSuccessStatusCode) { if ((int)res.StatusCode == 400) { _cfg.SpotifyRefresh = null; _cfg.Save(); } return false; }
            Take(await res.Content.ReadAsStringAsync());
            return true;
        }

        async Task<HttpResponseMessage> Call(HttpMethod m, string path, string body = null)
        {
            var req = new HttpRequestMessage(m, "https://api.spotify.com/v1/" + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            try { return await Http.SendAsync(req); }
            catch { return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("") }; }   // offline / timeout
        }

        async Task<string> Find(string type, string query)
        {
            var r = await Call(HttpMethod.Get, $"search?type={type}&limit=1&q={Uri.EscapeDataString(query)}");
            if (!r.IsSuccessStatusCode) return null;
            var items = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty(type + "s").GetProperty("items");
            return items.GetArrayLength() > 0 ? items[0].GetProperty("uri").GetString() : null;
        }

        /// Returns null on success, otherwise a short reason.
        public async Task<string> PlayAlbum(string album, string artist)
        {
            if (!await Ensure()) return "not connected";
            var uri = await Find("album", $"album:{album} artist:{artist}") ?? await Find("album", $"{album} {artist}");
            return uri == null ? "album not found on Spotify" : await Play(JsonSerializer.Serialize(new { context_uri = uri }));
        }

        public async Task<string> PlayTrack(string track, string artist)
        {
            if (!await Ensure()) return "not connected";
            var uri = await Find("track", $"track:{track} artist:{artist}") ?? await Find("track", $"{track} {artist}");
            return uri == null ? "song not found on Spotify" : await Play(JsonSerializer.Serialize(new { uris = new[] { uri } }));
        }

        // ---------- library / player extras ----------
        static string Img(JsonElement e)
        {
            if (e.TryGetProperty("images", out var im) && im.ValueKind == JsonValueKind.Array && im.GetArrayLength() > 0)
                return im[im.GetArrayLength() > 1 ? 1 : 0].GetProperty("url").GetString();
            if (e.TryGetProperty("album", out var al)) return Img(al);
            return null;
        }
        static string Artists(JsonElement e) => e.TryGetProperty("artists", out var a) ? string.Join(", ", a.EnumerateArray().Select(x => x.GetProperty("name").GetString())) : "";
        static SpItem TrackItem(JsonElement t) => new(t.GetProperty("name").GetString(), Artists(t), t.GetProperty("uri").GetString(), Img(t), t.TryGetProperty("id", out var id) ? id.GetString() : null, t.TryGetProperty("duration_ms", out var dms) && dms.ValueKind == JsonValueKind.Number ? dms.GetInt32() : 0);

        async Task<JsonElement?> GetJson(string path)
        {
            if (!await Ensure()) return null;
            var r = await Call(HttpMethod.Get, path);
            if (!r.IsSuccessStatusCode)
            {   // say why in the log (these used to fail silently and just show an empty list)
                string body = ""; try { body = await r.Content.ReadAsStringAsync(); } catch { }
                body = body.Replace((char)10, (char)32).Trim(); if (body.Length > 160) body = body[..160];
                OnlineData.Note($"spotify {path.Split('?')[0]} -> {(int)r.StatusCode} {body}");
                return null;
            }
            if (r.StatusCode == HttpStatusCode.NoContent) return null;
            var txt = await r.Content.ReadAsStringAsync(); if (string.IsNullOrWhiteSpace(txt)) return null;
            return JsonDocument.Parse(txt).RootElement;
        }

        public record PlayerState(string TrackId, bool Shuffle, string Repeat, bool Liked, string ArtUrl = null, string Title = null, int Volume = -1);
        public async Task<PlayerState> State()
        {
            var j = await GetJson("me/player");
            if (j == null || !j.Value.TryGetProperty("item", out var item) || item.ValueKind != JsonValueKind.Object) return null;
            var id = item.GetProperty("id").GetString(); bool liked = false;
            var c = await GetJson("me/library/contains?uris=" + Uri.EscapeDataString("spotify:track:" + id));   // 2026 address ("me/tracks/contains" is refused now)
            if (c != null && c.Value.ValueKind == JsonValueKind.Array && c.Value.GetArrayLength() > 0) liked = c.Value[0].GetBoolean();
            string art = null;
            try { var imgs = item.GetProperty("album").GetProperty("images"); if (imgs.GetArrayLength() > 0) art = imgs[0].GetProperty("url").GetString(); } catch { }   // [0] = largest (640px)
            return new PlayerState(id, j.Value.GetProperty("shuffle_state").GetBoolean(), j.Value.GetProperty("repeat_state").GetString(), liked, art, item.GetProperty("name").GetString(),
                j.Value.TryGetProperty("device", out var dev) && dev.ValueKind == JsonValueKind.Object && dev.TryGetProperty("volume_percent", out var vp) && vp.ValueKind == JsonValueKind.Number ? vp.GetInt32() : -1);
        }

        async Task<string> Send(HttpMethod m, string path, string body = null)
        {
            if (!await Ensure()) return "not connected";
            var r = await Call(m, path, body);
            if (r.IsSuccessStatusCode) return null;
            if (r.StatusCode == HttpStatusCode.Forbidden) return NeedsReconnect ? "Reconnect Spotify in Settings to allow this" : "Spotify Premium is needed for this";
            if (r.StatusCode == HttpStatusCode.NotFound) return "open Spotify first";
            return "Spotify said " + (int)r.StatusCode;
        }

        public async Task<string> SetLiked(string id, bool like)
        {
            var m = like ? HttpMethod.Put : HttpMethod.Delete;
            var e = await Send(m, "me/library?uris=" + Uri.EscapeDataString("spotify:track:" + id));   // 2026 address
            return e == null ? null : await Send(m, "me/tracks?ids=" + id);                            // the older one, for apps that still have it
        }
        public Task<string> SetShuffle(bool on) => Send(HttpMethod.Put, "me/player/shuffle?state=" + (on ? "true" : "false"));
        public Task<string> SetRepeat(string mode) => Send(HttpMethod.Put, "me/player/repeat?state=" + mode);
        public Task<string> AddToQueue(string uri) => Send(HttpMethod.Post, "me/player/queue?uri=" + Uri.EscapeDataString(uri));
        /// Jump ahead to the n-th upcoming song by skipping, which keeps the playlist/queue intact (playing a lone song would throw it away).
        public async Task<string> SkipAhead(int songs)
        {
            for (int i = 0; i < Math.Clamp(songs, 1, 12); i++)
            {
                var e = await Send(HttpMethod.Post, "me/player/next"); if (e != null) return e;
                await Task.Delay(140);
            }
            return null;
        }
        /// Jumps straight to a song from the up-next list in one step (no stepping through the songs in between).
        /// Stays inside the playlist/album being played when the song belongs to it; otherwise plays it followed by the rest of the list.
        public async Task<string> JumpTo(string uri, System.Collections.Generic.IEnumerable<string> thenUris)
        {
            try
            {
                var j = await GetJson("me/player");
                if (j?.TryGetProperty("context", out var c) == true && c.ValueKind == JsonValueKind.Object && c.TryGetProperty("uri", out var cu))
                {
                    var ctx = cu.GetString() ?? "";
                    if (ctx.StartsWith("spotify:playlist:") || ctx.StartsWith("spotify:album:"))
                    {
                        var r = await Call(HttpMethod.Put, "me/player/play", JsonSerializer.Serialize(new { context_uri = ctx, offset = new { uri } }));
                        if (r.IsSuccessStatusCode) return null;
                    }
                }
            }
            catch { }
            var list = new System.Collections.Generic.List<string> { uri }; list.AddRange(thenUris.Where(x => !string.IsNullOrEmpty(x) && x != uri).Take(40));
            return await Play(JsonSerializer.Serialize(new { uris = list }));
        }
        public Task<string> PlayUri(string uri) => Play(JsonSerializer.Serialize(new { uris = new[] { uri } }));
        public Task<string> PlayContext(string ctx, string startUri = null) => Play(startUri == null
            ? JsonSerializer.Serialize(new { context_uri = ctx })
            : JsonSerializer.Serialize(new { context_uri = ctx, offset = new { uri = startUri } }));

        public async Task<System.Collections.Generic.List<SpItem>> Queue()
        {
            var list = new System.Collections.Generic.List<SpItem>();
            var j = await GetJson("me/player/queue");
            if (j?.TryGetProperty("queue", out var q) == true) foreach (var t in q.EnumerateArray()) if (t.TryGetProperty("artists", out _)) list.Add(TrackItem(t));
            return list;
        }

        public async Task<System.Collections.Generic.List<SpItem>> Playlists()
        {
            var list = new System.Collections.Generic.List<SpItem>
            { new("Liked Songs", "Your library", "liked", null, null) };
            var j = await GetJson("me/playlists?limit=50");
            if (j?.TryGetProperty("items", out var items) == true)
                foreach (var p in items.EnumerateArray())
                    if (p.ValueKind == JsonValueKind.Object)
                        list.Add(new(p.GetProperty("name").GetString(), p.TryGetProperty("owner", out var o) ? o.GetProperty("display_name").GetString() : "", p.GetProperty("uri").GetString(), Img(p), p.GetProperty("id").GetString()));
            return list;
        }

        public async Task<System.Collections.Generic.List<SpItem>> LikedSongs()
        {
            var list = new System.Collections.Generic.List<SpItem>();
            for (int offset = 0; offset < 500; offset += 50)
            {
                var j = await GetJson($"me/tracks?limit=50&offset={offset}"); int got = 0;
                if (j?.TryGetProperty("items", out var items) == true) foreach (var it in items.EnumerateArray()) { got++; try { list.Add(TrackItem(it.GetProperty("track"))); } catch { } }
                if (got < 50) break;
            }
            return list;
        }

        string _plKind = "items";
        /// One page (100 songs) of a playlist, plus how many songs the playlist has in total.
        public async Task<(System.Collections.Generic.List<SpItem> items, int total)> PlaylistPage(string id, int offset)
        {
            var list = new System.Collections.Generic.List<SpItem>();
            var page = await GetJson($"playlists/{id}/{_plKind}?limit=100&offset={offset}");
            if (page == null && _plKind == "items") { page = await GetJson($"playlists/{id}/tracks?limit=100&offset={offset}"); if (page != null) _plKind = "tracks"; }   // older apps still use "tracks"
            if (page == null) return (list, -1);
            int total = page.Value.TryGetProperty("total", out var tt) && tt.ValueKind == JsonValueKind.Number ? tt.GetInt32() : 0;
            if (page.Value.TryGetProperty("items", out var items))
                foreach (var it in items.EnumerateArray())
                {
                    if (it.ValueKind != JsonValueKind.Object) continue;
                    JsonElement t = default; bool ok = (it.TryGetProperty("item", out t) || it.TryGetProperty("track", out t)) && t.ValueKind == JsonValueKind.Object && t.TryGetProperty("uri", out _) && t.TryGetProperty("artists", out _);
                    if (ok) try { list.Add(TrackItem(t)); } catch { }
                }
            return (list, total);
        }
        /// One page (50 songs) of Liked Songs, plus the total.
        public async Task<(System.Collections.Generic.List<SpItem> items, int total)> LikedPage(int offset)
        {
            var list = new System.Collections.Generic.List<SpItem>();
            var j = await GetJson($"me/tracks?limit=50&offset={offset}");
            if (j == null) return (list, -1);
            int total = j.Value.TryGetProperty("total", out var tt) && tt.ValueKind == JsonValueKind.Number ? tt.GetInt32() : 0;
            if (j.Value.TryGetProperty("items", out var items)) foreach (var it in items.EnumerateArray()) try { list.Add(TrackItem(it.GetProperty("track"))); } catch { }
            return (list, total);
        }

        public async Task<System.Collections.Generic.List<SpItem>> PlaylistTracks(string id)
        {
            var list = new System.Collections.Generic.List<SpItem>();
            // Spotify renamed this in 2026: "items" is the current address, "tracks" the old one (still used by older apps)
            JsonElement? j = null; string kind = "items";
            for (int offset = 0; offset < 1000; offset += 100)   // long playlists come 100 songs at a time
            {
                var page = await GetJson($"playlists/{id}/{kind}?limit=100&offset={offset}");
                if (page == null && offset == 0) { kind = "tracks"; page = await GetJson($"playlists/{id}/tracks?limit=100"); }
                if (page == null) break; j ??= page;
                int got = 0;
                if (page.Value.TryGetProperty("items", out var items))
                    foreach (var it in items.EnumerateArray())
                    {
                        got++;
                        if (it.ValueKind != JsonValueKind.Object) continue;
                        JsonElement t = default; bool ok = (it.TryGetProperty("item", out t) || it.TryGetProperty("track", out t)) && t.ValueKind == JsonValueKind.Object && t.TryGetProperty("uri", out _) && t.TryGetProperty("artists", out _);
                        if (ok) try { list.Add(TrackItem(t)); } catch { }
                    }
                if (got < 100) break;
            }
            if (list.Count == 0 && j != null) OnlineData.Note("spotify playlist shape: " + j.Value.GetRawText()[..Math.Min(300, j.Value.GetRawText().Length)].Replace((char)10, (char)32));
            return list;
        }

        /// (album uri, its songs)
        public async Task<(string, System.Collections.Generic.List<SpItem>)> AlbumTracks(string album, string artist)
        {
            var list = new System.Collections.Generic.List<SpItem>();
            if (!await Ensure()) return (null, list);
            var uri = await Find("album", $"album:{album} artist:{artist}") ?? await Find("album", $"{album} {artist}");
            if (uri == null) return (null, list);
            var j = await GetJson($"albums/{uri.Split(':')[2]}/tracks?limit=50");
            if (j?.TryGetProperty("items", out var items) == true) foreach (var t in items.EnumerateArray()) list.Add(TrackItem(t));
            return (uri, list);
        }

        public async Task<System.Collections.Generic.List<SpItem>> SearchTracks(string q)
        {
            var list = new System.Collections.Generic.List<SpItem>();
            var j = await GetJson($"search?type=track&limit=10&q={Uri.EscapeDataString(q)}");
            if (j?.TryGetProperty("tracks", out var tr) == true) foreach (var t in tr.GetProperty("items").EnumerateArray()) list.Add(TrackItem(t));
            return list;
        }

        /// One search across songs, artists and playlists.
        public async Task<(System.Collections.Generic.List<SpItem> songs, System.Collections.Generic.List<SpItem> artists, System.Collections.Generic.List<SpItem> playlists)> SearchAll(string q)
        {
            var songs = new System.Collections.Generic.List<SpItem>(); var artists = new System.Collections.Generic.List<SpItem>(); var lists = new System.Collections.Generic.List<SpItem>();
            var j = await GetJson($"search?type=track,artist,playlist&limit=6&q={Uri.EscapeDataString(q)}");
            if (j == null) return (songs, artists, lists);
            System.Collections.Generic.IEnumerable<JsonElement> Items(string kind) =>
                j.Value.TryGetProperty(kind, out var k) && k.TryGetProperty("items", out var it) && it.ValueKind == JsonValueKind.Array ? it.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).ToList() : new System.Collections.Generic.List<JsonElement>();
            foreach (var t in Items("tracks")) try { songs.Add(TrackItem(t)); } catch { }
            foreach (var a in Items("artists")) try { artists.Add(new(a.GetProperty("name").GetString(), "Artist", a.GetProperty("uri").GetString(), Img(a), a.GetProperty("id").GetString())); } catch { }
            foreach (var pl in Items("playlists")) try { lists.Add(new(pl.GetProperty("name").GetString(), "Playlist" + (pl.TryGetProperty("owner", out var o) && o.TryGetProperty("display_name", out var dn) && dn.ValueKind == JsonValueKind.String ? " · " + dn.GetString() : ""), pl.GetProperty("uri").GetString(), Img(pl), pl.GetProperty("id").GetString())); } catch { }
            return (songs, artists.Take(4).ToList(), lists.Take(4).ToList());
        }

        public async Task<System.Collections.Generic.List<SpItem>> ArtistTopTracks(string id)
        {
            var list = new System.Collections.Generic.List<SpItem>();
            var j = await GetJson($"artists/{id}/top-tracks?market=from_token");
            if (j?.TryGetProperty("tracks", out var tr) == true) foreach (var t in tr.EnumerateArray()) try { list.Add(TrackItem(t)); } catch { }
            return list;
        }

        /// Plays these songs in order (used for lists that have no playlist address of their own, like Liked Songs).
        public Task<string> PlayList(System.Collections.Generic.IEnumerable<string> uris) => Play(JsonSerializer.Serialize(new { uris = uris.Where(x => !string.IsNullOrEmpty(x)).Take(60).ToArray() }));

        /// Starts a playlist/album at a given song number (0 = first). Used by Shuffle to begin somewhere random.
        public Task<string> PlayContextAt(string ctx, int position) => Play(JsonSerializer.Serialize(new { context_uri = ctx, offset = new { position = Math.Max(0, position) } }));
        /// Spotify's own volume, 0..100 (needs Premium, like the other playback controls).
        public Task<string> SetVolume(int percent) => Send(HttpMethod.Put, "me/player/volume?volume_percent=" + Math.Clamp(percent, 0, 100));

        public void Disconnect() { _cfg.SpotifyRefresh = null; _token = null; _cfg.Save(); }

        async Task<string> Play(string body)
        {
            var r = await Call(HttpMethod.Put, "me/player/play", body);
            if (r.IsSuccessStatusCode) return null;
            if (r.StatusCode == HttpStatusCode.NotFound) // no active device: wake this PC's Spotify
            {
                var d = await Call(HttpMethod.Get, "me/player/devices");
                var devs = JsonDocument.Parse(await d.Content.ReadAsStringAsync()).RootElement.GetProperty("devices").EnumerateArray().ToList();
                var pc = devs.FirstOrDefault(x => x.GetProperty("type").GetString() == "Computer");
                if (pc.ValueKind != JsonValueKind.Undefined)
                {
                    r = await Call(HttpMethod.Put, "me/player/play?device_id=" + pc.GetProperty("id").GetString(), body);
                    if (r.IsSuccessStatusCode) return null;
                }
                return "open Spotify first";
            }
            if (r.StatusCode == HttpStatusCode.Forbidden) return "Spotify Premium is needed to start songs";
            return "Spotify said " + (int)r.StatusCode;
        }
    }
}
