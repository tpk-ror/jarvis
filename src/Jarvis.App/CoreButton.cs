using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Jarvis.App;

/// <summary>
/// The button in the middle of the rings, and the words under it. They appear when the mouse
/// is over the rings: the words say what Claude is doing, a click mutes a call, and holding the
/// button down moves and resizes. While muted it stays, so you can tell. While Claude waits for
/// an answer, a click goes to its window instead.
/// </summary>
public sealed class CoreButton : Grid
{
    /// <summary>The button's radius, as a part of the rings' radius.</summary>
    public const double Reach = 0.3;

    private const double SmallestWithHint = 230, FadeSeconds = 0.1, LabelGap = 8;
    private const string Microphone = "\uE720", Move = "\uE7C2", GoTo = "\uE72A"; // In Windows' own icon font.

    private static readonly SolidColorBrush Dark = Fill(225, 14, 20, 28), Soft = Fill(255, 176, 190, 204);

    private readonly Ellipse _back = new() { Fill = Dark, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _icon = new()
    {
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Line _slash = new() { StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
    private readonly Path _progress = new() { Stroke = Brushes.White, StrokeThickness = 4, IsHitTestVisible = false };
    private readonly TextBlock _words = new() { Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _hint = new() { Foreground = Soft, FontSize = 12, TextAlignment = TextAlignment.Center };
    private readonly Border _label;
    private SolidColorBrush _cool = null!, _alert = null!;
    private double _opacity;

    public CoreButton()
    {
        _label = new Border
        {
            Background = Dark, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4, 8, 4), IsHitTestVisible = false,
            Child = new StackPanel { Children = { _words, _hint } },
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
        };
        foreach (UIElement part in (UIElement[])[_back, _icon, _slash, _progress, _label]) Children.Add(part);
        Cursor = Cursors.Hand;
        Visibility = Visibility.Hidden; // Hidden, not collapsed, so that it keeps its size.
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        SetColors(Look.Original);
    }

    /// <summary>Takes the colors of the overlay around it.</summary>
    public void SetColors(Look look)
    {
        _cool = Fill(255, look.You.Red, look.You.Green, look.You.Blue);
        _alert = Fill(255, look.Waiting.Red, look.Waiting.Green, look.Waiting.Blue);
        _slash.Stroke = _alert;
    }

    /// <param name="isOver">The mouse is over the rings.</param>
    /// <param name="isMuted">Whether the call is muted, or null outside a call.</param>
    /// <param name="isAnswerWanted">A click goes to the window where Claude waits for your answer.</param>
    /// <param name="words">What the rings show.</param>
    /// <param name="held">0 to 1 through holding it down.</param>
    /// <param name="elapsed">Seconds since the last frame.</param>
    public void Update(bool isOver, bool? isMuted, bool isAnswerWanted, string words, double held, double elapsed)
    {
        bool isWanted = isOver || isMuted == true || held > 0;
        _opacity += ((isWanted ? 1 : 0) - _opacity) * (1 - Math.Exp(-elapsed / FadeSeconds));
        if (!isWanted && _opacity < 0.02)
        {
            (_opacity, Visibility) = (0, Visibility.Hidden);
            return;
        }
        (Visibility, Opacity) = (Visibility.Visible, _opacity);

        // Away from the rings only "Muted" stays. While the rest fades, it keeps saying what it said.
        bool isMutedOnly = isMuted == true && !isOver;
        _icon.Text = isAnswerWanted ? GoTo : isMuted is null ? Move : Microphone;
        _icon.Foreground = isMuted == true || isAnswerWanted ? _alert : _cool;
        _back.Stroke = _icon.Foreground;
        _slash.Visibility = isMuted == true ? Visibility.Visible : Visibility.Collapsed;
        _words.Text = held > 0 ? "Keep holding to move" : isMutedOnly ? "Muted" : words;
        _hint.Text = isMuted switch
        {
            _ when isAnswerWanted => "Click to go to it, hold to move",
            true => "Click to unmute, hold to move",
            false => "Click to mute, hold to move",
            null => "Hold to move",
        };
        _hint.Visibility = held == 0 && !isMutedOnly && ActualWidth >= SmallestWithHint ? Visibility.Visible : Visibility.Collapsed;
        _progress.Data = held > 0 ? Arc(held) : null;
    }

    private void Arrange(double size)
    {
        double across = size * Reach;
        _back.Width = _back.Height = across;
        _icon.FontSize = Math.Max(10, across * 0.42);
        _slash.StrokeThickness = Math.Max(2, across * 0.045);
        double middle = size / 2, reach = across * 0.24;
        (_slash.X1, _slash.Y1, _slash.X2, _slash.Y2) = (middle - reach, middle - reach, middle + reach, middle + reach);
        _label.Margin = new Thickness(0, middle + across / 2 + LabelGap, 0, 0);
    }

    /// <summary>The part of the button's rim that shows how far along a hold is.</summary>
    private PathGeometry Arc(double part)
    {
        double middle = ActualWidth / 2, radius = ActualWidth * Reach / 2, angle = Math.Min(part, 0.999) * Math.Tau;
        var figure = new PathFigure { StartPoint = new Point(middle, middle - radius) };
        figure.Segments.Add(new ArcSegment(new Point(middle + radius * Math.Sin(angle), middle - radius * Math.Cos(angle)),
            new Size(radius, radius), 0, part > 0.5, SweepDirection.Clockwise, true));
        return new PathGeometry([figure]);
    }

    private static SolidColorBrush Fill(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }
}
