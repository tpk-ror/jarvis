using System.Runtime.InteropServices;
using NAudio.Wave;

namespace Jarvis.Audio;

/// <summary>Plays the voice as it is made, and knows how loud it is at each moment.</summary>
/// <param name="isSilent">Play at no volume, for testing without disturbing anyone.</param>
public sealed class VoicePlayer(bool isSilent = false) : IDisposable
{
    private static readonly WaveFormat Format = new(24000, 16, 1);

    private readonly Lock _gate = new();
    private readonly Meter _meter = new(
        new BufferedWaveProvider(Format, TimeSpan.FromMinutes(10)) { ReadFully = true, DiscardOnBufferOverflow = true }, isSilent);
    private WasapiPlayer? _player;

    /// <summary>Peak of what is playing now, 0 to 1.</summary>
    public float Peak => _meter.Peak;

    /// <summary>There is sound left to play.</summary>
    public bool IsPlaying => _meter.Source.BufferedBytes > 0;

    /// <summary>Queues 24 kHz mono 16-bit sound and starts playing if nothing was.</summary>
    public void Add(ReadOnlySpan<byte> pcm)
    {
        lock (_gate)
        {
            _meter.Source.AddSamples(pcm);
            if (_player is not null) return;
            // Each reply starts on whatever the default speaker is by then.
            var player = new WasapiPlayerBuilder().WithSharedMode().WithLatency(60).Build();
            try
            {
                player.Init(_meter);
                player.Play();
                _player = player;
            }
            catch
            {
                player.Dispose();
                _meter.Source.ClearBuffer();
                throw;
            }
        }
    }

    /// <summary>Stops at once and lets go of the speaker.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _meter.Source.ClearBuffer();
            _player?.Dispose();
            _player = null;
            _meter.Peak = 0;
        }
    }

    public void Dispose() => Stop();

    /// <summary>Passes sound through and notes its peak.</summary>
    private sealed class Meter(BufferedWaveProvider source, bool isSilent) : IWaveProvider
    {
        public BufferedWaveProvider Source => source;

        private volatile float _peak;

        public float Peak { get => _peak; set => _peak = value; }

        public WaveFormat WaveFormat => source.WaveFormat;

        public int Read(Span<byte> buffer)
        {
            int count = source.Read(buffer);
            int peak = 0;
            foreach (short sample in MemoryMarshal.Cast<byte, short>(buffer[..count])) peak = Math.Max(peak, Math.Abs((int)sample));
            _peak = peak / 32768f;
            if (isSilent) buffer[..count].Clear();
            return count;
        }
    }
}
