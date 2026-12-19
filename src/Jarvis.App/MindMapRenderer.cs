using SkiaSharp;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// Draws ideas that branch from one center. Your voice travels in from the leaves and Claude's
/// out to them; while Claude thinks the ideas link up, and each job is a branch of its own.
/// </summary>
public sealed class MindMapRenderer() : StyleRenderer(0.76f, 0.64f)
{
    private const float Core = 0.075f, Stem = Core + 0.01f; // The center, and where branches leave it.
    private const float TwigsFrom = 0.7f; // How far out a voice is, 0 to 1, where a branch splits.
    private const double Outermost = 38; // Moments a voice takes from one end to the other.
    private const int Ideas = 6;

    /// <param name="Lean">How far it is from its even place around the center, in radians.</param>
    /// <param name="TwigLengths">Of the twig on either side of its end.</param>
    private readonly record struct Idea(double Lean, float Length, float Bend, (float Left, float Right) TwigLengths);

    private static readonly Idea[] Plan =
    [
        new(0.12, 0.44f, 0.12f, (0.15f, 0.17f)), new(-0.14, 0.36f, -0.1f, (0.18f, 0.15f)), new(0.08, 0.42f, 0.08f, (0.15f, 0.13f)),
        new(-0.1, 0.35f, -0.14f, (0.18f, 0.17f)), new(0.14, 0.4f, 0.1f, (0.15f, 0.15f)), new(-0.05, 0.38f, -0.08f, (0.18f, 0.13f)),
    ];
    private static readonly (int, int)[] JobBetween = [(0, 1), (2, 3), (4, 5), (1, 2)]; // Which two ideas each job grows between.

    private sealed class Branch
    {
        public readonly SKPoint[] Line = new SKPoint[15], Left = new SKPoint[7], Right = new SKPoint[7];
        public double Angle;
        public float Grown, LeftGrown, RightGrown;
    }

    private readonly Branch[] _branches = [.. Enumerable.Range(0, Ideas).Select(_ => new Branch())];
    private readonly SKPoint[] _link = new SKPoint[17];

    protected override void DrawStyle(SKCanvas canvas)
    {
        Glow(canvas, 0.8f, (0, 0.1f + 0.3f * Energy), (0.5f, 0.08f), (1, 0));
        for (int i = 0; i < Ideas; i++) Grow(_branches[i], Plan[i], i);
        DrawJobs(canvas);
        if (Thinking > 0.01f) DrawLinks(canvas);

        foreach (Branch branch in _branches)
        {
            if (branch.Grown < 0.01f) continue;
            DrawBranch(canvas, branch.Line, 0, TwigsFrom, 0.013f, 0.55f);
            if (branch.LeftGrown > 0.01f) DrawBranch(canvas, branch.Left, TwigsFrom, 1, 0.008f, 0.45f);
            if (branch.RightGrown > 0.01f) DrawBranch(canvas, branch.Right, TwigsFrom, 1, 0.008f, 0.45f);
        }
        float atLeaves = LoudAt(1), atSplit = LoudAt(TwigsFrom);
        for (int i = 0; i < Ideas; i++)
        {
            // Thinking: the ideas light up in turn.
            Branch branch = _branches[i];
            float flash = (float)Math.Pow(1 - Wrap(Wave * 0.7 - i / (double)Ideas, 1), 6) * Thinking;
            SKColor color = Mix(Color, SKColors.White, 0.6f * flash);
            if (branch.LeftGrown >= 0.3f) DrawNode(canvas, branch.Left[^1], 0.017f, color, 0.3f + atLeaves + flash);
            if (branch.RightGrown >= 0.3f) DrawNode(canvas, branch.Right[^1], 0.017f, color, 0.3f + atLeaves + flash);
            if (branch.Grown > 0.3f) DrawNode(canvas, branch.Line[^1], 0.034f * (1 + 0.4f * atSplit), color, 0.35f + atSplit + flash);
        }

        DrawNode(canvas, default, Core * (1 + 0.3f * Level) * Shown, Color, 0.4f + Level);
        // Waiting for you: the ideas settle into an even star, and the center breathes.
        if (Waiting <= 0.01f) return;
        float held = Opacity * Waiting * Breath;
        Ring(canvas, Color, 0.25f * held * Look.Glow, 0.08f, Core * 1.7f);
        Ring(canvas, Color, held, 0.028f, Core * 1.7f);
    }

    /// <summary>How loud it was when the sound that is now this far out was heard. Yours comes in, Claude's goes out.</summary>
    private float LoudAt(float outward) => (Heard(You, (1 - outward) * Outermost) + Heard(Claude, outward * Outermost)) * (1 - Waiting);

    private void Grow(Branch branch, in Idea idea, int index)
    {
        float loose = 1 - Waiting;
        branch.Angle = index * Math.Tau / Ideas + idea.Lean * loose + Spin * 0.35 + 0.05 * Math.Sin(Wave * 0.9 + index * 2.1) * loose;
        float stretch = 0.5f + 0.5f * (float)Math.Sin(Wave * 2.7 + index * 1.9);
        float length = (idea.Length + (0.4f - idea.Length) * Waiting) * (1 + 0.2f * Level * stretch * Look.BarLength * loose);
        branch.Grown = Arrived(0.5f + index * 0.35f);

        SKPoint way = Around(branch.Angle, 1);
        float bend = idea.Bend * loose;
        SKPoint from = Times(way, Stem), to = Times(way, length);
        var middle = new SKPoint((way.X * 0.5f - way.Y * bend) * length, (way.Y * 0.5f + way.X * bend) * length);
        int last = branch.Line.Length - 1;
        for (int i = 0; i <= last; i++) branch.Line[i] = Curve(from, middle, to, branch.Grown * i / last);

        SKPoint end = branch.Line[last], heading = end - Curve(from, middle, to, Math.Max(0, branch.Grown - 0.05f));
        double outward = Math.Atan2(heading.Y, heading.X), spread = 1 - 0.15 * Waiting;
        bool hasTwigs = branch.Grown > 0.99f;
        branch.LeftGrown = hasTwigs ? Arrived(2.4f + index * 0.1f) : 0;
        branch.RightGrown = hasTwigs ? Arrived(2.8f + index * 0.1f) : 0;
        GrowTwig(branch.Left, end, outward - 0.6 * spread, idea.TwigLengths.Left * (1 - 0.45f * Waiting) * branch.LeftGrown);
        GrowTwig(branch.Right, end, outward + 0.58 * spread, idea.TwigLengths.Right * (1 - 0.45f * Waiting) * branch.RightGrown);
    }

    private static void GrowTwig(SKPoint[] twig, SKPoint from, double angle, float length)
    {
        SKPoint way = Around(angle, length);
        for (int i = 0; i < twig.Length; i++) twig[i] = from + Times(way, i / (twig.Length - 1f));
    }

    /// <summary>A line that lights up and swells where a voice passes.</summary>
    private void DrawBranch(SKCanvas canvas, SKPoint[] line, float from, float to, float width, float opacity)
    {
        Line(canvas, Color, opacity * Opacity, width, line);
        LineEnds = SKStrokeCap.Butt;
        for (int i = 1; i < line.Length; i++)
        {
            float loud = LoudAt(from + (to - from) * (i - 0.5f) / (line.Length - 1));
            if (loud < 0.03f) continue;
            Line(canvas, Color, 0.14f * loud * Opacity * Look.Glow, width * 4, line[i - 1], line[i]);
            Line(canvas, Mix(Color, SKColors.White, Math.Min(1, 0.4f * loud)), 0.85f * loud * Opacity, width + 0.018f * loud * Look.BarLength, line[i - 1], line[i]);
        }
        LineEnds = SKStrokeCap.Round;
    }

    private void DrawNode(SKCanvas canvas, SKPoint at, float radius, SKColor color, float bright)
    {
        bright = Math.Clamp(bright, 0, 1);
        Dot(canvas, color, 0.16f * bright * Opacity * Look.Glow, at, radius * 2.4f);
        Dot(canvas, SKColors.Black, 0.75f * Opacity, at, radius);
        Ring(canvas, color, (0.5f + 0.5f * bright) * Opacity, 0.008f, radius, at);
        Dot(canvas, Mix(color, SKColors.White, 0.3f * bright), (0.3f + 0.6f * bright) * Opacity, at, radius * 0.5f);
    }

    /// <summary>Working: a branch grows between two ideas for each job, and the work marches out along it.</summary>
    private void DrawJobs(SKCanvas canvas)
    {
        const float dash = 0.03f, step = 0.052f;
        for (int i = 0; i < MostJobs; i++)
        {
            float drawn = Job(i), opacity = Opacity * drawn * (1 - Waiting), end = 0.6f * drawn;
            if (opacity < 0.01f) continue;
            (int one, int other) = JobBetween[i];
            SKPoint way = Around((_branches[one].Angle + _branches[other].Angle) / 2, 1), at = Times(way, end);
            for (float from = Stem - step + (float)Wrap(Wave * 0.12, step); from < end; from += step)
            {
                float until = Math.Min(end, from + dash);
                if (until > Stem) Line(canvas, Look.Tasks, 0.7f * opacity, 0.01f, Times(way, Math.Max(Stem, from)), Times(way, until));
            }
            DrawNode(canvas, at, 0.026f * drawn, Look.Tasks, 0.6f);
            Dot(canvas, Look.Tasks, opacity, at + Around(Wave * 3 + i * 1.6, 0.044), 0.01f);
        }
    }

    /// <summary>Thinking: ideas next to each other link up, and sparks run across.</summary>
    private void DrawLinks(SKCanvas canvas)
    {
        int last = _link.Length - 1;
        for (int i = 0; i < Ideas; i++)
        {
            SKPoint from = _branches[i].Right[^1], to = _branches[(i + 1) % Ideas].Left[^1], middle = Times(from + to, 0.62f);
            for (int k = 0; k <= last; k++) _link[k] = Curve(from, middle, to, Thinking * k / last);
            Line(canvas, Color, 0.35f * Thinking * Opacity, 0.006f, _link);
            Dot(canvas, Mix(Color, SKColors.White, 0.6f), Thinking * Opacity, _link[(int)(Wrap(Wave * 0.5 + i * 0.37, 1) * last)], 0.014f);
        }
    }

    private static SKPoint Times(SKPoint point, float times) => new(point.X * times, point.Y * times);

    /// <summary>A place along a curve that is pulled towards its middle point.</summary>
    private static SKPoint Curve(SKPoint from, SKPoint middle, SKPoint to, float along)
    {
        float left = 1 - along;
        return Times(from, left * left) + Times(middle, 2 * left * along) + Times(to, along * along);
    }
}
