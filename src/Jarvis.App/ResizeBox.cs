using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>The box drawn around the rings while they can be moved and resized.</summary>
public sealed class ResizeBox : Grid
{
    /// <summary>How far from an edge its side can be grabbed, and from both edges a corner.</summary>
    public const double SideGrip = 10, CornerGrip = 26;

    private const double SmallestWithHint = 230;

    private static readonly SolidColorBrush Line = Fill(255, 64, 206, 255), Dark = Fill(215, 14, 20, 28);

    /// <summary>Raised when you press Done.</summary>
    public event Action? Done;

    public ResizeBox()
    {
        // Windows sends the mouse through fully transparent pixels, so the tint also catches it.
        Background = Fill(30, 64, 206, 255);
        Cursor = Cursors.SizeAll;

        // The dark line keeps the bright one visible on a light background.
        Children.Add(new Border { BorderBrush = Dark, BorderThickness = new Thickness(4), Margin = new Thickness(3), IsHitTestVisible = false });
        Children.Add(new Border { BorderBrush = Line, BorderThickness = new Thickness(2), Margin = new Thickness(4), IsHitTestVisible = false });
        foreach (HorizontalAlignment x in (HorizontalAlignment[])[HorizontalAlignment.Left, HorizontalAlignment.Right])
            foreach (VerticalAlignment y in (VerticalAlignment[])[VerticalAlignment.Top, VerticalAlignment.Bottom])
                Children.Add(new Border
                {
                    Width = 16, Height = 16, HorizontalAlignment = x, VerticalAlignment = y,
                    Background = Line, BorderBrush = Dark, BorderThickness = new Thickness(2), IsHitTestVisible = false,
                });

        var hint = new Border
        {
            Background = Dark, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(26, 18, 26, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = "Drag a corner to resize, the middle to move", Foreground = Brushes.White, FontSize = 12,
                TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            },
        };
        Children.Add(hint);
        SizeChanged += (_, e) => hint.Visibility = e.NewSize.Width < SmallestWithHint ? Visibility.Collapsed : Visibility.Visible;

        var done = new Button
        {
            Content = "Done", FontSize = 13, FontWeight = FontWeights.SemiBold, Padding = new Thickness(18, 5, 18, 5), Margin = new Thickness(0, 0, 0, 18),
            Background = Line, Foreground = Fill(255, 14, 20, 28), BorderThickness = new Thickness(0), Cursor = Cursors.Arrow,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
        };
        done.Click += (_, _) => Done?.Invoke();
        Children.Add(done);
    }

    /// <summary>Shows with the mouse pointer what dragging here would do.</summary>
    public void ShowGrip(BoxEdge edge) => Cursor = edge switch
    {
        BoxEdge.TopLeft or BoxEdge.BottomRight => Cursors.SizeNWSE,
        BoxEdge.TopRight or BoxEdge.BottomLeft => Cursors.SizeNESW,
        BoxEdge.Left or BoxEdge.Right => Cursors.SizeWE,
        BoxEdge.Top or BoxEdge.Bottom => Cursors.SizeNS,
        _ => Cursors.SizeAll,
    };

    private static SolidColorBrush Fill(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }
}
