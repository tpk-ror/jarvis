using SkiaSharp;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>The ways the overlay can be drawn.</summary>
public enum VisualStyle { Reactor, Dashboard, Globe, Helix, Hive, Matrix, MindMap, Aperture }

/// <summary>
/// What a style is drawn with: a color for each meaning, and how long, fast, bright and dark
/// things are, where 1 is the original.
/// </summary>
public readonly record struct Look(SKColor You, SKColor Claude, SKColor Waiting, SKColor Tasks,
    float BarLength = 1, float Speed = 1, float Glow = 1, float Shade = 1)
{
    public static readonly Look Original = new(new(64, 206, 255), new(255, 176, 66), new(255, 98, 92), new(255, 226, 64));
}

/// <summary>Draws the overlay in one style.</summary>
public interface IOverlayRenderer : IDisposable
{
    Look Look { get; set; }

    /// <param name="canvas">Cleared, then drawn on.</param>
    /// <param name="size">Width and height in pixels.</param>
    /// <param name="frame">What to show.</param>
    /// <param name="elapsed">Seconds since the last frame.</param>
    /// <param name="isStill">Draw without movement, for people who turned animations off.</param>
    void Draw(SKCanvas canvas, int size, in OverlayFrame frame, double elapsed, bool isStill);
}

/// <summary>How you chose the overlay to look, as it is saved.</summary>
public sealed class Visual
{
    /// <summary>How far each slider goes.</summary>
    public static readonly (double Least, double Most) BarLengths = (0.5, 1.5), Speeds = (0.25, 2), Glows = (0, 1.5), Shades = (0, 1);

    /// <summary>The name of a VisualStyle; an unknown one draws the reactor.</summary>
    public string Style { get; set; } = nameof(VisualStyle.Reactor);

    /// <summary>Colors as #RRGGBB; one that cannot be read is drawn as the original.</summary>
    public string You { get; set; } = Hex(Look.Original.You);
    public string Claude { get; set; } = Hex(Look.Original.Claude);
    public string Waiting { get; set; } = Hex(Look.Original.Waiting);
    public string Tasks { get; set; } = Hex(Look.Original.Tasks);

    public double BarLength { get; set; } = 1;
    public double Speed { get; set; } = 1;
    public double Glow { get; set; } = 1;

    /// <summary>How dark the background behind the overlay is; 0 leaves it out.</summary>
    public double Shade { get; set; } = 1;

    public VisualStyle GetStyle() => Enum.TryParse(Style, out VisualStyle style) && Enum.IsDefined(style) ? style : VisualStyle.Reactor;

    public Look ToLook() => new(
        Color(You, Look.Original.You), Color(Claude, Look.Original.Claude), Color(Waiting, Look.Original.Waiting), Color(Tasks, Look.Original.Tasks),
        Within(BarLength, BarLengths), Within(Speed, Speeds), Within(Glow, Glows), Within(Shade, Shades));

    public static IOverlayRenderer CreateRenderer(VisualStyle style) => style switch
    {
        VisualStyle.Dashboard => new DashboardRenderer(),
        VisualStyle.Globe => new GlobeRenderer(),
        VisualStyle.Helix => new HelixRenderer(),
        VisualStyle.Hive => new HiveRenderer(),
        VisualStyle.Matrix => new MatrixRenderer(),
        VisualStyle.MindMap => new MindMapRenderer(),
        VisualStyle.Aperture => new ApertureRenderer(),
        _ => new ReactorRenderer(),
    };

    public static string Hex(SKColor color) => $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}";

    private static SKColor Color(string? hex, SKColor original) => SKColor.TryParse(hex, out SKColor color) ? color.WithAlpha(255) : original;

    private static float Within(double value, (double Least, double Most) range) =>
        double.IsFinite(value) ? (float)Math.Clamp(value, range.Least, range.Most) : 1;
}
