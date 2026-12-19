// Makes the pictures in the README with Jarvis's own drawing code: docs/<state>.png, one for each
// state, docs/styles.webp, every style side by side, and docs/jarvis.webp, a pretend call. The last
// two need ffmpeg on the PATH and take a few minutes.
//
//     dotnet run --project tools/ReadmePictures

using System.Diagnostics;
using Jarvis.App;
using Jarvis.Core;
using SkiaSharp;
using Activity = Jarvis.Core.Activity;

const int Width = 880, Height = 440, Rings = 324;
const int FrameRate = 50; // Chrome shows 30 of these a second on a 60 Hz screen, but only 20 of a picture made at 60, 40 or 30.
const double Loop = 18, Opening = 3.15; // It opens on full rings, for those who see only the first frame.

SKColor back = new(13, 17, 23), window = new(22, 27, 34), edge = new(48, 54, 61);
SKColor plain = new(201, 209, 217), dim = new(125, 133, 144);
SKColor cool = new(64, 206, 255), warm = new(255, 176, 66), alert = new(255, 98, 92), job = new(255, 226, 64);

string folder = args.FirstOrDefault() ?? "docs";
Directory.CreateDirectory(folder);
SaveStates();
int failed = SaveStyles();
return failed != 0 ? failed : SaveCall();

// What happens on the pretend call.
Scene SceneAt(double t) => t switch
{
    < 1.6 => new Scene(true),
    < 4.1 => new Scene(true, Mic: Speech(t)),
    < 8.8 => new Scene(true, Activity: Activity.Thinking, Jobs: t < 5.3 ? 1 : t < 6.2 ? 2 : 3),
    < 11 => new Scene(true, Activity: Activity.Waiting, Jobs: 1),
    < 11.8 => new Scene(true, Activity: Activity.Thinking, Jobs: 1),
    < 14.9 => new Scene(true, Claude: Speech(t * 1.1)),
    < 15.4 => new Scene(true),
    < 16.3 => new Scene(true, Mic: Speech(t)),
    < 16.7 => new Scene(true),
    _ => new Scene(false),
};

(double From, double Until, string Who, SKColor Color, string Text)[] Script() =>
[
    (0.3, 0.3, ">", dim, "/jarvis"),
    (1.7, 3.6, "You", cool, "Run the tests and fix what fails."),
    (4.5, 4.5, "●", job, "Running the tests"),
    (5.3, 5.3, "●", job, "Reading the log"),
    (6.2, 6.2, "●", job, "Fixing two files"),
    (8.8, 8.8, "?", alert, "May I commit this?  1. Yes  2. No"),
    (10.6, 10.6, ">", dim, "1"),
    (11.9, 14.5, "Claude", warm, "Done. Two needed a fix. All pass now."),
    (15.4, 16.1, "You", cool, "Thanks. End call."),
];

static float Speech(double t) =>
    (float)(0.45 * (0.5 + 0.5 * Math.Sin(t * 23)) * (0.55 + 0.45 * Math.Sin(t * 5.3)) + 0.02);

int SaveCall()
{
    const double step = 1.0 / FrameRate;
    const int count = (int)(Loop * FrameRate), first = (int)(Opening * FrameRate);
    using var mono = new SKFont(SKTypeface.FromFamilyName("Cascadia Mono"), 16) { Edging = SKFontEdging.Antialias };
    using var bold = new SKFont(SKTypeface.FromFamilyName("Cascadia Mono", SKFontStyle.Bold), 16) { Edging = SKFontEdging.Antialias };
    using var label = new SKFont(SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold), 17) { Edging = SKFontEdging.Antialias };
    using var paint = new SKPaint { IsAntialias = true };
    using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
    using var ringSurface = SKSurface.Create(new SKImageInfo(Rings, Rings));
    var renderer = new ReactorRenderer();
    var director = new OverlayDirector();
    SKCanvas canvas = surface.Canvas;
    using Process ffmpeg = StartFfmpeg("jarvis.webp", Width, Height, FrameRate);
    using Stream film = ffmpeg.StandardInput.BaseStream;

    // The call starts over after its last frame, and the film ends where it opened.
    for (int i = 0; i < first + count; i++)
    {
        if (i == count)
        {
            renderer.Dispose();
            (renderer, director) = (new ReactorRenderer(), new OverlayDirector());
        }
        double t = i % count * step;
        Scene scene = SceneAt(t);
        OverlayFrame frame = director.Update(scene, step);
        renderer.Draw(ringSurface.Canvas, Rings, frame, step, isStill: false);
        if (i < first) continue;

        canvas.Clear(back);
        paint.Color = window;
        canvas.DrawRoundRect(SKRect.Create(16, 16, Width - 32, Height - 32), 12, 12, paint);
        (paint.Style, paint.Color, paint.StrokeWidth) = (SKPaintStyle.Stroke, edge, 1);
        canvas.DrawRoundRect(SKRect.Create(16.5f, 16.5f, Width - 33, Height - 33), 12, 12, paint);
        canvas.DrawLine(17, 54.5f, Width - 17, 54.5f, paint);
        paint.Style = SKPaintStyle.Fill;
        for (int dot = 0; dot < 3; dot++) canvas.DrawCircle(40 + dot * 20, 36, 5.5f, paint);
        paint.Color = dim;
        canvas.DrawText("Claude Code", 106, 41, SKTextAlign.Left, mono, paint);

        double leaving = Math.Clamp((Loop - 0.15 - t) / 0.5, 0, 1); // The window is empty when it starts again.
        float y = 90;
        foreach (var (from, until, who, color, text) in Script())
        {
            if (t < from) break;
            byte alpha = (byte)(255 * leaving * Math.Clamp((t - from) / 0.2, 0, 1));
            // What is said appears word by word.
            string[] words = text.Split(' ');
            int said = until > from ? (int)Math.Ceiling(words.Length * Math.Clamp((t - from) / (until - from), 0.01, 1)) : words.Length;
            paint.Color = color.WithAlpha(alpha);
            canvas.DrawText(who, 40, y, SKTextAlign.Left, bold, paint);
            paint.Color = plain.WithAlpha(alpha);
            canvas.DrawText(string.Join(' ', words.Take(said)), 40 + bold.MeasureText(who + " "), y, SKTextAlign.Left, mono, paint);
            y += 36;
        }

        const float left = Width - Rings - 40, top = 62;
        using (SKImage rings = ringSurface.Snapshot()) canvas.DrawImage(rings, left, top, SKSamplingOptions.Default);
        if (frame.State is not (OverlayState.Hidden or OverlayState.Ending))
        {
            paint.Color = plain;
            canvas.DrawText(OverlayWords.For(frame, scene), left + Rings / 2f, top + Rings + 22, SKTextAlign.Center, label, paint);
        }

        using SKImage picture = surface.Snapshot();
        using SKPixmap pixels = picture.PeekPixels();
        film.Write(pixels.GetPixelSpan());
    }
    renderer.Dispose();
    film.Close();
    ffmpeg.WaitForExit();
    return ffmpeg.ExitCode;
}

// Every style at once, all showing the same pretend call, with a line below that says what they show.
int SaveStyles()
{
    const int columns = 4, margin = 16, gap = 12, tile = (Width - 2 * margin - (columns - 1) * gap) / columns, name = 30, line = 52;
    const int rate = 25, count = 10 * rate, blend = rate / 2;
    const double step = 1.0 / rate;
    VisualStyle[] styles = Enum.GetValues<VisualStyle>();
    int rows = (styles.Length + columns - 1) / columns;
    int height = margin + rows * (tile + name + gap) - gap + line;

    static Scene At(double t) => t switch
    {
        < 2.4 => new Scene(true, Mic: Speech(t)),
        < 5.4 => new Scene(true, Activity: Activity.Thinking, Jobs: t < 3.4 ? 1 : t < 4 ? 2 : 3),
        < 7.2 => new Scene(true, Activity: Activity.Waiting, Jobs: 1),
        _ => new Scene(true, Claude: Speech(t * 1.1)),
    };

    using var bold = new SKFont(SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold), 15) { Edging = SKFontEdging.Antialias };
    using var label = new SKFont(SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold), 17) { Edging = SKFontEdging.Antialias };
    using var paint = new SKPaint { IsAntialias = true };
    using var surface = SKSurface.Create(new SKImageInfo(Width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
    using var tileSurface = SKSurface.Create(new SKImageInfo(tile, tile));
    IOverlayRenderer[] renderers = [.. styles.Select(Visual.CreateRenderer)];
    var director = new OverlayDirector();
    var before = new Queue<SKImage>(); // The last moments before the film starts.
    SKCanvas canvas = surface.Canvas;
    using Process ffmpeg = StartFfmpeg("styles.webp", Width, height, rate);
    using Stream film = ffmpeg.StandardInput.BaseStream;

    // The film is the second time through. Its end fades into what came before its start, so it goes round without a jump.
    for (int i = 0; i < 2 * count; i++)
    {
        OverlayFrame frame = director.Update(At(i % count * step), step);
        canvas.Clear(back);
        for (int one = 0; one < styles.Length; one++)
        {
            renderers[one].Draw(tileSurface.Canvas, tile, frame, step, isStill: false);
            float left = margin + one % columns * (tile + gap), top = margin + one / columns * (tile + name + gap);
            paint.Color = window;
            canvas.DrawRoundRect(SKRect.Create(left, top, tile, tile + name), 12, 12, paint);
            (paint.Style, paint.Color, paint.StrokeWidth) = (SKPaintStyle.Stroke, edge, 1);
            canvas.DrawRoundRect(SKRect.Create(left + 0.5f, top + 0.5f, tile - 1, tile + name - 1), 12, 12, paint);
            (paint.Style, paint.Color) = (SKPaintStyle.Fill, plain);
            using (SKImage drawn = tileSurface.Snapshot()) canvas.DrawImage(drawn, left, top, SKSamplingOptions.Default);
            canvas.DrawText(styles[one] == VisualStyle.MindMap ? "Mind map" : $"{styles[one]}", left + tile / 2f, top + tile + 14, SKTextAlign.Center, bold, paint);
        }
        (string words, paint.Color) = frame.State switch
        {
            OverlayState.Listening => ("You are talking", cool),
            OverlayState.Speaking => ("Claude is talking", warm),
            OverlayState.Waiting => ("Claude needs your answer", alert),
            OverlayState.Thinking => ($"Claude is thinking and works on {frame.Jobs} task{(frame.Jobs == 1 ? "" : "s")}", job),
            _ => ("", plain),
        };
        canvas.DrawText(words, Width / 2f, height - 20, SKTextAlign.Center, label, paint);

        if (i < count - blend) continue;
        if (i < count)
        {
            before.Enqueue(surface.Snapshot());
            continue;
        }
        if (2 * count - i <= blend)
        {
            using SKImage earlier = before.Dequeue();
            paint.Color = SKColors.Black.WithAlpha((byte)(255 * (blend - (2 * count - i) + 1) / blend));
            canvas.DrawImage(earlier, 0, 0, SKSamplingOptions.Default, paint);
        }
        using SKImage picture = surface.Snapshot();
        using SKPixmap pixels = picture.PeekPixels();
        film.Write(pixels.GetPixelSpan());
    }
    foreach (IOverlayRenderer renderer in renderers) renderer.Dispose();
    film.Close();
    ffmpeg.WaitForExit();
    return ffmpeg.ExitCode;
}

// WebP, because a GIF has only 256 colors and is larger even so.
Process StartFfmpeg(string file, int width, int height, int rate)
{
    var start = new ProcessStartInfo("ffmpeg") { RedirectStandardInput = true };
    foreach (string argument in (string[])
    [
        "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgba", "-s", $"{width}x{height}", "-r", $"{rate}", "-i", "-",
        "-c:v", "libwebp_anim", "-pix_fmt", "bgra", "-lossless", "0", "-quality", "70", "-compression_level", "6", "-loop", "0",
        Path.Combine(folder, file),
    ]) start.ArgumentList.Add(argument);
    return Process.Start(start)!;
}

void SaveStates()
{
    (string Name, OverlayFrame Frame)[] states =
    [
        ("listening", new(OverlayState.Listening, 1, 0.8, 0)),
        ("thinking", new(OverlayState.Thinking, 1, 0, 0)),
        ("waiting", new(OverlayState.Waiting, 1, 0, 0)),
        ("talking", new(OverlayState.Speaking, 1, 0.9, 1)),
        ("working", new(OverlayState.Thinking, 1, 0, 0, Jobs: 3)),
    ];
    const int size = 240; // Shown at half that, so it is sharp on a fine screen.
    foreach ((string name, OverlayFrame frame) in states)
    {
        using var renderer = new ReactorRenderer();
        using var ringSurface = SKSurface.Create(new SKImageInfo(size, size));
        for (int i = 0; i < 150; i++) renderer.Draw(ringSurface.Canvas, size, frame, 1 / 60.0, isStill: false);
        using SKImage rings = ringSurface.Snapshot();
        // On a dark tile, because the rings look pale on a white page.
        using var surface = SKSurface.Create(new SKImageInfo(size, size));
        using var paint = new SKPaint { IsAntialias = true, Color = back };
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawRoundRect(SKRect.Create(size, size), 28, 28, paint);
        surface.Canvas.DrawImage(rings, 0, 0, SKSamplingOptions.Default);
        using SKImage image = surface.Snapshot();
        using SKData png = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(folder, $"{name}.png"), png.ToArray());
    }
}
