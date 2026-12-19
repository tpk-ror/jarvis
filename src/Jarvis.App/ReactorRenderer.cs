using SkiaSharp;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>
/// Draws the reactor: a bright core, a ring of coils, voice bars, ticks and rotating
/// segments, with a yellow ring around them for each job. Soft layers are drawn once per size and reused, so a frame stays cheap.
/// </summary>
public sealed class ReactorRenderer : IDisposable
{
    private static readonly SKColor Cool = new(64, 206, 255);
    private static readonly SKColor Warm = new(255, 176, 66);
    private static readonly SKColor Alert = new(255, 98, 92);
    private static readonly SKColor Job = new(255, 226, 64);

    private const int BarCount = 96, TickCount = 120, CoilCount = 10;
    private const int MostJobs = 4; // More than this would not fit, or be counted at a glance.
    private const float Edge = 0.895f, JobGap = 0.042f; // Where the reactor ends, and the step from ring to ring.
    private const int GlowDivisor = 3; // Blur hides the lost detail, and small images draw fast.

    private readonly SKPoint[] _bars = new SKPoint[BarCount * 2];
    private readonly SKPoint[] _minorTicks;
    private readonly SKPoint[] _majorTicks;
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint _fill = new() { IsAntialias = true };

    private SKImage? _shade, _ringGlow, _segmentGlow;
    private int _layerSize;
    private double _spin, _wave, _energy, _thinking, _waiting;
    private readonly double[] _jobs = new double[MostJobs]; // How far each ring has been drawn.

    public ReactorRenderer()
    {
        // Ticks in units of the radius; the canvas scales them.
        var minor = new List<SKPoint>();
        var major = new List<SKPoint>();
        for (int i = 0; i < TickCount; i++)
        {
            bool isMajor = i % 10 == 0;
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / TickCount);
            float outer = isMajor ? 0.765f : 0.745f;
            var list = isMajor ? major : minor;
            list.Add(new SKPoint(cos * 0.72f, sin * 0.72f));
            list.Add(new SKPoint(cos * outer, sin * outer));
        }
        (_minorTicks, _majorTicks) = ([.. minor], [.. major]);
    }

    /// <param name="canvas">Cleared, then drawn on.</param>
    /// <param name="size">Width and height in pixels.</param>
    /// <param name="frame">What to show.</param>
    /// <param name="elapsed">Seconds since the last frame.</param>
    /// <param name="isStill">Draw without movement, for people who turned animations off.</param>
    public void Draw(SKCanvas canvas, int size, in OverlayFrame frame, double elapsed, bool isStill)
    {
        canvas.Clear(SKColors.Transparent);
        if (frame.State == OverlayState.Hidden || size < 16) return;
        EnsureLayers(size);

        // Size follows the voice; brightness follows a slower average, so speech never strobes.
        _energy += (frame.Level - _energy) * (1 - Math.Exp(-elapsed / 0.5));
        double ease = 1 - Math.Exp(-elapsed / 0.25);
        _thinking += ((frame.State == OverlayState.Thinking ? 1 : 0) - _thinking) * ease;
        _waiting += ((frame.State == OverlayState.Waiting ? 1 : 0) - _waiting) * ease;
        for (int i = 0; i < MostJobs; i++)
        {
            double goal = i < frame.Jobs ? 1 : 0;
            _jobs[i] = Math.Abs(goal - _jobs[i]) < 0.005 ? goal : _jobs[i] + (goal - _jobs[i]) * ease;
        }
        if (!isStill)
        {
            _spin += elapsed * (0.16 + 0.5 * _energy + 0.45 * _thinking) * (1 - _waiting);
            _wave += elapsed;
        }
        float thinking = (float)_thinking, waiting = (float)_waiting;
        float level = isStill ? (float)_energy : (float)frame.Level;
        float spin = (float)(_spin * 180 / Math.PI);
        float warmth = (float)frame.Warmth;
        SKColor color = Mix(Mix(Cool, Warm, warmth), Alert, waiting);

        float progress = (float)frame.Progress;
        bool isEnding = frame.State == OverlayState.Ending;
        float opacity = isEnding ? 1 - progress : 1;
        float assembled = frame.State == OverlayState.Starting ? progress : 1;
        float radius = size / 2f;
        float leaving = isEnding && !isStill ? 1 - 0.08f * progress : 1;
        // The reactor makes room for the job rings once there is more than one.
        float fit = Math.Min(1, (0.975f - JobGap * (float)_jobs.Sum()) / Edge);
        float shrink = leaving * fit;

        float core = Arrive(assembled, 0), coils = Arrive(assembled, 1), bars = Arrive(assembled, 2),
              ticks = Arrive(assembled, 3), segments = Arrive(assembled, 4);

        // Neither of these turns, so they are copied straight across at full size.
        var whole = SKRect.Create(radius * (1 - shrink), radius * (1 - shrink), size * shrink, size * shrink);
        DrawLayer(canvas, _shade!, whole, SKColors.Black, opacity * core);
        DrawLayer(canvas, _ringGlow!, whole, color, opacity * coils * (0.55f + 0.25f * (float)_energy));

        // From here on, 1 unit is the overlay's radius.
        canvas.Save();
        canvas.Translate(radius, radius);
        canvas.Scale(radius * leaving);
        DrawJobs(canvas, Edge * fit, opacity * segments * (1 - waiting), isStill);
        canvas.Scale(fit);

        canvas.Save();
        Enter(canvas, segments, -spin * 0.6f, isStill);
        DrawLayer(canvas, _segmentGlow!, Circle(1), color, opacity * segments * 0.75f);
        DrawSegments(canvas, _stroke, color, opacity * segments);
        canvas.Restore();
        if (waiting > 0.01f) DrawHold(canvas, color, opacity * segments * waiting, isStill);

        canvas.Save();
        Enter(canvas, ticks, spin * 0.25f, isStill);
        Stroke(color, 0.45f * opacity * ticks, 0.004f);
        canvas.DrawPoints(SKPointMode.Lines, _minorTicks, _stroke);
        Stroke(color, 0.9f * opacity * ticks, 0.008f);
        canvas.DrawPoints(SKPointMode.Lines, _majorTicks, _stroke);
        canvas.Restore();

        DrawBars(canvas, color, opacity * bars, level, warmth);
        if (thinking > 0.01f) DrawScanner(canvas, color, opacity * bars * thinking, isStill);
        DrawCoils(canvas, color, opacity * coils, spin, isStill, coils);
        DrawCore(canvas, color, opacity * core, level);
        canvas.Restore();
    }

    private static void DrawSegments(SKCanvas canvas, SKPaint paint, SKColor color, float opacity)
    {
        paint.StrokeCap = SKStrokeCap.Butt;
        paint.Color = color.WithAlpha(Alpha(0.95f * opacity));
        paint.StrokeWidth = 0.032f;
        var outer = Circle(0.845f);
        canvas.DrawArc(outer, 8, 74, false, paint);
        canvas.DrawArc(outer, 98, 34, false, paint);
        canvas.DrawArc(outer, 188, 74, false, paint);
        canvas.DrawArc(outer, 278, 34, false, paint);

        paint.Color = color.WithAlpha(Alpha(0.5f * opacity));
        paint.StrokeWidth = 0.006f;
        canvas.DrawArc(outer, 140, 40, false, paint);
        canvas.DrawArc(outer, 320, 40, false, paint);
        canvas.DrawCircle(0, 0, 0.895f, paint);
    }

    private void DrawBars(SKCanvas canvas, SKColor color, float opacity, float level, float warmth)
    {
        // Claude's voice pushes the bars out and yours pulls them in, so the two
        // read differently without relying on color.
        for (int i = 0; i < BarCount; i++)
        {
            float angle = i * MathF.Tau / BarCount;
            double shape = 0.55 + 0.45 * Math.Sin(angle * 5 + _wave * 4.3) * Math.Sin(angle * 8 - _wave * 3.1);
            float length = level * (float)shape * 0.13f;
            (float sin, float cos) = MathF.SinCos(angle);
            float inner = 0.565f - 0.006f - length * (1 - warmth);
            float outer = 0.565f + 0.006f + length * warmth;
            _bars[i * 2] = new SKPoint(cos * inner, sin * inner);
            _bars[i * 2 + 1] = new SKPoint(cos * outer, sin * outer);
        }
        _stroke.StrokeCap = SKStrokeCap.Round;
        Stroke(color, 0.9f * opacity, 0.011f);
        canvas.DrawPoints(SKPointMode.Lines, _bars, _stroke);
        _stroke.StrokeCap = SKStrokeCap.Butt;
    }

    /// <summary>Thinking: two arcs chase each other around the voice ring.</summary>
    private void DrawScanner(SKCanvas canvas, SKColor color, float opacity, bool isStill)
    {
        const int steps = 14;
        const float sweep = 100f / steps;
        float head = isStill ? 0 : (float)(_wave * 165 % 360);
        for (int i = 0; i < steps; i++)
        {
            float fade = (i + 1f) / steps;
            Stroke(color, 0.95f * opacity * fade * fade, 0.02f);
            canvas.DrawArc(Circle(0.645f), head + i * sweep, sweep + 0.6f, false, _stroke);
            canvas.DrawArc(Circle(0.645f), head + 180 + i * sweep, sweep + 0.6f, false, _stroke);
        }
    }

    /// <summary>Working: a ring for each job, around everything else, with a bright part that travels.</summary>
    private void DrawJobs(SKCanvas canvas, float inner, float opacity, bool isStill)
    {
        for (int i = 0; i < MostJobs; i++)
        {
            float drawn = (float)_jobs[i];
            if (drawn == 0) continue;
            var place = Circle(inner + JobGap * (i + 1));
            float start = -90 + i * 90, turn = isStill ? 0 : (float)(_wave * (80 - i * 12) % 360);
            // Yellow disappears on a white window without something dark behind it.
            Stroke(SKColors.Black, 0.55f * opacity * drawn, 0.034f);
            canvas.DrawArc(place, start, 360 * drawn, false, _stroke);
            Stroke(Job, 0.72f * opacity * drawn, 0.017f);
            canvas.DrawArc(place, start, 360 * drawn, false, _stroke);
            Stroke(Job, opacity * drawn, 0.026f);
            canvas.DrawArc(place, start + turn, 70 * drawn, false, _stroke);
        }
    }

    /// <summary>Waiting for you: the outer ring stops, closes and slowly breathes.</summary>
    private void DrawHold(SKCanvas canvas, SKColor color, float opacity, bool isStill)
    {
        float breath = isStill ? 1 : 0.75f + 0.25f * (float)Math.Sin(_wave * Math.Tau * 0.5);
        Stroke(color, opacity * breath, 0.032f);
        canvas.DrawCircle(0, 0, 0.845f, _stroke);
        Stroke(color, 0.7f * opacity * breath, 0.012f);
        canvas.DrawCircle(0, 0, 0.645f, _stroke);
    }

    private void DrawCoils(SKCanvas canvas, SKColor color, float opacity, float spin, bool isStill, float arrived)
    {
        canvas.Save();
        Enter(canvas, arrived, spin * 0.9f, isStill);
        Stroke(color, 0.7f * opacity, 0.006f);
        canvas.DrawCircle(0, 0, 0.395f, _stroke);
        canvas.DrawCircle(0, 0, 0.285f, _stroke);
        Stroke(color, 0.8f * opacity, 0.062f);
        const float step = 360f / CoilCount;
        for (int i = 0; i < CoilCount; i++) canvas.DrawArc(Circle(0.34f), i * step + 5, step - 10, false, _stroke);
        canvas.Restore();
    }

    private void DrawCore(SKCanvas canvas, SKColor color, float opacity, float level)
    {
        float size = 0.2f + 0.07f * level;
        float brightness = 0.82f + 0.18f * (float)_energy;
        using var shader = SKShader.CreateRadialGradient(SKPoint.Empty, size * 1.5f,
            [SKColors.White.WithAlpha(Alpha(opacity * brightness)), Mix(color, SKColors.White, 0.45f).WithAlpha(Alpha(opacity * brightness)),
             color.WithAlpha(Alpha(0.35f * opacity)), color.WithAlpha(0)],
            [0, 0.38f, 0.66f, 1], SKShaderTileMode.Clamp);
        _fill.Shader = shader;
        canvas.DrawCircle(0, 0, size * 1.5f, _fill);
        _fill.Shader = null;
    }

    private void EnsureLayers(int size)
    {
        if (_layerSize == size) return;
        DisposeLayers();
        _shade = RenderShade(size);
        _ringGlow = RenderGlow(size, (canvas, paint) =>
        {
            foreach ((float radius, float width) in ((float, float)[])[(0.34f, 0.07f), (0.565f, 0.02f), (0.895f, 0.012f)])
            {
                paint.StrokeWidth = width;
                canvas.DrawCircle(0, 0, radius, paint);
            }
        });
        // This one is turned and enlarged every frame, which costs less from a small image.
        _segmentGlow = RenderGlow(Math.Max(8, size / GlowDivisor), (canvas, paint) => DrawSegments(canvas, paint, SKColors.White, 1));
        _layerSize = size;
    }

    /// <summary>A soft dark disc that keeps the rings readable over a white window.</summary>
    private static SKImage RenderShade(int pixels)
    {
        using var surface = SKSurface.Create(new SKImageInfo(pixels, pixels, SKColorType.Alpha8, SKAlphaType.Premul));
        var center = new SKPoint(pixels / 2f, pixels / 2f);
        using var shader = SKShader.CreateRadialGradient(center, pixels / 2f,
            [SKColors.Black.WithAlpha(Alpha(0.72f)), SKColors.Black.WithAlpha(Alpha(0.6f)), SKColors.Transparent],
            [0, 0.8f, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        surface.Canvas.DrawPaint(paint);
        return surface.Snapshot();
    }

    /// <summary>Renders blurred shapes as an alpha-only image, which takes its color when drawn.</summary>
    private static SKImage RenderGlow(int pixels, Action<SKCanvas, SKPaint> shapes)
    {
        using var surface = SKSurface.Create(new SKImageInfo(pixels, pixels, SKColorType.Alpha8, SKAlphaType.Premul));
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.028f);
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, MaskFilter = blur, Color = SKColors.White };
        surface.Canvas.Translate(pixels / 2f, pixels / 2f);
        surface.Canvas.Scale(pixels / 2f);
        shapes(surface.Canvas, paint);
        return surface.Snapshot();
    }

    private void DrawLayer(SKCanvas canvas, SKImage layer, SKRect place, SKColor color, float opacity)
    {
        _fill.Color = color.WithAlpha(Alpha(opacity));
        // Full-size layers line up with the pixels, so smoothing them would only cost time.
        var filter = place.Width == layer.Width ? SKFilterMode.Nearest : SKFilterMode.Linear;
        canvas.DrawImage(layer, place, new SKSamplingOptions(filter), _fill);
        _fill.Color = SKColors.White;
    }

    private void Stroke(SKColor color, float opacity, float width)
    {
        _stroke.Color = color.WithAlpha(Alpha(opacity));
        _stroke.StrokeWidth = width;
    }

    /// <summary>When a layer appears during the intro: inner layers first, eased to a stop.</summary>
    private static float Arrive(float assembled, int layer)
    {
        float t = Math.Clamp(assembled * 1.9f - layer * 0.225f, 0, 1);
        return 1 - MathF.Pow(1 - t, 3);
    }

    private static void Enter(SKCanvas canvas, float arrived, float degrees, bool isStill)
    {
        if (isStill) return;
        canvas.Scale(1 + 0.22f * (1 - arrived));
        canvas.RotateDegrees(degrees - 70 * (1 - arrived));
    }

    private static SKRect Circle(float radius) => new(-radius, -radius, radius, radius);

    private static byte Alpha(float opacity) => (byte)(Math.Clamp(opacity, 0, 1) * 255);

    private static SKColor Mix(SKColor from, SKColor to, float amount) => new(
        (byte)(from.Red + (to.Red - from.Red) * amount),
        (byte)(from.Green + (to.Green - from.Green) * amount),
        (byte)(from.Blue + (to.Blue - from.Blue) * amount));

    private void DisposeLayers()
    {
        _shade?.Dispose();
        _ringGlow?.Dispose();
        _segmentGlow?.Dispose();
    }

    public void Dispose()
    {
        DisposeLayers();
        _stroke.Dispose();
        _fill.Dispose();
    }
}
