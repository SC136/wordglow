using System.IO;
using Windows.Media.Control;

namespace WordGlow;

/// <summary>What a player lets others do to it.</summary>
[Flags] public enum Can { Nothing = 0, Toggle = 1, Back = 2, Next = 4, Seek = 8 }

/// <summary>What Windows says is playing, with enough timing to extrapolate the position between polls.</summary>
public sealed record NowPlaying(
    string App, string Title, string Artist, string Album,
    double Duration, bool Playing, double Rate, double BasePos, DateTimeOffset BaseAt, Can Can = Can.Nothing)
{
    public string Key => $"{Artist}\n{Title}\n{Album}";
    public string Label => Artist.Length == 0 ? Title : $"{Artist} – {Title}";

    /// <summary>Song position in seconds. Players update the timeline rarely (Spotify only on play, pause and seek), so count on from the last update.</summary>
    public double PositionAt(DateTimeOffset now)
    {
        double p = BasePos + (Playing ? (now - BaseAt).TotalSeconds * Rate : 0);
        return Math.Max(0, Duration > 0 ? Math.Min(p, Duration) : p);
    }

    /// <summary>The same song, playing or paused from a point on.</summary>
    public NowPlaying From(double position, bool playing, DateTimeOffset now) => this with { BasePos = position, Playing = playing, BaseAt = now };

    /// <summary>
    /// Whether to go by what a player says again, once it was asked for this. It takes a moment to do as it's told, and says the old things
    /// until then. Some never say that they moved while paused, so a position from before the request doesn't count later either.
    /// </summary>
    public bool SettledBy(NowPlaying said, DateTimeOffset now) =>
        said.Key != Key
        || (said.Playing == Playing && Math.Abs(said.PositionAt(now) - PositionAt(now)) < 1)
        || (now - BaseAt > TimeSpan.FromSeconds(2) && (said.Playing != Playing || said.BaseAt > BaseAt));
}

/// <summary>Reads and works the media session shown in Windows' media controls: Spotify, Apple Music, browsers and the rest.</summary>
public sealed class MediaWatcher
{
    /// <summary>Part of the name of the one player to listen to, for tests; empty for all.</summary>
    internal static string Only { get; set; } = "";

    GlobalSystemMediaTransportControlsSessionManager? _manager;
    string _followed = "", _title = "";   // the player that was read last, and what it was playing
    DateTimeOffset _timed;   // when it had last given its times

    public async Task<NowPlaying?> PollAsync()
    {
        var session = await SessionAsync();
        if (session is null) return null;

        var media = await session.TryGetMediaPropertiesAsync();
        _followed = "";
        if (media is null || string.IsNullOrWhiteSpace(media.Title)) return null;   // players blank the title between songs
        _followed = session.SourceAppUserModelId ?? "";
        var timeline = session.GetTimelineProperties();
        // Some players change the title a moment before the times. Taken for the new song's, the old length would find no lyrics.
        for (int i = 0; i < 3 && media.Title != _title && timeline.LastUpdatedTime == _timed; i++)
        {
            await Task.Delay(250);
            timeline = session.GetTimelineProperties();
        }
        (_title, _timed) = (media.Title, timeline.LastUpdatedTime);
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
            at,
            Allowed(playback));
    }

    static Can Allowed(GlobalSystemMediaTransportControlsSessionPlaybackInfo? info) => info?.Controls is not { } controls ? Can.Nothing
        : ((IsPlaying(info) ? controls.IsPauseEnabled : controls.IsPlayEnabled) || controls.IsPlayPauseToggleEnabled ? Can.Toggle : 0)
        | (controls.IsPreviousEnabled ? Can.Back : 0) | (controls.IsNextEnabled ? Can.Next : 0) | (controls.IsPlaybackPositionEnabled ? Can.Seek : 0);

    /// <summary>Has the player that was read last play or pause. False when it won't.</summary>
    public Task<bool> PlayAsync(bool play) => TellAsync(async session =>
    {
        var info = session.GetPlaybackInfo();
        if (IsPlaying(info) == play) return true;
        if (play && info.Controls.IsPlayEnabled) return await session.TryPlayAsync();
        if (!play && info.Controls.IsPauseEnabled) return await session.TryPauseAsync();
        return await session.TryTogglePlayPauseAsync();
    });

    public Task<bool> SkipAsync(bool forward) => TellAsync(async session => forward ? await session.TrySkipNextAsync() : await session.TrySkipPreviousAsync());

    /// <summary>Has it go to a point of the song, in seconds.</summary>
    public Task<bool> SeekAsync(double to) => TellAsync(async session => await session.TryChangePlaybackPositionAsync((session.GetTimelineProperties().StartTime + TimeSpan.FromSeconds(to)).Ticks));

    async Task<bool> TellAsync(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> what)
    {
        try
        {
            return _manager?.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId == _followed) is { } session && await what(session);
        }
        catch (Exception)   // the player just closed
        {
            return false;
        }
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

    /// <summary>
    /// The session that is playing. When none is, the one read last, because Windows' media controls may well show another then, and
    /// pausing a song must not swap it for a video in some browser tab. And else the one they show.
    /// </summary>
    async Task<GlobalSystemMediaTransportControlsSession?> SessionAsync()
    {
        _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var sessions = _manager.GetSessions().Where(s => s.SourceAppUserModelId.Contains(Only, StringComparison.OrdinalIgnoreCase)).ToList();
        return sessions.FirstOrDefault(s => IsPlaying(s.GetPlaybackInfo())) ?? sessions.FirstOrDefault(s => s.SourceAppUserModelId == _followed) ?? (Only.Length > 0 ? sessions.FirstOrDefault() : _manager.GetCurrentSession());
    }

    static bool IsPlaying(GlobalSystemMediaTransportControlsSessionPlaybackInfo? info) =>
        info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
}
