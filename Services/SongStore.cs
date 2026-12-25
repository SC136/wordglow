using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WordGlow;

/// <summary>Shared app-data paths and crash-safe file helpers.</summary>
static class AppPaths
{
    internal static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WordGlow" + Program.Profile);

    internal static string SettingsFile => Path.Combine(Root, "settings.json");
    internal static string SongsFile => Path.Combine(Root, "songs.json");
    internal static string CacheDir => Path.Combine(Root, "lyrics-cache");
    internal static string CrashLog => Path.Combine(Root, "crash.log");

    /// <summary>Writes text atomically via a sibling temp file so a crash or power cut never leaves corrupt JSON.</summary>
    internal static void WriteAtomic(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, content, Encoding.UTF8);
        File.Move(temp, path, overwrite: true);
    }

    internal static void LogError(string context, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Root);
            if (File.Exists(CrashLog) && new FileInfo(CrashLog).Length > 256 * 1024)
                File.WriteAllText(CrashLog, "", Encoding.UTF8);
            File.AppendAllText(CrashLog, $"[{DateTimeOffset.Now:O}] {context}\n{ex}\n\n", Encoding.UTF8);
        }
        catch (Exception)
        {
            // Logging must never take down the app.
        }
    }
}

/// <summary>Per-song user memory: timing offset (seconds), optional custom .lrc path, optional preferred style, and last-played metadata.</summary>
sealed record SongEntry(
    string Title = "",
    string Artist = "",
    double Offset = 0,
    string CustomLrc = "",
    string Style = "",
    long LastPlayedUtc = 0);

/// <summary>Persists per-song timing offsets, custom .lrc links, and disk-cached LRCLIB files.</summary>
sealed class SongStore
{
    const int MaxHistory = 200;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    readonly string _songsPath;
    readonly string _cacheDir;
    readonly Dictionary<string, SongEntry> _entries = new(StringComparer.Ordinal);

    internal SongStore(string? songsPath = null, string? cacheDir = null)
    {
        _songsPath = songsPath ?? AppPaths.SongsFile;
        _cacheDir = cacheDir ?? AppPaths.CacheDir;
        Load();
    }

    internal int CachedCount
    {
        get
        {
            try { return Directory.Exists(_cacheDir) ? Directory.EnumerateFiles(_cacheDir, "*.lrc").Count() : 0; }
            catch (IOException) { return 0; }
        }
    }

    internal SongEntry Get(string key) => _entries.TryGetValue(key, out var entry) ? entry : new();

    internal void RememberTrack(string key, string title, string artist)
    {
        if (key.Length == 0) return;
        var current = Get(key);
        _entries[key] = current with
        {
            Title = title,
            Artist = artist,
            LastPlayedUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        Prune();
        Save();
    }

    internal void SetOffset(string key, double offset)
    {
        if (key.Length == 0) return;
        double clean = Math.Round(Math.Clamp(offset, -30, 30), 2);
        var current = Get(key);
        _entries[key] = current with { Offset = clean, LastPlayedUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
        Save();
    }

    internal void SetCustomLrc(string key, string path)
    {
        if (key.Length == 0) return;
        var current = Get(key);
        _entries[key] = current with { CustomLrc = path, LastPlayedUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
        Save();
    }

    internal void ClearCustomLrc(string key) => SetCustomLrc(key, "");

    internal void SetStyle(string key, string style)
    {
        if (key.Length == 0) return;
        var current = Get(key);
        _entries[key] = current with { Style = style, LastPlayedUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
        Save();
    }

    internal string? ReadCachedLrc(string cacheKey)
    {
        try
        {
            string file = CacheFile(cacheKey);
            return File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal void WriteCachedLrc(string cacheKey, string rawLrc)
    {
        if (string.IsNullOrWhiteSpace(rawLrc)) return;
        try
        {
            Directory.CreateDirectory(_cacheDir);
            AppPaths.WriteAtomic(CacheFile(cacheKey), rawLrc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Cache failures shouldn't interrupt playback.
        }
    }

    internal int ClearCache()
    {
        int removed = 0;
        try
        {
            if (!Directory.Exists(_cacheDir)) return 0;
            foreach (string file in Directory.EnumerateFiles(_cacheDir, "*.lrc"))
            {
                try { File.Delete(file); removed++; } catch (IOException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return removed;
    }

    internal IReadOnlyList<(string Key, SongEntry Entry)> Recent(int max = 25) =>
        [.. _entries.OrderByDescending(p => p.Value.LastPlayedUtc).Take(max).Select(p => (p.Key, p.Value))];

    internal string CacheFile(string cacheKey)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(cacheKey));
        return Path.Combine(_cacheDir, Convert.ToHexString(hash)[..24] + ".lrc");
    }

    void Prune()
    {
        if (_entries.Count <= MaxHistory) return;
        // Keep tracks that have custom offsets or custom .lrc files before dropping plain history entries.
        var drop = _entries
            .Where(p => p.Value.Offset == 0 && p.Value.CustomLrc.Length == 0 && p.Value.Style.Length == 0)
            .OrderBy(p => p.Value.LastPlayedUtc)
            .Take(_entries.Count - MaxHistory)
            .Select(p => p.Key)
            .ToList();
        foreach (string key in drop) _entries.Remove(key);
    }

    void Load()
    {
        try
        {
            if (!File.Exists(_songsPath)) return;
            var loaded = JsonSerializer.Deserialize<Dictionary<string, SongEntry>>(File.ReadAllText(_songsPath, Encoding.UTF8), Json);
            if (loaded is null) return;
            foreach (var (key, entry) in loaded) _entries[key] = entry;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Damaged history file starts fresh cleanly.
        }
    }

    void Save()
    {
        try
        {
            AppPaths.WriteAtomic(_songsPath, JsonSerializer.Serialize(_entries, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
