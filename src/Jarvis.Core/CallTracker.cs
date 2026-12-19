namespace Jarvis.Core;

/// <summary>
/// Decides whether a voice call is in progress. A call holds the mic and a playback
/// stream open together; dictation holds only the mic, an app sound only playback.
/// </summary>
public sealed class CallTracker
{
    /// <summary>Both streams must stay open this long before a call counts as started.</summary>
    public double StartDelay { get; init; } = 0.4;

    /// <summary>Both streams must stay closed this long before a call counts as ended.</summary>
    public double EndDelay { get; init; } = 1.5;

    private double? _changingSince;

    public bool InCall { get; private set; }

    /// <summary>Feeds one reading and returns whether a call is in progress.</summary>
    public bool Update(in AudioReading reading)
    {
        bool isChanging = InCall
            ? !reading.MicActive && !reading.SpeakerActive
            : reading.MicActive && reading.SpeakerActive;

        if (!isChanging)
        {
            _changingSince = null;
            return InCall;
        }

        _changingSince ??= reading.Seconds;
        if (reading.Seconds - _changingSince >= (InCall ? EndDelay : StartDelay))
        {
            InCall = !InCall;
            _changingSince = null;
        }

        return InCall;
    }
}
