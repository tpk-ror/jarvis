using System.Runtime.InteropServices;
using Jarvis.Audio;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>Reads replies aloud: the sentences, the engine that voices them and the speaker.</summary>
public sealed class ReplyVoice : IDisposable
{
    private readonly SpeechEngine _engine;
    private readonly ReplyReader _reader;
    private readonly VoicePlayer _player;
    private readonly System.Threading.Timer _watch;
    private volatile bool _isSpeaking;

    /// <summary>Raised on a background thread when reading starts or ends.</summary>
    public event Action<bool>? SpeakingChanged;

    public ReplyVoice(SpeechEngine engine, bool isSilent)
    {
        _engine = engine;
        _player = new VoicePlayer(isSilent);
        _reader = new ReplyReader(engine.Say, engine.Stop);
        engine.Audio += OnAudio;
        engine.Ended += _reader.Ended;
        engine.Failed += Silence;
        _watch = new System.Threading.Timer(_ => Watch(), null, 50, 50);
    }

    /// <summary>Peak of what is being said now, 0 to 1.</summary>
    public float Peak => _player.Peak;

    public void Begin(string session)
    {
        _reader.Begin(session);
        _player.Stop();
    }

    public void Add(string session, string piece) => _reader.Add(session, piece);

    public void Finish(string session, bool isAborted)
    {
        _reader.Finish(session, isAborted);
        if (isAborted) _player.Stop();
    }

    /// <summary>Says one thing by itself, as when trying out a voice.</summary>
    public void Say(string text)
    {
        const string session = "say";
        Begin(session);
        Add(session, text);
        Finish(session, isAborted: false);
    }

    /// <summary>Stops talking at once.</summary>
    public void Silence()
    {
        _reader.Silence();
        _player.Stop();
    }

    private void OnAudio(int id, byte[] pcm)
    {
        if (!_reader.IsWanted(id)) return;
        try { _player.Add(pcm); }
        catch (COMException) { _reader.Silence(); } // There is no speaker to play on.
        // It may have been silenced while this piece was on its way to the speaker.
        if (!_reader.IsWanted(id)) _player.Stop();
    }

    private void Watch()
    {
        bool isSpeaking = _reader.IsPending || _player.IsPlaying;
        if (isSpeaking == _isSpeaking) return;
        _isSpeaking = isSpeaking;
        if (!isSpeaking) _player.Stop();
        SpeakingChanged?.Invoke(isSpeaking);
    }

    public void Dispose()
    {
        _watch.Dispose();
        _engine.Dispose();
        _player.Dispose();
    }
}
