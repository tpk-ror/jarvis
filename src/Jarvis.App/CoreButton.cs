using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Jarvis.App;

/// <summary>
/// The button in the middle of the rings. It appears when the mouse is over them: a click
/// mutes a call, holding it down moves and resizes. While muted it stays, so you can tell.
/// </summary>
public sealed class CoreButton : Grid
{
    /// <summary>The button's radius, as a part of the rings' radius.</summary>
    public const double Reach = 0.3;

    private const double SmallestWithHint = 230, FadeSeconds = 0.1;
    private const string Microphone = "\uE720", Move = "\uE7C2"; // In Windows' own icon font.

    private static readonly SolidColorBrush Dark = Fill(225, 14, 20, 28), Cool = Fill(255, 64, 206, 255), Alert = Fill(255, 255, 98, 92);

    private readonly Ellipse _back = new() { Fill = Dark, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _icon = new()
    {
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Line _slash = new() { Stroke = Alert, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
    private readonly Path _progress = new() { Stroke = Brushes.White, StrokeThickness = 4, IsHitTestVisible = false };
    private readonly TextBlock _hint = new() { Foreground = Brushes.White, FontSize = 12 };
    private readonly Border _label;
    private double _opacity;

    public CoreButton()
    {
        _label = new Border
        {
            Background = Dark, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4, 8, 4), Child = _hint, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        foreach (UIElement part in (UIElement[])[_back, _icon, _slash, _progress, _label]) Children.Add(part);
        Cursor = Cursors.Hand;
        Visibility = Visibility.Hidden; // Hidden, not collapsed, so that it keeps its size.
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
    }

    /// <param name="isOver">The mouse is over the rings.</param>
    /// <param name="isMuted">Whether the call is muted, or null outside a call.</param>
    /// <param name="held">0 to 1 through holding it down.</param>
    /// <param name="elapsed">Seconds since the last frame.</param>
    public void Update(bool isOver, bool? isMuted, double held, double elapsed)
    {
        bool isWanted = isOver || isMuted == true || held > 0;
        _opacity += ((isWanted ? 1 : 0) - _opacity) * (1 - Math.Exp(-elapsed / FadeSeconds));
        if (!isWanted && _opacity < 0.02)
        {
            (_opacity, Visibility) = (0, Visibility.Hidden);
            return;
        }
        (Visibility, Opacity) = (Visibility.Visible, _opacity);

        bool hasRoom = ActualWidth >= SmallestWithHint;
        _icon.Text = isMuted is null ? Move : Microphone;
        _icon.Foreground = isMuted == true ? Alert : Cool;
        _back.Stroke = _icon.Foreground;
        _slash.Visibility = isMuted == true ? Visibility.Visible : Visibility.Collapsed;
        _hint.Text = held > 0 ? "Keep holding to move"
            : isMuted == true ? (isOver && hasRoom ? "Click to unmute, hold to move" : "Muted")
            : isMuted == false ? "Click to mute, hold to move"
            : "Hold to move";
        _label.Visibility = hasRoom || (isMuted == true && held == 0) ? Visibility.Visible : Visibility.Collapsed;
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
        _label.RenderTransform = new TranslateTransform(0, across / 2 + 20);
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
