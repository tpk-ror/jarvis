using SkiaSharp;
using Jarvis.Core;
using static Jarvis.App.Drawing;

namespace Jarvis.App;

/// <summary>
/// Draws a small square dashboard, where everything runs from left to right: a word for what
/// is going on, a row of bars for your voice and one for Claude's, a line that is scanned while
/// Claude thinks, and a line for each job.
/// </summary>
public sealed class DashboardRenderer : IOverlayRenderer
{
    private const int BarCount = 44, MostJobs = 4;
    private const float Half = 0.9f, Corner = 0.1f; // The panel, where 1 is half the overlay.
    private const float Left = -0.74f, Right = 0.74f, Span = Right - Left; // Where the lines begin and end.
    private const float TitleLine = -0.655f, Divider = -0.565f, YouRow = -0.28f, ClaudeRow = 0.13f, ScanRow = 0.4f, JobRow = 0.52f, JobStep = 0.085f;
    private const float TitleSize = 0.115f, LabelSize = 0.062f, LabelRise = 0.175f; // A label sits this far above its row.
    private const float MostBar = 0.15f; // Half a bar at its longest, which stays clear of the labels.
    private const float SmallestLabel = 7; // Pixels; smaller words are left out.
    private const double CrossingSeconds = 2.6; // How long a sound takes to travel across.

    private static readonly SKRect Panel = new(-Half, -Half, Half, Half);
    private static readonly SKTypeface Face = SKTypeface.FromFamilyName("Bahnschrift", SKFontStyle.Bold);

    private readonly float[] _you = new float[BarCount], _claude = new float[BarCount]; // How loud each was, the latest first.
    private readonly SKPoint[] _bars = new SKPoint[(BarCount - 2) * 2];
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint _fill = new() { IsAntialias = true };
    private readonly SKFont _font = new(Face) { Edging = SKFontEdging.Antialias, Subpixel = true, Hinting = SKFontHinting.None };

    private SKImage? _glow;
    private int _layerSize;
    private double _wave, _shift, _energy, _thinking, _waiting;
    private float _heardYou, _heardClaude; // The loudest since the bars last moved on.
    private readonly double[] _jobs = new double[MostJobs]; // How far each line has been drawn.
    private string _word = "";

    public Look Look { get; set; } = Look.Original;

    public void Draw(SKCanvas canvas, int size, in OverlayFrame frame, double elapsed, bool isStill)
    {
        canvas.Clear(SKColors.Transparent);
        if (frame.State == OverlayState.Hidden || size < 16) return;
        EnsureLayers(size);

        _energy += (frame.Level - _energy) * (1 - Math.Exp(-elapsed / 0.5));
        double ease = 1 - Math.Exp(-elapsed / 0.25);
        _thinking += ((frame.State == OverlayState.Thinking ? 1 : 0) - _thinking) * ease;
        _waiting += ((frame.State == OverlayState.Waiting ? 1 : 0) - _waiting) * ease;
        for (int i = 0; i < MostJobs; i++)
        {
            double goal = i < frame.Jobs ? 1 : 0;
            _jobs[i] = Math.Abs(goal - _jobs[i]) < 0.005 ? goal : _jobs[i] + (goal - _jobs[i]) * ease;
        }

        // Each voice has a row of its own, so the two read differently without relying on color.
        float warmth = (float)frame.Warmth, waiting = (float)_waiting;
        float level = isStill ? (float)_energy : (float)frame.Level;
        float you = level * (1 - warmth), claude = level * warmth;
        if (!isStill) Move(elapsed * Look.Speed, you, claude);

        float progress = (float)frame.Progress;
        bool isEnding = frame.State == OverlayState.Ending;
        float opacity = isEnding ? 1 - progress : 1;
        float assembled = frame.State == OverlayState.Starting ? progress : 1;
        float panel = Arrive(assembled, 0), words = Arrive(assembled, 1), rows = Arrive(assembled, 2),
              scan = Arrive(assembled, 3), jobs = Arrive(assembled, 4);
        float radius = size / 2f;
        float scale = isStill ? 1 : (isEnding ? 1 - 0.08f * progress : 1) * (0.92f + 0.08f * panel);

        SKColor color = Mix(Mix(Look.You, Look.Claude, warmth), Look.Waiting, waiting);
        if (!isEnding) _word = Word(frame.State);

        // From here on, 1 unit is half the overlay.
        canvas.Save();
        canvas.Translate(radius, radius);
        canvas.Scale(radius * scale);
        DrawPanel(canvas, color, opacity * panel, waiting, isStill);
        DrawTitle(canvas, color, opacity * words, isStill);

        bool hasLabels = LabelSize * radius * scale >= SmallestLabel;
        canvas.Save();
        Reveal(canvas, rows);
        DrawRow(canvas, YouRow, "YOU", hasLabels, _you, isStill ? you : _heardYou, Mix(Look.You, Look.Waiting, waiting), opacity * rows, isStill);
        DrawRow(canvas, ClaudeRow, "CLAUDE", hasLabels, _claude, isStill ? claude : _heardClaude, Mix(Look.Claude, Look.Waiting, waiting), opacity * rows, isStill);
        canvas.Restore();

        canvas.Save();
        Reveal(canvas, scan);
        DrawScan(canvas, color, opacity * scan, (float)_thinking, isStill);
        canvas.Restore();

        canvas.Save();
        Reveal(canvas, jobs);
        DrawJobs(canvas, color, opacity * jobs, 1 - waiting, isStill);
        canvas.Restore();
        canvas.Restore();
    }

    /// <summary>Moves everything on, and the bars one place to the right whenever it is time.</summary>
    private void Move(double elapsed, float you, float claude)
    {
        _wave += elapsed;
        (_heardYou, _heardClaude) = (Math.Max(_heardYou, you), Math.Max(_heardClaude, claude));
        // While Claude waits for you, the bars stand still.
        _shift += elapsed * (1 - _waiting) * BarCount / CrossingSeconds;
        while (_shift >= 1)
        {
            _shift -= 1;
            Push(_you, _heardYou);
            Push(_claude, _heardClaude);
            (_heardYou, _heardClaude) = (you, claude);
        }
    }

    private static void Push(float[] heard, float latest)
    {
        Array.Copy(heard, 0, heard, 1, heard.Length - 1);
        heard[0] = latest;
    }

    private void DrawPanel(SKCanvas canvas, SKColor color, float opacity, float waiting, bool isStill)
    {
        // Dark, so that the lines stay readable over a white window.
        _fill.Color = SKColors.Black.WithAlpha(Alpha(0.72f * opacity * Look.Shade));
        canvas.DrawRoundRect(Panel, Corner, Corner, _fill);

        _fill.Color = color.WithAlpha(Alpha(0.6f * opacity * Look.Glow));
        canvas.DrawImage(_glow!, new SKRect(-1, -1, 1, 1), new SKSamplingOptions(SKFilterMode.Linear), _fill);

        Stroke(color, 0.5f * opacity, 0.007f);
        canvas.DrawRoundRect(Panel, Corner, Corner, _stroke);
        // A heavier edge at each corner.
        const float reach = 0.3f;
        Stroke(color, 0.95f * opacity, 0.024f);
        foreach (float x in (float[])[-1, 1 - reach])
            foreach (float y in (float[])[-1, 1 - reach])
            {
                canvas.Save();
                canvas.ClipRect(SKRect.Create(x, y, reach, reach));
                canvas.DrawRoundRect(Panel, Corner, Corner, _stroke);
                canvas.Restore();
            }

        // Waiting for you: the edge closes and slowly breathes.
        if (waiting <= 0.01f) return;
        float breath = isStill ? 1 : 0.75f + 0.25f * (float)Math.Sin(_wave * Math.Tau * 0.5);
        Stroke(color, opacity * breath * waiting, 0.03f);
        canvas.DrawRoundRect(Panel, Corner, Corner, _stroke);
    }

    private void DrawTitle(SKCanvas canvas, SKColor color, float opacity, bool isStill)
    {
        Write(canvas, _word, Left, TitleLine, TitleSize, color, 0.95f * opacity);
        float pulse = isStill ? 1 : 0.62f + 0.3f * (float)Math.Sin(_wave * Math.Tau * 0.4) + 0.08f * (float)_energy;
        _fill.Color = color.WithAlpha(Alpha(opacity * pulse));
        canvas.DrawCircle(Right - 0.03f, TitleLine - 0.04f, 0.03f, _fill);
        Stroke(color, 0.35f * opacity, 0.006f);
        canvas.DrawLine(Left, Divider, Right, Divider, _stroke);
    }

    /// <summary>One voice: a bar for each moment, the latest on the left and travelling right.</summary>
    private void DrawRow(SKCanvas canvas, float row, string label, bool hasLabel, float[] heard, float latest, SKColor color, float opacity, bool isStill)
    {
        if (hasLabel) Write(canvas, label, Left, row - LabelRise, LabelSize, color, 0.7f * opacity);

        const float step = Span / BarCount;
        float shift = isStill ? 0.5f : (float)_shift;
        SKPoint firstTop = default, firstBottom = default, lastTop = default, lastBottom = default;
        for (int i = 0; i < BarCount; i++)
        {
            float x = Left + (i + shift) * step;
            float loud = isStill ? latest * (0.55f + 0.45f * MathF.Sin(i * 1.7f) * MathF.Sin(i * 0.6f)) : i == 0 ? latest : heard[i - 1];
            // A ripple runs along a quiet row, so that it never looks switched off.
            float ripple = isStill ? 0 : 0.004f * (1 + MathF.Sin(7 * x - 2.4f * (float)_wave));
            float half = Math.Min(MostBar, 0.006f + ripple + loud * 0.125f * Look.BarLength);
            var (top, bottom) = (new SKPoint(x, row - half), new SKPoint(x, row + half));
            if (i == 0) (firstTop, firstBottom) = (top, bottom);
            else if (i == BarCount - 1) (lastTop, lastBottom) = (top, bottom);
            else (_bars[(i - 1) * 2], _bars[(i - 1) * 2 + 1]) = (top, bottom);
        }

        // The bars at the ends come and go softly.
        float arriving = isStill ? 1 : shift, leaving = isStill ? 1 : 1 - shift;
        _stroke.StrokeCap = SKStrokeCap.Round;
        foreach ((float bright, float width) in ((float, float)[])[(0.17f * Look.Glow, 0.044f), (0.9f, 0.015f)])
        {
            Stroke(color, bright * opacity, width);
            canvas.DrawPoints(SKPointMode.Lines, _bars, _stroke);
            Stroke(color, bright * opacity * arriving, width);
            canvas.DrawLine(firstTop, firstBottom, _stroke);
            Stroke(color, bright * opacity * leaving, width);
            canvas.DrawLine(lastTop, lastBottom, _stroke);
        }
        _stroke.StrokeCap = SKStrokeCap.Butt;
    }

    /// <summary>Thinking: two bright parts chase each other along a line.</summary>
    private void DrawScan(SKCanvas canvas, SKColor color, float opacity, float thinking, bool isStill)
    {
        Stroke(color, 0.22f * opacity, 0.006f);
        canvas.DrawLine(Left, ScanRow, Right, ScanRow, _stroke);
        if (thinking <= 0.01f) return;

        const int steps = 14;
        const float length = 0.3f, part = length / steps;
        float head = isStill ? 0.4f : (float)(_wave * 0.55 % 1);
        for (int lead = 0; lead < 2; lead++)
            for (int i = 0; i < steps; i++)
            {
                float fade = (i + 1f) / steps;
                float from = (head + lead * 0.5f - length + i * part + 1) % 1;
                Stroke(color, 0.95f * opacity * thinking * fade * fade, 0.022f);
                canvas.DrawLine(Left + Span * from, ScanRow, Left + Span * Math.Min(1, from + part + 0.002f), ScanRow, _stroke);
            }
    }

    /// <summary>Working: a line for each job, with a bright part that travels along it.</summary>
    private void DrawJobs(SKCanvas canvas, SKColor color, float opacity, float shown, bool isStill)
    {
        for (int i = 0; i < MostJobs; i++)
        {
            float row = JobRow + i * JobStep, drawn = (float)_jobs[i] * shown;
            Stroke(color, 0.16f * opacity, 0.006f);
            canvas.DrawLine(Left, row, Right, row, _stroke);
            if (drawn == 0) continue;

            float width = Span * (float)_jobs[i];
            // Yellow disappears on a white window without something dark behind it.
            Stroke(SKColors.Black, 0.55f * opacity * drawn, 0.034f);
            canvas.DrawLine(Left, row, Left + width, row, _stroke);
            Stroke(Look.Tasks, 0.72f * opacity * drawn, 0.017f);
            canvas.DrawLine(Left, row, Left + width, row, _stroke);

            const float length = 0.2f;
            float from = isStill ? 0 : (float)((_wave * (80 - i * 12) / 360 + i * 0.25) % 1);
            Stroke(Look.Tasks, opacity * drawn, 0.026f);
            canvas.DrawLine(Left + width * from, row, Left + width * Math.Min(1, from + length), row, _stroke);
            if (from + length > 1) canvas.DrawLine(Left, row, Left + width * (from + length - 1), row, _stroke);
        }
    }

    private static string Word(OverlayState state) => state switch
    {
        OverlayState.Starting => "STARTING",
        OverlayState.Listening => "LISTENING",
        OverlayState.Speaking => "TALKING",
        OverlayState.Thinking => "THINKING",
        OverlayState.Waiting => "ANSWER NEEDED",
        _ => "READY",
    };

    private void Write(SKCanvas canvas, string words, float x, float y, float size, SKColor color, float opacity)
    {
        _font.Size = size;
        _fill.Color = color.WithAlpha(Alpha(opacity));
        canvas.DrawText(words, x, y, SKTextAlign.Left, _font, _fill);
    }

    /// <summary>During the intro, a part is drawn from left to right.</summary>
    private static void Reveal(SKCanvas canvas, float arrived)
    {
        if (arrived < 1) canvas.ClipRect(new SKRect(-1, -1, Left + Span * arrived, 1));
    }

    private void Stroke(SKColor color, float opacity, float width)
    {
        _stroke.Color = color.WithAlpha(Alpha(opacity));
        _stroke.StrokeWidth = width;
    }

    private void EnsureLayers(int size)
    {
        if (_layerSize == size) return;
        _glow?.Dispose();
        _glow = RenderGlow(size, (canvas, paint) =>
        {
            paint.StrokeWidth = 0.014f;
            canvas.DrawRoundRect(Panel, Corner, Corner, paint);
        });
        _layerSize = size;
    }

    public void Dispose()
    {
        _glow?.Dispose();
        _stroke.Dispose();
        _fill.Dispose();
        _font.Dispose();
    }
}
