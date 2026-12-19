using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using SkiaSharp;

namespace Jarvis.App;

/// <summary>
/// Where you choose a color: a field for how strong and how bright it is, a strip for its hue,
/// a row of ready-made ones, and its code for those who know it.
/// </summary>
public sealed class ColorChooser : StackPanel
{
    private const double FieldWidth = 216, FieldHeight = 118, Mark = 14;

    private static readonly string[] Ready = ["#40CEFF", "#3DF5C8", "#7CFF6B", "#FFE240", "#FFB042", "#FF625C", "#FF6BD6", "#B48CFF", "#FFFFFF"];

    private readonly GradientStop _pure = new(Colors.Red, 1); // The hue at its strongest, in the field's corner.
    private readonly Ellipse _fieldMark = Marker(), _stripMark = Marker();
    private readonly TextBox _code = new() { Width = 104, MaxLength = 7, HorizontalAlignment = HorizontalAlignment.Right };
    private double _hue, _strength = 1, _brightness = 1; // 0 to 360, and 0 to 1 twice.

    /// <summary>Raised with each color you choose, also while you drag.</summary>
    public event Action<SKColor>? Chosen;

    public ColorChooser()
    {
        Width = FieldWidth;

        var field = new Grid { Width = FieldWidth, Height = FieldHeight, Cursor = Cursors.Cross };
        field.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = new LinearGradientBrush([new GradientStop(Colors.White, 0), _pure], 0) });
        field.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
        field.Children.Add(new Canvas { IsHitTestVisible = false, Children = { _fieldMark } });
        Drag(field, at => (_strength, _brightness) = (Part(at.X / FieldWidth), 1 - Part(at.Y / FieldHeight)));

        var rainbow = new GradientStopCollection();
        for (int i = 0; i <= 6; i++) rainbow.Add(new GradientStop(Brush(SKColor.FromHsv(i % 6 * 60, 100, 100)).Color, i / 6.0));
        var strip = new Grid { Width = FieldWidth, Height = Mark, Margin = new Thickness(0, 10, 0, 0), Cursor = Cursors.Hand };
        strip.Children.Add(new Border { CornerRadius = new CornerRadius(Mark / 2), Background = new LinearGradientBrush(rainbow, 0) });
        strip.Children.Add(new Canvas { IsHitTestVisible = false, Children = { _stripMark } });
        Drag(strip, at => _hue = Part(at.X / FieldWidth) * 359.9);

        var ready = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        const double size = 20, gap = (FieldWidth - 9 * size) / 8;
        foreach (string made in Ready)
        {
            SKColor color = SKColor.Parse(made);
            var swatch = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Brush(color), Cursor = Cursors.Hand, ToolTip = made,
                Margin = new Thickness(ready.Children.Count == 0 ? 0 : gap, 0, 0, 0),
            };
            swatch.MouseLeftButtonUp += (_, _) => Choose(color);
            ready.Children.Add(swatch);
        }

        _code.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) TakeCode();
        };
        _code.LostKeyboardFocus += (_, _) => TakeCode();
        var code = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        DockPanel.SetDock(_code, Dock.Right);
        code.Children.Add(_code);
        code.Children.Add(new TextBlock { Text = "Code", Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });

        foreach (UIElement part in (UIElement[])[field, strip, ready, code]) Children.Add(part);
        Place();
    }

    public SKColor Current => SKColor.FromHsv((float)_hue, (float)(_strength * 100), (float)(_brightness * 100));

    /// <summary>Shows a color without raising Chosen.</summary>
    public void Show(SKColor color)
    {
        if (color != Current) Take(color);
        Place();
    }

    private void Choose(SKColor color)
    {
        Take(color);
        Place();
        Chosen?.Invoke(Current);
    }

    private void Take(SKColor color)
    {
        color.ToHsv(out float hue, out float strength, out float brightness);
        if (strength > 0 && brightness > 0) _hue = hue; // Grey and black have no hue, so the strip stays where it was.
        (_strength, _brightness) = (strength / 100, brightness / 100);
    }

    private void TakeCode()
    {
        string code = _code.Text.Trim();
        if (code.Length is 6 or 7 && SKColor.TryParse(code, out SKColor color))
        {
            if (color.WithAlpha(255) != Current) Choose(color.WithAlpha(255));
        }
        else _code.Text = Visual.Hex(Current);
    }

    /// <summary>Follows the mouse over a part from the press until the button is let go, also outside it.</summary>
    private void Drag(FrameworkElement part, Action<Point> pick)
    {
        void Pick(MouseEventArgs e)
        {
            pick(e.GetPosition(part));
            Place();
            Chosen?.Invoke(Current);
        }
        part.MouseLeftButtonDown += (_, e) =>
        {
            part.CaptureMouse();
            Pick(e);
        };
        part.MouseMove += (_, e) =>
        {
            if (part.IsMouseCaptured) Pick(e);
        };
        part.MouseLeftButtonUp += (_, _) => part.ReleaseMouseCapture();
    }

    private void Place()
    {
        SolidColorBrush pure = Brush(SKColor.FromHsv((float)_hue, 100, 100));
        _pure.Color = pure.Color;
        (_fieldMark.Fill, _stripMark.Fill) = (Brush(Current), pure);
        Canvas.SetLeft(_fieldMark, _strength * FieldWidth - Mark / 2);
        Canvas.SetTop(_fieldMark, (1 - _brightness) * FieldHeight - Mark / 2);
        Canvas.SetLeft(_stripMark, _hue / 360 * FieldWidth - Mark / 2);
        if (!_code.IsKeyboardFocused) _code.Text = Visual.Hex(Current);
    }

    private static double Part(double value) => Math.Clamp(value, 0, 1);

    private static Ellipse Marker() => new()
    {
        Width = Mark, Height = Mark, Stroke = Brushes.White, StrokeThickness = 2.5,
        Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.9 }, // So that it shows on white too.
    };

    private static SolidColorBrush Brush(SKColor color)
    {
        var brush = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
        brush.Freeze();
        return brush;
    }
}
