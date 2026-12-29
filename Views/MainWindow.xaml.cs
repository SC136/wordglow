using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WordGlow;

/// <summary>The app window: the lyrics fill it, playing in the chosen style, with a strip of styles and one panel of settings on top.</summary>
public partial class MainWindow : Window
{
    const double RestAfter = 4;   // seconds without the mouse before the controls step aside
    const double TileWidth = 152, TileHeight = 88, TileLoop = 2.4;

    /// <summary>A style's tile: it draws its own name in its own colours, and plays while the mouse is on it.</summary>
    sealed record Tile(RadioButton Button, Stage Stage, IReadOnlyList<Line> Name, double Pose)
    {
        public double At = Pose;   // where in its loop it is; Pose is the moment it rests at
    }

    readonly Controller _app;
    readonly IReadOnlyList<Line> _sample = Lrc.Parse(Demo.Text, Demo.Length);
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly DispatcherTimer _resized = new() { Interval = TimeSpan.FromMilliseconds(120) };
    readonly Dictionary<string, Tile> _tiles = [];
    Stage _stage = null!;
    RimView _rim = null!;
    Miniature _miniature = null!;
    IReadOnlyList<Line>? _lines, _title, _drawerLines;
    int _drawerActive = -1;
    string _titled = "";
    double _titledAt, _sinceMoved, _shown = 1, _copiedUntil;
    bool _fullscreen, _refreshing;
    WindowState _beforeFull = WindowState.Normal;
    (string, string, string, string, string, string, Palette?)? _staged;   // the look on stage: style, font, colours, custom hex, cover
    (string, string, string, Palette?, double, Place, bool, bool, string, string, string)? _miniatured;
    Point _mouse;
    TimeSpan _lastFrame;

    internal MainWindow(Controller app)
    {
        _app = app;
        InitializeComponent();
        var area = SystemParameters.WorkArea;   // smaller screens get a smaller window
        Width = Math.Min(Width, area.Width - 40);
        Height = Math.Min(Height, area.Height - 40);
        if (Program.Aside > 0) (WindowStartupLocation, Left, Top, ShowActivated, ShowInTaskbar) = (WindowStartupLocation.Manual, Program.Aside, 100, false, false);

        Mark.Source = ((BitmapFrame)Icon).Decoder.Frames.MaxBy(frame => frame.PixelWidth);   // left to itself it stretches a tiny one
        Minimise.Click += (_, _) => WindowState = WindowState.Minimized;
        Maximise.Click += (_, _) => Grow();
        Shut.Click += (_, _) => Close();
        // Checked and Unchecked rather than Click, because screen readers toggle without clicking.
        // Refresh sets the values already chosen, and the controller ignores those.
        ShowLyrics.Checked += (_, _) => _app.SetEnabled(true);
        ShowLyrics.Unchecked += (_, _) => _app.SetEnabled(false);
        AtTop.Checked += (_, _) => _app.Change(_app.Settings with { Place = Place.Top });
        AtMiddle.Checked += (_, _) => _app.Change(_app.Settings with { Place = Place.Middle });
        AtBottom.Checked += (_, _) => _app.Change(_app.Settings with { Place = Place.Bottom });
        CoverPaper.Checked += (_, _) => _app.Change(_app.Settings with { Wallpaper = true });
        CoverPaper.Unchecked += (_, _) => _app.Change(_app.Settings with { Wallpaper = false });
        EdgeGlow.Checked += (_, _) => _app.Change(_app.Settings with { Glow = true });
        EdgeGlow.Unchecked += (_, _) => _app.Change(_app.Settings with { Glow = false });
        KeepAwake.Checked += (_, _) => _app.Change(_app.Settings with { KeepAwake = true });
        KeepAwake.Unchecked += (_, _) => _app.Change(_app.Settings with { KeepAwake = false });
        AppGlow.Checked += (_, _) => _app.Change(_app.Settings with { BorderGlow = true });
        AppGlow.Unchecked += (_, _) => _app.Change(_app.Settings with { BorderGlow = false });
        GlowStrength.Value = app.Settings.GlowBrightness;
        GlowStrength.ValueChanged += (_, e) => _app.Change(_app.Settings with { GlowBrightness = Math.Round(e.NewValue, 2), BorderGlowStrength = Math.Round(e.NewValue, 2) });
        GlowReach.Value = app.Settings.GlowReach;
        GlowReach.ValueChanged += (_, e) => _app.Change(_app.Settings with { GlowReach = Math.Round(e.NewValue, 2) });
        GlowHold.Value = app.Settings.GlowHoldSeconds;
        GlowHold.ValueChanged += (_, e) => _app.Change(_app.Settings with { GlowHoldSeconds = (int)Math.Round(e.NewValue) });
        HexAccent.TextChanged += (_, _) => ApplyHex();
        HexSecond.TextChanged += (_, _) => ApplyHex();
        HexText.TextChanged += (_, _) => ApplyHex();
        ResetHex.Click += (_, _) =>
        {
            HexAccent.Text = HexSecond.Text = HexText.Text = "";
            _app.Change(_app.Settings with { CustomAccent = "", CustomSecond = "", CustomText = "" });
        };
        ImportLrc.Click += (_, _) => BrowseLrc();
        ClearCache.Click += (_, _) =>
        {
            int removed = _app.ClearLyricsCache();
            SongDetail.Text = $"Cleared {removed} cached lyric file{(removed == 1 ? "" : "s")}";
            _copiedUntil = _clock.Elapsed.TotalSeconds + 2.2;
        };
        LaunchStartup.IsChecked = Startup.IsEnabled;
        LaunchStartup.Checked += (_, _) => { if (!Startup.Set(true)) LaunchStartup.IsChecked = false; };
        LaunchStartup.Unchecked += (_, _) => Startup.Set(false);
        GlobalKeys.Checked += (_, _) => _app.Change(_app.Settings with { GlobalHotkeys = true });
        GlobalKeys.Unchecked += (_, _) => _app.Change(_app.Settings with { GlobalHotkeys = false });
        HideFull.Checked += (_, _) => _app.Change(_app.Settings with { HideInFullscreen = true });
        HideFull.Unchecked += (_, _) => _app.Change(_app.Settings with { HideInFullscreen = false });
        BuildScreenPicker();
        TextSize.Value = app.Settings.Size;
        TextSize.ValueChanged += (_, e) => _app.Change(_app.Settings with { Size = Math.Round(e.NewValue, 2) });
        Sooner.Click += (_, _) => _app.Nudge(0.1);
        Later.Click += (_, _) => _app.Nudge(-0.1);
        OnTime.Click += (_, _) => _app.Nudge(-_app.Offset);
        PrevTrack.Click += (_, _) => _ = _app.PreviousTrackAsync();
        PlayPause.Click += (_, _) => _ = _app.TogglePlayPauseAsync();
        NextTrack.Click += (_, _) => _ = _app.NextTrackAsync();
        ProgressHit.MouseLeftButtonDown += (_, e) =>
        {
            if (_app.Playing is not { Duration: > 0 } song || ProgressTrack.ActualWidth <= 0) return;
            double frac = Math.Clamp(e.GetPosition(ProgressTrack).X / ProgressTrack.ActualWidth, 0, 1);
            _ = _app.SeekAsync(song.Duration * frac);
        };
        PickAccent.Click += (_, _) => PickColour("accent");
        PickSecond.Click += (_, _) => PickColour("second");
        PickText.Click += (_, _) => PickColour("text");
        Tune.Checked += (_, _) => Slide(open: true);
        Tune.Unchecked += (_, _) => Slide(open: false);
        LyricsToggle.Checked += (_, _) => SlideDrawer(open: true);
        LyricsToggle.Unchecked += (_, _) => SlideDrawer(open: false);
        CopyAllLyrics.Click += (_, _) =>
        {
            if (_drawerLines is not { Count: > 0 } all) return;
            try
            {
                Clipboard.SetText(string.Join("\n", all.Where(l => l.Words.Count > 0).Select(l => l.Text)));
                SongDetail.Text = "Full lyrics copied to clipboard";
                _copiedUntil = _clock.Elapsed.TotalSeconds + 1.8;
            }
            catch (ExternalException) { }
        };
        PinStyle.Click += (_, _) => _app.TogglePinStyle();
        foreach (string face in Looks.Faces.Prepend("")) Faces.Children.Add(Face(face));
        foreach (string style in Looks.Names.Prepend("")) Swatches.Children.Add(Swatch(style));

        Build();
        Refresh();
        _app.Changed += Refresh;
        _resized.Tick += (_, _) => { _resized.Stop(); Restage(); };
        Whole.SizeChanged += (_, _) => { _resized.Stop(); _resized.Start(); };   // wait for the dragging to stop: a restage lays out everything again
        Loaded += (_, _) => { Restage(); CompositionTarget.Rendering += OnFrame; };
        StateChanged += (_, _) =>
        {
            Whole.Margin = new Thickness(!_fullscreen && WindowState == WindowState.Maximized ? 8 : 0);   // a maximised window hangs over the screen's edges
            Maximise.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
            CompositionTarget.Rendering -= OnFrame;
            if (WindowState != WindowState.Minimized) CompositionTarget.Rendering += OnFrame;
        };
        Closed += (_, _) =>
        {
            _resized.Stop();
            _app.Changed -= Refresh;
            CompositionTarget.Rendering -= OnFrame;
        };
        SourceInitialized += (_, _) =>
        {
            int on = 1, round = 2;
            nint window = new WindowInteropHelper(this).Handle;
            DwmSetWindowAttribute(window, 20, ref on, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(window, 33, ref round, sizeof(int));   // DWMWA_WINDOW_CORNER_PREFERENCE; Windows 10 ignores it
        };
        PreviewMouseMove += (_, e) =>
        {
            if (e.GetPosition(this) is var at && at != _mouse) (_mouse, _sinceMoved) = (at, 0);   // it also fires when something moves under a still mouse
        };
        TileStrip.PreviewMouseWheel += (_, e) =>
        {
            TileStrip.ScrollToHorizontalOffset(TileStrip.HorizontalOffset - e.Delta * 0.8);
            e.Handled = true;
        };
        AllowDrop = true;
        DragOver += (_, e) => e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.FirstOrDefault() is { } file)
            {
                bool ok = _app.ImportCustomLrc(file);
                SongDetail.Text = ok ? $"Loaded custom lyrics: {System.IO.Path.GetFileName(file)}" : "Drop a timed .lrc file while a song is playing";
                _copiedUntil = _clock.Elapsed.TotalSeconds + 2.5;
            }
        };
    }

    /// <summary>Makes the parts that are drawn for one screen's resolution. Moving to a screen with another makes them afresh.</summary>
    void Build()
    {
        double pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Whole.Children.Remove(_stage);
        Whole.Children.Insert(0, _stage = new Stage(pixels));
        Whole.Children.Remove(_rim);
        Whole.Children.Add(_rim = new RimView { IsHitTestVisible = false, Scale = 0.5, Strength = 0.8 });
        Controls.CacheMode = new BitmapCache(pixels);   // or every button is drawn again whenever the colours behind it move
        _stage.MouseLeftButtonDown += (_, e) =>
        {
            if (Tune.IsChecked == true) Tune.IsChecked = false;
            else if (e.ClickCount == 2) Grow();
            else DragMove();
        };
        Monitor.Child = _miniature = new Miniature(256, pixels);
        _miniatured = null;
        _tiles.Clear();
        Tiles.Children.Clear();
        foreach (string name in Looks.Names)
            Dispatcher.InvokeAsync(() => { if (!_tiles.ContainsKey(name)) Tiles.Children.Add((_tiles[name] = MakeTile(name, pixels)).Button); }, DispatcherPriority.Background);   // one at a time, after the window shows
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Build();
        Restage();
        Mirror();
    }

    /// <summary>Shows the current settings, song and status, and changes what is on stage when the look changed.</summary>
    void Refresh()
    {
        _refreshing = true;
        try
        {
            var settings = _app.Settings;
            string activeStyle = _app.ActiveStyle;
            ShowLyrics.IsChecked = _app.Enabled;
            TextSize.Value = settings.Size;
            (settings.Place switch { Place.Top => AtTop, Place.Middle => AtMiddle, _ => AtBottom }).IsChecked = true;
            CoverPaper.IsChecked = settings.Wallpaper;
            EdgeGlow.IsChecked = settings.Glow;
            KeepAwake.IsChecked = settings.KeepAwake;
            AppGlow.IsChecked = settings.BorderGlow;
            GlobalKeys.IsChecked = settings.GlobalHotkeys;
            HideFull.IsChecked = settings.HideInFullscreen;
            GlowStrength.Value = settings.GlowBrightness;
            GlowValue.Text = $"{Math.Round(settings.GlowBrightness * 100)}%";
            GlowReach.Value = settings.GlowReach;
            ReachValue.Text = $"{settings.GlowReach:0.0}×";
            GlowHold.Value = settings.GlowHoldSeconds;
            HoldValue.Text = settings.GlowHoldSeconds >= 60 ? "Always" : $"{settings.GlowHoldSeconds} s";
            GlowRow.Visibility = settings.BorderGlow || settings.Glow ? Visibility.Visible : Visibility.Collapsed;
            _rim.Visibility = settings.BorderGlow ? Visibility.Visible : Visibility.Collapsed;
            if (!HexAccent.IsKeyboardFocused && HexAccent.Text != settings.CustomAccent) HexAccent.Text = settings.CustomAccent;
            if (!HexSecond.IsKeyboardFocused && HexSecond.Text != settings.CustomSecond) HexSecond.Text = settings.CustomSecond;
            if (!HexText.IsKeyboardFocused && HexText.Text != settings.CustomText) HexText.Text = settings.CustomText;
            ResetHex.IsEnabled = settings.CustomAccent.Length > 0 || settings.CustomSecond.Length > 0 || settings.CustomText.Length > 0;
            foreach (RadioButton screenBtn in ScreenPicker.Children) screenBtn.IsChecked = (string)screenBtn.DataContext == settings.Screen;
            foreach (var (name, tile) in _tiles) tile.Button.IsChecked = name == activeStyle;
            foreach (RadioButton face in Faces.Children) face.IsChecked = (string)face.DataContext == settings.Font;
            foreach (RadioButton swatch in Swatches.Children) swatch.IsChecked = (string)swatch.DataContext == settings.Colours;

            var look = _app.Configure(Looks.Make(activeStyle));
        Faces.IsEnabled = look.OneFace;
        FaceName.Text = !look.OneFace ? $"{look.Name} mixes its own" : settings.Font.Length > 0 ? settings.Font : $"{look.Name}'s own";
        ColoursName.Text = settings.Colours.Length > 0 ? $"From {settings.Colours}" : _app.Cover is null ? $"{look.Name}'s own" : "From the album cover";
        var album = (RadioButton)Swatches.Children[0];
        album.Background = _app.CoverPicture is { } cover ? new ImageBrush(cover) { Stretch = Stretch.UniformToFill } : (Brush)FindResource("Glass");
        album.Content = _app.CoverPicture is null ? new TextBlock { Text = "\uE93C", FontFamily = (FontFamily)FindResource("Icons"), FontSize = 12, Foreground = Brushes.White } : null;   // a record, until there is a cover
        OnTime.Content = _app.Offset == 0 ? "On time" : $"{Math.Abs(_app.Offset):0.00} s {(_app.Offset > 0 ? "sooner" : "later")}";
        OnTime.IsEnabled = _app.Offset != 0;

        var song = _app.Playing;
        SongTitle.Text = song?.Title ?? "Nothing playing";
        if (_copiedUntil <= 0)
            SongDetail.Text = song is null ? "Play a song in Spotify, Apple Music or a browser. These lyrics are a sample."
                : string.Join("  ·  ", new[] { song.Artist, _app.Status == Controller.Found.Synced ? "" : _app.State }.Where(part => part.Length > 0));
        Art.Background = _app.CoverPicture is { } picture ? new ImageBrush(picture) { Stretch = Stretch.UniformToFill } : Blend(look.Colours);
        ArtGlow.Color = look.Colours.Accent;
        ProgressFill.Background = new SolidColorBrush(look.Colours.Accent);
        PickAccent.Background = new SolidColorBrush(look.Colours.Accent);
        PickSecond.Background = new SolidColorBrush(look.Colours.Second);
        PickText.Background = new SolidColorBrush(look.Colours.Text);
        Transport.Visibility = song is null ? Visibility.Collapsed : Visibility.Visible;
        PlayPause.Content = song is { Playing: true } ? "\uE769" : "\uE768";
        Note.Visibility = _app.CoverPicture is null ? Visibility.Visible : Visibility.Collapsed;

        // Diagnostics status dot & metadata.
        DiagDot.Fill = new SolidColorBrush(_app.Status switch
        {
            Controller.Found.Synced => Color.FromRgb(0x34, 0xD3, 0x99),
            Controller.Found.Looking => Color.FromRgb(0xFB, 0xBF, 0x24),
            Controller.Found.Failed => Color.FromRgb(0xF8, 0x71, 0x71),
            _ => Color.FromRgb(0x94, 0xA3, 0xB8),
        });
        DiagPlayer.Text = song is null ? "No active media session" : ShortAppName(song.App);
        string precision = _app.Lines is null ? "" : _app.WordTimed ? "Word-timed" : "Line-estimated";
        string src = _app.LyricSource.Length > 0 ? _app.LyricSource : _app.State;
        DiagInfo.Text = string.Join("  ·  ", new[] { src, precision, $"{_app.Songs.CachedCount} cached" }.Where(x => x.Length > 0));
        ImportLrc.IsEnabled = song is not null;
        PinStyle.IsEnabled = song is not null;
        PinStyle.IsChecked = _app.IsStylePinned;

        if (_staged is not null && _staged != Looking()) Restage();
        Mirror();
        }
        finally
        {
            _refreshing = false;
        }
    }

    (string, string, string, string, string, string, Palette?) Looking() =>
        (_app.ActiveStyle, _app.Settings.Font, _app.Settings.Colours, _app.Settings.CustomAccent, _app.Settings.CustomSecond, _app.Settings.CustomText, _app.Cover);

    /// <summary>Puts the chosen style on stage, clear of the controls. What was there fades out.</summary>
    void Restage()
    {
        if (!IsLoaded) return;
        _staged = Looking();
        var look = _app.Configure(Looks.Make(_app.ActiveStyle));
        look.Place = Place.Stage;
        look.RenderScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double left = LyricsToggle.IsChecked == true ? LyricsDrawer.Width + LyricsDrawer.Margin.Left + 24 : 28;
        double right = Tune.IsChecked == true ? Panel.Width + Panel.Margin.Right + 24 : 28;
        var inset = _fullscreen ? new Thickness(40, 48, 40, 48) : new Thickness(left, 60, right, Dock.ActualHeight + Dock.Margin.Bottom + 30);
        look.Fit(Whole.RenderSize, inset);
        _stage.Play(look);
        Frost();
    }

    /// <summary>Keeps the little desktop in the settings panel in step with the real one.</summary>
    void Mirror()
    {
        var settings = _app.Settings;
        string activeStyle = _app.ActiveStyle;
        var now = (activeStyle, settings.Font, settings.Colours, _app.Cover, settings.Size, settings.Place, settings.Wallpaper, settings.Glow, settings.CustomAccent, settings.CustomSecond, settings.CustomText);
        if (Tune.IsChecked != true || _miniatured == now) return;
        _miniatured = now;
        _miniature.Play(_app.Configure(Looks.Make(activeStyle)), settings.Size, settings.Wallpaper ? _app.Glazed : null, settings.Glow ? _app.Beat : null);
    }

    void Slide(bool open)
    {
        if (open) Panel.Visibility = Visibility.Visible;
        Mirror();
        Restage();
        var time = TimeSpan.FromSeconds(open ? 0.22 : 0.14);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(open ? 1 : 0, time) { EasingFunction = ease };
        fade.Completed += (_, _) => { if (Tune.IsChecked != true) Panel.Visibility = Visibility.Collapsed; };
        Panel.BeginAnimation(OpacityProperty, fade);
        PanelRise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(open ? 18 : 0, open ? 0 : 10, time) { EasingFunction = ease });
    }

    /// <summary>Lines the panel's glass up with the colours behind it.</summary>
    void Frost()
    {
        if (Panel.Visibility != Visibility.Visible) return;
        Panel.UpdateLayout();
        var size = Whole.RenderSize;
        double left = size.Width - Panel.Margin.Right - Panel.ActualWidth, top = size.Height - Dock.ActualHeight - Dock.Margin.Bottom - Panel.Margin.Bottom - Panel.ActualHeight;
        PanelGlass.Background = _stage.Backdrop.Glass(new Rect(left / size.Width, top / size.Height, Panel.ActualWidth / size.Width, Panel.ActualHeight / size.Height));
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        double dt = (now - _lastFrame).TotalSeconds;
        if (dt < 0.012) return;   // at most about 60 frames a second, like the overlay
        _lastFrame = now;
        dt = Math.Min(dt, 0.1);

        var (lines, t) = Score();
        if (!ReferenceEquals(lines, _lines))
        {
            if (_lines is not null) { Restage(); _miniatured = null; Mirror(); }
            _lines = lines;
        }
        _stage.Step(_app.Above ? null : lines, t, dt, _app.Settings.Glow ? _app.Beat(0) : 0);
        if (_stage.Look is { } activeLook && _app.Settings.BorderGlow)
        {
            Func<double, double> beat = _app.Settings.Glow ? _app.Beat
                : _app.Singing || _app.Playing is null ? ago => 0.42 * Rim.Tap(ago)
                : _ => 0;
            _rim.Strength = Math.Clamp(_app.Settings.GlowBrightness, 0.05, 1);
            _rim.Scale = 0.5 * Math.Clamp(_app.Settings.GlowReach, 0.3, 1.8);
            _rim.Paint(activeLook.Colours, dt, beat);
        }
        UpdateProgress();
        if (LyricsDrawer.Visibility == Visibility.Visible) UpdateDrawer(lines, t);
        if (_copiedUntil > 0 && _clock.Elapsed.TotalSeconds >= _copiedUntil)
        {
            _copiedUntil = 0;
            Refresh();
        }
        if (Panel.Visibility == Visibility.Visible) _miniature.Step(lines, t, dt);
        foreach (var tile in _tiles.Values) Preview(tile, dt);

        // While a song plays and the mouse rests (or in fullscreen stage mode), only the lyrics stay.
        _sinceMoved += dt;
        bool rest = (_fullscreen && _sinceMoved > 1.5 && Tune.IsChecked != true && LyricsToggle.IsChecked != true && !Dock.IsMouseOver)
            || (_sinceMoved > RestAfter && _app.Singing && Tune.IsChecked != true && LyricsToggle.IsChecked != true && !Dock.IsMouseOver);
        double shown = Math.Clamp(_shown + (rest ? -dt / 0.6 : dt / 0.18), 0, 1);
        if (shown == _shown) return;
        Controls.Opacity = _shown = shown;
        Cursor = shown == 0 ? Cursors.None : null;
    }

    void UpdateProgress()
    {
        if (_app.Playing is not { Duration: > 0 } song)
        {
            if (ProgressHit.Visibility != Visibility.Collapsed) ProgressHit.Visibility = Visibility.Collapsed;
            if (SongTime.Text.Length > 0) SongTime.Text = "";
            return;
        }
        double pos = Math.Clamp(_app.Position, 0, song.Duration);
        if (ProgressHit.Visibility != Visibility.Visible) ProgressHit.Visibility = Visibility.Visible;
        double width = ProgressTrack.ActualWidth * (pos / song.Duration);
        if (double.IsNaN(ProgressFill.Width) || Math.Abs(width - ProgressFill.Width) >= 0.5) ProgressFill.Width = width;
        string clock = $"{ClockText(pos)} / {ClockText(song.Duration)}";
        if (SongTime.Text != clock) SongTime.Text = clock;
    }

    static string ClockText(double seconds)
    {
        var span = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}:{span.Minutes:D2}:{span.Seconds:D2}" : $"{span.Minutes}:{span.Seconds:D2}";
    }

    /// <summary>Whether the lyrics here can be read: no other window covers more than a quarter of where they go.</summary>
    internal bool InSight()
    {
        nint window = new WindowInteropHelper(this).Handle;
        return Clear(new Size(Whole.ActualWidth, Whole.ActualHeight - Dock.ActualHeight - Dock.Margin.Bottom), at => Wallpaper.At(Whole.PointToScreen(at)) == window);
    }

    /// <summary>Whether at least three quarters of an area are seen, going by a few points.</summary>
    internal static bool Clear(Size area, Func<Point, bool> seen)
    {
        const int Across = 8, Down = 4;
        return Enumerable.Range(0, Across * Down).Count(i => seen(new Point(area.Width * (i % Across + 0.5) / Across, area.Height * (i / Across + 0.5) / Down))) >= Across * Down * 3 / 4;
    }

    /// <summary>What the stage plays: the song's lyrics; its title until they start, or when it has none; made-up lines when nothing is playing.</summary>
    (IReadOnlyList<Line> Lines, double Time) Score()
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (_app.Playing is not { } song) return (_sample, now % Demo.Length);
        double t = _app.Position;
        if (_app.Lines is { } lines && Lrc.NextSungIndex(lines, 0) is int first and >= 0 && t > lines[first].Start - 2.5) return (lines, t);
        if (_title is null || song.Key != _titled)
        {
            string name = Lyrics.CleanTitle(song.Title);
            _title = Lrc.Parse($"[00:00.30]{(name.Length > 0 ? name : song.Title)}");
            (_titled, _titledAt) = (song.Key, now);
        }
        return (_title, Math.Min(now - _titledAt, _title[0].Words[^1].End + 1));
    }

    /// <summary>Plays a tile while the mouse is on it. Afterwards it runs on to its resting pose and stops.</summary>
    static void Preview(Tile tile, double dt)
    {
        bool playing = tile.Button.IsMouseOver;
        if (!playing && tile.At == tile.Pose) return;
        double at = tile.At + dt;
        if (!playing && tile.At < tile.Pose && at >= tile.Pose) at = tile.Pose;
        if (at > TileLoop) at = 0;
        tile.At = at;
        tile.Stage.Step(tile.Name, at, dt);
    }

    Tile MakeTile(string name, double pixels)
    {
        var look = Looks.Make(name);
        look.Place = Place.Stage;
        look.RenderScale = pixels * 1.25;   // the strip grows a little with the window
        look.Fit(new Size(TileWidth, TileHeight), new Thickness(10, 8, 10, 8), look.Cameo);
        var stage = new Stage(pixels) { Width = TileWidth, Height = TileHeight, Clip = new RectangleGeometry(new Rect(0, 0, TileWidth, TileHeight), 13, 13), CacheMode = new BitmapCache(pixels * 1.25) };
        stage.Play(look);
        var line = Lrc.Parse($"[00:00.20]{name}\n[00:09.00]");
        double pose = line[0].Words[^1].Start + (line[0].Words[^1].End - line[0].Words[^1].Start) * 0.72;
        var button = new RadioButton { GroupName = "style", Style = (Style)FindResource("Tile"), Content = stage, IsChecked = name == _app.ActiveStyle, Tag = "20", Width = TileWidth + 8, Height = TileHeight + 8, Margin = new Thickness(0, 0, 6, 0), ToolTip = name };
        AutomationProperties.SetName(button, name);
        button.Checked += (_, _) => { if (!_refreshing) { _app.Change(_app.Settings with { Style = name }); button.BringIntoView(); } };
        for (double t = 0; t < pose; t += 1 / 30.0) stage.Step(line, t, 1 / 30.0);   // let its motion settle
        stage.Step(line, pose, 0.5);
        button.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.35)));
        return new Tile(button, stage, line, pose);
    }

    void PickColour(string slot)
    {
        string current = slot switch { "accent" => _app.Settings.CustomAccent, "second" => _app.Settings.CustomSecond, _ => _app.Settings.CustomText };
        var fallback = _stage.Look?.Colours ?? Looks.Make(_app.Settings.Style).Own;
        Color initial = Controller.TryHex(current, out var c) ? c : slot switch { "accent" => fallback.Accent, "second" => fallback.Second, _ => fallback.Text };
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(initial.R, initial.G, initial.B),
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        string hex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        _app.Change(slot switch
        {
            "accent" => _app.Settings with { CustomAccent = hex },
            "second" => _app.Settings with { CustomSecond = hex },
            _ => _app.Settings with { CustomText = hex },
        });
    }

    void ApplyHex()
    {
        if (!IsLoaded) return;
        string a = HexAccent.Text.Trim(), s = HexSecond.Text.Trim(), t = HexText.Text.Trim();
        _app.Change(_app.Settings with
        {
            CustomAccent = a.Length == 0 || Controller.TryHex(a, out _) ? a : _app.Settings.CustomAccent,
            CustomSecond = s.Length == 0 || Controller.TryHex(s, out _) ? s : _app.Settings.CustomSecond,
            CustomText = t.Length == 0 || Controller.TryHex(t, out _) ? t : _app.Settings.CustomText,
        });
    }

    void BrowseLrc()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Timed lyrics (*.lrc;*.elrc;*.ttml;*.srt)|*.lrc;*.elrc;*.ttml;*.srt|Text files (*.txt)|*.txt|All files (*.*)|*.*", Title = "Load custom lyrics file" };
        if (dialog.ShowDialog(this) != true) return;
        bool ok = _app.ImportCustomLrc(dialog.FileName);
        SongDetail.Text = ok ? $"Loaded custom lyrics: {System.IO.Path.GetFileName(dialog.FileName)}" : "Could not read timed lyrics from that file";
        _copiedUntil = _clock.Elapsed.TotalSeconds + 2.5;
    }

    static string ShortAppName(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId)) return "Media session";
        if (appId.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (appId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase) || appId.Contains("Apple", StringComparison.OrdinalIgnoreCase)) return "Apple Music";
        if (appId.Contains("Chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
        if (appId.Contains("Edge", StringComparison.OrdinalIgnoreCase)) return "Edge";
        if (appId.Contains("Firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
        if (appId.Contains("VLC", StringComparison.OrdinalIgnoreCase)) return "VLC";
        string trimmed = appId.Split('!').Last().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        return trimmed.Length > 26 ? trimmed[..25] + "…" : trimmed;
    }

    void BuildScreenPicker()
    {
        var screens = System.Windows.Forms.Screen.AllScreens;
        ScreenPicker.Children.Clear();
        if (screens.Length <= 1) { ScreenRow.Visibility = Visibility.Collapsed; return; }
        ScreenRow.Visibility = Visibility.Visible;
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            string value = s.Primary ? "" : s.DeviceName;
            string label = s.Primary ? "Main" : $"Display {i + 1}";
            var btn = new RadioButton { GroupName = "screen", DataContext = value, Content = label, Style = (Style)FindResource("Segment"), IsChecked = value == _app.Settings.Screen, ToolTip = $"{s.Bounds.Width}×{s.Bounds.Height}" };
            btn.Checked += (_, _) => _app.Change(_app.Settings with { Screen = value });
            ScreenPicker.Children.Add(btn);
        }
    }

    RadioButton Face(string name)
    {
        var sample = name.Length == 0
            ? new TextBlock { Text = "Auto", FontSize = 12, FontWeight = FontWeights.SemiBold }
            : new TextBlock { Text = "Ag", FontSize = 20, FontFamily = new FontFamily(name), FontWeight = name == "Cooper" ? FontWeights.Black : FontWeights.SemiBold };
        var cell = new RadioButton { GroupName = "face", DataContext = name, Content = sample, Height = 42, Margin = new Thickness(3), Style = (Style)FindResource("Cell"), ToolTip = name.Length == 0 ? "The style's own" : name };
        AutomationProperties.SetName(cell, name.Length == 0 ? "The style's own typeface" : name);
        cell.Checked += (_, _) => _app.Change(_app.Settings with { Font = name });
        return cell;
    }

    RadioButton Swatch(string style)
    {
        string label = style.Length == 0 ? "From the album cover" : style;
        var swatch = new RadioButton { GroupName = "colours", DataContext = style, Style = (Style)FindResource("Swatch"), ToolTip = label };
        if (style.Length > 0) swatch.Background = Blend(Looks.Make(style).Own);
        AutomationProperties.SetName(swatch, label);
        swatch.Checked += (_, _) => _app.Change(_app.Settings with { Colours = style });
        return swatch;
    }

    static Brush Blend(Palette palette) => new LinearGradientBrush(
        [new GradientStop(palette.Accent, 0), new GradientStop(palette.Field[2].Color, 0.55), new GradientStop(palette.Field[1].Color, 1)], new Point(0.1, 0), new Point(0.9, 1));

    void Grow() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        if (_fullscreen)
        {
            _beforeFull = WindowState;
            Tune.IsChecked = false;
            LyricsToggle.IsChecked = false;
            // Resetting to Normal before changing WindowStyle lets Maximized truly cover the taskbar.
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
            Whole.Margin = new Thickness(0);
            _sinceMoved = 2;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = _beforeFull;
            Whole.Margin = new Thickness(WindowState == WindowState.Maximized ? 8 : 0);
            _sinceMoved = 0;
        }
        Restage();
    }

    void CopyCard()
    {
        double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        int w = (int)Math.Round(_stage.ActualWidth * scale), h = (int)Math.Round(_stage.ActualHeight * scale);
        if (w < 16 || h < 16) return;
        var bitmap = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(_stage);
        bitmap.Freeze();
        try
        {
            Clipboard.SetImage(bitmap);
            SongDetail.Text = "Lyric card copied to clipboard";
        }
        catch (ExternalException)
        {
            SongDetail.Text = "Clipboard is busy — try again";
        }
        _copiedUntil = _clock.Elapsed.TotalSeconds + 1.8;
    }

    void SlideDrawer(bool open)
    {
        if (open) LyricsDrawer.Visibility = Visibility.Visible;
        Restage();
        var time = TimeSpan.FromSeconds(open ? 0.22 : 0.14);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fade = new DoubleAnimation(open ? 1 : 0, time) { EasingFunction = ease };
        fade.Completed += (_, _) => { if (LyricsToggle.IsChecked != true) LyricsDrawer.Visibility = Visibility.Collapsed; };
        LyricsDrawer.BeginAnimation(OpacityProperty, fade);
        DrawerSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(open ? -18 : 0, open ? 0 : -10, time) { EasingFunction = ease });
    }

    void UpdateDrawer(IReadOnlyList<Line> lines, double t)
    {
        if (!ReferenceEquals(lines, _drawerLines))
        {
            _drawerLines = lines;
            _drawerActive = -1;
            LyricsList.Children.Clear();
            foreach (var line in lines)
            {
                if (line.Words.Count == 0) continue;
                double start = line.Start;
                var row = new TextBlock
                {
                    Text = line.Text, Tag = line,
                    FontSize = 15, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(6, 5, 6, 5), Foreground = new SolidColorBrush(Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF)),
                    Cursor = Cursors.Hand, ToolTip = "Click to jump here · Right-click to copy line",
                };
                row.MouseLeftButtonDown += (_, _) => { if (_app.Playing is not null) _ = _app.SeekAsync(start); };
                row.MouseRightButtonDown += (_, _) =>
                {
                    try { Clipboard.SetText(line.Text); SongDetail.Text = "Line copied to clipboard"; _copiedUntil = _clock.Elapsed.TotalSeconds + 1.5; }
                    catch (ExternalException) { }
                };
                LyricsList.Children.Add(row);
            }
        }
        int active = Lrc.PickIndex(lines, t);
        if (active == _drawerActive) return;
        _drawerActive = active;
        var accent = _stage.Look?.Colours.Accent ?? Colors.White;
        var activeBrush = new SolidColorBrush(Palette.Mix(accent, Colors.White, 0.45));
        var idleBrush = new SolidColorBrush(Color.FromArgb(0x72, 0xFF, 0xFF, 0xFF));
        foreach (TextBlock tb in LyricsList.Children)
        {
            bool isNow = active >= 0 && ReferenceEquals(tb.Tag, lines[active]);
            tb.Foreground = isNow ? activeBrush : idleBrush;
            tb.FontWeight = isNow ? FontWeights.Bold : FontWeights.Medium;
            tb.FontSize = isNow ? 16.5 : 15;
            if (isNow) tb.BringIntoView();
        }
    }

    /// <summary>F11 toggles fullscreen stage mode; Ctrl+L toggles lyrics drawer; Ctrl+Shift+C copies the stage; left and right change the style; Escape puts the settings away or exits fullscreen.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        _sinceMoved = 0;
        if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control)
        {
            LyricsToggle.IsChecked = LyricsToggle.IsChecked != true;
            e.Handled = true;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            CopyCard();
            e.Handled = true;
        }
        else if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && (Tune.IsChecked == true || LyricsToggle.IsChecked == true))
        {
            Tune.IsChecked = false;
            LyricsToggle.IsChecked = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _fullscreen)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right && !Panel.IsKeyboardFocusWithin)
        {
            int next = (Array.IndexOf(Looks.Names, _app.ActiveStyle) + (e.Key == Key.Right ? 1 : Looks.Names.Length - 1)) % Looks.Names.Length;
            if (_tiles.TryGetValue(Looks.Names[next], out var tile))
            {
                tile.Button.IsChecked = true;
                if (Tiles.IsKeyboardFocusWithin) tile.Button.Focus();
            }
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
