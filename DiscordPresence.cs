using System;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Glowbeat
{
    /// Discord Rich Presence over Discord's local pipe: shows "Listening to …" on your profile.
    /// Needs a (free) Discord application ID — its name is what Discord shows after "Listening to".
    public class DiscordPresence : IDisposable
    {
        NamedPipeClientStream _pipe; string _clientId = ""; string _last = "", _lastNote = ""; bool _busy;

        async Task<bool> Connect(string clientId)
        {
            if (_pipe?.IsConnected == true && clientId == _clientId) return true;
            Dispose(); _clientId = clientId;
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    var p = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                    await p.ConnectAsync(400);
                    _pipe = p;
                    await Send(0, JsonSerializer.Serialize(new { v = 1, client_id = clientId }));
                    var buf = new byte[2048]; await _pipe.ReadAsync(buf, 0, buf.Length);   // READY
                    return true;
                }
                catch { }
            }
            return false;
        }

        async Task Send(int op, string json)
        {
            var body = Encoding.UTF8.GetBytes(json); var frame = new byte[8 + body.Length];
            BitConverter.GetBytes(op).CopyTo(frame, 0); BitConverter.GetBytes(body.Length).CopyTo(frame, 4); body.CopyTo(frame, 8);
            await _pipe.WriteAsync(frame, 0, frame.Length); await _pipe.FlushAsync();
        }

        /// title == null clears the status.
        public async void Update(string clientId, string title, string artist, string album, bool playing, TimeSpan pos, TimeSpan dur, string artUrl = null, string buttonUrl = null, string doing = "")
        {
            doing ??= "";
            if (string.IsNullOrEmpty(title) && doing.Length > 0) { title = doing; artist = "Nothing playing"; album = "Lumora"; playing = false; doing = ""; }   // no song: the status is what you are browsing
            var key = $"{clientId}|{title}|{artist}|{playing}|{(int)(pos.TotalSeconds / 15)}|{artUrl}|{buttonUrl}|{doing}";
            if (key == _last || _busy) return; _busy = true;
            try
            {
                if (string.IsNullOrWhiteSpace(clientId)) { Dispose(); _last = key; return; }
                if (!await Connect(clientId.Trim())) return;   // Discord not running: try again on the next change
                object activity = null;
                if (!string.IsNullOrEmpty(title))
                {
                    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    static string Clip(string s) => string.IsNullOrEmpty(s) ? "—" : s.Length < 2 ? s + " " : s.Length > 120 ? s[..120] : s;
                    // big picture = the album cover; small badge = the app icon (upload one named "logo" under Rich Presence > Art Assets)
                    var a = new System.Collections.Generic.Dictionary<string, object> { ["type"] = 2, ["details"] = Clip(title) };
                    var assets = new System.Collections.Generic.Dictionary<string, object> { ["large_text"] = Clip(album), ["small_image"] = "logo", ["small_text"] = "Lumora" };
                    assets["large_image"] = string.IsNullOrEmpty(artUrl) ? "logo" : artUrl;
                    a["assets"] = assets;
                    if (playing && dur.TotalSeconds > 0)
                    { a["state"] = Clip(doing.Length > 0 ? artist + "  ·  " + doing : artist); a["timestamps"] = new { start = now - (long)pos.TotalSeconds, end = now + (long)(dur - pos).TotalSeconds }; }
                    else a["state"] = artist == "Nothing playing" ? "Nothing playing" : Clip("Paused  ·  " + (doing.Length > 0 ? doing : "Browsing Lumora"));
                    if (Uri.IsWellFormedUriString(buttonUrl, UriKind.Absolute)) a["buttons"] = new[] { new { label = "Get Lumora", url = buttonUrl } };
                    activity = a;
                }
                await Send(1, JsonSerializer.Serialize(new { cmd = "SET_ACTIVITY", nonce = Guid.NewGuid().ToString(), args = new { pid = Environment.ProcessId, activity } }));
                _last = key;
                // read Discord's answer so a rejected status is visible in the log instead of failing silently
                var buf = new byte[4096]; var read = _pipe.ReadAsync(buf, 0, buf.Length);
                if (await Task.WhenAny(read, Task.Delay(1500)) == read && read.Result > 8)
                {
                    var reply = Encoding.UTF8.GetString(buf, 8, read.Result - 8);
                    bool err = reply.Contains("\"evt\":\"ERROR\"");
                    var note = err ? "Discord REJECTED the status: " + (reply.Length > 300 ? reply[..300] : reply) : "Discord accepted the status" + (reply.Contains("\"buttons\"") ? " (with the Get Lumora button)" : " (no button in reply)");
                    if (note != _lastNote) { _lastNote = note; try { System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "perf.log"), $"{DateTime.Now:T} {note}" + Environment.NewLine); } catch { } }
                }
            }
            catch { Dispose(); }
            finally { _busy = false; }
        }

        public void Dispose() { try { _pipe?.Dispose(); } catch { } _pipe = null; }
    }
}
