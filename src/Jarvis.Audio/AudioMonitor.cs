using System.Diagnostics;
using System.Runtime.InteropServices;
using Jarvis.Core;

namespace Jarvis.Audio;

/// <summary>
/// Watches for voice calls and dictation on its own thread, so slow Windows audio queries
/// never stall the drawing. Glances at the microphones when idle and follows levels
/// closely once Claude is using one.
/// </summary>
public sealed class AudioMonitor : IDisposable
{
    private static readonly TimeSpan IdleWait = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan ActiveWait = TimeSpan.FromMilliseconds(15);
    private const double RefreshSeconds = 1;

    private readonly ManualResetEventSlim _stop = new();
    private readonly Lock _gate = new();
    private readonly Thread _thread;
    private AudioReading _reading;
    private volatile bool _isMuted;

    /// <summary>Raised on the monitor's thread when a call starts (true) or ends (false).</summary>
    public event Action<bool>? CallChanged;

    /// <summary>Raised on the monitor's thread with the process that began dictating, or 0 when it stopped.</summary>
    public event Action<uint>? DictationChanged;

    /// <summary>Raised on the monitor's thread with the Claude Code process whose voice call started, or 0 when it ended.</summary>
    public event Action<uint>? TerminalCallChanged;

    /// <summary>Keeps a call from hearing you. It ends with the call.</summary>
    public bool IsMuted { get => _isMuted; set => _isMuted = value; }

    public AudioMonitor() => _thread = new Thread(Run) { IsBackground = true, Name = "Audio monitor" };

    public AudioReading Latest
    {
        get { lock (_gate) return _reading; }
    }

    public void Start() => _thread.Start();

    private void Run()
    {
        using var sessions = new ClaudeSessions();
        var tracker = new CallTracker();
        var clock = Stopwatch.StartNew();
        double nextRefresh = 0;
        uint dictating = 0, calling = 0;
        bool isActive = false;

        do
        {
            double now = clock.Elapsed.TotalSeconds;
            AudioReading reading;
            try
            {
                if (!isActive || now >= nextRefresh)
                {
                    sessions.Refresh(micsOnly: !isActive);
                    nextRefresh = now + RefreshSeconds;
                }
                sessions.IsMuted = _isMuted;
                reading = ClaudeSessions.Summarize(now, sessions.Read());
            }
            catch (COMException)
            {
                // The audio service restarted or a device changed under us; look again next time.
                reading = new AudioReading(now, false, false, 0, 0);
                nextRefresh = 0;
            }

            lock (_gate) _reading = reading;

            bool wasInCall = tracker.InCall;
            bool isInCall = tracker.Update(reading);
            if (!isInCall) _isMuted = false;
            // A short dropout leaves no stream to tell whose call it is, so keep the last answer.
            uint caller = !isInCall ? 0 : reading.CallingProcess != 0 ? reading.CallingProcess : calling;
            if (caller != calling) TerminalCallChanged?.Invoke(calling = caller);
            if (isInCall != wasInCall) CallChanged?.Invoke(isInCall);
            if (reading.DictatingProcess != dictating) DictationChanged?.Invoke(dictating = reading.DictatingProcess);

            // A microphone in use is the first sign of a call, so look at the speakers too from then on.
            bool wasActive = isActive;
            isActive = tracker.InCall || reading.MicActive || dictating != 0;
            if (isActive && !wasActive) nextRefresh = 0;
        }
        while (!_stop.Wait(isActive ? ActiveWait : IdleWait));
    }

    public void Dispose()
    {
        _stop.Set();
        if (_thread.IsAlive) _thread.Join(2000);
    }
}
