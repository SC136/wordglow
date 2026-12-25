using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WordGlow;

/// <summary>A word with its sung time. Glued words are shown with no space before them (CJK characters).</summary>
public sealed record Word(string Text, double Start, double End, bool Glued = false);
public sealed record Line(double Start, double End, string Text, IReadOnlyList<Word> Words);

/// <summary>Looks up time-synced lyrics on LRCLIB, a free community lyrics database (no account or key).</summary>
public static partial class Lyrics
{
    static readonly HttpClient Http = MakeClient();
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (IReadOnlyList<Line>? Lines, bool WordTimed)> Cache = [];

    public static void ClearMemoryCache() => Cache.Clear();

    sealed record Hit(string? TrackName, string? ArtistName, double? Duration, bool Instrumental, string? SyncedLyrics);
    public sealed record LookupResult(IReadOnlyList<Line>? Lines, string Source, bool WordTimed);

    static HttpClient MakeClient()
    {
        var http = new HttpClient { BaseAddress = new Uri("https://lrclib.net/"), Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WordGlow/1.0 (desktop lyrics overlay)");
        return http;
    }

    /// <summary>Synced lyrics for a track, or null when LRCLIB has none. Throws when LRCLIB can't be reached.</summary>
    public static async Task<IReadOnlyList<Line>?> FindAsync(string title, string artist, string album, double duration) =>
        (await FindDetailedAsync(title, artist, album, duration)).Lines;

    /// <summary>Looks up synced lyrics using disk cache first, then LRCLIB, returning source and word-timing precision.</summary>
    internal static async Task<LookupResult> FindDetailedAsync(string title, string artist, string album, double duration, SongStore? store = null)
    {
        string key = $"{artist}\n{title}\n{album}\n{Math.Round(duration)}";
        if (Cache.TryGetValue(key, out var cached))
            return new LookupResult(cached.Lines, cached.Lines is null ? "LRCLIB (none)" : "Memory cache", cached.WordTimed);

        if (store?.ReadCachedLrc(key) is { Length: > 0 } diskLrc)
        {
            var diskLines = Lrc.Parse(diskLrc, duration);
            if (diskLines.Any(l => l.Words.Count > 0))
            {
                bool wordTimed = Lrc.ContainsWordTags(diskLrc);
                Cache[key] = (diskLines, wordTimed);
                return new LookupResult(diskLines, "Disk cache", wordTimed);
            }
        }

        string clean = CleanTitle(title), first = FirstArtist(artist);
        var hit = await Exact(title, artist, album, duration)
            ?? Best(await Search(Query(("track_name", clean), ("artist_name", first))), duration)
            // Video titles often read "Artist - Song", so search the title text on its own.
            ?? Best(await Search(Query(("q", title.Contains(" - ") ? clean : $"{clean} {first}"))), duration);

        string? raw = hit?.SyncedLyrics is { Length: > 0 } lrc ? lrc : null;
        IReadOnlyList<Line>? lines = raw is null ? null : Lrc.Parse(raw, duration);
        bool tagged = raw is not null && Lrc.ContainsWordTags(raw);
        Cache[key] = (lines, tagged);
        if (raw is not null) store?.WriteCachedLrc(key, raw);
        return new LookupResult(lines, raw is null ? "LRCLIB (none)" : "LRCLIB", tagged);
    }

    static async Task<Hit?> Exact(string title, string artist, string album, double duration)
    {
        if (artist.Length == 0 || album.Length == 0 || duration <= 0) return null;   // the exact lookup needs all four
        var hit = await Fetch<Hit>("api/get?" + Query(("track_name", title), ("artist_name", artist), ("album_name", album),
            ("duration", Math.Round(duration).ToString(CultureInfo.InvariantCulture))));
        return hit is { Instrumental: false, SyncedLyrics.Length: > 0 } ? hit : null;
    }

    static async Task<Hit[]> Search(string query) => await Fetch<Hit[]>("api/search?" + query) ?? [];

    static async Task<T?> Fetch<T>(string url)
    {
        using var response = await Http.GetAsync(url);
        if ((int)response.StatusCode is >= 400 and < 500) return default;   // not found or unusable query: no lyrics, not an outage
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json);
    }

    /// <summary>The closest-length synced result, preferring enhanced word-timed lyrics when multiple hits match.</summary>
    static Hit? Best(Hit[] hits, double duration) => hits
        .Where(h => h is { Instrumental: false, SyncedLyrics.Length: > 0 })
        .Select(h => (Hit: h, Off: duration > 0 && h.Duration is double d ? Math.Abs(d - duration) : 0, Tagged: Lrc.ContainsWordTags(h.SyncedLyrics!)))
        .Where(x => x.Off <= 8)
        .OrderByDescending(x => x.Tagged)
        .ThenBy(x => x.Off)
        .Select(x => x.Hit)
        .FirstOrDefault();

    static string Query(params (string Name, string Value)[] parts) => string.Join("&", parts
        .Where(p => p.Value.Trim().Length > 0)
        .Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value.Trim())}"));

    [GeneratedRegex(@"\s*[(\[][^)\]]*\b(feat\.?|ft\.?|with|remaster(ed)?|live|version|edit|mix|mono|stereo|deluxe|bonus|official|video|audio|lyrics?|visuali[sz]er)\b[^)\]]*[)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"\s+-\s+[^-]*\b(remaster(ed)?|live|version|edit|mix|mono|stereo|deluxe|bonus)\b.*$", RegexOptions.IgnoreCase)]
    private static partial Regex DashSuffix();

    /// <summary>"Song - Remastered 2011" and "Song (feat. X)" become "Song".</summary>
    public static string CleanTitle(string title) => DashSuffix().Replace(Bracketed().Replace(title, ""), "").Trim();

    static string FirstArtist(string artist) => artist.Split(',')[0].Trim();
}

/// <summary>Turns LRC text into lines whose words each have a start and end time.</summary>
public static partial class Lrc
{
    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)\]")] private static partial Regex LineTag();
    [GeneratedRegex(@"<(\d{1,3}):(\d{1,2}(?:[.:]\d{1,3})?)>")] private static partial Regex WordTag();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();

    public static bool ContainsWordTags(string lrc) => WordTag().IsMatch(lrc);

    /// <summary>Whether raw lyrics (.lrc, .ttml, or .srt) contain explicit per-word timing.</summary>
    public static bool HasExplicitWordTimes(string raw)
    {
        if (ContainsWordTags(raw)) return true;
        string trimmed = raw.TrimStart();
        if (!trimmed.StartsWith('<')) return false;
        return raw.Contains("<span", StringComparison.OrdinalIgnoreCase) && raw.Contains("begin=", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses timed lyrics in .lrc / .elrc, .srt, or Apple Music .ttml format.</summary>
    public static List<Line> ParseAny(string raw, double songEnd = 0)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        string trimmed = raw.TrimStart();
        if (trimmed.StartsWith('<'))
        {
            var ttml = ParseTtml(raw, songEnd);
            if (ttml.Count > 0) return ttml;
        }
        if (SrtRange().IsMatch(raw))
        {
            var srt = ParseSrt(raw, songEnd);
            if (srt.Count > 0) return srt;
        }
        return Parse(raw, songEnd);
    }

    [GeneratedRegex(@"(\d{2}):(\d{2}):(\d{2})[,.](\d{3})\s*-->\s*(\d{2}):(\d{2}):(\d{2})[,.](\d{3})")]
    private static partial Regex SrtRange();

    static List<Line> ParseSrt(string raw, double songEnd)
    {
        var blocks = Regex.Split(raw.Replace("\r\n", "\n"), @"\n{2,}");
        var lines = new List<Line>();
        foreach (string block in blocks)
        {
            var rows = block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            int timeRow = Array.FindIndex(rows, r => SrtRange().IsMatch(r));
            if (timeRow < 0 || timeRow + 1 >= rows.Length) continue;
            var m = SrtRange().Match(rows[timeRow]);
            double start = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600
                + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60
                + int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)
                + int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) / 1000.0;
            double end = int.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture) * 3600
                + int.Parse(m.Groups[6].Value, CultureInfo.InvariantCulture) * 60
                + int.Parse(m.Groups[7].Value, CultureInfo.InvariantCulture)
                + int.Parse(m.Groups[8].Value, CultureInfo.InvariantCulture) / 1000.0;
            string text = Spaces().Replace(string.Join(" ", rows[(timeRow + 1)..]), " ").Trim();
            if (text.Length == 0) continue;
            double perSyl = Math.Clamp((end - start) / Math.Max(1, Tokens(text).Sum(t => Syllables(t.Text))), 0.12, 0.6);
            lines.Add(new Line(start, Math.Max(end, start + 0.3), text, Estimate(Tokens(text), start, Math.Max(end, start + 0.3), perSyl)));
        }
        return [.. lines.OrderBy(l => l.Start)];
    }

    static List<Line> ParseTtml(string raw, double songEnd)
    {
        try
        {
            var doc = System.Xml.Linq.XDocument.Parse(raw);
            var result = new List<Line>();
            foreach (var p in doc.Descendants().Where(e => e.Name.LocalName == "p"))
            {
                if (!TryTtmlTime(p.Attribute("begin")?.Value, out double start)) continue;
                double end = TryTtmlTime(p.Attribute("end")?.Value, out double eVal) ? eVal : (songEnd > start ? songEnd : start + 4);
                var spans = p.Elements().Where(e => e.Name.LocalName == "span" && e.Attribute("begin") is not null).ToList();
                if (spans.Count > 0)
                {
                    var words = new List<Word>();
                    foreach (var sp in spans)
                    {
                        string text = Spaces().Replace(sp.Value, " ").Trim();
                        if (text.Length == 0 || !TryTtmlTime(sp.Attribute("begin")?.Value, out double ws)) continue;
                        double we = TryTtmlTime(sp.Attribute("end")?.Value, out double weVal) ? weVal : Math.Max(ws + 0.15, end);
                        words.Add(new Word(text, ws, Math.Max(ws, we), false));
                    }
                    if (words.Count > 0)
                    {
                        string joined = string.Join(" ", words.Select(w => w.Text));
                        result.Add(new Line(start, Math.Max(end, words[^1].End), joined, words));
                        continue;
                    }
                }
                string plain = Spaces().Replace(p.Value, " ").Trim();
                if (plain.Length == 0) continue;
                double perSyl = Math.Clamp((end - start) / Math.Max(1, Tokens(plain).Sum(t => Syllables(t.Text))), 0.12, 0.6);
                result.Add(new Line(start, Math.Max(end, start + 0.3), plain, Estimate(Tokens(plain), start, Math.Max(end, start + 0.3), perSyl)));
            }
            return [.. result.OrderBy(l => l.Start)];
        }
        catch (System.Xml.XmlException)
        {
            return [];
        }
    }

    static bool TryTtmlTime(string? value, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        string s = value.Trim();
        if (s.EndsWith("ms", StringComparison.OrdinalIgnoreCase) && double.TryParse(s[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms))
        {
            seconds = ms / 1000.0;
            return true;
        }
        if (s.EndsWith('s') && double.TryParse(s[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
        {
            seconds = sec;
            return true;
        }
        var parts = s.Split(':');
        if (parts.Length is 2 or 3)
        {
            double total = 0;
            foreach (string part in parts)
            {
                if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return false;
                total = total * 60 + v;
            }
            seconds = total;
            return true;
        }
        return false;
    }

    static double Seconds(Match m) =>
        int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60
        + double.Parse(m.Groups[2].Value.Replace(':', '.'), CultureInfo.InvariantCulture);

    public static List<Line> Parse(string lrc, double songEnd = 0)
    {
        var timed = new List<(double At, string Text)>();
        foreach (var row in lrc.Split('\n'))
        {
            string s = row.Trim();
            int pos = 0;
            var times = new List<double>();
            for (var m = LineTag().Match(s); m.Success && m.Index == pos; m = LineTag().Match(s, pos))
            {
                times.Add(Seconds(m));
                pos = m.Index + m.Length;
            }
            foreach (double at in times) timed.Add((at, s[pos..].Trim()));   // "[00:12.00][01:40.00]chorus" repeats a line
        }
        timed = [.. timed.OrderBy(t => t.At)];
        string[] plain = [.. timed.Select(t => Spaces().Replace(WordTag().Replace(t.Text, ""), " ").Trim())];

        // Seconds per syllable for this song. The median shrugs off lines followed by long instrumental breaks.
        var pace = new List<double>();
        for (int i = 0; i + 1 < timed.Count; i++)
        {
            int syllables = Tokens(plain[i]).Sum(t => Syllables(t.Text));
            if (syllables > 0) pace.Add((timed[i + 1].At - timed[i].At) / syllables);
        }
        pace.Sort();
        double perSyllable = pace.Count > 0 ? Math.Clamp(pace[pace.Count / 2], 0.12, 0.6) : 0.3;

        var lines = new List<Line>(timed.Count);
        for (int i = 0; i < timed.Count; i++)
        {
            double start = timed[i].At;
            double end = i + 1 < timed.Count ? timed[i + 1].At : songEnd > start + 0.5 ? songEnd : start + 5;
            var words = WordTag().IsMatch(timed[i].Text)
                ? Tagged(timed[i].Text, start, end)
                : Estimate(Tokens(plain[i]), start, end, perSyllable);
            lines.Add(new Line(start, end, plain[i], words));
        }
        return lines;
    }

    // Enhanced LRC tags each word with its own start: "<00:12.30>word".
    static List<Word> Tagged(string text, double lineStart, double lineEnd)
    {
        var tags = WordTag().Matches(text);
        var words = new List<Word>();
        string lead = text[..tags[0].Index].Trim();
        if (lead.Length > 0) words.Add(new Word(lead, lineStart, Seconds(tags[0])));
        for (int k = 0; k < tags.Count; k++)
        {
            int from = tags[k].Index + tags[k].Length, to = k + 1 < tags.Count ? tags[k + 1].Index : text.Length;
            string word = text[from..to].Trim();
            if (word.Length == 0) continue;   // a closing tag only marks when the last word ends
            double start = Seconds(tags[k]);
            bool glued = words.Count > 0 && !char.IsWhiteSpace(text[tags[k].Index - 1]);   // "<..>beau<..>ti<..>ful" stays one word on screen
            words.Add(new Word(word, start, Math.Max(start, k + 1 < tags.Count ? Seconds(tags[k + 1]) : lineEnd), glued));
        }
        return words;
    }

    // Plain LRC only times whole lines, so spread each line's words by syllable count.
    static List<Word> Estimate((string Text, bool Glued)[] tokens, double start, double end, double perSyllable)
    {
        var words = new List<Word>(tokens.Length);
        if (tokens.Length == 0) return words;
        int[] syllables = [.. tokens.Select(t => Syllables(t.Text))];
        // Punctuation leaves a breath before the next word.
        double[] rest = [.. tokens.Select((t, i) => i == tokens.Length - 1 ? 0 : t.Text[^1] switch
        {
            ',' or ';' or ':' or '、' => 0.6,
            '.' or '!' or '?' or '。' or '！' or '？' => 0.9,
            _ => 0.0,
        })];
        double weight = syllables.Sum() + rest.Sum();
        double gap = Math.Max(0, end - start);
        // Sing at the song's pace, not across a long break that follows the line.
        double sung = Math.Max(Math.Min(gap * 0.92, weight * perSyllable), Math.Min(gap, 0.3));
        double unit = sung / weight, at = start;
        for (int i = 0; i < tokens.Length; i++)
        {
            double length = syllables[i] * unit;
            words.Add(new Word(tokens[i].Text, at, at + length, tokens[i].Glued));
            at += length + rest[i] * unit;
        }
        return words;
    }

    /// <summary>Words split on spaces. Chinese and Japanese have no spaces, so each character is its own word, glued to the one before.</summary>
    static (string Text, bool Glued)[] Tokens(string text)
    {
        var tokens = new List<(string, bool)>();
        var word = new StringBuilder();
        foreach (var chunk in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool glued = false, cjkWord = false;
            foreach (char c in chunk)
            {
                bool cjk = IsCjk(c);
                // Punctuation, small kana and the long-vowel mark belong to the character before them.
                bool trails = char.IsPunctuation(c) || "ぁぃぅぇぉっゃゅょゎァィゥェォッャュョヮヵヶー".Contains(c);
                if (word.Length > 0 && !trails && (cjk || cjkWord))
                {
                    tokens.Add((word.ToString(), glued));
                    word.Clear();
                    glued = true;
                }
                if (word.Length == 0) cjkWord = cjk;
                word.Append(c);
            }
            tokens.Add((word.ToString(), glued));
            word.Clear();
        }
        return [.. tokens];
    }

    // Hiragana, katakana and CJK ideographs. Korean already puts spaces between words.
    static bool IsCjk(char c) => c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '䶿' or >= '一' and <= '鿿' or >= '豈' and <= '﫿';

    /// <summary>Rough syllable count: vowel groups for Latin script, one per letter for scripts like CJK or Devanagari (vowel signs aren't letters).</summary>
    public static int Syllables(string word)
    {
        string w = new([.. word.ToLowerInvariant().Where(char.IsLetter)]);
        if (w.Length == 0) return 1;
        if (!w.Any(c => c < 'ɐ')) return w.Length;
        int groups = 0;
        bool inVowel = false;
        foreach (char c in w)
        {
            bool vowel = "aeiouyàáâãäåæèéêëìíîïòóôõöøùúûüýÿœ".Contains(c);
            if (vowel && !inVowel) groups++;
            inVowel = vowel;
        }
        if (groups > 1 && w.EndsWith('e') && !w.EndsWith("le")) groups--;   // silent e: "time", "love"
        return Math.Max(1, groups);
    }

    /// <summary>The line to show at song time t: the one being sung, or the next one just before it starts.</summary>
    public static Line? Pick(IReadOnlyList<Line> lines, double t) => PickIndex(lines, t) is int i and >= 0 ? lines[i] : null;

    /// <summary>Index of the line to show at song time t, or -1 for none.</summary>
    public static int PickIndex(IReadOnlyList<Line> lines, double t)
    {
        int at = -1;
        while (at + 1 < lines.Count && lines[at + 1].Start <= t) at++;
        if (at >= 0 && lines[at].Words.Count > 0 && t - lines[at].Words[^1].End < 4) return at;
        int next = NextSungIndex(lines, at + 1);
        return next >= 0 && lines[next].Start - t < 2.5 ? next : -1;
    }

    public static Line? NextSung(IReadOnlyList<Line> lines, int from) => NextSungIndex(lines, from) is int i and >= 0 ? lines[i] : null;

    public static int NextSungIndex(IReadOnlyList<Line> lines, int from)
    {
        for (int i = Math.Max(0, from); i < lines.Count; i++)
            if (lines[i].Words.Count > 0) return i;
        return -1;
    }
}
