// Stands in for Claude Code in a terminal and checks a running Jarvis from end to end:
// it opens the microphone as dictation does (and throws the sound away), then reports a
// turn as the add-on does, and watches what the rings show. Then it does the same for a
// voice call, which Claude Code runs in a helper. Run it with scripts/check-voice.ps1.

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Jarvis.Audio;
using Jarvis.Core;

if (args is ["--voice-call-helper"])
{
    using (OpenMic())
    using (var speaker = new VoicePlayer(isSilent: true))
    {
        speaker.Add(new byte[4800]); // Once started it keeps the speaker open, as a call does.
        Console.In.ReadToEnd(); // Until the stand-in hangs up, or goes away.
    }
    return 0;
}

string infoPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Jarvis", "link.json");
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
using var http = new HttpClient();
uint me = (uint)Environment.ProcessId;
const string session = "voice-check";
int failures = 0;

await Connect();

Expect("the rings are hidden at first", (await Send(new("look", session))).State == "Hidden");
Expect("a typed prompt is left alone", !(await Send(new("prompt", session, me))).IsSpoken);

// A first exchange, which may have to wait for the voice to load.
using (OpenMic()) await Until("the rings appear while dictating", 3, s => s != "Hidden");
LinkReply answer = await Send(new("prompt", session, me));
Expect("the dictated prompt counts as spoken", answer.IsSpoken);
Expect("its reply will be read aloud", answer.IsReadAloud);
await Send(new("start", session));
await Until("they show thinking", 4, s => s == "Thinking");
await Send(new("status", session, Status: "waiting"));
await Until("they show that Claude needs you", 2, s => s == "Waiting");
await Send(new("status", session, Status: "busy"));
await Until("they go back to thinking", 2, s => s == "Thinking");
await Send(new("text", session, Text: "The voice is loaded. "));
await Send(new("done", session));
await Until("the reply is read aloud", 120, s => s == "Speaking");
await Until("the rings hide afterwards", 15, s => s == "Hidden");

// A second one, with the voice warm, that gets interrupted by talking.
using (OpenMic()) await Until("the rings appear again", 3, s => s != "Hidden");
await Send(new("prompt", session, me));
await Until("the rings settle", 4, s => s == "Thinking");
foreach (string piece in (string[])["I fixed the date", " parser, and every test passes. ", "The change is small. ", "There is more to say, but you are about to interrupt. ", "This should not be heard. "])
    await Send(new("text", session, Text: piece));
await Until("the voice starts quickly", 1.5, s => s == "Speaking");
using (OpenMic()) await Until("talking interrupts it", 1.5, s => s != "Speaking");
await Send(new("text", session, Text: "Nor should this. "));
await Task.Delay(1200); // Long enough for the voice to start, if it wrongly would.
Expect("it stays quiet afterwards", (await Send(new("look", session))).State != "Speaking");
await Send(new("done", session, IsAborted: true));
await Until("the rings hide at the end", 15, s => s == "Hidden");

// A voice call. It is muted for most of this, or people talking in the room would show instead.
Expect("a turn outside a call is left alone", !(await Send(new("turn", session, me))).IsSpoken);
using (Process call = StartCall())
{
    await Until("the rings appear for a call", 5, s => s != "Hidden");
    LinkReply turn = await Send(new("turn", session, me));
    Expect("a turn in the call is followed", turn.IsSpoken);
    Expect("its reply is left to the call's own voice", !turn.IsReadAloud);
    Expect("another terminal's turn is not part of it", !(await Send(new("turn", "other", me + 1))).IsSpoken);

    uint helper = (uint)call.Id;
    await Within("the call can hear you", 2, () => IsMuted(helper) == false);
    PressMute();
    await Within("the mute shortcut stops that", 2, () => IsMuted(helper) == true);
    await Until("they show thinking in a call", 10, s => s == "Thinking");
    await Send(new("status", session, Status: "waiting"));
    await Until("they show in a call that Claude needs you", 10, s => s == "Waiting");
    await Send(new("done", session));
    await Until("they stay up between turns", 10, s => s == "Quiet");
    PressMute();
    await Within("pressing it again lets it hear you", 2, () => IsMuted(helper) == false);
    PressMute();
    await Within("it mutes again before hanging up", 2, () => IsMuted(helper) == true);
    await Send(new("turn", session, me));
    call.StandardInput.Close();
    call.WaitForExit(5000);
}
await Until("hanging up hides them, even mid-turn", 15, s => s == "Hidden");
using (Process next = StartCall())
{
    await Until("the rings appear for the next call", 5, s => s != "Hidden");
    Expect("which is not muted, although the last one was", IsMuted((uint)next.Id) == false);
    next.StandardInput.Close();
    next.WaitForExit(5000);
}
await Until("they hide after it", 15, s => s == "Hidden");
Expect("the next turn is left alone", !(await Send(new("turn", session, me))).IsSpoken);

Console.WriteLine(failures == 0 ? "All good." : $"{failures} failed.");
return failures;

async Task Connect()
{
    for (var clock = Stopwatch.StartNew(); ; await Task.Delay(50))
    {
        try
        {
            using JsonDocument info = JsonDocument.Parse(await File.ReadAllTextAsync(infoPath));
            http.BaseAddress = new Uri(info.RootElement.GetProperty("url").GetString()!);
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", info.RootElement.GetProperty("token").GetString());
            return;
        }
        catch (Exception e) when (e is IOException or JsonException && clock.Elapsed.TotalSeconds < 20) { }
    }
}

async Task<LinkReply> Send(LinkEvent e)
{
    using var content = JsonContent.Create(e, options: json);
    await content.LoadIntoBufferAsync();
    using HttpResponseMessage response = await http.PostAsync("", content);
    response.EnsureSuccessStatusCode();
    return (await response.Content.ReadFromJsonAsync<LinkReply>(json))!;
}

async Task Until(string what, double seconds, Func<string?, bool> isSo)
{
    var clock = Stopwatch.StartNew();
    string? state = null;
    while (clock.Elapsed.TotalSeconds < seconds)
    {
        state = (await Send(new("look", session))).State;
        if (isSo(state))
        {
            Console.WriteLine($"ok    {what} ({clock.Elapsed.TotalSeconds:0.00} s)");
            return;
        }
        await Task.Delay(15);
    }
    failures++;
    Console.WriteLine($"FAIL  {what}: still {state} after {seconds} s");
}

void Expect(string what, bool isSo)
{
    if (!isSo) failures++;
    Console.WriteLine($"{(isSo ? "ok   " : "FAIL ")} {what}");
}

async Task Within(string what, double seconds, Func<bool> isSo)
{
    var clock = Stopwatch.StartNew();
    while (!isSo())
    {
        if (clock.Elapsed.TotalSeconds > seconds)
        {
            Expect(what, false);
            return;
        }
        await Task.Delay(15);
    }
    Expect($"{what} ({clock.Elapsed.TotalSeconds:0.00} s)", true);
}

// Whether Windows keeps a program from hearing the microphone, or null if it is not listening.
static bool? IsMuted(uint process)
{
    using var devices = new MMDeviceEnumerator();
    using var microphones = devices.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
    for (int i = 0; i < microphones.Count; i++)
    {
        using MMDevice microphone = microphones[i];
        var sessions = microphone.AudioSessionManager.Sessions;
        for (int j = 0; j < sessions.Count; j++)
        {
            using AudioSessionControl session = sessions[j];
            if (session.GetProcessID == process) return session.SimpleAudioVolume.Mute;
        }
    }
    return null;
}

static void PressMute() => Native.PostMessageW(Native.FindWindowExW(-3, 0, null, "Jarvis hotkey"), 0x0312, 3, 0);

static Process StartCall() =>
    Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--voice-call-helper") { RedirectStandardInput = true })!;

static IDisposable OpenMic()
{
    var recorder = new WasapiRecorderBuilder().WithSharedMode().Build();
    recorder.StartRecording(); // Nobody listens to DataAvailable, so the sound goes nowhere.
    return recorder;
}

internal static class Native
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern nint FindWindowExW(nint parent, nint after, string? kind, string title);

    [DllImport("user32.dll")]
    public static extern bool PostMessageW(nint window, uint message, nint w, nint l);
}
