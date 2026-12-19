using SkiaSharp;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// Draws a honeycomb that lights up: from the edge inwards for your voice, and from the middle
/// outwards for Claude's. Lights chase round inside while Claude thinks, and each job has five
/// cells around the outside.
/// </summary>
public sealed class HiveRenderer : StyleRenderer
{
    private const float CellSize = 0.112f;
    private const int JobRing = 4, EdgeRing = 3; // The rings are counted from the middle.
    private const int JobStep = 6, JobCells = 5; // With a gap between one job and the next.

    /// <param name="Place">The number in its ring, clockwise from the upper left corner.</param>
    private readonly record struct Cell(SKPoint At, int Ring, double Angle, int Place = 0);

    private static readonly Cell[] Cells = MakeCells();
    private static readonly SKPoint[] Corners =
        [.. Enumerable.Range(0, 6).Select(i => new SKPoint((float)Math.Sin(i * Math.Tau / 6), (float)Math.Cos(i * Math.Tau / 6)))];

    private readonly SKPoint[] _hexagon = new SKPoint[6];

    private static Cell[] MakeCells()
    {
        var cells = new List<Cell>();
        for (int q = -JobRing; q <= JobRing; q++)
            for (int r = -JobRing; r <= JobRing; r++)
            {
                int ring = Math.Max(Math.Abs(q + r), Math.Max(Math.Abs(q), Math.Abs(r)));
                if (ring > JobRing) continue;
                double x = CellSize * Math.Sqrt(3) * (q + r / 2.0), y = CellSize * 1.5 * r;
                cells.Add(new Cell(new SKPoint((float)x, (float)y), ring, Wrap(Math.Atan2(y, x) + Math.Tau / 3 + 0.01, Math.Tau)));
            }
        return [.. cells.GroupBy(cell => cell.Ring).OrderBy(ring => ring.Key)
            .SelectMany(ring => ring.OrderBy(cell => cell.Angle).Select((cell, place) => cell with { Place = place }))];
    }

    protected override void DrawStyle(SKCanvas canvas)
    {
        float jobs = 0;
        for (int i = 0; i < MostJobs; i++) jobs += Job(i);
        // The honeycomb makes room for the cells of the jobs around it.
        canvas.Scale(1.22f - 0.22f * Math.Min(1, jobs) * (1 - Waiting));
        foreach (ref readonly Cell cell in Cells.AsSpan())
        {
            float here = Arrived(cell.Ring);
            if (here < 0.01f) continue;
            float size = CellSize * 0.88f * (0.4f + 0.6f * here), opacity = Opacity * here;
            if (cell.Ring == JobRing) DrawJobCell(canvas, cell, size, opacity);
            else DrawCell(canvas, cell, size, opacity);
        }
    }

    private void DrawCell(SKCanvas canvas, in Cell cell, float size, float opacity)
    {
        float light = LightOf(cell);
        Fill(canvas, SKColors.Black, 0.74f * opacity * Look.Shade, Hexagon(cell, size * 1.08f));
        if (light > 0.2f) Fill(canvas, Color, 0.2f * light * opacity * Look.Glow, Hexagon(cell, size * 1.34f));
        ReadOnlySpan<SKPoint> shape = Hexagon(cell, size * (0.86f + 0.1f * light));
        Fill(canvas, Mix(Color, SKColors.White, 0.42f * light * light), (0.08f + 0.88f * light) * opacity, shape);
        Line(canvas, Color, (0.34f + 0.4f * light) * opacity, 0.009f, shape, isClosed: true);
    }

    private float LightOf(in Cell cell)
    {
        (int ring, double angle) = (cell.Ring, cell.Angle);
        double light = 0.1 + 0.07 * Math.Sin(Wave * 1.8 - ring * 1.2);
        // Claude's voice spreads from the middle outwards; yours comes in from the edge.
        double reach = Level * Look.BarLength * 3.9 + 0.8 * Level * Math.Sin(angle * 3 + Wave * 4.3) * Math.Sin(angle * 2 - Wave * 3.1);
        light += Warmth * Math.Clamp((reach - ring) / 2, 0, 1) + (1 - Warmth) * Math.Clamp((reach - (EdgeRing - ring)) / 2, 0, 1);
        // Thinking: a light chases round the second ring, and another the other way inside it.
        if (ring == 2) light += Math.Pow(1 - Wrap(Wave * 6.5 - cell.Place, 6) / 6, 2) * Thinking;
        if (ring == 1) light += 0.8 * Math.Pow(1 - Wrap(Wave * 3.2 + cell.Place, 6) / 6, 3) * Thinking;
        // Waiting for you: the edge closes around one cell, and both slowly breathe.
        double held = ring == EdgeRing ? 0.62 * Breath : ring == 0 ? Breath : 0.04;
        return (float)Math.Clamp(light * (1 - Waiting) + held * Waiting, 0, 1);
    }

    /// <summary>Working: five cells around the outside for each job, with a light that runs along them.</summary>
    private void DrawJobCell(SKCanvas canvas, in Cell cell, float size, float opacity)
    {
        (int job, int place) = Math.DivRem(cell.Place, JobStep);
        float drawn = Math.Clamp(Job(job) * JobCells - place, 0, 1) * (1 - Waiting);
        if (place == JobCells || drawn < 0.01f) return;
        float bright = (float)Math.Max(0, 1 - Wrap(Wave * (4.2 - job * 0.5) - place, JobCells) / 2.5);
        Fill(canvas, SKColors.Black, 0.7f * opacity, Hexagon(cell, size * drawn));
        Fill(canvas, Look.Tasks, 0.2f * bright * drawn * opacity * Look.Glow, Hexagon(cell, size * 1.3f));
        Fill(canvas, Look.Tasks, (0.34f + 0.66f * bright) * opacity, Hexagon(cell, size * drawn * 0.94f));
    }

    private ReadOnlySpan<SKPoint> Hexagon(in Cell cell, float size)
    {
        for (int i = 0; i < Corners.Length; i++) _hexagon[i] = new SKPoint(cell.At.X + size * Corners[i].X, cell.At.Y + size * Corners[i].Y);
        return _hexagon;
    }
}
