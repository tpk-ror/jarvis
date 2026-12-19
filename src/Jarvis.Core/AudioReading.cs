namespace Jarvis.Core;

/// <summary>One look at Windows' audio sessions. Peaks are 0 to 1; no audio is captured.</summary>
/// <param name="Seconds">Monotonic time of the reading.</param>
/// <param name="MicActive">The desktop app or a terminal's voice call has a microphone stream running.</param>
/// <param name="SpeakerActive">The desktop app or a terminal's voice call has a playback stream running.</param>
/// <param name="MicPeak">Level at the microphone that program is using.</param>
/// <param name="ClaudePeak">Level of what that program is playing.</param>
/// <param name="DictatingProcess">The Claude Code process using the mic, or 0.</param>
/// <param name="DictationPeak">Level at the microphone that process is using.</param>
/// <param name="CallingProcess">The Claude Code process whose voice call has a stream running, or 0.</param>
public readonly record struct AudioReading(
    double Seconds,
    bool MicActive,
    bool SpeakerActive,
    float MicPeak,
    float ClaudePeak,
    uint DictatingProcess = 0,
    float DictationPeak = 0,
    uint CallingProcess = 0);
