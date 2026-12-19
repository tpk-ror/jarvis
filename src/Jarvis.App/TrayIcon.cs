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
        const int size = 64;
        using var renderer = new ReactorRenderer();
        using var surface = SKSurface.Create(new SKImageInfo(size, size));
        renderer.Draw(surface.Canvas, size, new OverlayFrame(OverlayState.Quiet, 1, 0.6, 0), 0, isStill: true);
        using SKImage image = surface.Snapshot();
        using SKData png = image.Encode(SKEncodedImageFormat.Png, 100);

        // An .ico file is a 22-byte header in front of a PNG.
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write((byte)size);
        writer.Write((byte)size);
        writer.Write((short)0);
        writer.Write((short)1);
        writer.Write((short)32);
        writer.Write((int)png.Size);
        writer.Write(22);
        writer.Write(png.ToArray());
        file.Position = 0;
        return new Icon(file);
    }
}
