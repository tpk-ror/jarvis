namespace Jarvis.Core;

/// <summary>What Claude is doing while nobody talks.</summary>
public enum Activity { None, Thinking, Waiting }

/// <summary>
/// Follows one spoken exchange in a terminal: you dictate, Claude works, the reply is read.
/// Typed prompts are left alone, so the rings and the voice only answer when spoken to.
/// During a voice call every turn in that terminal is followed, and none is read: the call
/// has a voice of its own. A Claude Code that was opened through Jarvis is kept: the rings stay
/// up, and follow its turns, until a call ends or it closes.
/// Safe to use from several threads.
/// </summary>
/// <param name="clock">Monotonic seconds.</param>
/// <param name="isRunning">Whether a process still exists.</param>
public sealed class TerminalVoice(Func<double> clock, Func<uint, bool> isRunning)
{
    /// <summary>How long the rings wait for you to send what you dictated.</summary>
    public double SendWait { get; init; } = 10;

    /// <summary>A prompt sent this long after dictation ended no longer counts as spoken.</summary>
    public double SpokenFor { get; init; } = 120;

    /// <summary>How long the rings stay once the reply is over.</summary>
    public double Linger { get; init; } = 1.5;

    private readonly Lock _gate = new();
    private readonly Dictionary<uint, double> _heard = [];
    private readonly HashSet<uint> _kept = [];
    private readonly HashSet<uint> _hungUp = []; // Let go when a call ended, and not kept again since.
    private uint _dictating, _calling, _process;
    private string? _session;
    private Activity _activity;
    private int _jobs;
    private bool _isDone, _isSpeaking;
    private double _waitUntil = double.MinValue, _hideAt = double.MinValue, _nextCheck;

    /// <summary>Which process is dictating now, or 0 when nobody is.</summary>
    public void SetDictating(uint process)
    {
        lock (_gate)
        {
            if (process == _dictating) return;
            double now = clock();
            if (_dictating != 0)
            {
                _heard[_dictating] = now;
                _waitUntil = now + SendWait;
            }
            _dictating = process;
        }
    }

    /// <summary>Which Claude Code process is in a voice call now, or 0 when none is.</summary>
    public void SetCalling(uint process)
    {
        lock (_gate)
        {
            if (process == _calling) return;
            if (_calling != 0)
            {
                // Once you hang up the rings go, also for others that were kept, and work that goes on is
                // no longer part of a conversation. Only what you dictated elsewhere is still followed.
                _kept.Add(_calling);
                if (_kept.Contains(_process)) _session = null;
                _hungUp.UnionWith(_kept);
                _kept.Clear();
            }
            _calling = process;
        }
    }

    /// <summary>Keeps the rings up for a Claude Code process until a call ends or it closes.</summary>
    /// <param name="isReminder">It was kept before, and Jarvis may have been restarted since. This does not undo hanging up.</param>
    public void Keep(uint process, bool isReminder = false)
    {
        lock (_gate)
        {
            if (process == 0 || (isReminder && _hungUp.Contains(process))) return;
            _hungUp.Remove(process);
            _kept.Add(process);
        }
    }

    public bool IsKept(uint process)
    {
        lock (_gate) return _kept.Contains(process);
    }

    /// <summary>A turn began. Returns whether it is in a voice call or a kept process, so it should be followed.</summary>
    public bool Turn(string session, uint process, int jobs = 1)
    {
        lock (_gate)
        {
            if (process == 0 || (process != _calling && !_kept.Contains(process))) return false;
            Follow(session, process, Math.Max(1, jobs));
            return true;
        }
    }

    /// <summary>How many things Claude is working on in the conversation being followed.</summary>
    public int Jobs
    {
        get { lock (_gate) return _session is null ? 0 : _jobs; }
    }

    /// <summary>Claude took something on, or finished part of it.</summary>
    public void SetJobs(string session, int jobs)
    {
        lock (_gate)
            if (session == _session) _jobs = Math.Max(0, jobs);
    }

    private void Follow(string session, uint process, int jobs = 1) =>
        (_session, _process, _jobs, _activity, _isDone) = (session, process, jobs, Activity.Thinking, false);

    /// <summary>A prompt was sent. Returns whether it was dictated, so its reply should be read.</summary>
    public bool Prompt(string session, uint process)
    {
        lock (_gate)
        {
            if (process != 0 && process == _calling) return false;
            bool isDictating = _dictating == process && process != 0;
            bool isSpoken = isDictating || (_heard.Remove(process, out double heard) && clock() - heard <= SpokenFor);
            if (!isSpoken) return false;
            Follow(session, process);
            _waitUntil = double.MinValue;
            return true;
        }
    }

    /// <summary>The spoken prompt's own turn began, perhaps after waiting behind another.</summary>
    public void Start(string session)
    {
        lock (_gate)
            if (session == _session) (_isDone, _activity) = (false, Activity.Thinking);
    }

    /// <summary>Claude started working or is waiting for an answer. Returns whether that wait has just begun.</summary>
    public bool SetActivity(string session, Activity activity)
    {
        lock (_gate)
        {
            if (session != _session || _isDone || activity == _activity) return false;
            _activity = activity;
            return activity == Activity.Waiting;
        }
    }

    /// <summary>The Claude Code process that waits for your answer, or 0 when none does.</summary>
    public uint Waiting
    {
        get { lock (_gate) return _session is not null && !_isDone && _activity == Activity.Waiting && isRunning(_process) ? _process : 0; }
    }

    /// <summary>The turn ended, perhaps with jobs left running in the background.</summary>
    public void Finish(string session, int jobsLeft = 0)
    {
        lock (_gate)
        {
            if (session != _session || _isDone) return;
            (_isDone, _activity, _jobs, _hideAt) = (true, Activity.None, Math.Max(0, jobsLeft), clock() + Linger);
        }
    }

    /// <summary>Whether a reply is being read aloud now.</summary>
    public void SetSpeaking(bool isSpeaking)
    {
        lock (_gate)
        {
            if (_isSpeaking && !isSpeaking) _hideAt = clock() + Linger;
            _isSpeaking = isSpeaking;
        }
    }

    /// <summary>Whether the rings should show, and what for.</summary>
    public (bool IsShown, Activity Activity) Look()
    {
        lock (_gate)
        {
            double now = clock();
            if (_dictating != 0) return (true, Activity.None);

            // A terminal that was closed mid-turn never says it finished.
            if (now >= _nextCheck)
            {
                _nextCheck = now + 1;
                _kept.RemoveWhere(process => !isRunning(process));
                _hungUp.RemoveWhere(process => !isRunning(process)); // Windows may give its number to another.
                if (_session is not null && !isRunning(_process)) _session = null;
            }
            if (_session is not null && !_isDone) return (true, _activity);
            return (_kept.Count > 0 || _isSpeaking || now < _hideAt || now < _waitUntil, Activity.None);
        }
    }
}
