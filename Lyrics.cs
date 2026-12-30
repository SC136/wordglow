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

/// <summary>Keeps one lookup current while the player reports the title and length in separate updates.</summary>
sealed class LyricLookup
{
    CancellationTokenSource? _request;
    double _duration, _candidate;
    int _retries;
    long _retryAt = long.MaxValue;

    public void Reset()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        _candidate = 0;
        _retries = 0;
        _retryAt = long.MaxValue;
    }

    /// <summary>Called on each poll. Ignore missing times and small fluctuations. Confirm a correction twice
    /// so a single bad sample or a moving end time doesn't continually restart the search.</summary>
    public CancellationToken? Poll(double duration, long now)
    {
        if (_request is not null)
        {
            bool corrected = duration > 0 && (_duration <= 0 || Math.Abs(duration - _duration) >= 1);
            if (corrected)
            {
                if (_candidate == 0 || Math.Abs(_candidate - duration) > 0.05)
                {
                    _candidate = duration;
                    return null;
                }
                Reset();
            }
            else
            {
                _candidate = 0;
                if (now < _retryAt) return null;
                _request.Dispose();
            }
        }
        _duration = duration;
        _retryAt = long.MaxValue;
        _request = new();
        return _request.Token;
    }

    public bool Retry(long now)
    {
        if (_retries >= 2) return false;
        _retryAt = now + (_retries == 0 ? 3000 : 10000);
        _retries++;
        return true;
    }
}

/// <summary>Looks up time-synced lyrics on LRCLIB, a free community lyrics database (no account or key).</summary>
public static partial class Lyrics
{
    static readonly HttpClient Http = MakeClient();
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly Dictionary<string, IReadOnlyList<Line>> Cache = [];

    sealed record Hit(string? TrackName, string? ArtistName, double? Duration, bool Instrumental, string? SyncedLyrics);

    static HttpClient MakeClient()
    {
        var http = new HttpClient { BaseAddress = new Uri("https://lrclib.net/"), Timeout = TimeSpan.FromSeconds(10) };
        var version = typeof(Lyrics).Assembly.GetName().Version!.ToString(3);
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"WordGlow/{version} (https://github.com/SC136/wordglow)");
        return http;
    }

    /// <summary>Synced lyrics for a track, or null when LRCLIB has none. Throws when LRCLIB can't be reached.</summary>
    public static async Task<IReadOnlyList<Line>?> FindAsync(string title, string artist, string album, double duration, CancellationToken cancel = default)
    {
        string key = $"{artist}\n{title}\n{album}\n{Math.Round(duration)}";
        if (Cache.TryGetValue(key, out var cached)) return cached;

        string clean = CleanTitle(title), first = FirstArtist(artist);
        var hit = await Exact(title, artist, album, duration, cancel)
            ?? Best(await Search(Query(("track_name", clean), ("artist_name", first)), cancel), duration)
            // Video titles often read "Artist - Song", so search the title text on its own.
            ?? Best(await Search(Query(("q", title.Contains(" - ") ? clean : $"{clean} {first}")), cancel), duration);

        if (hit?.SyncedLyrics is not { Length: > 0 } lrc) return null;
        var lines = Lrc.Parse(lrc, duration);
        if (Lrc.NextSungIndex(lines, 0) < 0) return null;
        Cache[key] = lines;
        return lines;
    }

    static async Task<Hit?> Exact(string title, string artist, string album, double duration, CancellationToken cancel)
    {
        if (artist.Length == 0 || album.Length == 0 || duration <= 0) return null;   // the exact lookup needs all four
        var hit = await Fetch<Hit>("api/get?" + Query(("track_name", title), ("artist_name", artist), ("album_name", album),
            ("duration", Math.Round(duration).ToString(CultureInfo.InvariantCulture))), cancel);
        return hit is { Instrumental: false, SyncedLyrics.Length: > 0 } ? hit : null;
    }

    static async Task<Hit[]> Search(string query, CancellationToken cancel) => await Fetch<Hit[]>("api/search?" + query, cancel) ?? [];

    static async Task<T?> Fetch<T>(string url, CancellationToken cancel)
    {
        using var response = await Http.GetAsync(url, cancel);
        if ((int)response.StatusCode is 400 or 404 or 422) return default;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json, cancel);
    }

    /// <summary>The closest-length synced result; a different cut of the song would put every line off.</summary>
    static Hit? Best(Hit[] hits, double duration) => hits
        .Where(h => h is { Instrumental: false, SyncedLyrics.Length: > 0 })
        .Select(h => (Hit: h, Off: duration > 0 && h.Duration is double d ? Math.Abs(d - duration) : 0))
        .Where(x => x.Off <= 8)
        .OrderBy(x => x.Off)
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
