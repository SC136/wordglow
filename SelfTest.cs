using System.Windows;
using System.Windows.Controls;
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

        var lookup = new LyricLookup();
        var stale = lookup.Poll(204, 0)!.Value;
        Check(lookup.Poll(204, 400) is null && lookup.Poll(281.2, 800) is null && !stale.IsCancellationRequested,
            "one changed length cannot displace the current lookup");
        var corrected = lookup.Poll(281.19, 1200);
        Check(stale.IsCancellationRequested && corrected is { IsCancellationRequested: false } && lookup.Poll(281.2, 1600) is null,
            "a late correction from 204 to 281 seconds replaces the stale request exactly once");
        Check(lookup.Poll(0, 2000) is null && lookup.Poll(305, 2400) is null && lookup.Poll(281.2, 2800) is null
            && lookup.Poll(281.6, 3200) is null && lookup.Poll(281.2, 60000) is null,
            "missing, briefly wrong or fluctuating times don't keep looking up a song");
        lookup.Reset();
        Check(corrected is { IsCancellationRequested: true } && lookup.Poll(0, 0) is not null
            && lookup.Poll(180, 400) is null && lookup.Poll(180, 800) is not null,
            "changing songs cancels the last lookup and accepts a length that arrives late");
        Check(lookup.Retry(1000) && lookup.Poll(180, 3999) is null && lookup.Poll(180, 4000) is not null
            && lookup.Retry(4100) && lookup.Poll(180, 14099) is null && lookup.Poll(180, 14100) is not null
            && !lookup.Retry(14200) && lookup.Poll(180, 60000) is null,
            "temporary lookup failures get two retries with increasing delays");
        Check(lookup.Poll(204, 60400) is null && lookup.Poll(204, 60800) is not null && lookup.Retry(61000),
            "a corrected duration still gets a fresh lookup after retries run out");

        var now = DateTimeOffset.Now;
        var np = new NowPlaying("app", "t", "a", "al", Duration: 11, Playing: true, Rate: 1, BasePos: 10, BaseAt: now.AddSeconds(-2));
        Check(np.PositionAt(now) == 11, "position counts on from the last update, capped at the song length");
        Check((np with { Playing = false }).PositionAt(now) == 10, "a paused position stays put");
        var jump = np.From(3, true, now);
        DateTimeOffset soon = now.AddSeconds(1), later = now.AddSeconds(3);
        Check(jump.PositionAt(soon) == 4 && !jump.SettledBy(np, soon) && !jump.SettledBy(np.From(3, false, now), soon) && jump.SettledBy(np.From(3.4, true, now), soon) && jump.SettledBy(np with { Title = "next" }, soon),
            "a jump shows at once, until the player has made it or plays another song");
        Check(jump.SettledBy(np.From(40, true, soon), later) && jump.SettledBy(np.From(3, false, now), later) && !jump.SettledBy(np, later), "a player that did something else is believed after two seconds, but not a position from before the jump");

        var song = Lrc.Parse("[00:01.00]Paper lanterns drifting home\n[00:20.00]Far away\n", 25);
        Check(ReferenceEquals(Lrc.Pick(song, 0), song[0]), "shows the first line just before it starts");
        Check(ReferenceEquals(Lrc.Pick(song, 3), song[0]), "shows the line being sung");
        Check(Lrc.Pick(song, 12) is null, "hides during a long break");
        Check(ReferenceEquals(Lrc.Pick(song, 18), song[1]), "shows the next line just before it starts");

        var parts = SeekBar.Parts(Lrc.Parse("[00:10.00]Paper lanterns drifting home\n[00:14.00]Far away\n[00:18.00]\n[00:40.00]Last call\n[00:44.00]"), 0, 60);
        Check(parts.Select(part => part.Sung).SequenceEqual([false, true, true, false, true, false]) && parts[0].To == 10 && parts[2].From == 14 && parts[4].From == 40, "the song's line has a dash for each sung line, and is thin between them");
        Check(parts[0].From == 0 && parts[^1].To == 60 && parts.Zip(parts.Skip(1)).All(pair => pair.First.To == pair.Second.From) && parts.All(part => part.To > part.From), "it runs from start to end without gaps");
        Check(SeekBar.Parts(song, 0.75, 25).Last(part => part.Sung).From == 19.25, "its dashes move with the timing");
        Check(SeekBar.Parts(null, 0, 60).SequenceEqual([(0, 60, true)]) && SeekBar.Clock(83.9) == "1:23" && SeekBar.Clock(3600) == "1:00:00", "a song without lyrics is one dash, and times read as on a clock");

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
        Check(Settings.Read("""{"Style":"Gone","Colours":"Gone"}""") is { Style: "Flow", Colours: "" } && Settings.Read("""{"Colours":"Neon"}""").Colours == "Neon", "goes back to the usual when a saved style or its colours are gone");
        Check(Settings.Read("""{"Style":"Neon"}""") is { Wallpaper: false, Glow: false } && Settings.Read(System.Text.Json.JsonSerializer.Serialize(new Settings(Wallpaper: true, Glow: true))) is { Wallpaper: true, Glow: true }, "leaves the desktop alone until asked, and remembers when it was");
        var centred = Looks.Make("Flow");
        centred.Place = Place.Middle;
        var spot = Overlay.Spot(centred, 1, new System.Windows.Rect(0, 30, 1440, 822));
        Check(Math.Abs(spot.Top + spot.Height / 2 - 441) < 0.01, "the middle position is the middle of the screen, minus the taskbar");

        Display laptop = new("a", true, new(0, 0, 2880, 1800), new(0, 0, 2880, 1704), 2), beside = new("b", false, new(2880, 347, 1440, 900), new(2880, 347, 1440, 900), 1);
        Check(Display.Pick([laptop, beside], "") == laptop && Display.Pick([laptop, beside], "b") == beside && Display.Pick([laptop], "b") == laptop, "the lyrics show on the screen picked for them, and on the main one while that is unplugged");
        Rect big = Overlay.Spot(centred, laptop.Scale, laptop.Work), small = Overlay.Spot(centred, beside.Scale, beside.Work);
        Check(small.Size == centred.Design && small.X + small.Width / 2 == 3600 && big.Width == 2 * small.Width && big.X + big.Width / 2 == 1440, "they are centred on either screen, and as big on both to the eye");
        Check(Display.All() is var screens && screens.Count(screen => screen.Main) == 1 && screens.DistinctBy(screen => screen.Id).Count() == screens.Length && screens.All(screen => screen.Scale >= 1 && screen.Bounds.Contains(screen.Work)), "finds this PC's screens");
        Check(Settings.Read("""{"Style":"Neon"}""").Screen == "" && Settings.Read(System.Text.Json.JsonSerializer.Serialize(new Settings(Screen: "b"))).Screen == "b", "remembers the screen, and starts on the main one");
        Check(Settings.Read("""{"Style":"Neon"}""").Lyrics && !Settings.Read(System.Text.Json.JsonSerializer.Serialize(new Settings(Lyrics: false))).Lyrics, "shows the lyrics until they are switched off, and remembers that");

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
        Check(ReelStyle.Stack(demo[2].Words).SequenceEqual([(0, 1), (1, 2), (3, 1), (4, 2), (6, 1)]), "Reel gives each word a frame, and little words share");
        var rap = Enumerable.Range(0, 12).Select(i => new Word("quick", i * 0.12, i * 0.12 + 0.12, false)).ToList();
        Check(ReelStyle.Stack(rap).SequenceEqual(Enumerable.Range(0, 6).Select(i => (i * 2, 2))), "Reel puts words sung too fast to follow together");
        var apart = Lrc.Parse("[00:01.00]First light\n[00:20.00]Second song\n[00:24.00]");
        static byte[] See(string style, IReadOnlyList<Line> lines, int from, int to, bool around = false)   // what a style shows after running from one second to another, or what it draws outside its box
        {
            const double Edge = 40;
            var look = Looks.Make(style);
            look.Fit(look.Design);
            look.Root.ClipToBounds = !around;
            for (int n = from * 30; n < to * 30; n++)
                if (Lrc.PickIndex(lines, n / 30.0) is int i and >= 0) look.Render(lines, i, n / 30.0, 1 / 30.0);
            Canvas.SetLeft(look.Root, Edge);
            Canvas.SetTop(look.Root, Edge);
            var box = new Rect(Edge, Edge, look.Design.Width, look.Design.Height);
            var scene = new Canvas { Width = box.Right + Edge, Height = box.Bottom + Edge, Children = { look.Root } };
            if (around) scene.Clip = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, scene.Width, scene.Height)), new RectangleGeometry(box));
            var sight = Shots.Render(scene, 0.25);
            var seen = new byte[sight.PixelWidth * sight.PixelHeight * 4];
            sight.CopyPixels(seen, sight.PixelWidth * 4, 0);
            return seen;
        }
        Check(See("Reel", apart, 0, 19) is var shown && shown.Any(b => b != 0) && shown.SequenceEqual(See("Reel", apart, 10, 19)), "Reel doesn't bring the last line back after a long break");

        // Long lines, accents, the signs over Hindi, and a very long word. The record and the film run out of the box on purpose.
        var wide = Lrc.Parse("""
            [00:01.00]All the lights along the river are burning low tonight and I am walking home alone
            [00:05.00]Every window that I pass is telling me the story that I never told to anyone before
            [00:09.00]Été à Nîmes
            [00:13.00]अविस्मरणीय मुलाकातें
            [00:17.00]സ്വപ്നങ്ങളിലൂടെയൊഴുകിയെത്തുന്നു
            [00:21.00]
            """);
        foreach (var name in Looks.Names.Except(["Vinyl", "Reel"]))
        {
            var cut = Enumerable.Range(0, 5).Where(i => See(name, wide, 1 + i * 4, 4 + i * 4, true).Where((_, b) => b % 4 == 3).Any(alpha => alpha > 128)).ToList();
            Check(cut.Count == 0, $"the {name} style cuts nothing off long lines and tall letters{string.Concat(cut.Select(i => ": " + wide[i].Text))}");
        }
        var bar = VinylStyle.Curve(new RectangleGeometry(new Rect(0, -10, 600, 10)), 300, 569).Bounds;
        Check(Math.Abs(bar.Top + 10) < 0.1 && Math.Abs(bar.Bottom - 569 * (1 - Math.Cos(300 / 569.0))) < 0.1, "Vinyl bends words of joined letters round the record");
        byte[] Board(string last) => See("LED", Lrc.Parse($"[00:01.00]{string.Join(" ", Enumerable.Repeat("again", 60))} {last}\n[00:20.00]"), 1, 19);
        Check(!Board("one").SequenceEqual(Board("two")), "LED rolls a line too long for the board up to its last word");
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
