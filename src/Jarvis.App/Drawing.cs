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
    public static float Arrive(float assembled, float layer)
    {
        float t = Math.Clamp(assembled * 1.9f - layer * 0.225f, 0, 1);
        return 1 - MathF.Pow(1 - t, 3);
    }

    /// <summary>Moves what was heard on by one place, and puts the latest first.</summary>
    public static void Push(float[] heard, float latest)
    {
        Array.Copy(heard, 0, heard, 1, heard.Length - 1);
        heard[0] = latest;
    }

    /// <summary>
    /// Renders a soft dark disc, which keeps what is drawn on it readable over a white window,
    /// as an alpha-only image.
    /// </summary>
    /// <param name="pixels">Width and height.</param>
    /// <param name="middle">How dark it is in the middle, 0 to 1.</param>
    /// <param name="rim">How dark it is where it starts to fade.</param>
    public static SKImage RenderShade(int pixels, float middle, float rim)
    {
        using var surface = SKSurface.Create(new SKImageInfo(pixels, pixels, SKColorType.Alpha8, SKAlphaType.Premul));
        var center = new SKPoint(pixels / 2f, pixels / 2f);
        using var shader = SKShader.CreateRadialGradient(center, pixels / 2f,
            [SKColors.Black.WithAlpha(Alpha(middle)), SKColors.Black.WithAlpha(Alpha(rim)), SKColors.Transparent],
            [0, 0.8f, 1], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        surface.Canvas.DrawPaint(paint);
        return surface.Snapshot();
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
