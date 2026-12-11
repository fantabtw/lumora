<p align="center"><img src="icon.png" width="96" alt="Lumora icon"></p>

# Lumora

**Your Spotify, on your desktop.** Lumora is a Windows app that turns your desktop into a live view of the song you're playing: a full-screen cover or music-video backdrop, a big clock, synced lyrics, your up-next list, and 3D song cards in a liquid-glass style.

It follows the Spotify desktop app, and (new, less tested) the Apple Music app for Windows. Press play and Lumora picks it up.

**Website:** https://lumora.lowbeat.workers.dev

## Download

Get **Lumora.exe** from the [latest release](../../releases/latest). It is a single file that installs itself the first time you run it (no admin rights needed).

Windows shows a "Windows protected your PC" warning because the file is not code-signed. Click **More info → Run anyway**.

Requires Windows 10 or 11 and the Spotify desktop app.

## What it does

- **Desktop mode** — Lumora sits on your desktop behind your other windows: a clock, a "Continue Playing" list, 3D cards for the songs coming up, and a player bar. Click a card or a row to jump to that song.
- **Backgrounds** — the playing song's cover (animated, in several fits), a looping music-video preview when one exists, an animated colour "aurora", your own picture or video, or your normal Windows wallpaper.
- **Synced lyrics** on the desktop, in 8 styles. Drag them anywhere, scroll to resize.
- **App window** — a 3D wall of the artist's albums, search, queue, playlists, like / shuffle / repeat, and a lyrics panel.
- **Edge light** — an optional glow around the screen that moves with the beat, in the cover's colours.
- **Discord status** — optionally shows what you're listening to.
- **Everything is a setting** — every feature has a switch, the settings are searchable, and one master switch turns it all off. Panel style, tint, clock colour, lyric font, size and colour are all yours to change.

## What needs a Spotify login

With no login at all, Lumora shows the song, cover, lyrics and backgrounds, and can play/pause and skip.

Logging in with Spotify (one button) adds: the up-next list and song cards, clicking a song to play it, search-and-play, likes, shuffle and repeat. Starting or skipping to songs from another app requires **Spotify Premium** (Spotify's rule).

> **Note:** the built-in Spotify login is a developer app in Spotify's "development mode", which Spotify limits to 25 approved accounts. If the login is refused for you, use **Advanced: use my own Spotify developer app** on the login screen (free, takes two minutes), or use Lumora without logging in.

## Privacy

- Lumora reads what Spotify is playing from Windows and listens to your speakers' output (never the microphone) to follow the beat. Nothing is recorded.
- It asks public catalogs for lyrics (LRCLIB) and for cover art / music-video previews (Apple's iTunes Search), sending only the song title and artist.
- Your Spotify login token is stored on your PC in `%APPDATA%\Lumora\settings.json` and is only sent to Spotify.
- No accounts, no analytics, no tracking.

## Build from source

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download) on Windows.

```
dotnet build -c Release
```

To make the single-file download:

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o installer
```

## Status

This is an early, personal project. It is tested on one Windows 11 PC. Known gaps: Apple Music support covers the song, cover, backdrops, lyrics and basic controls only (no up-next list or song cards) and has not been tested against the real app yet; the music-video backdrop only works for songs Apple's catalog has a preview for; Desktop mode uses the main display only; the installer is unsigned.

Lumora is not affiliated with or endorsed by Spotify, Apple or Discord.
