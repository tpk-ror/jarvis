namespace Jarvis.Core;

/// <summary>
/// Turns raw peaks into a 0 to 1 level that moves like a voice: quick to rise, slow to fall.
/// </summary>
public sealed class LevelSmoother
{
    private const double FloorDb = -48, CeilingDb = -6;

    /// <summary>Time constants in seconds. The rise is slow enough that the glow cannot strobe.</summary>
    public double Attack { get; init; } = 0.06;
    public double Release { get; init; } = 0.25;

    public double Level { get; private set; }

    public double Update(float peak, double elapsed)
    {
        double target = Normalize(peak);
        double constant = target > Level ? Attack : Release;
        Level += (target - Level) * (1 - Math.Exp(-Math.Max(elapsed, 0) / constant));
        return Level;
    }

    /// <summary>Maps a linear peak onto 0 to 1 by loudness, as ears hear it.</summary>
    public static double Normalize(float peak)
    {
        if (!(peak > 0)) return 0;
        double db = 20 * Math.Log10(peak);
        return Math.Clamp((db - FloorDb) / (CeilingDb - FloorDb), 0, 1);
    }
}
