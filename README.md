<p align="center"><img src="preview/icon.png" width="96" alt=""></p>
<h1 align="center">WordGlow</h1>
<p align="center">Lyrics for your Windows desktop that light up word by word as they're sung.</p>

<img src="preview/styles.webp" alt="The WordGlow window playing sample lyrics in the Elastic style, surrounded by the Flow, Ransom, Neon, Night Sky, LED, Editorial, Vinyl and Reel styles">

WordGlow follows the song playing in Spotify, Apple Music, a browser or any other player that shows up in Windows' media controls. It needs no account or API key.

- **Nine styles:** Flow, Elastic, Ransom, Neon, LED, Editorial, Vinyl, Reel and Night Sky. Reel adds a little picture to words like *rain*, *fire* and *home*. Night Sky draws each line as a constellation.
- **On your desktop too:** the lyrics float above your other windows, and clicks pass straight through them.
- **Colours from the album cover**, or from the style you pick.
- **Cover wallpaper:** while a song plays, its album cover can fill your desktop, seen through ribbed glass. Your own wallpaper comes back when the music stops.
- **Edge glow:** light in the cover's colours can run round your screens and swell with the bass.
- **Tune:** change the size, typeface, colours, position and timing, and switch on the wallpaper and the glow.
- **Shortcuts:** `F11` toggles fullscreen stage mode (`Esc` exits), `Ctrl+Shift+C` copies the current lyric card to the clipboard, and arrow keys switch styles.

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
