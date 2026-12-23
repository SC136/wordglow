using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>Where the lyrics sit: on the desktop at the bottom, top or middle of the screen, or filling the app window (Stage).</summary>
public enum Place { Bottom, Top, Middle, Stage }

/// <summary>
/// One way of putting lyrics on screen, with its own type, colours and motion. The overlay and the app window pick the line
/// and fade the style in and out; the style lays out the words and animates them.
/// </summary>
public abstract class LyricStyle
{
    public abstract string Name { get; }
    /// <summary>The style's own colours, for when the song brings none.</summary>
    public abstract Palette Own { get; }
    /// <summary>Its size on the desktop at normal text size. In a bigger box everything is drawn bigger.</summary>
    public abstract Size Design { get; }
    /// <summary>How much the app window's backdrop darkens behind it (0–1).</summary>
    public virtual double Gloom => 0;
    /// <summary>How far to zoom in for the style's tile, where it draws its own name.</summary>
    public abstract double Cameo { get; }

    /// <summary>Whether it is set in one typeface, so another can be chosen for it.</summary>
    public virtual bool OneFace => true;

    /// <summary>What to show: a window's content, or part of one.</summary>
    public Canvas Root { get; } = new() { ClipToBounds = true };
    /// <summary>Where the style draws, in its own units: (0, 0) to Room.</summary>
    protected Canvas Page { get; } = new();
    protected Size Room { get; private set; }
    protected double Zoom { get; private set; } = 1;

    public Palette Colours { get; set; }
    /// <summary>The playing song's album cover, when available, for styles that print it (such as Vinyl's label).</summary>
    public BitmapSource? Art { get; set; }
    /// <summary>Current bass/beat energy (0–1), updated each frame on stage when audio glow or beat reactivity is active.</summary>
    public double Pulse { get; set; }
    /// <summary>A font family to use instead of the style's own, or empty.</summary>
    public string Face { get; set; } = "";
    public Place Place { get; set; }
    /// <summary>Screen pixels per DIP. Cached layers are drawn at this resolution, so text stays sharp.</summary>
    public double RenderScale { get; set; } = 1;

    protected LyricStyle()
    {
        Colours = Own;
        Root.Children.Add(Page);
    }

    /// <summary>Gives the style a box to fill, with the lyrics kept clear of the inset edges. Drawing starts afresh.</summary>
    public void Fit(Size box, Thickness inset = default, double zoom = 1)
    {
        double width = Math.Max(1, box.Width - inset.Left - inset.Right), height = Math.Max(1, box.Height - inset.Top - inset.Bottom);
        Zoom = zoom * Math.Min(width / Design.Width, height / Design.Height);
        Room = new Size(width / Zoom, height / Zoom);
        Root.Width = box.Width;
        Root.Height = box.Height;
        Page.RenderTransform = new MatrixTransform(Zoom, 0, 0, Zoom, inset.Left, inset.Top);
        Reset();
    }

    /// <summary>Draws lines[index], the line being sung or about to be, at song time t.</summary>
    public abstract void Render(IReadOnlyList<Line> lines, int index, double t, double dt);

    /// <summary>Forgets what is drawn so the next Render starts afresh: after the song, colours or size change.</summary>
    public abstract void Reset();

    /// <summary>Draws an element once and reuses the bitmap: frames then only move, scale or fade it, instead of redrawing type and blur.</summary>
    protected T Cached<T>(T element, double detail = 1) where T : UIElement
    {
        element.CacheMode = new BitmapCache(Math.Clamp(RenderScale * Zoom * detail, 0.5, 5));
        return element;
    }

    protected Typeface Pick(string own, FontWeight weight, FontStyle style = default, FontStretch? stretch = null) =>
        new(new FontFamily(Face.Length > 0 ? $"{Face}, {own}" : own), style, weight, stretch ?? FontStretches.Normal);

    /// <summary>A word drawn in a face: its outline, with the baseline at y = 0, and how much room it takes across.</summary>
    protected static (Geometry Shape, double Width) Draw(string text, Typeface face, double size)
    {
        var set = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Brushes.White, 1);
        var shape = set.BuildGeometry(new Point(0, -set.Baseline));
        shape.Freeze();
        return (shape, set.WidthIncludingTrailingWhitespace);
    }

    protected static Path Fill(Geometry shape, Color color) => new() { Data = shape, Fill = Solid(color) };

    /// <summary>
    /// A dark halo hugging a word set at this size, to keep it readable over light windows; the app window's stage hardly needs one.
    /// It goes on a layer under all the letters, or it would smudge its neighbours.
    /// </summary>
    protected Path Halo(Geometry shape, double size)
    {
        var black = Solid(Palette.Fade(Colors.Black, Place == Place.Stage ? 0.14 : 0.72));
        return new Path { Data = shape, Fill = black, Stroke = black, StrokeThickness = size * 0.11, StrokeLineJoin = PenLineJoin.Round, Effect = Blur(size * 0.2) };
    }

    protected static void Put(Canvas on, UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        on.Children.Add(element);
    }

    protected static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    protected static BlurEffect Blur(double radius) => new() { Radius = radius, RenderingBias = RenderingBias.Quality };

    /// <summary>Splits words into rows no wider than max, as even as they can be: (first word, how many) for each row.</summary>
    protected static List<(int From, int Count)> Wrap(IReadOnlyList<Word> words, IReadOnlyList<double> widths, double gap, double max)
    {
        int n = words.Count;
        var cost = new double[n + 1];
        var next = new int[n + 1];
        for (int i = n - 1; i >= 0; i--)
        {
            cost[i] = double.MaxValue;
            double width = 0;
            for (int j = i; j < n; j++)
            {
                width += widths[j] + (j > i && !words[j].Glued ? gap : 0);
                if (width > max && j > i) break;
                double slack = Math.Max(0, max - width) / max, total = slack * slack + 0.15 + cost[j + 1];   // the constant keeps rows few
                if (total < cost[i]) (cost[i], next[i]) = (total, j + 1);
            }
        }
        var rows = new List<(int, int)>();
        for (int i = 0; i < n; i = next[i]) rows.Add((i, next[i] - i));
        return rows;
    }

    /// <summary>Where each word of a row starts, so that the row is centred on x = 0. Right-to-left scripts run the other way.</summary>
    protected static double[] Across(IReadOnlyList<Word> words, IReadOnlyList<double> widths, (int From, int Count) row, double gap)
    {
        var at = new double[row.Count];
        double x = 0;
        for (int i = 0; i < row.Count; i++)
        {
            if (i > 0 && !words[row.From + i].Glued) x += gap;
            at[i] = x;
            x += widths[row.From + i];
        }
        bool rightToLeft = words[row.From].Text.Any(c => c is >= '\u0590' and <= '\u08FF');
        for (int i = 0; i < row.Count; i++) at[i] = (rightToLeft ? x - at[i] - widths[row.From + i] : at[i]) - x / 2;
        return at;
    }

    /// <summary>A word's letters, for scripts whose letters stand alone. Others, such as Hindi and Arabic, stay whole because their letters join.</summary>
    protected static List<string> Letters(string text)
    {
        if (text.Any(c => c is >= '\u0590' and <= '\u10FF' or >= '\u1700' and <= '\u1CFF')) return [text];
        var letters = new List<string>();
        for (var e = StringInfo.GetTextElementEnumerator(text); e.MoveNext();) letters.Add(e.GetTextElement());
        return letters;
    }

    /// <summary>A word letter by letter, each with its place across the word, kerning included.</summary>
    protected static List<(Geometry Shape, double X, double Width)> Spell(string text, Typeface face, double size)
    {
        var letters = Letters(text);
        var spelled = new List<(Geometry, double, double)>();
        string soFar = "";
        foreach (string letter in letters)
        {
            var (shape, width) = Draw(letter, face, size);
            soFar += letter;
            spelled.Add((shape, Draw(soFar, face, size).Width - width, width));
        }
        return spelled;
    }

    static readonly HashSet<string> Minor = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "in", "on", "of", "to", "and", "or", "at", "for", "is", "it", "be", "by", "as", "so", "but", "are", "was", "am", "it's",
        "my", "me", "i", "i'm", "you", "your", "we", "our", "he", "she", "they", "oh", "with", "from", "that", "this", "if", "up", "no", "out", "over",
    };

    /// <summary>Little joining words, which several styles set small.</summary>
    protected static bool IsMinor(Word word) => Minor.Contains(Bare(word.Text));

    protected static string Bare(string text) => text.Trim().Trim(',', '.', '!', '?', '"', '“', '”', '(', ')', '…', ':', ';', '-', '–', '—', '、', '。');

    /// <summary>A word in lower case without its punctuation, for styles that set each word on its own.</summary>
    protected static string Plain(Word word) => Bare(word.Text) is { Length: > 0 } bare ? bare.ToLowerInvariant().Replace('\'', '’') : word.Text;

    /// <summary>Whether the line pauses after a word.</summary>
    protected static bool Pauses(Word word) => word.Text[^1] is ',' or '.' or '!' or '?' or ';' or ':';

    /// <summary>The word that carries the line: held longest for its place, and not a joining word.</summary>
    protected static int Stressed(IReadOnlyList<Word> words) =>
        Enumerable.Range(0, words.Count).MaxBy(i => (words[i].End - words[i].Start) * (IsMinor(words[i]) ? 0.2 : 1) * (i == words.Count - 1 ? 1.25 : 1));

    protected static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>Ease-out that overshoots a little and settles: for things that land.</summary>
    protected static double Back(double x)
    {
        x = Math.Clamp(x, 0, 1) - 1;
        return 1 + 2.7 * x * x * x + 1.7 * x * x;
    }

    /// <summary>Moves a value toward a target at the same speed whatever the frame rate.</summary>
    protected static double Approach(double value, double target, double dt, double rate) =>
        target + (value - target) * Math.Exp(-rate * dt);

    /// <summary>A value on a spring: quick to move, with a little bounce as it settles.</summary>
    protected struct Spring
    {
        public double Value, Speed;

        public double Pull(double target, double dt, double stiffness, double damping)
        {
            for (double left = dt; left > 1e-9; left -= 1 / 240.0)   // small steps, or a slow frame makes it fly off
            {
                double h = Math.Min(left, 1 / 240.0);
                Speed += (stiffness * (target - Value) - damping * Speed) * h;
                Value += Speed * h;
            }
            return Value;
        }
    }

    /// <summary>An element drawn by a function, for styles that redraw their shapes on every frame.</summary>
    protected sealed class Easel(Action<DrawingContext> paint) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => paint(dc);
    }
}

/// <summary>The styles and fonts, by the names the window and tray show.</summary>
public static class Looks
{
    static readonly HashSet<string> Families = new(Fonts.SystemFontFamilies.Select(family => family.Source), StringComparer.OrdinalIgnoreCase);   // first, because making the styles below reads it

    static readonly Func<LyricStyle>[] All =
        [() => new FlowStyle(), () => new ElasticStyle(), () => new RansomStyle(), () => new NeonStyle(), () => new LedStyle(), () => new EditorialStyle(), () => new VinylStyle(), () => new ReelStyle(), () => new NightSkyStyle(), () => new BubbleStyle(), () => new TerminalStyle(), () => new RibbonStyle(), () => new LensStyle(), () => new WebStyle(), () => new BranchesStyle(), () => new KaraokeStyle(), () => new CassetteStyle(), () => new HorizonStyle(), () => new EmberStyle()];

    public static readonly string[] Names = [.. All.Select(make => make().Name)];

    /// <summary>A style by name; an unknown name (an older version's setting) gets the first.</summary>
    public static LyricStyle Make(string name) => All[Math.Max(0, Array.IndexOf(Names, name))]();

    /// <summary>Fonts to choose from: the ones this PC has, since some come with Office.</summary>
    public static readonly string[] Faces = Installed("Segoe UI Variable Display", "Bahnschrift", "Arial Rounded MT", "Cooper", "Bodoni MT", "Rockwell", "Georgia", "Cascadia Mono");

    internal static string[] Installed(params string[] names) => [.. names.Where(Families.Contains)];
}
