using System.Drawing;
using System.IO;
using SkiaSharp;
using Jarvis.Core;

namespace Jarvis.App;

internal static class TrayIcon
{
    /// <summary>The reactor itself, drawn small.</summary>
    public static Icon Create()
    {
        using var file = new MemoryStream();
        Write(file, 64);
        file.Position = 0;
        return new Icon(file);
    }

    /// <summary>Writes an .ico file: a list of pictures, then each of them as a PNG.</summary>
    public static void Write(Stream file, params int[] sizes)
    {
        byte[][] pictures = [.. sizes.Select(Draw)];
        using var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)sizes.Length);
        int start = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            writer.Write((byte)(sizes[i] % 256)); // 0 stands for 256.
            writer.Write((byte)(sizes[i] % 256));
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(pictures[i].Length);
            writer.Write(start);
            start += pictures[i].Length;
        }
        foreach (byte[] picture in pictures) writer.Write(picture);
    }

    private static byte[] Draw(int size)
    {
        using var renderer = new ReactorRenderer();
        using var surface = SKSurface.Create(new SKImageInfo(size, size));
        renderer.Draw(surface.Canvas, size, new OverlayFrame(OverlayState.Quiet, 1, 0.6, 0), 0, isStill: true);
        using SKImage image = surface.Snapshot();
        using SKData png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
