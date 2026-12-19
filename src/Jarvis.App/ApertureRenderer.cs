using SkiaSharp;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// Draws the iris of a lens. It opens wide for your voice, and lights up inside for Claude's;
/// light sweeps the scale around it while Claude thinks, and each job is an arc outside.
/// </summary>
public sealed class ApertureRenderer() : StyleRenderer(0.8f, 0.66f)
{
    private const float Housing = 0.56f, Scale = 0.66f, JobsFrom = 0.72f, JobGap = 0.05f;
    private const int Blades = 8, Ticks = 48, Ripples = 3;

    private readonly SKPoint[] _corners = new SKPoint[Blades]; // Of the opening.
    private readonly SKPoint[] _blade = new SKPoint[12];

    protected override void DrawStyle(SKCanvas canvas)
    {
        Glow(canvas, 0.85f, (0, 0.08f + 0.25f * Energy), (0.6f, 0.1f), (1, 0));

        // Your voice opens the iris; Claude's narrows it a little. Waiting closes it to a pinhole.
        float you = Level * (1 - Warmth), claude = Level * Warmth;
        float resting = (0.2f + 0.17f * you * Look.BarLength - 0.04f * claude) * (1 - Waiting);
        float wide = Math.Max(0.014f, (resting + 0.075f * Waiting) * Arrived(1.6f));
        double turn = Spin * 1.2 + wide * 2.2;
        for (int i = 0; i < Blades; i++) _corners[i] = Around(turn + i * Math.Tau / Blades, wide);

        DrawOpening(canvas, wide, claude);
        for (int i = 0; i < Blades; i++) DrawBlade(canvas, i, turn);
        Ring(canvas, Mix(Color, SKColors.Black, 0.55f), 0.9f * Opacity * Shown, 0.03f, Housing + 0.012f);
        Ring(canvas, Color, 0.55f * Opacity * Arrived(3), 0.007f, Housing + 0.03f);
        DrawScale(canvas);

        // Waiting for you: the housing glows and slowly breathes.
        float held = Opacity * Waiting * Breath;
        Ring(canvas, Color, 0.25f * held * Look.Glow, 0.08f, Housing + 0.02f);
        Ring(canvas, Color, held, 0.026f, Housing + 0.02f);
        DrawJobs(canvas);
    }

    /// <summary>The light inside the opening. What falls outside it goes behind the blades.</summary>
    private void DrawOpening(SKCanvas canvas, float wide, float claude)
    {
        float lit = Opacity * (0.55f + 0.45f * (1 - Waiting + Waiting * Breath));
        FillFading(canvas, Mix(Color, SKColors.White, 0.5f + 0.3f * claude), wide * 1.1f, lit, _corners, (0, 1), (0.25f, 0.9f), (0.7f, 0.35f), (1, 0.12f));
        for (int i = 0; i < Ripples; i++)
        {
            float along = (float)Wrap(Wave * 0.6 + i / (double)Ripples, 1);
            Ring(canvas, SKColors.White, (1 - along) * claude * 0.8f * Opacity, 0.008f, along * wide);
        }
        Dot(canvas, SKColors.White, 0.45f * Opacity, new SKPoint(-wide * 0.35f, -wide * 0.35f), wide * 0.12f);
    }

    /// <summary>A blade reaches from one side of the opening out to the housing.</summary>
    private void DrawBlade(SKCanvas canvas, int index, double turn)
    {
        SKPoint corner = _corners[index], next = _corners[(index + 1) % Blades], previous = _corners[(index + Blades - 1) % Blades];
        SKPoint far = ToHousing(next, next - corner), near = ToHousing(corner, corner - previous);
        double from = Math.Atan2(far.Y, far.X), sweep = Wrap(Math.Atan2(near.Y, near.X) - from + Math.PI, Math.Tau) - Math.PI;
        (_blade[0], _blade[1]) = (corner, far);
        const int steps = 10;
        for (int i = 1; i <= steps; i++) _blade[i + 1] = Around(from + sweep * i / steps, Housing);

        // Each blade catches the light differently.
        float facing = 0.5f + 0.5f * (float)Math.Cos(turn + index * Math.Tau / Blades - 2.3);
        SKColor metal = Mix(Mix(SKColors.Black, Color, 0.1f + 0.16f * facing), SKColors.White, 0.05f * facing);
        Fill(canvas, metal, 0.95f * Opacity * Shown, _blade);
        Line(canvas, Color, (0.3f + 0.3f * facing) * Opacity * Shown, 0.006f, corner, far);
    }

    /// <summary>Where a line from a point, going a certain way, meets the housing.</summary>
    private static SKPoint ToHousing(SKPoint from, SKPoint way)
    {
        float length = way.Length is > 0 and var long_ ? long_ : 1;
        (float x, float y) = (way.X / length, way.Y / length);
        float along = from.X * x + from.Y * y, rest = from.LengthSquared - Housing * Housing;
        float distance = -along + MathF.Sqrt(Math.Max(0, along * along - rest));
        return new SKPoint(from.X + x * distance, from.Y + y * distance);
    }

    /// <summary>The scale around the housing. Thinking: two lights, half a turn apart, sweep round it.</summary>
    private void DrawScale(SKCanvas canvas)
    {
        for (int i = 0; i < Ticks; i++)
        {
            double angle = i * Math.Tau / Ticks - Spin * 0.8;
            bool isLong = i % 4 == 0;
            float sweep = (float)Math.Pow(1 - Wrap(angle - Wave * 2.2, Math.PI) / Math.PI, 6) * Thinking;
            Line(canvas, Mix(Color, SKColors.White, 0.6f * sweep),
                ((isLong ? 0.5f : 0.3f) + 0.6f * sweep) * Opacity * Arrived(2 + i * 1.5f / Ticks) * (1 - 0.5f * Waiting),
                0.008f + 0.006f * sweep, Around(angle, Scale - (isLong ? 0.035 : 0.018)), Around(angle, Scale));
        }
    }

    /// <summary>Working: an arc travels round outside the scale for each job.</summary>
    private void DrawJobs(SKCanvas canvas)
    {
        for (int i = 0; i < MostJobs; i++)
        {
            float drawn = Job(i), opacity = Opacity * drawn * (1 - Waiting), radius = JobsFrom + i * JobGap;
            if (opacity < 0.01f) continue;
            double head = Wave * (0.9 - i * 0.15) + i * 1.6, length = -0.7 * drawn;
            Arc(canvas, Look.Tasks, 0.25f * opacity * Look.Glow, 0.05f, radius, head, length);
            Arc(canvas, Look.Tasks, 0.8f * opacity, 0.014f, radius, head, length);
            Dot(canvas, Mix(Look.Tasks, SKColors.White, 0.4f), opacity, Around(head, radius), 0.016f);
        }
    }
}
