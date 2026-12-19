using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Jarvis.Core;

namespace Jarvis.App;

/// <summary>
/// Runs voice/speech.py, which turns sentences into sound on the GPU, and talks to it in
/// lines of JSON. Events arrive on background threads.
/// </summary>
public sealed class SpeechEngine(string voiceFolder, string logPath) : IDisposable
{
    private sealed record Message(string Event, int Id = 0, string? Pcm = null, string? Text = null);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _python = Path.Combine(voiceFolder, ".speech", "Scripts", "python.exe");
    private readonly string _model = Path.Combine(voiceFolder, "models", "qwen3-tts-0.6b");
    private readonly Lock _gate = new();
    private volatile Process? _process;

    /// <summary>A voice is loaded and will answer quickly.</summary>
    public event Action? Ready;

    /// <summary>Sound for a numbered sentence: 24 kHz mono, 16-bit.</summary>
    public event Action<int, byte[]>? Audio;

    /// <summary>A numbered sentence is complete.</summary>
    public event Action<int>? Ended;

    /// <summary>The engine stopped by itself.</summary>
    public event Action? Failed;

    /// <summary>scripts/setup-voice.ps1 has been run.</summary>
    public bool IsInstalled => File.Exists(_python) && Directory.Exists(_model);

    public bool IsRunning
    {
        get { lock (_gate) return _process is { HasExited: false }; }
    }

    /// <summary>Starts the engine if needed and gives it a voice. Ready follows, after half a minute at first.</summary>
    public void Use(Voice voice)
    {
        lock (_gate)
        {
            if (_process is not { HasExited: false }) Start();
            Send(new { voice = new { audio = voice.Sample, text = voice.Text } });
        }
    }

    public void Say(int id, string text)
    {
        lock (_gate) Send(new { say = text, id });
    }

    /// <summary>Drops every sentence it was given.</summary>
    public void Stop()
    {
        lock (_gate) Send(new { stop = true });
    }

    private void Start()
    {
        _process?.Dispose();
        var info = new ProcessStartInfo(_python)
        {
            ArgumentList = { "-u", Path.Combine(voiceFolder, "speech.py"), _model },
            WorkingDirectory = voiceFolder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        info.Environment["PYTHONUTF8"] = "1";
        info.Environment["HF_HUB_OFFLINE"] = "1"; // Everything it needs is on disk.
        info.Environment["TOKENIZERS_PARALLELISM"] = "false";

        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        var log = TextWriter.Synchronized(new StreamWriter(logPath, append: false) { AutoFlush = true });
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) Receive(e.Data, log); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) log.WriteLine(e.Data); };
        process.Exited += (_, _) =>
        {
            // Takes no lock: disposing a process waits for this to return.
            if (process == _process) Failed?.Invoke();
        };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _process = process;
    }

    private void Receive(string line, TextWriter log)
    {
        Message? message;
        try { message = JsonSerializer.Deserialize<Message>(line, Json); }
        catch (JsonException) { message = null; }
        switch (message)
        {
            case { Event: "ready" }:
                Ready?.Invoke();
                break;
            case { Event: "audio", Pcm: not null }:
                Audio?.Invoke(message.Id, Convert.FromBase64String(message.Pcm));
                break;
            case { Event: "end" }:
                Ended?.Invoke(message.Id);
                break;
            default:
                log.WriteLine(line);
                break;
        }
    }

    private void Send(object request)
    {
        if (_process is not { HasExited: false }) return;
        try
        {
            _process.StandardInput.WriteLine(JsonSerializer.Serialize(request, Json));
            _process.StandardInput.Flush();
        }
        catch (IOException) { /* It just ended; Failed says so. */ }
    }

    /// <summary>Ends the engine and frees the GPU.</summary>
    public void Dispose()
    {
        Process? process;
        lock (_gate) (process, _process) = (_process, null);
        if (process is null) return;
        try { process.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        process.Dispose();
    }
}
