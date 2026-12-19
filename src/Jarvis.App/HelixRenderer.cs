using SkiaSharp;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// Draws two strands wound together: yours, which swells as your voice climbs it, and Claude's,
/// where the voice comes down. Light runs along the rungs while Claude thinks, and each job is
/// a line beside them.
/// </summary>
public sealed class HelixRenderer() : StyleRenderer(0.76f, 0.64f)
{
    private const float Tall = 0.86f, Wide = 0.36f; // Half the height, and half the width.
    private const int Pieces = 60, Rungs = 19;
    private const double MomentsShown = 36; // From one end of a strand to the other.

    private static readonly (float X, float Half)[] Tracks = [(-0.76f, 0.5f), (0.76f, 0.5f), (-0.89f, 0.34f), (0.89f, 0.34f)];
    private static readonly SKPoint[] Frame = [new(-Wide, -Tall), new(Wide, -Tall), new(Wide, Tall), new(-Wide, Tall)];

    /// <summary>A place on a strand: which way its width lies, how near it is, and how loud it was when it was made.</summary>
    private record struct Place(SKPoint At, float Near, float Loud, SKPoint Side = default, float Width = 0);

    private readonly Place[] _you = new Place[Pieces + 1], _claude = new Place[Pieces + 1];
    private readonly SKPoint[] _outline = new SKPoint[2 * (Pieces + 1)];

    protected override void DrawStyle(SKCanvas canvas)
    {
        float reach = Arrived(2);
        SKColor you = Mix(Look.You, Look.Waiting, Waiting), claude = Mix(Look.Claude, Look.Waiting, Waiting);
        Trace(_you, isClaude: false, reach);
        Trace(_claude, isClaude: true, reach);

        DrawStrand(canvas, _you, you, isFront: false);
        DrawStrand(canvas, _claude, claude, isFront: false);
        DrawRungs(canvas, reach, you, claude);
        DrawStrand(canvas, _you, you, isFront: true);
        DrawStrand(canvas, _claude, claude, isFront: true);

        if (Waiting > 0.01f)
        {
            Line(canvas, Look.Waiting, 0.22f * Opacity * Waiting * Breath * Look.Glow, 0.09f, Frame, isClosed: true);
            Line(canvas, Look.Waiting, Opacity * Waiting * Breath, 0.034f, Frame, isClosed: true);
        }
        DrawJobs(canvas);
    }

    /// <summary>Waiting for you: the strands untwist into two straight rails.</summary>
    private Place PlaceAt(bool isClaude, float y, float reach)
    {
        // Yours climbs, Claude's comes down.
        double ago = (isClaude ? y + Tall : Tall - y) / (2 * Tall) * MomentsShown;
        float loud = Heard(isClaude ? Claude : You, ago) * (1 - Waiting);
        (double sin, double cos) = Math.SinCos(y * 4.6 + Spin * 3 + (isClaude ? Math.PI : 0) - 2 * (1 - reach));
        float wide = Math.Min(0.66f, Wide * (1 + 0.75f * loud * Look.BarLength));
        float x = wide * ((float)sin * (1 - Waiting) + (isClaude ? 1 : -1) * Waiting);
        return new Place(new SKPoint(x, y), 0.5f + 0.5f * (float)cos * (1 - Waiting) + 0.4f * Waiting, loud);
    }

    private void Trace(Place[] strand, bool isClaude, float reach)
    {
        for (int i = 0; i <= Pieces; i++) strand[i] = PlaceAt(isClaude, Tall * reach * (2f * i / Pieces - 1), reach);
        for (int i = 0; i <= Pieces; i++)
        {
            SKPoint way = strand[Math.Min(Pieces, i + 1)].At - strand[Math.Max(0, i - 1)].At;
            float length = way.Length is > 0 and var long_ ? long_ : 1;
            strand[i].Side = new SKPoint(-way.Y / length, way.X / length);
            strand[i].Width = (0.01f + 0.0225f * strand[i].Loud * Look.BarLength) * (0.6f + 0.5f * strand[i].Near);
        }
    }

    /// <summary>The parts of a strand that are in front, or those behind.</summary>
    private void DrawStrand(SKCanvas canvas, Place[] strand, SKColor color, bool isFront)
    {
        int from = 0;
        for (int i = 1; i <= Pieces; i++)
        {
            if (i < Pieces && IsFront(strand[i]) == IsFront(strand[from])) continue;
            if (IsFront(strand[from]) == isFront) DrawRibbon(canvas, strand.AsSpan(from, i - from + 1), color, isFront);
            from = i;
        }

        static bool IsFront(in Place place) => place.Near >= 0.5f;
    }

    private void DrawRibbon(SKCanvas canvas, ReadOnlySpan<Place> places, SKColor color, bool isFront)
    {
        float steady = Opacity * (1 - Waiting + Waiting * Breath), near = 0;
        foreach (ref readonly Place place in places) near += place.Near / places.Length;
        FillRibbon(canvas, places, 4.6f, color, (isFront ? 0.07f : 0.03f) * steady * Look.Glow);
        FillRibbon(canvas, places, 2.9f, color, (isFront ? 0.14f : 0.05f) * steady * Look.Glow);
        // One piece underneath hides the joints between the pieces, which differ in brightness.
        FillRibbon(canvas, places, 1, Mix(color, SKColors.White, 0.2f * near), steady * (0.2f + 0.7f * near));
        for (int i = 0; i < places.Length - 1; i++)
        {
            ref readonly Place place = ref places[i];
            FillRibbon(canvas, places.Slice(i, 2), 1, Mix(color, SKColors.White, 0.35f * place.Near * (0.3f + place.Loud)), steady * (0.28f + 0.7f * place.Near));
        }
    }

    private void FillRibbon(SKCanvas canvas, ReadOnlySpan<Place> places, float times, SKColor color, float opacity)
    {
        int count = places.Length;
        for (int i = 0; i < count; i++)
        {
            ref readonly Place place = ref places[i];
            var side = new SKPoint(place.Side.X * place.Width * times, place.Side.Y * place.Width * times);
            (_outline[i], _outline[2 * count - 1 - i]) = (place.At + side, place.At - side);
        }
        Fill(canvas, color, opacity, _outline.AsSpan(0, 2 * count));
    }

    /// <summary>Each half of a rung belongs to the strand it starts from. Thinking: two bright parts run along them.</summary>
    private void DrawRungs(SKCanvas canvas, float reach, SKColor you, SKColor claude)
    {
        float arrived = Arrived(3);
        for (int i = 0; i < Rungs; i++)
        {
            float along = (i + 0.5f) / Rungs, y = Tall * (2 * along - 1);
            if (Math.Abs(y) > Tall * reach) continue;
            float run = (float)Math.Pow(1 - Wrap(Wave * 0.5 - along, 0.5) / 0.5, 3) * Thinking;
            foreach (bool isClaude in (ReadOnlySpan<bool>)[false, true])
            {
                Place place = PlaceAt(isClaude, y, reach);
                SKColor color = Mix(isClaude ? claude : you, SKColors.White, 0.55f * run);
                var (from, to) = (new SKPoint(place.At.X * 0.9f, y), new SKPoint(place.At.X * 0.08f * (1 - Waiting), y));
                Line(canvas, color, 0.2f * run * Opacity * Look.Glow, 0.07f, from, to);
                Line(canvas, color, Opacity * arrived * (0.26f + 0.6f * place.Loud + 0.7f * run) * (1 + 1.1f * Waiting * Breath),
                    0.012f + 0.014f * place.Loud + 0.016f * run + 0.008f * Waiting, from, to);
            }
        }
    }

    /// <summary>Working: a line beside the strands for each job, with a bright part that travels along it.</summary>
    private void DrawJobs(SKCanvas canvas)
    {
        for (int i = 0; i < MostJobs; i++)
        {
            float drawn = Job(i), opacity = Opacity * drawn * (1 - Waiting);
            if (opacity < 0.01f) continue;
            (float x, float half) = Tracks[i];
            half *= drawn;
            // Yellow disappears on a white window without something dark behind it.
            Line(canvas, SKColors.Black, 0.5f * opacity, 0.05f, new SKPoint(x, -half), new SKPoint(x, half));
            Line(canvas, Look.Tasks, 0.55f * opacity, 0.018f, new SKPoint(x, -half), new SKPoint(x, half));

            // Up on the left, down on the right.
            float length = half * 0.6f, way = x < 0 ? -1 : 1;
            float start = -half - length + (float)Wrap(Wave * (0.5 - i * 0.06) + i * 0.3, 1) * (2 * half + length);
            var from = new SKPoint(x, way * Math.Clamp(start, -half, half));
            var to = new SKPoint(x, way * Math.Clamp(start + length, -half, half));
            Line(canvas, Look.Tasks, 0.25f * opacity * Look.Glow, 0.075f, from, to);
            Line(canvas, Look.Tasks, opacity, 0.034f, from, to);
        }
    }
}
