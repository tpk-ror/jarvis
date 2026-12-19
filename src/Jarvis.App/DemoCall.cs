using Jarvis.Core;

namespace Jarvis.App;

/// <summary>A pretend conversation that loops through every state, for seeing the overlay without one.</summary>
public static class DemoCall
{
    private const double LoopSeconds = 21;

    public static Scene At(double seconds)
    {
        double t = seconds % LoopSeconds;
        return t switch
        {
            < 2 => new Scene(true),
            < 5.5 => new Scene(true, Mic: Speech(t)),
            < 9 => new Scene(true, Activity: Activity.Thinking, Jobs: t < 6.5 ? 1 : t < 7.5 ? 2 : 4),
            < 12 => new Scene(true, Activity: Activity.Waiting, Jobs: 2),
            < 17.5 => new Scene(true, Claude: Speech(t * 1.1), Jobs: t < 15 ? 2 : 0),
            < 18.5 => new Scene(true),
            _ => new Scene(false),
        };
    }

    /// <summary>Syllables a few times a second, under slower phrases.</summary>
    private static float Speech(double t) =>
        (float)(0.45 * (0.5 + 0.5 * Math.Sin(t * 23)) * (0.55 + 0.45 * Math.Sin(t * 5.3)) + 0.02);
}
