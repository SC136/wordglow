using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>Checks the timing logic with made-up lines: run WordGlow.exe --selftest.</summary>
static class SelfTest
{
    public static int Run()
    {
        int failed = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "pass  " : "FAIL  ") + what);
            if (!ok) failed++;
        }

        var lines = Lrc.Parse("[ar:Test]\n[00:01.00]Paper lanterns drifting home\n[00:04.50][00:20.00]Hold the line, hold the light\n[00:08.00]\n[00:10.00]Last call\n", 25);
        Check(lines.Count == 5, "reads 5 timed lines and skips the [ar:] tag");
        Check(lines[1].Text == "Hold the line, hold the light" && lines[4].Start == 20, "a line with two timestamps appears twice");
        Check(lines[2].Words.Count == 0, "an empty line is a break with no words");

        var w = lines[0].Words;
        Check(w.Count == 4 && w[0].Start == 1, "first word starts with its line");
        Check(w.Zip(w.Skip(1)).All(p => p.First.Start < p.Second.Start && p.First.End <= p.Second.Start + 1e-9), "words light in order without overlapping");
        Check(w[^1].End <= 4.5, "a line's words finish before the next line");
        var h = lines[1].Words;
        Check(h[3].Start - h[2].End > h[1].Start - h[0].End, "a comma leaves a breath before the next word");

        var gap = Lrc.Parse("[00:00.00]one two three four\n[00:30.00]five six\n");
        Check(gap[0].Words[^1].End < 5, "words don't stretch across a long instrumental break");

        var tagged = Lrc.Parse("[00:05.00]<00:05.00>One <00:05.40>two <00:06.10>three <00:07.00>\n[00:08.00]Next\n");
        Check(tagged[0].Text == "One two three", "word tags are removed from the shown text");
        Check(tagged[0].Words.Select(x => (x.Start, x.End)).SequenceEqual([(5.0, 5.4), (5.4, 6.1), (6.1, 7.0)]), "word tags give exact word times");

        Check(Lrc.Syllables("time") == 1 && Lrc.Syllables("hello") == 2 && Lrc.Syllables("beautiful") == 3
            && Lrc.Syllables("rhythm") == 1 && Lrc.Syllables("light,") == 1, "counts English syllables");
        Check(Lrc.Syllables("夜空") == 2, "counts one syllable per CJK character");

        var ja = Lrc.Parse("[00:01.00]君の運命の人は僕じゃない\n[00:05.00]x\n")[0].Words;
        Check(ja.Count == 11 && ja[8].Text == "じゃ" && !ja[0].Glued && ja.Skip(1).All(x => x.Glued), "Japanese lights per character, small kana stays with its character");
        var mixed = Lrc.Parse("[00:01.00]Hello 世界, friend\n[00:05.00]x\n")[0].Words;
        Check(mixed.Select(x => (x.Text, x.Glued)).SequenceEqual([("Hello", false), ("世", false), ("界,", true), ("friend", false)]), "mixed scripts keep their spaces");

        Check(Lyrics.CleanTitle("One More Hour - Remastered 2011") == "One More Hour", "drops a ' - Remastered' suffix");
        Check(Lyrics.CleanTitle("Song (feat. Someone)") == "Song", "drops (feat. ...)");
        Check(Lyrics.CleanTitle("Artist - Song (Official Video)") == "Artist - Song", "drops (Official Video), keeps 'Artist - Song'");

        var now = DateTimeOffset.Now;
        var np = new NowPlaying("app", "t", "a", "al", Duration: 11, Playing: true, Rate: 1, BasePos: 10, BaseAt: now.AddSeconds(-2));
        Check(np.PositionAt(now) == 11, "position counts on from the last update, capped at the song length");
        Check((np with { Playing = false }).PositionAt(now) == 10, "a paused position stays put");

        var song = Lrc.Parse("[00:01.00]Paper lanterns drifting home\n[00:20.00]Far away\n", 25);
        Check(ReferenceEquals(Lrc.Pick(song, 0), song[0]), "shows the first line just before it starts");
        Check(ReferenceEquals(Lrc.Pick(song, 3), song[0]), "shows the line being sung");
        Check(Lrc.Pick(song, 12) is null, "hides during a long break");
        Check(ReferenceEquals(Lrc.Pick(song, 18), song[1]), "shows the next line just before it starts");

        var stage = new Size(1200, 540);
        Check(MainWindow.Clear(stage, _ => true) && MainWindow.Clear(stage, p => p.X > 360 || p.Y > 162) && !MainWindow.Clear(stage, p => p.X > 600),
            "lyrics in the app window can be read with a corner of it covered, but not with half of it");

        var red = Palette.FromPixels(Image((700, 128, 128, 128), (300, 220, 40, 40)), 40);
        Check(red.Accent.R > red.Accent.G + 60 && red.Accent.R > red.Accent.B + 60, "a grey cover with a red patch gets red highlights");
        var blue = Palette.FromPixels(Image((600, 15, 15, 25), (400, 40, 90, 230)), 40);
        Check(blue.Accent.B > blue.Accent.R + 60 && blue.Accent.B > blue.Accent.G, "a dark cover with some blue gets blue, not black");
        Check(Palette.FromPixels(Image((1000, 90, 90, 90)), 40) == Palette.Neutral, "a black-and-white cover gets neutral colours");
        Check(Palette.Hsl(0, 1, 0.5) == Colors.Red && Palette.Hsl(240, 1, 0.5) == Colors.Blue, "turns hue into colour");

        Check(Settings.Read("""{"Style":"Neon","Top":true}""") is { Style: "Neon", Place: Place.Top, Top: null } && Settings.Read("""{"Top":false}""").Place == Place.Bottom, "keeps the position saved by version 1.0.0");
        Check(Settings.Read(System.Text.Json.JsonSerializer.Serialize(new Settings(Place: Place.Middle))).Place == Place.Middle, "remembers the middle position");
        Check(Settings.Read("""{"Style":"Neon"}""") is { Wallpaper: false, Glow: false } && Settings.Read(System.Text.Json.JsonSerializer.Serialize(new Settings(Wallpaper: true, Glow: true))) is { Wallpaper: true, Glow: true }, "leaves the desktop alone until asked, and remembers when it was");
        var centred = Looks.Make("Flow");
        centred.Place = Place.Middle;
        var spot = Overlay.Spot(centred, 1, new System.Windows.Rect(0, 30, 1440, 822));
        Check(Math.Abs(spot.Top + spot.Height / 2 - 441) < 0.01, "the middle position is the middle of the screen, minus the taskbar");

        bool inside = true;
        var plain = Backdrop.Still(Palette.Neutral);
        foreach (var (width, height) in new[] { (2880, 1800), (1366, 768), (3440, 1440), (5120, 1440), (1080, 1920) })
        {
            var pane = new Pane(plain, width, height, 1);
            for (int rib = 0; rib < pane.Ribs; rib++)
                for (double t = 0; t < 120; t += 0.7)
                    inside &= new Rect(0, 0, 1, 1).Contains(pane.Slice(rib, t));
        }
        Check(inside, "the wallpaper's ribs never look past the picture, on wide, square and upright screens");

        // A kick drum twice a second over a bass note, or the note alone.
        static Sound Hear(double kick, double loudness, double seconds)
        {
            var sound = new Sound();
            sound.Hear([.. Enumerable.Range(0, (int)(seconds * 48000)).Select(i => i / 48000.0).Select(t =>
                (float)(loudness * (0.16 * Math.Sin(2 * Math.PI * 56 * t) + kick * Math.Exp(-(t % 0.5) / 0.1) * Math.Sin(2 * Math.PI * 60 * (t % 0.5)))))], 1, 48000);
            return sound;
        }
        Check(new[] { 1, 0.05 }.All(loudness => Hear(0.6, loudness, 6.05) is var music && music.Beat(0) > 0.7 && music.Beat(0.1) < 0.2 && music.Beat(0.5) > 0.7), "the edge glow finds the beat, in loud music and in quiet");
        Check(Hear(0, 1, 4).Beat(0) < 0.1 && new Sound().Beat(0) == 0, "a held note or silence is no beat");

        var demo = Lrc.Parse(Demo.Text, Demo.Length);
        Check(ReelStyle.Stack(demo[2].Words).SequenceEqual([(0, 1), (1, 2), (3, 1), (4, 2), (6, 1)]), "Reel gives each word a row, and little words share");
        var rap = Enumerable.Range(0, 12).Select(i => new Word("quick", i * 0.12, i * 0.12 + 0.12, false)).ToList();
        Check(ReelStyle.Stack(rap).SequenceEqual(Enumerable.Range(0, 6).Select(i => (i * 2, 2))), "Reel puts words sung too fast to follow together");
        var apart = Lrc.Parse("[00:01.00]First light\n[00:20.00]Second song\n[00:24.00]");
        var reel = Looks.Make("Reel");
        reel.Fit(reel.Design);
        for (double t = 0; t < 19; t += 1 / 30.0)
            if (Lrc.PickIndex(apart, t) is int i and >= 0) reel.Render(apart, i, t, 1 / 30.0);
        var sight = Shots.Render(reel.Root, 0.25);
        var seen = new byte[sight.PixelWidth * sight.PixelHeight * 4];
        sight.CopyPixels(seen, sight.PixelWidth * 4, 0);
        Check(seen.All(b => b == 0), "Reel doesn't bring the last line back after a long break");
        var long12 = Lrc.Parse("[00:01.00]One two three four, five six seven eight nine ten eleven twelve\n[00:09.00]")[0].Words;
        Check(NightSkyStyle.Split(long12).SequenceEqual([(0, 4), (4, 4), (8, 4)]) && NightSkyStyle.Split([.. long12.Take(7)]).SequenceEqual([(0, 7)]), "Night Sky splits a long line into constellations, where it pauses if it can");
        var dice = new Random(3);
        var field = new Rect(50, 19, 800, 302);
        int clashes = 0;
        for (int n = 1; n <= 7; n++)
            for (int i = 0; i < 20; i++)
            {
                Rect[] inks = [.. Enumerable.Range(0, n).Select(_ => 40 + 200 * dice.NextDouble()).Select(wide => new Rect(-wide / 2, -36, wide, 46))];
                var stars = NightSkyStyle.Arrange(inks, field, 48, i % 2 == 1, Rect.Empty, new Random(i));
                Rect[] sung = [.. stars.Select((star, k) => NightSkyStyle.Box(star.At, star.Side, inks[k], 48, 1))];
                for (int a = 0; a < n; a++)
                    if (!Rect.Inflate(field, 1, 10).Contains(NightSkyStyle.Box(stars[a].At, stars[a].Side, inks[a], 48, 0)) || sung.Where((box, b) => b != a && box.IntersectsWith(sung[a])).Any()) clashes++;
            }
        Check(clashes == 0, $"Night Sky keeps its words on screen and off each other{(clashes > 0 ? $" ({clashes} of 560 don't)" : "")}");
        Check(Lrc.ContainsWordTags("[00:05.00]<00:05.00>One <00:05.40>two") && !Lrc.ContainsWordTags("[00:05.00]One two"), "detects enhanced word-timed LRC tags");
        var srt = Lrc.ParseAny("1\n00:00:01,000 --> 00:00:03,500\nHello world\n\n2\n00:00:04,000 --> 00:00:06,000\nSecond line");
        Check(srt.Count == 2 && srt[0].Start == 1 && srt[0].Text == "Hello world" && srt[1].Start == 4, "parses SRT subtitle lyric files");
        var ttml = Lrc.ParseAny("<tt><body><div><p begin=\"00:01.00\" end=\"00:03.00\"><span begin=\"00:01.00\" end=\"00:01.80\">Neon</span> <span begin=\"00:01.80\" end=\"00:02.90\">rain</span></p></div></body></tt>");
        Check(ttml.Count == 1 && ttml[0].Words.Count == 2 && Math.Abs(ttml[0].Words[1].Start - 1.8) < 0.01 && Lrc.HasExplicitWordTimes("<tt><span begin=\"00:01.00\">a</span></tt>"), "parses word-timed TTML lyric files");
        Check(Controller.TryHex("#FF55AA", out var parsedHex) && parsedHex == Color.FromRgb(0xFF, 0x55, 0xAA)
            && Controller.TryHex("00ffcc", out var bareHex) && bareHex == Color.FromRgb(0x00, 0xFF, 0xCC)
            && !Controller.TryHex("#ZZZ", out _) && !Controller.TryHex("12345", out _), "parses valid hex colours and rejects malformed input");
        string testDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WordGlowTest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SongStore(System.IO.Path.Combine(testDir, "songs.json"), System.IO.Path.Combine(testDir, "cache"));
            store.RememberTrack("k1", "Song A", "Artist A");
            store.SetOffset("k1", -0.3);
            store.SetCustomLrc("k1", "C:\\test.lrc");
            store.WriteCachedLrc("cache-key-1", "[00:01.00]Hello world");
            var reloaded = new SongStore(System.IO.Path.Combine(testDir, "songs.json"), System.IO.Path.Combine(testDir, "cache"));
            Check(reloaded.Get("k1").Offset == -0.3 && reloaded.Get("k1").CustomLrc == "C:\\test.lrc" && reloaded.ReadCachedLrc("cache-key-1") == "[00:01.00]Hello world" && reloaded.ClearCache() == 1 && reloaded.CachedCount == 0,
                "SongStore persists per-song offsets, custom .lrc links, and disk-cached lyrics atomically");
        }
        finally
        {
            try { System.IO.Directory.Delete(testDir, recursive: true); } catch { }
        }
        Check(Settings.Read("{}") is { GlobalHotkeys: false, HideInFullscreen: false, Glow: false }, "global hotkeys, fullscreen hide, and edge glow all default to off");
        var longLine = Lrc.Parse("[00:01.00]Walking through the midnight boulevard beneath a thousand silver lanterns tonight\n[00:09.00]");
        foreach (var name in new[] { "Cassette", "Ribbon", "Branches", "Karaoke" })
        {
            var look = Looks.Make(name);
            string err = "";
            try
            {
                foreach (var place in new[] { Place.Bottom, Place.Top, Place.Middle, Place.Stage })
                {
                    look.Place = place;
                    look.Fit(place == Place.Stage ? new Size(1120, 490) : look.Design);
                    look.Render(longLine, 0, 4.5, 1 / 30.0);
                    _ = Shots.Render(look.Root, 0.5);
                }
            }
            catch (Exception ex) { err = ex.Message; }
            Check(err == "", $"{name} lays out and renders a 10-word line cleanly on desktop and stage");
        }
        Check(Pictures.Of.Keys.All(word => Pictures.Draw(word, 100) is not null), "every word in the picture list has a picture on this PC");
        foreach (var name in Looks.Names)
        {
            var look = Looks.Make(name);
            string error = "";
            try
            {
                // The whole demo, then seeks back and forth. Then the same style again elsewhere, as when the song, size or colours change.
                foreach (var place in Enum.GetValues<Place>())
                {
                    look.Place = place;
                    look.Fit(look.Design);
                    foreach (double t in Enumerable.Range(0, place == Place.Bottom ? 24 * 30 : 0).Select(f => f / 30.0).Concat([3, 15, 0.5, 21, 2]))
                        if (Lrc.PickIndex(demo, t) is int i and >= 0) look.Render(demo, i, t, 1 / 30.0);
                }
            }
            catch (Exception ex)
            {
                error = ": " + ex.Message;
            }
            Check(error == "", $"the {name} style plays the demo, seeks and starts over without errors{error}");
        }

        Console.WriteLine(failed == 0 ? "all checks passed" : $"{failed} check(s) failed");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>BGRA pixels: so many of each colour.</summary>
    static byte[] Image(params (int Count, byte R, byte G, byte B)[] parts) =>
        parts.SelectMany(p => Enumerable.Range(0, p.Count).SelectMany(_ => new[] { p.B, p.G, p.R, (byte)255 })).ToArray();
}
