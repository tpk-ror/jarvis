using System.Globalization;
using System.IO;
using System.Windows.Threading;
using SkiaSharp;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>
/// Jarvis.App                        run in the tray
/// Jarvis.App --demo                 also loop a pretend conversation
/// Jarvis.App --silent               speak at no volume, for testing
/// Jarvis.App --measure file secs    run the demo, write frame timings, quit
/// Jarvis.App --snapshot folder      save a picture of each state, quit
/// Jarvis.App --icon file            save the program's icon, quit
/// Jarvis.App --uninstall [--quiet]  remove an installed Jarvis
/// Jarvis-Setup [--quiet]            install it; see scripts/make-installer.ps1
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--snapshot", var folder])
        {
            SaveSnapshots(folder);
            return 0;
        }
        if (args is ["--icon", var icon])
        {
            using FileStream picture = File.Create(icon);
            TrayIcon.Write(picture, 16, 24, 32, 48, 64, 256);
            return 0;
        }
        bool isQuiet = args.Contains("--quiet");
        if (args.Contains("--uninstall")) return SetupWindow.Remove(isQuiet);
        if (Installer.IsSetup) return SetupWindow.Install(isQuiet);

        using var single = new Mutex(true, @"Local\Jarvis.App", out bool isFirst);
        if (!isFirst) return 1;

        if (args is ["--measure", var file, var seconds])
            return Measure(file, double.Parse(seconds, CultureInfo.InvariantCulture));

        return new JarvisApp { StartInDemo = args.Contains("--demo"), IsSilent = args.Contains("--silent") }.Run();
    }

    private static int Measure(string file, double seconds)
    {
        var intervals = new List<double>();
        var draws = new List<double>();
        var app = new JarvisApp { StartInDemo = true };
        app.Startup += (_, _) =>
        {
            app.Overlay.FrameDrawn = (interval, draw) => { intervals.Add(interval); draws.Add(draw); };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            timer.Tick += (_, _) => app.Shutdown();
            timer.Start();
        };
        int result = app.Run();

        // The first frames include start-up work, so they are left out.
        const int warmUp = 30;
        if (intervals.Count <= warmUp)
        {
            File.WriteAllText(file, $"only {intervals.Count} frames were drawn");
            return 1;
        }
        var steady = intervals.Skip(warmUp).Order().ToList();
        var drawn = draws.Skip(warmUp).Order().ToList();
        File.WriteAllLines(file,
        [
            Describe("interval", steady),
            Describe("draw", drawn),
            string.Create(CultureInfo.InvariantCulture, $"fps: {1000 / steady.Average():0.0}"),
            string.Create(CultureInfo.InvariantCulture, $"frames over 25 ms: {100.0 * steady.Count(i => i > 25) / steady.Count:0.00}%"),
        ]);
        return result;
    }

    private static string Describe(string name, List<double> sorted) => string.Create(CultureInfo.InvariantCulture,
        $"{name}: n={sorted.Count} mean={sorted.Average():0.00} p50={sorted[sorted.Count / 2]:0.00} p95={sorted[(int)(sorted.Count * 0.95)]:0.00} p99={sorted[(int)(sorted.Count * 0.99)]:0.00} max={sorted[^1]:0.00} ms");

    /// <summary>Draws each state on a dark and a light background, side by side in one picture, for each style.</summary>
    private static void SaveSnapshots(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (VisualStyle style in Enum.GetValues<VisualStyle>())
            SaveSnapshot(style, Path.Combine(folder, style == VisualStyle.Reactor ? "states.png" : $"states-{style.ToString().ToLowerInvariant()}.png"));
    }

    private static void SaveSnapshot(VisualStyle style, string file)
    {
        OverlayFrame[] frames =
        [
            new(OverlayState.Starting, 0.4, 0, 0),
            new(OverlayState.Quiet, 1, 0.02, 0),
            new(OverlayState.Listening, 1, 0.75, 0),
            new(OverlayState.Speaking, 1, 0.85, 1),
            new(OverlayState.Thinking, 1, 0, 0, Jobs: 1),
            new(OverlayState.Speaking, 1, 0.85, 1, Jobs: 2),
            new(OverlayState.Thinking, 1, 0, 0, Jobs: 4),
            new(OverlayState.Waiting, 1, 0, 0),
        ];
        const int size = 420;
        using var sheet = SKSurface.Create(new SKImageInfo(size * frames.Length, size * 2));
        using var dark = new SKPaint { Color = new SKColor(24, 26, 32) };
        using var light = new SKPaint { Color = new SKColor(245, 245, 247) };
        sheet.Canvas.DrawRect(0, 0, size * frames.Length, size, dark);
        sheet.Canvas.DrawRect(0, size, size * frames.Length, size, light);

        for (int i = 0; i < frames.Length; i++)
        {
            using IOverlayRenderer renderer = Visual.CreateRenderer(style);
            using var surface = SKSurface.Create(new SKImageInfo(size, size));
            for (int step = 0; step < 90; step++) renderer.Draw(surface.Canvas, size, frames[i], 1 / 60.0, isStill: false);
            using SKImage image = surface.Snapshot();
            sheet.Canvas.DrawImage(image, i * size, 0, SKSamplingOptions.Default);
            sheet.Canvas.DrawImage(image, i * size, size, SKSamplingOptions.Default);
        }
        using SKImage all = sheet.Snapshot();
        using SKData png = all.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(file, png.ToArray());
    }
}
