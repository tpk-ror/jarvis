namespace Jarvis.Core;

public enum OverlayState { Hidden, Starting, Quiet, Listening, Speaking, Thinking, Waiting, Ending }

/// <summary>What is going on now.</summary>
/// <param name="IsShown">The rings should be on screen.</param>
/// <param name="Mic">Peak of your voice, 0 to 1.</param>
/// <param name="Claude">Peak of Claude's voice, 0 to 1.</param>
/// <param name="Activity">What Claude is doing while nobody talks.</param>
/// <param name="Jobs">How many things Claude is working on, whoever is talking.</param>
/// <param name="IsMuted">Whether the call is kept from hearing you, or null outside a call.</param>
/// <param name="IsOpening">A call is being opened, and Claude is not there yet.</param>
public readonly record struct Scene(bool IsShown, float Mic = 0, float Claude = 0, Activity Activity = Activity.None, int Jobs = 0,
    bool? IsMuted = null, bool IsOpening = false);

/// <summary>What to draw now.</summary>
/// <param name="State">The overlay's state.</param>
/// <param name="Progress">0 to 1 through Starting or Ending; 1 otherwise.</param>
/// <param name="Level">Smoothed level of whoever is talking.</param>
/// <param name="Warmth">0 for the listening color, 1 for the speaking color, eased between.</param>
/// <param name="Jobs">How many things to show Claude working on.</param>
public readonly record struct OverlayFrame(OverlayState State, double Progress, double Level, double Warmth, int Jobs = 0);

/// <summary>Turns what is going on into what the overlay shows.</summary>
public sealed class OverlayDirector
{
    public double StartSeconds { get; init; } = 1.2;
    public double EndSeconds { get; init; } = 0.8;

    /// <summary>Smoothed level above which someone counts as talking.</summary>
    public double TalkThreshold { get; init; } = 0.18;

    /// <summary>How long a pause between words may last before the state stops counting as talking.</summary>
    public double TalkHold { get; init; } = 0.6;

    /// <summary>How long a finished job still shows, so quick ones can be seen and counted.</summary>
    public double JobHold { get; init; } = 1.2;

    private readonly LevelSmoother _mic = new();
    private readonly LevelSmoother _claude = new();
    private OverlayState _state = OverlayState.Hidden;
    private double _progress;
    private double _warmth;
    private int _jobs;
    private double _sinceJobs;
    private double _sinceMic = double.MaxValue, _sinceClaude = double.MaxValue;

    public OverlayFrame Update(in Scene scene, double elapsed)
    {
        double mic = _mic.Update(scene.IsShown ? scene.Mic : 0, elapsed);
        double claude = _claude.Update(scene.IsShown ? scene.Claude : 0, elapsed);
        _sinceMic = mic > TalkThreshold ? 0 : _sinceMic + elapsed;
        _sinceClaude = claude > TalkThreshold ? 0 : _sinceClaude + elapsed;

        int jobs = scene.IsShown ? scene.Jobs : 0;
        _sinceJobs = jobs < _jobs ? _sinceJobs + elapsed : 0;
        if (jobs > _jobs || _sinceJobs >= JobHold) (_jobs, _sinceJobs) = (jobs, 0);

        switch (_state)
        {
            case OverlayState.Hidden when scene.IsShown:
                (_state, _progress) = (OverlayState.Starting, 0);
                break;
            case OverlayState.Starting when scene.IsShown:
                _progress = Math.Min(1, _progress + elapsed / StartSeconds);
                if (_progress >= 1) _state = Settled(scene.Activity);
                break;
            case OverlayState.Ending when scene.IsShown:
                // Coming back during the fade picks up from how visible the rings still are.
                (_state, _progress) = (OverlayState.Starting, 1 - _progress);
                break;
            case OverlayState.Ending:
                _progress = Math.Min(1, _progress + elapsed / EndSeconds);
                if (_progress >= 1) _state = OverlayState.Hidden;
                break;
            case OverlayState.Hidden:
                break;
            default:
                if (scene.IsShown) _state = Settled(scene.Activity);
                else (_state, _progress) = (OverlayState.Ending, _state == OverlayState.Starting ? 1 - _progress : 0);
                break;
        }

        double level = _state switch
        {
            OverlayState.Speaking => claude,
            OverlayState.Listening => mic,
            _ => Math.Max(mic, claude),
        };
        double warmTarget = _state switch
        {
            OverlayState.Speaking => 1,
            OverlayState.Listening or OverlayState.Thinking => 0,
            _ => _warmth,
        };
        _warmth += (warmTarget - _warmth) * (1 - Math.Exp(-elapsed / 0.18));

        double progress = _state is OverlayState.Starting or OverlayState.Ending ? _progress : 1;
        return new OverlayFrame(_state, progress, level, _warmth, _jobs);
    }

    /// <summary>
    /// The state once the rings are up. Claude's voice wins when both are heard,
    /// because a speaker can leak into the mic but never the reverse.
    /// </summary>
    private OverlayState Settled(Activity activity) =>
        _sinceClaude < TalkHold ? OverlayState.Speaking
        : _sinceMic < TalkHold ? OverlayState.Listening
        : activity switch
        {
            Activity.Thinking => OverlayState.Thinking,
            Activity.Waiting => OverlayState.Waiting,
            _ => OverlayState.Quiet,
        };
}
