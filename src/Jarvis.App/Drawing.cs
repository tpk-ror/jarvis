using SkiaSharp;

namespace Jarvis.App;

/// <summary>What every style of the overlay draws with.</summary>
internal static class Drawing
{
    public static byte Alpha(float opacity) => (byte)(Math.Clamp(opacity, 0, 1) * 255);

    public static SKColor Mix(SKColor from, SKColor to, float amount) => new(
        (byte)(from.Red + (to.Red - from.Red) * amount),
        (byte)(from.Green + (to.Green - from.Green) * amount),
        (byte)(from.Blue + (to.Blue - from.Blue) * amount));

    /// <summary>When a layer appears during the intro: the first layers first, eased to a stop.</summary>
    public static float Arrive(float assembled, int layer)
    {
        float t = Math.Clamp(assembled * 1.9f - layer * 0.225f, 0, 1);
        return 1 - MathF.Pow(1 - t, 3);
    }

    /// <summary>
    /// Renders blurred shapes as an alpha-only image, which takes its color when drawn. The
    /// shapes are given in units of half the image, around its middle.
    /// </summary>
    public static SKImage RenderGlow(int pixels, Action<SKCanvas, SKPaint> shapes)
    {
        using var surface = SKSurface.Create(new SKImageInfo(pixels, pixels, SKColorType.Alpha8, SKAlphaType.Premul));
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 0.028f);
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, MaskFilter = blur, Color = SKColors.White };
        surface.Canvas.Translate(pixels / 2f, pixels / 2f);
        surface.Canvas.Scale(pixels / 2f);
        shapes(surface.Canvas, paint);
        return surface.Snapshot();
    }
}
