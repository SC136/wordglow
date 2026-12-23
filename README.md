<p align="center"><img src="preview/icon.png" width="96" alt=""></p>
<h1 align="center">WordGlow</h1>
<p align="center">Lyrics for your Windows desktop that light up word by word as they're sung.</p>

<img src="preview/styles.webp" alt="The WordGlow window playing sample lyrics in the Elastic style, surrounded by the Flow, Ransom, Neon, Night Sky, LED, Editorial, Vinyl and Reel styles">

WordGlow follows the song playing in Spotify, Apple Music, a browser or any other player that shows up in Windows' media controls. It needs no account or API key.

- **Nineteen styles:** Flow, Elastic, Ransom, Neon, LED, Editorial, Vinyl, Reel, Night Sky, Bubble, Terminal, Ribbon, Lens, Web, Branches, Karaoke, Cassette, Horizon and Ember.
- **On your desktop too:** the lyrics float above your other windows on whichever display you pick, clicks pass straight through them, and they auto-hide over fullscreen games or movies.
- **Colours from the album cover**, from any style swatch, or via custom Accent / Second / Text hex codes and colour pickers.
- **Cover wallpaper & persistent glow:** ribbed-glass album cover wallpaper, live bass-reactive **Edge glow** around your screens (stays active even when minimized or in the tray), and a **Window glow** around the app—with live **Brightness**, **Reach**, and **Stay lit** duration controls.
- **Full lyrics, playback & pinning:** slide-over full-song lyrics drawer (`Ctrl+L`, click to jump, right-click to copy), native Prev / Play-Pause / Next controls with a click-to-seek progress bar, and per-song pinned styles.
- **Offline cache & custom lyrics:** prefers word-timed LRCLIB results, caches lyrics to disk, retries offline lookups automatically, saves per-song `0.1 s` offsets, and supports drag-and-drop or loading `.lrc`, `.elrc`, `.ttml`, and `.srt` files.
- **Tune & system:** display picker, keep screen awake while music plays, live player/sync diagnostics, clear cache, crash logging, and optional launch at sign-in.
- **Shortcuts:** `F11` fullscreen stage (`Esc` exits), `Ctrl+L` lyrics drawer, `Ctrl+Shift+C` copy lyric card, arrow keys switch styles, and global hotkeys `Ctrl+Alt+L` (toggle overlay), `Ctrl+Alt+←/→` (switch style), `Ctrl+Alt+↑/↓` (nudge ±0.1 s).

## Get it

Download the zip from the [latest release](https://github.com/SC136/wordglow/releases/latest), unpack it and open `WordGlow.exe`. It needs 64-bit Windows 10 version 2004 or later, and nothing else installed.

The app isn't code-signed, so Windows may warn you the first time. To go on, choose **More info**, then **Run anyway**.

## Build it yourself

You need the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```
git clone https://github.com/SC136/wordglow
cd wordglow
dotnet run -c Release
```

Closing the window leaves WordGlow in the tray, by the clock. To quit, right-click its icon there.

## Project layout

- `App/` — entry point, app controller, and system tray icon
- `Views/` — main window XAML and code-behind
- `Services/` — media controls, lyrics lookup/parsers (`.lrc`, `.elrc`, `.ttml`, `.srt`), offline cache & song store, keep-awake, startup & global hotkeys
- `Visuals/` — OKLab liquid backdrop, persistent edge/window glow, ribbed-glass wallpaper, desktop overlay, palette extraction, and icon glyphs
- `Styles/` — base `LyricStyle` registry and all 19 animated styles
- `Diagnostics/` — built-in self-tests (`--selftest`) and snapshot renderer (`--snapshot`)

## Good to know

- Lyrics come from [LRCLIB](https://lrclib.net), a free community database. To find them, WordGlow sends it the title, artist, album and length of whatever is playing, videos included.
- Most lyrics there only have a time for each line. WordGlow estimates the words in between, so a word can light up a little early or late.
- Editorial, Neon, Ransom and Vinyl look best with the fonts that come with Microsoft Office. Without them they use ones that come with Windows.
- The edge glow finds the beat in the sound your PC plays. It doesn't use the microphone, and it doesn't save or send anything it hears. It goes out while a game or film fills the screen.
- The lyrics show on your main screen. While you can read them in the WordGlow window there, they show only in it.
- The wallpaper and the glow show on all your screens.
- With its window open, it uses about 500 to 800 MB of memory.
- So far it has only been tested on Windows 11.

## Licence

Copyright © 2026 SC136. WordGlow is free software under the [GNU General Public License, version 3](LICENSE): you can use, change and share it, and if you share a changed version, you have to share its code too.
