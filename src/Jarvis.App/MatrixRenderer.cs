using SkiaSharp;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// Draws a round window on falling glyphs. Your voice rises in it from the bottom and Claude's
/// pours down from the top; a bright line scans it while Claude thinks, and each job is a
/// stream of its own.
/// </summary>
public sealed class MatrixRenderer : StyleRenderer
{
    private const float Radius = 0.64f;
    private const int Columns = 17, Rows = 17, GlyphCount = 24;
    private const int Trail = 12, JobTrail = 6; // How many glyphs light up behind the first.
    private const float Spacing = 2 * Radius / Rows, Square = Spacing * 0.17f;
    private const int GlyphWide = 3, GlyphTall = 5; // In squares.

    private static readonly int[] JobColumns = [3, 13, 6, 10];

    private readonly record struct Stream(double Speed, double Phase, int Gap, float Late);

    /// <param name="Glyph">Which glyph it starts as.</param>
    /// <param name="Rate">How fast it changes into others.</param>
    /// <param name="Edge">0 to 1: fades near the rim of the window.</param>
    private readonly record struct Cell(SKPoint At, double Glyph, double Rate, float Edge);

    private static readonly Stream[] Streams =
        [.. Enumerable.Range(0, Columns).Select(c => new Stream(0.7 + Chance(c, 1) * 0.8, Chance(c, 2) * 40, 1 + (int)(Chance(c, 3) * 6), (float)Chance(c, 4) * 3))];
    private static readonly Cell[,] Cells = MakeCells();

    private readonly SKPath[] _glyphs = [.. Enumerable.Range(0, GlyphCount).Select(MakeGlyph)];
    private double _decoded; // How far thinking has changed the glyphs.

    public MatrixRenderer() : base(0.8f, 0.68f) { }

    /// <summary>A number from 0 to 1 that looks random, but is the same each time.</summary>
    private static double Chance(int a, int b)
    {
        double value = Math.Sin(a * 127.1 + b * 311.7) * 43758.5453;
        return value - Math.Floor(value);
    }

    private static Cell[,] MakeCells()
    {
        var cells = new Cell[Columns, Rows];
        for (int c = 0; c < Columns; c++)
            for (int r = 0; r < Rows; r++)
            {
                var at = new SKPoint(-Radius + (c + 0.5f) * Spacing, -Radius + (r + 0.5f) * Spacing);
                cells[c, r] = new Cell(at, Chance(c, r) * GlyphCount, 0.4 + Chance(r, c), Math.Clamp((Radius - at.Length) / (Spacing * 1.1f), 0, 1));
            }
        return cells;
    }

    /// <summary>Some of 3 by 5 squares; two of them always, so that none is empty.</summary>
    private static SKPath MakeGlyph(int glyph)
    {
        using var squares = new SKPathBuilder();
        for (int i = 0; i < GlyphWide * GlyphTall; i++)
        {
            if (i is not (1 or 13) && Chance(glyph + 3, i + 7) >= 0.5) continue;
            squares.AddRect(SKRect.Create((i % GlyphWide - GlyphWide / 2f) * Square, (i / GlyphWide - GlyphTall / 2f) * Square, Square * 0.86f, Square * 0.86f));
        }
        return squares.Detach();
    }

    protected override void DrawStyle(SKCanvas canvas)
    {
        Glow(canvas, Radius * 1.35f, (0, 0.05f + 0.22f * Energy), (0.7f, 0.1f), (1, 0));
        _decoded += Step * 7 * Thinking;
        for (int c = 0; c < Columns; c++) DrawColumn(canvas, c);
        if (Waiting > 0.01f) DrawPrompt(canvas);

        Ring(canvas, Color, 0.35f * Opacity * Arrived(3), 0.008f, Radius);
        if (Waiting <= 0.01f) return;
        float held = Opacity * Waiting * Breath;
        Ring(canvas, Color, 0.25f * held * Look.Glow, 0.08f, Radius);
        Ring(canvas, Color, held, 0.03f, Radius);
    }

    private void DrawColumn(SKCanvas canvas, int column)
    {
        Stream stream = Streams[column];
        double head = Wrap(stream.Phase + Spin * 12 * stream.Speed, Rows + Trail + stream.Gap) - 1;
        double flicker = Spin * 9 + _decoded;
        // The latest sound is in the middle, and moves towards the sides. Yours rises, Claude's pours down.
        double ago = Math.Abs(column - Columns / 2) * 2.4;
        float tall = Rows * 0.92f * Look.BarLength * (1 - Waiting), youTall = Heard(You, ago) * tall, claudeTall = Heard(Claude, ago) * tall;
        SKColor youColor = Mix(Look.You, Look.Waiting, Waiting), claudeColor = Mix(Look.Claude, Look.Waiting, Waiting);
        int job = Array.IndexOf(JobColumns, column);
        float jobDrawn = job < 0 ? 0 : Job(job) * (1 - Waiting);
        double jobHead = Wrap(Wave * (10 - job * 1.5) + job * 7, Rows + JobTrail + 2) - 1;
        // Thinking: a bright line scans down, and the glyphs change faster.
        double scanned = -Radius + Wrap(Wave * 0.45, 1) * 2 * Radius;

        int arrived = (int)Math.Min(Rows - 1, Arrived(stream.Late) * Rows);
        for (int r = 0; r <= arrived; r++)
        {
            ref readonly Cell cell = ref Cells[column, r];
            if (cell.Edge <= 0) continue;
            double behind = head - r, jobBehind = jobHead - r;
            bool isHead = behind is >= 0 and < 1;
            float rain = behind is >= 0 and < Trail ? (float)Math.Pow(1 - behind / Trail, 1.6) : 0;
            float scan = Thinking > 0.01f ? (float)Math.Exp(-Math.Pow((cell.At.Y - scanned) / 0.06, 2)) * Thinking : 0;
            float you = Math.Clamp(youTall - (Rows - 1 - r), 0, 1), claude = Math.Clamp(claudeTall - r, 0, 1);
            float task = jobDrawn > 0 && jobBehind is >= 0 and < JobTrail ? (float)Math.Pow(1 - jobBehind / JobTrail, 1.3) * jobDrawn : 0;

            float opacity = 0.09f + rain * (0.42f + 0.35f * Energy + 0.3f * Thinking) + 0.5f * scan;
            SKColor color = Mix(Color, SKColors.White, Math.Min(1, isHead ? 0.75f : 0.15f * rain + 0.6f * scan));
            if (you > 0.02f) (opacity, color) = (Math.Max(opacity, 0.35f + 0.6f * you), Mix(color, Mix(youColor, SKColors.White, 0.25f * you), you));
            if (claude > 0.02f) (opacity, color) = (Math.Max(opacity, 0.35f + 0.6f * claude), Mix(color, Mix(claudeColor, SKColors.White, 0.25f * claude), claude));
            if (task > 0.02f) (opacity, color) = (Math.Max(opacity, 0.3f + 0.7f * task), Mix(color, Mix(Look.Tasks, SKColors.White, task > 0.85f ? 0.6f : 0), task));
            opacity *= Opacity * cell.Edge * (1 - 0.4f * Waiting);
            if (opacity < 0.01f) continue;

            if (isHead) Dot(canvas, color, 0.16f * opacity * Look.Glow, cell.At, Spacing * 0.75f);
            canvas.Save();
            canvas.Translate(cell.At);
            Fill(canvas, color, opacity, _glyphs[(int)((cell.Glyph + flicker * cell.Rate) % GlyphCount)]);
            canvas.Restore();
        }
    }

    /// <summary>Waiting for you: the rain stops, and a prompt waits with a blinking cursor.</summary>
    private void DrawPrompt(SKCanvas canvas)
    {
        float held = Waiting * Opacity, blink = (float)Math.Clamp(Math.Sin(Wave * 4) * 4 + 0.5, 0, 1);
        Fill(canvas, SKColors.Black, 0.8f * held, Box(-Radius, -Spacing * 0.7f, Radius, Spacing * 0.7f));
        Line(canvas, Color, held, 0.012f, [new(-0.12f, -0.03f), new(-0.08f, 0), new(-0.12f, 0.03f)]);
        Fill(canvas, Mix(Color, SKColors.White, 0.2f), held * (0.25f + 0.75f * blink), Box(-0.045f, -0.038f, 0, 0.038f));

        static SKPoint[] Box(float left, float top, float right, float bottom) => [new(left, top), new(right, top), new(right, bottom), new(left, bottom)];
    }

    public override void Dispose()
    {
        foreach (SKPath glyph in _glyphs) glyph.Dispose();
        base.Dispose();
    }
}
