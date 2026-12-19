using SkiaSharp;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// Draws a turning sphere of lights. Your voice presses it in and Claude's pushes it out; two
/// bright edges sweep round while Claude thinks, and each job is a satellite.
/// </summary>
public sealed class GlobeRenderer() : StyleRenderer(0.74f, 0.62f)
{
    private const float Radius = 0.56f;
    private const double Band = Math.PI / 10; // From one line of latitude to the next.
    private const int LightCount = 240, Lines = 4; // Lines of latitude on each side of the equator.

    private static readonly double TiltSin = Math.Sin(0.42), TiltCos = Math.Cos(0.42);
    private static readonly (float Radius, double Roll)[] Orbits = [(0.74f, -0.35), (0.81f, 0.6), (0.88f, -1), (0.95f, 1.25)];

    // Spread evenly over the sphere, in a spiral from pole to pole.
    private static readonly (double Latitude, double Longitude, float Late)[] Lights =
    [.. Enumerable.Range(0, LightCount).Select(i => (Math.Asin(1 - 2 * (i + 0.5) / LightCount), i * 2.399963 % Math.Tau, (float)(i * 0.618034 % 1 * 3)))];

    private record struct Spot(SKPoint At, SKPoint Foot, bool IsPushedOut, float Sweep, float Near, float Opacity);

    private readonly Spot[] _spots = new Spot[LightCount];
    private readonly SKPoint[] _line = new SKPoint[49], _half = new SKPoint[31];

    protected override void DrawStyle(SKCanvas canvas)
    {
        Glow(canvas, Radius * 1.5f, (0, 0.1f + 0.3f * Energy), (0.55f, 0.12f), (0.66f, 0.2f), (1, 0));
        DrawOrbits(canvas, isFront: false);
        // The outline stays where it is, so a voice can be seen to press in or push out.
        Ring(canvas, Color, 0.4f * Opacity * Arrived(3), 0.008f, Radius);
        DrawLights(canvas);
        if (Waiting > 0.01f) DrawHold(canvas);
        DrawOrbits(canvas, isFront: true);
    }

    private void DrawLights(SKCanvas canvas)
    {
        for (int i = 0; i < LightCount; i++)
        {
            (double latitude, double longitude, float late) = Lights[i];
            double row = latitude + (Math.Round(latitude / Band) * Band - latitude) * Waiting, turned = longitude + Spin * 1.3;
            double shape = 0.55 + 0.45 * Math.Sin(longitude * 3 + Wave * 4.3) * Math.Sin(latitude * 6 - Wave * 3.1);
            double move = Level * shape * 0.36 * Look.BarLength * (2 * Warmth - 1);
            float here = Arrived(late);
            (SKPoint at, double depth) = OnGlobe(row, turned, Radius * (1 + move) * (1 + 0.6 * (1 - here)));
            bool isPushedOut = move > 0.03;
            // Thinking: two bright edges, half a turn apart, sweep round the globe.
            double sweep = Math.Pow(Wrap(turned - Wave * 2.6, Math.PI) / Math.PI, 5) * Thinking;
            _spots[i] = new Spot(at, isPushedOut ? OnGlobe(row, turned, Radius).At : default, isPushedOut,
                (float)sweep, (float)Math.Clamp(depth / (2 * Radius) + 0.5, 0, 1), here * Opacity);
        }
        Array.Sort(_spots, static (a, b) => a.Near.CompareTo(b.Near));

        foreach (ref readonly Spot spot in _spots.AsSpan())
        {
            float near = spot.Near, bright = spot.Opacity * (0.16f + 0.8f * near), size = 0.008f + 0.013f * near + 0.016f * spot.Sweep * near;
            if (spot.IsPushedOut) Line(canvas, Color, 0.5f * bright, 0.009f, spot.Foot, spot.At);
            Dot(canvas, Color, 0.16f * bright * Look.Glow * (1 + spot.Sweep), spot.At, size * 2.6f);
            Dot(canvas, Mix(Color, SKColors.White, 0.3f * near * near + 0.6f * spot.Sweep), bright + 0.3f * spot.Sweep * spot.Opacity, spot.At, size);
        }
    }

    /// <summary>Waiting for you: the lights line up, the outline closes and slowly breathes.</summary>
    private void DrawHold(SKCanvas canvas)
    {
        float held = Opacity * Waiting * Breath;
        for (int k = -Lines; k <= Lines; k++)
        {
            int count = 0;
            for (int i = 0; i < _line.Length; i++)
            {
                (SKPoint at, double depth) = OnGlobe(k * Band, i * Math.Tau / (_line.Length - 1) - Math.PI, Radius);
                if (depth > 0) _line[count++] = at;
            }
            Line(canvas, Color, 0.5f * held, 0.01f, _line.AsSpan(0, count));
        }
        Ring(canvas, Color, 0.25f * held * Look.Glow, 0.08f, Radius);
        Ring(canvas, Color, held, 0.034f, Radius);
    }

    /// <summary>Working: a satellite for each job. Half of its way is behind the globe, half in front.</summary>
    private void DrawOrbits(SKCanvas canvas, bool isFront)
    {
        for (int i = 0; i < MostJobs; i++)
        {
            float drawn = Job(i), opacity = Opacity * drawn * (1 - Waiting);
            if (opacity < 0.01f) continue;
            (float radius, double roll) = Orbits[i];
            (double rollSin, double rollCos) = Math.SinCos(roll);
            SKPoint At(double angle)
            {
                double x = radius * Math.Cos(angle), y = radius * Math.Sin(angle) * 0.4;
                return new SKPoint((float)(x * rollCos - y * rollSin), (float)(x * rollSin + y * rollCos));
            }

            for (int k = 0; k < _half.Length; k++) _half[k] = At((isFront ? 0 : Math.PI) + k * Math.PI * drawn / (_half.Length - 1));
            // Yellow disappears on a white window without something dark behind it.
            if (isFront) Line(canvas, SKColors.Black, 0.45f * opacity, 0.036f, _half);
            Line(canvas, Look.Tasks, (isFront ? 0.6f : 0.24f) * opacity, 0.014f, _half);

            const int tail = 16;
            double head = Wave * (1.4 - i * 0.2) + i * 1.7;
            for (int k = 0; k < tail; k++)
            {
                double angle = head - k * 1.2 / tail;
                if (Math.Sin(angle) >= 0 != isFront) continue;
                float fade = 1 - k / (float)tail;
                Dot(canvas, Look.Tasks, (isFront ? 1 : 0.4f) * opacity * fade * fade, At(angle), 0.014f + 0.024f * fade * (isFront ? 1 : 0.7f));
            }
        }
    }

    /// <summary>A place on the sphere, tipped towards you, and how near to you it is.</summary>
    private static (SKPoint At, double Depth) OnGlobe(double latitude, double longitude, double radius)
    {
        double around = Math.Cos(latitude) * radius, depth = around * Math.Cos(longitude), y = -Math.Sin(latitude) * radius;
        return (new SKPoint((float)(around * Math.Sin(longitude)), (float)(y * TiltCos - depth * TiltSin)), y * TiltSin + depth * TiltCos);
    }
}
