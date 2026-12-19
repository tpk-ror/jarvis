// Records what Windows reports about Claude's audio during a call or dictation
// (streams on or off, and level meters), for tuning detection. It records no sound.
// Usage: AudioProbe [seconds] [log folder]

using System.Diagnostics;
using System.Globalization;
using Jarvis.Audio;
using Jarvis.Core;

double limit = args.Length > 0 ? double.Parse(args[0], CultureInfo.InvariantCulture) : 600;
string folder = args.Length > 1 ? args[1] : "logs";
Directory.CreateDirectory(folder);
string path = Path.Combine(folder, $"probe-{DateTime.Now:yyyyMMdd-HHmmss}.csv");

using var sessions = new ClaudeSessions();
using var log = new StreamWriter(path) { AutoFlush = true };
log.WriteLine("seconds,program,flow,device,pid,active,peak,device_peak");

var tracker = new CallTracker();
var clock = Stopwatch.StartNew();
double nextRefresh = 0;
string last = "";
Console.WriteLine($"Logging to {Path.GetFullPath(path)} for up to {limit:0} s.");

while (clock.Elapsed.TotalSeconds < limit)
{
    double now = clock.Elapsed.TotalSeconds;
    if (now >= nextRefresh)
    {
        sessions.Refresh();
        nextRefresh = now + 0.25;
    }

    var found = sessions.Read();
    foreach (SessionInfo s in found)
        log.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{now:0.000},{s.Program},{(s.IsMic ? "mic" : "speaker")},\"{s.Device}\",{s.ProcessId},{(s.IsActive ? 1 : 0)},{s.Peak:0.0000},{s.DevicePeak:0.0000}"));

    AudioReading reading = ClaudeSessions.Summarize(now, found);
    tracker.Update(reading);

    string state = $"mic={(reading.MicActive ? "on" : "off")} speaker={(reading.SpeakerActive ? "on" : "off")} call={(tracker.InCall ? "YES" : "no")} dictating={reading.DictatingProcess}";
    if (state != last)
    {
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} +{now,6:0.0}s  {state}");
        last = state;
    }

    Thread.Sleep(50);
}
