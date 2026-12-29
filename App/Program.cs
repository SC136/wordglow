using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WordGlow;

static class Program
{
    static Controller? _controller;   // kept alive for the app's lifetime

    /// <summary>Added to every name the app is known by, so a copy under test leaves the real one and its settings alone. It keeps off the screen too.</summary>
    internal static string Profile { get; private set; } = "";
    /// <summary>How far right of the screen windows go: nowhere, except in a copy under test.</summary>
    internal static double Aside => Profile.Length > 0 ? 9000 : 0;

    [STAThread]
    static int Main(string[] args)
    {
        // Developer checks: --selftest, --probe, --lookup "Artist" "Title" [Album] [seconds],
        // --snapshot out.png [song time] [style] [--top | --middle] [--stage], --record folder [style] [from] [to] [every] [--stage] (frames for a preview video), --palette cover.jpg
        if (args.Contains("--selftest")) return SelfTest.Run();
        if (args.Contains("--probe")) return Cli.Probe().GetAwaiter().GetResult();
        if (args is ["--lookup", var artist, var title, ..])
            return Cli.Report(title, artist, args.ElementAtOrDefault(3) ?? "", Number(args.ElementAtOrDefault(4), 0)).GetAwaiter().GetResult();
        if (args is ["--snapshot", var png, ..])
        {
            var look = Looks.Make(args.ElementAtOrDefault(3) ?? "");
            if (args.Contains("--top")) look.Place = Place.Top;
            if (args.Contains("--middle")) look.Place = Place.Middle;
            Shots.Snapshot(png, look, Lrc.Parse(Demo.Text, Demo.Length), Number(args.ElementAtOrDefault(2), 2.5), 1, args.Contains("--stage"));
            return 0;
        }
        if (args is ["--palette", var image])
        {
            var palette = Palette.FromArt(File.ReadAllBytes(image));
            Console.WriteLine($"accent {palette.Accent}, second {palette.Second}, text {palette.Text}, field {string.Join(" ", palette.Field.Select(blob => blob.Color))}");
            return 0;
        }
        if (args is ["--record", var folder, ..])
        {
            Shots.Record(folder, Looks.Make(args.ElementAtOrDefault(2) ?? ""), Lrc.Parse(Demo.Text, Demo.Length),
                Number(args.ElementAtOrDefault(3), 0), Number(args.ElementAtOrDefault(4), Demo.Length), args.Contains("--stage"), (int)Number(args.ElementAtOrDefault(5), 1));
            return 0;
        }

        // --demo plays made-up lyrics; --style Name tries a style for this run without saving it; --tray starts without the window; --profile name runs a separate copy, out of sight; --player name listens to that player only.
        string? After(string flag) => args.SkipWhile(a => a != flag).Skip(1).FirstOrDefault();
        Profile = After("--profile") ?? "";
        MediaWatcher.Only = After("--player") ?? "";
        using var single = new Mutex(true, $@"Local\WordGlow{Profile}", out bool first);
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\WordGlow{Profile}.Open");
        if (!first)
        {
            AllowSetForegroundWindow(-1);   // ASFW_ANY: lets the running copy bring its window to the front
            open.Set();   // already running: ask that copy to show its window
            return 0;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) =>
        {
            AppPaths.LogError("DispatcherUnhandledException", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) AppPaths.LogError("UnhandledException", ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppPaths.LogError("UnobservedTaskException", e.Exception);
            e.SetObserved();
        };
        string? style = After("--style");
        bool demo = args.Contains("--demo");
        app.Startup += (_, _) =>
        {
            var controller = _controller = new Controller(demo, style, openWindow: !args.Contains("--tray"));
            ThreadPool.RegisterWaitForSingleObject(open, (_, _) => app.Dispatcher.InvokeAsync(controller.Open), null, Timeout.Infinite, executeOnlyOnce: false);
        };
        return app.Run();
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

    static double Number(string? text, double fallback) =>
        double.TryParse(text, CultureInfo.InvariantCulture, out double value) ? value : fallback;
}

/// <summary>Wires the media watcher, lyrics lookup, overlay, tray menu and window together.</summary>
sealed class Controller
{
    internal enum Found { Nothing, Looking, Synced, Missing, Failed }

    readonly Overlay _overlay;
    readonly MediaWatcher _media = new();
    readonly Wallpaper _wallpaper = new();
    readonly SongStore _songs = new();
    readonly Glow _glow;
    Tray? _tray;
    Hotkeys? _hotkeys;
    readonly Stopwatch _demoClock = Stopwatch.StartNew();
    readonly bool _demo;
    readonly DispatcherTimer _restyle = new() { Interval = TimeSpan.FromMilliseconds(350) };
    MainWindow? _window;
    Settings _settings = Settings.Load();
    NowPlaying? _playing;
    string _key = "";
    string? _songStyle;
    IReadOnlyList<Line>? _lines;
    bool _polling, _inSight;
    DateTime? _pausedSince, _retryAt;
    int _retrySeconds = 10;
    DateTime _heard;   // when a song was last playing
    string _artKey = "";   // the song whose cover is here, or is known to be missing
    (object For, BitmapSource Picture)? _glazed;

    /// <summary>Raised when anything the window shows changes: settings, colours, status or timing.</summary>
    internal event Action? Changed;
    internal Settings Settings => _settings;
    internal string ActiveStyle => _songStyle ?? _settings.Style;
    internal SongStore Songs => _songs;
    internal Found Status { get; private set; }
    internal string State { get; private set; } = "";
    internal string LyricSource { get; private set; } = "";
    internal bool WordTimed { get; private set; }
    internal NowPlaying? Playing => _playing;
    internal IReadOnlyList<Line>? Lines => _lines;
    /// <summary>Where the song is, in seconds, adjusted by the timing setting.</summary>
    internal double Position => _playing is { } np ? np.PositionAt(DateTimeOffset.Now) + Offset : double.NaN;
    internal bool Singing => _playing is { Playing: true } && _lines is not null;
    /// <summary>The song's album cover and its colours, when the player shares one.</summary>
    internal BitmapSource? CoverPicture { get; private set; }
    internal Palette? Cover { get; private set; }
    /// <summary>Seconds; positive shows lyrics sooner.</summary>
    internal double Offset { get; private set; }
    internal bool Enabled { get; private set; } = true;

    public Controller(bool demo, string? style, bool openWindow)
    {
        _demo = demo;
        _glow = new Glow(demo);
        if (style is not null) _settings = _settings with { Style = style };
        _overlay = new Overlay(Configure(Looks.Make(ActiveStyle)), _settings.Size) { Clock = SongTime, ScreenName = _settings.Screen };
        _restyle.Tick += (_, _) =>
        {
            _restyle.Stop();
            _overlay.Scale = _settings.Size;
            _overlay.ScreenName = _settings.Screen;
            _overlay.Use(Configure(Looks.Make(ActiveStyle)));
        };
        if (demo) { _lines = Lrc.Parse(Demo.Text, Demo.Length); LyricSource = "Demo"; }
        SetStatus(demo ? Found.Synced : Found.Nothing, demo ? "Demo lyrics" : "Nothing playing");
        // The window first: the tray icon and the overlay take most of a second to set up.
        if (openWindow) Open();
        Application.Current.Dispatcher.InvokeAsync(Start, DispatcherPriority.Background);
    }

    void Start()
    {
        _tray = new Tray(this);
        _tray.Tip("WordGlow: " + StatusLine());
        SyncHotkeys();
        Application.Current.Exit += (_, _) => { Power.KeepAwake(false); _hotkeys?.Dispose(); _tray.Dispose(); };   // otherwise the icon lingers until hovered
        _overlay.Show();
        _overlay.SetLines(_lines);
        // The overlay stops drawing once its words fade out; this wakes it for the next line or song.
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(400) };   // any lower, and it waits while the window makes its tiles
        timer.Tick += (_, _) => { _inSight = _window?.InSight() == true; if (_demo) _overlay.Wake(); else _ = Poll(); Decorate(); };
        timer.Start();
    }

    /// <summary>Shows the window, or brings it to the front.</summary>
    internal void Open()
    {
        if (_window is null)
        {
            _window = new MainWindow(this);
            _window.Closed += (_, _) => { _window = null; _overlay.Wake(); };   // closing the window keeps the app in the tray
            _window.Activated += (_, _) => _overlay.Wake();
            _window.Deactivated += (_, _) => _overlay.Wake();
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        if (Program.Aside == 0) _window.Activate();
    }

    void SyncHotkeys()
    {
        bool want = Program.Profile.Length == 0 && _settings.GlobalHotkeys;
        if (want && _hotkeys is null) _hotkeys = new Hotkeys(this);
        else if (!want && _hotkeys is not null) { _hotkeys.Dispose(); _hotkeys = null; }
    }

    double SongTime()
    {
        if (!Enabled || _lines is null || Covered()) return double.NaN;
        if (_settings.HideInFullscreen && Overlay.IsFullscreenOn(_settings.Screen)) return double.NaN;
        if (_demo) return _demoClock.Elapsed.TotalSeconds % Demo.Length;
        if (_playing is { Playing: false } && DateTime.Now - _pausedSince > TimeSpan.FromSeconds(2)) return double.NaN;   // hide while paused
        return Position;
    }

    /// <summary>Whether the lyrics can be read in the app window, where the desktop ones would lie on top of them. Then they show only there.</summary>
    bool Covered() => Overlaps() && (_window!.IsActive || _inSight);

    /// <summary>Whether the desktop lyrics show across an app window that is partly behind others. Its own would stick out beside them.</summary>
    internal bool Above => Overlaps() && !double.IsNaN(SongTime());

    bool Overlaps()
    {
        static Rect Bounds(Window window)
        {
            GetWindowRect(new WindowInteropHelper(window).Handle, out var r);
            return new Rect(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top));
        }
        return _window is { } window && window.WindowState != WindowState.Minimized && Bounds(window).IntersectsWith(Bounds(_overlay));
    }

    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out Box box);

    /// <summary>
    /// Puts the cover on the wallpaper and light round the screens while a song plays. They stay for ten seconds after: players go
    /// quiet between songs, and the desktop shouldn't blink then.
    /// </summary>
    void Decorate()
    {
        if (_demo || _playing is { Playing: true }) _heard = DateTime.Now;
        bool holdForever = _settings.GlowHoldSeconds >= 60;
        bool on = Enabled && (holdForever || DateTime.Now - _heard < TimeSpan.FromSeconds(Math.Clamp(_settings.GlowHoldSeconds, 2, 60)));
        bool ready = _demo || (_key.Length > 0 && _artKey == _key && !_restyle.IsEnabled) || (holdForever && _overlay.Look.Colours is not null);
        bool wallpaperOn = Enabled && DateTime.Now - _heard < TimeSpan.FromSeconds(10) && _settings.Wallpaper;
        _wallpaper.Show(ready && _settings.Wallpaper ? Glazed : null, wallpaperOn);
        _glow.Show(ready ? _overlay.Look.Colours : null, on && _settings.Glow, new WindowInteropHelper(_overlay).Handle, _settings.GlowBrightness, _settings.GlowReach);
        Power.KeepAwake(_settings.KeepAwake && (_demo || _playing is { Playing: true }));
    }

    /// <summary>How hard the music hit so many seconds ago, 0 to 1.</summary>
    internal double Beat(double ago) => _glow.Beat(ago);

    /// <summary>What the wallpaper shows: the album cover, or without one the lyrics' own colours.</summary>
    internal BitmapSource Glazed
    {
        get
        {
            object of = CoverPicture ?? (object)(_settings.Colours.Length > 0 ? _settings.Colours : ActiveStyle);
            if (_glazed is not { } made || !made.For.Equals(of)) _glazed = made = (of, Pane.Soften(CoverPicture ?? Backdrop.Still(Looks.Make((string)of).Own)));
            return made.Picture;
        }
    }

    async Task Poll()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            var np = await _media.PollAsync();
            _playing = np;
            if (np is null)
            {
                if (_key.Length > 0) { _key = ""; _songStyle = null; _lines = null; _retryAt = null; Offset = 0; LyricSource = ""; WordTimed = false; _overlay.SetLines(null); Recolour(null, null); SetStatus(Found.Nothing, "Nothing playing"); }
                return;
            }
            _pausedSince = np.Playing ? null : _pausedSince ?? DateTime.Now;
            if (np.Key != _key)
            {
                _key = np.Key;
                _lines = null;
                _retryAt = null;
                _retrySeconds = 10;
                var saved = _songs.Get(_key);
                Offset = saved.Offset;
                string? pinned = saved.Style.Length > 0 && Looks.Names.Contains(saved.Style) ? saved.Style : null;
                if (pinned != _songStyle)
                {
                    _songStyle = pinned;
                    Restyle();
                }
                _songs.RememberTrack(_key, np.Title, np.Artist);
                _overlay.SetLines(null);
                _ = Load(np);
                _ = LoadArt(np);
            }
            else if (_retryAt is { } due && DateTime.Now >= due)
            {
                _retryAt = null;
                _ = Load(np);
            }
            _overlay.Wake();
        }
        catch (Exception ex)
        {
            SetStatus(Found.Failed, "Can't read media controls: " + ex.Message);
        }
        finally
        {
            _polling = false;
        }
    }

    async Task Load(NowPlaying np)
    {
        // Prefer a user-imported custom .lrc file when linked to this track.
        string custom = _songs.Get(np.Key).CustomLrc;
        if (custom.Length > 0 && File.Exists(custom))
        {
            try
            {
                string raw = await File.ReadAllTextAsync(custom);
                var local = Lrc.ParseAny(raw, np.Duration);
                if (np.Key != _key) return;
                if (local.Any(l => l.Words.Count > 0))
                {
                    _lines = local;
                    LyricSource = "Custom file";
                    WordTimed = Lrc.HasExplicitWordTimes(raw);
                    _retryAt = null;
                    _overlay.SetLines(local);
                    SetStatus(Found.Synced, "Lyrics synced (custom file)");
                    return;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Fall back to LRCLIB if the linked file moved or became unreadable.
            }
        }

        SetStatus(Found.Looking, "Finding lyrics");
        try
        {
            var found = await Lyrics.FindDetailedAsync(np.Title, np.Artist, np.Album, np.Duration, _songs);
            if (np.Key != _key) return;   // the song changed while we were looking
            _lines = found.Lines;
            LyricSource = found.Source;
            WordTimed = found.WordTimed;
            _retryAt = null;
            _retrySeconds = 10;
            _overlay.SetLines(found.Lines);
            if (found.Lines is null) SetStatus(Found.Missing, "No synced lyrics for this song");
            else SetStatus(Found.Synced, "Lyrics synced");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (np.Key != _key) return;
            _retryAt = DateTime.Now.AddSeconds(_retrySeconds);
            SetStatus(Found.Failed, $"Offline — retrying in {_retrySeconds} s");
            _retrySeconds = Math.Min(45, _retrySeconds * 2);
        }
    }

    /// <summary>Links a local .lrc file to the current track and applies it immediately.</summary>
    internal bool ImportCustomLrc(string path)
    {
        if (_playing is not { } np || !File.Exists(path)) return false;
        try
        {
            if (new FileInfo(path).Length > 2 * 1024 * 1024) return false;
            string raw = File.ReadAllText(path);
            var lines = Lrc.ParseAny(raw, np.Duration);
            if (!lines.Any(l => l.Words.Count > 0)) return false;
            _songs.SetCustomLrc(np.Key, path);
            _lines = lines;
            LyricSource = "Custom file";
            WordTimed = Lrc.HasExplicitWordTimes(raw);
            _retryAt = null;
            _overlay.SetLines(lines);
            SetStatus(Found.Synced, "Lyrics synced (custom file)");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal int ClearLyricsCache()
    {
        Lyrics.ClearMemoryCache();
        int removed = _songs.ClearCache();
        Changed?.Invoke();
        return removed;
    }

    /// <summary>Fetches the new song's cover. The last one stays until it is here, so the colours change once.</summary>
    async Task LoadArt(NowPlaying np)
    {
        Palette? colours = null;
        BitmapImage? picture = null;
        try
        {
            await Task.Delay(600);   // players often swap the cover a moment after the title
            if (await _media.ArtAsync() is { } art)
            {
                colours = Palette.FromArt(art);
                picture = new BitmapImage();
                using var stream = new MemoryStream(art);
                picture.BeginInit();
                picture.StreamSource = stream;
                picture.DecodePixelHeight = 256;
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.EndInit();
                picture.Freeze();
            }
        }
        catch (Exception)   // a cover that can't be read is the same as none
        {
            (colours, picture) = (null, null);
        }
        if (np.Key != _key) return;
        _artKey = _key;
        Recolour(colours, picture);
    }

    /// <summary>Copies the settings and the song's colours onto a style.</summary>
    internal LyricStyle Configure(LyricStyle look)
    {
        var palette = _settings.Colours.Length > 0 ? Looks.Make(_settings.Colours).Own : Cover ?? look.Own;
        if (TryHex(_settings.CustomAccent, out var accent)) palette = palette with { Accent = accent };
        if (TryHex(_settings.CustomSecond, out var second)) palette = palette with { Second = second };
        if (TryHex(_settings.CustomText, out var text)) palette = palette with { Text = text };
        look.Colours = palette;
        look.Art = _settings.Colours.Length > 0 ? null : CoverPicture;
        look.Face = Looks.Faces.Contains(_settings.Font) ? _settings.Font : "";
        look.Place = _settings.Place;
        return look;
    }

    internal static bool TryHex(string value, out System.Windows.Media.Color color)
    {
        color = default;
        string s = value.Trim();
        if (s.Length == 0) return false;
        if (!s.StartsWith('#')) s = "#" + s;
        if (s.Length is not (4 or 7 or 9)) return false;
        try
        {
            color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(s);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    void Recolour(Palette? cover, BitmapSource? picture)
    {
        (Cover, CoverPicture) = (cover, picture);
        Restyle();
    }

    internal void Change(Settings settings)
    {
        if (settings == _settings) return;
        if (settings.Style != _settings.Style) _songStyle = null;
        _settings = settings;
        _settings.Save();
        SyncHotkeys();
        Restyle();
    }

    /// <summary>Shows a new look: in the window at once, on the desktop when the changes pause. Redrawing that takes a moment, and would make a dragged slider stutter.</summary>
    void Restyle()
    {
        _restyle.Stop();
        _restyle.Start();
        Changed?.Invoke();
    }

    internal void SetEnabled(bool on)
    {
        if (on == Enabled) return;
        Enabled = on;
        _overlay.Wake();
        Changed?.Invoke();
    }

    internal void Nudge(double by)
    {
        Offset = Math.Round(Math.Clamp(Offset + by, -30, 30), 2);
        if (_key.Length > 0) _songs.SetOffset(_key, Offset);
        Changed?.Invoke();
    }

    internal bool IsStylePinned => _key.Length > 0 && _songs.Get(_key).Style == ActiveStyle;

    internal void TogglePinStyle()
    {
        if (_key.Length == 0) return;
        if (IsStylePinned)
        {
            _songs.SetStyle(_key, "");
            _songStyle = null;
            Restyle();
        }
        else
        {
            _songs.SetStyle(_key, ActiveStyle);
            Changed?.Invoke();
        }
    }

    internal Task TogglePlayPauseAsync() => _media.TogglePlayPauseAsync();
    internal Task NextTrackAsync() => _media.NextAsync();
    internal Task PreviousTrackAsync() => _media.PreviousAsync();
    internal Task SeekAsync(double seconds) => _media.SeekAsync(seconds);

    void SetStatus(Found found, string state)
    {
        Status = found;
        State = state;
        _tray?.Tip("WordGlow: " + StatusLine());
        Changed?.Invoke();
    }

    internal string StatusLine() => _playing is null ? State : Status == Found.Synced ? _playing.Label : $"{State}: {_playing.Label}";
}

/// <summary>
/// The user's choices, kept between runs in %LOCALAPPDATA%\WordGlow\settings.json. An empty Font means the style's own;
/// empty Colours mean the album cover's, and otherwise it is the style whose colours to use. Wallpaper: whether the cover goes behind the desktop icons.
/// Glow: whether light runs round the screens.
/// </summary>
sealed record Settings(
    string Style = "Flow",
    string Font = "",
    double Size = 1,
    [property: JsonConverter(typeof(JsonStringEnumConverter))] Place Place = Place.Bottom,
    string Colours = "",
    bool Wallpaper = false,
    bool Glow = false,
    string Screen = "",
    bool KeepAwake = false,
    bool BorderGlow = true,
    double BorderGlowStrength = 0.8,
    double GlowBrightness = 0.85,
    double GlowReach = 1.0,
    int GlowHoldSeconds = 15,
    bool GlowInTray = true,
    bool HideInFullscreen = false,
    bool GlobalHotkeys = false,
    string CustomAccent = "",
    string CustomSecond = "",
    string CustomText = "")
{
    /// <summary>How version 1.0.0 saved the position. Read, but no longer written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Top { get; init; }

    static readonly string FilePath = AppPaths.SettingsFile;

    public static Settings Load()
    {
        try
        {
            return Read(File.ReadAllText(FilePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();   // first run, or a damaged file: defaults
        }
    }

    internal static Settings Read(string json)
    {
        var saved = JsonSerializer.Deserialize<Settings>(json) ?? new();
        if (saved.Top is bool top) saved = saved with { Place = top ? Place.Top : Place.Bottom, Top = null };
        // An older version's styles and fonts may be gone.
        return saved with
        {
            Style = Looks.Names.Contains(saved.Style) ? saved.Style : Looks.Names[0],
            Font = Looks.Faces.Contains(saved.Font) ? saved.Font : "",
            Size = Math.Clamp(saved.Size, 0.6, 1.6),
            BorderGlowStrength = Math.Clamp(saved.BorderGlowStrength, 0, 1),
            GlowBrightness = Math.Clamp(saved.GlowBrightness, 0.05, 1.0),
            GlowReach = Math.Clamp(saved.GlowReach, 0.3, 1.8),
            GlowHoldSeconds = Math.Clamp(saved.GlowHoldSeconds, 2, 60),
        };
    }

    public void Save()
    {
        try
        {
            AppPaths.WriteAtomic(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // settings are a convenience: never interrupt the music over them
        }
    }
}

/// <summary>Command-line checks that print what the app sees, without printing lyric text.</summary>
static class Cli
{
    public static async Task<int> Probe()
    {
        var watcher = new MediaWatcher();
        var np = await watcher.PollAsync();
        if (np is null) { Console.WriteLine("media: nothing with a title is playing"); return 1; }
        Console.WriteLine($"media: app={np.App} playing={np.Playing} position={np.PositionAt(DateTimeOffset.Now):0.0}s duration={np.Duration:0.0}s");
        Console.WriteLine($"track: {np.Label} | album: {np.Album}");
        var art = await watcher.ArtAsync();
        Console.WriteLine(art is null ? "cover: none shared" : $"cover: {art.Length} bytes, accent {Palette.FromArt(art).Accent}");
        return await Report(np.Title, np.Artist, np.Album, np.Duration);
    }

    public static async Task<int> Report(string title, string artist, string album, double duration)
    {
        var sung = (await Lyrics.FindAsync(title, artist, album, duration))?.Where(l => l.Words.Count > 0).ToList() ?? [];
        if (sung.Count == 0) { Console.WriteLine("lyrics: none synced"); return 2; }
        Console.WriteLine($"lyrics: {sung.Count} sung lines, {sung.Sum(l => l.Words.Count)} words, first line {sung[0].Start:0.00}s, last word ends {sung[^1].Words[^1].End:0.00}s");
        return 0;
    }
}

/// <summary>Made-up lines for --demo and --snapshot, so the look can be checked with no music playing.</summary>
static class Demo
{
    public const double Length = 24;
    public const string Text = """
        [00:01.00]Paper lanterns drifting over sleeping streets
        [00:05.40]Every word you whisper lights another star
        [00:10.00]Hold the quiet, let the city breathe
        [00:14.60]Somewhere out there the night is singing back
        [00:19.00]夜空に光る言葉
        [00:23.00]
        """;
}
