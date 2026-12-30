using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WordGlow;

/// <summary>
/// The song from start to end, as a line to click or drag along. Every sung line is a dash of its own; where nobody sings, it runs thin.
/// Value is the time in seconds. With a Maximum of 0, for want of a song, it is only a rule.
/// </summary>
sealed class SeekBar : RangeBase
{
    const double Thick = 4, Thin = 2, Gap = 2;   // of the line, and between its dashes
    static readonly Brush Rest = Shade(0x42), Ahead = Shade(0x73);

    static readonly DependencyProperty OpenProperty = DependencyProperty.Register("Open", typeof(double), typeof(SeekBar), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    IReadOnlyList<Line>? _lines;
    double _offset, _pointer;   // where the mouse is, in seconds
    Geometry? _dashes;
    bool _following;   // the value is changing with the song, not because the user wants to be elsewhere in it

    /// <summary>Raised with the time when the user picks another point of the song.</summary>
    public event Action<double>? Sought;
    /// <summary>The time under the mouse while it drags.</summary>
    public double? Dragged => IsMouseCaptured ? _pointer : null;

    static Brush Shade(byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255));
        brush.Freeze();
        return brush;
    }

    public static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Floor(seconds));
        return time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>Shows where the song is. Its lyrics run ahead of it by the offset.</summary>
    public void Follow(double at, double length, IReadOnlyList<Line>? lines, double offset)
    {
        _following = true;
        if (length != Maximum || !ReferenceEquals(lines, _lines) || offset != _offset)
        {
            (Maximum, _lines, _offset, _dashes) = (length, lines, offset, null);
            InvalidateVisual();
        }
        if (Math.Abs(X(at) - X(Value)) * VisualTreeHelper.GetDpi(this).DpiScaleX >= 1) Value = at;   // smaller steps wouldn't show
        _following = false;
    }

    /// <summary>The song in stretches one after the other, sung or not. A short breath between two lines belongs to the first. Without lyrics it is all one.</summary>
    internal static List<(double From, double To, bool Sung)> Parts(IReadOnlyList<Line>? lines, double offset, double length)
    {
        const double Breath = 1.5;
        var sung = (lines ?? []).Where(line => line.Words.Count > 0).Select(line => (From: Math.Max(0, line.Words[0].Start - offset), To: Math.Min(length, line.Words[^1].End - offset))).Where(line => line.To > line.From).ToList();
        if (sung.Count == 0) return [(0, length, true)];
        var parts = new List<(double From, double To, bool Sung)>();
        double at = 0;
        void Add(double to, bool sings)
        {
            if (to > at) parts.Add((at, at = to, sings));
        }
        for (int i = 0; i < sung.Count; i++)
        {
            double next = i + 1 < sung.Count ? sung[i + 1].From : length;
            if (sung[i].From - at > Breath) Add(sung[i].From, false);
            Add(next - sung[i].To > Breath ? sung[i].To : next, true);
        }
        Add(length, false);
        return parts;
    }

    double X(double time) => Maximum > 0 ? ActualWidth * time / Maximum : 0;

    void Point(MouseEventArgs e)
    {
        _pointer = Maximum * Math.Clamp(e.GetPosition(this).X / Math.Max(1, ActualWidth), 0, 1);
        InvalidateVisual();
    }

    /// <summary>The line grows a little, with a knob where the song is, while the mouse or the keyboard is on it.</summary>
    void Wake() => BeginAnimation(OpenProperty, new DoubleAnimation(IsMouseOver || IsKeyboardFocused ? 1 : 0, TimeSpan.FromSeconds(0.14)));

    protected override void OnMouseEnter(MouseEventArgs e) { Point(e); Wake(); }
    protected override void OnMouseLeave(MouseEventArgs e) => Wake();
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => Wake();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => Wake();
    protected override void OnMouseMove(MouseEventArgs e) => Point(e);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Point(e);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        Point(e);
        ReleaseMouseCapture();
        Value = _pointer;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => InvalidateVisual();   // the drag may have been broken off

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double? to = e.Key switch { Key.Left => Value - SmallChange, Key.Right => Value + SmallChange, Key.PageDown => Value - LargeChange, Key.PageUp => Value + LargeChange, Key.Home => 0, _ => null };
        if (to is null) return;
        e.Handled = true;
        if (!e.IsRepeat) Value = to.Value;   // a key held down would flood the player
    }

    protected override void OnValueChanged(double before, double now)
    {
        base.OnValueChanged(before, now);
        InvalidateVisual();
        if (!_following) Sought?.Invoke(now);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo size)
    {
        base.OnRenderSizeChanged(size);
        _dashes = null;
    }

    /// <summary>The line's outline. One stream, because WPF would work that of a group of rectangles out afresh whenever the line is drawn.</summary>
    Geometry Dashes()
    {
        var dashes = new StreamGeometry();
        using (var draw = dashes.Open())
        {
            foreach (var (from, to, sung) in Parts(_lines, _offset, Maximum))
            {
                double left = X(from) + (from > 0 ? Gap / 2 : 0), right = X(to) - (to < Maximum ? Gap / 2 : 0);
                if (right <= left) continue;
                double high = sung ? Thick : Thin, top = (ActualHeight - high) / 2;
                var end = new Size(Math.Min(high, right - left) / 2, high / 2);
                draw.BeginFigure(new Point(left + end.Width, top), isFilled: true, isClosed: true);
                draw.LineTo(new Point(right - end.Width, top), false, false);
                draw.ArcTo(new Point(right - end.Width, top + high), end, 0, false, SweepDirection.Clockwise, false, false);
                draw.LineTo(new Point(left + end.Width, top + high), false, false);
                draw.ArcTo(new Point(left + end.Width, top), end, 0, false, SweepDirection.Clockwise, false, false);
            }
        }
        dashes.Freeze();
        return dashes;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double open = (double)GetValue(OpenProperty), middle = ActualHeight / 2, at = X(Dragged ?? Value), mouse = X(_pointer);
        if (Maximum == 0) { dc.DrawRectangle(Rest, null, new Rect(0, middle - Thin / 2, ActualWidth, Thin)); return; }
        _dashes ??= Dashes();
        void Fill(Brush brush, double from, double to)
        {
            if (to <= from) return;
            dc.PushClip(new RectangleGeometry(new Rect(from, 0, to - from, ActualHeight)));
            dc.DrawGeometry(brush, null, _dashes);
            dc.Pop();
        }
        dc.PushTransform(new ScaleTransform(1, 1 + open * 0.5, 0, middle));
        dc.DrawGeometry(Rest, null, _dashes);
        if (IsMouseOver) Fill(Ahead, at, mouse);
        Fill(Brushes.White, 0, at);
        dc.Pop();
        if (!IsEnabled || open == 0) return;
        dc.DrawEllipse(Brushes.White, null, new Point(at, middle), 6.5 * open, 6.5 * open);
        if (!IsMouseOver) return;

        // The time under the mouse, on a card above the line.
        var text = new FormattedText(Clock(_pointer), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 12, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var card = new Rect(mouse - text.Width / 2 - 10, middle - 38, text.Width + 20, 26);
        dc.PushOpacity(open);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1F)), new Pen(new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)), 1), card, 8, 8);
        dc.DrawText(text, new Point(card.X + 10, card.Y + (card.Height - text.Height) / 2));
        dc.Pop();
    }

    /// <summary>All of the box takes the mouse, not just the line, and the card above it takes none.</summary>
    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) => new Rect(RenderSize).Contains(hit.HitPoint) ? new PointHitTestResult(this, hit.HitPoint) : null;

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    sealed class Peer(SeekBar bar) : RangeBaseAutomationPeer(bar)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override string GetClassNameCore() => nameof(SeekBar);
    }
}
