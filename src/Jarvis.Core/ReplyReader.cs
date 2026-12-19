namespace Jarvis.Core;

/// <summary>
/// Reads one reply at a time aloud: splits it into sentences as it arrives, hands them to the
/// voice in order, and forgets the rest the moment it is told to be quiet.
/// Safe to use from several threads.
/// </summary>
/// <param name="say">Queues a numbered sentence with the voice.</param>
/// <param name="stop">Makes the voice drop everything it was given.</param>
public sealed class ReplyReader(Action<int, string> say, Action stop)
{
    private readonly Lock _gate = new();
    private SpeechText _text = new();
    private string? _session;
    private int _lastSaid, _lastEnded, _lastDropped;

    /// <summary>Some sentence has not been fully made into sound yet.</summary>
    public bool IsPending
    {
        get { lock (_gate) return _lastEnded < _lastSaid; }
    }

    /// <summary>Whether sound for this sentence should still be played.</summary>
    public bool IsWanted(int id)
    {
        lock (_gate) return id > _lastDropped;
    }

    /// <summary>A new reply is coming. Whatever was being read stops.</summary>
    public void Begin(string session)
    {
        lock (_gate)
        {
            Drop();
            (_session, _text) = (session, new SpeechText());
        }
    }

    public void Add(string session, string piece)
    {
        lock (_gate)
            if (session == _session) Say(_text.Add(piece));
    }

    /// <summary>The reply is complete. One that you interrupted is not read to its end.</summary>
    public void Finish(string session, bool isAborted)
    {
        lock (_gate)
        {
            if (session != _session) return;
            if (isAborted) Drop();
            else Say(_text.Flush());
            _session = null;
        }
    }

    /// <summary>Stops at once and ignores the rest of this reply.</summary>
    public void Silence()
    {
        lock (_gate)
        {
            Drop();
            _session = null;
        }
    }

    /// <summary>The voice finished a sentence.</summary>
    public void Ended(int id)
    {
        lock (_gate) _lastEnded = Math.Max(_lastEnded, id);
    }

    private void Say(IReadOnlyList<string> sentences)
    {
        foreach (string sentence in sentences) say(++_lastSaid, sentence);
    }

    private void Drop()
    {
        if (_lastEnded < _lastSaid) stop();
        _lastEnded = _lastDropped = _lastSaid;
    }
}
