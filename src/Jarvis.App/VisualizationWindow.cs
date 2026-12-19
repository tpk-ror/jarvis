using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SkiaSharp;
using SkiaSharp.Views.WPF;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>
/// Lets you choose how the overlay looks: its style, its colors, and how long, fast, bright and
/// dark things are. Each choice shows at once, here in a pretend call and on the real overlay.
/// </summary>
public sealed class VisualizationWindow : Window
{
    /// <summary>The pretend call up to where it hangs up, so that the preview never goes away.</summary>
    private const double PreviewSeconds = 18.4;

    private static readonly (VisualStyle Style, string Name, string About)[] Styles =
    [
        (VisualStyle.Reactor, "Reactor", "The original rings"),
        (VisualStyle.Dashboard, "Dashboard", "Lines from left to right"),
        (VisualStyle.Globe, "Globe", "A turning sphere of lights"),
        (VisualStyle.Helix, "Helix", "Your strand and Claude's, wound together"),
        (VisualStyle.Hive, "Hive", "A honeycomb that lights up"),
        (VisualStyle.Matrix, "Matrix", "Glyph rain, read like a terminal"),
        (VisualStyle.MindMap, "Mind map", "Ideas branching from one center"),
        (VisualStyle.Aperture, "Aperture", "An iris that opens to listen"),
    ];
    private const int StylesPerRow = 4;

    private static readonly (string Name, Func<Look, SKColor> Get, Action<Visual, string> Set)[] Colors =
    [
        ("You, talking", look => look.You, (visual, color) => visual.You = color),
        ("Claude, talking", look => look.Claude, (visual, color) => visual.Claude = color),
        ("Claude needs your answer", look => look.Waiting, (visual, color) => visual.Waiting = color),
        ("Tasks Claude works on", look => look.Tasks, (visual, color) => visual.Tasks = color),
    ];

    private static readonly (string Name, (double Least, double Most) Range, Func<Visual, double> Get, Action<Visual, double> Set)[] Strengths =
    [
        ("Bar length", Visual.BarLengths, visual => visual.BarLength, (visual, value) => visual.BarLength = value),
        ("Speed", Visual.Speeds, visual => visual.Speed, (visual, value) => visual.Speed = value),
        ("Glow", Visual.Glows, visual => visual.Glow, (visual, value) => visual.Glow = value),
        ("Dark background", Visual.Shades, visual => visual.Shade, (visual, value) => visual.Shade = value),
    ];

    // A little lighter than the window, whatever is behind it.
    private static readonly SolidColorBrush Raised = Fill(14, 255, 255, 255), Picked = Fill(30, 255, 255, 255), Edge = Fill(28, 255, 255, 255);

    private readonly Settings _settings;
    private readonly Action _changed;
    private readonly OverlayDirector _director = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<IOverlayRenderer> _small = []; // One for the picture of each style.
    private readonly List<Action> _show = []; // Each sets one control to what is chosen.
    private readonly ColorChooser _chooser = new() { Margin = new Thickness(16, 0, 0, 0) };
    private IOverlayRenderer _renderer;
    private VisualStyle _style;
    private OverlayFrame _frame;
    private double _lastFrame, _step;
    private bool _isStill;
    private int _color; // Which of the colors the chooser changes.
    private bool _isShowing; // The controls are being set, not used.

    /// <param name="settings">Where the look is kept.</param>
    /// <param name="changed">Called after each change, to show it on the real overlay.</param>
    public VisualizationWindow(Settings settings, Action changed)
    {
        (_settings, _changed) = (settings, changed);
        _style = settings.Visual.GetStyle();
        _renderer = Visual.CreateRenderer(_style);
        Title = "Jarvis's visualization";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
#pragma warning disable WPF0001 // Windows' own dark look for a window is new in WPF, and may still change.
        ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001

        // Half dark and half light, because the overlay floats over windows of both kinds.
        Color dark = Color.FromRgb(24, 26, 32), light = Color.FromRgb(245, 245, 247);
        SKElement preview = Picture(null, 296);
        var tile = new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(8), Child = preview, BorderBrush = Edge, BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush(
                [new GradientStop(dark, 0), new GradientStop(dark, 0.5), new GradientStop(light, 0.5), new GradientStop(light, 1)], 0),
        };
        var caption = new TextBlock
        {
            FontSize = 12, Opacity = 0.6, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 7, 0, 8),
        };
        _show.Add(() => caption.Text = $"{Styles.First(one => one.Style == _settings.Visual.GetStyle()).About}.\nA pretend call, drawn with your choices.");

        const double gap = 6;
        var styles = new UniformGrid { Columns = StylesPerRow, Margin = new Thickness(-gap / 2) };
        var pictures = new List<SKElement> { preview };
        foreach ((VisualStyle style, string name, string about) in Styles)
        {
            IOverlayRenderer small = Visual.CreateRenderer(style);
            _small.Add(small);
            SKElement picture = Picture(small, 44);
            pictures.Add(picture);
            var both = new StackPanel
            {
                Children = { picture, new TextBlock { Text = name, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) } },
            };
            Border choice = Choice(both, new Thickness(2, 5, 2, 4), () =>
            {
                Change(visual => visual.Style = style.ToString());
                ShowAll();
            });
            choice.Margin = new Thickness(gap / 2);
            choice.ToolTip = about;
            _show.Add(() => Mark(choice, _settings.Visual.GetStyle() == style));
            styles.Children.Add(choice);
        }

        var names = new StackPanel { Width = 226 };
        for (int i = 0; i < Colors.Length; i++)
        {
            int which = i;
            var swatch = new Border { Width = 28, Height = 18, CornerRadius = new CornerRadius(4), BorderBrush = Edge, BorderThickness = new Thickness(1) };
            var row = new DockPanel();
            DockPanel.SetDock(swatch, Dock.Left);
            row.Children.Add(swatch);
            row.Children.Add(new TextBlock { Text = Colors[i].Name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            Border choice = Choice(row, new Thickness(8, 9, 8, 9), () =>
            {
                _color = which;
                ShowAll();
            });
            choice.Margin = new Thickness(0, i == 0 ? 0 : 4, 0, 0);
            _show.Add(() =>
            {
                SKColor color = Colors[which].Get(_settings.Visual.ToLook());
                swatch.Background = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
                Mark(choice, _color == which);
            });
            names.Children.Add(choice);
        }
        _chooser.Chosen += color =>
        {
            Change(visual => Colors[_color].Set(visual, Visual.Hex(color)));
            ShowAll();
        };
        _show.Add(() => _chooser.Show(Colors[_color].Get(_settings.Visual.ToLook())));

        var strengths = new StackPanel();
        foreach (var (name, range, get, set) in Strengths)
        {
            var percent = new TextBlock { Width = 48, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var slider = new Slider
            {
                Minimum = range.Least, Maximum = range.Most, Width = 250, VerticalAlignment = VerticalAlignment.Center,
                TickFrequency = 0.05, IsSnapToTickEnabled = true, SmallChange = 0.05, LargeChange = 0.25,
            };
            slider.ValueChanged += (_, e) =>
            {
                percent.Text = $"{Math.Round(e.NewValue * 100)}%";
                Change(visual => set(visual, e.NewValue));
            };
            _show.Add(() =>
            {
                slider.Value = Math.Clamp(get(_settings.Visual), range.Least, range.Most);
                percent.Text = $"{Math.Round(slider.Value * 100)}%";
            });
            var row = new DockPanel { Margin = new Thickness(0, strengths.Children.Count == 0 ? 0 : 2, 0, 0) };
            var control = new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, percent } };
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            row.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            strengths.Children.Add(row);
        }

        var original = new Button { Content = "Back to the original", Padding = new Thickness(14, 7, 14, 7) };
        original.Click += (_, _) =>
        {
            _settings.Visual = new Visual();
            ShowAll();
            Apply();
        };
        var close = new Button { Content = "Close", Padding = new Thickness(24, 7, 24, 7), Margin = new Thickness(8, 0, 0, 0), IsCancel = true, IsDefault = true };
        close.Click += (_, _) => Close();

        var left = new StackPanel { Width = 350, Children = { tile, caption, styles } };
        var right = new StackPanel
        {
            Margin = new Thickness(20, 0, 0, 0),
            Children =
            {
                Card("Colors", new StackPanel { Orientation = Orientation.Horizontal, Children = { names, _chooser } }),
                Card("Strength", strengths),
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { original, close } },
            },
        };
        Content = new StackPanel
        {
            Margin = new Thickness(24, 16, 24, 20),
            Children =
            {
                new TextBlock { Text = "How Jarvis looks", FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) },
                new StackPanel { Orientation = Orientation.Horizontal, Children = { left, right } },
            },
        };

        EventHandler draw = (_, _) =>
        {
            double now = _clock.Elapsed.TotalSeconds;
            (_step, _lastFrame) = (Math.Min(now - _lastFrame, 0.1), now);
            _frame = _director.Update(DemoCall.At(now % PreviewSeconds), _step);
            _isStill = !SystemParameters.ClientAreaAnimation;
            foreach (SKElement picture in pictures) picture.InvalidateVisual();
        };
        CompositionTarget.Rendering += draw;
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= draw;
            _renderer.Dispose();
            foreach (IOverlayRenderer small in _small) small.Dispose();
            _settings.Save();
        };
        ShowLook();
        ShowAll();
    }

    /// <summary>A picture of the pretend call, in one style or, without one, in the style that is chosen.</summary>
    private SKElement Picture(IOverlayRenderer? only, double size)
    {
        var picture = new SKElement { Width = size, Height = size };
        picture.PaintSurface += (_, e) =>
            (only ?? _renderer).Draw(e.Surface.Canvas, Math.Min(e.Info.Width, e.Info.Height), _frame, _step, _isStill);
        return picture;
    }

    private void Change(Action<Visual> change)
    {
        if (_isShowing) return;
        change(_settings.Visual);
        Apply();
    }

    /// <summary>Draws the pictures here and the real overlay as chosen.</summary>
    private void Apply()
    {
        VisualStyle style = _settings.Visual.GetStyle();
        if (style != _style)
        {
            _renderer.Dispose();
            (_style, _renderer) = (style, Visual.CreateRenderer(style));
        }
        ShowLook();
        _changed();
    }

    private void ShowLook()
    {
        Look look = _settings.Visual.ToLook();
        _renderer.Look = look;
        foreach (IOverlayRenderer small in _small) small.Look = look;
    }

    private void ShowAll()
    {
        _isShowing = true;
        foreach (Action show in _show) show();
        _isShowing = false;
    }

    /// <summary>Something to choose with a click, or with the space bar once Tab has reached it.</summary>
    private static Border Choice(UIElement content, Thickness padding, Action chosen)
    {
        var choice = new Border
        {
            Child = content, Padding = padding, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5),
            Cursor = Cursors.Hand, Focusable = true,
        };
        choice.MouseLeftButtonUp += (_, _) => chosen();
        choice.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Space or Key.Enter)) return;
            e.Handled = true;
            chosen();
        };
        return choice;
    }

    private void Mark(Border choice, bool isChosen)
    {
        SKColor accent = _settings.Visual.ToLook().You;
        choice.Background = isChosen ? Picked : Raised;
        choice.BorderBrush = isChosen ? new SolidColorBrush(Color.FromRgb(accent.Red, accent.Green, accent.Blue)) : Brushes.Transparent;
    }

    /// <summary>A group of choices, set apart from the others.</summary>
    private static Border Card(string heading, UIElement choices) => new()
    {
        Background = Raised, BorderBrush = Edge, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 10, 16, 14), Margin = new Thickness(0, 0, 0, 12),
        Child = new StackPanel
        {
            Children = { new TextBlock { Text = heading, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) }, choices },
        },
    };

    private static SolidColorBrush Fill(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }
}
