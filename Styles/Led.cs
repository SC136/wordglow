using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace WordGlow;

/// <summary>A wall of LEDs. Lines roll through like a station board, and every word sung sends a ripple out across the lamps.</summary>
public sealed class LedStyle : LyricStyle
{
    const double Pitch = 4.6, RollSeconds = 0.42;   // Pitch: one lamp, in the style's units

    /// <summary>A line set on the board: how bright each lamp is, and which word it belongs to.</summary>
    sealed class Sheet
    {
        public required int Index, Row, Tall;   // Row and Tall: how high a row and the whole line are, in lamps. A very long line is taller than the board
        public required byte[] Ink;
        public required short[] Owner;
        public required (Word Word, double X, double Y, double Width)[] Words;
        public double Age, Gone = -1, Up;   // Up: how far a line taller than the board has rolled up
        public int Rung = -1;   // the last word that sent a ripple
    }

    readonly List<Sheet> _sheets = [];
    readonly List<(double Age, double X, double Y, double Strength)> _ripples = [];
    IReadOnlyList<Line>? _lines;
    WriteableBitmap? _lamps, _bloom;
    int[] _pixels = [], _soft = [];
    float[] _level = [];
    (float R, float G, float B)[] _tints = [];   // each column's colour
    int _columns, _rows, _top, _tall;   // _top and _tall: the rows the text may use

    public override string Name => "LED";
    public override Size Design => new(800, 152);
    public override double Gloom => 0.3;
    public override double Cameo => 3.1;
    public override Palette Own { get; } = Palette.Of("#FFA51F", "#FF3B30", "#FFE9C7", "#1F1200",
        ("#1A0E06", 0.1, 0.1), ("#4A2208", 0.6, 0.3), ("#120A08", 0.4, 0.8), ("#6E1B12", 0.95, 0.8), ("#0C0A0C", 0.05, 0.95));

    public override void Reset()
    {
        while (Root.Children.Count > 1) Root.Children.RemoveAt(1);   // keep the empty page
        _sheets.Clear();
        _ripples.Clear();
        _lamps = null;
    }

    public override void Render(IReadOnlyList<Line> lines, int index, double t, double dt)
    {
        if (_lamps is null) Mount();
        if (!ReferenceEquals(lines, _lines)) { _sheets.Clear(); _ripples.Clear(); }
        _lines = lines;
        var current = _sheets.Find(sheet => sheet.Gone < 0);
        if (current?.Index != index)
        {
            if (current is not null) current.Gone = 0;
            _sheets.Add(current = Set(lines[index], index));
        }
        foreach (var sheet in _sheets)
        {
            sheet.Age += dt;
            if (sheet.Gone >= 0) sheet.Gone += dt;
        }
        _sheets.RemoveAll(sheet => sheet.Gone > RollSeconds);
        for (int i = _ripples.Count - 1; i >= 0; i--)
        {
            var ripple = _ripples[i];
            _ripples[i] = ripple with { Age = ripple.Age + dt };
            if (ripple.Age > 2) _ripples.RemoveAt(i);
        }
        for (int w = current.Rung + 1; w < current.Words.Length && t >= current.Words[w].Word.Start - 0.03; w++)
        {
            current.Rung = w;
            var (_, x, y, width) = current.Words[w];
            if (t < current.Words[w].Word.End + 0.2) _ripples.Add((0, x, y - Above(y), Math.Clamp(width / 50, 0.45, 1)));   // not for words a seek jumped over
        }
        current.Up = Approach(current.Up, Above(current.Words[Math.Max(0, Array.FindLastIndex(current.Words, w => t >= w.Word.Start - 0.1))].Y), dt, 9);
        Light(t, dt);

        // What has to roll out of the top to bring the row at this height up there: nothing, if the whole line fits.
        double Above(double y) => Math.Clamp(Math.Floor((y - _top) / current.Row) * current.Row, 0, current.Tall - _tall);
    }

    /// <summary>Works out every lamp's brightness, then its colour and the glow around it.</summary>
    void Light(double t, double dt)
    {
        float quick = (float)(1 - Math.Exp(-dt * 34)), slow = (float)(1 - Math.Exp(-dt * 15));   // lamps light fast and cool down slower
        var boards = _sheets.Select(sheet =>
        {
            // The old line rolls out of the top as the new one rolls in from below, in whole lamps.
            double roll = sheet.Gone >= 0 ? Smooth(sheet.Gone / RollSeconds) * _tall : (1 - Smooth(sheet.Age / RollSeconds)) * -_tall;
            var on = sheet.Words.Select(w =>
            {
                double lit = Smooth((t - w.Word.Start + 0.04) / 0.07), hot = lit * (1 - Smooth((t - w.Word.End) / 0.3));
                return 0.26 + 0.58 * lit + 0.42 * hot;
            }).ToArray();
            return (sheet.Ink, sheet.Owner, sheet.Tall, Roll: (int)Math.Round(roll + sheet.Up), On: on);
        }).ToArray();

        // Tens of thousands of lamps, 60 times a second: whatever a row, column or ripple shares is worked out once.
        bool wall = Place == Place.Stage;
        var rings = _ripples.Select(ripple =>
        {
            double radius = ripple.Age * 74, near = Math.Max(0, radius - 9), far = radius + 9;
            return (ripple.X, ripple.Y, Radius: radius, Near: near * near, Far: far * far, Strength: 0.4 * ripple.Strength * Math.Exp(-ripple.Age * 2.1));
        }).ToArray();
        var across = Enumerable.Range(0, _columns).Select(x => wall ? 0.07 * Math.Sin(x * 0.09 + t * 0.7) : 0).ToArray();   // the empty wall breathes
        int stride = _columns + 2;   // the levels have a dark lamp all round, so the glow needs no edge checks
        for (int y = 0; y < _rows; y++)
        {
            bool text = y >= _top && y < _top + _tall;
            double down = Math.Sin(y * 0.13 - t * 0.5);
            for (int x = 0, at = (y + 1) * stride + 1; x < _columns; x++, at++)
            {
                double wave = 0;
                foreach (ref readonly var ring in rings.AsSpan())
                {
                    double dx = x - ring.X, dy = (y - ring.Y) * 1.2, square = dx * dx + dy * dy;
                    if (square < ring.Near || square > ring.Far) continue;
                    double d = Math.Sqrt(square) - ring.Radius;
                    wave += ring.Strength * Math.Exp(-d * d / 9);
                }
                double v = Math.Min(0.5, wave) + Math.Max(0, across[x] * down);
                if (text)
                {
                    v *= 0.45;   // quieter behind the words, to keep them clear
                    foreach (var (ink, owner, tall, roll, on) in boards)
                    {
                        int row = y - _top + roll;
                        if (row < 0 || row >= tall) continue;
                        int cell = row * _columns + x;
                        if (ink[cell] > 0) v = Math.Max(v * (1 - ink[cell] / 255.0), ink[cell] / 255.0 * on[owner[cell]]);
                    }
                }
                float level = _level[at];
                _level[at] = level + ((float)v - level) * (v > level ? quick : slow);
            }
        }

        var lamps = _level.AsSpan();
        for (int y = 0, to = 0; y < _rows; y++)
        {
            for (int x = 0, at = (y + 1) * stride + 1; x < _columns; x++, at++, to++)
            {
                float v = lamps[at], lit = Math.Min(1, v), white = Math.Clamp((v - 0.8f) * 1.6f, 0, 0.6f);
                var (r, g, b) = _tints[x];
                static int Channel(float c, float lit, float white) => Math.Clamp((int)(24 + (c - 24) * lit + (255 - c) * white), 0, 255);
                _pixels[to] = Channel(r, lit, white) << 16 | Channel(g, lit, white) << 8 | Channel(b, lit, white);

                // The glow round the lamps. Colour with zero alpha adds light instead of covering.
                float glow = 4 * v + 2 * (lamps[at - 1] + lamps[at + 1] + lamps[at - stride] + lamps[at + stride])
                    + lamps[at - stride - 1] + lamps[at - stride + 1] + lamps[at + stride - 1] + lamps[at + stride + 1];
                glow = Math.Clamp(glow / 16 - 0.25f, 0, 1) * 0.34f;
                _soft[to] = (int)(r * glow) << 16 | (int)(g * glow) << 8 | (int)(b * glow);
            }
        }
        var area = new Int32Rect(0, 0, _columns, _rows);
        _lamps!.WritePixels(area, _pixels, _columns * 4, 0);
        _bloom!.WritePixels(area, _soft, _columns * 4, 0);
    }

    /// <summary>Builds the board: lamps behind a black mask of round holes, with the glow in front. In the app window it covers the whole wall.</summary>
    void Mount()
    {
        bool wall = Place == Place.Stage;
        double lamp = Math.Max(2, Math.Round(Pitch * Zoom * RenderScale)) / RenderScale;   // whole screen pixels, or the dots come out uneven
        double margin = wall ? 0 : 10 * Zoom, wide = Root.Width - 2 * margin, tall = Root.Height - 2 * margin;
        _columns = (int)(wall ? Math.Ceiling(wide / lamp) : wide / lamp);
        _rows = (int)(wall ? Math.Ceiling(tall / lamp) : tall / lamp);
        double x = wall ? 0 : (Root.Width - _columns * lamp) / 2, y = wall ? 0 : (Root.Height - _rows * lamp) / 2;
        _tall = wall ? (int)(Room.Height * Zoom / lamp) : _rows - 2;
        _top = wall ? (int)(Page.RenderTransform.Value.OffsetY / lamp) : 1;
        _pixels = new int[_columns * _rows];
        _soft = new int[_pixels.Length];
        _level = new float[(_columns + 2) * (_rows + 2)];
        _tints = [.. Enumerable.Range(0, _columns).Select(column => Palette.Mix(Colours.Accent, Colours.Second, Smooth((double)column / _columns * 1.15 - 0.1))).Select(c => ((float)c.R, (float)c.G, (float)c.B))];
        _lamps = new WriteableBitmap(_columns, _rows, 96, 96, PixelFormats.Bgr32, null);
        _bloom = new WriteableBitmap(_columns, _rows, 96, 96, PixelFormats.Pbgra32, null);

        double width = _columns * lamp, height = _rows * lamp, round = wall ? 0 : 12 * Zoom;
        var lamps = new Image { Source = _lamps, Width = width, Height = height, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(lamps, BitmapScalingMode.NearestNeighbor);
        var black = Color.FromRgb(0x09, 0x08, 0x09);
        var hole = new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 1, 1)), new EllipseGeometry(new Point(0.5, 0.5), 0.41, 0.41) } };   // even-odd: a square with a hole
        var mask = new DrawingBrush(new GeometryDrawing(Solid(black), null, hole)) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, lamp, lamp) };
        RenderOptions.SetCachingHint(mask, CachingHint.Cache);
        var bloom = new Image { Source = _bloom, Width = width, Height = height, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(bloom, BitmapScalingMode.HighQuality);
        var board = new Grid
        {
            Width = width, Height = height, Children = { lamps, new Rectangle { Fill = mask }, bloom },
            Clip = new RectangleGeometry(new Rect(0, 0, width, height), round, round),
        };
        Canvas.SetLeft(board, x);
        Canvas.SetTop(board, y);
        if (!wall)
        {
            // A slim case, so it looks like a thing on the desktop.
            double rim = 3 * Zoom;
            var box = new Border
            {
                Width = width + 2 * rim, Height = height + 2 * rim, CornerRadius = new CornerRadius(round + rim), Background = Solid(black),
                BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(0x78, 255, 255, 255), Color.FromArgb(0x18, 255, 255, 255), 90),
            };
            Canvas.SetLeft(box, x - rim);
            Canvas.SetTop(box, y - rim);
            Root.Children.Add(box);
        }
        Root.Children.Add(board);
    }

    /// <summary>Sets a line as big as the board allows, one lamp to a pixel.</summary>
    Sheet Set(Line line, int index)
    {
        var face = Pick("Bahnschrift, Segoe UI", FontWeights.Bold);
        double cap = face.CapsHeight > 0 ? face.CapsHeight : 0.7;
        var words = line.Words;
        // A row is capitals, a gap above, and room below for the tails of g and y.
        var (up, down) = Reach(words.Select(word => Draw(word.Text, face, 1).Shape), cap * 0.79 / 0.7, cap * 0.3);
        bool rolls = false;
        for (int row = Math.Min(_tall, 40); ; row--)
        {
            double size = row / (up + down), gap = Math.Max(2, row * 0.24);
            var set = words.Select(word => Draw(word.Text, face, size)).ToList();
            var widths = set.Select(s => Math.Ceiling(s.Width)).ToList();
            var rows = Wrap(words, widths, gap, _columns - 6);
            bool high = rows.Count * row > _tall && !rolls;
            if (high || widths.Max() > _columns - 4 && row > 6)
            {
                // Too long even in small rows: then two bigger ones show at a time, and the line rolls up as it is sung.
                if (high && row <= 9) (rolls, row) = (true, Math.Max(6, _tall / 2) + 1);
                continue;
            }

            int tall = Math.Max(_tall, rows.Count * row + _tall % row);   // so that it rolls by whole rows
            var visual = new DrawingVisual();
            var owner = new short[_columns * tall];
            var places = new (Word, double, double, double)[words.Count];
            using (var dc = visual.RenderOpen())
            {
                double top = Math.Floor((tall - rows.Count * row) / 2.0);
                for (int r = 0; r < rows.Count; r++)
                {
                    var across = Across(words, widths, rows[r], gap);
                    for (int i = 0; i < rows[r].Count; i++)
                    {
                        int w = rows[r].From + i;
                        double x = Math.Round(_columns / 2.0 + across[i]), baseline = top + r * row + Math.Round(size * up);
                        dc.PushTransform(new TranslateTransform(x, baseline));
                        dc.DrawGeometry(Brushes.White, null, set[w].Shape);
                        dc.Pop();
                        places[w] = (words[w], x + widths[w] / 2, _top + baseline - row * 0.35, widths[w]);
                        for (int oy = Math.Max(0, (int)top + r * row); oy < Math.Min(tall, (int)top + (r + 1) * row); oy++)
                            for (int ox = Math.Max(0, (int)x - 1); ox < Math.Min(_columns, x + widths[w] + 1); ox++) owner[oy * _columns + ox] = (short)w;
                    }
                }
            }
            var bitmap = new RenderTargetBitmap(_columns, tall, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var pixels = new int[_columns * tall];
            bitmap.CopyPixels(pixels, _columns * 4, 0);
            // Half-covered lamps at the edges go mostly on or mostly off, so the letters stay sharp.
            return new Sheet { Index = index, Row = row, Tall = tall, Owner = owner, Words = places, Ink = [.. pixels.Select(p => (byte)(255 * Smooth(((p >>> 24) / 255.0 - 0.25) / 0.45)))] };
        }
    }
}
