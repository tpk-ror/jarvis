using System.Runtime.InteropServices;
using NAudio.Wave;

namespace Jarvis.Audio;

/// <summary>Records a sample of your voice from the default microphone into a WAV file.</summary>
public sealed class VoiceRecorder : IDisposable
{
    private readonly WasapiRecorder _recorder;
    private readonly WaveFileWriter _file;
    private readonly Lock _gate = new();
    private volatile float _peak;
    private bool _isClosed;

    /// <summary>Peak of the last moment, 0 to 1.</summary>
    public float Peak => _peak;

    public VoiceRecorder(string path)
    {
        var format = new WaveFormat(24000, 16, 1);
        _recorder = new WasapiRecorderBuilder().WithSharedMode().WithFormat(format).Build();
        _file = new WaveFileWriter(path, format);
        _recorder.DataAvailable += (sound, _, _, _) =>
        {
            int peak = 0;
            foreach (short sample in MemoryMarshal.Cast<byte, short>(sound)) peak = Math.Max(peak, Math.Abs((int)sample));
            _peak = peak / 32768f;
            lock (_gate)
                if (!_isClosed) _file.Write(sound);
        };
        try { _recorder.StartRecording(); }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Stops recording and finishes the file.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_isClosed) return;
            _isClosed = true;
            _file.Dispose();
        }
        _recorder.Dispose();
    }
}
