using System.IO;
using Windows.Media.Control;

namespace WordGlow;

/// <summary>What Windows says is playing, with enough timing to extrapolate the position between polls.</summary>
public sealed record NowPlaying(
    string App, string Title, string Artist, string Album,
    double Duration, bool Playing, double Rate, double BasePos, DateTimeOffset BaseAt)
{
    public string Key => $"{Artist}\n{Title}\n{Album}";
    public string Label => Artist.Length == 0 ? Title : $"{Artist} – {Title}";

    /// <summary>Song position in seconds. Players update the timeline rarely (Spotify only on play, pause and seek), so count on from the last update.</summary>
    public double PositionAt(DateTimeOffset now)
    {
        double p = BasePos + (Playing ? (now - BaseAt).TotalSeconds * Rate : 0);
        return Math.Max(0, Duration > 0 ? Math.Min(p, Duration) : p);
    }
}

/// <summary>Reads the media session shown in Windows' media controls: Spotify, Apple Music, browsers and the rest.</summary>
public sealed class MediaWatcher
{
    /// <summary>Part of the name of the one player to listen to, for tests; empty for all.</summary>
    internal static string Only { get; set; } = "";

    GlobalSystemMediaTransportControlsSessionManager? _manager;

    public async Task<NowPlaying?> PollAsync()
    {
        var session = await SessionAsync();
        if (session is null) return null;

        var media = await session.TryGetMediaPropertiesAsync();
        if (media is null || string.IsNullOrWhiteSpace(media.Title)) return null;   // players blank the title between songs
        var timeline = session.GetTimelineProperties();
        var playback = session.GetPlaybackInfo();

        var now = DateTimeOffset.Now;
        var at = timeline.LastUpdatedTime;
        if (at > now || now - at > TimeSpan.FromDays(1)) at = now;   // some players never set it

        return new NowPlaying(
            session.SourceAppUserModelId ?? "",
            media.Title, media.Artist ?? "", media.AlbumTitle ?? "",
            Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds),
            IsPlaying(playback),
            playback?.PlaybackRate is double rate && rate > 0 ? rate : 1,
            (timeline.Position - timeline.StartTime).TotalSeconds,
            at);
    }

    /// <summary>The cover art of what's playing, as image file bytes, or null when the player shares none.</summary>
    public async Task<byte[]?> ArtAsync()
    {
        var session = await SessionAsync();
        var media = session is null ? null : await session.TryGetMediaPropertiesAsync();
        if (media?.Thumbnail is null) return null;
        using var stream = await media.Thumbnail.OpenReadAsync();
        using var copy = new MemoryStream();
        await stream.AsStreamForRead().CopyToAsync(copy);
        return copy.ToArray();
    }

    public async Task TogglePlayPauseAsync()
    {
        try { if (await SessionAsync() is { } s) await s.TryTogglePlayPauseAsync(); }
        catch (Exception) { }
    }

    public async Task NextAsync()
    {
        try { if (await SessionAsync() is { } s) await s.TrySkipNextAsync(); }
        catch (Exception) { }
    }

    public async Task PreviousAsync()
    {
        try { if (await SessionAsync() is { } s) await s.TrySkipPreviousAsync(); }
        catch (Exception) { }
    }

    public async Task SeekAsync(double seconds)
    {
        try
        {
            if (await SessionAsync() is not { } s) return;
            var start = s.GetTimelineProperties().StartTime;
            await s.TryChangePlaybackPositionAsync((start + TimeSpan.FromSeconds(Math.Max(0, seconds))).Ticks);
        }
        catch (Exception) { }
    }

    /// <summary>The session that is playing, or else the one Windows' media controls show.</summary>
    async Task<GlobalSystemMediaTransportControlsSession?> SessionAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        if (Only.Length > 0) return _manager.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId.Contains(Only, StringComparison.OrdinalIgnoreCase));
        return _manager.GetSessions().FirstOrDefault(s => IsPlaying(s.GetPlaybackInfo())) ?? _manager.GetCurrentSession();
    }

    static bool IsPlaying(GlobalSystemMediaTransportControlsSessionPlaybackInfo? info) =>
        info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
}
