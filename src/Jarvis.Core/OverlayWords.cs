namespace Jarvis.Core;

/// <summary>Says in a few words what the rings show, for when the mouse is over them.</summary>
public static class OverlayWords
{
    public static string For(in OverlayFrame frame, in Scene scene)
    {
        if (scene.IsOpening) return "Opening Claude";
        if (frame.State == OverlayState.Waiting) return "Claude needs your answer";
        string state = frame.State switch
        {
            OverlayState.Thinking => "Thinking",
            OverlayState.Speaking => "Talking",
            _ when scene.IsMuted == true => "Muted", // Whatever you say, Claude hears silence.
            OverlayState.Listening => "Listening to you",
            OverlayState.Starting => "Starting",
            _ => "Ready",
        };
        // A yellow ring each, up to four.
        return frame.Jobs switch
        {
            <= 0 => state,
            1 => $"{state}, 1 task running",
            _ => $"{state}, {frame.Jobs} tasks running",
        };
    }
}
