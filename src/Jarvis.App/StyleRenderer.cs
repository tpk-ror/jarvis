using SkiaSharp;
using Jarvis.Core;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// What most styles share: how one state eases into the next, how loud each voice was a moment
/// ago, and the pens. A style only says what to draw, where 1 is half the overlay.
/// </summary>
/// <param name="middle">How dark the soft disc behind the style is in its middle; 0 leaves it out.</param>
/// <param name="rim">How dark it is near its rim, where it starts to fade.</param>
public abstract class StyleRenderer(float middle = 0, float rim = 0) : IOverlayRenderer
{
    protected const int MostJobs = 4; // More than this could not be counted at a glance.
    private const int Moments = 40;
    private const double MomentsPerSecond = 22;
    private const float Faintest = 0.004f; // Anything fainter is not worth drawing.

    /// <summary>Where everything stands without movement: a breath is full, and a blink is on.</summary>
    private const double StillWave = 0.5;

    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKPathBuilder _shape = new();
    private SKImage? _shade;
    private int _layerSize;
    private double _energy, _thinking, _waiting, _shift;
    private readonly double[] _jobs = new double[MostJobs];

    public Look Look { get; set; } = Look.Original;

    /// <summary>The color of whoever's turn it is.</summary>
    protected SKColor Color { get; private set; }

    /// <summary>How loud it is now, and over the last half second.</summary>
    protected float Level { get; private set; }
    protected float Energy => (float)_energy;

    /// <summary>0 while you talk, 1 while Claude does.</summary>
    protected float Warmth { get; private set; }

    /// <summary>0 to 1: how far Claude is into thinking, and into waiting for you.</summary>
    protected float Thinking => (float)_thinking;
    protected float Waiting => (float)_waiting;

    /// <summary>The seconds that have passed at the chosen speed: in all, and since the last frame.</summary>
    protected double Wave { get; private set; }
    protected double Step { get; private set; }

    /// <summary>An angle that turns faster while something happens, and stops while Claude waits.</summary>
    protected double Spin { get; private set; }

    /// <summary>Slowly goes up and down, for what shows while Claude waits.</summary>
    protected float Breath => 0.75f + 0.25f * (float)Math.Sin(Wave * Math.PI);

    /// <summary>How much of everything to show, and how far the part that arrives first has arrived.</summary>
    protected float Opacity { get; private set; }
    protected float Shown => Arrived(0);

    /// <summary>How loud each of you was, the latest first.</summary>
    protected float[] You { get; } = new float[Moments];
    protected float[] Claude { get; } = new float[Moments];

    private float _assembled;

    /// <summary>When a layer appears during the intro, 0 to 1.</summary>
    protected float Arrived(float layer) => Arrive(_assembled, layer);

    /// <summary>How far the sign of a job has been drawn, 0 to 1.</summary>
    protected float Job(int index) => (float)_jobs[index];

    /// <summary>How loud it was some moments ago, between two moments if need be.</summary>
    protected static float Heard(float[] voice, double ago)
    {
        int i = Math.Clamp((int)ago, 0, Moments - 2);
        float part = (float)Math.Clamp(ago - i, 0, 1);
        return voice[i] * (1 - part) + voice[i + 1] * part;
    }

    protected abstract void DrawStyle(SKCanvas canvas);

    public void Draw(SKCanvas canvas, int size, in OverlayFrame frame, double elapsed, bool isStill)
    {
        canvas.Clear(SKColors.Transparent);
        if (frame.State == OverlayState.Hidden || size < 16) return;
        Move(frame, elapsed, isStill);

        float progress = (float)frame.Progress;
        bool isStarting = frame.State == OverlayState.Starting, isEnding = frame.State == OverlayState.Ending;
        Opacity = isEnding ? 1 - progress : isStarting && isStill ? progress : 1;
        _assembled = isStarting && !isStill ? progress : 1;
        Color = Mix(Mix(Look.You, Look.Claude, Warmth), Look.Waiting, Waiting);

        float radius = size / 2f, leaving = isEnding && !isStill ? 1 - 0.08f * progress : 1;
        canvas.Save();
        canvas.Translate(radius, radius);
        canvas.Scale(radius * leaving);
        if (middle > 0) DrawShade(canvas, size, leaving < 1);
        DrawStyle(canvas);
        canvas.Restore();
    }

    private void Move(in OverlayFrame frame, double elapsed, bool isStill)
    {
        _energy += (frame.Level - _energy) * (1 - Math.Exp(-elapsed / 0.5));
        double ease = 1 - Math.Exp(-elapsed / 0.25);
        _thinking += ((frame.State == OverlayState.Thinking ? 1 : 0) - _thinking) * ease;
        _waiting += ((frame.State == OverlayState.Waiting ? 1 : 0) - _waiting) * ease;
        for (int i = 0; i < MostJobs; i++)
        {
            double goal = i < frame.Jobs ? 1 : 0;
            _jobs[i] = Math.Abs(goal - _jobs[i]) < 0.005 ? goal : _jobs[i] + (goal - _jobs[i]) * ease;
        }

        Warmth = (float)frame.Warmth;
        Level = isStill ? (float)_energy : (float)frame.Level;
        float you = Level * (1 - Warmth), claude = Level * Warmth;
        if (isStill)
        {
            (Wave, Spin, Step) = (StillWave, 0, 0);
            for (int i = 0; i < Moments; i++)
            {
                float shape = 0.65f + 0.35f * MathF.Sin(i * 0.5f); // As if the voice had gently risen and fallen.
                (You[i], Claude[i]) = (you * shape, claude * shape);
            }
            return;
        }

        Step = elapsed * Look.Speed;
        Spin += Step * (0.16 + 0.5 * _energy + 0.45 * _thinking) * (1 - _waiting);
        Wave += Step;
        for (_shift += Step * MomentsPerSecond; _shift >= 1; _shift--)
        {
            Push(You, you);
            Push(Claude, claude);
        }
    }

    /// <summary>A soft dark disc that keeps the style readable over a white window.</summary>
    private void DrawShade(SKCanvas canvas, int size, bool isShrinking)
    {
        if (_layerSize != size)
        {
            _shade?.Dispose();
            (_shade, _layerSize) = (RenderShade(size, middle, rim), size);
        }
        _fill.Color = SKColors.Black.WithAlpha(Alpha(Opacity * Shown * Look.Shade));
        // At full size it lines up with the pixels, so smoothing it would only cost time.
        canvas.DrawImage(_shade!, new SKRect(-1, -1, 1, 1), new SKSamplingOptions(isShrinking ? SKFilterMode.Linear : SKFilterMode.Nearest), _fill);
    }

    /// <summary>The light behind a style, from the middle outwards.</summary>
    protected void Glow(SKCanvas canvas, float radius, params ReadOnlySpan<(float At, float Opacity)> stops)
    {
        using SKShader shader = Fade(Color, radius, Opacity * Shown * Look.Glow, stops);
        _fill.Color = SKColors.Black;
        _fill.Shader = shader;
        canvas.DrawCircle(0, 0, radius, _fill);
        _fill.Shader = null;
    }

    /// <summary>Fills a shape with a light that fades from the middle outwards.</summary>
    protected void FillFading(SKCanvas canvas, SKColor color, float radius, float opacity, ReadOnlySpan<SKPoint> shape,
        params ReadOnlySpan<(float At, float Opacity)> stops)
    {
        using SKShader shader = Fade(color, radius, opacity, stops);
        _fill.Shader = shader;
        Fill(canvas, SKColors.Black, 1, shape);
        _fill.Shader = null;
    }

    private static SKShader Fade(SKColor color, float radius, float opacity, ReadOnlySpan<(float At, float Opacity)> stops)
    {
        var (colors, places) = (new SKColor[stops.Length], new float[stops.Length]);
        for (int i = 0; i < stops.Length; i++) (colors[i], places[i]) = (color.WithAlpha(Alpha(opacity * stops[i].Opacity)), stops[i].At);
        return SKShader.CreateRadialGradient(SKPoint.Empty, radius, colors, places, SKShaderTileMode.Clamp);
    }

    /// <summary>How the ends of the lines drawn from now on look.</summary>
    protected SKStrokeCap LineEnds { set => _stroke.StrokeCap = value; }

    protected void Line(SKCanvas canvas, SKColor color, float opacity, float width, SKPoint from, SKPoint to)
    {
        if (Pen(color, opacity, width)) canvas.DrawLine(from, to, _stroke);
    }

    protected void Line(SKCanvas canvas, SKColor color, float opacity, float width, ReadOnlySpan<SKPoint> points, bool isClosed = false)
    {
        if (points.Length < 2 || !Pen(color, opacity, width)) return;
        _shape.AddPoly(points, isClosed);
        using SKPath path = _shape.Detach();
        canvas.DrawPath(path, _stroke);
    }

    protected void Ring(SKCanvas canvas, SKColor color, float opacity, float width, float radius, SKPoint at = default)
    {
        if (Pen(color, opacity, width)) canvas.DrawCircle(at, radius, _stroke);
    }

    /// <summary>A part of a circle, in radians, clockwise from the right.</summary>
    protected void Arc(SKCanvas canvas, SKColor color, float opacity, float width, float radius, double from, double length)
    {
        const double degrees = 180 / Math.PI;
        if (Pen(color, opacity, width))
            canvas.DrawArc(new SKRect(-radius, -radius, radius, radius), (float)(from * degrees % 360), (float)(length * degrees), false, _stroke);
    }

    protected void Dot(SKCanvas canvas, SKColor color, float opacity, SKPoint at, float radius)
    {
        if (opacity < Faintest || radius <= 0) return;
        _fill.Color = color.WithAlpha(Alpha(opacity));
        canvas.DrawCircle(at, radius, _fill);
    }

    protected void Fill(SKCanvas canvas, SKColor color, float opacity, ReadOnlySpan<SKPoint> shape)
    {
        if (opacity < Faintest) return;
        _shape.AddPoly(shape, true);
        using SKPath path = _shape.Detach();
        Fill(canvas, color, opacity, path);
    }

    protected void Fill(SKCanvas canvas, SKColor color, float opacity, SKPath shape)
    {
        if (opacity < Faintest) return;
        _fill.Color = color.WithAlpha(Alpha(opacity));
        canvas.DrawPath(shape, _fill);
    }

    private bool Pen(SKColor color, float opacity, float width)
    {
        _stroke.Color = color.WithAlpha(Alpha(opacity));
        _stroke.StrokeWidth = width;
        return opacity >= Faintest;
    }

    /// <summary>A point at a distance from the middle, in radians clockwise from the right.</summary>
    protected static SKPoint Around(double angle, double distance) => new((float)(Math.Cos(angle) * distance), (float)(Math.Sin(angle) * distance));

    /// <summary>What is left of a number after taking away as many whole lengths as fit; never negative.</summary>
    protected static double Wrap(double value, double length) => (value % length + length) % length;

    public virtual void Dispose()
    {
        _shade?.Dispose();
        _stroke.Dispose();
        _fill.Dispose();
        _shape.Dispose();
    }
}
