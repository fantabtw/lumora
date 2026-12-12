using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Glowbeat
{
    public class Settings
    {
        public bool EdgeLight { get; set; } = false;
        public bool Player { get; set; } = true;
        public bool UseAlbumColors { get; set; } = true;
        public string CustomColorA { get; set; } = "#FF4FD8";
        public string CustomColorB { get; set; } = "#4FC3FF";
        public double Thickness { get; set; } = 14;
        public double Glow { get; set; } = 0.8;
        public bool DesktopLyrics { get; set; } = true;
        public string LyricStyle { get; set; } = "Rise";
        public bool LiveWallpaper { get; set; } = true;
        public string WallpaperMode { get; set; } = "Album motion";
        public int SettingsVersion { get; set; } = 0;
        public string CustomWallpaperPath { get; set; } = "";
        public bool WallpaperWhenPaused { get; set; } = false;
        public bool Onboarded { get; set; } = false;
        public double LyricsLeft { get; set; } = double.NaN;
        public double LyricsTop { get; set; } = double.NaN;
        public double LyricScale { get; set; } = 0.7;
        public string LyricFont { get; set; } = "Default";
        public bool LyricShowNext { get; set; } = false;
        public double PanelLyricScale { get; set; } = 1.0;
        public string LyricColor { get; set; } = "White";
        public string Theme { get; set; } = "Midnight";
        public string AccentMode { get; set; } = "Album";
        public string BackgroundMode { get; set; } = "Aurora";
        public string CustomBackgroundPath { get; set; } = "";
        public string PlayerStyle { get; set; } = "Card";
        public double PlayerScale { get; set; } = 1.0;
        public double DeskX { get; set; } = 0;
        public double DeskY { get; set; } = 0;
        public double DeskScale { get; set; } = 1.0;
        public bool DeskClock { get; set; } = true;
        public bool DeskMusicVideo { get; set; } = true;
        public string CoverSharpness { get; set; } = "Soft";
        public string CoverFit { get; set; } = "Balanced";
        public string BackgroundBrightness { get; set; } = "Bright";
        public string ClockColor { get; set; } = "Album";
        public string ClockCustomColor { get; set; } = "#FFFFFF";
        public bool DeskList { get; set; } = true;
        public bool DiscordStatus { get; set; } = false;
        public string DiscordAppId { get; set; } = BuildIds.Discord;   // supplied at build time from BuildIds.cs
        public string DiscordButtonUrl { get; set; } = DownloadPage;
        /// Where "Support Lumora" goes (Ko-fi, GitHub Sponsors, PayPal...). Empty = the button is hidden.
        public const string TipPage = "";
        public const string DownloadPage = "https://lumora.lowbeat.workers.dev";   // where the "Get Lumora" button on Discord goes
        /// Master switch: everything Lumora draws on the desktop is paused (the app window still works).
        public bool AllOff { get; set; } = false;
        public bool VolumeBar { get; set; } = true;
        public string VolumeColor { get; set; } = "Liquid glass";
        public string VolumeCustomColor { get; set; } = "#FFFFFF";
        public string LibraryBackdrop { get; set; } = "Song colours";   // or "Dark"
        public string LibraryRows { get; set; } = "Comfortable";        // or "Compact"
        public bool LibraryCovers { get; set; } = true;
        public bool LibraryDurations { get; set; } = true;
        /// What was searched for in Lumora lately (newest first), offered again when the search box is clicked.
        public System.Collections.Generic.List<string> RecentSearches { get; set; } = new();
        /// Which music app Lumora follows: "Auto" (whichever is playing), "Spotify" or "Apple Music".
        public string MusicApp { get; set; } = "Auto";
        public string PanelStyle { get; set; } = "Liquid glass";
        public string PanelTint { get; set; } = "None";
        public string PanelCustomTint { get; set; } = "#FFFFFF";
        public bool DesktopMode { get; set; } = true;
        public bool LyricsLocked { get; set; } = false;
        public bool StartAt15 { get; set; } = false;
        public string SpotifyClientId { get; set; }
        public string SpotifyRefresh { get; set; }
        public int SpotifyScopeVersion { get; set; } = 1;
        public string LightStyle { get; set; } = "Flow";          // how it moves: Flow, Breathe, Strobe, Calm, Still
        public string LightPalette { get; set; } = "App colours"; // its colours (EdgeGlow.Palettes)
        public string LightSpeed { get; set; } = "Normal";
        public string LightReact { get; set; } = "Normal";        // how hard it reacts to the beat
        public string LightSoft { get; set; } = "Soft";
        public string LightColorA { get; set; } = "#FF4FD8";
        public string LightColorB { get; set; } = "#4FC3FF";
        public string LightColorC { get; set; } = "#9B5CFF";
        public string LightPlacement { get; set; } = "All edges";
        public bool LightOnlyOnDesktop { get; set; } = false;
        public bool OptimizedMode { get; set; } = false;
        public bool LighterOnBattery { get; set; } = true;
        public bool TrayPulse { get; set; } = true;
        public bool ShowCoverFlow { get; set; } = true;
        public bool ShowLyricsPanel { get; set; } = true;
        public bool ShowAlbumBesideLyrics { get; set; } = false;
        public int LyricOffsetMs { get; set; } = 0;
        public Dictionary<string, int> SongLyricOffsets { get; set; } = new();
        public bool HideOnFullscreen { get; set; } = true;
        public List<string> DisabledDisplays { get; set; } = new();
        public double PlayerLeft { get; set; } = double.NaN;
        public double PlayerTop { get; set; } = double.NaN;

        // same options for load and save: positions can be NaN ("not set yet")
        static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
        static string PathFile => System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Lumora", "settings.json");

        public static string LoadError = "";
        public static Settings Load()
        {
            try
            {   // carry settings over from the app's old name
                var old = PathFile.Replace("Lumora", "Glowbeat");
                if (!File.Exists(PathFile) && File.Exists(old)) { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PathFile)); File.Copy(old, PathFile); }
            }
            catch { }
            try { if (File.Exists(PathFile)) {
                    var st = JsonSerializer.Deserialize<Settings>(File.ReadAllText(PathFile), Opts) ?? new();
                    if (st.SettingsVersion < 11 && st.VolumeColor == "Song colours") st.VolumeColor = "Liquid glass";   // the volume bar now matches the glass panels by default
                    if (st.SettingsVersion < 10) st.ShowCoverFlow = true;   // one-time: bring the album covers back (rows in the settings page used to toggle on any click)
                    if (st.SettingsVersion < 9)
                    {   // the edge light's old styles mixed motion and colour: split them
                        (st.LightStyle, st.LightPalette) = st.LightStyle switch
                        {
                            "Rainbow" => ("Flow", "Rainbow"), "Fire" => ("Flow", "Fire"), "Ice" => ("Flow", "Ice"), "Sunset" => ("Flow", "Sunset"), "Aurora" => ("Flow", "Aurora"),
                            "Breathe" => ("Breathe", "App colours"), "Strobe" => ("Strobe", "App colours"), "Calm" => ("Calm", "App colours"), "Duo" => ("Still", "App colours"), _ => ("Flow", "App colours")
                        };
                    }
                    if (st.SettingsVersion < 8) st.CoverFit = "Balanced";   // fills the screen with only a little crop and a little widening
                    if (st.SettingsVersion < 6) st.LyricShowNext = false;   // only the line being sung, by default
                    if (st.SettingsVersion < 5) st.ShowAlbumBesideLyrics = false;   // the small cover above the words looked like a smudge
                    if (st.SettingsVersion < 4 && st.WallpaperMode == "My wallpaper") st.WallpaperMode = "Album motion";   // animated cover art of the playing song
                    if (st.SettingsVersion < 3 && Math.Abs(st.LyricScale - 1) < .01) st.LyricScale = .7;   // smaller, cleaner default
                    if (st.SettingsVersion < 2) { st.SettingsVersion = 3; }   // new, better default backdrop
                    if (string.IsNullOrWhiteSpace(st.DiscordAppId)) st.DiscordAppId = new Settings().DiscordAppId;
                    if (string.IsNullOrWhiteSpace(st.DiscordButtonUrl) || st.DiscordButtonUrl.Contains("github.com/fantabtw/lumora")) st.DiscordButtonUrl = DownloadPage;   // the website replaced the GitHub page
                    st.SettingsVersion = 11;
                    return st;
                } }
            catch (Exception ex) { LoadError = ex.GetType().Name + ": " + ex.Message; }
            return new Settings { SettingsVersion = 11 };
        }

        /// Demo mode (--fresh): behave like a brand-new install and never write to disk.
        public static bool NoSave;
        public void Save()
        {
            if (NoSave) return;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PathFile));
                File.WriteAllText(PathFile, JsonSerializer.Serialize(this, Opts));
            }
            catch { }
        }
    }
}
