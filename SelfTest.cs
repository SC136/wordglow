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

        var red = Palette.FromPixels(Image((700, 128, 128, 128), (300, 220, 40, 40)), 40);
        Check(red.Accent.R > red.Accent.G + 60 && red.Accent.R > red.Accent.B + 60, "a grey cover with a red patch gets red highlights");
        var blue = Palette.FromPixels(Image((600, 15, 15, 25), (400, 40, 90, 230)), 40);
        Check(blue.Accent.B > blue.Accent.R + 60 && blue.Accent.B > blue.Accent.G, "a dark cover with some blue gets blue, not black");
        Check(Palette.FromPixels(Image((1000, 90, 90, 90)), 40) == Palette.Neutral, "a black-and-white cover gets neutral colours");
        Check(Palette.Hsl(0, 1, 0.5) == Colors.Red && Palette.Hsl(240, 1, 0.5) == Colors.Blue, "turns hue into colour");

        var demo = Lrc.Parse(Demo.Text, Demo.Length);
        foreach (var name in Looks.Names)
        {
            var look = Looks.Make(name);
            string error = "";
            try
            {
                // The whole demo, then seeks back and forth. Then the same style again elsewhere, as when the song, size or colours change.
                foreach (var place in new[] { Place.Bottom, Place.Top, Place.Middle })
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
